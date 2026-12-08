using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using HexIDE.IDE;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Components.InBox;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// A ProgressBar read and written as VB6 writes it (#1082). Every expectation is VB6's own save: the forms under
/// corpus/inbox-controls/saved, which <see cref="SerializationCorpusTests"/> round-trips whole, and the oracle's "In-box
/// controls: the ProgressBar". These pin what a whole-file round trip can't, which is what the writer does with a control
/// that changed.
/// </summary>
public class ProgressBarSerializationTests
{
    private sealed class NullSink : IDeserializeErrorSink
    {
        public void LogError(string _) { }
    }

    private const string Head6 = "VERSION 5.00\r\nObject = \"{831FDD16-0C5C-11D2-A9FC-0000F8754DA1}#2.0#0\"; \"MSCOMCTL.OCX\"\r\n";
    private const string Head5 = "VERSION 5.00\r\nObject = \"{6B7E6392-850A-101B-AFC0-4210102A8DA7}#1.3#0\"; \"COMCTL32.OCX\"\r\n";

    private const string FormOpen =
        "Begin VB.Form Form1 \r\n   Caption         =   \"Form1\"\r\n   ClientHeight    =   3015\r\n   ClientLeft      =   60\r\n"
        + "   ClientTop       =   345\r\n   ClientWidth     =   4560\r\n   LinkTopic       =   \"Form1\"\r\n   ScaleHeight     =   3015\r\n"
        + "   ScaleWidth      =   4560\r\n   StartUpPosition =   3  'Windows Default\r\n";

    private const string FormClose = "End\r\nAttribute VB_Name = \"Form1\"\r\n";

    private static string Line(string name, string value) => $"      {name,-16}=   {value}\r\n";

    private static string Block(string library, params string[] lines) =>
        $"   Begin {library}.ProgressBar pb \r\n" + string.Concat(lines) + "   End\r\n";

    // The block VB6 saved for corpus/inbox-controls/saved/window: every own property off its default, Tag set in the window.
    private static readonly string WindowBlock = Block("MSComctlLib",
        Line("Height", "375"), Line("Left", "120"), Line("TabIndex", "0"), Line("Tag", "\"x\""), Line("Top", "120"),
        Line("Width", "2655"), Line("_ExtentX", "4683"), Line("_ExtentY", "661"), Line("_Version", "393216"),
        Line("BorderStyle", "1"), Line("Appearance", "1"), Line("MousePointer", "99"), Line("Enabled", "0   'False"),
        Line("OLEDropMode", "1"), Line("Max", "50"), Line("Orientation", "1"), Line("Scrolling", "1"));

