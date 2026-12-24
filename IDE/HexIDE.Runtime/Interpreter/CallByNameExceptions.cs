using System;
using System.Collections.Generic;

namespace HexIDE.Runtime.Interpreter;

/// <summary>
/// What <c>CallByName</c> answers on an intrinsic control where the control's member list alone gives the wrong answer (#7569).
/// Everything else goes by the list, <see cref="VB6ControlMembers"/>: a name it leaves out is 438 for every call type.
/// </summary>
/// <remarks>
/// Every name each list leaves out was tried on vb6.exe SP6, native and p-code: docs/vb6-fidelity-oracle/callbyname.md, "Every name
/// a control's list leaves out, written and called, and the hidden methods". The Timer's reads are in
/// a-controls-name-and-index-at-run-time.md. A new exception needs a row here and one on those pages.
/// </remarks>
internal static class CallByNameExceptions
{
    /// <param name="Kinds">The call types the row is for, as flags: 1 VbMethod, 2 VbGet or 3, 4 VbLet, 8 VbSet.</param>
    /// <param name="Applies">Whether the row is for these arguments after the call type.</param>
    internal sealed record Row(IReadOnlyList<string> Controls, IReadOnlyList<string> Names, int Kinds, Func<IReadOnlyList<Vb6Value>, bool> Applies,
        VBStandardError Error);

    // Their lists have AddItem, RemoveItem and Clear, hidden, and the controls don't.
    internal static readonly IReadOnlyList<string> HiddenMethodControls =
    [
        "Label", "TextBox", "Frame", "CommandButton", "CheckBox", "OptionButton", "HScrollBar", "VScrollBar", "Timer",
        "DriveListBox", "DirListBox", "FileListBox", "Shape", "Line", "Image",
    ];

    internal static readonly IReadOnlyList<Row> Rows =
    [
        // The Timer's list leaves both out, and it answers them as a design-time position does.
        new(["Timer"], ["Left", "Top"], 2, _ => true, VBStandardError.PropertyGetCantBeExecutedAtRunTime),
        new(["Timer"], ["Left", "Top"], 4, _ => true, VBStandardError.PropertySetCantBeExecutedAtRunTime),
        // The number of arguments is checked before the method is refused, and so is RemoveItem's index.
        new(HiddenMethodControls, ["AddItem"], 1, a => a.Count is < 1 or > 2, VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment),
        new(HiddenMethodControls, ["RemoveItem"], 1, a => a.Count != 1, VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment),
        new(HiddenMethodControls, ["RemoveItem"], 1, a => a is [{ Value: string } index] && !Vb6Value.TryNumericToDouble(index, out _), VBStandardError.TypeMismatch),
        new(HiddenMethodControls, ["Clear"], 1, a => a.Count != 0, VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment),
        new(HiddenMethodControls, ["AddItem", "RemoveItem", "Clear"], 1 | 2 | 4 | 8, _ => true, VBStandardError.ObjectDoesntSupportThisPropertyOrMethod),
    ];

    /// <summary>The first row for this call, or null where the member list decides.</summary>
    internal static VBStandardError? For(string control, string name, long kind, IReadOnlyList<Vb6Value> arguments)
    {
        var flags = kind == 3 ? 1 | 2 : (int)kind;
        foreach (var row in Rows)
            if ((row.Kinds & flags) != 0 && Has(row.Names, name) && Has(row.Controls, control) && row.Applies(arguments))
                return row.Error;
        return null;
    }

    private static bool Has(IReadOnlyList<string> names, string name)
    {
        foreach (var each in names)
            if (each.Equals(name, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }
}
