using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using HexIDE.Runtime;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;
using static HexIDE.Runtime.Integration.Tests.Views.UserControlKeyTests;

namespace HexIDE.Runtime.Integration.Tests.Views;

public class UserControlRuntimeTests
{
    // #1631 part C: vb6.exe SP6 native/p-code, issuecomment-6425849231.
    [AvaloniaTheory]
    [InlineData("", 425)]
    [InlineData("InvisibleAtRuntime = -1\nControlContainer = -1", 425)]
    [InlineData("ControlContainer = -1", 0)]
    public void Container_assignment_obeys_the_UserControl_setting(string settings, int error)
    {
        using var run = new Run(settings, formCode:
            "Private Sub Probe()\nOn Error Resume Next\nSet Command1.Container = uc1\nDebug.Print Err.Number\n"
            + (error == 0 ? "Debug.Print Command1.Left\nDebug.Print Command1.Top\nDebug.Print Command1.Container Is uc1\n" : "")
            + "End Sub\n");
        run.Context.ExecuteSub("Probe");
        run.Lib.Printed.First().Should().Be(new Vb6Value((long)error));
        if (error == 0)
            run.Lib.Printed.Skip(1).Should().Equal(new Vb6Value(120f), new Vb6Value(1200f), new Vb6Value(true));
    }

    // #1631 part C: vb6.exe SP6 native/p-code, issuecomment-6425849231.
    [AvaloniaTheory]
    [InlineData("", 0)]
    [InlineData("ControlContainer = -1", 1)]
    public async Task ContainedControls_counts_placed_children(string settings, int count)
    {
        using var run = new Run(settings, child: count == 0 ? "" : Block("VB.CommandButton", "Inner", 2),
            controlCode: "Private Sub UserControl_AccessKeyPress(KeyAscii As Integer)\nDebug.Print CStr(UserControl.ContainedControls.Count)\nEnd Sub\n");
        ((VBUserControl)run.Named("uc1")).AccessKey(113);
        run.Lib.Printed.Should().Equal(new Vb6Value(count == 0 ? "0" : "1"));
        if (count == 1)
        {
            await run.Code("Debug.Print Inner.Container Is uc1\nDebug.Print Inner.Left\nDebug.Print Inner.Top\n");
            run.Lib.Printed.Skip(1).Should().Equal(new Vb6Value(true), new Vb6Value(120f), new Vb6Value(1200f));
        }
    }

    // #1631 part C: vb6.exe SP6 native/p-code, issuecomment-6425849231.
    [AvaloniaFact]
    public void Align_bottom_uses_the_forms_full_width_and_keeps_height()
    {
        using var run = new Run("Alignable = -1", formCode: "Private Sub Probe()\nDebug.Print uc1.Align\nuc1.Align = 2\nDebug.Print uc1.Left\nDebug.Print uc1.Top\nDebug.Print uc1.Width\nDebug.Print uc1.Height\nOn Error Resume Next\nDebug.Print uc1.Negotiate\nDebug.Print Err.Number\nEnd Sub\n");
        run.Window.Width = 600;
        run.Window.Height = 400;
        run.Named("uc1").Height = 60;
        run.Context.ExecuteSub("Probe");
        run.Lib.Printed.Should().Equal(new Vb6Value((short)0), new Vb6Value(0f), new Vb6Value(5100f),
            new Vb6Value(9000f), new Vb6Value(900f), new Vb6Value(393L));
    }

