using System.Globalization;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

// #4988, oracle PRs #5161 and #5916: runtime read-back and VB6 IDE save measurements.
public class FormPositionValueTests
{
    private sealed class NullSink : IDeserializeErrorSink
    {
        public void LogError(string _) { }
    }

    private const string LeftLine = "      Left            =   3.4999999  'source";
    private const string WidthLine = "      Width           =   1215.5";
    private const string HeightLine = "      Height          =   480";
    private const string ClientSize = "   ClientHeight    =   3015\r\n   ClientWidth     =   4560\r\n"
        + "   ScaleHeight     =   3015\r\n   ScaleWidth      =   4560\r\n";
    private const string Source = "VERSION 5.00\r\nBegin VB.Form Form1 \r\n" + ClientSize + "   Begin VB.CommandButton Command1 \r\n"
        + HeightLine + "\r\n" + LeftLine + "\r\n" + WidthLine + "\r\n   End\r\nEnd\r\n";

    private static FormDefinition Load(string source) => new FormDeserializer().Deserialize(
        new ProjectDefinition(VBProjectType.EXE, "P"), source, new NullSink())!;

    private sealed class Sink : IDeserializeErrorSink
    {
        public List<string> Errors { get; } = [];
        public void LogError(string error) => Errors.Add(error);
    }

    private static string Buttons(string container, params string[] lefts) => "VERSION 5.00\r\nBegin VB.Form Form1 \r\n" + ClientSize
        + container + string.Concat(lefts.Select((left, i) => $"   Begin VB.CommandButton K{i} \r\n{HeightLine}\r\n      Left            =   {left}\r\n      Width           =   1215\r\n   End\r\n"))
        + (container.Contains("Begin ") ? "   End\r\n" : "") + "End\r\n";

    private static double LeftTwips(FormDefinition form, string name) => Math.Round(
        form.Components.Single(c => c.GetPropertyOrDefault(VBProperties.NameProperty) == name)
            .GetPropertyOrDefault(VBProperties.LeftProperty) * VBScaleModeExtensions.PixelToTwips, 6);

    // Every Left that VB6 accepted, native code and p-code alike, from the two oracle pages: "What an accepted text reads as" in
    // a-property-named-twice-and-a-measurement-vb6-cant-set-in-a-frm.md, and more-texts-a-frm-line-can-hold.md.
    public static TheoryData<string, double> AcceptedLefts => new()
    {
        { "--5", 0 }, { "---5", 0 }, { "--5.5", 0 }, { "1.5.2", 2 }, { "1.5.2.", 2 }, { "1.2.3.4", 1 }, { "1..5", 1 },
        { "5-", 5 }, { "+5", 5 }, { "5e", 5 }, { "5.", 5 }, { "1e", 1 }, { ".5", 0 }, { "1e3", 1000 }, { "-5", -5 },
        { "5E", 5 }, { "+-5", 0 }, { "1e2e3", 100 }, { "5e2", 500 }, { "-+5", 0 }, { ".e5", 0 }, { "5E2", 500 }, { "++5", 0 },
        { "e5", 0 }, { "5e+2", 500 }, { ".5.5", 0 }, { ".", 0 }, { "5e-1", 0 }, { "5..", 5 }, { "-", 0 }, { "1e+", 1 },
        { "1.5e", 2 }, { "+", 0 }, { "1e-", 1 }, { "5-5", 5 }, { "-.", 0 }, { "5.e2", 500 }, { "5+", 5 }, { "-5-", -5 },
        { "1.2.3e2", 1 }, { "1-2", 1 }, { "--5.5e1", 0 }, { "00012", 12 },
    };

