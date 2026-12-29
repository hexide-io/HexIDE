using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.AvaloniaInterop;

/// <summary>
/// Asks a control's <c>Validate</c> before a person moves away from it (#7947). Measured with real input, SP6, native and p-code
/// alike (docs/vb6-fidelity-oracle/validate-and-leaving-a-control.md):
/// <list type="bullet">
/// <item><b>What asks:</b> a press of any button on any control, one that takes no focus included, Tab, an arrow and an access
/// key. <c>SetFocus</c>, Enter on a Default button, Esc on a Cancel one, a menu's shortcut, going to another form or program and
/// closing the form don't. Nor does a press on the form itself, or where a Shape, a Line or a disabled control is.</item>
/// <item><b>Who is asked:</b> the last control that took the focus with CausesValidation True, though the focus may have gone on
/// to one with False. Going back to that control asks nothing, and so does going to one with False. Leaving a UserControl asks
/// the control inside it first, and then the UserControl.</item>
/// <item><b>Cancel:</b> the target has no event at all, and the focus goes back to the control that was asked, even when it had
/// already gone on to one with CausesValidation False.</item>
/// </list>
/// VB6 stops at the handler, so a press waits for it whatever it does. Here a handler can wait at a MsgBox or a breakpoint, or for
/// one already running, while the window goes on taking input. So the press is kept back until the answer, and then goes to its
/// target.
/// </summary>
internal static class FocusMoves
{
    // One per form, and one per UserControl for the controls inside it: who is asked when the focus next moves on.
    private sealed class Scope
    {
        internal Control? Asked;
    }

    // One per form's window or MDI child: the press or key that is asking now.
    private sealed class Moves
    {
        /// <summary>A Validate has yet to answer. Until it does, no other press or key moves the focus.</summary>
        internal bool Asking;
        /// <summary>The press going through is refused, or kept back, until its release has gone by too.</summary>
        internal bool Refused;
        /// <summary>The last press seen here, as one can reach this twice: from a control that takes it early, and by the root.</summary>
        internal PointerPressedEventArgs? Seen;
        /// <summary>The press that is asking, kept for its target, and its release. A key that asks has none.</summary>
        internal PointerPressedEventArgs? Press;
        internal PointerReleasedEventArgs? Release;
        /// <summary>Another press came while a Validate had yet to answer. It does nothing, and nor does its release.</summary>
        internal bool Another;
        /// <summary>A refused press's button is still down, so its release is refused too, whatever is asked meanwhile.</summary>
        internal bool Down;
        /// <summary>The button was let go where the form couldn't see it, as over a MsgBox.</summary>
        internal bool ReleaseLost;
        /// <summary>A move that was allowed is going through, so it isn't asked about again.</summary>
        internal bool Allowed;
    }

    private static readonly ConditionalWeakTable<VBWindowContext, Scope> Scopes = new();
    private static readonly ConditionalWeakTable<Control, Moves> Views = new();

    /// <summary>Whether <paramref name="control"/> must raise nothing for the press or release going through, as a Validate
    /// refused it or has yet to answer.</summary>
    internal static bool IsPressRefused(Control control) =>
        ViewOf(control) is Control view && Views.TryGetValue(view, out var moves) && moves.Refused;

    /// <summary>A box or a modal form has taken the input of <paramref name="view"/>: a button still down is let go there.</summary>
    internal static void InputTaken(Control view)
    {
        if (Views.TryGetValue(view, out var moves) && moves is { Asking: true, Release: null })
            moves.ReleaseLost = true;
        foreach (var held in view.GetVisualDescendants().OfType<IHeldControl>().ToArray())
            held.LetGo();
    }