    // #1631 part C: vb6.exe SP6 native/p-code, issuecomment-6425849231.
    [AvaloniaTheory]
    [InlineData("", true)]
    [InlineData("BackStyle = 0", true)]
    [InlineData("Windowless = -1", false)]
    public void BackStyle_controls_the_runtime_background(string settings, bool transparent)
    {
        using var run = new Run(settings, controlCode:
            "Private Sub UserControl_AccessKeyPress(KeyAscii As Integer)\nUserControl.BackStyle = 0\nEnd Sub\n");
        var uc = (VBUserControl)run.Named("uc1");
        if (settings.Length == 0)
            uc.AccessKey(113);
        // A transparent one has none, so that a click on it is the form's (#7936).
        if (transparent)
            ((Panel)((Decorator)uc.Child!).Child!).Background.Should().BeNull();
        else
            ((Panel)((Decorator)uc.Child!).Child!).Background.Should().BeAssignableTo<ISolidColorBrush>().Which.Color.A.Should().Be(255);
    }

    // #1631 part C: vb6.exe SP6 native/p-code, issuecomment-6425849231.
    [AvaloniaTheory]
    [InlineData("", "enter,form,got")]
    [InlineData("Windowless = -1", "form,enter,got")]
    public void Focus_events_follow_the_measured_order(string settings, string order)
    {
        using var run = new Run(settings,
            formCode: "Private Sub uc1_GotFocus()\nDebug.Print \"form\"\nEnd Sub\nPrivate Sub uc1_LostFocus()\nDebug.Print \"formlost\"\nEnd Sub\n",
            controlCode: "Private Sub UserControl_EnterFocus()\nDebug.Print \"enter\"\nEnd Sub\nPrivate Sub UserControl_GotFocus()\nDebug.Print \"got\"\nEnd Sub\nPrivate Sub UserControl_LostFocus()\nDebug.Print \"lost\"\nEnd Sub\nPrivate Sub UserControl_ExitFocus()\nDebug.Print \"exit\"\nEnd Sub\n");
        run.Named("Text1").Focus().Should().BeTrue();
        run.Lib.Printed.Clear();
        run.Named("uc1").Focus().Should().BeTrue();
        run.Lib.Printed.Select(v => v.Value).Should().Equal(order.Split(','));
        run.Lib.Printed.Clear();
        run.Named("Text1").Focus().Should().BeTrue();
        run.Lib.Printed.Select(v => v.Value).Should().Equal("lost", "exit", "formlost");
    }
    // #1631 part C: vb6.exe SP6 native/p-code, issuecomment-6425849231.
    [AvaloniaTheory]
    [InlineData("", "initialize,read,resize,load,show,hide,terminate")]
    [InlineData("InvisibleAtRuntime = -1", "initialize,read,load,terminate")]
    public async Task Lifecycle_omits_visual_events_for_invisible_controls(string settings, string expected)
    {
        var controlCode = string.Concat(new[] { "Initialize", "ReadProperties", "Resize", "Show", "Hide", "Terminate" }
            .Select(name => $"Private Sub UserControl_{name}({(name == "ReadProperties" ? "PropBag As PropertyBag" : "")})\nDebug.Print \"{(name == "ReadProperties" ? "read" : name.ToLowerInvariant())}\"\nEnd Sub\n"));
        using var run = new Run(settings, formCode: "Private Sub Form_Load()\nDebug.Print \"load\"\nEnd Sub\n", controlCode: controlCode);
        await run.Context.UnloadAsync(1);
        run.Lib.Printed.Select(v => v.Value).Should().Equal(expected.Split(','));
    }

    // #1631 part C: vb6.exe SP6 native/p-code, issuecomment-6425849231.
    [AvaloniaFact]
    public void Entering_another_UserControl_enters_it_before_leaving_the_old_one()
    {
        using var run = new Run("", plain: true,
            formCode: "Private Sub uc1_LostFocus()\nDebug.Print \"formlost\"\nEnd Sub\nPrivate Sub ucPlain_GotFocus()\nDebug.Print \"formgot\"\nEnd Sub\n",
            controlCode: "Private Sub UserControl_EnterFocus()\nDebug.Print \"enter\"\nEnd Sub\nPrivate Sub UserControl_GotFocus()\nDebug.Print \"got\"\nEnd Sub\nPrivate Sub UserControl_LostFocus()\nDebug.Print \"lost\"\nEnd Sub\nPrivate Sub UserControl_ExitFocus()\nDebug.Print \"exit\"\nEnd Sub\n");
        run.Named("uc1").Focus().Should().BeTrue();
        run.Lib.Printed.Clear();
        run.Named("ucPlain").Focus().Should().BeTrue();
        run.Lib.Printed.Select(v => v.Value).Should().Equal("enter", "lost", "exit", "formlost", "formgot", "got");
    }

