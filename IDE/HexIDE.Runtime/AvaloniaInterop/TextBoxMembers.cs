using System;
using System.Globalization;
using System.Runtime.CompilerServices;
using Avalonia.Controls;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.AvaloniaInterop;

/// <summary>
/// A TextBox's selection at run time: SelStart, SelLength and SelText (#1150). Measured on vb6.exe, native and p-code
/// agreeing (the oracle's "A TextBox's selection"):
/// <list type="bullet">
/// <item>SelStart and SelLength are Longs and SelText a String. A CR LF counts as two characters, as it is two in Text.</item>
/// <item>Setting SelStart drops the selection, and setting Text puts the caret at 0, unless it's the text that's there. A SelStart past the end is the end,
/// and a SelLength past the end runs to it, both with no error. A negative one is 380, and Null is 94; the selection is
/// left as it was.</item>
/// <item>Setting SelText replaces the selection, or inserts at the caret, and leaves the caret after what it put in.
/// It is code's, so a Locked box takes it.</item>
/// </list>
/// MultiLine and ScrollBars read back as a Boolean and an Integer, and setting either is 382, "'MultiLine' property
/// cannot be set at run time" (measured, #1340). Set early-bound, VB6 refuses it at compile time instead, "Can't assign to
/// read-only property"; here it is the 382, when the statement runs.
/// <para>Alignment is an Integer of 0 to 2 and BorderStyle one of 0 and 1. A number rounds as an assignment to an Integer does, so 1.5 is an Alignment
/// of 2 and no BorderStyle; any other number is 380 and leaves the box as it was (measured, #8901).</para>
/// </summary>
/// <remarks>
/// <para>VB6 puts SelStart between the CR and the LF of a line break where code asks (measured: start 3 in
/// <c>"ab" &amp; vbCrLf &amp; "cd"</c> selects the LF and the c), and Avalonia moves it past the break. So the selection code
/// sets is remembered, with where Avalonia put it, and read back while Avalonia's is still there: once the user moves
/// it, Avalonia's is the selection.</para>
/// </remarks>
internal static class TextBoxMembers
{
    private sealed record Set(int Start, int End, int AvaloniaStart, int AvaloniaEnd);

    private static readonly ConditionalWeakTable<TextBox, Set> set = new();

    public static bool TryGet(Control control, string member, out Vb6Value value)
    {
        value = default;
        if (control is not VBTextBox box)
            return false;
        var (start, length) = Selection(box);
        switch (member.ToLowerInvariant())
        {
            case "selstart":
                value = new Vb6Value((long)start);
                return true;
            case "sellength":
                value = new Vb6Value((long)length);
                return true;
            case "seltext":
                value = new Vb6Value(TextOf(box).Substring(start, length)).AsFixedType();
                return true;
            case "maxlength":
                value = new Vb6Value((long)box.MaxLength);
                return true;
            case "locked":
                value = new Vb6Value(box.IsReadOnly);
                return true;
            case "passwordchar":
                value = new Vb6Value(box.VbPasswordChar).AsFixedType();
                return true;
            case "alignment":
                value = new Vb6Value(box.VbAlignment);
                return true;
            case "borderstyle":
                value = new Vb6Value(box.VbBorderStyle);
                return true;
            case "multiline":
                value = new Vb6Value(box.MultiLine);
                return true;
            case "scrollbars":
                // An int that fits 16 bits is an Integer.
                value = new Vb6Value(box.ScrollBars);
                return true;
            default:
                return false;
        }
    }