    private static (FormDefinition Form, ComponentInstance Bar) Read(string head, string block)
    {
        var form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"),
            head + FormOpen + block + FormClose, new NullSink())!;
        return (form, form.Components.Single(c => c.BaseClass is ProgressBarComponentClass));
    }

    private static string Save(FormDefinition form) => new FormSerializer().Serialize(form, "Form1.frm").Item1;

    [Fact]
    public void A_ProgressBar_is_read_as_one_with_its_properties()
    {
        var (_, bar) = Read(Head6, WindowBlock);

        bar.GetPropertyOrDefault(VBProperties.SingleMaxProperty).Should().Be(50f);
        bar.GetPropertyOrDefault(VBProperties.SingleMinProperty).Should().Be(0f);
        bar.GetPropertyOrDefault(VBProperties.OrientationProperty).Should().Be(VBOrientation.Vertical);
        bar.GetPropertyOrDefault(VBProperties.ScrollingProperty).Should().Be(VBScrolling.Smooth);
        bar.GetPropertyOrDefault(VBProperties.BorderStyleProperty).Should().Be(VBBorder.FixedSingle);
        bar.GetPropertyOrDefault(VBProperties.AppearanceProperty).Should().Be(VBAppearance._3D);
        bar.GetPropertyOrDefault(VBProperties.MousePointerProperty).Should().Be(VBCursorType.Custom);
        bar.GetPropertyOrDefault(VBProperties.EnabledProperty).Should().BeFalse();
        bar.GetPropertyOrDefault(VBProperties.OLEDropModeProperty).Should().Be(VBOLEDropMode.Manual);
        bar.UnknownRawProperties.Select(p => p.Name).Should().Equal("_ExtentX", "_ExtentY", "_Version");
    }

    // VB6 writes a control's own properties in its own order after its extender's, whatever order the file had them in.
    [Fact]
    public void Own_properties_are_written_after_the_extenders_in_VB6s_order()
    {
        var scrambled = Block("MSComctlLib",
            Line("Scrolling", "1"), Line("Orientation", "1"), Line("Max", "50"), Line("OLEDropMode", "1"), Line("Enabled", "0   'False"),
            Line("MousePointer", "99"), Line("Appearance", "1"), Line("BorderStyle", "1"), Line("_Version", "393216"),
            Line("_ExtentY", "661"), Line("_ExtentX", "4683"), Line("Width", "2655"), Line("Top", "120"), Line("Tag", "\"x\""),
            Line("TabIndex", "0"), Line("Left", "120"), Line("Height", "375"));

        Save(Read(Head6, scrambled).Form).Should().Contain(WindowBlock);
    }

    // Appearance is written at its default, the rest only where they differ from it (measured on every saved block).
    [Fact]
    public void Defaults_are_left_out_but_Appearance_is_always_written()
    {
        var (form, _) = Read(Head6, Block("MSComctlLib", Line("Height", "375"), Line("Left", "120"), Line("TabIndex", "0"),
            Line("Top", "120"), Line("Width", "2655"), Line("_ExtentX", "4683"), Line("_ExtentY", "661"), Line("_Version", "393216"),
            Line("BorderStyle", "0"), Line("MousePointer", "0"), Line("Min", "0"), Line("Max", "100"), Line("Orientation", "0")));

        Save(form).Should().Contain(Line("_Version", "393216") + Line("Appearance", "1") + "   End\r\n");
    }

    // Max: docs/vb6-fidelity-oracle/in-box-controls-the-progressbar.md (#5838, IDE, SP6).
    // #6570 (oracle PR #6576) measured 99999.5 and 100000 on Max and the other nearby values on RightMargin.
    // Min: https://github.com/hexide-io/HexIDE/issues/5838 (oracle PR #5862).
    [Theory]
    [InlineData("Max", "5e-3", "0.005")]
    [InlineData("Max", "5E-03", "0.005")]
    [InlineData("Max", "0.005", "0.005")]
    [InlineData("Max", "0.05", "0.05")]
    [InlineData("Max", "0.5", "0.5")]
    [InlineData("Max", "0.001", "0.001")]
    [InlineData("Max", "123.456", "123.456")]
    [InlineData("Max", "0.0005", "5e-4")]
    [InlineData("Max", "0.00015", "1.5e-4")]
    [InlineData("Max", "0.0001", "1e-4")]
    [InlineData("Max", "1e-4", "1e-4")]
    [InlineData("Max", "2.5e-7", "2.5e-7")]
    [InlineData("Max", "90000.5", "90000.5")]
    [InlineData("Max", "99998.5", "99998.5")]
    [InlineData("Max", "99999", "99999")]
    [InlineData("Max", "99999.01", "9.9999e4")]
    [InlineData("Max", "99999.2", "9.99992e4")]
    [InlineData("Max", "99999.5", "9.99995e4")]
    [InlineData("Max", "100000", "1.00000e5")]
    [InlineData("Max", "150000", "1.50000e5")]
    [InlineData("Max", "1000000", "1e6")]
    [InlineData("Max", "10000000", "1e7")]
    [InlineData("Max", "1e8", "1e8")]
    [InlineData("Max", "12345678", "1.23457e7")]
    [InlineData("Min", "0.0005", "5e-4")]
    [InlineData("Min", "1000000", "1e6")]
    [InlineData("Min", "1.5e-4", "1.5e-4")]
    public void Saved_bounds_use_VB6s_number_text(string property, string input, string expected)
    {
        var (form, _) = Read(Head6, Block("MSComctlLib", Line(property, input)));

        Save(form).Should().Contain(Line(property, expected));
    }

    [Fact]
    public void The_issue_5838_form_only_changes_its_Max_spelling()
    {
        var input = (Head6 + $"""
            Begin VB.Form Form3{" "}
               Caption         =   "Form3"
               ClientHeight    =   1500
               ClientLeft      =   60
               ClientTop       =   345
               ClientWidth     =   3000
               LinkTopic       =   "Form3"
               ScaleHeight     =   1500
               ScaleWidth      =   3000
               StartUpPosition =   3  'Windows Default
               Begin MSComctlLib.ProgressBar Gauge1{" "}
                  Height          =   255
                  Left            =   120
                  TabIndex        =   0
                  Top             =   120
                  Width           =   2655
                  _ExtentX        =   4683
                  _ExtentY        =   450
                  _Version        =   393216
                  Appearance      =   1
                  Max             =   5e-3
               End
            End
            Attribute VB_Name = "Form3"
            Attribute VB_GlobalNameSpace = False
            Attribute VB_Creatable = False
            Attribute VB_PredeclaredId = True
            Attribute VB_Exposed = False
            Option Explicit
            """ + "\r\n").ReplaceLineEndings("\r\n");
        var form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), input, new NullSink())!;

        new FormSerializer().Serialize(form, "Form3.frm").frmText.Should().Be(input.Replace(Line("Max", "5e-3"), Line("Max", "0.005")));
    }

    [Fact]
    public async Task A_fractional_Max_is_written_with_a_dot_under_de_DE()
    {
        var (form, _) = Read(Head6, Block("MSComctlLib", Line("Max", "0.005")));

        var saved = await Task.Run(() =>
        {
            var thread = Thread.CurrentThread;
            var previous = thread.CurrentCulture;
            try
            {
                thread.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
                return Save(form);
            }
            finally
            {
                thread.CurrentCulture = previous;
            }
        }, TestContext.Current.CancellationToken);

        saved.Should().Contain(Line("Max", "0.005"));
    }

    // The upper carry (999999.7) was measured on RightMargin in #6570 (oracle PR #6576).
    // The lower carry (0.0009999997) still follows the policy in #5838. VB6's choice there is unmeasured.
    [Theory]
    [InlineData("999999.7", "1e6")]
    [InlineData("0.0009999997", "0.001")]
    public void A_rounding_carry_chooses_notation_from_the_rounded_bound(string input, string expected)
    {
        var (form, _) = Read(Head6, Block("MSComctlLib", Line("Max", input)));

        Save(form).Should().Contain(Line("Max", expected));
    }

    [Fact]
    public void A_negative_Min_keeps_its_number_text()
    {
        var (form, _) = Read(Head6, Block("MSComctlLib", Line("Min", "-0.0005")));

        Save(form).Should().Contain(Line("Min", "-0.0005"));
    }

    // A default Min is omitted on a form save. Exercise the writer itself for both signs of zero (#1222).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_zero_Single_is_written_without_a_sign(bool negative)
    {
        var writer = new VbFrmFormatSerializer(includeVersionHeader: false);

        writer.WriteProperty("Min", typeof(float), negative ? -0f : 0f);

        writer.GetOutput().Should().Be("Min             =   0\r\n");
    }

    [Fact]
    public void A_Double_property_keeps_its_number_text()
    {
        var (form, _) = Read(Head6, Block("MSComctlLib", Line("Left", "0.0005")));

        Save(form).Should().Contain(Line("Left", "0.0005"));
    }

    // Measured: VB6 set _ExtentX to 3493 for 132 px, 4128 for 156 px and _ExtentY to 4763 for 180 px.
    [Theory]
    [InlineData(132, 180, "3493", "4763")]
    [InlineData(156, 25, "4128", "661")]
    [InlineData(177, 50, "4683", "1323")]
    public void A_sized_control_takes_its_sizes_extents(int width, int height, string extentX, string extentY)
    {
        var (form, bar) = Read(Head6, WindowBlock);

        bar.SetProperty(VBProperties.WidthProperty, width);
        bar.SetProperty(VBProperties.HeightProperty, height);

        Save(form).Should().Contain(Line("_ExtentX", extentX) + Line("_ExtentY", extentY) + Line("_Version", "393216"));
    }

    // Measured: a hand-written block whose extents disagreed with its Width and Height kept them through VB6's save, and
    // one with none got the control's default, 2646 and 1323.
    [Fact]
    public void Until_it_is_sized_a_control_keeps_the_extents_it_was_read_with_or_the_default()
    {
        var disagreeing = Block("MSComctlLib", Line("Height", "211"), Line("Left", "120"), Line("TabIndex", "0"), Line("Top", "600"),
            Line("Width", "1234"), Line("_ExtentX", "2646"), Line("_ExtentY", "1323"), Line("_Version", "393216"), Line("Appearance", "1"));
        Save(Read(Head6, disagreeing).Form).Should().Contain(disagreeing);

        var none = Read(Head6, Block("MSComctlLib", Line("Height", "375"), Line("Left", "120"), Line("Top", "120"), Line("Width", "2655")));
        Save(none.Form).Should().Contain(Line("_ExtentX", "2646") + Line("_ExtentY", "1323"));

        none.Bar.SetProperty(VBProperties.WidthProperty, 177d + 1);
        Save(none.Form).Should().Contain(Line("_ExtentX", "4710") + Line("_ExtentY", "661"));
    }

    // Measured: a 5.0 ProgressBar is written back under ComctlLib, and its _Version is 327682 where a 6.0 one's is 393216.
    [Theory]
    [InlineData("ComctlLib", "327682")]
    [InlineData("MSComctlLib", "393216")]
    public void A_control_keeps_the_library_it_was_read_under(string library, string version)
    {
        var (form, bar) = Read(library == "ComctlLib" ? Head5 : Head6,
            Block(library, Line("Height", "375"), Line("Left", "120"), Line("TabIndex", "0"), Line("Top", "120"), Line("Width", "2655"),
                Line("_ExtentX", "4683"), Line("_ExtentY", "661")));

        bar.BaseClass.Should().BeSameAs(ProgressBarComponentClass.Instance);
        Save(form).Should().Contain($"   Begin {library}.ProgressBar pb \r\n").And.Contain(Line("_Version", version));
    }

    [Fact]
    public void A_ProgressBar_made_rather_than_read_is_written_as_VB6_would_place_it()
    {
        var form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), Head6 + FormOpen + FormClose,
            new NullSink())!;
        var made = new ComponentInstance(ProgressBarComponentClass.Instance, "pbNew")
            .SetProperty(VBProperties.LeftProperty, 8)
            .SetProperty(VBProperties.TopProperty, 8)
            .SetProperty(VBProperties.WidthProperty, 177)
            .SetProperty(VBProperties.HeightProperty, 25)
            .SetProperty(VBProperties.TabIndexProperty, 0);
        form.UpdateComponents([.. form.Components, made]);

        Save(form).Should().Contain("   Begin MSComctlLib.ProgressBar pbNew \r\n" + Line("Height", "375") + Line("Left", "120")
            + Line("TabIndex", "0") + Line("Top", "120") + Line("Width", "2655") + Line("_ExtentX", "4683") + Line("_ExtentY", "661")
            + Line("_Version", "393216") + Line("Appearance", "1") + "   End\r\n");
    }

    [Fact]
    public void A_loaded_ProgressBar_answers_its_own_Value_line_as_VB6_does_by_carrying_it()
    {
        // VB6 doesn't save Value (measured: a hand-written Value = 20 was gone after its save). HexIDE carries a line it
        // doesn't model rather than lose it; VB6 reads the file and ignores it.
        var (form, bar) = Read(Head6, Block("MSComctlLib", Line("Height", "375"), Line("Left", "120"), Line("Top", "120"),
            Line("Width", "2655"), Line("Value", "20")));

        bar.UnknownRawProperties.Select(p => p.Name).Should().Contain("Value");
        Save(form).Should().Contain(Line("Value", "20"));
    }

    [Fact]
    public void The_ProgressBar_corpus_saves_are_read_as_ProgressBars()
    {
        var dir = RepoTree.Root();
        var saved = Path.Join(dir, "corpus", "inbox-controls", "saved");

        var bars = Directory.EnumerateFiles(saved, "*.frm", SearchOption.AllDirectories)
            .SelectMany(f => new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"),
                Vb6TextFile.ReadAllText(f), new NullSink())!.Components)
            .Where(c => c.GetPropertyOrDefault(InBoxComponentClass.LoadedTypeNameProperty)
                ?.EndsWith(".ProgressBar", StringComparison.Ordinal) == true)
            .ToList();

        bars.Should().HaveCount(30).And.OnlyContain(c => c.BaseClass is ProgressBarComponentClass);
        bars.Select(c => c.GetPropertyOrDefault(InBoxComponentClass.LoadedTypeNameProperty)).Distinct()
            .Should().BeEquivalentTo(["MSComctlLib.ProgressBar", "ComctlLib.ProgressBar"]);
    }

    // Found by fuzzing the .frm (#1222). A saved own value HexIDE can't read is kept as its line. The writer used to keep it
    // and also write the default, always written for Appearance, so the block held the property twice, and the next save
    // kept only the default: a typo for 0 became 1.
    [Theory]
    [InlineData("O")]
    [InlineData("flat")]
    public void An_own_value_that_cannot_be_read_is_kept_once_in_its_place_and_saves_stably(string unreadable)
    {
        var block = Block("ComctlLib",
            Line("Height", "375"), Line("Left", "120"), Line("TabIndex", "0"), Line("Top", "120"), Line("Width", "2655"),
            Line("_ExtentX", "4683"), Line("_ExtentY", "661"), Line("_Version", "327682"), Line("BorderStyle", "1"),
            Line("Appearance", unreadable), Line("MousePointer", "11"), Line("Max", "50"));
        var (form, _) = Read(Head5, block);

        var first = Save(form);
        first.Should().Contain(Line("BorderStyle", "1") + Line("Appearance", unreadable) + Line("MousePointer", "11"));
        first.Split("Appearance").Should().HaveCount(2, "the property is written once");

        var reread = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), first, new NullSink())!;
        Save(reread).Should().Be(first);
    }

    // Also found by fuzzing the .frm (#1222): a form block holding another form read as two forms in one model, and saving
    // it threw. VB6 never writes one, and HexIDE now refuses it as it refuses any file that isn't a form.
    [Theory]
    [InlineData("VB.Form", false)]
    [InlineData("VB.UserControl", false)]
    [InlineData("VB.Form", true)]
    [InlineData("VB.UserControl", true)]
    public void A_form_that_holds_another_form_is_not_a_form_file(string inner, bool insideFrame)
    {
        var errors = new System.Collections.Generic.List<string>();
        var block = insideFrame
            ? $"   Begin VB.Frame Frame1 \r\n      Begin {inner} Inner \r\n      End\r\n   End\r\n"
            : $"   Begin {inner} Inner \r\n   End\r\n";
        var text = Head6 + FormOpen + block + FormClose;

        var form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), text, new ListSink(errors));

        form.Should().BeNull();
        errors.Should().ContainSingle().Which.Should().Contain("not a valid form file");
    }

    private sealed class ListSink(System.Collections.Generic.List<string> errors) : IDeserializeErrorSink
    {
        public void LogError(string error) => errors.Add(error);
    }
}
