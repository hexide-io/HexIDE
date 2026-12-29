namespace HexIDE.Runtime.BuiltinTypes;

/// <summary>Which side a CheckBox's or an OptionButton's caption is on. VB6 refuses a Label's third value, Center, with 380 (measured, #8905).</summary>
internal enum VBMarkAlignment
{
    [Vb6Name("Left Justify")] LeftJustify = 0,
    [Vb6Name("Right Justify")] RightJustify = 1
}
