using HexIDE.Runtime.BuiltinTypes;

namespace HexIDE.Runtime.Components;

/// <summary>What a CommandButton, a CheckBox and an OptionButton have for their pictures besides <c>Picture</c> (#8896).</summary>
internal static class ButtonPictureProperties
{
    /// <summary>&amp;H00C0C0C0&amp;, light grey.</summary>
    internal static readonly VBColor DefaultMaskColor = VBColor.FromColor(0xC0, 0xC0, 0xC0);

    internal static readonly PropertyClass<byte[]?> DownPictureProperty = new PropertyClass<byte[]?>("DownPicture",
        "The image shown while the button is down.", PropertyCategory.Appearance);

    internal static readonly PropertyClass<byte[]?> DisabledPictureProperty = new PropertyClass<byte[]?>("DisabledPicture",
        "The image shown while the button is disabled.", PropertyCategory.Appearance);

    internal static readonly PropertyClass<VBColor> MaskColorProperty = new PropertyClass<VBColor>("MaskColor",
        "The color used for transparent pixels.", PropertyCategory.Appearance, DefaultMaskColor);

    internal static readonly PropertyClass<bool> UseMaskColorProperty = new PropertyClass<bool>("UseMaskColor",
        "Whether to use the mask color.", PropertyCategory.Behavior, false);
}
