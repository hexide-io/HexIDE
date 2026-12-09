using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;

namespace HexIDE.Runtime.Integration.Tests.Views;

// VB6 SP6 native and p-code, measured in #6584 and recorded in oracle PR #6627.
public partial class UserControlKeyTests
{
    private const string InnerCode = UserControlEventCode + """
        Public Shade As Long

        Private Sub UserControl_Initialize()
            FireNow 101
        End Sub
        Private Sub UserControl_ReadProperties(PropBag As PropertyBag)
            Shade = PropBag.ReadProperty("Shade", 0)
            FireNow 103
        End Sub
        Private Sub UserControl_Resize()
            FireNow 105
        End Sub
        Private Sub UserControl_Show()
            FireNow 104
        End Sub
        Private Sub UserControl_Hide()
            Debug.Print "IN Hide"
        End Sub
        Private Sub UserControl_Terminate()
            Debug.Print "IN Terminate"
        End Sub
        """;

    private const string OuterCode = """
        Private Sub Inner1_Changed(ByVal n As Long)
            Debug.Print "Inner1_Changed " & n
        End Sub
        Private Sub ina_Changed(Index As Integer, ByVal n As Long)
            Debug.Print "ina_Changed " & Index & " " & n
        End Sub
        Private Sub UserControl_Initialize()
            Debug.Print "OUT Initialize"
        End Sub
        Private Sub UserControl_ReadProperties(PropBag As PropertyBag)
            Debug.Print "OUT ReadProperties"
            Inner1.FireNow 31
        End Sub
        Private Sub UserControl_Resize()
            Debug.Print "OUT Resize"
        End Sub
        Private Sub UserControl_Show()
            Debug.Print "OUT Show"
            Inner1.FireNow 32
        End Sub
        Private Sub UserControl_Terminate()
            Debug.Print "OUT Terminate"
        End Sub

        """;

    private static Run RunNested(string outerMethods = "", bool outerArray = false) =>
        new(Block("P.Inner", "Inner1", 0, extra: "Shade = 4") + Block("P.Inner", "ina", 1, extra: "Index = 0\nShade = 7"),
            controlName: "Outer", innerCode: InnerCode, controlCode: OuterCode + outerMethods,
            blocks: Block("P.Outer", "uc1", 0, extra: outerArray ? "Index = 0" : ""),
            activate: true, formCode: """
                Private Sub Form_Initialize()
                    Debug.Print "FORM Initialize"
                End Sub
                Private Sub Form_Load()
                    Debug.Print "FORM Load"
                End Sub
                Private Sub Form_Activate()
                    Debug.Print "FORM Activate"
                End Sub
                """);

    [AvaloniaFact]
    public void Nested_UserControls_start_before_outer_ReadProperties_and_show_before_outer_Show()
    {
        using var run = RunNested();

        run.Lib.Printed.Select(v => v.Value).Should().Equal(
            "FORM Initialize", "OUT Initialize",
            "before101", "after101", "before103", "after103", "before105", "after105",
            "before101", "after101", "before103", "after103", "before105", "after105",
            "OUT ReadProperties", "before31", "Inner1_Changed 31", "after31", "OUT Resize", "FORM Load",
            "before104", "Inner1_Changed 104", "after104",
            "before104", "ina_Changed 0 104", "after104",
            "OUT Show", "before32", "Inner1_Changed 32", "after32", "FORM Activate");
    }

    [AvaloniaFact]
    public async Task Outer_methods_read_the_inner_saved_property_and_receive_events_synchronously()
    {
        using var run = RunNested("""
            Public Sub Probe()
                Debug.Print "OUT Poke Shade=" & Inner1.Shade
                Inner1.FireNow 33
                ina(0).FireNow 34
            End Sub
            """);
        run.Lib.Printed.Clear();

        await run.Code("uc1.Probe");

        run.Lib.Printed.Select(v => v.Value).Should().Equal(
            "OUT Poke Shade=4", "before33", "Inner1_Changed 33", "after33",
            "before34", "ina_Changed 0 34", "after34");
    }

    [AvaloniaFact]
    public async Task Nested_array_elements_only_deliver_raises_after_Load()
    {
        using var run = RunNested("""
            Public Sub Probe()
                Load ina(1)
                Debug.Print "Load returned"
                ina(1).FireNow 35
            End Sub
            """);
        run.Lib.Printed.Clear();

        await run.Code("uc1.Probe");

        var printed = run.Lib.Printed.Select(v => v.Value).ToArray();
        printed.Take(6).Should().BeEquivalentTo(["before101", "after101", "before103", "after103", "before105", "after105"]);
        printed.Skip(6).Should().Equal("Load returned", "before35", "ina_Changed 1 35", "after35");
    }

    [AvaloniaFact]
    public async Task Changing_inner_Width_raises_Resize_inside_the_assignment()
    {
        using var run = RunNested("""
            Public Sub Probe()
                Debug.Print "before width"
                Inner1.Width = 2400
                Debug.Print "after width"
            End Sub
            """);
        run.Lib.Printed.Clear();

        await run.Code("uc1.Probe");

        run.Lib.Printed.Select(v => v.Value).Should().Equal(
            "before width", "before105", "Inner1_Changed 105", "after105", "after width");
    }

    [AvaloniaFact]
    public async Task Outer_Terminate_precedes_all_inner_Terminates_on_form_unload()
    {
        using var run = RunNested("""
            Public Sub Probe()
                Load ina(1)
            End Sub
            """);
        await run.Code("uc1.Probe");
        run.Lib.Printed.Clear();

        await run.Code("Unload Form1");
        Dispatcher.UIThread.RunJobs();

        run.Lib.Printed.Select(v => v.Value).Should().Equal("OUT Terminate", "IN Terminate", "IN Terminate", "IN Terminate");
    }

    [AvaloniaFact]
    public async Task Load_refuses_an_array_element_that_contains_project_UserControls()
    {
        using var run = RunNested(outerArray: true);
        run.Lib.Printed.Clear();

        var load = () => run.Code("Load uc1(1)");
        await load.Should().ThrowAsync<NotImplementedException>().WithMessage("*#6584*");
        await run.Code("Debug.Print uc1.Count");

        run.Lib.Printed.Select(v => v.Value).Should().Equal(1);
    }
}
