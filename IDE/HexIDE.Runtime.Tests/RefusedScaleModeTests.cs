using System;
using System.Collections.Generic;
using System.Linq;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

// VB6 SP6 IDE measurements (#7791, oracle PR #7779): what its load says of a ScaleMode it refuses, and what it saves of one.
// The controls' positions on such a form are FormPositionValueTests'.
public class RefusedScaleModeTests
{
    private const string NotSet = "Str.ProjectLoad.PropertyNotSet";
    private const string Invalid = "Str.ProjectLoad.InvalidValue";

    private sealed class Sink : IDeserializeErrorSink
    {
        public List<string> Errors { get; } = [];
        public List<string> Keys { get; } = [];
        public void LogError(string error) => Errors.Add(error);
        public void LogError(string key, string fallback, params object[] arguments)
        {
            Keys.Add(key);
            LogError(string.Format(fallback, arguments));
        }
    }

    private static (FormDefinition Form, Sink Sink) Load(string owner, params string[] scaleLines)
    {
        string Lines(string on, string indent) =>
            on == owner ? string.Concat(scaleLines.Select(value => $"{indent}ScaleMode       =   {value}\r\n")) : "";
        var sink = new Sink();
        var (rootType, root) = owner == "UserControl1" ? ("VB.UserControl", owner) : ("VB.Form", "Form1");
        var source = $"VERSION 5.00\r\nBegin {rootType} {root} \r\n"
            + "   ClientHeight    =   3000\r\n   ClientWidth     =   4500\r\n" + Lines(root, "   ")
            + "   Begin VB.PictureBox Picture1 \r\n      Height          =   1200\r\n      Left            =   120\r\n"
            + Lines("Picture1", "      ")
            + "      TabIndex        =   0\r\n      Top             =   120\r\n      Width           =   1200\r\n   End\r\n"
            + "   Begin VB.Frame Frame1 \r\n      Height          =   1200\r\n      Left            =   1500\r\n"
            + Lines("Frame1", "      ")
            + "      TabIndex        =   1\r\n      Top             =   120\r\n      Width           =   1200\r\n   End\r\n"
            + $"End\r\nAttribute VB_Name = \"{root}\"\r\n";
        return (new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), source, sink)!, sink);
    }

    private static List<string> SavedScaleLines(FormDefinition form) =>
        new FormSerializer().Serialize(form, "Form1.frm").frmText.Split("\r\n").Select(line => line.Trim())
            .Where(line => line.StartsWith("ScaleMode", StringComparison.Ordinal)).ToList();

    [Theory]
    [InlineData("Form1", 2, "8")]
    [InlineData("Form1", 2, "99")]
    [InlineData("Form1", 2, "100")]
    [InlineData("Form1", 2, "99", "5", "99")]
    [InlineData("Form1", 2, "5", "99")]
    [InlineData("Picture1", 5, "99")]
    public void A_number_VB6_has_no_scale_for_is_reported_and_kept(string owner, int beginLine, params string[] lines)
    {
        var (form, sink) = Load(owner, lines);

        sink.Errors.Should().Equal($"Line {beginLine}: Property ScaleMode in {owner} could not be set.");
        sink.Keys.Should().Equal(NotSet);
        form.LoadedWithErrors.Should().BeTrue("a save must not write over the original");
        form.CanSaveFaithfully.Should().BeTrue();
        SavedScaleLines(form).Should().EndWith("ScaleMode       =   " + lines[^1]);
    }

    // On a PictureBox it's reasoned from the form.
    [Theory]
    [InlineData("Form1", "Bogus")]
    [InlineData("Form1", "-1")]
    [InlineData("Form1", "5.5")]
    [InlineData("Form1", "True")]
    [InlineData("Picture1", "Bogus")]
    public void One_VB6_cannot_read_is_reported_and_its_line_is_not_saved(string owner, string value)
    {
        var (form, sink) = Load(owner, value);

        sink.Errors.Should().Equal($"Property ScaleMode in {owner} had an invalid value.");
        sink.Keys.Should().Equal(Invalid);
        form.LoadedWithErrors.Should().BeTrue();
        form.CanSaveFaithfully.Should().BeTrue();
        SavedScaleLines(form).Should().BeEmpty();
    }

    [Theory]
    [InlineData("Form1", "3")]
    [InlineData("Form1", "0")]
    [InlineData("Form1", "7")]
    [InlineData("Form1", "99", "5")]
    [InlineData("Form1", "8", "1")]
    [InlineData("Picture1", "5")]
    // Not measured, so nothing is said: a line it can't read beside a good one, a number above 100, a
    // text that is neither a number nor a word, and the line on anything else.
    [InlineData("Form1", "5", "Bogus")]
    [InlineData("Form1", "Bogus", "5")]
    [InlineData("Form1", "101")]
    [InlineData("Form1", "3,5")]
    [InlineData("Frame1", "99")]
    [InlineData("Frame1", "Bogus")]
    [InlineData("UserControl1", "99")]
    [InlineData("UserControl1", "Bogus")]
    public void Any_other_says_nothing_and_keeps_its_lines(string owner, params string[] lines)
    {
        var (form, sink) = Load(owner, lines);

        sink.Errors.Should().BeEmpty();
        form.LoadedWithErrors.Should().BeFalse();
        SavedScaleLines(form).Should().Equal(lines.Select(value => "ScaleMode       =   " + value));
    }
}
