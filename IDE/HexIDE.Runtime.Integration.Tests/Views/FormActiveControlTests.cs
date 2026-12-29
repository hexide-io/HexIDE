using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using HexIDE.Runtime;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

// Measured in #2437 and docs/vb6-fidelity-oracle/a-forms-own-activecontrol.md (#2279).
public class FormActiveControlTests
{
    private sealed class NullSink : IDeserializeErrorSink
    {
        public void LogError(string _) { }
    }

    private const string Report = """
        Private Sub Form_Load()
            Debug.Print "loaded"
        End Sub
        Public Sub Focus_Text1()
            Text1.SetFocus
        End Sub
        Public Sub Focus_Command1()
            Command1.SetFocus
        End Sub
        Public Sub Report()
            If Me.ActiveControl Is Nothing Then Debug.Print "none" Else Debug.Print Me.ActiveControl.Name
        End Sub
        Public Sub HideAndReportScreen()
            Me.Hide
            Debug.Print Screen.ActiveForm.Name
        End Sub
        Public Sub HideAndReport()
            Me.Hide
            Debug.Print Me.ActiveControl.Name
            Debug.Print Screen.ActiveForm.Name
        End Sub
        Public Sub LoadAndReport()
            Load Form2
            If Form2.ActiveControl Is Nothing Then Debug.Print "none"
        End Sub
        Public Sub OtherAndReport()
            Form2.Show
            Form2.Text1.SetFocus
            Debug.Print Me.ActiveControl.Name
        End Sub
        Public Sub ReloadAndReport()
            Form2.Show
            Form2.Text1.SetFocus
            Unload Form2
            If Form2.ActiveControl Is Nothing Then Debug.Print "none"
        End Sub

        Public Sub ScreenReport()
            If Screen.ActiveForm Is Nothing Then Debug.Print "no form" Else Debug.Print Screen.ActiveForm.Name
            If Screen.ActiveControl Is Nothing Then Debug.Print "no control" Else Debug.Print Screen.ActiveControl.Name
        End Sub
        Public Sub ShowOther()
            Form2.Show
            Form2.Text1.SetFocus
        End Sub
        Public Sub ShowThird()
            Form3.Show
            Form3.Text1.SetFocus
        End Sub
        Public Sub HideThird()
            Form3.Hide
        End Sub
        Public Sub HideOther()
            Form2.Hide
        End Sub
        Public Sub HideMe()
            Me.Hide
        End Sub
        Public Sub FocusMe()
            Me.SetFocus
        End Sub

        """;

    private static string Form(string controls) =>
        "VERSION 5.00\r\nBegin VB.Form Form1 \r\n   Caption         =   \"Form1\"\r\n   ClientHeight    =   3000\r\n"
      + "   ClientWidth     =   4000\r\n" + controls + "End\r\nAttribute VB_Name = \"Form1\"\r\n" + Report;

    private static string Control(string type, string name, int top, int tabIndex) =>
        $"   Begin VB.{type} {name} \r\n"
      + "      Height          =   315\r\n"
      + "      Left            =   120\r\n"
      + $"      TabIndex        =   {tabIndex}\r\n"
      + $"      Top             =   {top}\r\n"
      + "      Width           =   1200\r\n"
      + "   End\r\n";

    private static readonly string TextAndButton = Control("TextBox", "Text1", 120, 0) + Control("CommandButton", "Command1", 600, 1);

    private sealed class Run : IDisposable
    {
        public required CancellationTokenSource Cancel { get; init; }
        public required List<string> Printed { get; init; }
        public required List<Exception> Errors { get; init; }
        public required Window Window { get; init; }
        public required Action Detach { get; init; }

        public T Named<T>(string name) where T : Control =>
            Window.GetLogicalDescendants().OfType<T>().Single(c => VBProps.GetName(c) == name);

        public List<string> Call(string sub)
        {
            var before = Printed.Count;
            ((VBFormRuntime)Window).ExecuteSub(sub);
            Pump();
            return Printed.Skip(before).ToList();
        }

        public void Dispose()
        {
            Cancel.Cancel();
            Pump();
            Window.Close();
            Detach();
        }
    }

