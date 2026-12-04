using HexIDE.Runtime.BuiltinTypes;

namespace HexIDE.Runtime.Components;

internal static class FormProperties
{
    internal static readonly PropertyClass<VBFormBorderStyle> FormBorderStyleProperty = new("BorderStyle", "The style of border drawn around the object.", PropertyCategory.Appearance, VBFormBorderStyle.Sizable);
}
