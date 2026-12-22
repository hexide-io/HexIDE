using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using AwesomeAssertions.Execution;
using HexIDE.IDE;
using HexIDE.Runtime.Components;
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
    public async Task Read_FontMetricStringConversionMatchesInvariantCulture()
    {
        var source = Source.Replace("Size = 9.75", "Size = \"9.75\"")
            .Replace("Italic = -1 'True", "Italic = \"-1\"").ReplaceLineEndings("\r\n");
        var expected = await WithCulture("", () => Read(source).Components[0].GetPropertyOrDefault(VBProperties.FontProperty));
        var actual = await WithCulture("ar-SA", () => Read(source).Components[0].GetPropertyOrDefault(VBProperties.FontProperty));

        actual.Should().Be(expected);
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

    private static FormDefinition Read(string source) =>
        new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), source, new NullSink())!;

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

    private sealed class NullSink : IDeserializeErrorSink
    {
        public void LogError(string error) { }
    }
}
