using System.IO;
using System.Linq;
using HexIDE.IDE;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// Where a form's client area starts and how large it is, for numbers in its file that aren't whole pixels or whole twips.
/// VB6 SP6's answers, native and p-code the same: docs/vb6-fidelity-oracle/a-forms-saved-client-size-in-whole-pixels.md.
/// </summary>
public class SavedFormEdgesTests
{
    private sealed record Reading(string Kind, bool Across, string Place, string Size, int ClientPlace, int ClientSize);

    private static readonly Reading[] Readings = File
        .ReadLines(Path.Join(RepoTree.Root(), "IDE", "HexIDE.Runtime.Tests", "TestData", "FormEdges", "form-edges.tsv"))
        .Skip(1).Select(line => line.Split('\t'))
        .Select(cells => new Reading(cells[0], cells[1] == "across", cells[2], cells[3], int.Parse(cells[4]), int.Parse(cells[5]))).ToArray();

    [Theory]
    [InlineData("sizable", "", 111)]
    [InlineData("BorderStyle 0", "   BorderStyle = 0", 60)]
    [InlineData("BorderStyle 1", "   BorderStyle = 1", 60)]
    [InlineData("BorderStyle 4", "   BorderStyle = 4", 60)]
    public void Its_client_area_starts_and_ends_where_VB6_puts_it(string kind, string border, int count)
    {
        var readings = Readings.Where(reading => reading.Kind == kind).ToList();
        readings.Should().HaveCount(count);

        readings.Select(reading => (reading, Is: Edges(reading, border)))
            .Where(pair => pair.Is != (pair.reading.ClientPlace, pair.reading.ClientSize))
            .Select(pair => $"{pair.reading} is {pair.Is}").Should().BeEmpty();
    }

    private static (double Place, double Size) Edges(Reading reading, string border)
    {
        var (left, width) = reading.Across ? (reading.Place, reading.Size) : ("3000", "4500");
        var (top, height) = reading.Across ? ("3000", "4500") : (reading.Place, reading.Size);
        var source = $"""
            VERSION 5.00
            Begin VB.Form Form1
               Caption = "Edges"
            {border}
               ClientLeft = {left}
               ClientTop = {top}
               ClientWidth = {width}
               ClientHeight = {height}
               StartUpPosition = 0
            End
            Attribute VB_Name = "Form1"

            """;
        var form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), source.ReplaceLineEndings("\r\n"),
            Substitute.For<IDeserializeErrorSink>())!;
        var client = FormClientRectangle.For(form.Components[0]);
        return reading.Across ? (client.X, client.Width) : (client.Y, client.Height);
    }
}