    // #1631 part C: vb6.exe SP6 native/p-code, issuecomment-6425849231.
    [AvaloniaFact]
    public async Task Visible_is_false_in_Load_and_true_after_Show()
    {
        using var run = new Run("", formCode: "Private Sub Form_Load()\nDebug.Print uc1.Visible\nEnd Sub\n");
        await run.Code("Debug.Print uc1.Visible\n");
        run.Lib.Printed.Should().Equal(new Vb6Value(false), new Vb6Value(true));
    }

    // #1631 part C: vb6.exe SP6 native/p-code, issuecomment-6425849231.
    [AvaloniaFact]
    public void Windowless_controls_come_last_in_the_Controls_collection()
    {
        using var run = new Run("Windowless = -1", plain: true, blocks:
            Block("VB.TextBox", "Text1", 0) + Block("P.Dial", "uc1", 1)
            + Block("VB.CommandButton", "Command1", 2) + Block("P.Plain", "ucPlain", 3));
        // By position, as a program reads it: the list the runtime itself walks is in the file's order (#8004).
        var controls = run.Context.FormInstance!.Controls!;
        Enumerable.Range(0, 4).Select(i => VBProps.GetName((Control)controls.Item([new Vb6Value(i)]).Value!))
            .Should().Equal("Text1", "Command1", "ucPlain", "uc1");
    }

    // #4337: vb6.exe SP6 native/p-code measurements in the issue's first comment (oracle PR #4341).
    private const string ArrayCode = "Private id As Integer\n"
        + "Private Sub UserControl_Initialize()\nid = Form1.Current\nDebug.Print \"initialize\" & id\nEnd Sub\n"
        + "Private Sub UserControl_InitProperties()\nDebug.Print \"initproperties\"\nEnd Sub\n"
        + "Private Sub UserControl_Resize()\nDebug.Print \"resize\" & id\nIf id <> 0 Then Debug.Print Form1.uc1(id).Width\nEnd Sub\n"
        + "Private Sub UserControl_ReadProperties(PropBag As PropertyBag)\nDebug.Print \"read\" & id\nEnd Sub\n"
        + "Private Sub UserControl_AccessKeyPress(KeyAscii As Integer)\nDebug.Print \"key\" & id\nEnd Sub\n"
        + "Private Sub UserControl_Show()\nDebug.Print \"show\" & id\nEnd Sub\n"
        + "Private Sub UserControl_Hide()\nDebug.Print \"hide\" & id\nEnd Sub\n"
        + "Private Sub UserControl_Terminate()\nDebug.Print \"terminate\" & id\nEnd Sub\n";

    [AvaloniaFact]
    public async Task Loaded_UserControl_attaches_the_same_module_with_its_own_instance()
    {
        using var run = new Run("", blocks: ArrayBlock, formCode: "Public Current As Integer\n", controlCode: ArrayCode);
        run.Lib.Printed.Clear();
        await run.Code("Current = 1\nLoad uc1(1)\n");
        var elements = run.Context.FormInstance!.Controls!.All.OfType<VBUserControl>().ToArray();
        elements[1].AccessKey(113);
        elements[0].AccessKey(113);
        run.Lib.Printed.Select(v => v.Value).Should().EndWith(new object[] { "key1", "key0" });
    }

