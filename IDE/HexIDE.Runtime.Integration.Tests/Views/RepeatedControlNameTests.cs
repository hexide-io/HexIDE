using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using HexIDE.Integration.Tests.Views;
using HexIDE.Runtime.BuiltinControls;

namespace HexIDE.Runtime.Integration.Tests.Views;

// #8003 and docs/vb6-fidelity-oracle/two-controls-of-one-name.md.
public class RepeatedControlNameTests
{
    private const string Keep = "   Begin VB.CommandButton Keep\n   End\n";
    private const string First = "   Begin VB.CommandButton Data1\n   End\n";
    private const string Second = "   Begin VB.TextBox Data1\n   End\n";
    private const string Indexed = "   Begin VB.CommandButton Data1\n      Index = 0\n   End\n"
        + "   Begin VB.CommandButton Data1\n      Index = 1\n   End\n";

    private static string Source(string controls, string formCode = "") =>
        ("VERSION 5.00\nBegin VB.Form Form1\n   Caption = \"Form1\"\n" + controls
            + "End\nAttribute VB_Name = \"Form1\"\n" + formCode).ReplaceLineEndings("\n");

    [AvaloniaTheory]
    [InlineData(Keep + First + Second, "1", "Keep", "Empty")]
    [InlineData(First + Keep + "   Begin VB.TextBox DATA1\n   End\n", "1", "Keep", "Empty")]
    [InlineData(Keep + First, "2", "Keep Data1", "CommandButton")]
    [InlineData(Keep + Indexed, "3", "Keep Data1 Data1", "Object")]
    [InlineData(First + "   Begin VB.Label Keep\n   End\n" + Second, "1", "Keep", "Empty")]
    [InlineData("   Begin VB.Frame Keep\n" + First + Second + "   End\n", "1", "Keep", "Empty")]
    [InlineData("   Begin VB.Data Data1\n   End\n" + Keep + Second, "1", "Keep", "Empty")]
    public async Task The_running_forms_controls_and_members_follow_the_saved_blocks(
        string controls, string count, string names, string type)
    {
        const string code = """
            Private Sub Form_Load()
                Dim c As Control, names As String
                For Each c In Me.Controls
                    names = names & " " & c.Name
                Next
                Debug.Print CStr(Me.Controls.Count)
                Debug.Print Trim$(names)
                Debug.Print TypeName(Data1)
            End Sub
            """;

        var printed = await ContainerRuntimeHarness.RunSubMain(Source(controls, code), """
            Public Sub Main()
                Load Form1
                Unload Form1
            End Sub
            """);

        printed.Select(value => value.Value).Should().Equal(count, names, type);
    }

    [AvaloniaFact]
    public void Omission_preserves_the_surviving_controls_geometry_stacking_and_tab_order()
    {
        const string front = "   Begin VB.CommandButton Front\n      Left = 150\n      Top = 300\n      TabIndex = 1\n   End\n";
        const string back = "   Begin VB.CommandButton Back\n      Left = 150\n      Top = 300\n      TabIndex = 0\n   End\n";
        var (_, canvas, _, _) = ContainerRuntimeHarness.Spawn(Source(First + front + back + Second));

        canvas.Children.Select(ContainerRuntimeHarness.NameOf).Should().Equal("Front", "Back");
        var f = ContainerRuntimeHarness.Child(canvas, "Front");
        var b = ContainerRuntimeHarness.Child(canvas, "Back");
        Canvas.GetLeft(f).Should().Be(10);
        Canvas.GetTop(f).Should().Be(20);
        f.ZIndex.Should().BeGreaterThan(b.ZIndex);
        KeyboardNavigation.GetTabIndex(b).Should().BeLessThan(KeyboardNavigation.GetTabIndex(f));
    }

    [AvaloniaFact]
    public void A_name_shared_by_a_container_keeps_its_controls_at_run_time()
    {
        var (_, canvas, _, _) = ContainerRuntimeHarness.Spawn(Source(
            First + "   Begin VB.Frame DATA1\n      Begin VB.Label Child\n      End\n   End\n"));

        canvas.Children.Should().HaveCount(2);
        canvas.Children.OfType<VBFrame>().Single().ChildHost!.Children
            .Select(ContainerRuntimeHarness.NameOf).Should().Equal("Child");
    }

    [AvaloniaFact]
    public async Task A_member_on_the_omitted_name_raises_424_in_the_forms_own_code()
    {
        var printed = await ContainerRuntimeHarness.RunSubMain(Source(
            "   Begin VB.CommandButton ole1\n   End\n   Begin VB.OLE OLE1\n   End\n", """
            Private Sub Form_Load()
                On Error Resume Next
                Debug.Print TypeName(OLE1)
                OLE1.Delete
                Debug.Print CStr(Err.Number)
            End Sub
            """), """
            Public Sub Main()
                Load Form1
                Unload Form1
            End Sub
            """);

        printed.Select(value => value.Value).Should().Equal("Empty", "424");
    }

    // Its parameters don't fit a Click, which stops a form that has the control.
    [AvaloniaTheory]
    [InlineData(Keep + First + Second, "called 5")]
    [InlineData(Keep, "called 5")]
    public async Task An_event_procedure_of_the_omitted_name_is_an_ordinary_procedure(string controls, string expected)
    {
        var printed = await ContainerRuntimeHarness.RunSubMain(Source(controls, """
            Private Sub Data1_Click(ByVal n As Long)
                Debug.Print "called " & n
            End Sub
            Private Sub Form_Load()
                Data1_Click 5
            End Sub
            """), """
            Public Sub Main()
                Load Form1
                Unload Form1
            End Sub
            """);

        printed.Select(value => value.Value).Should().Equal(expected);
    }
}
