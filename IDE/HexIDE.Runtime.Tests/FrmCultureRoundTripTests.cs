using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using AwesomeAssertions.Execution;
using HexIDE.IDE;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Components.InBox;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

public class FrmCultureRoundTripTests
{
    // #7644 measured the culture-sensitive reads and writes of these numeric property lines.
    private const string Source = """
        VERSION 5.00
        Begin VB.Form Form1
           AutoRedraw = -1 'True
           ClientHeight = 3000
           ClientLeft = -60
           ClientTop = -345
           ClientWidth = 4500
           KeyPreview = -1 'True
           BeginProperty Font
              Name = "MS Sans Serif"
              Size = 9.75
              Weight = 400
              Italic = -1 'True
           EndProperty
           Begin VB.CommandButton Command1
              Default = -1 'True
              Cancel = -1 'True
              Left = -1200
              Top = -60
              TabIndex = 0
           End
           Begin VB.TextBox Text1
              MultiLine = -1 'True
              Visible = 0 'False
              TabIndex = 1
           End
           Begin VB.Line Line1
              X1 = -120
              Y1 = -240
           End
           Begin VB.Menu Menu1
              Caption = "File"
              HelpContextID = -5
              NegotiatePosition = 1 'Left
           End
        End
        """;

    [Theory]
    [InlineData("ar-SA")]
    [InlineData("he-IL")]
    [InlineData("fa-IR")]
    [InlineData("sv-SE")]
    [InlineData("de-DE")]
    [InlineData("fr-FR")]
    public async Task Read_ModelsTheSamePropertiesAsInvariantCulture(string culture)
    {
        var source = Source.ReplaceLineEndings("\r\n");
        var expected = await WithCulture("", () => Read(source));
        var actual = await WithCulture(culture, () => Read(source));

        actual.Components.Should().HaveCount(expected.Components.Count);
        using var scope = new AssertionScope();
        for (var i = 0; i < expected.Components.Count; i++)
        {
            var component = actual.Components[i];
            PropertiesOf(component, includePositionLines: true).Should().BeEquivalentTo(PropertiesOf(expected.Components[i], includePositionLines: true),
                "{0} should have the same typed properties under {1}", component.GetPropertyOrDefault(VBProperties.NameProperty), culture);
            component.UnknownRawPropertyLines.Should().Equal(expected.Components[i].UnknownRawPropertyLines);
        }
    }

    [Fact]
    public async Task Read_QuotedFontMetricsKeepTheirValues()
    {
        var source = Source.Replace("Size = 9.75", "Size = \"9.75\"")
            .Replace("Italic = -1 'True", "Italic = \"-1\"").ReplaceLineEndings("\r\n");
        var font = await WithCulture("ar-SA", () => Read(source).Components[0].GetPropertyOrDefault(VBProperties.FontProperty));

        using var scope = new AssertionScope();
        font.Size.Should().Be(9.75);
        font.Italic.Should().BeTrue();
    }

    // VB6 SP6 native and p-code, oracle PR #7662 (reading) and #7682 (writing).
    [Theory]
    [InlineData("9,75", 9.75)]
    [InlineData("9.75", 9.75)]
    [InlineData("8,25", 8.25)]
    public async Task FontSize_ReadsBothDecimalSeparatorsAndSavesAPeriod(string size, double expected)
    {
        var source = WithFontSize(size);
        var sink = new ErrorSink();
        var (form, saved) = await WithFormLocale("de-DE", () =>
        {
            var form = Read(source, sink);
            return (form, Write(form));
        });

        using var scope = new AssertionScope();
        sink.Errors.Should().BeEmpty();
        form.Components[0].GetPropertyOrDefault(VBProperties.FontProperty).Size.Should().Be(expected);
        saved.ReplaceLineEndings("\n").Split('\n').Select(line => line.Trim()).Should().Contain(
            FormattableString.Invariant($"Size            =   {expected}"));
    }

