using HexIDE.Language;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// Where HexIDE's VB6 reader hangs a member's attribute run (#7323), and the read-only region it puts over the run
/// (#7369).
/// </summary>
public class Vb6HangingRegionsTests
{
    private static int EndOf(string text, string line) => text.IndexOf(line, StringComparison.Ordinal) + line.Length;

    public static IEnumerable<TheoryDataRow<string, (int Anchor, int LastContentEnd)[]>> Runs()
    {
        const string procedure = "Option Explicit\r\nPublic Sub Go()\r\nAttribute Go.VB_Description = \"Goes\"\r\n" +
                                 "Attribute Go.VB_UserMemId = 0\r\n    Debug.Print 1\r\nEnd Sub\r\n";
        yield return new(procedure, [(EndOf(procedure, "Public Sub Go()"), EndOf(procedure, "Attribute Go.VB_UserMemId = 0"))]);

        // Under a statement VB6 gives the run to no member, so nothing hangs. HexIDE leaves it as code, visible and
        // editable, where VB6's IDE hides it (docs/vb6-fidelity-oracle/member-attributes-where-vb6-attaches-them-and-what-its-ide-writes.md).
        const string orphan = "Option Explicit\r\nPublic Sub Go()\r\n    Debug.Print 1\r\nAttribute Go.VB_Description = \"Goes\"\r\nEnd Sub\r\n";
        yield return new(orphan, []);

        const string property = "Public Property Get Total() As Long\r\nAttribute Total.VB_Description = \"The total\"\r\nEnd Property\r\n" +
                                "Public Property Let Total(ByVal Value As Long)\r\nAttribute Total.VB_Description = \"Sets it\"\r\nEnd Property\r\n";
        yield return new(property, [
            (EndOf(property, "Get Total() As Long"), EndOf(property, "\"The total\"")),
            (EndOf(property, "(ByVal Value As Long)"), EndOf(property, "\"Sets it\""))
        ]);

        const string variable = "Option Explicit\r\nPublic Total As Long\r\nAttribute Total.VB_VarDescription = \"The total\"\r\n";
        yield return new(variable, [(EndOf(variable, "Public Total As Long"), EndOf(variable, "\"The total\""))]);

        const string continued = "Option Explicit\r\nPublic Function Total( _\r\n    ByVal Rate As Double) As Double\r\n" +
                                 "Attribute Total.VB_Description = \"The total\"\r\nEnd Function\r\n";
        yield return new(continued, [(EndOf(continued, "ByVal Rate As Double) As Double"), EndOf(continued, "\"The total\""))]);

        const string singleAttribute = "Option Explicit\r\nPublic Sub Go()\r\nAttribute Go.VB_Description = \"Goes\"\r\n    Debug.Print 1\r\nEnd Sub\r\n";
        yield return new(singleAttribute, [(EndOf(singleAttribute, "Public Sub Go()"), EndOf(singleAttribute, "\"Goes\""))]);
    }

    [Theory]
    [MemberData(nameof(Runs))]
    public void RunsHangFromTheLinesTheyDescribe(string text, (int Anchor, int LastContentEnd)[] expected)
    {
        new Vb6ReadOnlyRegionReader().HangingRegions(text, 0)
            .Select(run => (run.Anchor, run.LastContentEnd)).Should().Equal(expected);
    }

    // VB6's half of ReadOnlySectionProviderTests, before and after its edit above Total (#7501).
    [Theory]
    [InlineData("", 390, 425, 427, 511, 513)]
    [InlineData("' a comment\r\n", 403, 438, 440, 524, 526)]
    public void AFunctionsTwoAttributesHangFromItsDeclaration(string inserted, int lineStart, int anchor,
        int start, int lastContentEnd, int end)
    {
        var format = new Vb6ProjectFileFormat();
        var project = new ProjectDefinition(VBProjectType.EXE, "P") { Format = format };
        var module = new ModuleDefinition(project, "Order", ModuleKind.ClassModule);
        module.UpdateCode("Option Explicit\r\n\r\n" + inserted +
            "Public Function Total() As Currency\r\n" +
            "Attribute Total.VB_Description = \"The order total\"\r\n" +
            "Attribute Total.VB_UserMemId = 0\r\n" +
            "    Total = 0\r\nEnd Function\r\n\r\nPublic Sub Clear()\r\nEnd Sub\r\n");
        var prefix = format.CodePrefix(module);
        var text = prefix + module.Code;
        var reader = format.Regions.Reader;
        var run = new TextRegion(start, end, Anchor: anchor);

        reader.Regions(text, prefix.Length, format.PrefixCarriesName(module)).Should().Equal(new TextRegion(0, 371), run);
        reader.HangingRegions(text, prefix.Length).Should().Equal(
            new HangingRegion(run, lineStart, anchor, lastContentEnd, new HangingRegionKey("TOTAL", 0), "Total"));
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    [InlineData("\r")]
    public void RegionsCoverTheMemberAttributeRun(string newline)
    {
        var text = """
            Sub Foo()
            Attribute Foo.VB_Description = "hidden"
                x = 123
            End Sub
            """.ReplaceLineEndings(newline);
        var expected = new TextRegion(text.IndexOf("Attribute", StringComparison.Ordinal),
            text.IndexOf("    x", StringComparison.Ordinal), OpenEnded: false,
            Anchor: text.IndexOf("Foo()", StringComparison.Ordinal) + "Foo()".Length);

        new Vb6ReadOnlyRegionReader().Regions(text, 0).Should().Equal(expected);
    }
}