    // #6800: Initialize leaves Extender alone, so ReadProperties precedes Resize.
    [AvaloniaFact]
    public async Task Loaded_UserControl_runs_Initialize_ReadProperties_Resize_inside_Load()
    {
        using var run = new Run("", blocks: ArrayBlock, formCode: "Public Current As Integer\n", controlCode: ArrayCode);
        run.Lib.Printed.Clear();
        await run.Code("Current = 1\nLoad uc1(1)\nDebug.Print \"returned\"\n");
        run.Lib.Printed.Select(v => v.Value).Should().Equal("initialize1", "read1", "resize1", 1200f, "returned");
    }

    // A loaded element is attached as its template was (#4149's Ambient): it reads the form's BackColor, measured in #4149,
    // which an element attached with no form would refuse.
    [AvaloniaFact]
    public async Task Loaded_UserControl_reads_Ambient_from_its_templates_form()
    {
        using var run = new Run("", blocks: ArrayBlock, formSettings: "BackColor = &H00C0FFFF&\n",
            controlCode: "Private Sub UserControl_ReadProperties(PropBag As PropertyBag)\nDebug.Print CStr(Ambient.BackColor)\nEnd Sub\n");
        run.Lib.Printed.Clear();
        await run.Code("Load uc1(1)\n");
        run.Lib.Printed.Should().Equal(new Vb6Value("12648447"));
    }

    [AvaloniaFact]
    public async Task Loaded_UserControl_has_the_templates_geometry_and_starts_hidden()
    {
        using var run = new Run("", blocks: ArrayBlock);
        await run.Code("Load uc1(1)\nDebug.Print uc1(1).Width\nDebug.Print uc1(1).Height\nDebug.Print uc1(1).Top\nDebug.Print uc1(1).Visible\n");
        run.Lib.Printed.Select(v => v.Value).Should().Equal(1200f, 375f, 600f, false);
    }

    // #6800: ReadProperties sees zero geometry. Resize and the caller see the template's live geometry.
    [AvaloniaFact]
    public async Task Loaded_UserControl_takes_the_live_templates_geometry_after_ReadProperties()
    {
        using var run = new Run("", blocks: ArrayBlock, controlCode: """
            Private Sub UserControl_ReadProperties(PropBag As PropertyBag)
                If Extender.Index = 1 Then PrintGeometry
            End Sub
            Private Sub UserControl_Resize()
                If Extender.Index = 1 Then PrintGeometry
            End Sub
            Private Sub PrintGeometry()
                Debug.Print Form1.uc1(1).Left
                Debug.Print Form1.uc1(1).Top
                Debug.Print Form1.uc1(1).Width
                Debug.Print Form1.uc1(1).Height
                Debug.Print Form1.uc1(1).Visible
            End Sub
            """);

        await run.Code("uc1(0).Left = 777\nuc1(0).Top = 1500\nuc1(0).Width = 900\nuc1(0).Height = 600\nLoad uc1(1)\nDebug.Print uc1(1).Left");

        run.Lib.Printed.Select(v => v.Value).Should().Equal(
            0f, 0f, 0f, 0f, false, 777f, 1500f, 900f, 600f, false, 777f);
    }

    // #6800's WriteProperties measurements include a changed template and one left at its default.
    [AvaloniaTheory]
    [InlineData(false, 0, "")]
    [InlineData(true, 5, "zz")]
    public async Task Loaded_UserControl_reads_the_templates_WriteProperties_before_Initialize(bool change, int value, string tag)
    {
        using var run = new Run("", blocks: Block("P.Dial", "uc1", 1, extra: "Index = 0"), controlCode: """
            Private CurrentValue As Long

            Public Property Let Value(ByVal NewValue As Long)
                CurrentValue = NewValue
                PropertyChanged "Value"
            End Property
            Private Sub UserControl_Initialize()
                Debug.Print "initialize"
            End Sub
            Private Sub UserControl_WriteProperties(PropBag As PropertyBag)
                Debug.Print "write " & Extender.Index & " Value " & CurrentValue
                PropBag.WriteProperty "Value", CurrentValue, 0
            End Sub
            Private Sub UserControl_ReadProperties(PropBag As PropertyBag)
                CurrentValue = PropBag.ReadProperty("Value", 0)
                Debug.Print "read " & Extender.Index & " Value " & CurrentValue
                If Extender.Index = 1 Then Debug.Print Form1.uc1(1).Tag
            End Sub
            """);
        run.Lib.Printed.Clear();

        if (change)
            await run.Code("uc1(0).Value = 5\nuc1(0).Tag = \"zz\"");
        await run.Code("Load uc1(1)");

        run.Lib.Printed.Select(v => v.Value).Should().Equal($"write 0 Value {value}", "initialize", $"read 1 Value {value}", tag);
    }

