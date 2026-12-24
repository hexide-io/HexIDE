using System.Collections.Generic;
using System.Threading;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using HexIDE.Runtime;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// A control's Left, Top, Width and Height as a running program reads and writes them (#933, #791): in its container's
/// ScaleMode, as a Single, held as whole twips. Every expectation was measured on vb6.exe, native and p-code agreeing
/// (the oracle's "A control's position at run time"), and each reads a value that came from a .frm through a program,
/// because an assignment read straight back passes in any unit.
/// </summary>
public class ControlPositionTests
{
    private sealed class NullSink : IDeserializeErrorSink
    {
        public void LogError(string _) { }
    }

    private const string TwipsForm = "";
    private const string PixelForm = "   ScaleHeight     =   206\r\n   ScaleMode       =   3  'Pixel\r\n   ScaleWidth      =   312\r\n";

    private const string TextBox =
        "   Begin VB.TextBox Text1 \r\n      Height          =   495\r\n      Left            =   120\r\n"
      + "      Text            =   \"t1\"\r\n      Top             =   120\r\n      Width           =   1215\r\n   End\r\n";

    private const string NarrowPixelTextBox =
        "   Begin VB.TextBox Text1 \r\n      Height          =   33\r\n      Left            =   8\r\n"
      + "      Text            =   \"t1\"\r\n      Top             =   8\r\n      Width           =   81\r\n   End\r\n";

    private const string LabelAndButton =
        "   Begin VB.Label Label1 \r\n      Caption         =   \"l1\"\r\n      Height          =   255\r\n"
      + "      Left            =   240\r\n      Top             =   720\r\n      Width           =   1200\r\n   End\r\n"
      + "   Begin VB.CommandButton Command1 \r\n      Caption         =   \"c1\"\r\n      Height          =   495\r\n"
      + "      Left            =   240\r\n      Top             =   1200\r\n      Width           =   1215\r\n   End\r\n";

    private static string Form(string scale, string controls) =>
        "VERSION 5.00\r\nBegin VB.Form Form1 \r\n   Caption         =   \"Form1\"\r\n   ClientHeight    =   3090\r\n"
      + "   ClientWidth     =   4680\r\n" + scale + controls + "End\r\nAttribute VB_Name = \"Form1\"\r\n";

    private sealed record Run(List<string> Printed, List<Exception> Errors);

    /// <summary>Run Form1 as F5 does, with <paramref name="load"/> as its Load, then close it.</summary>
    private static Run RunLoad(string frm, string load)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var code = "Private Sub Form_Load()\r\n" + load.ReplaceLineEndings("\r\n") + "\r\nEnd Sub\r\n"
            + "Sub S(ByVal what As String, ByVal v As Variant)\r\n    Debug.Print what & \" = \" & v & \" \" & TypeName(v)\r\nEnd Sub\r\n";
        var form = new FormDeserializer().Deserialize(project, frm + code, new NullSink())!;
        project.AddForm(form);

