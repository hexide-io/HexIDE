using System;
using System.Linq;
using System.Reflection;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;
using HexIDE.IDE;

namespace HexIDE.Automation;

// A security prompt's answer, and a security grant's widening, are the person's (#6996, after #1121). The automation
// tools see a prompt and a grant, as they see any control, but never answer the one or widen the other, in any build.
// This keeps the tool surface honest: a client steered by text it read can't approve a consent in one call. It isn't a
// sandbox. A client that writes a module and runs it already runs code as the person, which is what turning automation
// on accepts.
public static partial class UiAutomationDriver
{
    // What a person does to read a prompt or reach the part of it they want, without answering it: scroll its text, open
    // its details, let go of a held button.
    private static bool AnswersNothing(string norm) => norm is "scroll" or "wheel" or "expand" or "collapse" or "release";

    /// <summary>
    /// Why automation won't do <paramref name="norm"/> (a normalised verb) to <paramref name="control"/>: the control is
    /// in a security prompt, or doing it would widen a security grant. Null when it may.
    /// </summary>
    internal static string? SecurityRefusal(Control control, string norm, string? value) =>
        AnswersNothing(norm)
            ? null
            : FailClosed(() =>
            {
                if (SecurityPromptHolding(control) is { } prompt)
                    return PromptRefusal(control, prompt);
                return norm switch
                {
                    "setproperty" => GrantPropertyRefusal(control, value),
                    "invokecommand" => GrantCommandRefusal(control, value),
                    _ => GuardedControl(control) is { } guarded ? GuardedControlRefusal(guarded, norm) : null,
                };
            });

    // The guard fails closed: when what it reads throws, it can't tell whether the call would answer a prompt or widen a
    // grant, so it refuses. It names no control, since reading the control's name may be what threw.
    private static string? FailClosed(Func<string?> check)
    {
        try { return check(); }
        catch (Exception ex)
        {
            return "whether this answers a security prompt or widens a security grant could not be read ("
                   + ex.Message + "), so it was refused and nothing was done";
        }
    }

    // Keys go where focus is, which may not be the target: a key aimed at a window reaches the button a consent dialog
    // focused. So both are judged.
    private static string? KeySecurityRefusal(Control control) => FailClosed(() =>
        SecurityKeyRefusal(control)
        ?? (TopLevel.GetTopLevel(control)?.FocusManager?.GetFocusedElement() is Control focused && focused != control
            ? SecurityKeyRefusal(focused)
            : null));

    /// <summary>Why press_key or type_text won't send keys to <paramref name="control"/>; null when it may.</summary>
    internal static string? SecurityKeyRefusal(Control control)
    {
        if (SecurityPromptHolding(control) is { } prompt)
            return PromptRefusal(control, prompt);
        // A key on a grant's control is a click by another route: Space ticks a box, Enter presses a button.
        return GuardedControl(control) is { } guarded ? GuardedControlRefusal(guarded, "click") : null;
    }

    private static string PromptRefusal(Control control, string prompt) =>
        $"'{Describe(control)}' is in {prompt}: {OpenDialogs.SecurityPromptNote}, so no tool answers it. take_snapshot, "
        + "dump_visual_tree and inspect_element still show it";

    // The prompt holding the control, as a phrase for the refusal; null when it is in none. The logical tree is walked,
    // since it crosses from a popup to its owner, so a dropdown opened in a prompt is in it.
    private static string? SecurityPromptHolding(Control control)
    {
        // A whole dialog that asks is named by its title, which is how dump_visual_tree's 'window' reaches it.
        for (ILogical? at = control; at is not null; at = at.GetLogicalParent())
            if (at is Window window && OpenDialogs.IsSecurityPrompt(window))
                return $"the security prompt '{window.Title}'";
        if (TopLevel.GetTopLevel(control) is Window top && OpenDialogs.IsSecurityPrompt(top))
            return $"the security prompt '{top.Title}'";
        // A card that asks inside a window that doesn't, such as AI Chat's approval.
        for (ILogical? at = control; at is not null; at = at.GetLogicalParent())
            if (at is StyledElement { DataContext: var context } && OpenDialogs.Asks(context))
                return "a security prompt";
        return null;
    }

    // The nearest control marked as a grant's: the control itself, or an ancestor, such as a ComboBox whose item is the
    // target.
    private static Control? GuardedControl(Control control)
    {
        for (ILogical? at = control; at is not null; at = at.GetLogicalParent())
            if (at is Control c && AutomationGuard.GetIsSecurityGrant(c))
                return c;
        return null;
    }