    [AvaloniaFact]
    public void Loaded_UserControls_show_in_index_order_before_Activate()
    {
        using var run = new Run("", blocks: ArrayBlock, controlCode: ArrayCode, activate: true,
            formCode: "Public Current As Integer\nPrivate Sub Form_Load()\nCurrent = 2\nLoad uc1(2)\nuc1(2).Visible = True\nCurrent = 1\nLoad uc1(1)\nuc1(1).Visible = True\nCurrent = 3\nLoad uc1(3)\nDebug.Print \"loaded\"\nEnd Sub\nPrivate Sub Form_Activate()\nDebug.Print \"activate\"\nEnd Sub\n");
        run.Lib.Printed.Select(v => v.Value).Should().EndWith(new object[] { "loaded", "show0", "show1", "show2", "activate" });
    }

    [AvaloniaFact]
    public void Loaded_UserControl_Show_waits_until_the_Visible_statement_returns()
    {
        using var run = new Run("", blocks: ArrayBlock, controlCode: ArrayCode,
            formCode: "Public Current As Integer\nPrivate Sub Probe()\nCurrent = 1\nLoad uc1(1)\nuc1(1).Visible = True\nDebug.Print \"returned\"\nEnd Sub\n");
        run.Lib.Printed.Clear();
        run.Context.ExecuteSub("Probe");
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        run.Lib.Printed.Select(v => v.Value).Should().EndWith(new object[] { "returned", "show1" });
    }

    [AvaloniaFact]
    public void Loaded_UserControl_Unload_Me_includes_elements_in_index_order()
    {
        using var run = new Run("", blocks: ArrayBlock, controlCode: ArrayCode,
            formCode: "Public Current As Integer\nPrivate Sub Probe()\nCurrent = 2\nLoad uc1(2)\nCurrent = 1\nLoad uc1(1)\nUnload Me\nEnd Sub\nPrivate Sub Form_Unload(Cancel As Integer)\nDebug.Print \"unload\"\nEnd Sub\n");
        run.Lib.Printed.Clear();
        run.Context.ExecuteSub("Probe");
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        run.Lib.Printed.Select(v => v.Value).Should().EndWith(new object[] { "unload", "hide0", "terminate0", "hide1", "terminate1", "hide2", "terminate2" });
    }

    // #7560 round 2 review: main raised each element's Hide and Terminate once during this form unload.
    [AvaloniaFact]
    public void Form_unload_skips_an_element_unloaded_by_an_earlier_Terminate()
    {
        using var run = new Run("", blocks: ArrayBlock, formCode: """
            Private Sub Form_Load()
                Load uc1(1)
                uc1(1).Visible = True
            End Sub
            Private Sub Probe()
                Unload Me
            End Sub
            Private Sub Form_Unload(Cancel As Integer)
                Debug.Print "form unload"
            End Sub
            """, controlCode: """
            Private Sub UserControl_Hide()
                Debug.Print "hide" & Extender.Index
            End Sub
            Private Sub UserControl_Terminate()
                Debug.Print "terminate" & Extender.Index
                If Extender.Index = 0 Then Unload Form1.uc1(1)
            End Sub
            """);
        run.Lib.Printed.Clear();

        run.Context.ExecuteSub("Probe");
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        run.Lib.Printed.Select(v => v.Value).Should().Equal("form unload", "hide0", "terminate0", "hide1", "terminate1");
    }

