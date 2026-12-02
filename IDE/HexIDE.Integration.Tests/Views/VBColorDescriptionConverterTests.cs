using System.Globalization;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using HexIDE.Converters;
using HexIDE.Localization;
using HexIDE.Runtime.BuiltinTypes;

namespace HexIDE.Integration.Tests.Views;

public class VBColorDescriptionConverterTests
{
    [AvaloniaFact]
    public void System_color_name_uses_the_active_pack()
    {
        var localization = new LocalizationService();
        localization.Apply("pseudo");
        try
        {
            var color = VBColor.FromSystemColor(VbSystemColor.Btnface);
            var name = VBColorDescriptionConverter.Instance.Convert(
                color, typeof(string), null, CultureInfo.InvariantCulture);

            name.Should().BeOfType<string>().Which.Should().StartWith("⟦").And.EndWith("⟧");
            name.Should().Be(localization.GetString("Str.SystemColor.Btnface"));
        }
        finally
        {
            localization.Apply("en");
        }
    }

    // Measured with Point and GetSysColor in docs/vb6-fidelity-oracle/all-25-system-colours-on-windows-10.md (#5501).
    [AvaloniaTheory]
    [InlineData(VbSystemColor.Inactivecaption, "#BFCDDB")]
    [InlineData(VbSystemColor.Inactivecaptiontext, "#000000")]
    [InlineData(VbSystemColor.Btnhighlight, "#FFFFFF")]
    [InlineData(VbSystemColor._3DDKSHADOW, "#696969")]
    [InlineData(VbSystemColor._3DLIGHT, "#E3E3E3")]
    public void Caption_and_edge_colours_take_Windows_10s(VbSystemColor index, string expected) =>
        ((ISolidColorBrush)VBColorBrushes.ToBrush(VBColor.FromSystemColor(index))).Color.Should().Be(Color.Parse(expected));
}