    // VB6 SP6 native and p-code, oracle PR #7662. NaN and exponent refusal are scoped by #7644.
    [Theory]
    [InlineData("en-GB", "9,75")]
    [InlineData("en-GB", "Infinity")]
    [InlineData("de-DE", "Infinity")]
    [InlineData("en-GB", "NaN")]
    [InlineData("de-DE", "NaN")]
    [InlineData("en-GB", "1.234,5")]
    [InlineData("de-DE", "1.234,5")]
    [InlineData("de-DE", "9.75e0")]
    public async Task InvalidFontSize_ReportsTheMemberAndSavesTheOriginalBlock(string culture, string size)
    {
        var source = WithFontSize(size);
        var sink = new ErrorSink();
        var (form, saved) = await WithFormLocale(culture, () =>
        {
            var form = Read(source, sink);
            return (form, Write(form));
        });

        using var scope = new AssertionScope();
        sink.Errors.Should().Equal("Property Size in Font had an invalid value.");
        form.Components[0].TryGetProperty(VBProperties.FontProperty, out _).Should().BeFalse();
        var start = source.IndexOf("   BeginProperty Font", StringComparison.Ordinal);
        var end = source.IndexOf("   EndProperty", start, StringComparison.Ordinal);
        saved.ReplaceLineEndings("\r\n").Should().Contain(source[start..(end + "   EndProperty".Length)]);
    }

    // Oracle PR #7662 measured that X1's comma loads under de-DE and is refused under en-GB.
    [Theory]
    [InlineData("de-DE", true)]
    [InlineData("en-GB", false)]
    public async Task LineCoordinate_ReadsACommaOnlyInACommaDecimalLocale(string culture, bool valid)
    {
        const string line = "      X1 = 100,5 'a comment, unchanged";
        var source = Source.Replace("      X1 = -120", line).ReplaceLineEndings("\r\n");
        var sink = new ErrorSink();
        var form = await WithFormLocale(culture, () => Read(source, sink));
        var saved = await WithFormLocale("en-GB", () => Write(form));

        var component = form.Components.Single(c => c.BaseClass is LineComponentClass);
        using var scope = new AssertionScope();
        if (valid)
        {
            sink.Errors.Should().BeEmpty();
            component.GetPropertyOrDefault(VBProperties.X1Property).Should().Be(100.5);
            saved.ReplaceLineEndings("\n").Split('\n').Should().Contain("      X1 = 100.5 'a comment, unchanged");

            component.SetProperty(VBProperties.X1Property, 120);
            Write(form).Should().Contain("      X1              =   120").And.NotContain("a comment, unchanged");
        }
        else
        {
            sink.Errors.Should().Equal("Property X1 in Line1 had an invalid value.");
            component.TryGetProperty(VBProperties.X1Property, out _).Should().BeFalse();
            saved.ReplaceLineEndings("\n").Split('\n').Should().Contain(line);
        }
    }

    // #7644 round 3 keeps main's English-locale handling outside the measured Font and Line fields.
    [Theory]
    [InlineData("Left")]
    [InlineData("ScaleWidth")]
    public async Task InvalidRootMeasurement_KeepsMainBehaviour(string property)
    {
        const string scale = "   ScaleMode = 0 'User";
        var line = $"   {property} = 100,5";
        var source = Source.Replace("   KeyPreview = -1 'True", scale + "\n" + line).ReplaceLineEndings("\r\n");
        var sink = new ErrorSink();
        var saved = await WithFormLocale("de-DE", () => Write(Read(source, sink)));
        var expected = await WithFormLocale("en-GB", () => Write(Read(source)));

        using var scope = new AssertionScope();
        sink.Errors.Should().BeEmpty();
        saved.Should().Be(expected);
        // Main's own save drops the line and keeps the client's width.
        saved.Should().NotContain("100").And.Contain("   ScaleWidth      =   4500");
    }

    [Theory]
    [InlineData("   KeyPreview = -1 'True", "   ScaleMode = 3,5", null)]
    [InlineData("      Visible = 0 'False", "      Visible = 0,5", "Property Visible in Text1 had an invalid value.")]
    [InlineData("      Left = -1200", "      Left = 100,5", "Property Left in Command1 had an invalid value.")]
    [InlineData("   ClientLeft = -60", "   ClientLeft = 100,5", "Property ClientLeft in Form1 had an invalid value.")]
    public async Task CommaOutsideTheAllowlist_KeepsMainBehaviour(string oldLine, string newLine, string? diagnostic)
    {
        var source = Source.Replace(oldLine, newLine).ReplaceLineEndings("\r\n");
        var sink = new ErrorSink();
        var form = await WithFormLocale("de-DE", () => Read(source, sink));
        var expected = await WithFormLocale("en-GB", () => Read(source));

        using var scope = new AssertionScope();
        sink.Errors.Should().Equal(diagnostic is null ? [] : [diagnostic]);
        form.Scale.Should().Be(expected.Scale);
        for (var i = 0; i < form.Components.Count; i++)
            PropertiesOf(form.Components[i], includePositionLines: true).Should()
                .BeEquivalentTo(PropertiesOf(expected.Components[i], includePositionLines: true));
        Write(form).Should().Be(Write(expected));
        // Main's own save keeps the line as it was read, comma and all.
        Write(form).ReplaceLineEndings("\n").Split('\n').Should().Contain(newLine);
    }

