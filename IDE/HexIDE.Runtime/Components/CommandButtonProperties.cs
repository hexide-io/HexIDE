using HexIDE.Runtime.BuiltinTypes;

namespace HexIDE.Runtime.Components;

internal static class CommandButtonProperties
{
    /// <summary>A CommandButton's saved Style, and a CheckBox's and an OptionButton's, read-only at run time (measured, #913 and #8905).</summary>
    internal static readonly PropertyClass<VBButtonStyle> ButtonStyleProperty = new PropertyClass<VBButtonStyle>("Style", "How the control is drawn and how it behaves.", PropertyCategory.Appearance, VBButtonStyle.Standard);

    /// <summary>The side a CheckBox's or an OptionButton's caption is on (#8902). A Label's Alignment has a third value.</summary>
    internal static readonly PropertyClass<VBMarkAlignment> MarkAlignmentProperty = new PropertyClass<VBMarkAlignment>("Alignment", "How the control's text is aligned (or a CheckBox or OptionButton's caption).", PropertyCategory.Misc);
}
