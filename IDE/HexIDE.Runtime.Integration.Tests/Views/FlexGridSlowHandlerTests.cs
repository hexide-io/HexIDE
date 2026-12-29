using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;
using MessageBox = HexIDE.Runtime.Dialogs.MessageBox;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// The grid goes on only once the handler it raised is through (#9106). With a debugger a handler gives way before nearly every statement, and with a MsgBox it
/// stands there: LeaveCell then ran in the cell gone to, so what it saved landed there. Each step has to log the same with and without that.
/// </summary>
public class FlexGridSlowHandlerTests
{
    private const string Handlers = """
        Private Function At() As String
           At = Grid.Row & "," & Grid.Col & " to " & Grid.RowSel & "," & Grid.ColSel & " from " & Grid.TopRow & "," & Grid.LeftCol
        End Function
        Private Sub Grid_LeaveCell()
           Debug.Print "Leave " & At()
           Grid.Text = Grid.Text & "left"
        End Sub
        Private Sub Grid_EnterCell()
           Debug.Print "Enter " & At()
           Grid.Text = Grid.Text & "entered"
        End Sub
        Private Sub Grid_RowColChange()
           Debug.Print "Change " & At()
        End Sub
        Private Sub Grid_SelChange()
           Debug.Print "Sel " & At()
        End Sub
        Private Sub Grid_Scroll()
           Debug.Print "Scroll " & At()
        End Sub
        Private Sub Grid_MouseDown(Button As Integer, Shift As Integer, x As Single, y As Single)
           Debug.Print "Down " & At()
        End Sub
        Private Sub Grid_MouseUp(Button As Integer, Shift As Integer, x As Single, y As Single)
           Debug.Print "Up " & At()
        End Sub
        Private Sub Grid_Click()
           Debug.Print "Click " & At()
        End Sub
        """;

    private static string Form(string code, string handlers = Handlers) => $"""
        VERSION 5.00
        Object = "{"{5E9E78A0-531B-11CF-91F6-C2863C385E30}"}#1.0#0"; "MSFLXGRD.OCX"
        Begin VB.Form Form1
           ClientHeight    =   3600
           ClientWidth     =   6000
           ScaleHeight     =   3600
           ScaleWidth      =   6000
           Begin VB.CommandButton Command1
              Height          =   300
              Left            =   120
              TabIndex        =   1
              Top             =   3200
              Width           =   900
           End
           Begin MSFlexGridLib.MSFlexGrid Grid
              Height          =   2800
              Left            =   120
              TabIndex        =   0
              Top             =   120
              Width           =   4000
              _ExtentX        =   7056
              _ExtentY        =   4939
              _Version        =   393216
              Rows            =   40
              Cols            =   9
           End
        End
        Attribute VB_Name = "Form1"
        Private Sub Command1_Click()
           {code}
        End Sub
        {handlers}
        """;

    private sealed class Hand(VBFormRuntime window)
    {
        private readonly Pointer pointer = new(Pointer.GetNextFreeId(), PointerType.Mouse, true);
        internal VBMSFlexGrid Grid { get; } = window.GetVisualDescendants().OfType<VBMSFlexGrid>().Single(grid => VBProps.GetName(grid) == "Grid");

        private Point At(int row, int col) => Grid.TranslatePoint(new Point(col * 64 + 20, row * 16 + 8), window)!.Value;

        // Straight to the grid, so that nothing the program still has to do gets a turn between one and the next.
        internal void Press(int row, int col, KeyModifiers keys = KeyModifiers.None) => Grid.RaiseEvent(new PointerPressedEventArgs(Grid, pointer, window, At(row, col), 0,
            new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed), keys));

