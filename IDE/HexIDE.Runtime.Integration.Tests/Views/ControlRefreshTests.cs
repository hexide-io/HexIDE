using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using HexIDE.Runtime;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Integration.Tests.Views;

// #8259: Refresh on the controls that only draw themselves. VB6 SP6, native and p-code alike:
// docs/vb6-fidelity-oracle/refresh-on-each-control.md.
public partial class DrawingMethodsTests
{
    private const string EveryControl = """
        VERSION 5.00
        Begin VB.Form Form1
           Caption = "Form1"
           ClientHeight = 6000
           ClientWidth = 9000
           Begin VB.PictureBox Picture1
              Left = 4000
              Top = 100
              Width = 3000
              Height = 2000
              Begin VB.Label LabelO
                 Left = 100
              End
              Begin VB.Label LabelT
                 BackStyle = 0
              End
              Begin VB.Image ImageP
                 Left = 100
              End
              Begin VB.Shape ShapeP
                 Left = 100
              End
              Begin VB.Line LineP
                 X1 = 100
                 X2 = 900
                 Y1 = 900
                 Y2 = 900
              End
           End
           Begin VB.Frame Frame1
              Left = 4000
              Top = 2500
              Width = 3000
              Height = 2000
              Begin VB.Label LabelF
                 BackStyle = 0
              End
              Begin VB.Image ImageF
                 Left = 100
              End
              Begin VB.Shape ShapeF
                 Left = 100
              End
           End
           Begin VB.Label Label1
              Left = 100
           End
           Begin VB.Label Label2
              BackStyle = 0
           End
           Begin VB.TextBox Text1
              Left = 100
           End
           Begin VB.CommandButton Command1
              Left = 100
           End
           Begin VB.CheckBox Check1
              Left = 100
           End
           Begin VB.OptionButton Option1
              Left = 100
           End
           Begin VB.ListBox List1
              Left = 100
           End
           Begin VB.ComboBox Combo1
              Left = 100
           End
           Begin VB.HScrollBar HScroll1
              Left = 100
           End
           Begin VB.VScrollBar VScroll1
              Left = 100
           End
           Begin VB.Image Image1
              Left = 100
           End
           Begin VB.Shape Shape1
              Left = 100
           End
           Begin VB.Line Line1
              X1 = 100
              X2 = 900
              Y1 = 5000
              Y2 = 5000
           End
           Begin VB.FileListBox File1
              Left = 100
           End
        End
        Attribute VB_Name = "Form1"

        """;

    private const string EveryHandler = """
        Private Sub Form_Paint()
            Debug.Print "P"
        End Sub
        Private Sub Picture1_Paint()
            Debug.Print "p"
        End Sub
        Private Sub Text1_Change()
            Debug.Print "Change"
        End Sub
        Private Sub Text1_GotFocus()
            Debug.Print "GotFocus"
        End Sub
        Private Sub Check1_Click()
            Debug.Print "Click"
        End Sub
        Private Sub Option1_Click()
            Debug.Print "Click"
        End Sub
        Private Sub List1_Click()
            Debug.Print "Click"
        End Sub
        Private Sub Combo1_Change()
            Debug.Print "Change"
        End Sub
        Private Sub HScroll1_Change()
            Debug.Print "Change"
        End Sub

        """;

    private static Run RunRefresh(string code, string load = "")
    {
        var run = RunLoad(EveryControl, load, window =>
        {
            ((VBFormRuntime)window).ExecuteSub("Probe");
            Dispatcher.UIThread.RunJobs();
        }, "Public Sub Probe()\nDebug.Print \"start\"\n" + code + "\nEnd Sub\n" + EveryHandler);
        // What showing the form printed isn't the question.
        run.Printed.RemoveRange(0, run.Printed.IndexOf("start") + 1);
        return run;
    }

    private static void CheckRefresh(string code, string expected, string load = "")
    {
        var run = RunRefresh(code, load);
        run.Errors.Should().BeEmpty();
        string.Join("|", run.Printed).Should().Be(expected);
    }

    [AvaloniaTheory]
    [InlineData("Label1", "err 0")]
    [InlineData("Text1", "err 0")]
    [InlineData("Command1", "err 0")]
    [InlineData("Check1", "err 0")]
    [InlineData("Option1", "err 0")]
    [InlineData("Frame1", "err 0")]
    [InlineData("List1", "err 0")]
    [InlineData("Combo1", "err 0")]
    [InlineData("HScroll1", "err 0")]
    [InlineData("VScroll1", "err 0")]
    [InlineData("Label2", "P|err 0")]
    [InlineData("Image1", "P|err 0")]
    [InlineData("Shape1", "P|err 0")]
    [InlineData("Line1", "P|err 0")]
    [InlineData("LabelO", "err 0")]
    [InlineData("LabelT", "p|err 0")]
    [InlineData("ImageP", "p|err 0")]
    [InlineData("ShapeP", "p|err 0")]
    [InlineData("LineP", "p|err 0")]
    [InlineData("LabelF", "err 0")]
    [InlineData("ImageF", "err 0")]
    [InlineData("ShapeF", "err 0")]
    public void Refresh_raises_only_its_containers_Paint(string control, string expected) =>
        CheckRefresh($"{control}.Refresh\nDebug.Print \"err \" & Err.Number", expected);

