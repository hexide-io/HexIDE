using Avalonia.Headless.XUnit;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Runtime.Integration.Tests.Views;

public partial class UserControlKeyTests
{
    // VB6 SP6, native and p-code (2026-12-24, #7865): "A UserControl that implements IGet" in implements-and-interface-typed-variables.md. The control
    // on the form isn't an IGet. Its Object is.
    [AvaloniaFact]
    public void A_placed_control_is_an_interface_only_by_its_Object()
    {
        var form = Run.BuildForm("", """
            Private Sub Form_Load()
                Dim x As IGet, o As Object, u As Dial
                On Error Resume Next
                Set x = uc1: Debug.Print "Set x " & Err.Number & " " & TypeName(x): Err.Clear
                Set o = uc1: Debug.Print "o " & o.V
                Set x = uc1.Object: Debug.Print "x " & Err.Number & " " & x.V
                Set o = x: Debug.Print "o " & o.V
                Set u = x: Debug.Print "u " & u.V
                Debug.Print Err.Number
            End Sub
            """, """
            Implements IGet
            Public Property Get V() As Long
                V = 22
            End Property
            Private Property Get IGet_V() As Long
                IGet_V = 11
            End Property
            """, "", false, null, "", null, "Dial", null, "VB.Form");
        var get = new ModuleDefinition(form.Owner, "IGet", ModuleKind.ClassModule);
        get.UpdateCode("Public Property Get V() As Long\r\nEnd Property\r\n");
        form.Owner.AddModule(get);
        using var run = new Run(form);

        run.Faults.Should().BeEmpty();
        run.CompileErrors.Should().BeEmpty();
        run.Lib.Printed.Select(v => v.Value?.ToString()?.Trim()).Should().Equal("Set x 13 Nothing", "o 22", "x 0 11", "o 11", "u 22", "0");
    }
}
