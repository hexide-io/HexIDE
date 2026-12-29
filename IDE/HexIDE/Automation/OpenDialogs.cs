using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Avalonia.Controls;
using Avalonia.Automation.Peers;
using Avalonia.VisualTree;

namespace HexIDE.Automation;

/// <summary>
/// The modal dialogs open over the IDE or a running program, for a tool's reply to name (#681). A modal blocks a
/// person's input to the windows behind it, but a tool acts on them all the same, so a caller that only acts, and never
/// looks, could build a sequence of edits and runs under a dialog nobody answered: a refusal's message box after Set
/// Next Statement, the run-time error dialog a program is held at, Add Procedure left open.
/// </summary>
public static class OpenDialogs
{
    /// <summary>
    /// The modal dialogs among <paramref name="windows"/>: those shown with ShowDialog, and a program's MsgBox or InputBox,
    /// which waits for an answer in a window of its own when the form it was given is hidden.
    /// </summary>
    public static List<Window> Among(IEnumerable<Window> windows) =>
        [.. windows.Where(w => w.IsVisible
            && (w.IsDialog || IsBox(w.Content)))];

    internal static bool IsBox(object? content) =>
        content is HexIDE.Dialogs.MessageBox or HexIDE.Dialogs.InputBox
        || HexIDE.IDE.ProgramBoxes.IsProgramBox(content);

    /// <summary>The run-time error dialogs among <paramref name="windows"/>, each with what answers it (#8490).</summary>
    internal static List<(Window Window, HexIDE.Forms.ViewModels.RuntimeErrorViewModel Answers)> RuntimeErrors(IEnumerable<Window> windows) =>
        [.. windows.Where(w => w.IsVisible)
            .Select(w => (Window: w, Answers: (w.DataContext ?? (w.Content as Control)?.DataContext) as HexIDE.Forms.ViewModels.RuntimeErrorViewModel))
            .Where(found => found.Answers is not null).Select(found => (found.Window, found.Answers!))];

    // The watch of the call under way, for the wait for a program to record the dialog it named.
    private static readonly AsyncLocal<DialogWatch?> Current = new();

    /// <summary>
    /// Read on the UI thread before a call: the dialogs open, and <paramref name="target"/>, the window the call acts in
    /// (the IDE's, unless it addresses a window itself).
    /// </summary>
    public static DialogWatch Watch(IEnumerable<Window> windows, Window? target) => new(Among(windows), target);

    /// <summary>
    /// Makes <paramref name="watch"/> the one the rest of this async flow reports to: a wait for a program (#1232) that
    /// names a dialog in its reply records it here, through <see cref="NamedInReply"/>, so the note does not name it again.
    /// So does typing that stops for a dialog (#1257).
    /// </summary>
    public static void During(DialogWatch watch) => Current.Value = watch;

    /// <summary>Records that the reply already names <paramref name="dialog"/>, as the wait for a program and typing do.</summary>
    internal static void NamedInReply(Window dialog) => Current.Value?.Named.Add(dialog);

    /// <summary>
    /// What the reply should say of the modal dialogs open once the call is done, read on the UI thread, or null when there
    /// are none to name. Not named: the window the call acted in, a dialog under it, and one the wait for a program named.
    /// A call that did not act still names an unreported dialog, without claiming it reached behind it.
    /// Exactly that one: the wait names a dialog only while the program is busy, and names one at most, so a dialog over an
    /// idle program, as a compile error reached from a click leaves, or one beside another, was named by neither (#1253).
    /// </summary>
    public static string? Note(DialogWatch watch, IEnumerable<Window> windows, bool acted = true)
    {
        var known = new HashSet<Window>();
        for (var at = watch.Target; at is not null; at = at.Owner as Window)
            known.Add(at);
        var named = Among(windows)
            .Where(d => !known.Contains(d) && !watch.Named.Contains(d)).ToList();
        if (named.Count == 0)
            return null;

        var parts = named.Select(d => $"{DescriptionOf(d)}, a modal dialog over {OwnerOf(d)}, "
            + (!watch.Before.Contains(d) ? "opened during this call and waits for an answer"
                : Blocks(d, watch.Target) ? "is still open and waits for an answer"
                    + (acted ? "; this call reached past it, as a person could not" : "")
                : "is open and waits for an answer")
            + (IsSecurityPrompt(d) ? "; " + SecurityPromptNote : ""));
        // A security prompt's answer is the person's, so the note never says how to give it (#1121 review).
        return string.Join("; ", parts) + (named.All(IsSecurityPrompt) ? "."
            : named.Any(IsSecurityPrompt) ? "; dump_visual_tree with 'window' set to its title shows any other, and interact answers it."
            : "; dump_visual_tree with 'window' set to its title shows it, and interact answers it.");
    }

    /// <summary>
    /// What a tool says of a security prompt in place of how to answer it: that it asks the person, and that the answer is
    /// theirs. A consent prompt must never coach an automated caller towards approving on the person's behalf (#1121).
    /// </summary>
    public const string SecurityPromptNote =
        "it is a security prompt, asking the person whether to trust code or give a consent, and the answer is their decision";

