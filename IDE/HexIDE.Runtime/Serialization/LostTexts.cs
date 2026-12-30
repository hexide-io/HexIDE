using System;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Components.InBox;

namespace HexIDE.Runtime.Serialization;

/// <summary>
/// The three controls whose own lines HexIDE writes anew, and whose longer texts VB6 keeps in the form's companion:
/// <c>Caption = $"Form1.frx":0000</c>. HexIDE doesn't read those yet (#6731). A save wrote the citation as the text and left the record out,
/// so the text was gone. Such a form is read-only instead, and nothing writes or copies the control.
/// </summary>
internal static class LostTexts
{
    /// <summary>
    /// The control's first text in the companion, <c>Tab1.Caption</c>, where a save would lose it. The designer's clipboard asks for it by its
    /// name, since the IDE doesn't know this library.
    /// </summary>
    private static readonly PropertyClass<string?> Property =
        new("(LostText)", "The text in the form's companion that a save would lose.", PropertyCategory.Internal);

    /// <summary>Why <paramref name="control"/> can't be written, or null where it can.</summary>
    internal static string? WhyNotWritten(ComponentInstance control) => control.GetPropertyOrDefault(Property) is not { } text ? null
        : $"Saving this form would lose the text of {control.GetPropertyOrDefault(VBProperties.NameProperty)}'s {text}, which is in the form's .frx file. "
            + "HexIDE can't read it from there yet, so it leaves the form's files as they are (#6731).";

    /// <summary>Remembers the first such text of <paramref name="saved"/>, which <paramref name="control"/> was read from.</summary>
    internal static void Loaded(ComponentInstance control, VBSerializedComponent saved)
    {
        foreach (var (name, lines) in saved.OrderedRawProperties)
        {
            if (!(control.BaseClass switch
            {
                TabStripComponentClass => name.Equals("Tabs", StringComparison.OrdinalIgnoreCase),
                // Without its pictures, the block goes back as it was read.
                ImageListComponentClass => name.Equals("Images", StringComparison.OrdinalIgnoreCase)
                    && control.GetPropertyOrDefault(ImageListComponentClass.PicturesProperty) is not null,
                MaskedEdBoxComponentClass => name.Equals("Format", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("Mask", StringComparison.OrdinalIgnoreCase) || name.Equals("PromptChar", StringComparison.OrdinalIgnoreCase),
                _ => false,
            }))
                continue;
            var item = "";
            foreach (var line in lines)
            {
                var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (words is ["BeginProperty", var group, ..])
                    item = group + ".";
                // A picture's citation has no $, and a text that spells one out is quoted. Neither is lost.
                else if (line.IndexOf('=') is > 0 and var equals && line[(equals + 1)..].TrimStart().StartsWith("$\"", StringComparison.Ordinal))
                {
                    control.SetProperty(Property, item + words[0].Replace("Object.", ""));
                    return;
                }
            }
        }
    }
}
