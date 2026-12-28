using Avalonia.Controls;
using HexIDE.Runtime.BuiltinControls;

namespace HexIDE.Runtime.Interpreter;

// The original names were measured on SP6 native and p-code in #1474 (2026-11-18, measuring PR #4717).
// The form type library names other methods too; that alone does not establish that VB6 accepts those names.
// #7584 extends the table with the SP6 native and p-code probes in named-arguments.md (oracle PR #7721).
internal sealed class ControlMethodParameters(object target) : INamedParameterSource
{
    internal static bool IsTarget(object? target) => HasMeasuredMove(target)
        || target is VBLine or Window or VbObject { ClassDef.Kind: InterpreterModuleKind.Form };

    // The three file controls derive from VBListBox or VBComboBox. Data is refused at form load.
    internal static bool HasMeasuredMove(object? target) => target is VBTextBox or VBCommandButton or VBCheckBox
        or VBOptionButton or VBLabel or VBFrame or VBListBox or VBComboBox or VBScrollBar or VBImage
        or VBPictureBox or VBShape;

    internal static bool IsForm(object target) =>
        target is VbObject { ClassDef: { Kind: InterpreterModuleKind.Form, IsMdiForm: false } }
        || target is Window or MdiChildFrame && FormRoot.View(target)?.Context.IsMdiForm != true;

    // An MDI form moves and orders by name as a form does, and has none of a form's drawing methods.
    private static bool IsFormOrMdiForm(object target) =>
        IsForm(target) || target is Window or VbObject { ClassDef.Kind: InterpreterModuleKind.Form };

    private bool IsDrawingTarget => IsForm(target) || target is VBPictureBox;

    // Circle and PSet already reject the syntax in the parser. Line can also parse as a member call.
    internal bool IsDrawingStatement(string member) => IsDrawingTarget
        && member.Equals("Line", StringComparison.OrdinalIgnoreCase);

    public bool TryGetParameters(string member, out IReadOnlyList<string> names, out int required)
    {
        var form = IsForm(target);
        var anyForm = IsFormOrMdiForm(target);
        var drawing = form || target is VBPictureBox;
        var move = HasMeasuredMove(target);
        (IReadOnlyList<string>? Parameters, int Required) signature = member.ToUpperInvariant() switch
        {
            "ADDITEM" when target is VBListBox or VBComboBox => (["Item", "Index"], 1),
            "REMOVEITEM" when target is VBListBox or VBComboBox => (["Index"], 1),
            "MOVE" when anyForm || move => (["Left", "Top", "Width", "Height"], 1),
            "ZORDER" when anyForm || move || target is VBLine => (["Position"], 0),
            "DRAG" when move && target is not (VBTextBox or VBShape) => (["Action"], 0),
            "SHOW" when form => (["Modal", "OwnerForm"], 0),
            "POPUPMENU" when form => (["Menu", "Flags", "X", "Y", "DefaultMenu"], 1),
            "PAINTPICTURE" when drawing => (["Picture", "X1", "Y1", "Width1", "Height1", "X2", "Y2", "Width2", "Height2", "Opcode"], 3),
            "POINT" when drawing => (["X", "Y"], 2),
            "SCALEX" when drawing => (["Width", "FromScale", "ToScale"], 1),
            "SCALEY" when drawing => (["Height", "FromScale", "ToScale"], 1),
            "TEXTWIDTH" when drawing => (["Str"], 1),
            "TEXTHEIGHT" when drawing => (["Str"], 1),
            "REFRESH" when form || move || target is VBLine => ([], 0),
            "SETFOCUS" when form || target is VBCommandButton or VBCheckBox or VBOptionButton or VBTextBox
                or VBListBox or VBComboBox or VBScrollBar or VBPictureBox => ([], 0),
            "HIDE" when form => ([], 0),
            "CLS" when drawing => ([], 0),
            _ => (null, 0),
        };
        (names, required) = (signature.Parameters ?? [], signature.Required);
        return signature.Parameters is not null;
    }
}
