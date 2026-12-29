using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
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
/// <item>the form's ActiveControl is the UserControl, not the control in it, and it says so at once;</item>
/// <item>a handler that moves the focus on cuts nothing short: the rest of the first move's events come, then the second's. A DoEvents in it runs them there;</item>
/// <item>going to another of the program's forms raises the whole way out, before Deactivate, and coming back the way in: EnterFocus before the other
/// form's LostFocus and Deactivate, GotFocus after Activate. From one MDI child to another, only the form's own LostFocus comes before Deactivate.</item>
/// </list>
/// </summary>
internal static class UserControlFocus
{
    private sealed class State
    {
        // The UserControl the focus is in, or was in when the form was left, and each control inside it to the one that has it.
        internal List<Control> Inside = [];
        // EnterFocus has been raised already, before the form's Activate.
        internal bool Entered;
        private WeakReference<RoutedEventArgs>? seen;
        // The move that was dealt with last. Weak, as its controls may be another form's, one that has closed since.
        internal RoutedEventArgs? Seen
        {
            get => seen is not null && seen.TryGetTarget(out var moved) ? moved : null;
            set => seen = value is null ? null : new(value);
        }
        // On a root that is no program's form: where the focus was when a move began that hasn't raised its events yet.
        internal List<Control>? From;
    }

    private static readonly ConditionalWeakTable<Control, State> States = new();

    /// <summary>Whether a move's events are raised here, not by the controls' own handlers.</summary>
    internal static bool Takes(FocusChangedEventArgs moved)
    {
        if (IsInside(moved.OldFocusedElement) || IsInside(moved.NewFocusedElement))
            return true;
        // On from a menu, or from nowhere, when the last to have it was a UserControl.
        var at = (moved.NewFocusedElement ?? moved.OldFocusedElement) as ILogical;
        return FormOf(at) is { } form ? form.FocusedControl is VBUserControl
            : moved.OldFocusedElement is VBMenu && at?.GetLogicalAncestors().OfType<Control>().Any(root => States.TryGetValue(root, out var state) && state.From is not null) == true;
    }

    private static bool IsInside(object? element) => (element as ILogical)?.FindLogicalAncestorOfType<VBUserControl>(includeSelf: true) is not null;

    // The nearest, as an MDI child's controls are inside its parent's window too.
    private static IRuntimeFormView? FormOf(object? element) => (element as ILogical)?.GetSelfAndLogicalAncestors().OfType<IRuntimeFormView>()
        .FirstOrDefault(view => view.Context.Program is not null);