        var run = new Run([], []);
        void OnFaulted(VBWindowContext _, Exception e) => run.Errors.Add(e);
        void OnRunTimeError(VBWindowContext _, VBRunTimeException e) => run.Errors.Add(e);
        void OnCompileError(VBWindowContext _, VBCompileErrorException e) => run.Errors.Add(e);
        VBDebugConsole.Output += run.Printed.Add;
        VBWindowContext.Faulted += OnFaulted;
        VBWindowContext.RunTimeError += OnRunTimeError;
        VBWindowContext.CompileError += OnCompileError;
        try
        {
            VBLoader.RunForm(form, CancellationToken.None, out var window);
            Dispatcher.UIThread.RunJobs();
            window.Close();
        }
        finally
        {
            VBDebugConsole.Output -= run.Printed.Add;
            VBWindowContext.Faulted -= OnFaulted;
            VBWindowContext.RunTimeError -= OnRunTimeError;
            VBWindowContext.CompileError -= OnCompileError;
        }
        return run;
    }

    // z7, VB6 SP6 at 96 DPI (oracle PRs #6648 and #6698, #6229).
    // f1 uses the client rectangle saved by VB6 (oracle PR #6748, #6736).
    [AvaloniaTheory]
    [InlineData("", "7755", "4410")]
    [InlineData("   BorderStyle = 1  'Fixed Single\r\n", "7905", "4560")]
    public void An_outer_line_form_runs_with_the_derived_client_size(string borderStyle, string width, string height)
    {
        var frm = """
            VERSION 5.00
            Begin VB.Form Form1
               Caption = "Form1"
               ClientLeft = 60
               ClientTop = 345
               Height = 5000
               Left = 1200
               StartUpPosition = 3
               Top = 1200
               Width = 8000
            End
            Attribute VB_Name = "Form1"
            """;

        frm = frm.ReplaceLineEndings("\r\n").Replace("   Caption", borderStyle + "   Caption");
        var run = RunLoad(frm + "\r\n",
            "Debug.Print CStr(Me.ScaleWidth)\nDebug.Print CStr(Me.ScaleHeight)");

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal(width, height);
    }

    // #4071 / oracle PR #4095: measured at 96 dpi, MS Sans Serif 24 pt.
    [AvaloniaTheory]
    [InlineData("Width", 240)]
    [InlineData("Height", 555)]
    public void CommandButton_24pt_has_its_measured_minimum(string dimension, int expected)
    {
        var controls = "Begin VB.CommandButton C\nWidth = 1500\nHeight = 1500\n"
            + "BeginProperty Font\nName = \"MS Sans Serif\"\nSize = 24\nWeight = 400\nItalic = 0\nEndProperty\nEnd\n";
        var run = RunLoad(Form(TwipsForm, controls.ReplaceLineEndings("\r\n")),
            $"C.{dimension} = 0\nDebug.Print CStr(C.{dimension})");
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal(expected.ToString());
    }

    // Measured #4071, oracle PRs #4069 and #4095. A form needs the headless window platform.
    [AvaloniaTheory]
    [InlineData("Width")]
    [InlineData("Height")]
    public void Negative_form_size_is_380_and_keeps_the_size(string dimension)
    {
        var run = RunLoad(Form(TwipsForm, LabelAndButton),
            $"Dim oldSize As Single\noldSize = Me.{dimension}\nOn Error Resume Next\nMe.{dimension} = -10\n"
            + $"Debug.Print Err.Number & \"|\" & Err.Description & \"|\" & (Me.{dimension} = oldSize)");
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("380|Invalid property value|True");
    }

    // #7827, VB6 SP6, native and p-code. PropertyAssignmentTests has the controls' rows.
    [AvaloniaTheory]
    [InlineData("Me.Left = e", "Me.Left")]
    [InlineData("Me.Width = e", "Me.Width")]
    [InlineData("Me.Caption = e", "Me.Caption")]
    [InlineData("Me.WindowState = e", "Me.WindowState")]
    [InlineData("Me.ScaleLeft = e", "Me.ScaleLeft")]
    [InlineData("Me.Move e", "Me.Left")]
    public void An_Error_value_is_13_for_a_forms_own_property(string statement, string read)
    {
        var run = RunLoad(Form(TwipsForm, TextBox), $"""
            Dim e As Variant, before As String
            e = CVErr(5)
            before = {read}
            On Error Resume Next
            {statement}
            Debug.Print Err.Number & " " & ({read} = before)
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("13 True");
    }

    // #7967, VB6 SP6, native and p-code, on a hidden form and a shown one: the smallest Width and Height, and what's left inside, with
    // both of MinButton and MaxButton on. A form with no caption bar goes down to its border.
    [AvaloniaTheory]
    [InlineData(0, false, true, "100x100 105x105")]
    [InlineData(0, true, true, "1890x585 1800x0")]
    [InlineData(1, false, true, "1890x585 1800x150")]
    [InlineData(1, true, true, "1890x585 1800x0")]
    [InlineData(1, false, false, "100x100 75x75")]
    [InlineData(2, false, true, "2040x585 1800x0")]
    [InlineData(2, true, true, "2040x585 1800x0")]
    [InlineData(2, false, false, "240x240 0x0")]
    [InlineData(3, false, true, "900x585 810x150")]
    [InlineData(3, false, false, "100x100 15x15")]
    [InlineData(4, false, true, "480x585 390x150")]
    [InlineData(5, false, true, "630x585 390x0")]
    [InlineData(5, false, false, "240x240 0x0")]
    public void A_form_takes_its_smallest_size_for_anything_less(int borderStyle, bool menu, bool captionBar, string expected) =>
        SmallestSize(borderStyle, menu, captionBar, systemMenuBar: false).Should().Equal(expected, expected);

    // On macOS a form's menus go in the system menu bar (#5065), so the form keeps the height that a bar in
    // the window would take (#8171). VB6 has no such bar to measure.
    [AvaloniaTheory]
    [InlineData(0, "1890x585 1800x150")]
    [InlineData(1, "1890x585 1800x150")]
    [InlineData(2, "2040x585 1800x0")]
    public void A_form_with_its_menus_in_the_system_menu_bar_keeps_the_height_a_bar_would_take(int borderStyle, string expected) =>
        SmallestSize(borderStyle, menu: true, captionBar: true, systemMenuBar: true).Should().Equal(expected, expected);

    // The menu bar's place is set here, so that the measured rows run with it in the window on every platform.
    private static IReadOnlyList<string> SmallestSize(int borderStyle, bool menu, bool captionBar, bool systemMenuBar)
    {
        var frm = Form(TwipsForm, menu ? "   Begin VB.Menu mnuA\r\n      Caption = \"A\"\r\n   End\r\n" : "")
            .Replace("   ClientHeight", $"   BorderStyle = {borderStyle}\r\n   ClientHeight");
        if (!captionBar)
            frm = frm.Replace("   Caption         =   \"Form1\"\r\n", "").Replace("   ClientHeight", "   ControlBox = 0\r\n   ClientHeight");
        var previous = FormNativeMenu.UseSystemMenuBar;
        FormNativeMenu.UseSystemMenuBar = systemMenuBar;
        try
        {
            var run = RunLoad(frm, """
                Me.Width = 100
                Me.Height = 100
                Debug.Print Width & "x" & Height & " " & ScaleWidth & "x" & ScaleHeight
                Me.Move 0, 0, 3000, 2000
                Me.Move 0, 0, 100, 100
                Debug.Print Width & "x" & Height & " " & ScaleWidth & "x" & ScaleHeight
                """);
            run.Errors.Should().BeEmpty();
            return run.Printed;
        }
        finally
        {
            FormNativeMenu.UseSystemMenuBar = previous;
        }
    }

    // The same measurements: the title bar's boxes decide the width. ControlBox, MinButton, MaxButton and Caption are the file's.
    [AvaloniaTheory]
    [InlineData(1, true, true, false, 1890)]
    [InlineData(1, true, false, true, 1890)]
    [InlineData(1, true, false, false, 900)]
    [InlineData(1, false, true, true, 570)]
    [InlineData(2, true, false, true, 2040)]
    [InlineData(2, true, false, false, 1050)]
    [InlineData(2, false, false, false, 720)]
    [InlineData(3, true, true, true, 900)]
    [InlineData(3, false, true, true, 570)]
    [InlineData(4, true, false, false, 480)]
    [InlineData(4, false, true, true, 150)]
    [InlineData(5, true, false, false, 630)]
    [InlineData(5, false, true, true, 300)]
    public void A_forms_smallest_width_follows_its_title_bars_boxes(int borderStyle, bool controlBox, bool minButton, bool maxButton, int expected)
    {
        var run = RunLoad(Form(TwipsForm, "").Replace("   ClientHeight", $"""
               BorderStyle = {borderStyle}
               ControlBox = {(controlBox ? -1 : 0)}
               MinButton = {(minButton ? -1 : 0)}
               MaxButton = {(maxButton ? -1 : 0)}
               ClientHeight
            """.ReplaceLineEndings("\r\n")), """
            Me.Width = 0
            Debug.Print Width
            Me.Move 0, 0, 3000, 2000
            Me.Move 0, 0, 0, 0
            Debug.Print Width & "x" & Height
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Select(line => line.Trim()).Should().Equal($"{expected}", $"{expected}x585");
    }

    // The commonest line in a Form_Resize. The size is limited before the event, so ScaleWidth is never less than the form keeps.
    [AvaloniaFact]
    public void Form_Resize_never_sees_less_than_the_smallest_width()
    {
        var run = RunLoad(Form(TwipsForm, TextBox), """
                Me.Move 0, 0, 100, 3000
                Me.Width = 0
            End Sub
            Private Sub Form_Resize()
                Text1.Width = ScaleWidth - 200
                Debug.Print ScaleWidth & " " & Text1.Width
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().StartWith("1800 1600").And.OnlyContain(line => line == "1800 1600");
    }

    // a-negative-or-zero-control-size.md, VB6 SP6, native and p-code: a size counts once it's a whole number of twips. -0.5 rounds
    // to 0 and takes the control's smallest size, given here. -0.6 and -100 are 380 and change nothing.
    [AvaloniaTheory]
    [InlineData("PictureBox", "Width", "15")]
    [InlineData("PictureBox", "Height", "15")]
    [InlineData("Label", "Width", "15")]
    [InlineData("Label", "Height", "15")]
    [InlineData("TextBox", "Width", "150")]
    [InlineData("TextBox", "Height", "285")]
    [InlineData("Frame", "Width", "15")]
    [InlineData("Frame", "Height", "15")]
    [InlineData("CommandButton", "Width", "75")]
    [InlineData("CommandButton", "Height", "195")]
    [InlineData("CheckBox", "Width", "75")]
    [InlineData("CheckBox", "Height", "195")]
    [InlineData("OptionButton", "Width", "75")]
    [InlineData("OptionButton", "Height", "195")]
    [InlineData("ComboBox", "Width", "390")]
    [InlineData("ListBox", "Width", "135")]
    [InlineData("ListBox", "Height", "255")]
    [InlineData("HScrollBar", "Width", "30")]
    [InlineData("HScrollBar", "Height", "30")]
    [InlineData("VScrollBar", "Width", "30")]
    [InlineData("VScrollBar", "Height", "30")]
    [InlineData("DriveListBox", "Width", "270")]
    [InlineData("DirListBox", "Width", "135")]
    [InlineData("DirListBox", "Height", "315")]
    [InlineData("FileListBox", "Width", "105")]
    [InlineData("FileListBox", "Height", "90")]
    [InlineData("Shape", "Width", "15")]
    [InlineData("Shape", "Height", "15")]
    [InlineData("Image", "Width", "15")]
    [InlineData("Image", "Height", "15")]
    public void A_size_under_0_is_380_once_rounded(string type, string dimension, string smallest)
    {
        var picture = type is "Image" ? "Stretch = -1\n" : "";
        var run = RunLoad(Form(TwipsForm, $"Begin VB.{type} C\n{picture}Width = 1500\nHeight = 1500\nEnd\n".ReplaceLineEndings("\r\n")), $"""
            Dim was As Single, v As Variant
            On Error Resume Next
            C.Width = 900: C.Height = 1200
            was = C.{dimension}
            For Each v In Array(-0.6, -1, -100)
                Err.Clear
                C.{dimension} = v
                Debug.Print Err.Number & " " & (C.{dimension} = was)
            Next
            Err.Clear
            C.{dimension} = -0.5
            Debug.Print Err.Number & " " & C.{dimension}
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("380 True", "380 True", "380 True", $"0 {smallest}");
    }

    // The size is in the container's own units, and a ScaleMode of pixels makes -0.02 a third of a twip, which is 0.
    [AvaloniaFact]
    public void A_size_under_0_is_judged_in_twips_whatever_the_ScaleMode()
    {
        var run = RunLoad(Form(PixelForm, TextBox), """
            On Error Resume Next
            Text1.Width = -0.02
            Debug.Print Err.Number & " " & Text1.Width
            Err.Clear
            Text1.Width = -0.1
            Debug.Print Err.Number & " " & Text1.Width
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("0 10", "380 10");
    }

    // a-controls-enabled-inside-a-disabled-container.md, VB6 SP6, native and p-code: a disabled form disables its controls' windows,
    // and a Timer and a menu have none.
    [AvaloniaFact]
    public void On_a_disabled_form_only_a_Timer_and_a_menu_keep_their_own_Enabled()
    {
        var run = RunLoad(Form(TwipsForm, TextBox + LabelAndButton + "   Begin VB.Timer Timer1\r\n      Left = 0\r\n      Top = 0\r\n   End\r\n"
            + "   Begin VB.Menu mnuA\r\n      Caption = \"A\"\r\n      Begin VB.Menu mnuB\r\n         Caption = \"B\"\r\n      End\r\n   End\r\n"), """
            Me.Enabled = False
            Debug.Print Text1.Enabled & Label1.Enabled & Command1.Enabled & Timer1.Enabled & mnuA.Enabled & mnuB.Enabled
            Text1.Enabled = True: Command1.Enabled = False
            Debug.Print Text1.Enabled & Command1.Enabled
            Me.Enabled = True
            Debug.Print Text1.Enabled & Label1.Enabled & Command1.Enabled & Timer1.Enabled & mnuA.Enabled & mnuB.Enabled
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("FalseFalseFalseTrueTrueTrue", "FalseFalse", "TrueTrueFalseTrueTrueTrue");
    }

    [AvaloniaFact]
    public void Loaded_zero_height_is_kept_until_assignment()
    {
        var run = RunLoad(Form(TwipsForm, LabelAndButton.Replace("Height          =   495", "Height          =   0")),
            "Debug.Print CStr(Command1.Height)\nCommand1.Width = 1215\nDebug.Print CStr(Command1.Height)");
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("0", "195");
    }

    [AvaloniaTheory]
    [InlineData("0  'Manual")]
    [InlineData("2  'CenterScreen")]
    public void A_forms_Load_reads_the_outer_position_as_Singles(string startup)
    {
        var run = RunLoad(Form("   ClientLeft = 2000\r\n   ClientTop = 1500\r\n   StartUpPosition = " + startup + "\r\n", ""),
            "S \"Left\", Me.Left\nS \"Top\", Me.Top");
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("Left = 1875 Single", "Top = 1035 Single");
    }

    [AvaloniaTheory]
    [InlineData("Left")]
    [InlineData("Top")]
    public void A_Timers_designer_position_cannot_be_read_at_run_time(string property)
    {
        var run = RunLoad(Form(TwipsForm,
            "   Begin VB.Timer Timer1\r\n      Left = 120\r\n      Top = 240\r\n   End\r\n"),
            $"Dim o As Object\nSet o = Timer1\nOn Error Resume Next\nDebug.Print o.{property}\nDebug.Print CStr(Err.Number)");

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("393");
    }

    [AvaloniaFact]
    public void A_frm_position_reads_in_twips_as_a_Single()
    {
        // Measured. HexIDE read 8, 8, 81 and 33, each a Double: pixels.
        var run = RunLoad(Form(TwipsForm, TextBox + LabelAndButton),
            "S \"Left\", Text1.Left\nS \"Top\", Text1.Top\nS \"Width\", Text1.Width\nS \"Height\", Text1.Height\nS \"Label\", Label1.Left");

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("Left = 120 Single", "Top = 120 Single", "Width = 1215 Single", "Height = 495 Single",
            "Label = 240 Single");
    }

    // #4988 / oracle PR #5161: a-property-named-twice-and-a-measurement-vb6-cant-set-in-a-frm.md, probe A.
    [AvaloniaTheory]
    [InlineData("Left", "3.4999999", 4)]
    [InlineData("Left", "0.50000001", 0)]
    [InlineData("Top", "3.4999999", 4)]
    [InlineData("Left", "1.5", 2)]
    [InlineData("Left", "2.5", 2)]
    [InlineData("Left", "-2.5", -2)]
    [InlineData("Left", "100.5", 100)]
    [InlineData("Width", "600.5", 600)]
    [InlineData("Width", "601.5", 602)]
    public void A_fractional_frm_position_in_twips_rounds_as_a_Single(string property, string text, int twips)
    {
        var run = RunLoad(Form(TwipsForm, CommandButton(property, text)), $"S \"position\", Command1.{property}");

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal($"position = {twips} Single");
    }

    // #4988 / oracle PR #5161, probes C and D: read back in twips through the same container's ScaleX or ScaleY.
    [AvaloniaTheory]
    [InlineData("Left", "10.9", "ScaleX", 10)]
    [InlineData("Left", "11.5", "ScaleX", 11)]
    [InlineData("Left", "-1.6", "ScaleX", -1)]
    [InlineData("Left", "-0.9", "ScaleX", 0)]
    [InlineData("Left", "-31.5", "ScaleX", -31)]
    [InlineData("Top", "-8.9", "ScaleY", -8)]
    [InlineData("Width", "41.9", "ScaleX", 41)]
    [InlineData("Height", "375.5", "ScaleY", 375)] // Also measured on VB6 IDE save, oracle PR #5916.
    public void A_fractional_frm_position_on_a_pixel_form_truncates(string property, string text, string convert, int twips)
    {
        var run = RunLoad(Form(PixelForm, CommandButton(property, text)),
            $"Debug.Print CStr(Me.{convert}(Command1.{property}, vbPixels, vbTwips))");

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal(twips.ToString());
    }

    [AvaloniaTheory]
    [InlineData("Left", "9.5", 9)]
    [InlineData("Top", "10.6", 10)]
    public void A_fractional_frm_position_in_a_pixel_PictureBox_truncates(string property, string text, int twips)
    {
        var run = RunLoad(Form(TwipsForm, PictureBox("3  'Pixel", CommandButton(property, text))),
            $"Debug.Print CStr(Picture1.{(property == "Top" ? "ScaleY" : "ScaleX")}(Command1.{property}, vbPixels, vbTwips))");

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal(twips.ToString());
    }

    // #7773, oracle PR #7779: the last of two ScaleMode lines is the scale the program runs in, and the loader's too.
    [AvaloniaTheory]
    [InlineData("5  'Inch", "1  'Twip", 1, 122)]
    [InlineData("1  'Twip", "3  'Pixel", 3, 121)]
    public void A_PictureBox_given_two_scales_runs_in_the_last(string first, string last, int mode, int twips)
    {
        var run = RunLoad(Form(TwipsForm, PictureBox($"{first}\r\n      ScaleMode = {last}", CommandButton("Left", "121.5"))),
            "Debug.Print CStr(Picture1.ScaleMode)\nDebug.Print CStr(Picture1.ScaleX(Command1.Left, Picture1.ScaleMode, vbTwips))");

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal(mode.ToString(), twips.ToString());
    }

    [AvaloniaFact]
    public void A_twips_PictureBox_on_a_pixel_form_rounds_its_childs_position()
    {
        var run = RunLoad(Form(PixelForm, PictureBox("1  'Twip", CommandButton("Left", "9.5"))),
            "S \"Left\", Command1.Left");

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("Left = 10 Single");
    }

    // #4988 / oracle PR #5161: the same Double assignment distinguishes Single-first rounding in twips.
    [AvaloniaTheory]
    [InlineData(TwipsForm, "3.4999999#", "4")]
    [InlineData(PixelForm, "0.5#", "0.5333334")]
    public void An_assigned_position_rounds_in_its_containers_scale(string scale, string value, string expected)
    {
        var run = RunLoad(Form(scale, LabelAndButton), $"Command1.Left = {value}\nS \"Left\", Command1.Left");

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal($"Left = {expected} Single");
    }

    private static string CommandButton(string property, string text) => $"""
           Begin VB.CommandButton Command1
              Caption = "c1"
              Height = {(property == "Height" ? text : "495")}
              Left = {(property == "Left" ? text : "240")}
              Top = {(property == "Top" ? text : "1200")}
              Width = {(property == "Width" ? text : "1215")}
           End

        """.ReplaceLineEndings("\r\n");

    private static string PictureBox(string mode, string child) =>
        $"   Begin VB.PictureBox Picture1\r\n      Height = 1500\r\n      Width = 3100\r\n      ScaleMode = {mode}\r\n"
        + child + "   End\r\n";

    [AvaloniaFact]
    public void An_assigned_position_is_twips_and_keeps_every_whole_twip()
    {
        // Measured: no snapping to whole pixels, for a windowed control or a Label. HexIDE took 1201 for pixels.
        var run = RunLoad(Form(TwipsForm, TextBox + LabelAndButton),
            "Text1.Left = 1201\nS \"Text1\", Text1.Left\nLabel1.Left = 1201\nS \"Label1\", Label1.Left\n"
            + "Text1.Width = 1001\nS \"Width\", Text1.Width\nCommand1.Left = 7\nS \"Command1\", Command1.Left\n"
            + "Text1.Top = -30\nS \"Top\", Text1.Top");

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("Text1 = 1201 Single", "Label1 = 1201 Single", "Width = 1001 Single",
            "Command1 = 7 Single", "Top = -30 Single");
    }

    [AvaloniaFact]
    public void An_assigned_position_is_rounded_to_whole_twips_half_to_even()
    {
        // Measured (#791): 1.5 and 2.5 both read 2. HexIDE kept the fraction.
        var run = RunLoad(Form(TwipsForm, TextBox),
            "Text1.Left = 1.5\nS \"a\", Text1.Left\nText1.Left = 2.5\nS \"b\", Text1.Left");

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("a = 2 Single", "b = 2 Single");
    }

    [AvaloniaFact]
    public void A_Label_is_at_least_a_pixel_wide_and_high()
    {
        // Measured: 7 and 0 read 15, and 20 reads 20, so it is a floor, not a snap.
        var run = RunLoad(Form(TwipsForm, LabelAndButton),
            "Label1.Width = 7\nS \"a\", Label1.Width\nLabel1.Width = 0\nS \"b\", Label1.Width\n"
            + "Label1.Height = 7\nS \"c\", Label1.Height\nLabel1.Width = 20\nS \"d\", Label1.Width");

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("a = 15 Single", "b = 15 Single", "c = 15 Single", "d = 20 Single");
    }

    [AvaloniaTheory]
    [InlineData("TextBox", "", 150, 285)]
    [InlineData("TextBox", "MultiLine = -1", 150, 285)]
    [InlineData("TextBox", "BorderStyle = 0", 75, 195)]
    [InlineData("TextBox", "Arial", 240, 450)]
    [InlineData("CommandButton", "", 75, 195)]
    [InlineData("CommandButton", "Arial", 120, 330)]
    [InlineData("CheckBox", "", 75, 195)]
    [InlineData("OptionButton", "", 75, 195)]
    [InlineData("ComboBox", "", 390, 0)]
    [InlineData("ComboBox", "Arial", 390, 0)]
    [InlineData("ListBox", "", 135, 255)]
    [InlineData("ListBox", "IntegralHeight = 0", 135, 255)]
    [InlineData("HScrollBar", "", 30, 30)]
    [InlineData("VScrollBar", "", 30, 30)]
    [InlineData("Frame", "", 15, 15)]
    [InlineData("PictureBox", "", 15, 15)]
    [InlineData("PictureBox", "BorderStyle = 0", 15, 15)]
    [InlineData("Image", "", 15, 15)]
    [InlineData("Shape", "", 15, 15)]
    [InlineData("Label", "BorderStyle = 1", 15, 15)]
    public void A_controls_measured_minimum_is_a_floor(string type, string variant, int width, int height)
    {
        // #1029: only the recorded font/border combinations, without extrapolating from host font metrics.
        var properties = variant == "Arial"
            ? "BeginProperty Font\nName = \"Arial\"\nSize = 14.25\nWeight = 400\nItalic = 0\nEndProperty"
            : variant;
        var controls = $"Begin VB.{type} C\nWidth = 1500\nHeight = 495\n{properties}\nEnd\n";
        var body = "C.Width = 7\nS \"w\", C.Width\nC.Width = 0\nS \"zero\", C.Width\n"
            + "C.Width = 100\nS \"above\", C.Width\n";
        var expected = new List<string> { $"w = {width} Single", $"zero = {width} Single", $"above = {Math.Max(100, width)} Single" };
        if (height == 0)
        {
            body += "On Error Resume Next\nC.Height = 7\nDebug.Print CStr(Err.Number)";
            expected.Add("383");
        }
        else
        {
            body += "C.Height = 7\nS \"h\", C.Height\nC.Height = 0\nS \"hz\", C.Height\n"
                + "C.Height = 100\nS \"ha\", C.Height";
            expected.AddRange([$"h = {height} Single", $"hz = {height} Single", $"ha = {Math.Max(100, height)} Single"]);
        }
        var run = RunLoad(Form(TwipsForm, controls.ReplaceLineEndings("\r\n")), body);

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal(expected);
    }

    [AvaloniaFact]
    public void Simple_combo_Move_keeps_the_existing_width_floor()
    {
        var run = RunComboWidth("Style = 1", "C.Move 120, 120, 383");

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("w = 390 Single");
    }

    // VB6 SP6 native and p-code readback in #6665, oracle PR #7663 (ms6665).
    [AvaloniaTheory]
    [InlineData(60, 390)]
    [InlineData(374, 390)]
    [InlineData(382, 390)]
    [InlineData(383, 383)]
    [InlineData(389, 389)]
    [InlineData(390, 390)]
    public void Default_3D_simple_combo_compares_assigned_width_in_rounded_pixels(int assigned, int expected)
    {
        var run = RunComboWidth("Style = 1", $"C.Width = {assigned}");

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal($"w = {expected} Single");
    }

    // The 1215-twip assignment measured in oracle PR #7663 must change the current width.
    [AvaloniaFact]
    public void Default_3D_simple_combo_can_grow_back_to_its_loaded_width()
    {
        var run = RunComboWidth("Style = 1", "C.Width = 390\nS \"small\", C.Width\nC.Width = 1215");

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("small = 390 Single", "w = 1215 Single");
    }

    [AvaloniaTheory]
    [InlineData("Style = 0")]
    [InlineData("Style = 2")]
    [InlineData("Style = 1\nBeginProperty Font\nName = \"Arial\"\nSize = 12\nWeight = 400\nItalic = 0\nEndProperty")]
    [InlineData("Style = 1\nAppearance = 0")]
    [InlineData("Style = 1", "Frame")]
    public void Excluded_combos_keep_the_existing_width_floor(string properties, string? container = null)
    {
        var run = RunComboWidth(properties, "C.Width = 383", container);

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("w = 390 Single");
    }

    private static Run RunComboWidth(string properties, string assignment, string? container = null)
    {
        var combo = $"Begin VB.ComboBox C\nWidth = 1215\nHeight = 960\n{properties}\nEnd\n";
        var controls = container is null ? combo : $"Begin VB.{container} Container1\n{combo}End\n";
        return RunLoad(Form(TwipsForm, controls.ReplaceLineEndings("\r\n")), assignment + "\nS \"w\", C.Width");
    }

    [AvaloniaFact]
    public void TextBox_Move_uses_the_same_measured_floor()
    {
        var run = RunLoad(Form(TwipsForm, TextBox),
            "Text1.Move 120, 120, 7, 7\nS \"w\", Text1.Width\nS \"h\", Text1.Height");

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("w = 150 Single", "h = 285 Single");
    }

    // #7911: VB6 SP6 native and p-code agree, including when Left is assigned its own value.
    [AvaloniaTheory]
    [InlineData("TextBox", 81, 60, 150, 285)]
    [InlineData("CommandButton", 30, 60, 75, 195)]
    [InlineData("CheckBox", 30, 60, 75, 195)]
    [InlineData("HScrollBar", 15, 15, 30, 30)]
    [InlineData("ComboBox", 60, 315, 390, 315)]
    [InlineData("Label", 8, 8, 8, 8)]
    [InlineData("PictureBox", 8, 8, 8, 8)]
    [InlineData("Frame", 8, 8, 8, 8)]
    public void Assigning_Left_to_itself_applies_the_measured_minimum(string type, int width, int height,
        int movedWidth, int movedHeight)
    {
        var run = RunLoad(Form(TwipsForm, SizedControl(type, "C", width, height)),
            "S \"w\", C.Width\nS \"h\", C.Height\nC.Left = C.Left\nS \"moved w\", C.Width\nS \"moved h\", C.Height");

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal($"w = {width} Single", $"h = {height} Single",
            $"moved w = {movedWidth} Single", $"moved h = {movedHeight} Single");
    }

    [AvaloniaFact]
    public void Moving_a_ListBox_keeps_the_size_it_loaded()
    {
        // #7911: Left leaves the loaded size alone. Fitting the loaded height belongs to #6665.
        var run = RunLoad(Form(TwipsForm, SizedControl("ListBox", "C", 60, 60)), """
            Dim loadedHeight As Single
            loadedHeight = C.Height
            S "loaded w", C.Width
            C.Left = C.Left
            S "moved w", C.Width
            S "same h", C.Height = loadedHeight
            """);

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("loaded w = 135 Single", "moved w = 135 Single", "same h = True Boolean");
    }

    // #7911: each statement runs on a freshly loaded TextBox.
    [AvaloniaTheory]
    [InlineData("Left = 100", 150, 285)]
    [InlineData("Top = 200", 150, 285)]
    [InlineData("Move 100", 150, 285)]
    [InlineData("Height = 400", 150, 400)]
    [InlineData("Visible = False", 81, 60)]
    [InlineData("Enabled = False", 81, 60)]
    [InlineData("Text = \"changed\"", 81, 60)]
    [InlineData("FontSize = 12", 81, 60)]
    public void A_TextBox_applies_its_minimum_only_when_moved_or_sized(string statement, int width, int height)
    {
        var run = RunLoad(Form(TwipsForm, SizedControl("TextBox", "C", 81, 60)),
            $"C.{statement}\nS \"w\", C.Width\nS \"h\", C.Height");

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal($"w = {width} Single", $"h = {height} Single");
    }

    [AvaloniaTheory]
    [InlineData(150, 285)]
    [InlineData(1215, 495)]
    public void Moving_a_TextBox_at_or_above_its_minimum_keeps_its_size(int width, int height)
    {
        // #7911: guard the existing behaviour at and above the measured floors.
        var run = RunLoad(Form(TwipsForm, SizedControl("TextBox", "C", width, height)),
            "C.Move 100\nS \"w\", C.Width\nS \"h\", C.Height");

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal($"w = {width} Single", $"h = {height} Single");
    }

    [AvaloniaFact]
    public void Moving_undersized_controls_adds_no_Resize_or_Change_events()
    {
        // #7911: compare with the events HexIDE delivers when the same form starts without any move.
        var frm = Form(TwipsForm, SizedControl("TextBox", "Text1", 81, 60)
            + SizedControl("HScrollBar", "Scroll1", 15, 15) + SizedControl("ComboBox", "Combo1", 60, 315)
            + SizedControl("PictureBox", "Picture1", 8, 8))
            + """
            Private Sub Form_Resize()
                Debug.Print "form resize"
            End Sub
            Private Sub Picture1_Resize()
                Debug.Print "picture resize"
            End Sub
            Private Sub Text1_Change()
                Debug.Print "text change"
            End Sub
            Private Sub Scroll1_Change()
                Debug.Print "scroll change"
            End Sub
            Private Sub Combo1_Change()
                Debug.Print "combo change"
            End Sub
            """.ReplaceLineEndings("\r\n") + "\r\n";
        var baseline = RunLoad(frm, "");
        var run = RunLoad(frm, "Text1.Left = 100\nScroll1.Top = 200\nCombo1.Move 100\nPicture1.Move 100");

        baseline.Errors.Should().BeEmpty();
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal(baseline.Printed);
    }

    private static string SizedControl(string type, string name, int width, int height) =>
        $"   Begin VB.{type} {name}\r\n      Width = {width}\r\n      Height = {height}\r\n   End\r\n";

    [AvaloniaFact]
    public void A_position_past_a_Long_in_twips_is_Overflow()
    {
        // Measured: `Left = 1E+20`, which a Single holds, is 6.
        var run = RunLoad(Form(TwipsForm, TextBox), "On Error Resume Next\nText1.Left = 1E+20\nDebug.Print Err.Number & \" \" & Text1.Left");

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("6 120");
    }

    [AvaloniaFact]
    public void A_pixel_forms_frm_still_holds_twips_and_its_program_reads_pixels()
    {
        // Measured: the .frm's Left = 8 is 8 twips, read as 0.5333334 pixels, and 10.5 pixels is stored as 158 twips.
        // #7911 reads Width straight after the move and again in twips.
        var run = RunLoad(Form(PixelForm, NarrowPixelTextBox), """
            S "Left", Text1.Left
            S "Width", Text1.Width
            Text1.Left = 10.5
            S "after", Text1.Left
            S "moved Width", Text1.Width
            Me.ScaleMode = 1
            S "twip Left", Text1.Left
            S "twip Width", Text1.Width
            """);

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("Left = 0.5333334 Single", "Width = 5.4 Single", "after = 10.53333 Single",
            "moved Width = 10 Single", "twip Left = 158 Single", "twip Width = 150 Single");
    }

    [AvaloniaFact]
    public void Changing_ScaleMode_alone_keeps_the_saved_TextBox_width()
    {
        // #7911: changing the form's scale without moving Text1 leaves its width at the saved 81 twips.
        var run = RunLoad(Form(PixelForm, NarrowPixelTextBox), "Me.ScaleMode = 1\nS \"w\", Text1.Width");

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("w = 81 Single");
    }

    [AvaloniaFact]
    public void A_Frames_children_stay_in_twips_on_a_pixel_form()
    {
        // Measured: a Frame has no ScaleMode, so its children are twips; the Frame itself is the form's child, in pixels.
        var frm = Form(PixelForm,
            "   Begin VB.Frame Frame1 \r\n      Caption         =   \"f1\"\r\n      Height          =   120\r\n"
          + "      Left            =   16\r\n      Top             =   16\r\n      Width           =   200\r\n"
          + "      Begin VB.TextBox Text2 \r\n         Height          =   30\r\n         Left            =   240\r\n"
          + "         Text            =   \"t2\"\r\n         Top             =   24\r\n         Width           =   60\r\n      End\r\n"
          + "   End\r\n");
        var run = RunLoad(frm, "S \"Frame1\", Frame1.Left\nS \"Text2\", Text2.Left\nS \"Width\", Text2.Width");

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("Frame1 = 1.066667 Single", "Text2 = 240 Single", "Width = 60 Single");
    }

    [AvaloniaFact]
    public void A_PictureBoxs_children_are_in_its_ScaleMode()
    {
        // Measured: in a pixel PictureBox, a TextBox at 150 twips reads 10, and 20 pixels is 300 twips. The PictureBox is
        // the form's child, in twips.
        var frm = Form(TwipsForm,
            "   Begin VB.PictureBox Picture1 \r\n      Height          =   1500\r\n      Left            =   120\r\n"
          + "      ScaleHeight     =   96\r\n      ScaleMode       =   3  'Pixel\r\n      ScaleWidth      =   196\r\n"
          + "      Top             =   120\r\n      Width           =   3000\r\n"
          + "      Begin VB.TextBox Text3 \r\n         Height          =   495\r\n         Left            =   150\r\n"
          + "         Text            =   \"t3\"\r\n         Top             =   75\r\n         Width           =   1215\r\n      End\r\n"
          + "   End\r\n");
        var run = RunLoad(frm, "S \"Picture1\", Picture1.Left\nS \"Left\", Text3.Left\nS \"Top\", Text3.Top\nS \"Width\", Text3.Width");

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("Picture1 = 120 Single", "Left = 10 Single", "Top = 5 Single", "Width = 81 Single");
    }

    [AvaloniaTheory]
    [InlineData("2  'Point", "S \"Left\", Text1.Left|S \"Width\", Text1.Width", "Left = 6 Single|Width = 60.75 Single")]
    [InlineData("5  'Inch", "S \"Left\", Text1.Left", "Left = 8.333334E-02 Single")]
    [InlineData("4  'Character", "S \"Left\", Text1.Left|S \"Top\", Text1.Top", "Left = 1 Single|Top = 0.5 Single")]
    public void A_forms_other_ScaleModes_divide_whole_twips(string mode, string reads, string expected)
    {
        // Measured by setting the ScaleMode at run time: 120 twips is 6 points and 8.333334E-02 inches, and a character is
        // 120 twips across and 240 down. #990 also covers changing the mode at run time.
        var run = RunLoad(Form($"   ScaleMode       =   {mode}\r\n", TextBox), reads.Replace('|', '\n'));

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal(expected.Split('|'));
    }

    [AvaloniaTheory]
    [InlineData("6", "2.116669")]
    [InlineData("7", "0.2116669")]
    public void Metric_positions_use_the_measured_runtime_factor(string mode, string expected)
    {
        // #990 final decision; oracle: a-control-s-position-at-run-time (120 twips in cm/mm).
        var run = RunLoad(Form($"   ScaleMode = {mode}\r\n", TextBox), "Debug.Print CStr(Text1.Left)");
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal(expected);
    }

    [AvaloniaTheory]
    [InlineData("0  'User")]
    public void A_saved_User_scale_without_extents_uses_twips(string mode)
    {
        // #4693 final comment: a saved User scale without extents is one twip per unit.
        var run = RunLoad(Form($"   ScaleMode       =   {mode}\r\n", TextBox), "Debug.Print CStr(Text1.Left)");

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("120");
    }

    [AvaloniaFact]
    public void A_forms_own_Width_is_twips_whatever_its_ScaleMode()
    {
        // Measured: a pixel form's Me.Width is 4800, twips, for ClientWidth 4680, the frame included. That was session 0's
        // unthemed frame; HexIDE adds the themed desktop's, 240 (#1072, FormOuterSizeTests), so only the unit and the type
        // are pinned here. It used to read 312, pixels, a Double.
        var run = RunLoad(Form(PixelForm, TextBox), "Debug.Print TypeName(Me.Width) & \" \" & (Me.Width >= 4680)");

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("Single True");
    }
}
