using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.BuiltinControls;

internal static class TextBoxKeyEvents
{
    internal static void Attach()
    {
        InputElement.KeyDownEvent.AddClassHandler<VBTextBox>(
            (box, e) => Raise(box, e, ComponentBaseClass.KeyDownEvent), RoutingStrategies.Tunnel);
        InputElement.KeyUpEvent.AddClassHandler<VBTextBox>(
            (box, e) => Raise(box, e, ComponentBaseClass.KeyUpEvent), RoutingStrategies.Tunnel);
    }

    private static void Raise(VBTextBox box, KeyEventArgs e, EventClass ev)
    {
        if (e.Handled || !AttachedEvents.OwnsThePointerEvent(box, e.Source))
            return;
        var code = TextBoxKeyCode(e);
        if (e.Key == Key.Tab)
        {
            // A Tab whose KeyDown was sent sends its KeyUp too, though Ctrl went up first.
            if (box.TabIsDown && ev == ComponentBaseClass.KeyUpEvent)
                code = 9;
            box.TabIsDown = code == 9 && ev == ComponentBaseClass.KeyDownEvent;
        }
        if (code == 0)
            return;
        var shift = (e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 1 : 0)
                    | (e.KeyModifiers.HasFlag(KeyModifiers.Control) ? 2 : 0)
                    | (e.KeyModifiers.HasFlag(KeyModifiers.Alt) ? 4 : 0);
        Deliver(box, ev, code, shift, _ => { });
    }

    internal static int TextBoxKeyCode(KeyEventArgs e) => (e.KeyModifiers, e.Key) switch
    {
        (KeyModifiers.Control or KeyModifiers.Shift, Key.Enter) => 13,
        (KeyModifiers.Shift, Key.Escape) => 27,
        (KeyModifiers.Control, Key.Tab) => 9,
        // The #2325 TextBox sweep records these Windows key codes independently of the typed character.
        (KeyModifiers.None or KeyModifiers.Shift or KeyModifiers.Control or KeyModifiers.Alt, _) => e.Key switch
        {
            Key.OemSemicolon => 186, Key.OemPlus => 187, Key.OemComma => 188, Key.OemMinus => 189,
            Key.OemPeriod => 190, Key.OemQuestion => 191, Key.OemTilde => 192,
            Key.OemOpenBrackets => 219, Key.OemPipe => 220, Key.OemCloseBrackets => 221,
            Key.OemQuotes => 222, Key.Oem8 => 223,
            _ => KeyCode(e),
        },
        _ => KeyCode(e),
    };

    internal static int KeyCode(KeyEventArgs e)
    {
        if (e.KeyModifiers is not (KeyModifiers.None or KeyModifiers.Shift or KeyModifiers.Control or KeyModifiers.Alt)
            && e.Key is not (Key.K or Key.A or Key.X or Key.Back or Key.Delete or Key.Left or Key.F2
                or Key.LeftShift or Key.RightShift or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt))
            return 0;
        // #2325's console keyboard sweep (issuecomment-6454480155), native and p-code alike.
        // The form arbitrates Enter/Esc first (#4371); Tab still needs navigation arbitration.
        return e.Key switch
        {
            >= Key.A and <= Key.Z => 65 + e.Key - Key.A,
            >= Key.D0 and <= Key.D9 => 48 + e.Key - Key.D0,
            >= Key.NumPad0 and <= Key.NumPad9 when e.KeyModifiers == KeyModifiers.None => 96 + e.Key - Key.NumPad0,
            >= Key.F1 and <= Key.F12 when e.Key != Key.F10
                && !(e.Key == Key.F4 && e.KeyModifiers.HasFlag(KeyModifiers.Alt)) => 112 + e.Key - Key.F1,
            Key.Space when !e.KeyModifiers.HasFlag(KeyModifiers.Alt) => 32,
            Key.Enter when e.KeyModifiers == KeyModifiers.None => 13,
            Key.Escape when e.KeyModifiers == KeyModifiers.None => 27,
            Key.Back => 8, Key.Insert => 45, Key.Delete => 46,
            Key.Home => 36, Key.End => 35, Key.PageUp => 33, Key.PageDown => 34,
            Key.Left => 37, Key.Up => 38, Key.Right => 39, Key.Down => 40, Key.Clear => 12,
            Key.Decimal when e.KeyModifiers == KeyModifiers.None => 110,
            Key.Add when (e.KeyModifiers & ~KeyModifiers.Shift) == KeyModifiers.None => 107,
            Key.Subtract when (e.KeyModifiers & ~KeyModifiers.Shift) == KeyModifiers.None => 109,
            Key.Multiply when (e.KeyModifiers & ~KeyModifiers.Shift) == KeyModifiers.None => 106,
            Key.Divide when (e.KeyModifiers & ~KeyModifiers.Shift) == KeyModifiers.None => 111,
            Key.NumLock when e.KeyModifiers == KeyModifiers.None => 144,
            Key.LeftShift or Key.RightShift => 16,
            Key.LeftCtrl or Key.RightCtrl => 17,
            Key.LeftAlt or Key.RightAlt => 18,
            _ => 0,
        };
    }

