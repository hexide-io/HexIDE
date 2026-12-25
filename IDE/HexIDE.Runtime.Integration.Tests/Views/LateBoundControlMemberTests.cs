using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using HexIDE.Integration.Tests.Views;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

// #1433: docs/vb6-fidelity-oracle/a-controls-name-and-index-at-run-time.md,
// "A member no object has, late-bound"; member inventory from oracle PR #5193.
public class LateBoundControlMemberTests
{
    private static Task<List<Vb6Value>> Run(string code, string type = "TextBox")
    {
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn($"""
            VERSION 5.00
            Begin VB.Form Form1
             Begin VB.{type} Text1
             End
            End
            Attribute VB_Name = "Form1"
            """);
        return ContainerRuntimeHarness.Run(ctx, env, code);
    }

    [AvaloniaTheory]
    [InlineData("Object", "v = o.Foo")]
    [InlineData("Object", "o.Foo = 1")]
    [InlineData("Object", "o.Foo")]
    [InlineData("Control", "v = o.Foo")]
    [InlineData("Control", "o.Foo = 1")]
    [InlineData("Control", "o.Foo")]
    [InlineData("Variant", "v = o.Foo")]
    [InlineData("Variant", "o.Foo = 1")]
    [InlineData("Variant", "o.Foo")]
    public async Task Missing_member_is_trappable_438(string declaration, string statement)
    {
        var result = await Run($"Dim o As {declaration}, v\nSet o = Text1\nOn Error Resume Next\n{statement}\nDebug.Print Err.Number");
        result.Single().Value?.ToString().Should().Be("438");
    }

    [AvaloniaTheory]
    [InlineData("Label", "v = o.Foo")]
    [InlineData("Label", "o.Foo = 1")]
    [InlineData("Label", "o.Foo")]
    [InlineData("CommandButton", "v = o.Foo")]
    [InlineData("CommandButton", "o.Foo = 1")]
    [InlineData("CommandButton", "o.Foo")]
    public async Task Other_intrinsic_classes_use_their_own_inventory(string type, string statement)
    {
        var result = await Run($"Dim o As Object, v\nSet o = Text1\nOn Error Resume Next\n{statement}\nDebug.Print Err.Number", type);
        result.Single().Value?.ToString().Should().Be("438");
    }

    [AvaloniaTheory]
    [InlineData("v = Text1.NoSuchMember")]
    [InlineData("Text1.NoSuchMember = 1")]
    public async Task Early_bound_absent_member_reports_compile_error(string statement)
    {
        var act = () => Run($"On Error Resume Next\nDim v\n{statement}\nDebug.Print Err.Number");
        await act.Should().ThrowAsync<VBMethodOrDataMemberNotFoundException>()
            .WithMessage("*Method or data member not found (NoSuchMember)");
    }

    [AvaloniaTheory]
    [InlineData("v = o.hWnd", "hWnd")]
    [InlineData("v = o.LinkItem", "LinkItem")]
    [InlineData("o.LinkItem = 1", "LinkItem")]
    [InlineData("o.LinkItem", "LinkItem")]
    [InlineData("v = o.lInKiTeM", "lInKiTeM")]
    [InlineData("o.LinkItem(0) = 1", "LinkItem")]
    public async Task Known_unimplemented_member_cannot_be_swallowed(string statement, string member)
    {
        var act = () => Run($"Dim o As Object, v\nSet o = Text1\nOn Error Resume Next\n{statement}\nDebug.Print Err.Number");
        await act.Should().ThrowAsync<NotImplementedException>().WithMessage($"TextBox.{member} is not implemented (#7123)");
    }

    // The VB6.OLB inventory records the TextBox's LinkItem setter and OLEDrag method (oracle PR #5193).
    [AvaloniaTheory]
    [InlineData("Text1.LinkItem = \"item\"", "LinkItem")]
    [InlineData("Text1.OLEDrag", "OLEDrag")]
    [InlineData("Call Text1.OLEDrag()", "OLEDrag")]
    public async Task Early_bound_known_write_or_call_refuses_with_member_name(string statement, string member)
    {
        var act = () => Run($"On Error Resume Next\n{statement}");
        await act.Should().ThrowAsync<NotImplementedException>().WithMessage($"TextBox.{member} is not implemented (#7123)");
    }