    internal static void Attach(Control root)
    {
        root.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
        {
            if (Owner(root, e) is { } moves)
                Pressed(root, moves, e);
        }, RoutingStrategies.Tunnel);
        root.AddHandler(InputElement.PointerReleasedEvent, (_, e) =>
        {
            if (Owner(root, e) is not { Refused: true, Allowed: false } moves)
                return;
            if (moves.Another)
                moves.Another = false;
            else
            {
                moves.Down = false;
                if (moves is { Asking: true, ReleaseLost: false })
                    moves.Release ??= e;
            }
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
        root.AddHandler(InputElement.PointerReleasedEvent, (_, e) =>
        {
            if (Owner(root, e) is { Asking: false } moves)
                moves.Refused = false;
        }, RoutingStrategies.Bubble, handledEventsToo: true);
        root.AddHandler(InputElement.LosingFocusEvent, (_, e) =>
        {
            if (Owner(root, e) is { Allowed: false } moves)
                Leaving(moves, e);
            // A move inside one control has no events, and what it does cause, as an arrow in a ComboBox's open list its Click, isn't to be held.
            if (e.NavigationMethod is NavigationMethod.Tab or NavigationMethod.Directional
                && !ReferenceEquals(ControlAt(e.OldFocusedElement), ControlAt(e.NewFocusedElement)))
                PressOrder.HoldMove();
        }, RoutingStrategies.Bubble);
        root.AddHandler(InputElement.GettingFocusEvent, (_, e) => TakeLeftFrame(e.NewFocusedElement as Control), RoutingStrategies.Bubble, handledEventsToo: true);
        root.AddHandler(InputElement.GotFocusEvent, (_, e) =>
        {
            // Whoever has the focus now, which is not this event's own control once a GotFocus handler has moved it on.
            // A menu giving it back is no move: VB6's never took it.
            if (Owner(root, e) is not null && Focused(root) is { } control && !VBMenuBar.GivesBack(control, e.OldFocusedElement))
                foreach (var (context, member) in Memberships(control))
                    if (AttachedProperties.GetCausesValidation(member))
                        Scopes.GetOrCreateValue(context).Asked = member;
        }, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    // Avalonia draws a frame around a control that Tab goes to, and takes it away as the control loses the focus. A LostFocus that gives the
    // focus back comes in the middle of that: the control gets its frame when it has lost the focus already, and keeps it. The next Tab to it
    // added the same frame again, which Avalonia refuses, and that ended the program, and HexIDE with it (Avalonia's #22727). A control
    // that is only about to get the focus has no frame of its own yet, so one that's there is left over.
    private static void TakeLeftFrame(Control? next)
    {
        if (next is null || AdornerLayer.GetAdornerLayer(next) is not { } layer)
            return;
        for (var i = layer.Children.Count - 1; i >= 0; i--)
            if (AdornerLayer.GetAdornedElement(layer.Children[i]) is { } framed && (framed == next || framed.TemplatedParent == next))
                layer.Children.RemoveAt(i);
    }

    // The form that answers for an event passing through this root, if it's this one. A UserControl's contents have a root of their
    // own inside the form's, which answers for them. An MDI child's window is inside its parent's, and answers for itself.
    private static Moves? Owner(Control root, RoutedEventArgs e) => root.FindLogicalAncestorOfType<VBUserControl>() is null
        && ViewOf(root) is { } view && ((e.Source as Visual)?.FindAncestorOfType<IFormView>(includeSelf: true) ?? view) == view
            ? Views.GetOrCreateValue((Control)view) : null;

    /// <summary>For a control that acts on a press before it reaches the form's root: asks first, and says whether the control may
    /// go on with it.</summary>
    internal static bool MayPress(Control control, PointerPressedEventArgs e)
    {
        if (ViewOf(control) is not Control view)
            return true;
        var moves = Views.GetOrCreateValue(view);
        Pressed(control, moves, e);
        return !moves.Refused;
    }

    internal static IFormView? ViewOf(Control control) => control.FindLogicalAncestorOfType<IFormView>(includeSelf: true);

    private static void Pressed(Control root, Moves moves, PointerPressedEventArgs e)
    {
        if (moves.Allowed || ReferenceEquals(moves.Seen, e))
            return;
        moves.Seen = e;
        if (moves.Asking)
        {
            (moves.Refused, moves.Another) = (true, true);
            e.Handled = true;
            return;
        }
        (moves.Refused, moves.Another, moves.Down) = (false, false, false);
        if (e.GetCurrentPoint(root).Properties.PointerUpdateKind is not (PointerUpdateKind.LeftButtonPressed
                or PointerUpdateKind.RightButtonPressed or PointerUpdateKind.MiddleButtonPressed)
            || ControlAt(e.Source) is not { } target || AskedFor(target, Focused(root)) is not { Count: > 0 } asked)
            return;
        (moves.Press, moves.Release, moves.ReleaseLost) = (e, null, false);
        var goesOn = false;
        Ask(moves, asked, late =>
        {
            if (late)
                Replay(moves, target);
            else
                goesOn = true;
        });
        if (goesOn)
        {
            moves.Press = null;
            return;
        }
        (moves.Refused, moves.Down) = (true, true);
        e.Handled = true;
    }

    // The press a late answer allows. While the button is still down, or was let go on the form, it goes to its target as it would
    // have. Let go where the form couldn't see it, it can't be ended there, so the target has its MouseDown and the focus alone,
    // which is what VB6 gives after a MsgBox (measured).
    private static void Replay(Moves moves, Control target)
    {
        var (press, release) = (moves.Press!, moves.Release);
        (moves.Press, moves.Release, moves.Refused, moves.Down) = (null, null, false, false);
        // One the handler disabled still has its mouse events, without the focus, as when the answer comes at once.
        if (!target.IsAttachedToVisualTree())
            return;
        if (release is null && (moves.ReleaseLost || press.Pointer.Captured is null))
        {
            // The focus first, with its events held: the target is the active control already in its MouseDown.
            using (PressOrder.Hold())
            {
                if (target.Focusable)
                    target.Focus();
                AttachedEvents.RaiseMouse(target, press, ComponentBaseClass.MouseDownEvent, target);
            }
            return;
        }
        GoOn(moves, () =>
        {
            foreach (var input in new RoutedEventArgs?[] { press, release })
                if (input?.Source is Interactive source)
                {
                    input.Handled = false;
                    source.RaiseEvent(input);
                }
            // The button is up, and Windows' own release has gone by, so nothing else lets the pointer go.
            release?.Pointer.Capture(null);
        });
    }

    private static void GoOn(Moves moves, Action move)
    {
        moves.Allowed = true;
        try
        {
            move();
        }
        finally
        {
            moves.Allowed = false;
        }
    }

    internal static bool CanTake(Control target) =>
        target is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } && target.IsAttachedToVisualTree();

    // Tab, an arrow and an access key move the focus by these two methods. SetFocus gives neither, and a press has been asked
    // about already. The handler may move the focus itself, so the move is stopped and made again once it's allowed.
    private static void Leaving(Moves moves, FocusChangingEventArgs e)
    {
        if (e.NavigationMethod is not (NavigationMethod.Tab or NavigationMethod.Directional)
            || ControlAt(e.NewFocusedElement) is not { } target || ControlAt(e.OldFocusedElement) is not { } from
            || ReferenceEquals(target, from))
            return;
        var asked = AskedFor(target, from);
        if (asked.Count == 0 && !moves.Asking)
            return;
        e.TryCancel();
        if (moves.Asking)
            return;
        var (next, method, keys) = (e.NewFocusedElement!, e.NavigationMethod, e.KeyModifiers);
        Ask(moves, asked, _ => GoOn(moves, () =>
        {
            if (CanTake(target))
                next.Focus(method, keys);
        }));
    }

    /// <summary>A person's move to <paramref name="target"/> that is more than a change of focus, as a button's access key, which
    /// clicks it first: <paramref name="then"/> runs if every Validate allows it, now or once it has answered.</summary>
    internal static void ByUser(Control target, Action then)
    {
        if (ViewOf(target) is not Control view)
            then();
        else if (Views.GetOrCreateValue(view) is { Asking: false } moves)
            Ask(moves, AskedFor(target, Focused(target)), _ => GoOn(moves, then));
    }

    /// <summary>A form's ValidateControls: asks whoever a move would, and says whether it refused.</summary>
    internal static async Task<bool> Refuses(VBWindowContext form)
    {
        foreach (var (control, handler) in AskedIn(form))
            if (ContextOf(handler.Root) is { } context && await context.ExecuteValidateAsync(handler.Name, Arguments(control, handler)))
            {
                // As SetFocus's, the events of the focus going back come after the handler that called this (measured).
                using var posting = form.Events.Posting();
                ReturnTo(control);
                return true;
            }
        return false;
    }

    /// <summary>
    /// Runs <paramref name="change"/>, which may take the focus from the control that has it: its <c>Enabled</c> or <c>Visible</c>, a
    /// container's, or its <c>Unload</c> (#7978). The focus then goes on inside the statement, to the next control in the tab order that
    /// can have it, and round to the first. With none, no control is active and the form has the focus, until a change makes a control
    /// able to have it: that one gets it, TabStop or not, the first in the order where a container brings several. LostFocus and GotFocus
    /// come after the running handler, and an unloaded control has no LostFocus (measured, SP6, native and p-code;
    /// docs/vb6-fidelity-oracle/setfocus.md).
    /// </summary>
    /// <remarks>
    /// Only the case where nothing else has a say: the form is the active one and no MDI form or child, and there is no Validate to ask.
    /// Those have rules of their own in VB6. They, and a UserControl with the focus, are left as they were.
    /// </remarks>
    internal static T Changing<T>(Control changed, Func<T> change, bool unload = false)
    {
        if (changed.FindLogicalAncestorOfType<IFormView>() is not VBFormRuntime { IsShown: true, HeldBy: null } form
            || form.Context is not { IsMdiForm: false, Program: { } program } context || !ReferenceEquals(program.ActiveForm, context.FormInstance)
            || !ReferenceEquals(Memberships(changed).FirstOrDefault().Context, context) || AskedIn(context).Count > 0)
            return change();
        if (form.ActiveControl is not { } from)
        {
            var made = change();
            if (!unload && form.ActiveControl is null && Focused(form) is null && Order(form.Context, c => c == changed || changed.IsLogicalAncestorOf(c)).FirstOrDefault() is { } able)
                using (context.Events.Posting())
                {
                    context.BlurForm();
                    able.Focus();
                }
            return made;
        }
        if (from != changed && !changed.IsLogicalAncestorOf(from) || from is VBUserControl || !ReferenceEquals(Focused(from), from)
            || !ReferenceEquals(Memberships(from).FirstOrDefault().Context, context))
            return change();

        // An unloaded control has no place in the order to go on from.
        var next = unload ? NextStop(from) : null;
        var hold = PressOrder.Hold();
        try
        {
            T done;
            using (unload ? PressOrder.Drop() : null)
            {
                done = change();
                if (unload)
                    form.BlurControl();
            }
            if (unload || !CanKeep(from))
            {
                if ((next ?? NextStop(from)) is { } target)
                    using (context.Events.Posting())
                        target.Focus();
                else
                {
                    form.LoseActiveControl();
                    PressOrder.Raise(from, () => context.FocusFormWithoutControl());
                }
            }
            return done;
        }
        finally
        {
            using (context.Events.Posting())
                hold.Dispose();
        }
    }

    // The control Tab would reach: the next in the order with a stop that can have the focus, and round to the first. An option
    // button hands it to the next of its group, which has no stop of its own while another is on (measured).
    private static Control? NextStop(Control from)
    {
        if (!FormControls.TryOf(from, out var form))
            return null;
        var order = form.All.Where(c => ReferenceEquals(c, from) || TakesFocus(c) && CanKeep(c)
                && (TabOrder.GetTabStop(c) || c is VBOptionButton option && from is VBOptionButton && ReferenceEquals(option.Parent, from.Parent)))
            .OrderBy(TabOrder.Get).ToList();
        return order.Count < 2 ? null : order[(order.IndexOf(from) + 1) % order.Count];
    }

    private static IEnumerable<Control> Order(VBWindowContext context, Func<Control, bool> where) =>
        (context.FormInstance?.Controls?.All ?? []).Where(c => where(c) && TakesFocus(c) && CanKeep(c)).OrderBy(TabOrder.Get);

    // As CanTake, and in no hidden container, which Avalonia still calls visible.
    private static bool CanKeep(Control c) => CanTake(c) && UserControlKeys.Shows(c);

    private static bool TakesFocus(Control c) => c.Focusable && (!UserControlMembers.IsUserControl(c) || UserControlMembers.HasTabStop(c))
        && c is not (VBLabel or VBFrame or VBProgressBar or VBStatusBar or VBMenu);

    // Asks each in turn, and runs allowed if none refuses, saying whether the answer came late, from a handler that waited.
    private static void Ask(Moves moves, List<(Control Control, ControlEvents.Handler Handler)> asked, Action<bool> allowed)
    {
        moves.Asking = true;
        var late = false;
        // The focus events a handler causes come once the move is done, as Windows posts them (measured).
        using (PressOrder.Hold())
            Next(0);
        late = true;

        void Next(int at)
        {
            if (at == asked.Count)
            {
                moves.Asking = false;
                allowed(late);
                if (late)
                    moves.Refused = moves.Another || moves.Down;
                return;
            }
            var (control, handler) = asked[at];
            var returned = false;
            (bool Given, bool? Cancel) answer = default;
            if (ContextOf(handler.Root) is not { } context)
            {
                Next(at + 1);
                return;
            }
            context.ExecuteValidate(handler.Name, Arguments(control, handler), cancelled =>
            {
                answer = (true, cancelled);
                // Once the handler has gone, as the move follows it rather than running inside it.
                if (returned)
                    Dispatcher.UIThread.Post(() => Answered(at, cancelled), DispatcherPriority.Send);
            });
            returned = true;
            if (answer.Given)
                Answered(at, answer.Cancel);
        }

        // A handler that never finished, as after an error, refuses the move.
        void Answered(int at, bool? cancelled)
        {
            if (cancelled == false)
            {
                Next(at + 1);
                return;
            }
            moves.Asking = false;
            if (cancelled == true)
                ReturnTo(asked[at].Control);
            // A button that is still down is refused until it's let go: a box can be answered from the keyboard meanwhile. If its
            // release was lost to the box, the next press starts afresh.
            moves.Refused = moves.Another || moves.Down;
            (moves.Press, moves.Release) = (null, null);
        }
    }

    // Everyone the move leaves, in the order they are asked: the control inside each UserControl it goes out of, and then the
    // form's own, or the one inside the UserControl both are in.
    private static List<(Control Control, ControlEvents.Handler Handler)> AskedFor(Control target, Control? from)
    {
        var asked = new List<(Control, ControlEvents.Handler)>();
        var left = from is null ? [] : Memberships(from).ToList();
        var reached = Memberships(target).ToList();
        // Each form has its own: a press that comes back to one from another form, such as from the MDI form's own controls to a
        // child, asks whoever a press inside it would (measured).
        if (left.Count > 0 && reached.Count > 0 && left[^1].Context != reached[^1].Context)
            left.Clear();
        var (common, member) = left.Count == 0 ? reached.LastOrDefault() : reached.FirstOrDefault(r => left.Any(l => l.Context == r.Context));
        // A control with CausesValidation False, or no move at all: to the UserControl's own area, say, from a control inside it.
        if (common is null || !AttachedProperties.GetCausesValidation(member) || left.Any(l => l.Control == member))
            return asked;
        foreach (var scope in left.TakeWhile(l => l.Context != common).Select(l => l.Context).Append(common))
            asked.AddRange(AskedIn(scope).Where(one => !ReferenceEquals(one.Control, member)));
        return asked;
    }

    // The control a move from this form or UserControl asks, with each handler of its Validate: its own, and then any WithEvents
    // variable's, as for its other events. A CommandButton has CausesValidation and no Validate event, so a Sub of that name is no
    // handler (measured). That a later one isn't asked once one has cancelled is reasoned, not measured.
    private static List<(Control Control, ControlEvents.Handler Handler)> AskedIn(VBWindowContext context) =>
        Scopes.TryGetValue(context, out var scope) && scope.Asked is { } control and not VBCommandButton && control.IsAttachedToVisualTree()
            ? [.. ControlEvents.Handlers(control, context, "Validate").Where(h => h.Root.Handles(h.Name)).Select(h => (control, h))]
            : [];

    // What runs a root's code. A root this doesn't know is a mistake here, not a move to allow.
    private static VBWindowContext? ContextOf(IModuleExecutionRoot root) => root switch
    {
        VBWindowContext context => context,
        VBUserControl control => control.Context,
        IFormView form => form.Context,
        _ => throw new InvalidOperationException($"{root.GetType().Name} has no window context to run Validate in."),
    };

    // Validate's arguments: a control array's Index, then Cancel, False on the way in.
    private static List<Vb6Value> Arguments(Control control, ControlEvents.Handler handler) => handler.Own && VBProps.GetIndex(control) is { } index
        ? [new Vb6Value(index), new Vb6Value(false)] : [new Vb6Value(false)];

    private static void ReturnTo(Control asked)
    {
        if (!asked.IsKeyboardFocusWithin && CanTake(asked))
            asked.Focus();
    }

    /// <summary>Where a control belongs: its form, or the UserControl it is inside and then that control's own form.</summary>
    private static IEnumerable<(VBWindowContext Context, Control Control)> Memberships(Control control)
    {
        for (var member = control; ;)
        {
            if ((ControlEvents.DeclaringRoot(member) ?? member.FindLogicalAncestorOfType<IModuleExecutionRoot>()) is not { } root
                || ContextOf(root) is not { } context)
                yield break;
            yield return (context, member);
            if (root is not VBUserControl outer)
                yield break;
            member = outer;
        }
    }

    private static Control? Focused(Control root) => ControlAt(TopLevel.GetTopLevel(root)?.FocusManager?.GetFocusedElement());

    // The innermost control the program has at an element. A Shape, a Line and a menu are none here: a press there is the
    // form's (measured).
    private static Control? ControlAt(object? element)
    {
        // A ComboBox's open list is in a window of its own, or in a layer over the form's, which its Popup owns.
        for (var at = element as Visual; at is not null;
             at = at is PopupRoot or OverlayPopupHost ? ((Control)at).Parent as Visual : at.GetVisualParent())
            if (at is Control control and not (VBShape or VBLine or VBMenu) && VBProps.GetName(control) is not null
                && (FormControls.TryOf(control, out _) || VBProps.GetAddedAtRunTime(control)))
                return control;
        return null;
    }
}
