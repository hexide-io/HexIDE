using HexIDE.Runtime.BuiltinTypes;

namespace HexIDE.Runtime.Components;

internal static class CommandButtonProperties
{
    /// <summary>A CommandButton's saved Style, read-only at run time (measured, #913).</summary>
    internal static readonly PropertyClass<VBButtonStyle> ButtonStyleProperty = new PropertyClass<VBButtonStyle>("Style", "How the control is drawn and how it behaves.", PropertyCategory.Appearance, VBButtonStyle.Standard);
}
