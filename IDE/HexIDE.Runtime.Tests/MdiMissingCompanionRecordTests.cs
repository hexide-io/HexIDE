using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

// The damaged MDI header and expected recovery come from #7122.
public class MdiMissingCompanionRecordTests
{
    private const string Header = """
        VERSION 5.00
        Begin VB.MDIForm MDIForm1
           BackColor       =   &H8000000C&
           Caption         =   "MDIForm1"
           ClientHeight    =   3000
           ClientLeft      =   60
           ClientTop       =   345
           ClientWidth     =   4680
        """;
    private const string RootPicture = "   Picture         =   \"MDIForm1.frx\":0000\r\n";
    private const string EndForm = "End\r\nAttribute VB_Name = \"MDIForm1\"";

    private sealed class Sink : IDeserializeErrorSink
    {
        public List<(string Key, object[] Arguments)> Errors { get; } = [];
        public void LogError(string error) => Errors.Add((error, []));
        public void LogError(string key, string fallback, params object[] arguments) => Errors.Add((key, arguments));
    }

    private static FormDefinition Load(string source, Sink sink, IReadOnlyDictionary<int, byte[]>? blobs)
    {
        var form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), source, sink, blobs);
        form.Should().NotBeNull();
        form!.CanSaveFaithfully.Should().BeFalse();
        return form;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_MDIForm_renders_without_its_missing_picture(bool hasCompanion)
    {
        var header = Header.ReplaceLineEndings("\r\n") + "\r\n";
        var sink = new Sink();
        var blobs = hasCompanion ? new Dictionary<int, byte[]>() : null;
        var form = Load(header + RootPicture + EndForm, sink, blobs);
        form.CitedCompanionBlobCount.Should().Be(1);

        var (text, frx) = new FormSerializer().Serialize(form, "MDIForm1.frm");

        text.Should().Be(header + EndForm).And.NotContain(".frx\":");
        frx.Should().BeNull();
        var error = sink.Errors.Should().ContainSingle().Subject;
        error.Key.Should().Be("Str.ProjectLoad.MissingRecord");
        error.Arguments.Should().Equal("Picture", "MDIForm1");
    }

    [Fact]
    public void An_MDIForm_keeps_the_root_record_when_a_child_record_is_missing()
    {
        const string child = "   Begin VB.PictureBox Kept\r\n      Align = 2\r\n      Height = 500\r\n"
            + "      Left = 0\r\n      Top = 2500\r\n      Width = 3000\r\n";
        var header = Header.ReplaceLineEndings("\r\n") + "\r\n" + RootPicture + child;
        const string end = "      TabIndex = 25\r\n   End\r\n" + EndForm;
        var sink = new Sink();
        byte[] record = [4, 0, 0, 0, 1, 2, 3, 4];
        var form = Load(header + "      Picture = \"MDIForm1.frx\":0008\r\n" + end, sink,
            new Dictionary<int, byte[]> { [0] = record });
        form.CitedCompanionBlobCount.Should().Be(2);

        var (text, frx) = new FormSerializer().Serialize(form, "MDIForm1.frm");

        text.Should().Be(header + end);
        frx.Should().Equal(record);
        var error = sink.Errors.Should().ContainSingle().Subject;
        error.Key.Should().Be("Str.ProjectLoad.MissingOffset");
        error.Arguments.Should().Equal("Picture", "Kept");
    }

    [Fact]
    public void Nested_property_lines_are_dropped_individually_and_reported_against_their_control()
    {
        var header = Header.ReplaceLineEndings("\n") + "\n";
        const string child = "   Begin VB.PictureBox Kept \r\n      Align = 2\r"
            + "      BeginProperty Font\r\n         Name = \"Arial\"\r         Size = 8.25\r\n"
            + "         Weight = 400\r\n         Italic = 0\r\n"
            + "         BeginProperty Images\n";
        const string endChild = "            Tag = \"kept\"  \r\n"
            + "         EndProperty\r      EndProperty\n   End\r\n";
        const string missing = "            Picture = \"MDIForm1.frx\":0008\r"
            + "            picture = \"MDIForm1.frx\":0008\r\n";
        var sink = new Sink();
        var form = Load(header + child + missing + endChild + RootPicture + EndForm, sink, blobs: null);

        var (text, frx) = new FormSerializer().Serialize(form, "MDIForm1.frm");

        text.Should().Be(header + child + endChild + EndForm);
        frx.Should().BeNull();
        sink.Errors.Should().HaveCount(2);
        foreach (var control in new[] { "Kept", "MDIForm1" })
        {
            var error = sink.Errors.Should().ContainSingle(e => e.Arguments[1].Equals(control)).Subject;
            error.Key.Should().Be("Str.ProjectLoad.MissingRecord");
            error.Arguments.Should().Equal("Picture", control);
        }
    }
}
