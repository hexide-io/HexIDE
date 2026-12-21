using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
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
    [InlineData("Initialize", "Debug.Print Extender.Name", "#6898")]
    [InlineData("Initialize", "Debug.Print UserControl.Extender Is Nothing", "#6898")]
    [InlineData("ReadProperties", "Set Extender = Nothing", "#6899")]
    [InlineData("ReadProperties", "Set Extender.Object = Nothing", "#6899")]
    [InlineData("ReadProperties", "Set UserControl.Extender = Nothing", "#6899")]
    [InlineData("ReadProperties", "CallByName Extender, \"Move\", VbMethod, 0, 0", "#6899")]
    [InlineData("ReadProperties", "Extender.Visible = False", "#6899")]
    [InlineData("ReadProperties", "Extender.SetFocus", "#6899")]
    [InlineData("ReadProperties", "Extender.Drag 1", "#6899")]
    [InlineData("ReadProperties", "Extender.OwnMethod", "#6899")]
    public void Instance_extender_refuses_unimplemented_uses(string eventName, string statement, string issue)
    {
        var parameters = eventName == "ReadProperties" ? "PropBag As PropertyBag" : "";
        using var run = new Run("", blocks: Block("P.Dial", "Uc", 0, extra: "Shade = 4"),
            controlCode: $"""
                Option Explicit
                Private Sub UserControl_{eventName}({parameters})
                    {statement}
                End Sub
                Public Sub OwnMethod()
                    Debug.Print "called"
                End Sub
                """);

        run.Faults.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>()
            .Which.Message.Should().Contain(issue);
        run.Lib.Printed.Should().BeEmpty();
    }

    // #6899: these reads were only measured without a public Enabled or with DefaultCancel left off.
    [AvaloniaTheory]
    [InlineData("Default", "DefaultCancel = -1")]
    [InlineData("Cancel", "DefaultCancel = -1")]
    public void Instance_extender_refuses_unmeasured_member_configurations(string member, string settings)
    {
        using var run = new Run(settings, blocks: Block("P.Dial", "Uc", 0), controlCode: $$"""
            Public Property Get Enabled() As Boolean
                Enabled = True
            End Property
            Private Sub UserControl_ReadProperties(PropBag As PropertyBag)
                Debug.Print Extender.{{member}}
            End Sub
            """);

        run.Faults.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>()
            .Which.Message.Should().Contain("#6899");
    }

    // #6899, docs/vb6-fidelity-oracle/a-usercontrols-extender-read-from-inside-it.md.
    private static string EnabledProbe(string attribute, string show = "") => $$"""
        Public Property Get Enabled() As Boolean
            {{attribute}}
            Debug.Print "get"
            Enabled = False
        End Property
        Public Property Let Enabled(ByVal NewValue As Boolean)
            Debug.Print "let"
            Debug.Print NewValue
        End Property
        Private Sub UserControl_Show()
            {{show}}
        End Sub
        """;

    [AvaloniaTheory]
    [InlineData("")]
    [InlineData("Attribute Enabled.VB_UserMemId = -514")]
    public void Instance_extender_Enabled_calls_the_controls_getter_once(string attribute)
    {
        using var run = new Run("", blocks: Block("P.Dial", "Badge1", 0),
            controlCode: EnabledProbe(attribute, "Debug.Print Extender.Enabled"));

        run.Faults.Should().BeEmpty();
        run.CompileErrors.Should().BeEmpty();
        run.Lib.Printed.Select(v => v.Value).Should().Equal("get", false);
    }

    [AvaloniaTheory]
    [InlineData("")]
    [InlineData("Attribute Enabled.VB_UserMemId = -514")]
    public void Instance_extender_Enabled_calls_the_controls_setter_once(string attribute)
    {
        using var run = new Run("", blocks: Block("P.Dial", "Badge1", 0),
            controlCode: EnabledProbe(attribute, "Extender.Enabled = True"));

        run.Faults.Should().BeEmpty();
        run.CompileErrors.Should().BeEmpty();
        run.Lib.Printed.Select(v => v.Value).Should().Equal("let", true);
    }

    [AvaloniaTheory]
    [InlineData("")]
    [InlineData("Attribute Enabled.VB_UserMemId = -514")]
    public async Task Placed_control_Enabled_calls_its_getter_once_through_CallByName(string attribute)
    {
        using var run = new Run("", blocks: Block("P.Dial", "Badge1", 0), controlCode: EnabledProbe(attribute));

        await run.Code("Debug.Print CallByName(Form1.Badge1, \"Enabled\", VbGet)");

        run.Lib.Printed.Select(v => v.Value).Should().Equal("get", false);
    }

    [AvaloniaTheory]
    [InlineData("")]
    [InlineData("Attribute Enabled.VB_UserMemId = -514")]
    public async Task Placed_control_Enabled_uses_its_own_property_from_the_form(string attribute)
    {
        using var run = new Run("", blocks: Block("P.Dial", "Badge1", 0), controlCode: EnabledProbe(attribute));

        await run.Code("Debug.Print Form1.Badge1.Enabled\nForm1.Badge1.Enabled = True");

        run.Lib.Printed.Select(v => v.Value).Should().Equal("get", false, "let", true);
    }

    [AvaloniaFact]
    public void Instance_extender_Enabled_assignment_without_its_own_property_is_438()
    {
        using var run = new Run("", blocks: Block("P.Dial", "Badge1", 0), controlCode: """
            Private Sub UserControl_Show()
                On Error Resume Next
                Extender.Enabled = False
                Debug.Print Err.Number
            End Sub
            """);

        run.Faults.Should().BeEmpty();
        run.Lib.Printed.Select(v => v.Value).Should().Equal(438L);
    }

    [AvaloniaFact]
    public void Instance_extender_DragIcon_is_a_Picture()
    {
        using var run = new Run("", blocks: Block("P.UcX", "Badge1", 0), controlName: "UcX", controlCode: """
            Private Sub UserControl_Show()
                Debug.Print TypeName(Extender.DragIcon)
            End Sub
            """);

        run.Faults.Should().BeEmpty();
        run.Lib.Printed.Select(v => v.Value).Should().Equal("Picture");
    }

    [AvaloniaTheory]
    [InlineData("Cancel")]
    [InlineData("Default")]
    [InlineData("DataField")]
    [InlineData("DataMember")]
    [InlineData("DataChanged")]
    [InlineData("DataSource")]
    [InlineData("DataBindings")]
    public void Instance_extender_returns_438_for_the_measured_missing_members(string member)
    {
        using var run = new Run("", blocks: Block("P.UcX", "Badge1", 0), controlName: "UcX", controlCode: $$"""
            Private Sub UserControl_Show()
                On Error Resume Next
                Dim Result
                Result = Extender.{{member}}
                Debug.Print Err.Number
            End Sub
            """);

        run.Faults.Should().BeEmpty();
        run.Lib.Printed.Select(v => v.Value).Should().Equal(438L);
    }

    [AvaloniaTheory]
    [InlineData("Extender.Move 300, 400", 300f, 400f, 1200f, 900f)]
    [InlineData("UserControl.Extender.Move 500, 600, 1500, 700", 500f, 600f, 1500f, 700f)]
    public async Task Instance_extender_Move_updates_the_placement(string call, float left, float top, float width, float height)
    {
        using var run = new Run("", controlName: "UcX", blocks: ExtenderProbeBlocks, controlCode: $$"""
            Private Sub UserControl_Show()
                If Extender.Name <> "Badge1" Then Exit Sub
                {{call}}
                Debug.Print Extender.Left
                Debug.Print Extender.Top
                Debug.Print Extender.Width
                Debug.Print Extender.Height
            End Sub
            """);

        run.Faults.Should().BeEmpty();
        await run.Code("Debug.Print Badge1.Left\nDebug.Print Badge1.Top\nDebug.Print Badge1.Width\nDebug.Print Badge1.Height");
        run.Lib.Printed.Select(v => v.Value).Should().Equal(left, top, width, height, left, top, width, height);
    }

    [AvaloniaTheory]
    [InlineData("Extender.ZOrder 0")]
    [InlineData("Extender.ZOrder")]
    public void Instance_extender_ZOrder_returns(string call)
    {
        using var run = new Run("", blocks: Block("P.Dial", "Badge1", 0), controlCode: $$"""
            Private Sub UserControl_Show()
                {{call}}
                Debug.Print "returned"
            End Sub
            """);

        run.Faults.Should().BeEmpty();
        run.Lib.Printed.Select(v => v.Value).Should().Equal("returned");
    }

    // #6584 runs a later Resize synchronously when the outer control sets Width. #6608 leaves its extender Width unmeasured.
    // #6701 run 2 measured a later Resize reading the new Width.
    [AvaloniaFact]
    public async Task Instance_extender_reads_Width_in_a_later_Resize()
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
        await run.Code("Outer1.ResizeInner");
        run.Lib.Printed.Select(v => v.Value).Should().Equal("later resize", 2400f);
    }

    // #6701 run 2: assigning the form-hosted Badge1's Width runs its Resize before the caller continues.
    [AvaloniaFact]
    public async Task Instance_extender_form_side_width_assignment_runs_Resize()
    {
        using var run = new Run("", blocks: Block("P.Dial", "Badge1", 0), controlCode: """
            Private Sub UserControl_Resize()
                Debug.Print "resize"
            End Sub
            """);
        run.Lib.Printed.Clear();

        await run.Code("Badge1.Width = 2000\nDebug.Print Badge1.Width");

        run.Lib.Printed.Select(v => v.Value).Should().Equal("resize", 2000f);
    }

    private static string ExtenderProbeBlocks =>
        Block("P.UcX", "Badge1", 0, extra: "Tag = \"t1\"\nValue = 7")
            .Replace("Left = 120", "Left = 240", StringComparison.Ordinal)
            .Replace("Top = 0", "Top = 360", StringComparison.Ordinal)
            .Replace("Height = 375", "Height = 900", StringComparison.Ordinal)
        + Block("P.UcX", "BadgeA", 1, extra: "Index = 2")
            .Replace("Left = 120", "Left = 1800", StringComparison.Ordinal)
            .Replace("Top = 600", "Top = 1500", StringComparison.Ordinal)
            .Replace("Width = 1200", "Width = 900", StringComparison.Ordinal)
            .Replace("Height = 375", "Height = 600", StringComparison.Ordinal);

    // #6701, docs/vb6-fidelity-oracle/a-usercontrols-extender-read-from-inside-it.md, runs 2 to 5.
    [AvaloniaTheory]
    [InlineData("Extender.Name", "Badge1", "BadgeA")]
    [InlineData("TypeName(Extender)", "UcX", "UcX")]
    [InlineData("Extender.Left", 240f, 1800f)]
    [InlineData("Extender.Top", 360f, 1500f)]
    [InlineData("UserControl.Extender.Width", 1200f, 900f)]
    [InlineData("Extender.Height", 900f, 600f)]
    [InlineData("Extender.Visible", true, true)]
    [InlineData("Extender.Tag", "t1", "")]
    [InlineData("TypeName(Extender.Parent)", "Form1", "Form1")]
    [InlineData("TypeName(Extender.Container)", "Form1", "Form1")]
    [InlineData("CLng(Extender.TabIndex)", 0L, 1L)]
    [InlineData("Extender.TabStop", true, true)]
    [InlineData("Extender.ToolTipText", "", "")]
    [InlineData("CLng(Extender.HelpContextID)", 0L, 0L)]
    [InlineData("CLng(Extender.WhatsThisHelpID)", 0L, 0L)]
    [InlineData("CLng(Extender.DragMode)", 0L, 0L)]
    [InlineData("Extender.Value", 7L, 0L)]
    [InlineData("Extender.ReadValue()", 7L, 0L)]
    [InlineData("TypeName(Extender.Object)", "UcX", "UcX")]
    [InlineData("Extender.Object.Value", 7L, 0L)]
    public void Instance_extender_reads_measured_members_in_Show(string expression, object placed, object element)
    {
        using var run = new Run("", controlName: "UcX", blocks: ExtenderProbeBlocks, controlCode: $$"""
            Private CurrentValue As Long
            Public Property Get Value() As Long
                Value = CurrentValue
            End Property
            Public Function ReadValue() As Long
                ReadValue = CurrentValue
            End Function
            Private Sub UserControl_ReadProperties(PropBag As PropertyBag)
                CurrentValue = PropBag.ReadProperty("Value", 0)
            End Sub
            Private Sub UserControl_Show()
                Debug.Print {{expression}}
            End Sub
            """);

        run.Faults.Should().BeEmpty();
        run.CompileErrors.Should().BeEmpty();
        run.Lib.Printed.Select(v => v.Value).Should().Equal(placed, element);
    }

    // #6701, runs 2 to 5. The array's Index reads 2, and the other reads raise the same number on both controls.
    [AvaloniaTheory]
    [InlineData("Index", 343, 2)]
    [InlineData("Enabled", 438, 438)]
    [InlineData("Default", 438, 438)]
    [InlineData("NoSuch", 438, 438)]
    public void Instance_extender_answers_index_and_missing_members(string member, int placed, int element)
    {
        using var run = new Run("", controlName: "UcX", blocks: ExtenderProbeBlocks, controlCode: $$"""
            Private Sub UserControl_Show()
                On Error Resume Next
                Dim Result As Long
                Result = Extender.{{member}}
                If Err.Number <> 0 Then Result = Err.Number
                Debug.Print Result
            End Sub
            """);

        run.Lib.Printed.Select(v => v.Value).Should().Equal((long)placed, (long)element);
    }

    // #6701, runs 2 to 5. Each Show writes the placed instance, and Resize runs before a size assignment returns.
    [AvaloniaTheory]
    [InlineData("Left", "777", 777f, "")]
    [InlineData("Top", "999", 999f, "")]
    [InlineData("Width", "1111", 1111f, "resize")]
    [InlineData("Height", "333", 333f, "resize")]
    [InlineData("Tag", "\"zz\"", "zz", "")]
    [InlineData("Value", "5", 5L, "let")]
    public async Task Instance_extender_assigns_the_placed_control_in_Show(string member, string assignment, object expected,
        string insideAssignment)
    {
        using var run = new Run("", controlName: "UcX", blocks: ExtenderProbeBlocks, controlCode: $$"""
            Private CurrentValue As Long
            Private InShow As Boolean
            Public Property Get Value() As Long
                Value = CurrentValue
            End Property
            Public Property Let Value(ByVal NewValue As Long)
                Debug.Print "let"
                CurrentValue = NewValue
            End Property
            Private Sub UserControl_Resize()
                If InShow Then
                    Debug.Print "resize"
                    Debug.Print Extender.{{member}}
                End If
            End Sub
            Private Sub UserControl_Show()
                InShow = True
                Extender.{{member}} = {{assignment}}
                Debug.Print "returned"
                Debug.Print Extender.{{member}}
                InShow = False
            End Sub
            """);

        await run.Code($"Debug.Print Badge1.{member}\nDebug.Print BadgeA(2).{member}");
        object[] perShow = insideAssignment switch
        {
            "resize" => ["resize", expected, "returned", expected],
            "let" => ["let", "returned", expected],
            _ => ["returned", expected],
        };
        run.Lib.Printed.Select(v => v.Value).Should().Equal([.. perShow, .. perShow, expected, expected]);
    }

    // #6701 run 2: local Visible is True before Form_Load, when the form-side read is still False.
    [AvaloniaFact]
    public void Instance_extender_reads_its_own_visibility_before_the_form_shows()
    {
        using var run = new Run("", blocks: Block("P.Dial", "Badge1", 0), formCode: """
            Private Sub Form_Load()
                Debug.Print Badge1.Visible
            End Sub
            """, controlCode: """
            Private Sub UserControl_ReadProperties(PropBag As PropertyBag)
                Debug.Print Extender.Visible
            End Sub
            Private Sub UserControl_Resize()
                Debug.Print Extender.Visible
            End Sub
            """);

        run.Lib.Printed.Select(v => v.Value).Should().Equal(true, true, false);
    }

    // #6701 run 2 and #6800: Load starts hidden with zero geometry, resizes from the live template and defers Show.
    [AvaloniaFact]
    public async Task Loaded_instance_extender_reads_its_geometry_and_visibility_in_event_order()
    {
        using var run = new Run("", controlName: "UcX", blocks: ExtenderProbeBlocks, formCode: """
            Private Sub Probe()
                BadgeA(2).Left = 777
                Load BadgeA(3)
                BadgeA(3).Visible = True
                Debug.Print "returned"
            End Sub
            """, controlCode: """
            Private Sub UserControl_ReadProperties(PropBag As PropertyBag)
                ReadPlacement "read"
            End Sub
            Private Sub UserControl_Resize()
                ReadPlacement "resize"
            End Sub
            Private Sub UserControl_Show()
                ReadPlacement "show"
                If Extender.Name = "BadgeA" Then
                    If Extender.Index = 3 Then Debug.Print CLng(Extender.TabIndex)
                End If
            End Sub
            Private Sub ReadPlacement(ByVal EventName As String)
                If Extender.Name <> "BadgeA" Then Exit Sub
                If Extender.Index <> 3 Then Exit Sub
                Debug.Print EventName
                Debug.Print Extender.Left
                Debug.Print Extender.Width
                Debug.Print Extender.Visible
            End Sub
            """);

        run.Context.ExecuteSub("Probe");
        Dispatcher.UIThread.RunJobs();

        run.Lib.Printed.Select(v => v.Value).Should().Equal(
            "read", 0f, 0f, false, "resize", 777f, 900f, false, "returned", "show", 777f, 900f, true, 2L);
    }

    // #6701 and #6685, run 2: a nested control sees the outer class and reads Visible False in Hide on unload.
    [AvaloniaFact]
    public async Task Nested_instance_extender_reads_its_container_and_hides_on_form_unload()
    {
        using var run = new Run(Block("P.Inner", "Inner1", 0), controlName: "Outer",
            blocks: Block("P.Outer", "OuterA", 0, extra: "Index = 0"), innerCode: """
                Private Sub UserControl_ReadProperties(PropBag As PropertyBag)
                    Debug.Print TypeName(Extender.Parent)
                    Debug.Print TypeName(Extender.Container)
                    Debug.Print Extender.Visible
                End Sub
                Private Sub UserControl_Hide()
                    Debug.Print Extender.Visible
                End Sub
                """);

        await run.Code("Unload Form1");
        Dispatcher.UIThread.RunJobs();

        run.Lib.Printed.Select(v => v.Value).Should().Equal("Outer", "Outer", true, false);
    }
}
