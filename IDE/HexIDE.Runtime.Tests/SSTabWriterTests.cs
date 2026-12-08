using System;
using System.IO;
using System.Linq;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Components.InBox;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

public class SSTabWriterTests
{
    [Theory]
    [InlineData("sstab")]
    [InlineData("sstab-resaved")]
    public void MeasuredCorpusWritesBackExactlyIncludingCompanion(string directory)
    {
        var root = RepoTree.Root();
        var path = Path.Combine(root, "corpus", "inbox-controls", "pending", directory, "Form1.frm");
        var source = File.ReadAllText(path);
        var companion = File.ReadAllBytes(Path.ChangeExtension(path, ".frx"));
        var form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "Probe"),
            source, new Sink(), FrxDeserializer.Read(companion, source))!;

        var (text, bytes) = new FormSerializer().Serialize(form, "Form1.frm");

        text.ReplaceLineEndings().Should().Be(source.ReplaceLineEndings());
        bytes.Should().Equal(companion);
    }

    [Fact]
    public void EditedExtenderKeepsPageMetadataInMeasuredOrderAndAddsRequiredHeight()
    {
        var source = Form(Lists + "\n" + Flags + """

            _ExtentX = 8811
            _ExtentY = 5636
            _Version = 393216
            TabCaption(0) = "First"
            TabCaption(1) = "Second"
            TabMaxWidth = 1500
            """).Replace("TabHeight = 520", "TabEnabled(0) = 0\nTabVisible(1) = 0");
        var form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "Probe"),
            source, new Sink())!;
        var tab = form.Components.Single(c => c.BaseClass is SSTabComponentClass);
        tab.SetProperty(VBProperties.LeftProperty, 20d);

        var (text, _) = new FormSerializer().Serialize(form, "Form1.frm");
        var lines = text.ReplaceLineEndings("\n");
        lines.Should().Contain("Left            =   300");
        lines.Should().Contain("TabHeight       =   520");
        lines.Should().Contain("TabMaxWidth = 1500");
        lines.Should().NotContain("TabEnabled(").And.NotContain("TabVisible(");
        lines.IndexOf("_Version", StringComparison.Ordinal).Should().BeLessThan(lines.IndexOf("TabHeight", StringComparison.Ordinal));
        lines.IndexOf("TabHeight", StringComparison.Ordinal).Should().BeLessThan(lines.IndexOf("TabCaption(0)", StringComparison.Ordinal));
        lines.IndexOf("TabCaption(0)", StringComparison.Ordinal).Should().BeLessThan(lines.IndexOf("Tab(0).ControlEnabled", StringComparison.Ordinal));
        lines.IndexOf("Tab(0).ControlCount", StringComparison.Ordinal).Should().BeLessThan(lines.IndexOf("TabCaption(1)", StringComparison.Ordinal));
        // The designer now maintains page metadata when membership changes (#2301).
        form.CanSaveFaithfully.Should().BeTrue();
    }

    // Forms C and D, VB6 SP6 IDE save: https://github.com/hexide-io/HexIDE/pull/6445
    [Theory]
    [InlineData("Text1(5)")]
    [InlineData("Nothing1")]
    public void UntouchedSaveDropsAnUnresolvedPageEntry(string name)
    {
        var source = ArrayForm(PageZero + "\n" + $"""
            Tab(1).Control(0) = "{name}"
            Tab(1).ControlCount = 1
            """);

        SavedControlLines(source).Should().Equal(
            "Tab(0).Control(0) = \"Text1(0)\"",
            "Tab(0).ControlCount = 1",
            "Tab(1).ControlCount=   0");
    }

    // Form E, VB6 SP6 IDE save: https://github.com/hexide-io/HexIDE/pull/6467
    [Fact]
    public void UntouchedSaveRenumbersTheEntryAfterAnUnresolvedFirstEntry()
    {
        var source = ArrayForm("""
            Tab(0).Control(0) = "Nothing1"
            Tab(0).Control(1) = "Text1(0)"
            Tab(0).ControlCount = 2
            Tab(1).Control(0) = "Text1(1)"
            Tab(1).ControlCount = 1
            """);

        SavedControlLines(source).Should().Equal(
            "Tab(0).Control(0)=   \"Text1(0)\"",
            "Tab(0).ControlCount=   1",
            "Tab(1).Control(0) = \"Text1(1)\"",
            "Tab(1).ControlCount = 1");
    }

    // Form H: https://github.com/hexide-io/HexIDE/pull/6467. HexIDE keeps the order read (#6456).
    [Fact]
    public void UntouchedSaveCompactsTheListInReadOrder()
    {
        var source = ArrayForm(PageZero + "\n" + """
            Tab(1).Control(0) = "Text1(1)"
            Tab(1).Control(1) = "Text1(3)"
            Tab(1).Control(2) = "Text1(9)"
            Tab(1).Control(3) = "Text1(2)"
            Tab(1).Control(4) = "Text1(4)"
            Tab(1).ControlCount = 5
            """, elements: 5);

        SavedControlLines(source).Should().Equal(
            "Tab(0).Control(0) = \"Text1(0)\"",
            "Tab(0).ControlCount = 1",
            "Tab(1).Control(0) = \"Text1(1)\"",
            "Tab(1).Control(1) = \"Text1(3)\"",
            "Tab(1).Control(2)=   \"Text1(2)\"",
            "Tab(1).Control(3)=   \"Text1(4)\"",
            "Tab(1).ControlCount=   4");
    }

    // These variants of form C retain their saved lines at HexIDE's #6456 boundaries.
    [Theory]
    [InlineData("outside")]
    [InlineData("carried")]
    [InlineData("enabled")]
    [InlineData("refused")]
    public void UntouchedSaveKeepsTheListOutsideTheMeasuredCases(string variant)
    {
        var pageZero = variant == "refused" ? PageZero.Replace("Text1(0)", "Text1") : PageZero;
        var name = variant == "outside" ? "Command1" : "Text1(5)";
        var enabled = variant == "enabled" ? "\nTab(1).Control(0).Enabled = 0" : "";
        var lists = pageZero + "\n" + $"""
            Tab(1).Control(0) = "{name}"{enabled}
            Tab(1).ControlCount = 1
            """;
        var outside = variant switch
        {
            "outside" => "Begin VB.CommandButton Command1\nEnd",
            "carried" => "Begin NoSuchLib.Gadget Gadget1\nEnd",
            _ => ""
        };
        var source = ArrayForm(lists, outside: outside);

        SavedControlLines(source, variant == "carried" ? Substitute.For<IDeserializeErrorSink>() : new Sink())
            .Should().Equal(ControlLines(lists));
    }

    private static string[] SavedControlLines(string source, IDeserializeErrorSink? sink = null)
    {
        var form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "Probe"),
            source, sink ?? new Sink())!;
        var (text, _) = new FormSerializer().Serialize(form, "Form1.frm");
        return ControlLines(text);
    }

    private static string[] ControlLines(string text) => text.ReplaceLineEndings("\n").Split('\n')
        .Select(line => line.TrimStart())
        .Where(line => line.StartsWith("Tab(", StringComparison.Ordinal)
            && (line.Contains(".ControlCount", StringComparison.Ordinal)
                || line.Contains(".Control(", StringComparison.Ordinal) && !line.Contains(".Enabled", StringComparison.Ordinal)))
        .ToArray();

    private static string ArrayForm(string lists, int elements = 3, string outside = "")
    {
        var children = string.Join("\n", Enumerable.Range(0, elements).Select(index => $"""
            Begin VB.TextBox Text1
               Index = {index}
               Left = {(index == 0 ? 120 : -74880)}
               Top = {600 * (index + 1)}
            End
            """));
        return $$"""
            VERSION 5.00
            Begin VB.Form Form1
               Begin TabDlg.SSTab SSTab1
                  Width = 4995
                  Height = 3195
                  _ExtentX = 8811
                  _ExtentY = 5636
                  Tabs = 2
                  Tab = 0
                  TabHeight = 520
                  Tab(0).ControlEnabled = -1
                  Tab(1).ControlEnabled = 0
                  {{lists}}
                  {{children}}
               End
               {{outside}}
            End
            Attribute VB_Name = "Form1"
            """;
    }

    private const string PageZero = """
        Tab(0).Control(0) = "Text1(0)"
        Tab(0).ControlCount = 1
        """;

    private sealed class Sink : IDeserializeErrorSink
    {
        public void LogError(string message) => throw new InvalidOperationException(message);
    }

    private static string Form(string metadata) => $$"""
        VERSION 5.00
        Begin VB.Form Form1
           Begin TabDlg.SSTab SSTab1
              Width = 4995
              Height = 3195
              Tabs = 2
              Tab = 1
              TabHeight = 520
              {{metadata}}
              Begin VB.CommandButton Cmd
                 Left = -74670
                 Top = 630
                 Width = 1515
                 Height = 495
              End
              Begin VB.TextBox Txt
                 Left = 480
                 Top = 1230
                 Width = 1215
                 Height = 390
              End
           End
        End
        Attribute VB_Name = "Form1"
        """;

    private const string Lists = """
        Tab(0).Control(0) = "Cmd"
        Tab(0).ControlCount = 1
        Tab(1).Control(0) = "Txt"
        Tab(1).ControlCount = 1
        """;
    private const string Flags = """
        Tab(0).ControlEnabled = 0
        Tab(1).ControlEnabled = -1
        """;
}