    [AvaloniaTheory]
    [InlineData("Label1")]
    [InlineData("Command1")]
    [InlineData("Label2")]
    [InlineData("Image1")]
    [InlineData("LineP")]
    public void Refresh_on_a_hidden_control_does_nothing(string control) =>
        CheckRefresh($"{control}.Refresh\nDebug.Print \"err \" & Err.Number & \" \" & {control}.Visible", "err 0 False", load: $"{control}.Visible = False");

    [AvaloniaTheory]
    [InlineData("LabelT")]
    [InlineData("ImageP")]
    [InlineData("ShapeP")]
    public void Refresh_in_a_hidden_PictureBox_does_nothing(string control) =>
        CheckRefresh($"{control}.Refresh\nDebug.Print \"err \" & Err.Number", "err 0", load: "Picture1.Visible = False");

    [AvaloniaTheory]
    [InlineData("Label2")]
    [InlineData("Shape1")]
    [InlineData("LabelT")]
    [InlineData("LineP")]
    public void Refresh_with_AutoRedraw_True_raises_no_Paint(string control) =>
        CheckRefresh($"{control}.Refresh\nDebug.Print \"err \" & Err.Number", "err 0", load: "AutoRedraw = True\nPicture1.AutoRedraw = True");

    // VB6 doesn't run out of stack: a Paint that goes on refreshing nests 31 deep, and then its Refresh does nothing.
    [AvaloniaTheory]
    [InlineData(3, "3, err 0")]
    [InlineData(100, "31, err 0")]
    [InlineData(100000, "31, err 0")]
    public void Refresh_inside_the_Paint_it_raises_stops_31_deep(int limit, string expected)
    {
        var run = RunLoad(EveryControl.ReplaceLineEndings("\n").Replace("Attribute VB_Name = \"Form1\"\n", "Attribute VB_Name = \"Form1\"\nPublic Limit As Long, Depth As Long, Deepest As Long\n"), "", window =>
        {
            ((VBFormRuntime)window).ExecuteSub("Probe");
            Dispatcher.UIThread.RunJobs();
        }, $"""
            Public Sub Probe()
                Limit = {limit}
                Image1.Refresh
                Debug.Print Deepest & ", err " & Err.Number
            End Sub
            Private Sub Form_Paint()
                If Limit = 0 Then Exit Sub
                Depth = Depth + 1
                If Depth > Deepest Then Deepest = Depth
                If Depth < Limit Then Image1.Refresh
                Depth = Depth - 1
            End Sub
            """);

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal(expected);
    }

    [AvaloniaFact]
    public void Refresh_before_the_form_shows_does_nothing()
    {
        var run = RunLoad(EveryControl, "Label1.Refresh\nImage1.Refresh\nCommand1.Refresh\nDebug.Print \"err \" & Err.Number", procedures: EveryHandler);

        run.Errors.Should().BeEmpty();
        run.Printed.TakeWhile(line => line != "P").Should().Equal("err 0");
    }

    [AvaloniaTheory]
    [InlineData("o.Refresh", "0")]
    [InlineData("o.Refresh 1", "450")]
    public void Refresh_late_bound(string statement, string expected) =>
        CheckRefresh($"Dim o As Object\nSet o = Label1\nOn Error Resume Next\n{statement}\nDebug.Print CStr(Err.Number)", expected);

    // CallByName gives Empty for it on every control (TestData/CallByName/controls.tsv).
    [AvaloniaTheory]
    [InlineData("Label1")]
    [InlineData("Label2")]
    [InlineData("Text1")]
    [InlineData("Command1")]
    [InlineData("Check1")]
    [InlineData("Option1")]
    [InlineData("Frame1")]
    [InlineData("List1")]
    [InlineData("Combo1")]
    [InlineData("HScroll1")]
    [InlineData("VScroll1")]
    [InlineData("Image1")]
    [InlineData("Shape1")]
    [InlineData("Line1")]
    public void Refresh_by_name_gives_Empty(string control)
    {
        var run = RunRefresh($"Dim v As Variant\nv = CallByName({control}, \"Refresh\", vbMethod)\nDebug.Print TypeName(v)");

        run.Errors.Should().BeEmpty();
        run.Printed.Last().Should().Be("Empty");
    }

    // The three that read the disk again are not measured yet.
    [AvaloniaFact]
    public void Refresh_on_a_file_list_still_refuses()
    {
        var run = RunRefresh("On Error Resume Next\nFile1.Refresh\nDebug.Print \"continued\"");

        run.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>()
            .Which.Message.Should().Be("FileListBox.Refresh is not implemented (#7123)");
        run.Printed.Should().BeEmpty();
    }
}