    private sealed class NullSink : IDeserializeErrorSink
    {
        public void LogError(string _) { }
    }

    // #6607: VB6 SP6 /make runs each Form_Load and reads a nonzero Long, including through Module1's typed parameter.
    [AvaloniaTheory]
    [InlineData("Frame1.hWnd", "Frame.hWnd")]
    [InlineData("Text1.hWnd", "TextBox.hWnd")]
    [InlineData("HandleOf(Text1)", "TextBox.hWnd")]
    [InlineData("Text1.hwnd", "TextBox.hwnd")]
    public void Early_bound_handle_read_refuses_with_member_name(string expression, string member)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "Probe");
        var form = new FormDeserializer().Deserialize(project, $$"""
            VERSION 5.00
            Begin VB.Form Form1
               Begin VB.Frame Frame1
                  Height = 600
               End
               Begin VB.TextBox Text1
                  Height = 285
               End
            End
            Attribute VB_Name = "Form1"
            Private Sub Form_Load()
                Debug.Print CStr({{expression}} <> 0)
                Unload Me
            End Sub
            """.ReplaceLineEndings("\r\n"), new NullSink())!;
        project.AddForm(form);
        var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
        module.UpdateCode("""
            Public Function HandleOf(t As TextBox) As Long
                HandleOf = t.hWnd
            End Function
            """);
        project.AddModule(module);

        using var cancel = new CancellationTokenSource();
        var errors = new List<Exception>();
        void OnError(VBWindowContext _, Exception error) => errors.Add(error);
        VBWindowContext.Faulted += OnError;
        VBWindowContext.CompileError += OnError;
        try
        {
            VBLoader.RunForm(form, cancel.Token, out _, null);
            Dispatcher.UIThread.RunJobs();
        }
        finally
        {
            VBWindowContext.Faulted -= OnError;
            VBWindowContext.CompileError -= OnError;
            cancel.Cancel();
            Dispatcher.UIThread.RunJobs();
        }

        errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>()
            .Which.Message.Should().Be($"{member} is not implemented (#7123)");
    }

    // Names of a form's that no intrinsic control's list has.
    private static readonly string[] OnNoList = ["KeyPreview", "WindowState", "Icon", "Hide", "Show", "Controls", "ActiveControl", "Moveable", "Foo"];

    /// <summary>
    /// Every name that another control's list has and this one's lacks, read, stored to and called through an Object (#7909). VB6 raises
    /// 438 for each, but for four that can only be set at design time (measured, 7,711 names and controls, native code and p-code).
    /// </summary>
    [AvaloniaTheory]
    [InlineData("PictureBox"), InlineData("Label"), InlineData("TextBox"), InlineData("Frame"), InlineData("CommandButton")]
    [InlineData("CheckBox"), InlineData("OptionButton"), InlineData("ComboBox"), InlineData("ListBox"), InlineData("HScrollBar")]
    [InlineData("VScrollBar"), InlineData("Timer"), InlineData("Shape"), InlineData("Line"), InlineData("Image"), InlineData("Menu")]
    public async Task A_name_off_the_controls_list_is_438(string type)
    {
        // `o.Line` and the rest of these don't parse as a member: they're statements of their own.
        string[] statements = ["Line", "Circle", "PSet", "Scale", "Point", "Print", "_Default"];
        var names = VB6ControlMembers.All.Values.SelectMany(list => list.Keys).Concat(OnNoList).Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(name => VB6ControlMembers.KindOf(type, name) is null && !statements.Contains(name, StringComparer.OrdinalIgnoreCase))
            .Order(StringComparer.Ordinal).ToArray();
        names.Should().HaveCountGreaterThan(100);
        var code = "Dim o As Object, v, r, w\nSet o = Text1\nOn Error Resume Next\n" + string.Concat(names.Select(name =>
            $"Err.Clear: v = o.{name}: r = Err.Number\nErr.Clear: o.{name} = 1: w = Err.Number\nErr.Clear: o.{name}\n"
            + $"Debug.Print \"{name} \" & r & \" \" & w & \" \" & Err.Number\n"));

        var printed = (await Run(code, type)).Select(value => value.Value?.ToString());

        printed.Should().Equal(names.Select(name => name + ((type, name.ToLowerInvariant()) is ("Timer", "left" or "top")
            ? " 393 382 438" : " 438 438 438")));
    }

    // The usual loop that empties a form, and a Set. Each stopped the program for good, past On Error Resume Next. The numbers are VB6's:
    // the hidden AddItem, RemoveItem and Clear count their arguments first (callbyname.md, #7569).
    [AvaloniaTheory]
    [InlineData("TextBox", "o.Clear", "438")]
    [InlineData("Label", "o.AddItem \"x\"", "438")]
    [InlineData("Timer", "o.RemoveItem 0", "438")]
    [InlineData("Label", "v = o.Clear", "438")]
    [InlineData("Label", "Set o.Picture = o", "438")]
    [InlineData("CommandButton", "Set o.ActiveControl = o", "438")]
    [InlineData("Timer", "Set o.Left = o", "438")]
    [InlineData("Label", "CallByName o, \"Clear\", VbMethod, 1", "450")]
    [InlineData("Label", "CallByName o, \"AddItem\", VbMethod", "450")]
    [InlineData("Label", "CallByName o, \"AddItem\", VbMethod, \"x\"", "438")]
    [InlineData("ListBox", "o.Clear", "0")]
    [InlineData("ComboBox", "o.AddItem \"x\"", "0")]
    public async Task A_call_or_a_Set_the_control_hasnt_got_can_be_caught(string type, string statement, string error)
    {
        var printed = await Run($"Dim o As Object, v\nSet o = Text1\nOn Error Resume Next\n{statement}\nDebug.Print Err.Number", type);

        printed.Single().Value?.ToString().Should().Be(error);
    }

    // The same however the control is reached, and nothing is stored.
    [AvaloniaTheory]
    [InlineData("Dim o As Object: Set o = Text1", "o")]
    [InlineData("Dim o As Control: Set o = Text1", "o")]
    [InlineData("Dim o As Variant: Set o = Text1", "o")]
    public async Task A_name_off_the_list_is_438_through_every_late_bound_reference(string setUp, string reached)
    {
        var printed = await Run($"""
            {setUp}
            Dim v
            v = "same"
            On Error Resume Next
            v = {reached}.ForeColor
            Debug.Print Err.Number & " " & v
            Err.Clear
            {reached}.ForeColor = 255
            Debug.Print Err.Number
            Err.Clear
            {reached}.Caption = "it has this one"
            Debug.Print Err.Number & " " & {reached}.Caption
            """, "CommandButton");

        printed.Select(value => value.Value?.ToString()).Should().Equal("438 same", "438", "0 it has this one");
    }

    [AvaloniaTheory]
    [InlineData("NegotiatePosition")]
    [InlineData("Shortcut")]
    public async Task A_menus_design_time_names_are_393_and_382(string name)
    {
        var printed = await Run($"Dim o As Object, v\nSet o = Text1\nOn Error Resume Next\nv = o.{name}\nDebug.Print Err.Number\n"
            + $"Err.Clear\no.{name} = 1\nDebug.Print Err.Number\nErr.Clear\no.{name}\nDebug.Print Err.Number", "Menu");

        printed.Select(value => value.Value?.ToString()).Should().Equal("393", "382", "438");
    }

    [AvaloniaFact]
    public async Task Known_member_read_is_untrappable_on_main_too()
    {
        var act = () => Run("Dim o As Object, v\nSet o = Text1\nOn Error Resume Next\nv = o.LinkItem\nDebug.Print Err.Number");
        await act.Should().ThrowAsync<Exception>().WithMessage("*LinkItem*");
    }

    [AvaloniaFact]
    public async Task Implemented_properties_still_resolve()
    {
        var result = await Run("Dim o As Object\nSet o = Text1\no.Text = \"hello\"\nDebug.Print o.Text\nDebug.Print o.Name");
        result.Select(v => v.Value?.ToString()).Should().Equal("hello", "Text1");
    }

    [AvaloniaFact]
    public async Task Hidden_AddItem_still_runs()
    {
        var result = await Run("Dim o As Object\nSet o = Text1\no.AddItem \"hello\"\nDebug.Print o.List(0)", "ListBox");
        result.Single().Value?.ToString().Should().Be("hello");
    }
}
