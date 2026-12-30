using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using HexIDE.Runtime.BuiltinTypes;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// A VB6 font is drawn in the family it names when that family is installed (#1132): Courier New in Courier New, not in
/// the one sans serif every form used to get. The family is looked up among the fonts this machine has, so the test picks
/// one of them rather than assuming any particular font exists on every platform the suite runs on.
/// </summary>
public class InstalledFontTests
{
    private static string Resolved(FontFamily family) =>
        FontManager.Current.TryGetGlyphTypeface(new Typeface(family), out var typeface)
            ? typeface.FamilyName
            : throw new InvalidOperationException($"'{family}' resolves to nothing at all");

    [AvaloniaFact]
    public void A_font_the_machine_has_is_drawn_in_that_font()
    {
        var fallback = Resolved(new VBFont("No Such Font Anywhere", 12).ToFontFamily());
        var installed = FontManager.Current.SystemFonts.Select(f => f.Name)
            .Where(name => !string.Equals(name, fallback, StringComparison.OrdinalIgnoreCase))
            .Where(name => FontManager.Current.TryGetGlyphTypeface(new Typeface(name), out var t)
                           && string.Equals(t.FamilyName, name, StringComparison.OrdinalIgnoreCase))
            .Take(3)
            .ToList();
        installed.Should().NotBeEmpty("the machine has fonts other than the fallback, or this test proves nothing");

        foreach (var name in installed)
            Resolved(new VBFont(name, 12).ToFontFamily()).Should().BeEquivalentTo(name,
                "a form that names an installed family draws in it, as VB6 does");
    }

    [AvaloniaFact]
    public void A_font_the_machine_lacks_still_draws_in_a_fallback()
    {
        // VB6's own default, MS Sans Serif, is the case that matters: proprietary, not shipped, and a bitmap font where
        // it is installed. A form on it must still draw.
        Resolved(new VBFont("No Such Font Anywhere", 12).ToFontFamily()).Should().NotBeNullOrEmpty();
        Resolved(VBFont.Default.ToFontFamily()).Should().NotBeNullOrEmpty();
    }

    /// <summary>
    /// Avalonia takes what's in front of a # for the place the font is in, and throws where there's no such place. That ended the program as
    /// its form was shown (#9242).
    /// </summary>
    [AvaloniaTheory]
    [InlineData("/x#Foo")]
    [InlineData("./x#Foo")]
    [InlineData("x/y#Foo")]
    [InlineData("Tahoma/#Foo")]
    [InlineData("Arial, /x#Foo")]
    [InlineData("//x#Foo")]
    [InlineData("/#")]
    [InlineData("file:///C:/nope/x.ttf#Foo")]
    [InlineData("C#")]
    public void A_name_with_a_place_in_it_is_a_missing_fonts(string name)
    {
        VBFontExtensions.IsInstalled(name).Should().BeFalse();
        VBFontExtensions.IsNameable(name).Should().BeFalse("a program's FontName doesn't take it either");
        foreach (var weight in new[] { VBFont.NormalWeight, VBFont.BoldWeight })
        {
            var family = new VBFont(name, 12, weight: weight).ToFontFamily();
            Resolved(family).Should().Be(Resolved(new VBFont("No Such Font Anywhere", 12, weight: weight).ToFontFamily()));

            var text = new TextBlock { Text = "Hello", FontFamily = family, FontWeight = weight == VBFont.BoldWeight ? FontWeight.Bold : FontWeight.Normal };
            text.Measure(new Size(200, 50));
            text.Arrange(new Rect(0, 0, 200, 50));
            using var bitmap = new RenderTargetBitmap(new PixelSize(200, 50));
            bitmap.Render(text);
        }
    }

    // #5017 measured Microsoft Sans Serif against MS Sans Serif and records the Windows alias substitutions.
    [AvaloniaTheory]
    [InlineData("ms sans serif", "Microsoft Sans Serif")]
    [InlineData("HELV", "Microsoft Sans Serif")]
    [InlineData("Ms Shell Dlg", "Microsoft Sans Serif")]
    [InlineData("ms shell dlg 2", "Tahoma")]
    public void Classic_font_aliases_use_the_installed_substitute(string requested, string substitute)
    {
        var family = new VBFont(requested, 8.25).ToFontFamily();
        if (VBFontExtensions.IsInstalled(requested))
            Resolved(family).Should().BeEquivalentTo(requested);
        else if (VBFontExtensions.IsInstalled(substitute))
            Resolved(family).Should().BeEquivalentTo(substitute);
        else
            family.FamilyNames.Should().Equal(requested, requested, "Liberation Sans");
    }
}
