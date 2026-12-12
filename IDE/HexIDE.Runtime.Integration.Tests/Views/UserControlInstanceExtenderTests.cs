using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using HexIDE.Runtime;
using HexIDE.Runtime.BuiltinControls;

namespace HexIDE.Runtime.Integration.Tests.Views;

public partial class UserControlKeyTests
{
    // #6608, VB6 SP6: both spellings read the placed name during ReadProperties.
    [AvaloniaTheory]
    [InlineData("\"[\" & Extender.Name & \"]\"", "tag [Badge1]; shade 4")]
    [InlineData("\"[\" & UserControl.Extender.Name & \"]\"", "tag [Badge1]; shade 4")]
    [InlineData("\"[plain]\"", "tag [plain]; shade 4")]
    public void Instance_extender_reads_the_placed_name_in_ReadProperties(string tag, string expected)
    {
        using var run = new Run("", controlName: "Badge", blocks: Block("P.Badge", "Badge1", 0, extra: "Shade = 4"),
            controlCode: $$"""
                Option Explicit
                Private mShade As Long
                Private mTag As String

                Private Sub UserControl_ReadProperties(PropBag As PropertyBag)
                    mShade = PropBag.ReadProperty("Shade", 0)
                    mTag = {{tag}}
                    Debug.Print "tag " & mTag & "; shade " & mShade
                End Sub
                """);

        run.Faults.Should().BeEmpty();
        run.CompileErrors.Should().BeEmpty();
        run.Lib.Printed.Select(v => v.Value).Should().Equal(expected);
    }

    // #4337, docs/vb6-fidelity-oracle/loading-an-element-of-a-usercontrol-array.md.
    // The #6800 correction covers Initialize that does not read Extender.
    [AvaloniaFact]
    public void Instance_extender_reads_Index_and_creation_Resize_Width_for_saved_and_loaded_elements()
    {
        using var run = new Run("", formCode: """
                Option Explicit
                Private Sub Form_Load()
                    Debug.Print "load"
                    Load Uc(1)
                    Debug.Print "returned"
                End Sub
                """, blocks: Block("P.Dial", "Uc", 0, extra: "Index = 0\nValue = 42")
                .Replace("Width = 1200", "Width = 1500", StringComparison.Ordinal),
            controlCode: """
                Option Explicit
                Private CurrentValue As Long

                Private Sub UserControl_Resize()
                    Debug.Print "resize " & Extender.Index & " W " & UserControl.Extender.Width
                End Sub

                Private Sub UserControl_ReadProperties(PropBag As PropertyBag)
                    CurrentValue = PropBag.ReadProperty("Value", 0)
                    Debug.Print "read " & UserControl.Extender.Index & " Value " & CurrentValue
                End Sub

                Private Sub UserControl_WriteProperties(PropBag As PropertyBag)
                    PropBag.WriteProperty "Value", CurrentValue, 0
                End Sub
                """);

        run.Faults.Should().BeEmpty();
        run.CompileErrors.Should().BeEmpty();
        // #6559 also measured ReadProperties before Resize on saved controls. Check the readings in both events.
        var printed = run.Lib.Printed.Select(v => v.Value).ToArray();
        printed.Take(2).Should().BeEquivalentTo(["resize 0 W 1500", "read 0 Value 42"]);
        printed.Skip(2).Should().Equal("load", "read 1 Value 42", "resize 1 W 1500", "returned");
    }

    // #6608 uses the same placed Name when the container is another project UserControl (#6584).
    [AvaloniaFact]
    public void Instance_extender_reads_the_name_in_its_own_container()
    {
        using var run = new Run(Block("P.Inner", "Inner1", 0, extra: "Shade = 4"), controlName: "Outer",
            innerCode: """
                Option Explicit
                Private Sub UserControl_ReadProperties(PropBag As PropertyBag)
                    Debug.Print UserControl.Extender.Name
                End Sub
                """, blocks: Block("P.Outer", "Outer1", 0));

        run.Faults.Should().BeEmpty();
        run.CompileErrors.Should().BeEmpty();
        run.Lib.Printed.Select(v => v.Value).Should().Equal("Inner1");
    }