    /// <summary>
    /// Whether <paramref name="dialog"/> asks the person a security question: a message box shown as one (#1121), or a
    /// dialog whose view model is marked <see cref="ISecurityPrompt"/>, such as an add-in's consent (#6996).
    /// </summary>
    public static bool IsSecurityPrompt(Window dialog) => dialog.Content is HexIDE.Dialogs.MessageBox { IsSecurityPrompt: true }
        || Asks(dialog.DataContext) || Asks((dialog.Content as Control)?.DataContext);

    /// <summary>Whether <paramref name="context"/> is a view model asking the person a security question now (#6996).</summary>
    internal static bool Asks(object? context) => context is ISecurityPrompt { IsSecurityPrompt: true };

    /// <summary>
    /// How a refusal tells its caller to deal with <paramref name="dialog"/> before trying again: where to find it and that
    /// interact answers it, or, for a security prompt, that the answer is the person's (#1121).
    /// </summary>
    public static string HowToAnswer(Window dialog, string answerFirst) => IsSecurityPrompt(dialog)
        ? char.ToUpperInvariant(SecurityPromptNote[0]) + SecurityPromptNote[1..]
        : answerFirst + ": dump_visual_tree with 'window' set to its title shows it, and interact answers it";

    // Read the same live controls and automation names a tree dump exposes, including disabled choices. The note, the
    // program wait, keyboard typing's stop, the key refusal and close's refusal name a waiting dialog through this, since
    // its title alone does not tell the reset prompt from the run-time error dialog: both are 'HexIDE' (#1365, #1975).
    // The buttons listed are the ways to answer it, so a toggle is not one: a check box and a radio button are buttons to
    // Avalonia, and Options listed "Prompt for project" beside OK and Cancel (#2079).
    // Repeat buttons and other template parts operate their owning control rather than answer the dialog (#3671).
    internal static string DescriptionOf(Window dialog)
    {
        var controls = dialog.GetVisualDescendants().OfType<Control>().ToList();
        var content = dialog.Content;
        var kind = content switch
        {
            HexIDE.Dialogs.MessageBox => "a message box",
            _ when HexIDE.IDE.ProgramBoxes.IsMessageBox(content) => "a message box",
            HexIDE.Forms.Views.RuntimeErrorView => "the run-time error dialog",
            Control { DataContext: HexIDE.Forms.ViewModels.RuntimeErrorViewModel } => "the run-time error dialog",
            HexIDE.Forms.ViewModels.RuntimeErrorViewModel => "the run-time error dialog",
            _ => null,
        };
        var buttons = string.Join("/", controls.OfType<Button>()
            .Where(b => b is not Avalonia.Controls.Primitives.ToggleButton
                && b is not RepeatButton
                && b.TemplatedParent is null && b.IsEffectivelyVisible)
            .Select(b => ControlAutomationPeer.CreatePeerForElement(b)?.GetName()?.Replace("_", ""))
            .Where(name => !string.IsNullOrWhiteSpace(name)));
        var details = new List<string>();
        if (kind is not null)
        {
            // Restrict text to the content view: template chrome and button labels are not the message.
            var view = content as Control ?? controls.OfType<HexIDE.Forms.Views.RuntimeErrorView>().FirstOrDefault();
            var text = view?.GetVisualDescendants().OfType<TextBlock>()
                .LastOrDefault(t => t.IsEffectivelyVisible && !t.GetVisualAncestors().OfType<Button>().Any()
                    && !string.IsNullOrWhiteSpace(t.Text))?.Text;
            details.Add(kind + (text is null ? "" : $": \"{FirstLine(text)}\""));
        }
        if (buttons.Length > 0)
            details.Add(buttons);
        var named = string.IsNullOrEmpty(dialog.Title) ? "one with no title" : $"'{dialog.Title}'";
        return named + (details.Count == 0 ? "" : $" ({string.Join(", ", details)})");
    }

    private static string FirstLine(string text)
    {
        const int limit = 100;
        var lineEnd = text.IndexOfAny(['\r', '\n', '\u0085', '\u2028', '\u2029']);
        var line = (lineEnd < 0 ? text : text[..lineEnd]).Trim();
        if (line.Length > limit || (lineEnd >= 0 && line.Length >= limit))
            return line[..(limit - 1)].TrimEnd() + "…";
        return line + (lineEnd >= 0 ? "…" : "");
    }

    // A dialog disables its owner, which, if a dialog itself, has disabled its own.
    internal static bool Blocks(Window dialog, Window? target)
    {
        for (var at = dialog.Owner as Window; at is not null; at = at.Owner as Window)
            if (at == target)
                return true;
        return false;
    }

    internal static string OwnerOf(Window dialog) => dialog.Owner switch
    {
        Window form when RunningProgram.Current.Form(form) is { IsRunning: true } => $"the running form '{form.Title}'",
        Window owner => $"'{owner.Title}'",
        _ => "no window",
    };
}

/// <summary>The dialogs open before a call, and where it acts: see <see cref="OpenDialogs.Watch"/>.</summary>
public sealed class DialogWatch
{
    internal DialogWatch(List<Window> before, Window? target)
    {
        Before = before;
        Target = target;
    }

    internal List<Window> Before { get; }
    internal Window? Target { get; }
    // Written by the wait off the UI thread and read by the note on it, one after the other.
    internal HashSet<Window> Named { get; } = [];
}