    private static string? GuardedControlRefusal(Control guarded, string norm)
    {
        var narrows = guarded switch
        {
            // A box that grants when ticked: unticking it narrows, and a double click would tick it on the way.
            ToggleButton box => norm is "toggle" or "click" or "invoke" && box.IsChecked == true,
            Button { Command: { } command } button => norm is "invoke" or "click" && !CommandWidens(command, button.DataContext),
            _ => false,
        };
        return narrows ? null : GrantRefusal($"'{Describe(guarded)}'");
    }

    private static string GrantRefusal(string what) =>
        what + " widens a security grant, which is the person's to do in Options, so automation never does it. "
        + "A change that narrows it is allowed";

    private static string? GrantPropertyRefusal(Control control, string? value)
    {
        if (value is null || control.DataContext is not { } context)
            return null;
        var eq = value.IndexOf('=');
        if (eq <= 0)
            return null;
        var name = value[..eq].Trim();
        if (context.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance) is not { } property
            || GrantOf(property) is not { } grant)
            return null;
        object? coerced;
        try { coerced = Coerce(value[(eq + 1)..], property.PropertyType); }
        catch (Exception) { return null; }   // set_property reports the conversion itself
        return grant.Widens(coerced) ? GrantRefusal($"Setting '{name}' on {context.GetType().Name} to {value[(eq + 1)..].Trim()}") : null;
    }

    private static string? GrantCommandRefusal(Control control, string? value)
    {
        if (NullIfEmpty(value) is not { } name)
            return null;
        if (name == "Command")
        {
            if (ResolvedCommand(control) is not { } bound)
                return null;
            return GuardedControl(control) is not null || CommandWidens(bound.Command, control.DataContext)
                ? GrantRefusal($"'{Describe(control)}''s Command")
                : null;
        }
        if (control.DataContext is not { } context)
            return null;
        var type = context.GetType();
        var member = (MemberInfo?)type.GetProperty(name, BindingFlags.Public | BindingFlags.Instance)
            ?? type.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, Type.EmptyTypes);
        var method = name.EndsWith("Command", StringComparison.Ordinal)
            ? type.GetMethod(name[..^"Command".Length], BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            : null;
        var grant = (member is null ? null : GrantOf(member)) ?? (method is null ? null : GrantOf(method));
        return grant is not null && WidensNow(grant, context) ? GrantRefusal($"'{name}' on {type.Name}") : null;
    }

    // Whether running the command would widen a grant: the view model's member that made it carries the mark. A
    // [RelayCommand] method's command is the property named for it with "Command" after.
    private static bool CommandWidens(ICommand command, object? context)
    {
        if (context is null)
            return false;
        var type = context.GetType();
        foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
        {
            if (GrantOf(method) is not { } grant)
                continue;
            var made = type.GetProperty(method.Name + "Command", BindingFlags.Public | BindingFlags.Instance);
            if (made is not null && ReferenceEquals(Safe(() => made.GetValue(context), null), command))
                return WidensNow(grant, context);
        }
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            if (GrantOf(property) is { } grant && ReferenceEquals(Safe(() => property.GetValue(context), null), command))
                return WidensNow(grant, context);
        return false;
    }

    // A command whose direction follows the state says which way it would go now; one that can't be read is taken to widen.
    private static bool WidensNow(SecurityGrantAttribute grant, object context)
    {
        if (grant.WidensWhen is not { } name)
            return true;
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        var type = context.GetType();
        var now = type.GetProperty(name, Any) is { } property ? Safe(() => property.GetValue(context), null)
            : type.GetField(name, Any) is { } field ? Safe(() => field.GetValue(context), null)
            : null;
        return now is not false;
    }

    // The mark on a member, or on the same member of an interface the type implements, such as ISettingsService's.
    private static SecurityGrantAttribute? GrantOf(MemberInfo member)
    {
        if (member.GetCustomAttribute<SecurityGrantAttribute>(inherit: true) is { } own)
            return own;
        if (member is not PropertyInfo property || property.DeclaringType is not { } declaring)
            return null;
        return declaring.GetInterfaces()
            .Select(face => face.GetProperty(property.Name))
            .Select(face => face?.GetCustomAttribute<SecurityGrantAttribute>())
            .FirstOrDefault(grant => grant is not null);
    }
}
