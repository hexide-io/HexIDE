using Antlr4.Runtime;
using HexIDE.Runtime.BuiltinControls;

namespace HexIDE.Runtime.Interpreter;

/// <summary>
/// An object used where a value is wanted. VB6 reads its default member, the member carrying
/// <c>Attribute X.VB_UserMemId = 0</c>, and raises 438 for an object that has none.
/// </summary>
/// <remarks>
/// <para>Measured on vb6.exe, native and in the IDE, with <c>w</c> a class whose <c>Value</c> is its default member and
/// returns 42, and <c>k</c> a class with none. Each of these sees 42 for <c>w</c> and raises 438 for <c>k</c>:</para>
/// <list type="bullet">
/// <item>a Let into a Long, String, Double, Boolean or Variant;</item>
/// <item>arithmetic, negation, a comparison, concatenation;</item>
/// <item>the arguments of the built-in functions: the conversions, <c>Val</c>, <c>Left</c>, <c>InStr</c>, <c>Chr</c>,
/// <c>Len</c>, <c>UCase</c>, <c>Split</c>, a <c>UBound</c> dimension, a <c>Join</c> delimiter, a <c>Filter</c> switch;</item>
/// <item>a ByVal Long or String argument;</item>
/// <item><c>If w Then</c>, <c>Select Case w</c>, a Case value or range, a For bound;</item>
/// <item><c>Print #</c>, <c>Randomize</c>, <c>Err.Raise</c>, <c>Error</c>, <c>ChDir</c>, <c>ChDrive</c>, and the Mid
/// statement's start and length.</item>
/// </list>
/// <para>One exception, measured: where the default member is a <b>Function</b>, <c>Format</c>, <c>Abs</c> and
/// <c>Not</c> of a Variant holding it raise 450, and so does a Case value compared with an Empty or Null selector in the IDE. A
/// Property Get default member gives 42 on those uses. The rows say which uses give 450, not why.</para>
/// <para>A ByVal Variant argument takes the object itself. The pre-pass retains a class's default member name and kind,
/// and BasicInterpreter resolves it at async value boundaries (#174). Any object still reaching this synchronous
/// helper refuses, untrappably: a trappable error would let
/// <c>On Error Resume Next</c> carry on without VB6's value. An object with no default member raises VB6's 438,
/// which a program may trap.</para>
/// <para>The in-box objects, measured the same way: Err stands for its Number; App, Screen and Clipboard have no default
/// member, so 438; <c>Debug</c> used as a value and a control array without an index are compile errors (read from
/// <c>/make</c>, since a project that does not compile leaves no log in an IDE run).</para>
/// <para>An intrinsic control stands for its default property, measured for the same uses
/// (docs/vb6-fidelity-oracle/a-control-where-a-value-is-wanted-is-its-default-member.md). One whose default HexIDE doesn't have is
/// refused, untrappably as a class's is (#790).</para>
/// <para><c>Nothing</c> has no value to give: 91 in each of these, in every operator but <c>Is</c>, and as a subscript (measured, #8112).
/// A Variant that holds it is 13 in arithmetic instead, see <see cref="Operand"/>.</para>
/// </remarks>
internal static class ObjectAsValue
{
    /// <summary>The value <paramref name="value"/> stands for where a value is wanted. Anything not an object comes back
    /// as it is.</summary>
    public static Vb6Value Scalar(Vb6Value value, ParserRuleContext? context) => value.Value switch
    {
        null when value.IsNothingOrZero => new Vb6Value(Vb6Value.ValueType.EmptyVariant),
        null when value.Type == Vb6Value.ValueType.Object =>
            throw new VBRunTimeException(context, VBStandardError.ObjectVariableOrWithBlockVariableNotSet),
        VbCollectionEnumerator => throw new VBRunTimeException(context, VBStandardError.TypeMismatch),
        // Seen through an interface it's the interface's that counts, and one that still stands here has none (measured with `PO((x))`, #7580).
        VbObject obj when SeenThroughAnInterface(value, obj) => throw new VBRunTimeException(context, VBStandardError.ObjectDoesntSupportThisPropertyOrMethod),
        VbObject obj when obj.ClassDef.PrePass.DeclaresDefaultMember => throw DefaultMemberRefused(obj),
        // A form is 450, not a class's 438 (measured, #8112).
        VbObject { ClassDef.Kind: InterpreterModuleKind.Form } =>
            throw new VBRunTimeException(context, VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment),
        VbObject => throw new VBRunTimeException(context, VBStandardError.ObjectDoesntSupportThisPropertyOrMethod),
        VBAnimation => throw new VBRunTimeException(context, VBStandardError.ObjectDoesntSupportThisPropertyOrMethod),
        VBFlatScrollBar bar => new Vb6Value(bar.Value),
        VBSlider slider => new Vb6Value(slider.Value),
        VBDTPicker picker => PickerValue(picker),
        VBUpDown upDown => new Vb6Value((long)upDown.Value),
        Components.InBox.TabStripTab tab => new Vb6Value(tab.Tab.Caption),
        VBTabStrip => throw new VBRunTimeException(context, VBStandardError.ObjectDoesntSupportThisPropertyOrMethod),
        VBCommonDialog => throw new VBRunTimeException(new VBStandardError(394, "Property is write-only")),
        PendingControl pending => pending.ReadDefault(),
        ToolbarItem item => item.DefaultValue,
        VBMonthView monthView => monthView.DefaultValue,
        Components.InBox.TreeNode node => new Vb6Value(node.Text),
        VBMaskEdBox box => new Vb6Value(box.Model.Text),
        VBSSTab => new Vb6Value((short)0),
        AvaloniaInterop.ControlFont font => font.DefaultValue,
        VbErr err => new Vb6Value(err.Number),
        ListViewItem item => item.DefaultText,
        ListViewTextObject item => item.DefaultText,
        VBRichTextBox box => new Vb6Value(box.Document.Write()),
        StatusBarPanel panel => new Vb6Value(panel.Text),
        ImageComboItem item => new Vb6Value(item.Text),
        ImageComboItems => throw ImageComboItems.Unmeasured(),
        // VB6 refuses both before the program runs: Debug is only ever Debug.Print or Debug.Assert ("Syntax error"),
        // and a control array needs an index ("Argument not optional"). Raised here as the statement runs.
        DebugProxy => throw new VBCompileErrorException("Syntax error"),
        ControlArrayGroup => throw new VBCompileErrorException("Argument not optional"),
        // A Collection's default member is Item, which needs an index: `v = c` is 450 (measured, #1471, early-bound and
        // late). In an expression VB6 refuses it before the program runs, as "Argument not optional", where it is early-bound.
        VbCollection => throw new VBRunTimeException(context, VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment),
        // So is a form's Controls: `v = Controls` is 450, and v stays Empty (measured, #1060).
        FormControls => throw new VBRunTimeException(context, VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment),
        BuiltinControls.VBUserControl.ContainedControls => // The same (measured, #9085).
            throw new VBRunTimeException(context, VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment),
        // And Forms: `v = Forms` is 450, and v stays Empty (measured, #2496).
        VbForms => throw new VBRunTimeException(context, VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment),
        PanelPicture { AmbientPalette: true } => new Vb6Value(0L),
        PanelPicture => throw new NotImplementedException("Picture default Handle is not implemented (#2626)"),
        ICSharpProxy => throw new VBRunTimeException(context, VBStandardError.ObjectDoesntSupportThisPropertyOrMethod),
        Avalonia.Controls.Control => ControlMembers.Default(value),
        _ => value,
    };

