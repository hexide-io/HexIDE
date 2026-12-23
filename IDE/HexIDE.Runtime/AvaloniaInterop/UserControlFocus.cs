using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.AvaloniaInterop;

/// <summary>
/// The focus events of a move into, out of or inside a UserControl (#1631, #8063). Measured on vb6.exe with real keys and clicks, native and p-code
/// (docs/vb6-fidelity-oracle/the-focus-inside-a-usercontrol.md):
/// <list type="bullet">
/// <item>a UserControl that gets the focus gives it to the first control in it that is a stop for Tab, whichever way it was reached, and a click on its own
/// area leaves it with the one that has it;</item>
/// <item>each UserControl entered raises EnterFocus first, the innermost before the one round it. Then the control left has LostFocus, and each UserControl left
/// ExitFocus and its own LostFocus on what holds it, going out. Then come the GotFocus events, going in;</item>
/// <item>a windowless one raises EnterFocus after its GotFocus instead;</item>
/// <item>the form's ActiveControl is the UserControl, not the control in it.</item>
/// </list>
/// </summary>
internal static class UserControlFocus
{
    private sealed class State
    {
        // Where the focus was when a move began that hasn't raised its events yet: it goes to a UserControl, and on to a control in it.
        internal List<Control>? From;
    }

    private static readonly ConditionalWeakTable<Control, State> States = new();

    /// <summary>Whether a move's events are raised here, not by the controls' own handlers.</summary>
    internal static bool Takes(FocusChangedEventArgs moved) => IsInside(moved.OldFocusedElement) || IsInside(moved.NewFocusedElement)
        || moved.OldFocusedElement is VBMenu && moved.NewFocusedElement is ILogical back
        && back.GetLogicalAncestors().OfType<Control>().Any(root => States.TryGetValue(root, out var state) && state.From is not null);

    private static bool IsInside(object? element) => (element as ILogical)?.FindLogicalAncestorOfType<VBUserControl>(includeSelf: true) is not null;

    internal static void Attach(Control root)
    {
        root.AddHandler(InputElement.LostFocusEvent, (_, e) =>
        {
            if (e is not FocusChangedEventArgs moved || !Takes(moved) || IsInside(root) || States.GetOrCreateValue(root) is not { } state)
                return;
            var from = state.From ?? Path(moved.OldFocusedElement);
            if (moved.NewFocusedElement is not null)
            {
                state.From = from;
                return;
            }
            // The focus has gone nowhere. A control that was hidden or disabled has its LostFocus, and one whose window lost it doesn't.
            state.From = null;
            if (from.Count > 0 && (from[^1] is VBUserControl || !from[^1].IsEffectivelyVisible || !from[^1].IsEffectivelyEnabled))
                Raise(root, from, from[^1] is VBUserControl ? [] : from[..^1]);
        }, RoutingStrategies.Bubble, handledEventsToo: true);
        root.AddHandler(InputElement.GotFocusEvent, (_, e) =>
        {
            if (e is not FocusChangedEventArgs moved || IsInside(root))
                return;
            var state = States.GetOrCreateValue(root);
            if (!Takes(moved))
            {
                state.From = null;
                return;
            }
            var from = state.From ??= Path(moved.OldFocusedElement);
            // A menu never has the focus in VB6: the events come when it goes on from there, if they do.
            if (moved.NewFocusedElement is VBMenu)
                return;
            if (moved.NewFocusedElement is VBUserControl entered)
            {
                // Where it was, if it was in there already.
                var at = from.IndexOf(entered);
                var inner = at >= 0 && at < from.Count - 1 && FocusMoves.CanTake(from[^1]) ? from[^1] : FirstStop(entered);
                if (inner?.Focus() == true)
                    return;
            }
            state.From = null;
            Raise(root, from, Path(moved.NewFocusedElement));
        }, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    /// <summary>The stops for Tab a form, or a UserControl, has of its own, in order.</summary>
    internal static IEnumerable<Control> Stops(FormControls? controls) => (controls?.All ?? [])
        .Where(c => (!UserControlMembers.IsUserControl(c) || UserControlMembers.HasTabStop(c))
            && c is not (VBLabel or VBFrame or VBProgressBar or VBStatusBar or VBMenu) && TabOrder.GetTabStop(c)
            && c is { Focusable: true, IsEffectivelyVisible: true, IsEffectivelyEnabled: true })
        .OrderBy(TabOrder.Get);

    private static Control? FirstStop(VBUserControl entered) => Stops(entered.Context?.FormInstance?.Controls).FirstOrDefault();

    /// <summary>The form's own control the focus is in, then each one inside that, to the control that has it. Empty for the form itself.</summary>
    internal static List<Control> Path(object? element)
    {
        var path = new List<Control>();
        for (var at = element as ILogical; at is not null and not IFormView; at = at.LogicalParent)
            if (at is Control control && (path.Count == 0 || control is VBUserControl uc && IsPartOf(path[0], uc))
                && (FormControls.TryOf(control, out _) || VBProps.GetAddedAtRunTime(control)))
                path.Insert(0, control);
        return path;
    }

    /// <summary>Whether a UserControl's own file has the control, and not the form that put it on a UserControl with ControlContainer.</summary>
    internal static bool IsPartOf(Control control, VBUserControl uc) =>
        !FormControls.TryOf(control, out var owner) || uc.Context?.FormInstance?.Controls is not { } own || ReferenceEquals(owner, own);

    private static void Raise(Control root, List<Control> from, List<Control> to)
    {
        var same = 0;
        while (same < from.Count && same < to.Count && ReferenceEquals(from[same], to[same]))
            same++;
        if (same == from.Count && same == to.Count)
            return;
        var form = root.GetSelfAndLogicalAncestors().OfType<IRuntimeFormView>().FirstOrDefault(view => view.Context.Program is not null);

        for (var i = to.Count - 1; i >= same; i--)
            if (to[i] is VBUserControl uc && !UserControlMembers.Windowless(uc))
                Run(uc, "UserControl_EnterFocus");

        for (var i = from.Count - 1; i >= 0 && i >= Math.Min(same, from.Count - 1); i--)
        {
            if (from[i] is VBUserControl uc)
            {
                if (i == from.Count - 1)
                    Run(uc, "UserControl_LostFocus");
                if (i < same)
                    break;
                Run(uc, "UserControl_ExitFocus");
            }
            else if (i < same)
                break;
            if (i == 0 && form is not null)
                form.BlurControl(to.FirstOrDefault());
            if (from[i] is VBUserControl || i > 0 || form is null)
                Run(from[i], ComponentBaseClass.LostFocusEvent);
        }

        for (var i = same; i < to.Count; i++)
        {
            if (i == 0 && form is not null && to[i] is not VBUserControl)
                form.ControlFocused(to[i]);
            else
            {
                if (i == 0)
                    form?.BlurControl(to[i]);
                Run(to[i], ComponentBaseClass.GotFocusEvent);
            }
            if (to[i] is VBUserControl uc && UserControlMembers.Windowless(uc))
                Run(uc, "UserControl_EnterFocus");
        }
        if (to.Count > 0 && to[^1] is VBUserControl last)
            Run(last, "UserControl_GotFocus");
    }

    private static void Run(VBUserControl control, string name) => PressOrder.Raise(() => control.ExecuteSub(name));

    private static void Run(Control control, Components.EventClass focusEvent) => PressOrder.Raise(() => control.ExecuteSub(focusEvent));
}
