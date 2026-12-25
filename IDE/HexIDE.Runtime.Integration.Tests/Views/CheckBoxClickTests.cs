using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// A CheckBox's Click that changes its own box, by code and by a person's click, and the Values a form loads with (#8237). Each expected line is what VB6 SP6
/// logged on 2026-12-23, native and p-code alike, with real clicks: "in" and "out" are the handler's start and end, with the round it is and the box's Value
/// (docs/vb6-fidelity-oracle/a-form-based-games-runtime-surface.md).
/// </summary>
public class CheckBoxClickTests
{
    // What Check1's handler does, by mode: 1 sets 0 when it reads 1, 2 flips it every time, 3 sets what it has, 4 sets 1 when it reads 0, 5 sets Check2, whose
    // handler sets Check1, and 6 sets 2. It stops after twelve rounds, as VB6's did.
    [AvaloniaTheory]
    [InlineData(1, 0, false, "in 1, Value 1; in 2, Value 0; out, was 0, Value 0; out, was 1, Value 0")]
    [InlineData(2, 0, false, "in 1, Value 1; in 2, Value 0; in 3, Value 1; in 4, Value 0; in 5, Value 1; in 6, Value 0; in 7, Value 1; in 8, Value 0; in 9, Value 1; in 10, Value 0; in 11, Value 1; in 12, Value 0; out, was 0, Value 0; out, was 1, Value 0; out, was 0, Value 0; out, was 1, Value 0; out, was 0, Value 0; out, was 1, Value 0; out, was 0, Value 0; out, was 1, Value 0; out, was 0, Value 0; out, was 1, Value 0; out, was 0, Value 0; out, was 1, Value 0")]
    [InlineData(3, 0, false, "in 1, Value 1; out, was 1, Value 1")]
    [InlineData(4, 1, false, "in 1, Value 0; in 2, Value 1; out, was 1, Value 1; out, was 0, Value 1")]
    [InlineData(5, 0, false, "in 1, Value 1; Check2 in 2, Value 1; Check2 out, Value 1; out, was 1, Value 1")]
    [InlineData(6, 0, false, "in 1, Value 1; in 2, Value 2; out, was 2, Value 2; out, was 1, Value 2")]
    [InlineData(1, 0, true, "in 1, Value 1; in 2, Value 0; out, was 0, Value 0; out, was 1, Value 0")]
    [InlineData(2, 0, true, "in 1, Value 1; in 2, Value 0; in 3, Value 1; in 4, Value 0; in 5, Value 1; in 6, Value 0; in 7, Value 1; in 8, Value 0; in 9, Value 1; in 10, Value 0; in 11, Value 1; in 12, Value 0; out, was 0, Value 0; out, was 1, Value 0; out, was 0, Value 0; out, was 1, Value 0; out, was 0, Value 0; out, was 1, Value 0; out, was 0, Value 0; out, was 1, Value 0; out, was 0, Value 0; out, was 1, Value 0; out, was 0, Value 0; out, was 1, Value 0")]
    [InlineData(4, 1, true, "in 1, Value 0; in 2, Value 1; out, was 1, Value 1; out, was 0, Value 1")]
    [InlineData(6, 0, true, "in 1, Value 1; in 2, Value 2; out, was 2, Value 2; out, was 1, Value 2")]
    public void A_Click_that_changes_its_own_box_runs_again_inside_itself(int mode, int from, bool byAPerson, string expected)
    {
        using var run = new Run();
        run.Call($"Start{from}");
        run.Call($"Mode{mode}");
        run.Printed.Clear();
        if (byAPerson)
            run.Click("Check1");
        else
            run.Call($"Set{1 - from}");
        string.Join("; ", run.Printed).Should().Be(expected);
        run.Errors.Should().BeEmpty();
    }

    // One that always flips it runs out of stack, as any Sub that never stops calling itself does. The program stops there, and HexIDE doesn't.
    [AvaloniaFact]
    public void A_Click_that_flips_its_box_for_ever_ends_in_error_28()
    {
        using var run = new Run();
        run.Call("Start0");
        run.Call("Mode7");
        run.Call("Set1");
        run.Errors.Should().ContainSingle().Which.Should().BeOfType<VBRunTimeException>().Which.Error.Should().Be(VBStandardError.OutOfStackSpace);
    }

    [AvaloniaTheory]
    [InlineData("Check1", "in 1, Value 1; out, was 1, Value 1|in 2, Value 0; out, was 0, Value 0|in 3, Value 1; out, was 1, Value 1")]
    [InlineData("Check4", "Check4 Click, Value 0|Check4 Click, Value 1|Check4 Click, Value 0")]
    public void A_persons_click_raises_one_Click(string name, string expected)
    {
        using var run = new Run();
        var got = new List<string>();
        for (var i = 0; i < 3; i++)
        {
            run.Printed.Clear();
            run.Click(name);
            got.Add(string.Join("; ", run.Printed));
        }
        string.Join("|", got).Should().Be(expected);
        run.Errors.Should().BeEmpty();
    }

    // Check3 is saved with 1, Check4 with 2, and Form_Load sets Check5, saved with 1, to 0.
    [AvaloniaFact]
    public void A_Value_saved_in_the_form_raises_no_Click_and_one_that_Form_Load_changes_does()
    {
        using var run = new Run();
        run.Printed.Should().Equal("Form Load", "Check5 Click, Value 0", "Form Load, after Check5.Value = 0");
        run.Errors.Should().BeEmpty();
    }

