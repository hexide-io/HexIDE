using System.Linq;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Integration.Tests.Views;

// #6556, measured on VB6 SP6 native and p-code in https://github.com/hexide-io/HexIDE/pull/6559.
public partial class UserControlKeyTests
{
    private const string UserControlEventCode = """
        Public Event Changed(ByVal n As Long)
        Public Sub FireNow(ByVal n As Long)
            Debug.Print "before" & n
            RaiseEvent Changed(n)
            Debug.Print "after" & n
        End Sub

        """;

    private const string LoadingUserControlEvents = """
        Private Sub UserControl_Initialize()
            FireNow 101
        End Sub
        Private Sub UserControl_ReadProperties(PropBag As PropertyBag)
            FireNow 103
        End Sub
        Private Sub UserControl_Resize()
            FireNow 105
        End Sub
        """;

    private const string SingleUserControlHandler = """
        Private Sub uc1_Changed(ByVal n As Long)
            Debug.Print "uc1_Changed " & n
        End Sub

        """;

    private const string UserControlArrayHandler = """
        Private Sub uca_Changed(Index As Integer, ByVal n As Long)
            Debug.Print "uca_Changed " & Index & " " & n
        End Sub

        """;

    [AvaloniaFact]
    public void Raises_in_Initialize_ReadProperties_and_Resize_during_form_load_are_lost()
    {
        using var run = new Run("", formCode: SingleUserControlHandler, controlCode: UserControlEventCode + LoadingUserControlEvents);

        run.Lib.Printed.Select(v => v.Value).Should().Equal("before101", "after101", "before103", "after103", "before105", "after105");
    }

    [AvaloniaFact]
    public void Raises_in_Show_reach_the_forms_handlers_before_Activate()
    {
        using var run = new Run("", activate: true,
            blocks: Block("P.Dial", "uc1", 1) + Block("P.Dial", "uc2", 2)
                + ArrayBlock.Replace("uc1", "uca") + Block("P.Dial", "uca", 4, extra: "Index = 1"),
            formCode: SingleUserControlHandler + UserControlArrayHandler + """
                Private Sub uc2_Changed(ByVal n As Long)
                    Debug.Print "uc2_Changed " & n
                End Sub
                Private Sub Form_Load()
                    Debug.Print "load"
                End Sub
                Private Sub Form_Activate()
                    Debug.Print "activate"
                End Sub
                """,
            controlCode: UserControlEventCode + """
                Private Sub UserControl_Show()
                    FireNow 104
                End Sub
                """);

        run.Lib.Printed.Select(v => v.Value).Should().Equal("load",
            "before104", "uc1_Changed 104", "after104",
            "before104", "uc2_Changed 104", "after104",
            "before104", "uca_Changed 0 104", "after104",
            "before104", "uca_Changed 1 104", "after104", "activate");
    }

    [AvaloniaFact]
    public void A_placed_UserControls_event_runs_the_form_handler_synchronously()
    {
        using var run = new Run("", formCode: SingleUserControlHandler, controlCode: UserControlEventCode);

        ((VBUserControl)run.Named("uc1")).ExecuteSub("FireNow", [new Vb6Value(11)]);

        run.Lib.Printed.Select(v => v.Value).Should().Equal("before11", "uc1_Changed 11", "after11");
    }

    [AvaloniaFact]
    public void A_placed_UserControl_array_element_passes_its_index_first()
    {
        using var run = new Run("", blocks: ArrayBlock.Replace("uc1", "uca") + Block("P.Dial", "uca", 2, extra: "Index = 1"),
            formCode: UserControlArrayHandler, controlCode: UserControlEventCode);
        var element = run.Context.FormInstance!.Controls!.All.OfType<VBUserControl>().Single(c => VBProps.GetIndex(c) == 1);

        element.ExecuteSub("FireNow", [new Vb6Value(12)]);

        run.Lib.Printed.Select(v => v.Value).Should().Equal("before12", "uca_Changed 1 12", "after12");
    }

    [AvaloniaFact]
    public async Task Raises_in_Initialize_ReadProperties_and_Resize_during_array_Load_are_lost()
    {
        using var run = new Run("", blocks: ArrayBlock.Replace("uc1", "uca"), formCode: UserControlArrayHandler,
            controlCode: UserControlEventCode + LoadingUserControlEvents);
        run.Lib.Printed.Clear();

        await run.Code("Load uca(2)");

        // #4337 also measured Resize before ReadProperties. This test pins delivery, independently of that order.
        run.Lib.Printed.Select(v => v.Value).Should().BeEquivalentTo(["before101", "after101", "before103", "after103", "before105", "after105"]);
    }

    [AvaloniaFact]
    public async Task A_loaded_UserControl_array_element_delivers_its_event_after_Load_returns()
    {
        using var run = new Run("", blocks: ArrayBlock.Replace("uc1", "uca"), formCode: UserControlArrayHandler,
            controlCode: UserControlEventCode);
        await run.Code("Load uca(1)");
        var element = run.Context.FormInstance!.Controls!.All.OfType<VBUserControl>().Single(c => VBProps.GetIndex(c) == 1);

        element.ExecuteSub("FireNow", [new Vb6Value(22)]);

        run.Lib.Printed.Select(v => v.Value).Should().Equal("before22", "uca_Changed 1 22", "after22");
    }
}
