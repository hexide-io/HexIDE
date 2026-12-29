using System.Linq;
using Avalonia.Headless.XUnit;

namespace HexIDE.Runtime.Integration.Tests.Views;

public partial class UserControlKeyTests
{
    // A form's and a UserControl's own procedures with the names of VB6's statements, and a module's. VB6 SP6, native and p-code (#8845).
    [AvaloniaFact]
    public void Own_procedures_named_like_statements()
    {
        using var run = new Run("", blocks: Block("P.Dial", "Uc1", 0), controlCode: """
            Private Sub Kill(s)
                Debug.Print "the control's"
            End Sub
            Private Sub Load()
                Debug.Print "the control's load"
            End Sub
            Public Sub Go()
                Kill "zz.zz"
                Load
            End Sub
            """, formCode: """
            Private Sub Load()
                Debug.Print "the form's load"
            End Sub
            Private Sub Unload(f As Object)
                Debug.Print "unload " & TypeName(f)
            End Sub
            Private Sub Form_Load()
                Uc1.Go
                Load
                Unload Me
            End Sub
            Private Sub Form_Unload(Cancel As Integer)
                Debug.Print "really"
            End Sub
            """);

        run.Faults.Should().BeEmpty();
        run.CompileErrors.Should().BeEmpty();
        run.Lib.Printed.Select(v => v.Value).Should().Equal("the control's", "the control's load", "the form's load", "unload Form1");
    }

    // VB6's own Load and Unload by the other ways to call them (measured, VB6 SP6).
    [AvaloniaTheory]
    [InlineData("Load Cmd(1)", "Unload Cmd(1)")]
    [InlineData("Call Load(Cmd(1))", "Call Unload(Cmd(1))")]
    [InlineData("VB.Load Cmd(1)", "VB.Unload Cmd(1)")]
    [InlineData("VB.Global.Load Cmd(1)", "VB.Global.Unload Cmd(1)")]
    [InlineData("Call VB.Load(Cmd(1))", "Call VB.Unload(Cmd(1))")]
    [InlineData("Load Me.Cmd(1)", "Call Unload(Me.Cmd(1))")]
    public void An_element_is_loaded_and_unloaded_by_each_way(string load, string unload)
    {
        using var run = new Run("", blocks: Block("VB.CommandButton", "Cmd", 0, extra: "Index = 0"), formCode: $"""
            Private Sub Form_Load()
                On Error Resume Next
                {load}
                Debug.Print "load " & Err.Number & " " & Cmd.Count
                {unload}
                Debug.Print "unload " & Err.Number & " " & Cmd.Count
                {load}
                {load}
                Debug.Print "twice " & Err.Number & " " & Cmd.Count
            End Sub
            """);

        run.Faults.Should().BeEmpty();
        run.CompileErrors.Should().BeEmpty();
        run.Lib.Printed.Select(v => v.Value).Should().Equal("load 0 2", "unload 0 1", "twice 360 2");
    }

    // A control of the name is in the way of VB6's own (measured: "Invalid use of property").
    [AvaloniaTheory]
    [InlineData("Kill", "Kill \"zz.zz\"")]
    [InlineData("Kill", "Call Kill(\"zz.zz\")")]
    [InlineData("Unload", "Unload Me")]
    [InlineData("Reset", "Reset")]
    [InlineData("Load", "Load Me")]
    public void A_control_of_the_name_is_refused(string name, string line)
    {
        using var run = new Run("", blocks: Block("VB.CommandButton", name, 0), formCode: $"""
            Private Sub Form_Load()
                On Error Resume Next
                {line}
                Debug.Print "went on"
            End Sub
            """);

        run.Lib.Printed.Should().BeEmpty();
        run.CompileErrors.Should().ContainSingle().Which.ToString().Should().Contain("Invalid use of property");
    }
}