    public static bool TrySet(Control control, string member, Vb6Value value)
    {
        if (control is not VBTextBox box)
            return false;
        switch (member.ToLowerInvariant())
        {
            case "selstart":
            {
                var start = (int)Math.Min(Position(value, box), TextOf(box).Length);
                Select(box, start, start);
                return true;
            }
            case "sellength":
            {
                var length = Position(value, box);
                var (start, _) = Selection(box);
                Select(box, start, (int)Math.Min(start + length, TextOf(box).Length));
                return true;
            }
            case "seltext":
            {
                if (value.IsNull)
                    throw new VBRunTimeException(VBStandardError.InvalidUseOfNull);
                var insert = (string)VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.String, null).WithoutOddBytes("TextBoxMembers text conversion").Value!;
                var (start, length) = Selection(box);
                var text = TextOf(box);
                insert = Fit(box, insert, text.Length - length);
                box.Edit(() =>
                {
                    box.Text = text[..start] + insert + text[(start + length)..];
                    Select(box, start + insert.Length, start + insert.Length);
                });
                return true;
            }
            case "maxlength":
            {
                var number = VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Double, null);
                var limit = Math.Round((double)number.Value!, MidpointRounding.ToEven);
                if (limit is not (>= 0 and <= ushort.MaxValue))
                    throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);
                box.MaxLength = (int)limit;
                return true;
            }
            case "locked":
                box.IsReadOnly = (bool)VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Boolean, null).Value!;
                return true;
            case "passwordchar":
            {
                if (value.IsNull)
                    throw new VBRunTimeException(VBStandardError.InvalidUseOfNull);
                var text = (string)VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.String, null).WithoutOddBytes("TextBoxMembers text conversion").Value!;
                if (text.Length > 1)
                    throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);
                box.VbPasswordChar = PasswordCharOf(text);
                return true;
            }
            case "alignment":
                box.SetAlignment(Choice(value, 2));
                return true;
            case "borderstyle":
                box.SetBorderStyle(Choice(value, 1));
                return true;
            case "multiline":
                throw ReadOnlyAtRunTime("MultiLine");
            case "scrollbars":
                throw ReadOnlyAtRunTime("ScrollBars");
            default:
                return false;
        }
    }

    /// <summary>
    /// The one character PasswordChar holds, as VB6 keeps it: Chr(0) is none, and one the ANSI code page doesn't have is "?" (measured, #8898).
    /// A longer text doesn't get here from code, and VB6 doesn't load a form that saves one: its first character still hides the text.
    /// </summary>
    internal static string PasswordCharOf(string text)
    {
        if (text.Length == 0 || text[0] == '\0')
            return "";
        var ansi = VB6BuiltIns.AnsiText();
        return ansi.GetString(ansi.GetBytes(text[..1]));
    }

    // A number from 0 to `most`, as an Integer property takes it: 94 for Null, 13 for text, 6 beyond an Integer, and 380 for any other number.
    private static int Choice(Vb6Value value, int most)
    {
        if (value.IsNull)
            throw new VBRunTimeException(VBStandardError.InvalidUseOfNull);
        var number = Convert.ToInt32(VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Integer, null).Value, CultureInfo.InvariantCulture);
        return number >= 0 && number <= most ? number : throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);
    }

    /// <summary>The caret at the start with nothing selected, as in a box that's just been made.</summary>
    internal static void MoveToStart(TextBox box) => Select(box, 0, 0);

    internal static VBRunTimeException ReadOnlyAtRunTime(string property) =>
        new(new VBStandardError(VBStandardError.PropertySetCantBeExecutedAtRunTime.ErrNo, $"'{property}' property cannot be set at run time"));

    /// <summary>
    /// Puts the caret at the start, as setting Text from code does (measured). The text that's there already changes nothing: the caret and the
    /// selection stay, so a Change handler can write it back while somebody types.
    /// </summary>
    public static void SetText(VBTextBox box, string text)
    {
        var fitted = Fit(box, text, 0);
        if (fitted == TextOf(box))
            return;
        box.Edit(() =>
        {
            box.Text = fitted;
            Select(box, 0, 0);
        });
    }

    // #5300: MaxLength limits what code inserts. Text left outside the selection stays as it was.
    private static string Fit(VBTextBox box, string text, int retainedLength) =>
        box.MaxLength == 0 ? text : text[..Math.Clamp(box.MaxLength - retainedLength, 0, text.Length)];

    private static string TextOf(TextBox box) => box.Text ?? "";

    // Where the selection starts and how long it is. Avalonia keeps the end the user dragged to, which may be before the
    // start; VB6's SelStart is always the lower.
    private static (int Start, int Length) Selection(TextBox box)
    {
        var length = TextOf(box).Length;
        if (set.TryGetValue(box, out var remembered) && remembered.AvaloniaStart == box.SelectionStart
            && remembered.AvaloniaEnd == box.SelectionEnd && remembered.End <= length)
            return (remembered.Start, remembered.End - remembered.Start);
        var a = Math.Clamp(box.SelectionStart, 0, length);
        var b = Math.Clamp(box.SelectionEnd, 0, length);
        return (Math.Min(a, b), Math.Abs(b - a));
    }

    // Avalonia keeps its caret at the selection's anchor, SelectionStart, and moves SelectionEnd, so the caret goes there
    // first: CaretIndex clears the selection. A caret left anywhere else misleads its keys. At the end of the text, Ctrl+End
    // found nothing to move and collapsed the selection to its start, so a paste after it went in at 0 (#1385).
    private static void Select(TextBox box, int start, int end)
    {
        box.CaretIndex = start;
        box.SelectionStart = start;
        box.SelectionEnd = end;
        set.AddOrUpdate(box, new Set(start, end, box.SelectionStart, box.SelectionEnd));
    }

    // A SelStart or SelLength: a Long, rounded as an assignment rounds it, 94 for Null, and 380 below 0 or past 65535 (#8010).
    // VB6's box holds no more text than that. HexIDE's can, so a position within a longer text is taken.
    private static long Position(Vb6Value value, VBTextBox box)
    {
        if (value.IsNull)
            throw new VBRunTimeException(VBStandardError.InvalidUseOfNull);
        var position = Convert.ToInt64(VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Long, null).Value, CultureInfo.InvariantCulture);
        return position < 0 || position > Math.Max(ushort.MaxValue, TextOf(box).Length)
            ? throw new VBRunTimeException(VBStandardError.InvalidPropertyValue)
            : position;
    }
}