    // The other direction, main's order: the element torn down first is unloaded by a later one's Terminate.
    [AvaloniaFact]
    public void Form_unload_does_not_repeat_an_element_unloaded_by_a_later_Terminate()
    {
        using var run = new Run("", blocks: ArrayBlock, formCode: """
            Private Sub Form_Load()
                Load uc1(1)
                uc1(1).Visible = True
                Load uc1(2)
                uc1(2).Visible = True
            End Sub
            Private Sub Probe()
                Unload Me
            End Sub
            """, controlCode: """
            Private Sub UserControl_Hide()
                Debug.Print "hide" & Extender.Index
            End Sub
            Private Sub UserControl_Terminate()
                Debug.Print "terminate" & Extender.Index
                If Extender.Index = 2 Then Unload Form1.uc1(1)
            End Sub
            """);
        run.Lib.Printed.Clear();

        run.Context.ExecuteSub("Probe");
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        run.Lib.Printed.Select(v => v.Value).Should().Equal("hide0", "terminate0", "hide1", "terminate1", "hide2", "terminate2");
    }

    // Whatever unloads an element while its form unloads, each element's events come once (#7560). VB6's order is #7760's.
    [AvaloniaTheory]
    [InlineData("Terminate", 1, 1, "hide0,terminate0,hide1,terminate1,hide2,terminate2")]
    [InlineData("Hide", 0, 1, "hide0,hide1,terminate1,terminate0,hide2,terminate2")]
    [InlineData("Hide", 2, 1, "hide0,terminate0,hide1,terminate1,hide2,terminate2")]
    public void Form_unload_raises_an_elements_events_once_when_a_handler_unloads_it(string handler, int by, int unloaded, string expected)
    {
        string Body(string name) => $"Private Sub UserControl_{name}()\nDebug.Print \"{name.ToLowerInvariant()}\" & Extender.Index\n"
            + (name == handler ? $"If Extender.Index = {by} Then Unload Form1.uc1({unloaded})\n" : "") + "End Sub\n";
        using var run = new Run("", blocks: ArrayBlock, formCode: """
            Private Sub Form_Load()
                Load uc1(1)
                uc1(1).Visible = True
                Load uc1(2)
                uc1(2).Visible = True
            End Sub
            Private Sub Probe()
                Unload Me
            End Sub
            """, controlCode: Body("Hide") + Body("Terminate"));
        run.Lib.Printed.Clear();

        run.Context.ExecuteSub("Probe");
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        run.Lib.Printed.Select(v => v.Value).Should().Equal(expected.Split(','));
    }

    [AvaloniaFact]
    public async Task An_element_loaded_again_at_its_index_raises_its_unload_events_again()
    {
        using var run = new Run("", blocks: ArrayBlock, controlCode: """
            Private Sub UserControl_Hide()
                Debug.Print "hide" & Extender.Index
            End Sub
            Private Sub UserControl_Terminate()
                Debug.Print "terminate" & Extender.Index
            End Sub
            """);
        for (var i = 0; i < 2; i++)
        {
            run.Lib.Printed.Clear();
            await run.Code("Load uc1(1)\nuc1(1).Visible = True");
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            await run.Code("Unload uc1(1)");
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            run.Lib.Printed.Select(v => v.Value).Should().Equal("hide1", "terminate1");
        }
    }