    // #7645, a-forms-startupposition-when-its-file-has-no-line.md: VB6 refuses the file for each number here. The words
    // weren't measured; HexIDE reports them at load in the same way, so it doesn't run them either.
    [Theory]
    [InlineData("2147483648")]
    [InlineData("99.0")]
    [InlineData("2.0")]
    [InlineData("-1")]
    [InlineData("256")]
    [InlineData("4")]
    [InlineData("99")]
    [InlineData("255")]
    [InlineData("abc")]
    [InlineData("\"2\"")]
    public void A_StartUpPosition_that_does_not_load_refuses_to_run(string value)
    {
        var sink = new ErrorSink();
        var form = Read(Source.Replace("   KeyPreview = -1 'True", $"   StartUpPosition = {value} 'comment").ReplaceLineEndings("\r\n"), sink);

        var check = () => VBLoader.CheckFormCanRun(form);

        sink.Errors.Should().ContainSingle().Which.Should().Contain("StartUpPosition");
        check.Should().Throw<NotImplementedException>().WithMessage($"Form1.StartUpPosition = {value} isn't a value VB6 saves (0 to 3).");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   StartUpPosition = 0")]
    [InlineData("   StartUpPosition = 2 'CenterScreen")]
    public void A_StartUpPosition_VB6_saves_or_no_line_still_runs(string line)
    {
        var form = Read(Source.Replace("   KeyPreview = -1 'True", line).ReplaceLineEndings("\r\n"));

        var check = () => VBLoader.CheckFormCanRun(form);

        check.Should().NotThrow();
    }

    // HexIDE's own rule for a repeated line: the last one decides whether the form runs.
    [Theory]
    [InlineData("2", "-1", true)]
    [InlineData("-1", "2", false)]
    [InlineData("2", "99", true)]
    [InlineData("2", "99.0", true)]
    [InlineData("99.0", "2", false)]
    public void A_repeated_StartUpPosition_takes_its_last_line(string first, string second, bool refused)
    {
        var form = Read(Source.Replace("   KeyPreview = -1 'True", $"   StartUpPosition = {first}\n   StartUpPosition = {second}")
            .ReplaceLineEndings("\r\n"));

        var check = () => VBLoader.CheckFormCanRun(form);

        if (refused)
            check.Should().Throw<NotImplementedException>().WithMessage($"*StartUpPosition = {second} *");
        else
            check.Should().NotThrow();
    }

    [Fact]
    public async Task ProgressBarMax_DoesNotAcceptAComma()
    {
        var source = Source.Replace("Begin VB.Form Form1", """
            Object = "{831FDD16-0C5C-11D2-A9FC-0000F8754DA1}#2.0#0"; "MSCOMCTL.OCX"
            Begin VB.Form Form1
               Begin MSComctlLib.ProgressBar Progress1
                  Max = 100,5
               End
            """).ReplaceLineEndings("\r\n");
        var form = await WithFormLocale("de-DE", () => Read(source));
        var bar = form.Components.Single(c => c.BaseClass is ProgressBarComponentClass);

        bar.TryGetProperty(VBProperties.SingleMaxProperty, out _).Should().BeFalse();
        Write(form).ReplaceLineEndings("\n").Split('\n').Should().Contain("      Max = 100,5");
    }

    [Fact]
    public async Task SmallFontSize_SavesWithoutAnExponentAndReloads()
    {
        const double size = 0.00001;
        var saved = await WithFormLocale("de-DE", () => Write(Read(WithFontSize("0.00001"))));
        var sink = new ErrorSink();
        var reloaded = await WithFormLocale("en-GB", () => Read(saved, sink));

        using var scope = new AssertionScope();
        saved.ReplaceLineEndings("\n").Split('\n').Select(line => line.Trim()).Should().Contain("Size            =   0.00001");
        sink.Errors.Should().BeEmpty();
        reloaded.Components[0].GetPropertyOrDefault(VBProperties.FontProperty).Size.Should().Be(size);
    }

    // a-forms-startupposition-when-its-file-has-no-line.md (#7622, #7645) measures the two diagnostics.
    [Theory]
    [InlineData("en-US", -1, "Property StartUpPosition in Form1 had an invalid value.")]
    [InlineData("ar-SA", -1, "Property StartUpPosition in Form1 had an invalid value.")]
    [InlineData("en-US", 99, "Line 2: Property StartUpPosition in Form1 could not be set.")]
    public async Task UndefinedStartupPosition_IsAFormLoadError(string culture, int position, string diagnostic)
    {
        var line = FormattableString.Invariant($"   StartUpPosition = {position}");
        var source = Source.Replace("   KeyPreview = -1 'True", line).ReplaceLineEndings("\r\n");
        var sink = new ErrorSink();
        var (form, saved) = await WithFormLocale(culture, () =>
        {
            var form = Read(source, sink);
            return (form, Write(form));
        });

        using var scope = new AssertionScope();
        sink.Errors.Should().Equal(diagnostic);
        form.Components[0].TryGetProperty(VBProperties.StartUpPositionProperty, out _).Should().BeFalse();
        saved.ReplaceLineEndings("\n").Split('\n').Should().Contain(line);
    }

    [Fact]
    public async Task SignedEnum_ReadsAndWritesAnAsciiMinusUnderArabicCulture()
    {
        // #7644, finding 5. An unnamed enum value exercises HexIDE's enum codec independently of VB6's validation.
        var source = Source.Replace("      TabIndex = 0", "      MousePointer = -1\r\n      TabIndex = 0")
            .ReplaceLineEndings("\r\n");
        var (form, saved) = await WithCulture("ar-SA", () =>
        {
            using var locale = VbLocale.Use(new CultureInfo("ar-SA", false));
            var form = Read(source);
            return (form, Write(form));
        });

        using var scope = new AssertionScope();
        form.Components.Single(c => c.BaseClass is CommandButtonComponentClass)
            .GetPropertyOrDefault(VBProperties.MousePointerProperty).Should().Be((VBCursorType)(-1));
        saved.ReplaceLineEndings("\n").Split('\n').Should().Contain("      MousePointer    =   -1");
        saved.Should().NotContain("\u061c").And.NotContain("\u2212");
    }

    // #7644 round 3 preserves main's English-locale interpretation of carried numbers.
    [Theory]
    [InlineData("de-DE")]
    [InlineData("en-GB")]
    public async Task RawFraction_DoesNotReadTheProgramDecimalSeparator(string culture)
    {
        var (raw, carried) = await WithFormLocale(culture, () =>
            (VBLoader.ParseRawDouble("ScaleWidth = 9,75 'comment"), VBLoader.DesignTimeValue("9,75 'comment").Value));

        using var scope = new AssertionScope();
        raw.Should().BeNull();
        carried.Should().Be("9,75");
    }

    [Theory]
    [InlineData("en-GB")]
    [InlineData("de-DE")]
    [InlineData("fr-FR")]
    [InlineData("ar-SA")]
    public async Task ReadAndWrite_MatchEnglishWhenThreadAndProgramUseTheSameLocale(string culture)
    {
        var source = Source.Replace("      X1 = -120", "      X1 = 100.5").ReplaceLineEndings("\r\n");
        var expected = await WithCulture("en-GB", LoadAndSave);
        var actual = await WithCulture(culture, LoadAndSave);

        actual.Should().BeEquivalentTo(expected);

        (Dictionary<string, object?>[] Properties, string[][] RawLines, string Saved) LoadAndSave()
        {
            using var locale = VbLocale.Use(new CultureInfo(Thread.CurrentThread.CurrentCulture.Name, false));
            var form = Read(source);
            return (form.Components.Select(c => PropertiesOf(c, includePositionLines: true)).ToArray(),
                form.Components.Select(c => c.UnknownRawPropertyLines.ToArray()).ToArray(), Write(form));
        }
    }

    [Theory]
    [InlineData("ar-SA")]
    [InlineData("he-IL")]
    [InlineData("fa-IR")]
    [InlineData("sv-SE")]
    [InlineData("de-DE")]
    [InlineData("fr-FR")]
    public async Task Write_ProducesTheSameTextAsInvariantCulture(string culture)
    {
        var (form, expected) = await WithCulture("", () =>
        {
            var form = Read(Source.ReplaceLineEndings("\r\n"));
            return (form, Write(form));
        });

        var actual = await WithCulture(culture, () => Write(form));

        actual.Should().Be(expected);
    }

    [Theory]
    [InlineData("ar-SA")]
    [InlineData("he-IL")]
    [InlineData("fa-IR")]
    [InlineData("sv-SE")]
    [InlineData("de-DE")]
    [InlineData("fr-FR")]
    public async Task RoundTrip_PreservesTypedProperties(string culture)
    {
        var (form, saved) = await WithCulture(culture, () =>
        {
            var form = Read(Source.ReplaceLineEndings("\r\n"));
            return (form, Write(form));
        });
        var reloaded = await WithCulture("", () => Read(saved));

        reloaded.Components.Should().HaveCount(form.Components.Count);
        for (var i = 0; i < form.Components.Count; i++)
        {
            PropertiesOf(reloaded.Components[i], includePositionLines: false).Should().BeEquivalentTo(PropertiesOf(form.Components[i], includePositionLines: false),
                "{0} should retain its typed properties when saved under {1}", form.Components[i].GetPropertyOrDefault(VBProperties.NameProperty), culture);
        }
    }

    [Theory]
    [InlineData("ar-SA")]
    [InlineData("he-IL")]
    [InlineData("fa-IR")]
    [InlineData("sv-SE")]
    [InlineData("de-DE")]
    [InlineData("fr-FR")]
    public async Task PropertyText_ParsesInvariantNumbers(string culture)
    {
        var (integerParsed, integer, doubleParsed, fraction) = await WithCulture(culture, () =>
        {
            var integerParsed = VBProperties.HelpContextIDProperty.TryParseString("-1", out var integer);
            var doubleParsed = VBProperties.LeftProperty.TryParseString("9.75", out var fraction);
            return (integerParsed, integer, doubleParsed, fraction);
        });

        using var scope = new AssertionScope();
        integerParsed.Should().BeTrue();
        integer.Should().Be(-1);
        doubleParsed.Should().BeTrue();
        fraction.Should().Be(9.75);
    }

    private static string WithFontSize(string value) => Source.Replace("Size = 9.75", $"Size = {value}").ReplaceLineEndings("\r\n");

    private static FormDefinition Read(string source, IDeserializeErrorSink? sink = null) =>
        new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), source, sink ?? new NullSink())!;

    private static string Write(FormDefinition form) => new FormSerializer().Serialize(form, "Form1.frm").frmText;

    // Loaded position records point into their own form. Compare the container name and, for identical
    // input text, the saved position lines along with the rest of the property bag.
    private static Dictionary<string, object?> PropertiesOf(ComponentInstance component, bool includePositionLines) =>
        component.GetAllSetProperties()
            .Where(p => includePositionLines || p.Key != FormDeserializer.LoadedPositionsProperty)
            .ToDictionary(p => p.Key.Name, p => p.Value is IReadOnlyDictionary<PropertyClass, FormDeserializer.LoadedPosition> positions
                ? positions.ToDictionary(pos => pos.Key.Name, pos => (pos.Value.Twips, pos.Value.Line,
                    Container: pos.Value.Container.GetPropertyOrDefault(VBProperties.NameProperty)))
                : p.Value);

    private static Task<T> WithCulture<T>(string culture, Func<T> action) => Task.Run(() =>
    {
        var thread = Thread.CurrentThread;
        var previous = thread.CurrentCulture;
        try
        {
            thread.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            return action();
        }
        finally
        {
            thread.CurrentCulture = previous;
        }
    }, TestContext.Current.CancellationToken);

    private static Task<T> WithFormLocale<T>(string culture, Func<T> action) => WithCulture("", () =>
    {
        using var locale = VbLocale.Use(new CultureInfo(culture, false));
        return action();
    });

    private sealed class ErrorSink : IDeserializeErrorSink
    {
        public List<string> Errors { get; } = [];
        public void LogError(string error) => Errors.Add(error);
    }

    private sealed class NullSink : IDeserializeErrorSink
    {
        public void LogError(string error) { }
    }
}