    /// <summary>As <see cref="Scalar"/>, but a Variant that holds <c>Nothing</c> comes back as it is, for the operator to answer.</summary>
    /// <remarks>Measured, native and p-code (#8795): it's 13 in <c>+ - * / \ Mod ^ &amp;</c>, the logical operators and unary minus, and in
    /// <c>Abs</c>, <c>Int</c>, <c>Fix</c> and <c>Round</c>. Beside Null, <c>+ - * /</c> give Null. An object variable that is Nothing is 91
    /// everywhere, also beside such a Variant, and so is the Variant in a comparison, <c>Like</c> or any other function. A Collection in a
    /// Variant is 438 here, and 450 in something declared as an object, in a comparison and in <c>Like</c> (measured, #8155).</remarks>
    public static Vb6Value Operand(Vb6Value value, ParserRuleContext? context) =>
        IsNothingInAVariant(value) ? value
        : value.Value is VbCollection && IsInAVariant(value)
            ? throw new VBRunTimeException(context, VBStandardError.ObjectDoesntSupportThisPropertyOrMethod)
        : Scalar(value, context);

    public static bool IsNothingInAVariant(Vb6Value value) =>
        value.Value is null && value.Type == Vb6Value.ValueType.Object && IsInAVariant(value);

    /// <summary>Whether a Variant holds it. What's declared As Object comes marked as one too, and is told from it by its declaration.</summary>
    public static bool IsInAVariant(Vb6Value value) => value.HeldAsVariant && !DeclaredObject(value);