    // HexIDE's choice, not measured on VB6 (#7760): an element that is gone gets no Show after its Terminate.
    [AvaloniaFact]
    public void An_element_unloaded_by_an_earlier_Show_gets_no_Show()
    {
        using var run = new Run("", blocks: ArrayBlock, formCode: """
            Private Sub Form_Load()
                Load uc1(1)
                uc1(1).Visible = True
                Load uc1(2)
                uc1(2).Visible = True
            End Sub
            """, controlCode: """
            Private Sub UserControl_Show()
                Debug.Print "show" & Extender.Index
                If Extender.Index = 0 Then Unload Form1.uc1(1)
            End Sub
            Private Sub UserControl_Terminate()
                Debug.Print "terminate" & Extender.Index
            End Sub
            """);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        run.Lib.Printed.Select(v => v.Value).Should().Equal("show0", "terminate1", "show2");
    }

    // #7710, VB6 SP6 native and p-code, docs/vb6-fidelity-oracle/loading-an-element-of-a-usercontrol-array.md.
    [AvaloniaFact]
    public async Task Standalone_Unload_before_the_form_shows_only_terminates_the_element()
    {
        using var run = new Run("", blocks: ArrayBlock, formCode: """
            Private Sub Form_Load()
                Load uc1(1)
                uc1(1).Visible = True
                Unload uc1(1)
                Debug.Print CStr(uc1.Count)
                Debug.Print CStr(Controls.Count)
            End Sub
            """, controlCode: """
            Private Sub UserControl_Show()
                Debug.Print "show" & Extender.Index
            End Sub
            Private Sub UserControl_Hide()
                Debug.Print "hide" & Extender.Index
            End Sub
            Private Sub UserControl_Terminate()
                Debug.Print "terminate" & Extender.Index
            End Sub
            """);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        run.Lib.Printed.Select(v => v.Value).Should().Equal("terminate1", "1", "1", "show0");
        run.Lib.Printed.Clear();

        await run.Context.UnloadAsync(1);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        run.Lib.Printed.Select(v => v.Value).Should().Equal("hide0", "terminate0");
    }

    // #7560, VB6 SP6 native and p-code, docs/vb6-fidelity-oracle/loading-an-element-of-a-usercontrol-array.md.
    [AvaloniaTheory]
    [InlineData(1, true, false, "hide1,terminate1,returned")]
    [InlineData(2, false, false, "terminate2,returned")]
    [InlineData(1, true, true, "hide1,terminate1,inner hide,inner terminate,returned")]
    public async Task Standalone_Unload_of_a_loaded_UserControl_runs_its_lifecycle_events(
        int index, bool shown, bool nested, string expected)
    {
        const string writeProperties = "Private Sub UserControl_WriteProperties(PropBag As PropertyBag)\nDebug.Print \"write\"\nEnd Sub\n";
        using var run = new Run(nested ? Block("P.Inner", "uc3", 0) : "", blocks: ArrayBlock,
            formCode: "Public Current As Integer\n", controlCode: ArrayCode + writeProperties,
            innerCode: nested ? writeProperties + """
                Private Sub UserControl_Hide()
                    Debug.Print "inner hide"
                End Sub
                Private Sub UserControl_Terminate()
                    Debug.Print "inner terminate"
                End Sub
                """ : null);
        await run.Code($"Current = {index}\nLoad uc1({index})");
        if (shown)
        {
            await run.Code($"uc1({index}).Visible = True");
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            run.Lib.Printed.Select(v => v.Value).Should().Contain($"show{index}");
        }
        run.Lib.Printed.Clear();

        await run.Code($"Unload uc1({index})\nDebug.Print \"returned\"");
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        run.Lib.Printed.Select(v => v.Value).Should().Equal(expected.Split(','));
        run.Lib.Printed.Clear();
        await run.Code("Debug.Print CStr(uc1.Count)\nDebug.Print CStr(Form1.Controls.Count)");
        run.Lib.Printed.Select(v => v.Value).Should().Equal("1", "1");
        run.Lib.Printed.Clear();

        await run.Context.UnloadAsync(1);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        run.Lib.Printed.Select(v => v.Value).Should().Equal(nested
            ? new object[] { "hide0", "terminate0", "inner hide", "inner terminate" }
            : new object[] { "hide0", "terminate0" });
    }

}