    // The module that declares the control, whose handlers and KeyPreview hear its keys. One placed in a UserControl belongs to the
    // form, or the UserControl, that UserControl is on (#7939). Where none declares it, the nearest.
    private static (IModuleExecutionRoot? Root, bool Declares) ModuleOf(Control box)
    {
        var name = VBProps.GetName(box) ?? "";
        IModuleExecutionRoot? nearest = null;
        foreach (var root in box.GetLogicalAncestors().OfType<IModuleExecutionRoot>())
        {
            nearest ??= root;
            var context = root is VBUserControl control ? control.Context : (root as IFormView)?.Context;
            if (context is not null && context.ExecutionContext.TryInspectVariable(context.InstanceEnv, name, out var declared)
                && (ReferenceEquals(declared.Value, box) || declared.Value is ControlArrayGroup group && group.Elements.Values.Contains(box)))
                return (root, true);
        }
        return (nearest, false);
    }

    /// <summary>The form's handler first, where it has KeyPreview, and then the control's.</summary>
    /// <param name="changed">Called when a handler gives the code back as another, even if a later one changes it back.</param>
    internal static void Deliver(Control box, EventClass ev, int code, int? shift, Action<int> completed, Action? changed = null)
    {
        var module = ModuleOf(box);
        DeliverToForm(module.Root, ev, code, shift, result =>
        {
            var next = ev == ComponentBaseClass.KeyPressEvent || ev == ComponentBaseClass.KeyDownEvent && result == 0 ? result : code;
            if (next != code)
                changed?.Invoke();
            DeliverToControl(box, module, ev, next, shift, completed, changed);
        });
    }

    /// <summary>The control's own handlers alone, and those of a WithEvents variable.</summary>
    internal static void DeliverToControl(Control box, EventClass ev, int code, int? shift, Action<int> completed) =>
        DeliverToControl(box, ModuleOf(box), ev, code, shift, completed, null);

    /// <summary>The form's handler alone, and nobody where it hasn't got KeyPreview.</summary>
    internal static void DeliverToForm(Control box, EventClass ev, int code, int? shift, Action<int> completed) =>
        DeliverToForm(ModuleOf(box).Root, ev, code, shift, completed);

    private static void DeliverToForm(IModuleExecutionRoot? root, EventClass ev, int code, int? shift, Action<int> completed)
    {
        if (root is AvaloniaObject previewing && AttachedProperties.GetKeyPreview(previewing))
        {
            IReadOnlyList<Vb6Value> args = shift is { } mask
                ? [new Vb6Value(code), new Vb6Value(mask)] : [new Vb6Value(code)];
            root.ExecuteKeyboardEvent($"Form_{ev.Name}", args, 0, completed);
        }
        else
            completed(code);
    }