    private sealed class Run : IDisposable
    {
        private readonly CancellationTokenSource cancel = new();
        private readonly VBFormRuntime window;
        public readonly List<string> Printed = [];
        public readonly List<Exception> Errors = [];

        public Run()
        {
            VBDebugConsole.Output += Printed.Add;
            VBWindowContext.Faulted += Faulted;
            VBWindowContext.RunTimeError += Faulted;
            VBWindowContext.CompileError += Faulted;
            var project = new ProjectDefinition(VBProjectType.EXE, "P");
            var form = new FormDeserializer().Deserialize(project, Form.ReplaceLineEndings("\r\n"), new Sink())!;
            project.AddForm(form);
            _ = VBLoader.RunForm(form, cancel.Token, out window);
            Pump();
        }

        public void Call(string sub)
        {
            window.Context.ExecuteSub(sub);
            Pump();
        }

        public void Click(string name)
        {
            var box = window.GetVisualDescendants().OfType<Control>().Single(c => VBProps.GetName(c) == name);
            var at = box.TranslatePoint(new Point(10, 8), window)!.Value;
            window.MouseDown(at, MouseButton.Left);
            Pump();
            window.MouseUp(at, MouseButton.Left);
            Pump();
        }

        private static void Pump()
        {
            for (var i = 0; i < 6; i++)
                Dispatcher.UIThread.RunJobs();
        }

        private void Faulted(VBWindowContext context, Exception e) => Errors.Add(e);

        public void Dispose()
        {
            cancel.Cancel();
            Pump();
            VBDebugConsole.Output -= Printed.Add;
            VBWindowContext.Faulted -= Faulted;
            VBWindowContext.RunTimeError -= Faulted;
            VBWindowContext.CompileError -= Faulted;
        }
    }

    private sealed class Sink : IDeserializeErrorSink
    {
        public void LogError(string error) { }
    }

    private const string Form = """
        VERSION 5.00
        Begin VB.Form Form1
           ClientHeight    =   3600
           ClientWidth     =   4800
        Begin VB.CheckBox Check1
              Height          =   300
              Left            =   120
              TabIndex        =   0
              Top             =   120
              Width           =   1800
           End
           Begin VB.CheckBox Check2
              Height          =   300
              Left            =   120
              TabIndex        =   1
              Top             =   600
              Width           =   1800
           End
           Begin VB.CheckBox Check3
              Height          =   300
              Left            =   120
              TabIndex        =   2
              Top             =   1080
              Value           =   1
              Width           =   1800
           End
           Begin VB.CheckBox Check4
              Height          =   300
              Left            =   120
              TabIndex        =   3
              Top             =   1560
              Value           =   2
              Width           =   1800
           End
           Begin VB.CheckBox Check5
              Height          =   300
              Left            =   120
              TabIndex        =   4
              Top             =   2040
              Value           =   1
              Width           =   1800
           End
        End
        Attribute VB_Name = "Form1"
        Private Mode As Integer
        Private Rounds As Integer
        Private Sub Check1_Click()
            Dim v As Integer
            v = Check1.Value
            If Mode = 7 Then Check1.Value = 1 - v: Exit Sub
            Rounds = Rounds + 1
            Debug.Print "in " & Rounds & ", Value " & v
            If Rounds < 12 Then
                Select Case Mode
                    Case 1: If v = 1 Then Check1.Value = 0
                    Case 2: Check1.Value = 1 - v
                    Case 3: Check1.Value = v
                    Case 4: If v = 0 Then Check1.Value = 1
                    Case 5: Check2.Value = v
                    Case 6: Check1.Value = 2
                End Select
            End If
            Debug.Print "out, was " & v & ", Value " & Check1.Value
        End Sub
        Private Sub Check2_Click()
            Rounds = Rounds + 1
            Debug.Print "Check2 in " & Rounds & ", Value " & Check2.Value
            If Rounds < 12 And Mode = 5 Then Check1.Value = Check2.Value
            Debug.Print "Check2 out, Value " & Check2.Value
        End Sub
        Private Sub Check3_Click()
            Debug.Print "Check3 Click, Value " & Check3.Value
        End Sub
        Private Sub Check4_Click()
            Debug.Print "Check4 Click, Value " & Check4.Value
        End Sub
        Private Sub Check5_Click()
            Debug.Print "Check5 Click, Value " & Check5.Value
        End Sub
        Private Sub Form_Load()
            Debug.Print "Form Load"
            Check5.Value = 0
            Debug.Print "Form Load, after Check5.Value = 0"
        End Sub
        Public Sub Start0()
            Mode = 0
            Check1.Value = 0
            Check2.Value = 0
            Rounds = 0
        End Sub
        Public Sub Start1()
            Mode = 0
            Check1.Value = 1
            Check2.Value = 1
            Rounds = 0
        End Sub
        Public Sub Set0()
            Check1.Value = 0
        End Sub
        Public Sub Set1()
            Check1.Value = 1
        End Sub
        Public Sub Mode1()
            Mode = 1
        End Sub
        Public Sub Mode2()
            Mode = 2
        End Sub
        Public Sub Mode3()
            Mode = 3
        End Sub
        Public Sub Mode4()
            Mode = 4
        End Sub
        Public Sub Mode5()
            Mode = 5
        End Sub
        Public Sub Mode7()
            Mode = 7
        End Sub
        Public Sub Mode6()
            Mode = 6
        End Sub
        """;
}
