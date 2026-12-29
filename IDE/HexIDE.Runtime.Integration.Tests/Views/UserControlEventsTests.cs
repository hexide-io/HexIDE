using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;
using static HexIDE.Runtime.Integration.Tests.Views.UserControlKeyTests;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>The controls inside a UserControl raise their events as those on a form do (#9128).</summary>
public class UserControlEventsTests
{
    /// <summary>
    /// A control finds the form or the UserControl that runs its handlers as an <see cref="IModuleExecutionRoot"/>, whose members have a fallback. A root that forgets one takes
    /// that without a word: no rule for a Timer, an ignored Cancel, or a refusal.
    /// </summary>
    [Theory]
    [InlineData(typeof(VBFormRuntime))]
    [InlineData(typeof(MdiChildFrame))]
    [InlineData(typeof(HostedFormRoot))]
    [InlineData(typeof(VBUserControl))]
    public void Every_kind_of_event_has_a_way_of_its_own(Type root)
    {
        var map = root.GetInterfaceMap(typeof(IModuleExecutionRoot));
        map.InterfaceMethods.Zip(map.TargetMethods).Where(pair => pair.Second is null || pair.Second.DeclaringType == typeof(IModuleExecutionRoot))
            .Select(pair => pair.First.Name).Should().Equal(root == typeof(VBUserControl) ? ["UnloadAsync"] : []);
    }

    private static async Task<string[]> Go(string controls, string code, int seconds = 10)
    {
        using var run = new Run(controls, controlCode: code);
        await run.Code("uc1.Go");
        var until = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < until && run.Faults.Count == 0 && !run.Lib.Printed.Any(line => Equals(line.Value, "end")))
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }
        run.Faults.Should().BeEmpty();
        run.CompileErrors.Should().BeEmpty();
        run.RunTimeErrors.Should().BeEmpty();
        run.Named("uc1").GetVisualDescendants().OfType<TextBox>().Should().BeEmpty("no label is being edited");
        return run.Lib.Printed.Select(line => line.Value!.ToString()!).ToArray();
    }

    // Ticks are due all the time while the handler waits in DoEvents. VB6 drops them (measured on a form, #766).
    [AvaloniaFact]
    public async Task A_Timer_does_not_run_its_handler_inside_itself() =>
        (await Go("Begin VB.Timer Timer1\nEnabled = 0\nInterval = 1\nEnd", """
            Dim Depth As Integer, Runs As Integer
            Public Sub Go()
                Timer1.Enabled = True
            End Sub
            Private Sub Timer1_Timer()
                Dim t As Single
                Depth = Depth + 1: Debug.Print "depth " & Depth
                If Depth > 3 Then Timer1.Enabled = False: Exit Sub
                t = Timer
                Do While Timer - t < 0.1: DoEvents: Loop
                Depth = Depth - 1: Runs = Runs + 1
                If Runs = 3 Then Timer1.Enabled = False: Debug.Print "end"
            End Sub
            """)).Should().Equal("depth 1", "depth 1", "depth 1", "end");

    [AvaloniaFact]
    public async Task A_TreeViews_BeforeLabelEdit_can_cancel() =>
        (await Go("Begin MSComctlLib.TreeView Tree1\nHeight = 1200\nWidth = 1200\nEnd", """
            Public Sub Go()
                Tree1.Nodes.Add , , "a", "apple"
                Set Tree1.SelectedItem = Tree1.Nodes(1)
                Tree1.StartLabelEdit
                Debug.Print "end"
            End Sub
            Private Sub Tree1_BeforeLabelEdit(Cancel As Integer)
                Debug.Print "before"
                Cancel = True
            End Sub
            """)).Should().Equal("before", "end");

    [AvaloniaFact]
    public async Task A_ListViews_BeforeLabelEdit_can_cancel() =>
        (await Go("Begin MSComctlLib.ListView List1\nHeight = 1200\nWidth = 1200\nEnd", """
            Public Sub Go()
                List1.ListItems.Add , "a", "apple"
                Set List1.SelectedItem = List1.ListItems(1)
                List1.StartLabelEdit
                Debug.Print "end"
            End Sub
            Private Sub List1_BeforeLabelEdit(Cancel As Integer)
                Debug.Print "before"
                Cancel = True
            End Sub
            """)).Should().Equal("before", "end");

    [AvaloniaFact]
    public async Task An_MSFlexGrids_Compare_sorts() =>
        (await Go("Begin MSFlexGridLib.MSFlexGrid Grid1\nHeight = 1200\nWidth = 1200\nEnd", """
            Public Sub Go()
                Grid1.Rows = 4
                Grid1.TextMatrix(1, 1) = "1": Grid1.TextMatrix(2, 1) = "3": Grid1.TextMatrix(3, 1) = "2"
                Grid1.Col = 1: Grid1.Row = 1
                Grid1.Sort = 9
                Debug.Print Grid1.TextMatrix(1, 1) & Grid1.TextMatrix(2, 1) & Grid1.TextMatrix(3, 1)
                Debug.Print "end"
            End Sub
            Private Sub Grid1_Compare(ByVal Row1 As Long, ByVal Row2 As Long, Cmp As Integer)
                Cmp = Sgn(Val(Grid1.TextMatrix(Row2, 1)) - Val(Grid1.TextMatrix(Row1, 1)))
            End Sub
            """)).Should().Equal("321", "end");

    // Which way back a handler's own value takes: the one a MonthView's SelChange uses.
    [AvaloniaFact]
    public void What_a_handler_puts_into_a_ByRef_argument_comes_back()
    {
        using var run = new Run("", controlCode: "Private Sub Thing_Asks(Cancel As Boolean)\n    Cancel = True\nEnd Sub\n");
        object? back = null;
        ((IModuleExecutionRoot)run.Named("uc1")).ExecuteEventByRef("Thing_Asks", [new Vb6Value(false)], 0, value => back = value.Value);
        Dispatcher.UIThread.RunJobs();
        back.Should().Be(true);
    }
}
