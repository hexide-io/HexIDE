using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Threading;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

// VB.Form follows VB6 SP6's measured drop rule: docs/vb6-fidelity-oracle/how-deep-controls-nest-in-a-form.md
// (#5942, #5948, #6004). #6016 measures the same drop rule for the other roots.
public class FormNestingTests
{
    private sealed class Sink : IDeserializeErrorSink
    {
        internal List<(string Key, string Fallback, object[] Arguments)> Errors { get; } = [];
        public void LogError(string error) => throw new InvalidOperationException(error);
        public void LogError(string key, string fallback, params object[] arguments) => Errors.Add((key, fallback, arguments));
    }

    private static FormDefinition Load(string source, Sink sink, IReadOnlyDictionary<int, byte[]>? blobs = null)
    {
        var form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), source, sink, blobs);
        form.Should().NotBeNull("the file should load, with diagnostics {0}",
            string.Join("; ", sink.Errors.Select(e => string.Format(e.Fallback, e.Arguments))));
        return form!;
    }

    private static void AssertDrop(IEnumerable<(string Key, string Fallback, object[] Arguments)> errors, int line, string name)
    {
        var error = errors.Should().ContainSingle().Subject;
        error.Key.Should().Be("Str.ProjectLoad.NestingLimit");
        error.Fallback.Should().Be("Line {0}: Maximum nesting level for controls exceeded with {1}.");
        error.Arguments.Should().Equal(line, name);
    }

    [Theory]
    [InlineData(25)]
    [InlineData(26)]
    public void The_form_keeps_control_levels_through_24(int depth)
    {
        var sink = new Sink();
        var form = Load(NestedPictureBoxForm.Source(depth), sink);
        form.Components.Should().HaveCount(25);
        form.LoadedWithErrors.Should().Be(depth == 26);
        form.CanSaveFaithfully.Should().BeTrue();
        if (depth == 25) sink.Errors.Should().BeEmpty();
        else AssertDrop(sink.Errors, 80, "Picture26");
    }

    // The probe shapes have ten lines before their first control. PictureBoxes have five properties;
    // Command1 has six. This pins the measured lines, not an offset inferred from a different fixture.
    // The other roots use their own headers and MDIForm adds Align to PictureBox1 (#6016).
    private static string ProbeSource(int levels, bool menus = false, string? child = null, string lastProperties = "",
        string root = "VB.Form")
    {
        const string client = "ClientHeight = 3000\r\nClientLeft = 0\r\nClientTop = 0\r\nClientWidth = 3000\r\n";
        const string scale = "ScaleHeight = 3000\r\nScaleWidth = 3000\r\n";
        var (name, properties) = root switch
        {
            "VB.UserControl" => ("UserControl1", client + scale),
            "VB.PropertyPage" => ("PropertyPage1", "Caption = \"PropertyPage1\"\r\n" + client + "PaletteMode = 0\r\n" + scale),
            "VB.MDIForm" => ("MDIForm1", "BackColor = &H8000000C&\r\nCaption = \"MDIForm1\"\r\n" + client + "LinkTopic = \"MDIForm1\"\r\n"),
            _ => ("Form1", "Caption = \"Form1\"\r\n" + client + scale + "StartUpPosition = 3\r\n"),
        };
        var source = new StringBuilder($"VERSION 5.00\r\nBegin {root} {name}\r\n").Append(properties);
        for (var level = 1; level <= levels; level++)
        {
            source.Append(menus ? $"Begin VB.Menu mnu{level}\r\nCaption = \"Menu\"\r\n"
                : $"Begin VB.PictureBox PictureBox{level}\r\nHeight = 2000\r\nLeft = 10\r\nTop = 10\r\nWidth = 2000\r\nTabIndex = {level - 1}\r\n");
            if (level == 1 && root == "VB.MDIForm") source.Append("Align = 1\r\n");
        }
        source.Append(lastProperties);
        source.Append(child);
        for (var level = 0; level <= levels; level++) source.Append("End\r\n");
        return source.Append($"Attribute VB_Name = \"{name}\"\r\n").ToString();
    }

    private const string Command = "Begin VB.CommandButton Command1\r\nCaption = \"Go\"\r\nHeight = 375\r\n"
        + "Left = 10\r\nTop = 10\r\nWidth = 1215\r\nTabIndex = 25\r\nEnd\r\n";

    [Fact]
    public void PictureBox25_and_its_child_are_dropped_at_measured_line_161()
    {
        var sink = new Sink();
        var form = Load(ProbeSource(25, child: Command), sink);
        form.Components.Should().HaveCount(25);
        form.Components.Select(c => c.GetPropertyOrDefault(VBProperties.NameProperty))
            .Should().NotContain("PictureBox25").And.NotContain("Command1");
        form.LoadedWithErrors.Should().BeTrue();
        AssertDrop(sink.Errors, 161, "PictureBox25");
    }

    [Fact]
    public void Command1_at_level_25_is_dropped_at_measured_line_162()
    {
        var sink = new Sink();
        var form = Load(ProbeSource(24, child: Command), sink);
        form.Components.Should().HaveCount(25);
        form.LoadedWithErrors.Should().BeTrue();
        AssertDrop(sink.Errors, 162, "Command1");
    }

    [Theory]
    [InlineData(24)]
    [InlineData(25)]
    public void Menus_follow_the_measured_boundary_and_line_61(int levels)
    {
        var sink = new Sink();
        var form = Load(ProbeSource(levels, menus: true), sink);
        form.Components.Should().HaveCount(25);
        form.LoadedWithErrors.Should().Be(levels == 25);
        if (levels == 24) sink.Errors.Should().BeEmpty();
        else AssertDrop(sink.Errors, 61, "mnu25");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_final_Font_block_ends_before_the_reported_line(bool hasChild)
    {
        var sink = new Sink();
        var form = Load(ProbeSource(25, child: hasChild ? Command : null,
            lastProperties: "BeginProperty Font\r\nName = \"Arial\"\r\nSize = 12\r\nEndProperty\r\n"), sink);
        form.Components.Should().HaveCount(25);
        AssertDrop(sink.Errors, 165, "PictureBox25");
    }

    // Multiple drops and carried controls are #6004's reasoned recovery policy, not further VB6 measurements.
    [Fact]
    public void Two_siblings_are_reported_in_file_order()
    {
        var sink = new Sink();
        var form = Load(ProbeSource(24, child: Command + Command.Replace("Command1", "Command2")), sink);
        form.Components.Should().HaveCount(25);
        form.LoadedWithErrors.Should().BeTrue();
        sink.Errors.Select(e => e.Key).Should().Equal("Str.ProjectLoad.NestingLimit", "Str.ProjectLoad.NestingLimit");
        sink.Errors.Select(e => string.Format(e.Fallback, e.Arguments)).Should().Equal(
            "Line 162: Maximum nesting level for controls exceeded with Command1.",
            "Line 170: Maximum nesting level for controls exceeded with Command2.");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Depth_10000_is_cut_before_recursive_loading_on_a_one_MB_stack(bool carried)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                var source = NestedPictureBoxForm.Source(10_000);
                if (carried) source = source.Replace("VB.PictureBox Picture4", "NoSuchLib.Gadget Picture4");
                var sink = new Sink();
                var form = Load(source, sink);
                form.CanSaveFaithfully.Should().BeTrue();
                form.LoadedWithErrors.Should().BeTrue();
                // Carrying an unknown class still reports its existing diagnostic, beside the single nesting error.
                sink.Errors.Should().HaveCount(carried ? 2 : 1);
                sink.Errors.Count(e => e.Key == "Str.ProjectLoad.UnknownControl").Should().Be(carried ? 1 : 0);
                AssertDrop(sink.Errors.Where(e => e.Key != "Str.ProjectLoad.UnknownControl"), 80, "Picture26");
                form.Components.Should().HaveCount(carried ? 3 : 25);
                if (carried)
                {
                    var block = form.Components[2].PreservedChildSubtrees.Should().ContainSingle().Subject.Text;
                    BeginCount(block).Should().Be(22);
                    block.Should().Contain("Picture25").And.NotContain("Picture26");
                }
                var (text, frx) = new FormSerializer().Serialize(form, "Form1.frm");
                frx.Should().BeNull();
                BeginCount(text).Should().Be(25);
                text.Should().NotContain("Picture26");
                var reloadedSink = new Sink();
                var reloaded = Load(text, reloadedSink);
                reloaded.Components.Should().HaveCount(carried ? 3 : 25);
                reloaded.LoadedWithErrors.Should().BeFalse();
                reloadedSink.Errors.Select(e => e.Key).Should().Equal(carried ? ["Str.ProjectLoad.UnknownControl"] : Array.Empty<string>());
            }
            catch (Exception ex) { error = ex; }
        }, 1024 * 1024);
        thread.Start();
        thread.Join();
        if (error is not null) ExceptionDispatchInfo.Capture(error).Throw();
    }

    // Blob handling is HexIDE's save policy (#6004); VB6's companion bytes after a drop are unmeasured.
    // Dummy records follow BlobLossGateTests.AModelledPropertyCarryingABlob_DoesNotHoldTheFormReadOnly.
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Only_kept_citations_count_towards_the_binary_save_gate(bool shared, bool missing)
    {
        var source = ProbeSource(25, lastProperties: "Picture = \"Form1.frx\":0000\r\n")
            .Replace("Begin VB.PictureBox PictureBox1\r\n", "Begin VB.PictureBox Kept\r\nPicture = \"Form1.frx\":"
                + (shared ? "0000" : "0004") + "\r\nEnd\r\nBegin VB.PictureBox PictureBox1\r\n");
        var sink = new Sink();
        var blobs = missing ? null : new Dictionary<int, byte[]> { [0] = [1, 2, 3, 4], [4] = [9, 8, 7, 6] };
        var form = Load(source, sink, blobs);
        AssertDrop(sink.Errors, 165, "PictureBox25");
        form.CanSaveFaithfully.Should().Be(!missing);
        form.CitedCompanionBlobCount.Should().Be(1);
        if (missing) return;
        var (text, frx) = new FormSerializer().Serialize(form, "Form1.frm");
        frx.Should().Equal(blobs![shared ? 0 : 4]);
        FrxDeserializer.CitedOffsets(text).Should().ContainSingle().Which.Should().Be(0);
        text.Should().NotContain("PictureBox25");
    }

    [Fact]
    public void A_missing_record_cited_only_inside_the_drop_does_not_block_Save_As()
    {
        var sink = new Sink();
        var form = Load(ProbeSource(25, child: Command.Replace("Caption = \"Go\"", "Picture = \"Form1.frx\":0000")), sink);
        form.CanSaveFaithfully.Should().BeTrue();
        form.CitedCompanionBlobCount.Should().Be(0);
        AssertDrop(sink.Errors, 161, "PictureBox25");
    }

    // The 25-level cases use the VB6 SP6 headers and log lines in #6016 (oracle PR #6082).
    // The 101-level case checks that HexIDE recovers even beyond its former depth-100 guard.
    [Theory]
    [InlineData("VB.UserControl", "UserControl1", 25, 159)]
    [InlineData("VB.PropertyPage", "PropertyPage1", 25, 161)]
    [InlineData("VB.MDIForm", "MDIForm1", 25, 161)]
    [InlineData("VB.UserControl", "UserControl1", 101, 159)]
    public void Other_roots_drop_PictureBox25_and_its_subtree(string root, string name, int levels, int line)
    {
        var sink = new Sink();
        var form = Load(ProbeSource(levels, root: root), sink);
        form.Components.Should().HaveCount(25);
        form.Components.Select(c => c.GetPropertyOrDefault(VBProperties.NameProperty))
            .Should().Equal(Enumerable.Range(1, 24).Select(level => $"PictureBox{level}").Prepend(name));
        form.LoadedWithErrors.Should().BeTrue();
        AssertDrop(sink.Errors, line, "PictureBox25");
    }

    [Fact]
    public void An_MDIForm_keeps_all_24_levels_without_errors()
    {
        var sink = new Sink();
        var form = Load(ProbeSource(24, root: "VB.MDIForm"), sink);
        form.Components.Should().HaveCount(25);
        form.LoadedWithErrors.Should().BeFalse();
        sink.Errors.Should().BeEmpty();
    }

    // The MDI writer uses the original header (#5313), so even a dropped control's record matters to Save As.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_MDIForm_save_still_depends_on_a_dropped_controls_companion_record(bool missing)
    {
        var source = ProbeSource(25, lastProperties: "Picture = \"MDIForm1.frx\":0000\r\n", root: "VB.MDIForm");
        byte[] record = [4, 0, 0, 0, 1, 2, 3, 4];
        var blobs = missing ? null : new Dictionary<int, byte[]> { [0] = record };
        var sink = new Sink();
        var form = Load(source, sink, blobs);
        form.Components.Should().HaveCount(25);
        form.CanSaveFaithfully.Should().Be(!missing);
        form.CitedCompanionBlobCount.Should().Be(1);

        var (text, frx) = new FormSerializer().Serialize(form, "Copy.frm");
        text.Should().Contain("Begin VB.PictureBox PictureBox25");
        if (missing)
        {
            text.Should().NotContain(".frx\":");
            frx.Should().BeNull();
            var error = sink.Errors.Should().ContainSingle(e => e.Key == "Str.ProjectLoad.MissingRecord").Subject;
            error.Arguments.Should().Equal("Picture", "PictureBox25");
            return;
        }

        text.Should().Contain("Picture = \"Copy.frx\":0000");
        frx.Should().Equal(record);
    }

    // Review case for #6016: two records, the dropped control's first. The copy must cite each control's own record.
    [Fact]
    public void An_MDIForm_copy_cites_each_controls_own_record_when_the_dropped_one_comes_first()
    {
        byte[] a = [4, 0, 0, 0, 1, 2, 3, 4];
        byte[] b = [4, 0, 0, 0, 9, 8, 7, 6];
        var source = ProbeSource(25, lastProperties: "Picture = \"MDIForm1.frx\":0000\r\n", root: "VB.MDIForm");
        var tail = "End\r\nAttribute VB_Name";
        source = source.Replace(tail, "Begin VB.PictureBox Kept\r\nAlign = 2\r\nHeight = 500\r\nLeft = 0\r\nTop = 2500\r\n"
            + "Width = 3000\r\nPicture = \"MDIForm1.frx\":0008\r\nTabIndex = 25\r\nEnd\r\n" + tail);
        var sink = new Sink();
        var form = Load(source, sink, new Dictionary<int, byte[]> { [0] = a, [8] = b });
        AssertDrop(sink.Errors, 162, "PictureBox25");
        form.CanSaveFaithfully.Should().BeTrue();

        var (text, frx) = new FormSerializer().Serialize(form, "Copy.frm");
        frx.Should().NotBeNull();
        var records = FrxDeserializer.Read(frx!, text);
        var cited = CitationsByControl(text);
        cited.Keys.Should().BeEquivalentTo(["PictureBox25", "Kept"]);
        records[cited["PictureBox25"]].Should().Equal(a);
        records[cited["Kept"]].Should().Equal(b);

        var reloadedSink = new Sink();
        var reloaded = Load(text, reloadedSink, records);
        reloadedSink.Errors.Should().ContainSingle().Which.Arguments[1].Should().Be("PictureBox25");
        reloaded.CanSaveFaithfully.Should().BeTrue();
        reloaded.Components.Select(c => c.GetPropertyOrDefault(VBProperties.NameProperty)).Should().Contain("Kept");
        var (again, againFrx) = new FormSerializer().Serialize(reloaded, "Copy.frm");
        againFrx.Should().NotBeNull();
        var againRecords = FrxDeserializer.Read(againFrx!, again);
        var againCited = CitationsByControl(again);
        againRecords[againCited["PictureBox25"]].Should().Equal(a);
        againRecords[againCited["Kept"]].Should().Equal(b);
    }

    private static Dictionary<string, int> CitationsByControl(string text)
    {
        var result = new Dictionary<string, int>();
        var scope = new Stack<string>();
        foreach (var raw in text.ReplaceLineEndings("\n").Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith("Begin ", StringComparison.Ordinal))
                scope.Push(line.Split(' ')[^1]);
            else if (line == "End" && scope.Count > 0)
                scope.Pop();
            else if (line.StartsWith("Picture ", StringComparison.Ordinal) && FrxDeserializer.CitedOffsets(line).ToList() is [var offset])
                result[scope.Peek()] = offset;
        }
        return result;
    }

    [Fact]
    public void The_saved_form_contains_only_the_25_kept_components_and_reloads_cleanly()
    {
        var sink = new Sink();
        var form = Load(NestedPictureBoxForm.Source(30), sink);
        AssertDrop(sink.Errors, 80, "Picture26");
        var (text, _) = new FormSerializer().Serialize(form, "Form1.frm");
        BeginCount(text).Should().Be(25);
        text.Should().NotContain("Picture26");
        var reloadedSink = new Sink();
        var reloaded = Load(text, reloadedSink);
        reloaded.Components.Should().HaveCount(25);
        reloaded.LoadedWithErrors.Should().BeFalse();
        reloadedSink.Errors.Should().BeEmpty();
    }

    // VB6 was not measured with a TabStrip at level 25. The supervisor's ruling in #6016
    // applies the form's validation order to UserControl, PropertyPage and MDIForm roots.
    [Theory]
    [InlineData("VB.Form", 162)]
    [InlineData("VB.UserControl", 160)]
    public void Dropped_controls_are_removed_before_TabStrip_validation(string root, int line)
    {
        var source = ProbeSource(24, child: "Begin MSComctlLib.TabStrip Strip1\r\nBeginProperty Tabs\r\nNumTabs = 1\r\n"
            + "BeginProperty Tab1\r\nImageVarType = 8\r\nEndProperty\r\nEndProperty\r\nEnd\r\n", root: root);
        var sink = new Sink();
        var form = Load(source, sink);
        form.Components.Should().HaveCount(25);
        AssertDrop(sink.Errors, line, "Strip1");
    }

    private static int BeginCount(string text) => text.ReplaceLineEndings("\n").Split('\n')
        .Count(line => line.TrimStart().StartsWith("Begin ", StringComparison.Ordinal));
}
