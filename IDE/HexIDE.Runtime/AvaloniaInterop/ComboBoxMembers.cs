using System;
using System.Globalization;
using Avalonia.Controls;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.AvaloniaInterop;

/// <summary>
/// A combo box's SelStart, SelLength and SelText, which exist only at run time (#9028). Measured on vb6.exe, native and p-code agreeing (the
/// oracle's "A combo box's selection"): as a TextBox's, but that SelText raises Change even where the text stays the same. A Dropdown List has no
/// text to select in, and gives 380 for each, read or set.
/// </summary>
internal static class ComboBoxMembers
{
    public static bool TryGet(Control control, string member, out Vb6Value value)
    {
        value = default;
        if (control is not VBComboBox combo || combo is VBDriveListBox || !IsSelection(member))
            return false;
        RefuseDropdownList(combo);
        var (start, length) = combo.TextSelection;
        value = member.ToLowerInvariant() switch
        {
            "selstart" => new Vb6Value((long)start),
            "sellength" => new Vb6Value((long)length),
            _ => new Vb6Value(combo.VBText.Substring(start, length)).AsFixedType(),
        };
        return true;
    }

    public static bool TrySet(Control control, string member, Vb6Value value)
    {
        if (control is not VBComboBox combo || combo is VBDriveListBox || !IsSelection(member))
            return false;
        // What's wrong with the value comes first: a text is 13 on a Dropdown List too (measured).
        if (value.IsNull)
            throw new VBRunTimeException(VBStandardError.InvalidUseOfNull);
        if (member.Equals("SelText", StringComparison.OrdinalIgnoreCase))
        {
            var text = (string)VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.String, null).WithoutOddBytes("ComboBoxMembers text conversion").Value!;
            RefuseDropdownList(combo);
            combo.ReplaceSelectedText(text);
            return true;
        }
        var number = Convert.ToInt64(VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Long, null).Value, CultureInfo.InvariantCulture);
        RefuseDropdownList(combo);
        if (number < 0 || number > Math.Max(ushort.MaxValue, combo.VBText.Length))
            throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);
        if (member.Equals("SelStart", StringComparison.OrdinalIgnoreCase))
            combo.SelectText(number, 0);
        else
            combo.SelectText(combo.TextSelection.Start, number);
        return true;
    }

    private static bool IsSelection(string member) => member.ToUpperInvariant() is "SELSTART" or "SELLENGTH" or "SELTEXT";

    private static void RefuseDropdownList(VBComboBox combo)
    {
        if (combo.IsDropdownList)
            throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);
    }
}