        internal void Drag(int row, int col) => Grid.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent, Grid, pointer, window, At(row, col), 0,
            new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.Other), KeyModifiers.None));

        internal void Release(int row, int col) => Grid.RaiseEvent(new PointerReleasedEventArgs(Grid, pointer, window, At(row, col), 0,
            new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased), KeyModifiers.None, MouseButton.Left));

        internal void Key(Key key, KeyModifiers keys = KeyModifiers.None) =>
            Grid.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = keys, Source = Grid });

        internal void Command() => window.GetVisualDescendants().OfType<VBCommandButton>().Single().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        internal ScrollBar Bar(int which) => Grid.GetVisualDescendants().OfType<ScrollBar>().ElementAt(which);
    }

    private static readonly Dictionary<string, Action<Hand>> Steps = new()
    {
        ["click"] = hand => { hand.Press(3, 3); hand.Release(3, 3); },
        ["two clicks"] = hand => { hand.Press(3, 3); hand.Release(3, 3); hand.Press(5, 2); hand.Release(5, 2); },
        ["heading"] = hand => { hand.Press(0, 2); hand.Release(0, 2); },
        ["shift and click"] = hand => { hand.Press(4, 3, KeyModifiers.Shift); hand.Release(4, 3); },
        ["drag"] = hand => { hand.Press(2, 2); hand.Drag(3, 3); hand.Drag(4, 3); hand.Release(4, 3); },
        ["two drags"] = hand => { hand.Press(2, 2); hand.Drag(4, 3); hand.Release(4, 3); hand.Press(5, 1); hand.Drag(7, 2); hand.Release(7, 2); },
        ["down"] = hand => hand.Key(Key.Down),
        ["two keys"] = hand => { hand.Key(Key.Down); hand.Key(Key.Right); },
        ["far"] = hand => hand.Key(Key.End, KeyModifiers.Control),
        ["shift and down"] = hand => hand.Key(Key.Down, KeyModifiers.Shift),
        ["click and key"] = hand => { hand.Press(3, 3); hand.Release(3, 3); hand.Key(Key.Down); },
        ["key and click"] = hand => { hand.Key(Key.Down); hand.Press(3, 3); hand.Release(3, 3); },
        ["bar"] = hand => hand.Bar(0).Value = 12,
        ["other bar"] = hand => hand.Bar(1).Value = 3,
        ["code"] = hand => hand.Command(),
    };

    private static (List<string> Log, string Cells) Did(string step, bool sliced, string code = "")
    {
        var cells = "";
        var log = ComboBoxSelectionTests.Run(Form(code), (window, printed) =>
        {
            printed.Clear();
            var hand = new Hand(window);
            Steps[step](hand);
            for (var i = 0; i < 40; i++) Dispatcher.UIThread.RunJobs();
            cells = string.Join(' ', from r in Enumerable.Range(0, 40) from c in Enumerable.Range(0, 9)
                                     let text = hand.Grid.Model.GetText(r, c) where text != "" select $"{r},{c}={text}");
        }, sliced);
        return (log, cells);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void What_LeaveCell_saves_goes_into_the_cell_that_was_left(bool sliced)
    {
        var (log, cells) = Did("click", sliced);
        // The order of a real click (measured, #9035).
        log.Should().Equal("Leave 1,1 to 1,1 from 1,1", "Enter 3,3 to 3,3 from 1,1", "Change 3,3 to 3,3 from 1,1", "Down 3,3 to 3,3 from 1,1",
            "Sel 3,3 to 3,3 from 1,1", "Up 3,3 to 3,3 from 1,1", "Click 3,3 to 3,3 from 1,1");
        cells.Should().Be("1,1=left 3,3=entered");
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void So_it_does_with_a_key(bool sliced)
    {
        var (log, cells) = Did("down", sliced);
        // The order of a real key (measured, #1099).
        log.Should().Equal("Leave 1,1 to 1,1 from 1,1", "Sel 2,1 to 2,1 from 1,1", "Enter 2,1 to 2,1 from 1,1", "Change 2,1 to 2,1 from 1,1");
        cells.Should().Be("1,1=left 2,1=entered");
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void So_it_does_with_Row_and_Col_in_code(bool sliced)
    {
        var (log, cells) = Did("code", sliced, "Grid.Row = 4: Debug.Print \"then \" & At(): Grid.Col = 2: Debug.Print \"last \" & At()");
        log.Should().Equal("Leave 1,1 to 1,1 from 1,1", "Enter 4,1 to 4,1 from 1,1", "Change 4,1 to 4,1 from 1,1", "then 4,1 to 4,1 from 1,1",
            "Leave 4,1 to 4,1 from 1,1", "Enter 4,2 to 4,2 from 1,1", "Change 4,2 to 4,2 from 1,1", "last 4,2 to 4,2 from 1,1");
        cells.Should().Be("1,1=left 4,1=enteredleft 4,2=entered");
    }

    public static TheoryData<string, string> Each => new(
        Steps.Keys.Where(step => step != "code").Select(step => (step, ""))
            .Concat(new[]
            {
                "Grid.Row = 4: Grid.Col = 3",
                "Grid.TopRow = 9: Debug.Print \"then \" & At(): Grid.LeftCol = 3: Debug.Print \"last \" & At()",
                "Grid.Row = 30: Debug.Print Grid.CellTop: Debug.Print \"last \" & At()",
                "Grid.Row = 30: Grid.Col = 8: Debug.Print Grid.CellLeft & \" \" & Grid.CellTop & \" \" & Grid.CellWidth: Debug.Print \"last \" & At()",
                "With Grid: .Row = 5: .Col = 2: .RowSel = 7: .ColSel = 4: End With: Debug.Print \"last \" & At()",
                "On Error Resume Next: Grid.Row = 99: Debug.Print Err.Number: Err.Clear: Grid.TopRow = 99: Debug.Print Err.Number & \" \" & At()",
                "Dim o As Object: Set o = Grid: o.Row = 6: Debug.Print o.CellTop: Debug.Print \"last \" & At()",
            }.Select(code => ("code", code))));

    [AvaloniaTheory]
    [MemberData(nameof(Each))]
    public void A_handler_that_gives_way_changes_nothing(string step, string code)
    {
        var atOnce = Did(step, sliced: false, code);
        atOnce.Log.Should().NotBeEmpty();
        var sliced = Did(step, sliced: true, code);
        sliced.Log.Should().Equal(atOnce.Log);
        sliced.Cells.Should().Be(atOnce.Cells);
    }

    // While a handler is busy the drag goes on, in one step, and a scroll bar's thumb stays where it's pulled.
    [AvaloniaFact]
    public void What_the_user_does_meanwhile_does_not_pile_up()
    {
        const string handlers = """
            Private Sub Grid_LeaveCell()
               Debug.Print "Leave"
            End Sub
            Private Sub Grid_Scroll()
               Debug.Print "Scroll " & Grid.TopRow
            End Sub
            """;
        var log = ComboBoxSelectionTests.Run(Form("", handlers), (window, printed) =>
        {
            var hand = new Hand(window);
            hand.Press(2, 2);
            printed.Should().BeEmpty("the handler has given way before its first statement");
            var events = ((IModuleExecutionRoot)window.Context).Events!;
            var before = events.WaitingCount;
            for (var i = 0; i < 30; i++) hand.Drag(3 + i % 5, 3);
            hand.Drag(6, 2);
            (events.WaitingCount - before).Should().Be(1, "one step of the drag waits, whatever the number of moves");
            hand.Bar(0).Value = 12;
            hand.Grid.Model.TopRow.Should().Be(12);
            hand.Bar(0).Value.Should().Be(12);
            for (var i = 0; i < 40; i++) Dispatcher.UIThread.RunJobs();
            hand.Grid.Model.Selected.Should().Be((2, 2, 6, 2));
        }, sliced: true);
        log.Should().Equal("Leave", "Scroll 12");
    }

    private static string Grids(string code, string handlers) => Form(code, handlers).Replace("   Begin VB.CommandButton Command1", """
           Begin MSFlexGridLib.MSFlexGrid Other
              Height          =   1000
              Left            =   4300
              TabIndex        =   2
              Top             =   120
              Width           =   1500
              _ExtentX        =   2646
              _ExtentY        =   1764
              _Version        =   393216
              Rows            =   6
           End
           Begin VB.CommandButton Command1
        """);

    private const string Alive = "Debug.Print \"alive \" & Grid.Row & \",\" & Grid.Col & \" \" & Other.Row";

    // Each could be a wait that never ends: the program has to answer afterwards, and it's the same with a handler that gives way.
    [AvaloniaTheory]
    [InlineData("back to the old row", "Grid.Row = Grid.Row", "alive 3,3 1")]
    [InlineData("to another row", "If Not Busy Then Busy = True: Grid.Row = 5: Busy = False", "alive 3,3 1")]
    [InlineData("rows away", "Grid.Rows = 2", "alive 1,3 1")]
    [InlineData("all away", "Grid.Rows = 0", "alive 0,3 1")]
    [InlineData("an error", "On Error Resume Next: Grid.Row = 99: Grid.Text = Err.Number", "alive 3,3 1")]
    [InlineData("the other grid", "Other.Row = 3", "alive 3,3 3")]
    [InlineData("a loop", "For i = 1 To 30: DoEvents: Next", "alive 3,3 1")]
    public void The_program_goes_on_whatever_LeaveCell_does(string what, string does, string says)
    {
        foreach (var step in new[] { "click", "code" })
            foreach (var sliced in new[] { false, true })
            {
                var log = ComboBoxSelectionTests.Run(Grids("Grid.Row = 3: Grid.Col = 3: " + Alive, $"""
                    Dim Busy As Boolean
                    Private Sub Grid_LeaveCell()
                       Dim i
                       {does}
                    End Sub
                    Private Sub Other_LeaveCell()
                       If Not Busy Then Busy = True: Grid.Row = 4: Busy = False
                    End Sub
                    Private Sub Form_Click()
                       {Alive}
                    End Sub
                    """), (window, printed) =>
                {
                    var hand = new Hand(window);
                    Steps[step](hand);
                    for (var i = 0; i < 60; i++) Dispatcher.UIThread.RunJobs();
                    if (step != "code") ((IModuleExecutionRoot)window.Context).ExecuteSub("Form_Click");
                    for (var i = 0; i < 60; i++) Dispatcher.UIThread.RunJobs();
                    window.Context.Events.IsIdle.Should().BeTrue();
                }, sliced);
                log.Should().Equal([says], $"{what}, {step}, {(sliced ? "sliced" : "at once")}");
            }
    }

    // As somebody does who can't wait. VB6 takes them at DoEvents, one inside the other, and the first click is through last.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Clicks_and_keys_in_a_loop_of_LeaveCell_come_to_an_end(bool sliced)
    {
        Hand? hand = null;
        void Impatient(string line)
        {
            if (line == "now")
                Dispatcher.UIThread.Post(() =>
                {
                    hand!.Press(3, 3);
                    hand.Release(3, 3);
                    hand.Key(Key.Down);
                }, DispatcherPriority.Input);
        }
        VBDebugConsole.Output += Impatient;
        try
        {
            var log = ComboBoxSelectionTests.Run(Grids("", """
                Dim n As Long
                Private Sub Grid_LeaveCell()
                   Dim i, first
                   first = n = 0
                   n = n + 1
                   If first Then
                      Debug.Print "now"
                      For i = 1 To 200
                         DoEvents
                      Next
                   End If
                   Debug.Print "Left " & Grid.Row & "," & Grid.Col
                End Sub
                Private Sub Grid_EnterCell()
                   Debug.Print "At " & Grid.Row & "," & Grid.Col
                End Sub
                """), (window, printed) =>
            {
                hand = new Hand(window);
                hand.Press(2, 2);
                hand.Release(2, 2);
                for (var i = 0; i < 60; i++) Dispatcher.UIThread.RunJobs();
                window.Context.Events.IsIdle.Should().BeTrue();
            }, sliced);
            log.Should().Equal("now", "Left 1,1", "At 3,3", "Left 3,3", "At 4,3", "Left 4,3", "At 2,2");
        }
        finally { VBDebugConsole.Output -= Impatient; }
    }

    [AvaloniaTheory]
    [InlineData("Unload Me", "click")]
    [InlineData("Unload Me", "down")]
    [InlineData("Unload Me", "far")]
    [InlineData("Unload Me", "code")]
    [InlineData("End", "click")]
    [InlineData("End", "down")]
    [InlineData("End", "code")]
    public void LeaveCell_may_end_the_program(string does, string step)
    {
        foreach (var sliced in new[] { false, true })
        {
            var log = ComboBoxSelectionTests.Run(Grids("Grid.Row = 3: Debug.Print \"then\"", $"""
                Private Sub Grid_LeaveCell()
                   Debug.Print "Leave"
                   {does}
                End Sub
                Private Sub Grid_EnterCell()
                   Debug.Print "Enter"
                End Sub
                """), (window, printed) =>
            {
                var hand = new Hand(window);
                Steps[step](hand);
                for (var i = 0; i < 60; i++) Dispatcher.UIThread.RunJobs();
                (window.Context.Events.IsIdle || window.Context.Events.IsClosed).Should().BeTrue();
            }, sliced);
            log.Should().Equal(does == "Unload Me" && step == "code" ? ["Leave", "then"] : ["Leave"], sliced ? "sliced" : "at once");
        }
    }

    // The usual check of what was typed: the message, and the wrong value goes away again.
    [AvaloniaTheory]
    [InlineData("click", false, "3,3")]
    [InlineData("click", true, "3,3")]
    [InlineData("down", false, "2,1")]
    [InlineData("down", true, "2,1")]
    [InlineData("code", false, "4,1")]
    public void After_a_MsgBox_LeaveCell_is_still_in_its_cell(string step, bool sliced, string end)
    {
        const string handlers = """
            Private Sub Grid_LeaveCell()
               Grid.Text = "x"
               MsgBox "Only numbers here"
               Grid.Text = "0"
               Debug.Print "Leave " & Grid.Row & "," & Grid.Col
            End Sub
            Private Sub Grid_EnterCell()
               Debug.Print "Enter " & Grid.Row & "," & Grid.Col & " " & Grid.TextMatrix(1, 1)
            End Sub
            """;
        var boxes = new List<Window>();
        using var watch = Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) => { if (window.Content is MessageBox) boxes.Add(window); });
        var log = ComboBoxSelectionTests.Run(Form("Grid.Row = 4: Debug.Print \"then\"", handlers), (window, printed) =>
        {
            var hand = new Hand(window);
            Steps[step](hand);
            for (var i = 0; i < 40; i++) Dispatcher.UIThread.RunJobs();
            boxes.Should().ContainSingle();
            hand.Grid.Model.Selected.Should().Be((1, 1, 1, 1), "the grid waits for the answer");
            printed.Should().BeEmpty();
            ((Control)boxes[0].Content!).GetVisualDescendants().OfType<Button>().First().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for (var i = 0; i < 40; i++) Dispatcher.UIThread.RunJobs();
            hand.Grid.Model.GetText(1, 1).Should().Be("0");
        }, sliced);
        log.Take(2).Should().Equal("Leave 1,1", $"Enter {end} 0");
    }
}