    private static bool DeclaredObject(Vb6Value value) => string.Equals(value.DeclaredAs, "Object", StringComparison.OrdinalIgnoreCase);

    private static bool SeenThroughAnInterface(Vb6Value value, VbObject obj) =>
        (value.KeptInterface ?? value.DeclaredAs) is { } view && VbInterface.Implements(obj.ClassDef, view);

    /// <summary>
    /// For <c>VarType</c> and the Is functions, which read an object's default member when it has one, and otherwise
    /// answer about the object itself, with no 438 (measured: <c>VarType(w)</c> is 3 and <c>IsEmpty</c> of a class whose
    /// member returns Empty is True, while <c>VarType(k)</c> is 9). <c>TypeName</c> and <c>IsObject</c> never read it.
    /// </summary>
    public static Vb6Value DefaultMemberIfAny(Vb6Value value) => value.Value switch
    {
        // An interface's default member was read before this, so one that still stands here has none (measured, #7580).
        VbObject obj when SeenThroughAnInterface(value, obj) => value,
        VbObject obj when obj.ClassDef.PrePass.DeclaresDefaultMember => throw DefaultMemberRefused(obj),
        VBFlatScrollBar bar => new Vb6Value(bar.Value),
        VBSlider slider => new Vb6Value(slider.Value),
        VBDTPicker picker => PickerValue(picker),
        VBUpDown upDown => new Vb6Value((long)upDown.Value),
        PendingControl pending => pending.ReadDefault(),
        ToolbarItem item => item.DefaultValue,
        VBMonthView monthView => monthView.DefaultValue,
        Components.InBox.TreeNode node => new Vb6Value(node.Text),
        VBMaskEdBox box => new Vb6Value(box.Model.Text),
        VBSSTab => new Vb6Value((short)0),
        AvaloniaInterop.ControlFont font => font.DefaultValue,
        VbErr err => new Vb6Value(err.Number),
        ListViewItem item => item.DefaultText,
        ListViewTextObject item => item.DefaultText,
        VBRichTextBox box => new Vb6Value(box.Document.Write()),
        StatusBarPanel panel => new Vb6Value(panel.Text),
        ImageComboItem item => new Vb6Value(item.Text),
        ImageComboItems => throw ImageComboItems.Unmeasured(),
        // It reads as its zero handle: VarType is 3 and IsNumeric True (measured, #7699, oracle PR #7721).
        PanelPicture { AmbientPalette: true } => new Vb6Value(0L),
        Avalonia.Controls.Control => ControlMembers.DefaultIfAny(value),
        _ => value,
    };

    private static Vb6Value PickerValue(VBDTPicker picker)
    {
        picker.TryGetProperty("Value", out var value);
        return value;
    }

    private static NotImplementedException DefaultMemberRefused(VbObject obj) =>
        new($"Using a {obj.ClassDef.Name} as a value reads its default member, which is not implemented for a class yet (#174). Name the member instead.");
}
