using System.Buffers.Binary;
using System.Collections.Generic;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

// #1631, issuecomment-6426450412: VB6 SP6 IDE saves; native and p-code agreed.
public class UserControlFileTests
{
    private sealed class Sink : IDeserializeErrorSink
    {
        public void LogError(string error) => throw new InvalidOperationException(error);
    }

    private static string InstanceBlock(string properties) =>
        $"   Begin P.Dial Dial1 \n{properties.ReplaceLineEndings("\n")}\n   End\n";

    private static string Save(string settings, string properties) => Save(settings, properties, null).frmText;

    private static (string frmText, byte[]? frxContent) Save(string settings, string properties, byte[]? companion)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var reader = new FormDeserializer();
        var part = reader.Deserialize(project,
            $"VERSION 5.00\nBegin VB.UserControl Dial\n{settings}\nEnd\n", new Sink())!;
        var registry = new Dictionary<string, ComponentBaseClass>();
        registry.Add("P.Dial", UserControlComponentClass.ForModule("P.Dial", part, registry));
        var source = $"VERSION 5.00\nBegin VB.Form Form1\n{InstanceBlock(properties)}   Begin VB.CommandButton Command1\n   End\nEnd\n";
        var records = companion is null ? null : FrxDeserializer.Read(companion, source);
        var form = reader.Deserialize(project, source, new Sink(), frxBlobs: records, extraComponents: registry)!;
        var (frmText, frxContent) = new FormSerializer().Serialize(form, "Form1.frm");
        return (frmText.ReplaceLineEndings("\n"), frxContent);
    }

    [Theory]
    [InlineData("AccessKeys      =   \"q\"")]
    [InlineData("Alignable       =   -1  'True")]
    [InlineData("BackStyle       =   0  'Transparent")]
    [InlineData("CanGetFocus     =   0   'False")]
    [InlineData("ControlContainer=   -1  'True")]
    [InlineData("DataBindingBehavior=   1  'vbSimpleBound")]
    [InlineData("DefaultCancel   =   -1  'True")]
    [InlineData("ForwardFocus    =   -1  'True")]
    [InlineData("InvisibleAtRuntime=   -1  'True")]
    [InlineData("Windowless      =   -1  'True")]
    public void Ctl_settings_keep_VB6s_saved_spelling(string line)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var part = new FormDeserializer().Deserialize(project,
            $"VERSION 5.00\nBegin VB.UserControl Dial\n   {line}\nEnd\n", new Sink())!;
        new FormSerializer().Serialize(part, "Dial.ctl").frmText.ReplaceLineEndings("\n")
            .Should().Contain($"   {line}\n");
    }

    [Fact]
    public void Nonfocusable_instance_drops_TabIndex()
    {
        Save("CanGetFocus = 0", "TabIndex = 3").Should().NotContain("TabIndex");
    }

    [Fact]
    public void Invisible_instance_keeps_Tag_and_omits_unsupported_extender_lines()
    {
        // UCInvis1 (#1631) measured the size and TabIndex omissions. Visible is absent from the
        // extender. VB6 SP6 case u3 keeps Tag (#6564, oracle PR #6565).
        var saved = Save("InvisibleAtRuntime = -1",
            "Left = 120\nTop = 240\nHeight = 900\nWidth = 1800\nTabIndex = 3\nVisible = 0\nTag = \"t\"\n_ExtentX = 3175\n_ExtentY = 1588");
        var block = saved[saved.IndexOf("Begin P.Dial", StringComparison.Ordinal)..];
        block = block[..block.IndexOf("End", StringComparison.Ordinal)];
        block.Should().Contain("Left").And.Contain("Top").And.Contain("_ExtentX = 3175").And.Contain("_ExtentY = 1588")
            .And.Contain("Tag             =   \"t\"").And.NotContain("Height").And.NotContain("Width").And.NotContain("TabIndex")
            .And.NotContain("Visible");
    }

    // VB6 SP6 IDE saves, 2026-12-08 (#6564, oracle PR #6565).
    [Theory]
    [InlineData("u1", "InvisibleAtRuntime = -1", """
              Left            =   120
              Top             =   240
              _ExtentX        =   3175
              _ExtentY        =   1588
              Shade           =   4
        """)]
    [InlineData("u2", "", """
              Height          =   900
              Left            =   120
              TabIndex        =   0
              Top             =   240
              Width           =   1800
              _ExtentX        =   3175
              _ExtentY        =   1588
              Shade           =   4
        """)]
    [InlineData("u3", "InvisibleAtRuntime = -1", """
              Index           =   0
              Left            =   120
              Tag             =   "t"
              Top             =   240
              _ExtentX        =   3175
              _ExtentY        =   1588
              Shade           =   4
        """)]
    public void Instance_round_trips_its_saved_property_lines(string probe, string settings, string properties)
    {
        Save(settings, properties).Should().Contain(InstanceBlock(properties),
            "VB6 SP6 re-saved case {0} with the same property lines in order", probe);
    }

    [Fact]
    public void Invisible_instance_keeps_its_own_picture_and_companion_record()
    {
        // #6564's Glyph reproduction. The StdPicture payload uses the measured 24-bit BMP stream
        // (a-propertybag-at-run-time.md, "A picture with pixels"), framed by the companion's DWORD length.
        var picture = Convert.FromHexString("6C74000046000000"
            + "424D46000000000000003600000028000000020000000200000001001800"
            + "000000001000000000000000000000000000000000000000"
            + "0000FF00FF000000FF0000FFFFFF0000");
        var record = new byte[4 + 16 + picture.Length];
        BinaryPrimitives.WriteInt32LittleEndian(record, record.Length - 4);
        new Guid("0BE35204-8F91-11CE-9DE3-00AA004BB851").ToByteArray().CopyTo(record, 4);
        picture.CopyTo(record, 20);

        var properties = """
              Left            =   120
              Top             =   240
              _ExtentX        =   3175
              _ExtentY        =   1588
              Shade           =   4
              Glyph           =   "Form1.frx":0000
        """;
        var (saved, companion) = Save("InvisibleAtRuntime = -1", properties, record);
        companion.Should().Equal(record);
        saved.Should().Contain(InstanceBlock(properties));
    }

    [Fact]
    public void Invisible_instance_without_recorded_extents_can_render_for_read_only_queries()
    {
        // #1631 supervisor, 2026-10-27: a refusal belongs on the save path, not in read-only rendering.
        var save = () => Save("InvisibleAtRuntime = -1", "Height = 900\nWidth = 1800");
        save.Should().NotThrow();
    }

    [Fact]
    public void Windowless_instance_is_written_after_windowed_controls()
    {
        var saved = Save("Windowless = -1", "Left = 120");
        saved.IndexOf("Begin P.Dial", StringComparison.Ordinal).Should()
            .BeGreaterThan(saved.IndexOf("Begin VB.CommandButton", StringComparison.Ordinal));
    }
}