    // #6608's per-instance proxy uses HexIDE's existing reference operations. The VB6 measurements are tracked in #6701.
    [AvaloniaFact]
    public void Instance_extender_spellings_share_one_proxy_per_placed_control()
    {
        using var run = new Run("", blocks: Block("P.Dial", "Uc1", 0) + Block("P.Dial", "Uc2", 1),
            controlCode: """
                Option Explicit
                Private Sub UserControl_ReadProperties(PropBag As PropertyBag)
                    Dim Ref As Object
                    Set Ref = Extender
                    Debug.Print Ref.Name
                    Debug.Print Ref Is UserControl.Extender
                    Debug.Print Extender Is Nothing
                End Sub
                """);

        run.Faults.Should().BeEmpty();
        run.CompileErrors.Should().BeEmpty();
        run.Lib.Printed.Select(v => v.Value).Should().Equal("Uc1", true, false, "Uc2", true, false);
        var first = ((VBUserControl)run.Named("Uc1")).Context!;
        var second = ((VBUserControl)run.Named("Uc2")).Context!;
        first.ExecutionContext.TryGetVariable(first.InstanceEnv, "Extender", out var firstExtender).Should().BeTrue();
        second.ExecutionContext.TryGetVariable(second.InstanceEnv, "Extender", out var secondExtender).Should().BeTrue();
        firstExtender.Value.Should().NotBeSameAs(secondExtender.Value);
    }

    // #6608 leaves the unmeasured instance extender surface to #6701.
    [AvaloniaTheory]
    [InlineData("Initialize", "Debug.Print Extender.Name")]
    [InlineData("Initialize", "Debug.Print UserControl.Extender Is Nothing")]
    [InlineData("ReadProperties", "Debug.Print Extender.Left")]
    [InlineData("ReadProperties", "Debug.Print UserControl.Extender.Width")]
    [InlineData("ReadProperties", "Extender.Tag = \"x\"")]
    [InlineData("ReadProperties", "Set Extender = Nothing")]
    [InlineData("ReadProperties", "Set Extender.Object = Nothing")]
    [InlineData("ReadProperties", "Set UserControl.Extender = Nothing")]
    [InlineData("ReadProperties", "UserControl.Extender.Move 0, 0")]
    [InlineData("ReadProperties", "CallByName Extender, \"Move\", VbMethod, 0, 0")]
    [InlineData("ReadProperties", "Debug.Print TypeName(Extender)")]
    [InlineData("ReadProperties", "Debug.Print Extender.Index")]
    public void Instance_extender_refuses_unimplemented_uses(string eventName, string statement)
    {
        var parameters = eventName == "ReadProperties" ? "PropBag As PropertyBag" : "";
        using var run = new Run("", blocks: Block("P.Dial", "Uc", 0, extra: "Shade = 4"),
            controlCode: $"Option Explicit\nPrivate Sub UserControl_{eventName}({parameters})\n{statement}\nEnd Sub\n");

        run.Faults.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>()
            .Which.Message.Should().Contain("#6701");
    }

    // #6584 runs a later Resize synchronously when the outer control sets Width. #6608 leaves its extender Width unmeasured.
    [AvaloniaFact]
    public async Task Instance_extender_refuses_Width_in_a_later_Resize()
    {
        using var run = new Run(Block("P.Inner", "Inner1", 0, extra: "Shade = 4"), controlName: "Outer",
            blocks: Block("P.Outer", "Outer1", 0), controlCode: """
                Public Sub ResizeInner()
                    Inner1.Width = 2400
                End Sub
                """, innerCode: """
                Option Explicit
                Private Resized As Boolean
                Private Sub UserControl_Resize()
                    If Resized Then
                        Debug.Print "later resize"
                        Debug.Print Extender.Width
                    End If
                    Resized = True
                End Sub
                """);

        run.Faults.Should().BeEmpty();
        var inner = ((VBUserControl)run.Named("Inner1")).Context;
        Exception? fault = null;
        void RecordFault(VBWindowContext context, Exception error)
        {
            if (ReferenceEquals(context, inner))
                fault = error;
        }
        VBWindowContext.Faulted += RecordFault;
        try
        {
            await run.Code("Outer1.ResizeInner");
            run.Lib.Printed.Select(v => v.Value).Should().Equal("later resize");
            fault.Should().BeOfType<NotImplementedException>().Which.Message.Should().Contain("#6701");
        }
        finally
        {
            VBWindowContext.Faulted -= RecordFault;
        }
    }
}
