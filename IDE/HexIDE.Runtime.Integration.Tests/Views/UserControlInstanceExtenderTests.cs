using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using HexIDE.Runtime;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.ProjectElements;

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
    [InlineData("ReadProperties", "Extender.ZOrder 1", "#6899")]
    [InlineData("ReadProperties", "Extender.ZOrder 5", "#6899")]
    [InlineData("Initialize", "Extender.Visible = False", "#6898")]
    [InlineData("Initialize", "Extender.SetFocus", "#6898")]
    [InlineData("Initialize", "Extender.ZOrder 1", "#6898")]
    [InlineData("Initialize", "Extender.ZOrder 5", "#6898")]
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

    // VB6 SP6, native and p-code alike, 2026-12-28: 380 however the control is named, and Move's own error is 5 (#9104).
    [AvaloniaTheory]
    [InlineData("Uc.Width = -5", 380)]
    [InlineData("Uc.Height = -5", 380)]
    [InlineData("o.Width = -5", 380)]
    [InlineData("o.Height = -5", 380)]
    [InlineData("Uc.Move 1, 2, -5", 5)]
    public void A_size_below_zero_is_refused_and_leaves_the_control_as_it_was(string code, int error)
    {
        const string at = "Uc.Left & \",\" & Uc.Top & \",\" & Uc.Width & \",\" & Uc.Height";
        using var run = new Run("", blocks: Block("P.Dial", "Uc", 0),
            formCode: $"Private Sub Form_Load()\n    Dim o As Object, was As String\n    Set o = Uc\n    was = {at}\n    On Error Resume Next\n    {code}\n    Debug.Print Err.Number\n    Debug.Print was = {at}\nEnd Sub\n");

        run.Faults.Should().BeEmpty();
        run.Lib.Printed.Select(v => v.Value).Should().Equal((long)error, true);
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
    [InlineData("Extender.ZOrder vbBringToFront")]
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

    // #6899's 2026-12-22 probe ran Hide inside the assignment and Show at DoEvents.
    private const string VisibilityEvents = """
        Private Sub UserControl_Hide()
            Debug.Print "hide"
        End Sub
        Private Sub UserControl_Show()
            Debug.Print "show"
        End Sub
        """;

    [AvaloniaTheory]
    [InlineData("Badge1", false)]
    [InlineData("Badge1", true)]
    [InlineData("BadgeA(2)", false)]
    [InlineData("BadgeA(2)", true)]
    public void Placed_control_Visible_raises_Hide_inside_the_assignment_and_Show_at_DoEvents(string badge, bool throughExtender)
    {
        string Assign(bool visible) => throughExtender
            ? $"{badge}.SetBadgeVisible {visible}"
            : $$"""
                {{badge}}.Visible = {{visible}}
                Debug.Print {{badge}}.Visible
                """;
        using var run = new Run("", blocks: VisibilityProbeBlock(badge), formCode: $$"""
            Private Sub Probe()
                {{Assign(false)}}
                DoEvents
                Debug.Print "pumped hide"
                {{Assign(true)}}
                DoEvents
                Debug.Print "pumped show"
            End Sub
            """, controlCode: VisibilityEvents + "\n" + """
            Public Sub SetBadgeVisible(ByVal Value As Boolean)
                Extender.Visible = Value
                Debug.Print Extender.Visible
            End Sub
            """);

        RunVisibilityProbe(run, "hide", false, "pumped hide", true, "show", "pumped show");
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Placed_control_can_hide_and_show_before_the_same_DoEvents(bool throughExtender)
    {
        const string changes = """
            Extender.Visible = False
            Debug.Print Extender.Visible
            Extender.Visible = True
            Debug.Print Extender.Visible
            """;
        var assignments = throughExtender ? "Badge1.ToggleVisibility" : changes.Replace("Extender", "Badge1", StringComparison.Ordinal);
        using var run = new Run("", blocks: VisibilityProbeBlock("Badge1"), formCode: $$"""
            Private Sub Probe()
                {{assignments}}
                Debug.Print "before pump"
                DoEvents
                Debug.Print "after pump"
            End Sub
            """, controlCode: VisibilityEvents + "\n" + $$"""
            Public Sub ToggleVisibility()
                {{changes}}
            End Sub
            """);

        RunVisibilityProbe(run, "hide", false, true, "before pump", "show", "after pump");
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Hiding_and_showing_only_the_form_raises_neither_Badge_event(bool visible)
    {
        using var run = new Run("", blocks: Block("P.Dial", "Badge1", 0, extra: visible ? "" : "Visible = 0"), formCode: """
            Private Sub Probe()
                Debug.Print "hide form"
                Form1.Hide
                Form1.Show
                Debug.Print "show returned"
                DoEvents
                Debug.Print "after pump"
            End Sub
            """, controlCode: VisibilityEvents);

        RunVisibilityProbe(run, "hide form", "show returned", "after pump");
    }

    // The probe only measured form-hosted placements. Preserve today's events for a PictureBox child.
    [AvaloniaFact]
    public void PictureBox_hosted_Badge_keeps_its_visibility_events()
    {
        using var run = new Run("", blocks: Block("VB.PictureBox", "Picture1", 0, child: VisibilityProbeBlock("Badge1")),
            formCode: """
                Private Sub Probe()
                    Badge1.Visible = False
                    Debug.Print Badge1.Visible
                    Badge1.Visible = True
                    Debug.Print Badge1.Visible
                    DoEvents
                    Debug.Print "after pump"
                End Sub
                """, controlCode: VisibilityEvents);

        RunVisibilityProbe(run, false, true, "after pump");
    }

    [AvaloniaFact]
    public void Loaded_Badge_still_posts_Show_without_Hide()
    {
        using var run = new Run("", blocks: VisibilityProbeBlock("BadgeA(2)"), formCode: """
            Private Sub Probe()
                Load BadgeA(3)
                BadgeA(3).Visible = True
                DoEvents
                BadgeA(3).Visible = False
                Debug.Print "hidden"
                BadgeA(3).Visible = True
                Debug.Print "visible"
                DoEvents
                Debug.Print "after pump"
            End Sub
            """, controlCode: VisibilityEvents);

        RunVisibilityProbe(run, "show", "hidden", "visible", "show", "after pump");
    }

    // docs/vb6-fidelity-oracle/a-usercontrols-extender-read-from-inside-it.md, 2026-12-22 methods table.
    [AvaloniaTheory]
    [InlineData("Badge1")]
    [InlineData("BadgeA(2)")]
    public void Instance_extender_SetFocus_moves_focus_to_the_placed_control(string badge)
    {
        using var run = new Run("", blocks: VisibilityProbeBlock(badge) + Block("P.Dial", "Other", 1), formCode: $$"""
            Private Sub Probe()
                {{badge}}.FocusBadge
            End Sub
            """, controlCode: """
            Public Sub FocusBadge()
                Extender.SetFocus
            End Sub
            """);
        var other = run.Named("Other");
        other.Focus().Should().BeTrue();
        other.IsFocused.Should().BeTrue();

        RunVisibilityProbe(run);

        run.Named(badge == "BadgeA(2)" ? "BadgeA" : badge).IsFocused.Should().BeTrue();
        other.IsFocused.Should().BeFalse();
    }

    [AvaloniaTheory]
    [InlineData("Badge1", 1, 0, true)]
    [InlineData("Badge1", 5, 5, false)]
    [InlineData("BadgeA(2)", 1, 0, true)]
    [InlineData("BadgeA(2)", 5, 5, false)]
    public void Instance_extender_ZOrder_reorders_the_placed_control_or_raises_5(string badge, int position, int error, bool sentBack)
    {
        var otherBlock = Block("P.Dial", "Other", 1).Replace("Top = 600", "Top = 0", StringComparison.Ordinal);
        using var run = new Run("", blocks: VisibilityProbeBlock(badge) + otherBlock, formCode: $$"""
            Private Sub Probe()
                {{badge}}.OrderBadge
            End Sub
            """, controlCode: $$"""
            Public Sub OrderBadge()
                On Error Resume Next
                Extender.ZOrder {{position}}
                Debug.Print Err.Number
            End Sub
            """);
        var placement = run.Named(badge == "BadgeA(2)" ? "BadgeA" : badge);
        var other = run.Named("Other");
        placement.ZIndex.Should().BeGreaterThan(other.ZIndex);

        RunVisibilityProbe(run, (long)error);

        if (sentBack)
            placement.ZIndex.Should().BeLessThan(other.ZIndex);
        else
            placement.ZIndex.Should().BeGreaterThan(other.ZIndex);
    }

    // VB6's own constants are Longs, as a variable declared As Long is.
    [AvaloniaTheory]
    [InlineData("vbSendToBack", true)]
    [InlineData("position", true)]
    [InlineData("vbBringToFront", false)]
    public void Instance_extender_ZOrder_takes_a_Long(string argument, bool sentBack)
    {
        var otherBlock = Block("P.Dial", "Other", 1).Replace("Top = 600", "Top = 0", StringComparison.Ordinal);
        using var run = new Run("", blocks: VisibilityProbeBlock("Badge1") + otherBlock, formCode: """
            Private Sub Probe()
                Badge1.OrderBadge
            End Sub
            """, controlCode: $"""
            Public Sub OrderBadge()
                Dim position As Long
                position = 1
                Extender.ZOrder {argument}
            End Sub
            """);

        RunVisibilityProbe(run);

        (run.Named("Badge1").ZIndex < run.Named("Other").ZIndex).Should().Be(sentBack);
    }

    // #6899 round 2: either handler can pump during teardown, including a later control's Terminate.
    [AvaloniaTheory]
    [InlineData("Badge1", "Hide")]
    [InlineData("Other", "Terminate")]
    public void A_queued_Badge_Show_is_dropped_when_unload_starts(string pumpControl, string pumpEvent)
    {
        using var run = new Run("", blocks: VisibilityProbeBlock("Badge1") + Block("P.Dial", "Other", 1), formCode: """
            Private Sub Probe()
                Badge1.Visible = False
                Badge1.Visible = True
                Badge1.Tag = "unloading"
                Unload Me
                Debug.Print "unloaded"
                DoEvents
            End Sub
            """, controlCode: $$"""
            Private Sub UserControl_Hide()
                Debug.Print Extender.Name & " hide " & Extender.Visible
                If Extender.Name = "{{pumpControl}}" And "{{pumpEvent}}" = "Hide" Then
                    If Extender.Tag = "unloading" Then DoEvents
                End If
            End Sub
            Private Sub UserControl_Terminate()
                Debug.Print Extender.Name & " terminated"
                If Extender.Name = "{{pumpControl}}" And "{{pumpEvent}}" = "Terminate" Then DoEvents
            End Sub
            Private Sub UserControl_Show()
                Debug.Print Extender.Name & " show " & Extender.Visible
            End Sub
            """);

        RunVisibilityProbe(run, "Badge1 hide False", "Badge1 hide False", "Badge1 terminated", "Other hide False",
            "Other terminated", "unloaded");
    }

    // The Show waiting is on a control that unloads after the one whose Terminate pumps.
    [AvaloniaFact]
    public void A_later_controls_queued_Show_is_dropped_when_an_earlier_Terminate_pumps()
    {
        using var run = new Run("", blocks: VisibilityProbeBlock("Badge1") + Block("P.Dial", "Other", 1), formCode: """
            Private Sub Probe()
                Other.Visible = False
                Other.Visible = True
                Unload Me
                Debug.Print "unloaded"
                DoEvents
            End Sub
            """, controlCode: """
            Private Sub UserControl_Hide()
                Debug.Print Extender.Name & " hide"
            End Sub
            Private Sub UserControl_Terminate()
                Debug.Print Extender.Name & " terminated"
                If Extender.Name = "Badge1" Then DoEvents
            End Sub
            Private Sub UserControl_Show()
                Debug.Print Extender.Name & " show"
            End Sub
            """);

        RunVisibilityProbe(run, "Other hide", "Badge1 hide", "Badge1 terminated", "Other hide", "Other terminated", "unloaded");
    }

    // An element unloaded on its own is out of the form's reach when the form unloads, and so are the controls inside it.
    [AvaloniaTheory]
    [InlineData("Extender.Visible = False", "Assignment to Extender.Visible", false)]
    [InlineData("Extender.Visible = False", "Assignment to Extender.Visible", true)]
    [InlineData("Extender.ZOrder 1", "Extender.ZOrder", false)]
    [InlineData("Extender.SetFocus", "Extender.SetFocus", false)]
    public async Task A_control_inside_an_unloaded_element_refuses_new_Extender_members(string statement, string refusal, bool formToo)
    {
        using var run = new Run(Block("P.Inner", "uc3", 0), blocks: ArrayBlock, formCode: "Public Kept As Object\n", controlCode: """
            Public Sub Poke()
                uc3.Probe
            End Sub
            """, innerCode: $$"""
            Public Sub Probe()
                {{statement}}
            End Sub
            """);
        await run.Code("Load uc1(1)\nuc1(1).Visible = True");
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        await run.Code("Set Kept = uc1(1)\nUnload uc1(1)");
        if (formToo)
            await run.Context.UnloadAsync(1);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        var probe = () => run.Code("Kept.Poke");

        (await probe.Should().ThrowAsync<NotImplementedException>()).Which.Message.Should().Be($"{refusal} is not implemented (#6899)");
    }

    [AvaloniaFact]
    public async Task Reloaded_form_uses_its_new_Badge_and_drops_the_ended_Badges_queued_Show()
    {
        var library = new Library();
        await RunExtenderMain(library, """
            Form1.Show
            DoEvents
            Form1.Badge1.Tag = "old"
            Form1.Badge1.Visible = False
            Form1.Badge1.Visible = True
            Unload Form1
            Debug.Print "reloading"
            Form1.Show
            DoEvents
            Form1.Badge1.Tag = "new"
            Form1.Badge1.Visible = False
            Form1.Badge1.Visible = True
            DoEvents
            Unload Form1
            """, """
            Private Sub UserControl_Show()
                Debug.Print "show " & Extender.Tag
            End Sub
            Private Sub UserControl_Terminate()
                Debug.Print "terminated " & Extender.Tag
                If Extender.Name = "Other" Then DoEvents
            End Sub
            """, VisibilityProbeBlock("Badge1") + Block("P.Dial", "Other", 1, extra: "Tag = \"other\""));

        library.Printed.Select(v => v.Value).Should().Equal("show ", "show other", "terminated old", "terminated other",
            "reloading", "show ", "show other", "show new", "terminated new", "terminated other");
    }

    [AvaloniaTheory]
    [InlineData("Extender.ZOrder 1", "Extender.ZOrder")]
    [InlineData("Extender.ZOrder 5", "Extender.ZOrder")]
    [InlineData("Extender.SetFocus", "Extender.SetFocus")]
    [InlineData("Extender.Visible = False", "Assignment to Extender.Visible")]
    public async Task A_kept_Badge_reference_refuses_new_Extender_members_after_unload(string statement, string refusal)
    {
        var library = new Library();
        Func<Task> probe = () => RunExtenderMain(library, """
            Dim Badge As Object
            Form1.Show
            DoEvents
            Set Badge = Form1.Badge1
            Unload Form1
            Badge.Probe
            """, $$"""
            Public Sub Probe()
                {{statement}}
            End Sub
            """, VisibilityProbeBlock("Badge1"));

        (await probe.Should().ThrowAsync<NotImplementedException>()).Which.Message.Should().Be($"{refusal} is not implemented (#6899)");
    }

    [AvaloniaFact]
    public async Task Terminate_refuses_Extender_Visible_without_raising_a_second_Hide()
    {
        var library = new Library();
        Func<Task> probe = () => RunExtenderMain(library, """
            Form1.Show
            DoEvents
            Unload Form1
            """, """
            Private Sub UserControl_Hide()
                Debug.Print "hide"
            End Sub
            Private Sub UserControl_Terminate()
                Debug.Print "terminating"
                Extender.Visible = False
            End Sub
            """, VisibilityProbeBlock("Badge1"));

        (await probe.Should().ThrowAsync<NotImplementedException>()).Which.Message.Should().Be("Assignment to Extender.Visible is not implemented (#6899)");
        library.Printed.Select(v => v.Value).Should().Equal("hide", "terminating");
    }

    private static async Task RunExtenderMain(Library library, string mainCode, string controlCode, string blocks)
    {
        var form = Run.BuildForm("", "", controlCode, "", plain: false, blocks, "", frxBlobs: null, "Dial", innerCode: null, "VB.Form");
        var project = form.Owner;
        var main = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
        main.UpdateCode($"Sub Main()\n{mainCode}\nEnd Sub");
        project.AddModule(main);
        var windows = new List<IFormView>();
        var program = new VBProgram(project, new VBWindowContext(library), null, definition =>
        {
            var window = VBLoader.OpenWindow(definition);
            windows.Add(window);
            return window;
        });
        try
        {
            await VBLoader.RunSubMain(program, TestContext.Current.CancellationToken);
        }
        finally
        {
            // Reload can leave the first hidden window waiting for idle when Sub Main returns.
            foreach (var window in windows)
                window.Context.CloseOnce();
        }
    }

    [AvaloniaTheory]
    [InlineData("Extender.Visible = 0")]
    [InlineData("Extender.Drag 1")]
    [InlineData("Extender.Drag 2")]
    [InlineData("Set Extender.DragIcon = LoadPicture()")]
    [InlineData("CallByName Extender, \"SetFocus\", VbMethod")]
    [InlineData("Extender.ZOrder 2")]
    public async Task Instance_extender_still_refuses_other_uses_on_a_shown_form(string statement)
    {
        using var run = new Run("", blocks: VisibilityProbeBlock("Badge1"), controlCode: $$"""
            Public Sub Probe()
                {{statement}}
            End Sub
            """);

        Func<Task> probe = () => run.Code("Badge1.Probe");
        (await probe.Should().ThrowAsync<NotImplementedException>()).Which.Message.Should().Contain("#6899");
    }

    [AvaloniaTheory]
    [InlineData("Extender.Visible = False")]
    [InlineData("Extender.SetFocus")]
    [InlineData("Extender.ZOrder 1")]
    [InlineData("Extender.ZOrder 5")]
    public void Instance_extender_still_refuses_unmeasured_calls_in_a_later_Resize(string statement)
    {
        using var run = new Run("", blocks: VisibilityProbeBlock("Badge1"), formCode: """
            Private Sub Probe()
                Badge1.Width = 2400
            End Sub
            """, controlCode: $$"""
            Private Shown As Boolean
            Private Sub UserControl_Show()
                Shown = True
            End Sub
            Private Sub UserControl_Resize()
                If Shown Then
                    {{statement}}
                End If
            End Sub
            """);

        var badge = (VBUserControl)run.Named("Badge1");
        Exception? fault = null;
        void CaptureFault(VBWindowContext context, Exception exception)
        {
            if (ReferenceEquals(context, badge.Context))
                fault = exception;
        }
        VBWindowContext.Faulted += CaptureFault;
        try
        {
            run.Context.ExecuteSub("Probe");
            Dispatcher.UIThread.RunJobs();
        }
        finally
        {
            VBWindowContext.Faulted -= CaptureFault;
        }
        fault.Should().BeOfType<NotImplementedException>().Which.Message.Should().Contain("#6899");
    }

    private static string VisibilityProbeBlock(string badge) => badge == "BadgeA(2)"
        ? Block("P.Dial", "BadgeA", 0, extra: "Index = 2")
        : Block("P.Dial", "Badge1", 0);

    private static void RunVisibilityProbe(Run run, params object[] expected)
    {
        run.Lib.Printed.Clear();
        run.Context.ExecuteSub("Probe");
        Dispatcher.UIThread.RunJobs();

        run.Faults.Should().BeEmpty();
        run.CompileErrors.Should().BeEmpty();
        run.RunTimeErrors.Should().BeEmpty();
        run.Lib.Printed.Select(v => v.Value).Should().Equal(expected);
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