    internal static void Attach(Control root)
    {
        root.AddHandler(InputElement.LostFocusEvent, (_, e) =>
        {
            if (e is FocusChangedEventArgs moved && !IsInside(root) && Takes(moved))
                Lost(moved, root);
        }, RoutingStrategies.Bubble, handledEventsToo: true);
        root.AddHandler(InputElement.GotFocusEvent, (_, e) =>
        {
            if (e is not FocusChangedEventArgs moved || IsInside(root) || Got(moved, root) || IsSuperseded(moved))
                return;
            if (States.TryGetValue(FormOf(moved.NewFocusedElement) as Control ?? root, out var state))
                (state.Inside, state.Entered, state.From) = ([], false, null);
        }, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    // The focus has gone nowhere, or is on its way. A control that was hidden or disabled has its LostFocus. One whose window lost the
    // focus has it only when another of the program's forms takes it, from Leave.
    private static void Lost(FocusChangedEventArgs moved, Control root)
    {
        var form = FormOf(moved.OldFocusedElement);
        var state = States.GetOrCreateValue(form as Control ?? root);
        if (ReferenceEquals(state.Seen, moved))
            return;
        state.Seen = moved;
        var from = form is null ? state.From ?? Path(moved.OldFocusedElement) : At(form, state);
        if (moved.NewFocusedElement is not null)
        {
            state.From = from;
            return;
        }
        state.From = null;
        var to = from.TakeWhile(c => c is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true }).ToList();
        var view = form as Control ?? root;
        if (to.Count == from.Count || !view.IsEffectivelyVisible || !view.IsEffectivelyEnabled || form?.FocusMoved(to.FirstOrDefault()) == false)
            return;
        state.Inside = to is [VBUserControl, ..] ? to : [];
        // A UserControl that's hidden has its own events first, and the control that had the focus in it has its LostFocus last (measured).
        var hidden = from[..(to.Count + 1)];
        Raise(form, hidden, to);
        if (hidden.Count < from.Count)
            PressOrder.Raise(from[^1], () => from[^1].ExecuteSub(ComponentBaseClass.LostFocusEvent));
    }

    /// <summary>Takes the focus on to where VB6 has it in a UserControl, and raises the events of the whole move. False for a move that
    /// has nothing to do with one. The control's own handler calls it, and then <paramref name="root"/>'s.</summary>
    internal static bool Got(FocusChangedEventArgs moved, Control? root = null)
    {
        if (!Takes(moved))
            return false;
        var form = FormOf(moved.NewFocusedElement);
        if ((form as Control ?? root) is not { } key)
            return true;
        var state = States.GetOrCreateValue(key);
        // A menu never has the focus in VB6: the events come when it goes on from there, if they do.
        if (ReferenceEquals(state.Seen, moved) || IsSuperseded(moved) || moved.NewFocusedElement is VBMenu)
            return true;
        state.Seen = moved;
        var from = form is null ? state.From ??= Path(moved.OldFocusedElement) : At(form, state);
        if (moved.NewFocusedElement is VBUserControl entered)
        {
            // Where it was, if it's in there already or comes back with its form.
            var last = from.Count == 0 ? state.Inside : from;
            var inner = last.IndexOf(entered) is >= 0 and var at && at < last.Count - 1 && FocusMoves.CanTake(last[^1]) ? last[^1] : FirstStop(entered);
            // Not by what Focus says: an editable ComboBox gives the focus on to its own text box, and says False.
            inner?.Focus();
            if (IsSuperseded(moved))
                return true;
        }
        state.From = null;
        var to = Path(moved.NewFocusedElement);
        state.Inside = to is [VBUserControl, ..] ? to : [];
        if (form?.FocusMoved(to.FirstOrDefault()) != false)
            Raise(form, from, to, state);
        return true;
    }

    /// <summary>The form is unloading. The focus leaves the UserControl it's in, whose own two events run, but not the others (measured).
    /// One inside another wasn't measured.</summary>
    internal static async Task Unloading(IRuntimeFormView form)
    {
        if (form.FocusedControl is not VBUserControl control || PathTo(form, control, out _).OfType<VBUserControl>().Count() != 1)
            return;
        await control.Context!.ControlEvent("UserControl_LostFocus");
        await control.Context.ControlEvent("UserControl_ExitFocus");
    }

    // Something on the way here, a ComboBox's own text box say, has moved the focus on, and that move has been seen to.
    private static bool IsSuperseded(FocusChangedEventArgs moved) => moved.NewFocusedElement is Control control
        && TopLevel.GetTopLevel(control)?.FocusManager?.GetFocusedElement() is { } now && !ReferenceEquals(now, control);

    // The controls whose GotFocus has been raised, from the form's own going in.
    private static List<Control> At(IRuntimeFormView form, State state) => form.FocusedControl is not { } control ? []
        : state.Inside.Count > 0 && ReferenceEquals(state.Inside[0], control) ? state.Inside : [control];

    private static List<Control> PathTo(IRuntimeFormView form, VBUserControl control, out State state)
    {
        state = States.GetOrCreateValue((Control)form);
        return state.Inside.Count > 0 && ReferenceEquals(state.Inside[0], control) ? state.Inside : [control];
    }

    /// <summary>Another of the program's forms takes the focus from <paramref name="control"/>.</summary>
    internal static void Leave(IRuntimeFormView form, VBUserControl control) => Raise(form, PathTo(form, control, out _), []);

    /// <summary>The same for another MDI child, but that what the UserControl raises inside comes with the returned action.</summary>
    internal static Action LeaveForAnotherChild(IRuntimeFormView form, VBUserControl control)
    {
        var path = PathTo(form, control, out _);
        Raise(form, [control], [], inside: false);
        return () => Raise(form, path, [], outside: false);
    }

    /// <summary><paramref name="form"/> is about to be the active one: a UserControl that has its focus, or is about to as
    /// <paramref name="first"/>, is entered before anything else.</summary>
    internal static void Entering(IRuntimeFormView form, Control? first = null)
    {
        if (form.FocusedControl is not null || (first ?? form.ActiveControl) is not VBUserControl { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } control)
            return;
        var path = PathTo(form, control, out var state);
        while (first is not null && path[^1] is VBUserControl last && FirstStop(last) is { } next)
            path = [.. path, next];
        var loaded = WhileLoaded(form);
        for (var i = path.Count - 1; i >= 0; i--)
            if (path[i] is VBUserControl uc && !UserControlMembers.Windowless(uc))
                uc.ExecuteSubIf("UserControl_EnterFocus", null, loaded);
        state.Entered = true;
    }

    /// <summary>The form is the active one again, and <paramref name="control"/> has its focus.</summary>
    internal static void Return(IRuntimeFormView form, VBUserControl control)
    {
        if (ReferenceEquals(form.FocusedControl, control))
            return;
        var path = PathTo(form, control, out var state);
        if (form.FocusMoved(control))
            Raise(form, [], path, state);
    }

    /// <summary>The stops for Tab a form, or a UserControl, has of its own, in order.</summary>
    internal static IEnumerable<Control> Stops(FormControls? controls) => (controls?.All ?? [])
        .Where(c => (!UserControlMembers.IsUserControl(c) || UserControlMembers.HasTabStop(c))
            && c is not (VBLabel or VBFrame or VBProgressBar or VBStatusBar or VBMenu) && TabOrder.GetTabStop(c)
            && c is { Focusable: true, IsEffectivelyEnabled: true } && UserControlKeys.Shows(c))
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

    // Whether the form is still the one it was: it hasn't unloaded, or unloaded and loaded again.
    private static Func<bool> WhileLoaded(IRuntimeFormView? form)
    {
        var instance = form?.Context.FormInstance;
        var unloads = instance?.FormUnloads;
        return () => instance?.FormUnloads == unloads;
    }

    // Every event of a move is raised, whatever a handler of one of them does: a move it makes itself raises its own after them (measured).
    // Only the form's unloading stops them.
    private static void Raise(IRuntimeFormView? form, List<Control> from, List<Control> to, State? state = null, bool inside = true, bool outside = true)
    {
        var entered = state?.Entered == true;
        if (state is not null)
            state.Entered = false;
        var same = 0;
        while (same < from.Count && same < to.Count && ReferenceEquals(from[same], to[same]))
            same++;
        if (same == from.Count && same == to.Count)
            return;
        var loaded = WhileLoaded(form);
        void Own(VBUserControl control, string name) => control.ExecuteSubIf(name, null, loaded);

        PressOrder.Raise(form as Control, () =>
        {
            using var together = form?.Context.Events.Together();
            for (var i = to.Count - 1; i >= same && !entered; i--)
                if (to[i] is VBUserControl uc && !UserControlMembers.Windowless(uc))
                    Own(uc, "UserControl_EnterFocus");

            for (var i = from.Count - 1; i >= 0 && i >= Math.Min(same, from.Count - 1); i--)
            {
                if (from[i] is VBUserControl uc)
                {
                    if (i == from.Count - 1 && inside)
                        Own(uc, "UserControl_LostFocus");
                    if (i < same)
                        break;
                    if (inside)
                        Own(uc, "UserControl_ExitFocus");
                }
                else if (i < same)
                    break;
                if (i > 0 || outside)
                    from[i].ExecuteSubIf(ComponentBaseClass.LostFocusEvent, loaded);
            }

            for (var i = same; i < to.Count; i++)
            {
                to[i].ExecuteSubIf(ComponentBaseClass.GotFocusEvent, loaded);
                if (to[i] is VBUserControl uc && UserControlMembers.Windowless(uc))
                    Own(uc, "UserControl_EnterFocus");
            }
            if (to.Count > 0 && to[^1] is VBUserControl last)
                Own(last, "UserControl_GotFocus");
        });
    }
}