    private static void DeliverToControl(Control box, (IModuleExecutionRoot? Root, bool Declares) module, EventClass ev, int code, int? shift, Action<int> completed, Action? changed)
    {
        if (code == 0)
        {
            completed(0);
            return;
        }
        var handlers = ControlEvents.Handlers(box, module.Root, ev.Name);
        Next(0, code);

        void Next(int i, int current)
        {
            if (i == handlers.Count)
            {
                completed(current);
                return;
            }
            var handler = handlers[i];
            if (!handler.Root.Handles(handler.Name))
            {
                Next(i + 1, current);
                return;
            }
            var args = new List<Vb6Value>();
            if (handler.Own && VBProps.GetIndex(box) is { } index)
                args.Add(new Vb6Value(index));
            var writable = args.Count;
            args.Add(new Vb6Value(current));
            if (shift is { } mask)
                args.Add(new Vb6Value(mask));
            // Which module a control made at run time belongs to isn't certain in a UserControl: its handler runs, unheeded.
            if (!module.Declares && handler.Root is VBUserControl)
            {
                handler.Root.ExecuteSub(handler.Name, args);
                Next(i + 1, current);
                return;
            }
            handler.Root.ExecuteKeyboardEvent(handler.Name, args, writable, result =>
            {
                if (result != current)
                    changed?.Invoke();
                Next(i + 1, result);
            });
        }
    }

    internal static bool HasNonAscii(string text) => text.Any(character => character > 127);

    // The first half of an emoji, until the second arrives: Windows sends each as input of its own. No handler runs between them.
    private static (Control Target, char High)? firstHalf;

    /// <summary>
    /// Raises KeyPress for each character of the input, with its code in the program's ANSI code page, and types what comes of it
    /// (#7939): nothing for 0, the character of a code a handler chose, and otherwise what was typed, whatever its code reads as.
    /// Each half of an emoji raises a KeyPress, as in VB6. The emoji, which VB6 can't type, goes in whole unless either is set to 0.
    /// </summary>
    /// <param name="deliver">Raises one KeyPress: the code, what to call when a handler changes it, and what to call with the result.</param>
    /// <param name="type">Types text into the control, or null for a form with no control to type into.</param>
    internal static void DeliverText(Control target, TextInputEventArgs e, Action<int, Action, Action<int>> deliver, Action<string>? type)
    {
        if (e.Text is not { Length: > 0 } text)
            return;
        var ansi = VB6BuiltIns.AnsiText();
        var held = firstHalf;
        firstHalf = null;
        if (type is not null)
        {
            // #1509: multibyte KeyAscii is unmeasured. Leave the entire input to the host as before.
            if (!ansi.IsSingleByte && HasNonAscii(text))
                return;
            e.Handled = true;
        }
        if (text is [var half] && char.IsSurrogate(half))
        {
            if (char.IsHighSurrogate(half))
            {
                firstHalf = (target, half);
                return;
            }
            if (held is not { } first || !ReferenceEquals(first.Target, target))
                return;
            text = new string([first.High, half]);
        }
        for (var i = 0; i < text.Length; i++)
        {
            var unit = text[i];
            if (type is null)
            {
                // A form with no focused control has no text effect and still leaves control characters to its key route.
                if (unit >= ' ' && (ansi.IsSingleByte || unit <= 127))
                    deliver(VB6BuiltIns.AscInCodePage(unit, ansi), () => { }, _ => { });
            }
            else if (char.IsSurrogatePair(text, i))
            {
                var pair = text.Substring(i++, 2);
                var (left, refused) = (2, false);
                foreach (var one in pair)
                    deliver(VB6BuiltIns.AscInCodePage(one, ansi), () => { }, result =>
                    {
                        refused |= result == 0;
                        if (--left == 0 && !refused)
                            type(pair);
                    });
            }
            else
            {
                var changed = false;
                deliver(VB6BuiltIns.AscInCodePage(unit, ansi), () => changed = true, result =>
                {
                    if ((changed ? ReplacementText(result, ansi) : unit.ToString()) is { } typed)
                        type(typed);
                });
            }
        }
    }

    internal static string? ReplacementText(int ascii, Encoding? ansi = null)
    {
        if (ascii == 0)
            return null;
        ansi ??= VB6BuiltIns.AnsiText();
        if (ascii is < 0 or > 127)
        {
            // #1509: multibyte KeyAscii replacements keep their existing refusal.
            if (!ansi.IsSingleByte)
                throw new NotImplementedException("Non-ASCII KeyAscii conversion is not implemented (#8372)");
            ascii &= 0xff;
            if (ascii < 32)
                return null;
        }
        return VB6BuiltIns.ChrInCodePage(ascii, ansi);
    }
}