    [Theory]
    [MemberData(nameof(AcceptedLefts))]
    public void A_Left_is_the_number_its_text_starts_with_and_an_untouched_form_keeps_the_text(string text, double twips)
    {
        var sink = new Sink();
        var source = Buttons("", text + "  'source");
        var form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), source, sink)!;

        LeftTwips(form, "K0").Should().Be(twips);
        sink.Errors.Should().BeEmpty();
        form.CanSaveFaithfully.Should().BeTrue();
        new FormSerializer().Serialize(form, "Form1.frm").frmText.Should().Be(source);
    }

    // The reader's list and the measured rows say the same, so neither can grow alone.
    [Fact]
    public void Only_the_shapes_of_measured_texts_are_read()
    {
        var measured = AcceptedLefts.Select(row => row.Data.Item1)
            .Where(text => !double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out _));

        FrmNumber.MeasuredStarts.Should().BeEquivalentTo(measured.Select(text => FrmNumber.Shape(text)).Distinct());
    }

    // VB6's rule would give each of these a value, and VB6 wasn't asked. Add one to AcceptedLefts once it has been.
    [Theory]
    [InlineData("--")]
    [InlineData("----5")]
    [InlineData("--.5")]
    [InlineData("--5-")]
    [InlineData("-5.5.5")]
    [InlineData("+5-")]
    [InlineData("1.5-")]
    [InlineData("5--")]
    [InlineData("-5e")]
    [InlineData("5E+")]
    [InlineData("5E2E3")]
    [InlineData("1.5e+")]
    [InlineData("5e+-2")]
    [InlineData("1e2-")]
    [InlineData("5e5.5")]
    [InlineData("-e5")]
    [InlineData("E5")]
    [InlineData("e")]
    [InlineData("..")]
    [InlineData("..5")]
    [InlineData("1.2.3.4.5")]
    public void A_shape_VB6_wasnt_asked_about_is_still_refused_and_kept(string text) =>
        A_Left_that_VB6_refuses_is_logged_and_keeps_its_line(text);

    // Too big for a Single, or holding a character no number has. The last four are refused as before, and not measured.
    [Theory]
    [InlineData("1e39")]
    [InlineData("-1e39")]
    [InlineData("(5)")]
    [InlineData("NaN")]
    [InlineData("&H10")]
    [InlineData("1,5")]
    [InlineData("1D2")]
    [InlineData("5abc")]
    [InlineData("\"500\"")]
    [InlineData("1e39-")]
    [InlineData("5e&")]
    [InlineData("\"5-\"")]
    [InlineData("5\u0665")]
    public void A_Left_that_VB6_refuses_is_logged_and_keeps_its_line(string text)
    {
        var sink = new Sink();
        var form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), Buttons("", text), sink)!;

        LeftTwips(form, "K0").Should().Be(0);
        sink.Errors.Should().Equal("Property Left in K0 had an invalid value.");
        new FormSerializer().Serialize(form, "Form1.frm").frmText.Should().Contain($"Left            =   {text}\r\n");
    }

    // The two measured rules together: the number at the start, then the container's whole twips. VB6 wasn't asked for the pair.
    [Theory]
    [InlineData("   Begin VB.Frame Box \r\n      Height          =   600\r\n      Width           =   600\r\n", "1.5.2", 2)]
    [InlineData("   Begin VB.PictureBox Box \r\n      Height          =   600\r\n      ScaleMode       =   3  'Pixel\r\n      Width           =   600\r\n", "1.5.2", 1)]
    [InlineData("   Begin VB.PictureBox Box \r\n      Height          =   600\r\n      Width           =   600\r\n", "1.5.2", 2)]
    public void In_a_container_the_number_becomes_that_containers_whole_twips(string container, string text, double twips)
    {
        var source = Buttons(container, text);
        var form = Load(source);

        LeftTwips(form, "K0").Should().Be(twips);
        new FormSerializer().Serialize(form, "Form1.frm").frmText.Should().Contain($"Left            =   {text}\r\n");
    }

    // Where a fraction's own rule isn't measured, neither is this, and the number alone would replace the text on a save.
    [Fact]
    public void On_a_UserControl_such_a_text_is_still_refused_and_kept()
    {
        var sink = new Sink();
        var source = Buttons("", "1.5.2").Replace("VB.Form Form1", "VB.UserControl Form1");
        var form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), source, sink)!;

        sink.Errors.Should().Equal("Property Left in K0 had an invalid value.");
        new FormSerializer().Serialize(form, "Form1.ctl").frmText.Should().Contain("Left            =   1.5.2\r\n");
    }

    // VB6 takes each line it can read in turn, and it can read both of these.
    [Fact]
    public void Of_two_lines_the_last_decides_though_its_text_only_starts_with_a_number()
    {
        var form = Load(Buttons("", "100\r\n      Left            =   7-"));

        LeftTwips(form, "K0").Should().Be(7);
        form.CanSaveFaithfully.Should().BeTrue();
        new FormSerializer().Serialize(form, "Form1.frm").frmText.Should().Be(Buttons("", "7-"));
    }

    [Fact]
    public void Unchanged_fractional_positions_save_byte_for_byte()
    {
        var form = Load(Source);

        new FormSerializer().Serialize(form, "Form1.frm").frmText.Should().Be(Source);
    }

    [Theory]
    [InlineData(120, "120")]
    [InlineData(100.5, "100")]
    // Rounded to 100006, a whole twip, so it takes the exponent form (#6141).
    [InlineData(100005.5, "1.00006e5")]
    public void An_edited_position_saves_whole_twips_and_keeps_the_other_source_line(double edited, string saved)
    {
        var form = Load(Source);
        form.Components[1].SetProperty(VBProperties.LeftProperty, edited / VBScaleModeExtensions.PixelToTwips);

        new FormSerializer().Serialize(form, "Form1.frm").frmText.Should()
            .Be(Source.Replace(LeftLine, $"      Left            =   {saved}"));
    }

    // The six measured rows are from https://github.com/hexide-io/HexIDE/pull/6133.
    // Fractional twips and values needing more than six digits keep their text (#6141).
    [Theory]
    [InlineData(99990, "99990")]
    [InlineData(100005, "1.00005e5")]
    [InlineData(200010, "2.00010e5")]
    [InlineData(-100005, "-1.00005e5")]
    [InlineData(245745, "2.45745e5")]
    [InlineData(-245760, "-2.45760e5")]
    [InlineData(1000000, "1000000")]
    [InlineData(1234567, "1234567")]
    [InlineData(100005.5, "100005.5")]
    public void A_changed_control_position_saves_in_exponent_form_only_for_six_digit_whole_twips(double twips, string saved)
    {
        var form = Load(Source.Replace(LeftLine + "\r\n", ""));
        form.Components[1].SetProperty(VBProperties.LeftProperty, twips / VBScaleModeExtensions.PixelToTwips);

        new FormSerializer().Serialize(form, "Form1.frm").frmText.Should()
            .Be(Source.Replace(LeftLine, $"      Left            =   {saved}"));
    }

    [Fact]
    public async Task An_exponent_position_uses_a_dot_under_de_DE()
    {
        var form = Load(Source);
        form.Components[1].SetProperty(VBProperties.LeftProperty, 245745d / VBScaleModeExtensions.PixelToTwips);

        var saved = await Task.Run(() =>
        {
            var thread = Thread.CurrentThread;
            var previous = thread.CurrentCulture;
            try
            {
                thread.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
                return new FormSerializer().Serialize(form, "Form1.frm").frmText;
            }
            finally
            {
                thread.CurrentCulture = previous;
            }
        }, TestContext.Current.CancellationToken);

        saved.Should().Be(Source.Replace(LeftLine, "      Left            =   2.45745e5"));
    }

    [Fact]
    public void An_exponent_position_loads_as_twips_and_saves_verbatim_until_moved()
    {
        var source = Source.Replace(LeftLine, "      Left = 1.00005e5");
        var form = Load(source);
        var button = form.Components[1];
        var serializer = new FormSerializer();

        button.GetPropertyOrDefault(VBProperties.LeftProperty).Should().Be(100005d / VBScaleModeExtensions.PixelToTwips);
        serializer.Serialize(form, "Form1.frm").frmText.Should().Be(source);

        button.SetProperty(VBProperties.LeftProperty, 100006d / VBScaleModeExtensions.PixelToTwips);

        serializer.Serialize(form, "Form1.frm").frmText.Should()
            .Be(Source.Replace(LeftLine, "      Left            =   1.00006e5"));
    }

    [Fact]
    public void A_PictureBox_size_is_whole_twips_in_the_model()
    {
        // #5162 / oracle PR #5297: the PictureBox itself sits in the twips form.
        var form = Load(Source.Replace("VB.CommandButton", "VB.PictureBox")
            .Replace(WidthLine, "      Width           =   3082.5")
            .Replace(HeightLine, "      Height          =   3097.5"));

        var picture = form.Components[1];
        picture.GetPropertyOrDefault(VBProperties.WidthProperty).Should().BeApproximately(3082d / 15, 1e-10);
        picture.GetPropertyOrDefault(VBProperties.HeightProperty).Should().BeApproximately(3098d / 15, 1e-10);
    }

    // #7707, oracle PR #7749: the CommandButton on a form in each scale.
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public void Every_scale_but_twips_truncates_positions_in_the_model(int scaleMode)
    {
        var form = Load(Source.Replace(ClientSize, ClientSize + $"   ScaleMode = {scaleMode}\r\n")
            .Replace(LeftLine, "      Left            =   121.5")
            .Replace(WidthLine, "      Width           =   1201.5")
            .Replace(HeightLine, "      Height          =   375.9"));

        var button = form.Components[1];
        button.GetPropertyOrDefault(VBProperties.LeftProperty).Should().BeApproximately(121d / 15, 1e-10);
        button.GetPropertyOrDefault(VBProperties.WidthProperty).Should().BeApproximately(1201d / 15, 1e-10);
        button.GetPropertyOrDefault(VBProperties.HeightProperty).Should().BeApproximately(375d / 15, 1e-10);
    }

    // #7707, oracle PR #7755: negative values truncate toward zero, and the control's own container decides.
    [Theory]
    [InlineData("Form", 1, -121, -122)]
    [InlineData("Form", 0, -120, -121)]
    [InlineData("Form", 2, -120, -121)]
    [InlineData("Form", 3, -120, -121)]
    [InlineData("Form", 4, -120, -121)]
    [InlineData("Form", 5, -120, -121)]
    [InlineData("Form", 6, -120, -121)]
    [InlineData("Form", 7, -120, -121)]
    [InlineData("PictureBox", 1, -121, -122)]
    [InlineData("PictureBox", 0, -120, -121)]
    [InlineData("PictureBox", 2, -120, -121)]
    [InlineData("PictureBox", 3, -120, -121)]
    [InlineData("PictureBox", 4, -120, -121)]
    [InlineData("PictureBox", 5, -120, -121)]
    [InlineData("PictureBox", 6, -120, -121)]
    [InlineData("PictureBox", 7, -120, -121)]
    [InlineData("TwipsPictureBoxOnInches", 5, -121, -122)]
    public void The_containers_scale_decides_and_truncation_is_toward_zero(string container, int scaleMode, int left, int top)
    {
        var form = Load(Held(container, scaleMode));

        var button = form.Components.Single(c => c.GetPropertyOrDefault(VBProperties.NameProperty) == "Command1");
        button.GetPropertyOrDefault(VBProperties.LeftProperty).Should().BeApproximately(left / 15d, 1e-10);
        button.GetPropertyOrDefault(VBProperties.TopProperty).Should().BeApproximately(top / 15d, 1e-10);
    }

    // #7773, oracle PR #7779: the last line decides, a number above VB6's scales truncates as a user scale, and one it can't
    // read is twips. The last two rows aren't measured, so their fraction stays as main left it.
    [Theory]
    [InlineData("Form", "1", "5", 121)]
    [InlineData("Form", "5", "1", 122)]
    [InlineData("Form", "5", "5", 121)]
    [InlineData("Form", "99", null, 121)]
    [InlineData("Form", "Bogus", null, 122)]
    [InlineData("PictureBox", "1", "5", 121)]
    [InlineData("PictureBox", "5", "1", 122)]
    [InlineData("PictureBox", "99", null, 121)]
    [InlineData("Form", "99", "5", 121)]
    [InlineData("Form", "5", "99", 121)]
    [InlineData("Form", "8", null, 121)]
    [InlineData("Form", "100", null, 121)]
    [InlineData("Form", "-1", null, 122)]
    [InlineData("Form", "5.5", null, 122)]
    [InlineData("Form", "True", null, 122)]
    [InlineData("Form", "5", "Bogus", 121.5)]
    [InlineData("Form", "101", null, 121.5)]
    public void The_scale_lines_decide_a_fractional_position(string container, string first, string? second, double left)
    {
        var line = (container == "Form" ? "   " : "      ") + "ScaleMode       =   ";
        var source = Held(container, 5);
        source.Should().Contain(line + "5\r\n");
        var form = Load(source.Replace(line + "5\r\n", line + first + "\r\n" + (second is null ? "" : line + second + "\r\n")));

        var button = form.Components.Single(c => c.GetPropertyOrDefault(VBProperties.NameProperty) == "Command2");
        button.GetPropertyOrDefault(VBProperties.LeftProperty).Should().BeApproximately(left / 15, 1e-10);
    }

    // #7771, oracle PRs #7755 and #7779: a Frame's controls are in twips on a form in any scale.
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public void A_Frames_controls_round_on_a_form_in_any_scale(int scaleMode)
    {
        var form = Load(Held("Frame", scaleMode));

        double Twips(string name, PropertyClass<double> property) => Math.Round(15
            * form.Components.Single(c => c.GetPropertyOrDefault(VBProperties.NameProperty) == name).GetPropertyOrDefault(property), 9);
        Twips("Command1", VBProperties.LeftProperty).Should().Be(-121);
        Twips("Command1", VBProperties.TopProperty).Should().Be(-122);
        Twips("Command1", VBProperties.WidthProperty).Should().Be(1202);
        Twips("Command1", VBProperties.HeightProperty).Should().Be(376);
        Twips("Command2", VBProperties.LeftProperty).Should().Be(122);
    }

    // #7773, oracle PR #7779: the value becomes a Single before it's truncated.
    [Theory]
    [InlineData(1, 122, 1202, 653)]
    [InlineData(3, 121, 1202, 653)]
    [InlineData(5, 121, 1202, 653)]
    public void A_fraction_becomes_a_Single_before_it_is_whole_twips(int scaleMode, int left, int width, int height)
    {
        var form = Load(Source.Replace(ClientSize, ClientSize + $"   ScaleMode = {scaleMode}\r\n")
            .Replace(LeftLine, "      Left            =   121.99999")
            .Replace(WidthLine, "      Width           =   1201.99999")
            .Replace(HeightLine, "      Height          =   652.99999"));

        var button = form.Components[1];
        button.GetPropertyOrDefault(VBProperties.LeftProperty).Should().BeApproximately(left / 15d, 1e-10);
        button.GetPropertyOrDefault(VBProperties.WidthProperty).Should().BeApproximately(width / 15d, 1e-10);
        button.GetPropertyOrDefault(VBProperties.HeightProperty).Should().BeApproximately(height / 15d, 1e-10);
    }

    // Loading changes only the model: an unedited form saves its own text, and an edit touches only the lines it's about.
    [Theory]
    [InlineData("Form", 0)]
    [InlineData("Form", 1)]
    [InlineData("Form", 2)]
    [InlineData("Form", 3)]
    [InlineData("Form", 4)]
    [InlineData("Form", 5)]
    [InlineData("Form", 6)]
    [InlineData("Form", 7)]
    [InlineData("PictureBox", 2)]
    [InlineData("PictureBox", 5)]
    [InlineData("TwipsPictureBoxOnInches", 5)]
    [InlineData("Frame", 1)]
    [InlineData("Frame", 5)]
    public void A_form_in_any_scale_keeps_the_lines_nobody_edited(string container, int scaleMode)
    {
        var source = Held(container, scaleMode);
        var form = Load(source);
        new FormSerializer().Serialize(form, "Form1.frm").frmText.Should().Be(source);

        // Command2's Left is spelled 121.5000, which tells kept text from a value written again.
        form.Components.Single(c => c.GetPropertyOrDefault(VBProperties.NameProperty) == "Command2")
            .SetProperty(VBProperties.WidthProperty, 100);

        new FormSerializer().Serialize(form, "Form1.frm").frmText.Should()
            .Be(source.Replace("Width           =   1301.9", "Width           =   1500"));
    }

    private static string Held(string container, int scaleMode)
    {
        string Button(string name, string indent, string left, string width, int tab) =>
            $"{indent}Begin VB.CommandButton {name} \r\n{indent}   Height          =   375.9\r\n{indent}   Left            =   {left}\r\n"
            + $"{indent}   TabIndex        =   {tab}\r\n{indent}   Top             =   -121.5\r\n{indent}   Width           =   {width}\r\n{indent}End\r\n";
        string Scale(string indent) => scaleMode == 1 ? "" : $"{indent}ScaleMode       =   {scaleMode}\r\n";

        var onForm = container is "Form";
        var indent = onForm ? "   " : "      ";
        var tab = onForm ? 0 : 1;
        var buttons = Button("Command1", indent, "-120.9", "1201.5", tab) + Button("Command2", indent, "121.5000", "1301.9", tab + 1);
        var body = onForm ? buttons
            : $"   Begin VB.{(container == "Frame" ? "Frame" : "PictureBox")} Holder \r\n      Height          =   3000\r\n      Left            =   120\r\n"
                + (container == "PictureBox" ? Scale("      ") : "")
                + $"      TabIndex        =   0\r\n      Top             =   120\r\n      Width           =   4500\r\n{buttons}   End\r\n";
        // The form's size in its own units, exact in every scale: a save writes other sizes with more digits than VB6 does.
        var (high, wide) = (container == "PictureBox" ? 1 : scaleMode) switch
        {
            2 => ("144", "216"),
            3 => ("192", "288"),
            4 => ("12", "36"),
            5 => ("2", "3"),
            6 => ("50.8", "76.2"),
            7 => ("5.08", "7.62"),
            _ => ("2880", "4320"),
        };
        return "VERSION 5.00\r\nBegin VB.Form Form1 \r\n   ClientHeight    =   2880\r\n   ClientWidth     =   4320\r\n"
            + $"   ScaleHeight     =   {high}\r\n" + (container == "PictureBox" ? "" : Scale("   ")) + $"   ScaleWidth      =   {wide}\r\n"
            + body + "End\r\n";
    }

    [Fact]
    public void A_saved_user_scale_truncates_positions_in_the_model()
    {
        // #4988 / oracle PR #5161, probe C: 10.9 reads as 10 twips in the recorded user scale.
        var form = Load(Source.Replace(ClientSize, "   ClientWidth = 9000\r\n   ScaleHeight = 50.25\r\n"
                + "   ScaleLeft = 0.5\r\n   ScaleMode = 0\r\n   ScaleTop = -0.25\r\n   ScaleWidth = 100.5\r\n")
            .Replace(LeftLine, "      Left            =   10.9"));

        form.Components[1].GetPropertyOrDefault(VBProperties.LeftProperty).Should().BeApproximately(10d / 15, 1e-10);
    }
}