    private static Run Start(string form, bool thirdForm = false)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var form1 = new FormDeserializer().Deserialize(project, form.ReplaceLineEndings("\r\n"), new NullSink())!;
        project.AddForm(form1);
        project.AddForm(new FormDeserializer().Deserialize(project,
            Form(TextAndButton).Replace("Form1", "Form2").ReplaceLineEndings("\r\n"), new NullSink())!);

        if (thirdForm)
            project.AddForm(new FormDeserializer().Deserialize(project,
                Form(TextAndButton).Replace("Form1", "Form3").ReplaceLineEndings("\r\n"), new NullSink())!);

        var printed = new List<string>();
        var errors = new List<Exception>();
        Action<string> print = text => printed.AddRange(text.Split("\r\n", StringSplitOptions.RemoveEmptyEntries));
        void OnFaulted(VBWindowContext _, Exception e) => errors.Add(e);
        void OnRunTimeError(VBWindowContext _, VBRunTimeException e) => errors.Add(e);
        void OnCompileError(VBWindowContext _, VBCompileErrorException e) => errors.Add(e);
        VBDebugConsole.Output += print;
        VBWindowContext.Faulted += OnFaulted;
        VBWindowContext.RunTimeError += OnRunTimeError;
        VBWindowContext.CompileError += OnCompileError;
        var cancel = new CancellationTokenSource();
        _ = VBLoader.RunForm(form1, cancel.Token, out var window);
        Pump();
        return new Run
        {
            Cancel = cancel,
            Printed = printed,
            Errors = errors,
            Window = window,
            Detach = () =>
            {
                VBDebugConsole.Output -= print;
                VBWindowContext.Faulted -= OnFaulted;
                VBWindowContext.RunTimeError -= OnRunTimeError;
                VBWindowContext.CompileError -= OnCompileError;
            },
        };
    }

    private static void Pump()
    {
        for (var i = 0; i < 20; i++)
            Dispatcher.UIThread.RunJobs();
    }

    // VB6 SP6, IDE/p-code/native: https://github.com/hexide-io/HexIDE/issues/4787.
    [AvaloniaTheory]
    [InlineData("ActiveControl")]
    [InlineData("aCtIvEcOnTrOl")]
    public void Setting_own_ActiveControl_raises_a_catchable_383_and_the_form_is_shown(string member)
    {
        var form = Form(TextAndButton).Replace("Debug.Print \"loaded\"", $"""
            On Error Resume Next
            Set {member} = Text1
            Debug.Print Err.Number & " " & Err.Description
            """);
        using var run = Start(form);
        run.Printed.Should().Equal("383 'ActiveControl' property is read-only");
        run.Errors.Should().BeEmpty();
        run.Window.IsVisible.Should().BeTrue();
    }

    // vb6.exe SP6 builds both assignments under Option Explicit, and refuses the misspelt name (#8527).
    [AvaloniaTheory]
    [InlineData("")]
    [InlineData("Option Explicit\r\n")]
    public void An_assignment_goes_through_the_forms_own_ActiveControl(string header)
    {
        var form = Form(TextAndButton).Replace("Private Sub Form_Load()", header + "Private Sub Form_Load()")
            + "Public Sub Through()\r\nActiveControl.Text = \"typed\"\r\nSet ActiveControl.Font = Command1.Font\r\nDebug.Print Text1.Text\r\nEnd Sub\r\n";
        using var run = Start(form);
        run.Call("Focus_Text1");
        var printed = run.Call("Through");
        run.Errors.Should().BeEmpty();
        printed.Should().Equal("typed");
    }

    [AvaloniaTheory]
    [InlineData("Txet1.Text = \"typed\"")]
    [InlineData("Set Txet1.MouseIcon = Nothing")]
    public void A_misspelt_control_is_not_defined_under_Option_Explicit(string statement)
    {
        var form = Form(TextAndButton).Replace("Private Sub Form_Load()", "Option Explicit\r\nPrivate Sub Form_Load()")
            + $"Public Sub Through()\r\nOn Error Resume Next\r\n{statement}\r\nDebug.Print \"went on\"\r\nEnd Sub\r\n";
        using var run = Start(form);
        run.Call("Through").Should().BeEmpty();
        run.Errors.Should().ContainSingle().Which.Should().BeOfType<VBVariableNotDefinedException>().Which.Message.Should().Contain("Txet1");
    }

    [AvaloniaFact]
    public void Own_ActiveControl_tracks_the_last_control_focused()
    {
        using var run = Start(Form(TextAndButton));
        run.Call("Focus_Text1");
        run.Call("Report").Should().Equal("Text1");
        run.Call("Focus_Command1");
        run.Call("Report").Should().Equal("Command1");
        run.Errors.Should().BeEmpty();
    }

    [AvaloniaFact]
    public void An_inactive_form_remembers_its_control()
    {
        using var run = Start(Form(TextAndButton));
        run.Call("Focus_Command1");
        run.Call("OtherAndReport").Should().Equal("loaded", "Command1");
        run.Errors.Should().BeEmpty();
    }

    [AvaloniaFact]
    public void Hiding_the_last_form_retains_its_control_and_Screens_active_form()
    {
        using var run = Start(Form(TextAndButton));
        run.Call("Focus_Command1");
        run.Call("HideAndReport").Should().Equal("Command1", "Form1");
        run.Errors.Should().BeEmpty();
    }

    [AvaloniaFact]
    public void Hiding_the_last_visible_form_keeps_Screens_active_form()
    {
        using var run = Start(Form(TextAndButton));
        run.Call("HideAndReportScreen").Should().Equal("Form1");
        run.Errors.Should().BeEmpty();
    }

    [AvaloniaFact]
    public void A_loaded_but_never_shown_form_has_no_active_control()
    {
        using var run = Start(Form(TextAndButton));
        run.Call("LoadAndReport").Should().Equal("loaded", "none");
        run.Errors.Should().BeEmpty();
    }

    [AvaloniaFact]
    public void Reading_an_unloaded_forms_control_loads_it_with_no_active_control()
    {
        using var run = Start(Form(TextAndButton));
        run.Call("ReloadAndReport").Should().Equal("loaded", "loaded", "none");
        run.Errors.Should().BeEmpty();
    }

    [AvaloniaFact]
    public void A_shown_form_with_only_a_Label_has_no_active_control()
    {
        using var run = Start(Form(Control("Label", "Label1", 120, 0)));
        run.Call("Report").Should().Equal("none");
        run.Errors.Should().BeEmpty();
    }

    // Screen's side of the same probe, a step to a call as the probe took a step to a Timer tick, so the focus moves
    // between steps. Screen.ActiveControl is the active form's control, and a form made active again gets its own back.
    [AvaloniaFact]
    public void Screen_follows_the_active_form_and_gets_its_control_back_when_the_other_hides()
    {
        using var run = Start(Form(TextAndButton));
        run.Call("Focus_Command1");
        run.Call("ScreenReport").Should().Equal("Form1", "Command1");
        run.Call("ShowOther").Should().Equal("loaded");
        run.Call("ScreenReport").Should().Equal("Form2", "Text1");
        run.Call("HideOther");
        run.Call("ScreenReport").Should().Equal("Form1", "Command1");
        run.Errors.Should().BeEmpty();
    }

    [AvaloniaFact]
    public void Screen_gets_a_forms_control_back_when_the_form_is_focused_again()
    {
        using var run = Start(Form(TextAndButton));
        run.Call("Focus_Command1");
        run.Call("ShowOther");
        run.Call("FocusMe");
        run.Call("ScreenReport").Should().Equal("Form1", "Command1");
        run.Errors.Should().BeEmpty();
    }

    [AvaloniaFact]
    public void Hiding_the_last_visible_form_keeps_Screens_active_control()
    {
        using var run = Start(Form(TextAndButton));
        run.Call("Focus_Command1");
        run.Call("HideMe");
        run.Call("ScreenReport").Should().Equal("Form1", "Command1");
        run.Errors.Should().BeEmpty();
    }

    // The selection among several shown forms is the rule #3920's run brief set: the most recently active form still shown.
    [AvaloniaFact]
    public void Hiding_the_active_form_returns_to_the_most_recently_active_shown_form()
    {
        using var run = Start(Form(TextAndButton), thirdForm: true);
        run.Call("ShowOther");
        run.Call("FocusMe");
        run.Call("Focus_Command1");
        run.Call("ShowThird");
        run.Call("ScreenReport").Should().Equal("Form3", "Text1");
        run.Call("HideThird");
        run.Call("ScreenReport").Should().Equal("Form1", "Command1");
        run.Call("HideOther");
        run.Call("ScreenReport").Should().Equal("Form1", "Command1");
        run.Errors.Should().BeEmpty();
    }
}
