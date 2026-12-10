using System;
using System.Linq;
using AwesomeAssertions.Execution;
using Avalonia.Media;
using Avalonia.Platform;

namespace HexIDE.Integration.Tests;

public class HeadlessFontWarmUpTests
{
    [Fact]
    public void Missing_platform_face_names_the_default_family_and_stage()
    {
        Action warmUp = () => HeadlessFontWarmUp.Run("Diagnostic Sans", () => null, (_, _) =>
            throw new InvalidOperationException("must not reach glyph creation"));

        warmUp.Should().Throw<InvalidOperationException>()
            .WithMessage("*Diagnostic Sans*Bold*platform typeface*GlyphTypeface.TryCreate: not called*");
    }

    [Fact]
    public void Null_glyph_names_the_default_family_and_null_result_without_retrying()
    {
        var platformTypeface = Substitute.For<IPlatformTypeface>();
        var attempts = 0;

        Action warmUp = () => HeadlessFontWarmUp.Run("Diagnostic Sans", () => platformTypeface, (_, _) =>
        {
            attempts++;
            return null;
        });

        warmUp.Should().Throw<InvalidOperationException>()
            .WithMessage("*Diagnostic Sans*Bold*GlyphTypeface.TryCreate: null*");
        attempts.Should().Be(1);
        platformTypeface.Received(1).Dispose();
    }

    [AvaloniaFact]
    public void Startup_probe_creates_the_real_default_bold_glyph()
    {
        var family = FontManager.Current.DefaultFontFamily.Name;
        var attempts = 0;

        HeadlessFontWarmUp.Run(family, () => HeadlessFontWarmUp.CreatePlatformTypeface(family), (face, simulations) =>
        {
            attempts++;
            face.FamilyName.Should().NotBeNullOrEmpty();
            return new GlyphTypeface(face, simulations);
        });

        attempts.Should().Be(1);
    }

    [AvaloniaFact]
    public void Font_manager_uses_the_configured_name_without_asking_the_platform()
    {
        const string defaultFamilyGetter = "GetDefaultFontFamilyName";
        var platform = Substitute.For<IFontManagerImpl>();
        ((string)typeof(IFontManagerImpl).GetMethod(defaultFamilyGetter)!.Invoke(platform, null)!)
            .Returns(new string('\0', 8));

        var fontManager = new FontManager(platform);

        using var scope = new AssertionScope();
        fontManager.DefaultFontFamily.Name.Should().Be(HeadlessFontWarmUp.DefaultFamilyName);
        platform.ReceivedCalls().Count(call => call.GetMethodInfo().Name == defaultFamilyGetter).Should().Be(0);
    }

    [AvaloniaFact]
    public void Headless_default_family_matches_the_platform()
    {
        FontManager.Current.DefaultFontFamily.Name.Should().Be(HeadlessFontWarmUp.DefaultFamilyName)
            .And.NotBeEmpty().And.NotContain("\0").And.NotContain("\uFFFD");
    }

    // The Windows on Arm and Linux corrupt family names are from #4199.
    [Theory]
    [InlineData("Segoe UI", "\0\0\0\0\0\0\0\0", "Segoe UI", "Segoe UI")]
    [InlineData("DejaVu Sans", "DejaVu Sans", "@\uFFFD\u07A4\vs\0\0ans\0", "DejaVu Sans", "DejaVu Sans")]
    [InlineData("Segoe UI", "\uFFFD\uFFFDK\uFFFDe UI", "\uFFFD\uFFFDK\uFFFDe UI", "Segoe UI", "Segoe UI")]
    public void Agreed_name_waits_for_two_consecutive_valid_reads(string expected, params string[] names)
    {
        var reads = 0;

        HeadlessFontWarmUp.AgreedName(() => names[reads++]).Should().Be(expected);

        reads.Should().Be(names.Length);
    }

    [Fact]
    public void Repeated_NUL_names_report_the_code_units_for_all_ten_reads()
    {
        var reads = 0;
        Action agree = () => HeadlessFontWarmUp.AgreedName(() =>
        {
            reads++;
            return new string('\0', 8);
        });

        agree.Should().Throw<InvalidOperationException>().Which.Message.Should()
            .Contain("#4199").And.Contain("AvaloniaUI/Avalonia#23023")
            .And.Contain("[length 8: 8 NUL, 0 U+FFFD, 0 other control]", Exactly.Times(10))
            .And.NotContain("0000");
        reads.Should().Be(10);
    }

    [Fact]
    public void Repeated_empty_names_exhaust_the_read_budget()
    {
        var reads = 0;
        Action agree = () => HeadlessFontWarmUp.AgreedName(() =>
        {
            reads++;
            return "";
        }, attempts: 2);

        agree.Should().Throw<InvalidOperationException>();
        reads.Should().Be(2);
    }
}
