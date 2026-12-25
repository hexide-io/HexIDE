using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Controls;
using HexIDE.Controls.TextEditing;
using HexIDE.Automation;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using HexIDE.IDE;
using HexIDE.Bookmarks;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.Forms.Views;
using HexIDE.Lsp.Messages;
using HexIDE.Projects;
using HexIDE.Debugging;
using HexIDE.Runtime.Debugging;
using HexIDE.Lsp;
using HexIDE.Runtime.Components;
using HexIDE.Localization;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.VisualDesigner;

namespace HexIDE.Integration.Tests.Views;

/// <summary>
/// A double click on a designer's background writes the root's own event: a form's Form_Load (#1532), a UserControl's
/// UserControl_Initialize and a PropertyPage's PropertyPage_SelectionChanged (#1632). The designer wrote Form_Load for all
/// three. Measured in VB6's IDE on the oracle guest's console, on the release build and on SP6 alike (the oracle's "A
/// UserControl's and a PropertyPage's own events").
/// </summary>
public class RootDoubleClickTests
{
    private sealed class NullSink : IDeserializeErrorSink { public void LogError(string _) { } }

    private static FormEditViewModel Open(string kind, string name, string control = "", IEventBus? bus = null, IEditorService? editors = null, string code = "")
    {
        var file = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"),
            $"VERSION 5.00\r\nBegin VB.{kind} {name} \r\n   ClientHeight    =   3600\r\n   ClientLeft      =   0\r\n"
          + $"   ClientTop       =   0\r\n   ClientWidth     =   4800\r\n{control}End\r\nAttribute VB_Name = \"{name}\"\r\n{code}", new NullSink())!;
        var localization = Substitute.For<ILocalizationService>();
        localization.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>());
        var toolbox = new ToolBoxToolViewModel(Substitute.For<IDocumentDockService>(), InBoxRegistry.Create(), localization);
        return new FormEditViewModel(toolbox, bus ?? Substitute.For<IEventBus>(), Substitute.For<HexIDE.Projects.IProjectService>(),
            editors!, null!, Substitute.For<ISettingsService>(), localization).Initialize(file);
    }

    [AvaloniaTheory]
    [InlineData("Form", "Form1", "Form_Load")]
    [InlineData("UserControl", "UserControl1", "UserControl_Initialize")]
    [InlineData("PropertyPage", "PropertyPage1", "PropertyPage_SelectionChanged")]
    public void A_double_click_on_the_background_writes_the_roots_own_event(string kind, string name, string procedure) =>
        Open(kind, name).RootDoubleClickProcedure.Should().Be(procedure);

    // Measured in VB6 SP6: https://github.com/hexide-io/HexIDE/issues/5887#issuecomment-7268948373
    [AvaloniaTheory]
    [InlineData("Form", "Form1", "Form")]
    [InlineData("UserControl", "UserControl1", "UserControl")]
    [InlineData("PropertyPage", "PropertyPage1", "PropertyPage")]
    [InlineData("MDIForm", "MDIForm1", "MDIForm")]
    public void The_object_box_lists_a_root_by_its_kind(string kind, string name, string listed)
    {
        using var designer = Open(kind, name);
        using var editor = Editor(designer, new EventBus());
        editor.ObjectNames[1].Should().Be(listed);
        editor.ObjectNames.Should().NotContain(name);
    }

    // No MDIForm row: its Procedure box lists no events yet, and VB6's list for it isn't measured (#5313).
    [AvaloniaTheory]
    [InlineData("Form", "Form1", "Load", "Form_Load")]
    [InlineData("UserControl", "UserControl1", "Initialize", "UserControl_Initialize")]
    [InlineData("PropertyPage", "PropertyPage1", "SelectionChanged", "PropertyPage_SelectionChanged")]
    public void Choosing_a_roots_event_writes_its_kinds_procedure(string kind, string name, string eventName, string procedure)
    {
        using var designer = Open(kind, name);
        using var editor = Editor(designer, new EventBus());
        editor.SelectedObject = editor.ObjectNames[1];
        editor.ProcedureNames.Should().Contain(eventName);
        editor.SelectedProcedure = eventName;
        editor.Document.Text.Should().Contain($"Private Sub {procedure}(");
    }

    // Measured with the real pointer on VB6 SP6, oracle PR #4460 (#4411).
    [AvaloniaTheory]
    [InlineData("TextBox", "Text1", "Text1_Change")]
    [InlineData("Frame", "Frame1", "Frame1_DragDrop")]
    [InlineData("Shape", "Shape1", null)]
    public void A_control_double_click_uses_its_declared_event(string kind, string name, string? procedure)
    {
        var designer = Open("Form", "Form1", $"Begin VB.{kind} {name}\r\nEnd\r\n");
        designer.ControlDoubleClickProcedure(designer.AllComponents.Single(c => c.Name == name)).Should().Be(procedure);
    }

    [AvaloniaFact]
    public void A_Frame_DragDrop_stub_has_the_measured_arguments()
    {
        var designer = Open("Form", "Form1", "Begin VB.Frame Frame1\r\nEnd\r\n");
        var bus = new EventBus();
        using var editor = new CodeEditorViewModel(Substitute.For<IWindowManager>(), Substitute.For<IEditorService>(),
            Substitute.For<IProjectService>(), bus, Substitute.For<ILspClient>(), Substitute.For<ISettingsService>(),
            Substitute.For<IStatusBarService>(), Substitute.For<IBookmarkService>(), Substitute.For<IBreakpointService>(),
            Substitute.For<IDebugController>(), new RunScope(), Substitute.For<ILocalizationService>())
            .Initialize(designer.FormDefinition!);
        bus.Publish(new CreateOrNavigateToSubEvent(designer.FormDefinition!, "Frame1_DragDrop", "Frame1", "DragDrop"));
        editor.Document.Text.ReplaceLineEndings("\n").Should().Contain("Private Sub Frame1_DragDrop(Source As Control, X As Single, Y As Single)\n\nEnd Sub");
    }

    [AvaloniaTheory]
    [InlineData("Drive", "Change", 315)]
    [InlineData("Dir", "Change", 315)]
    [InlineData("File", "Click", 480)]
    public async Task Double_clicking_a_filesystem_list_box_in_the_designer_writes_its_handler(string name, string eventName, int height)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var bus = new EventBus();
        var editors = Substitute.For<IEditorService>();
        var header = $"Private Sub {name}1_{eventName}()";
        using var designer = Open("Form", "Form1",
            $"Begin VB.{name}ListBox {name}1\r\n   Left = 480\r\n   Top = 480\r\n   Width = 1215\r\n   Height = {height}\r\nEnd\r\n", bus, editors);
        using var editor = Editor(designer, bus);
        var view = new FormEditView { DataContext = designer };
        var window = new Window { Content = view, Width = 800, Height = 600 };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var item = view.GetVisualDescendants().OfType<ControlItem>().Single();
            // Hit testing uses the rendered frame. Give the headless window its first frame before clicking.
            using var frame = window.CaptureRenderedFrame();
            frame.Should().NotBeNull();
            var click = await UiAutomationDriver.FinishAsync(await UiAutomationDriver.InteractAsync(item, "click", "double"));
            click.Success.Should().BeTrue(click.Error);
            for (var attempt = 0; attempt < 100 && !editor.Document.Text.Contains(header); attempt++)
                await Task.Delay(10, cancellationToken);
            editors.Received().EditCode(designer.FormDefinition);
            editor.Document.Text.ReplaceLineEndings("\n").Should().Contain(header + "\n\nEnd Sub");
        }
        finally { window.Close(); }
    }

    // #8356: the press on the face captures the pointer for the selection rectangle, which took the double tap away from the
    // face's own handler. So this presses the pointer, where raising the event on the face would pass without the fix.
    [AvaloniaTheory]
    [InlineData("Form", "Form1", "Form_Load", 1)]
    [InlineData("Form", "Form1", "Form_Load", 1.5)]
    [InlineData("UserControl", "UserControl1", "UserControl_Initialize", 1)]
    [InlineData("PropertyPage", "PropertyPage1", "PropertyPage_SelectionChanged", 1)]
    public async Task Double_clicking_the_empty_face_opens_the_roots_own_event(string kind, string name, string procedure, double scaling)
    {
        var bus = new EventBus();
        var editors = Substitute.For<IEditorService>();
        using var designer = Open(kind, name, bus: bus, editors: editors);
        using var editor = Editor(designer, bus);
        await PressTwice(designer, scaling, view => (view.FindControl<Border>("GridPatternBorder")!, "120,90 double"));

        for (var attempt = 0; attempt < 100 && !editor.Document.Text.Contains(procedure); attempt++)
            await Task.Delay(10, TestContext.Current.CancellationToken);
        editors.Received(1).EditCode(designer.FormDefinition);
        editor.Document.Text.ReplaceLineEndings("\n").Should().Contain($"Private Sub {procedure}()\n\nEnd Sub");
    }

    // Measured in VB6 SP6 (#8356): the first event procedure there is, by name, comes before the default one, and nothing is added.
    [AvaloniaTheory]
    [InlineData("Form", "Form_Load", "Form_Load")]
    [InlineData("Form", "Form_Unload", "Form_Unload")]
    [InlineData("Form", "Form_Unload Form_Activate", "Form_Activate")]
    [InlineData("Form", "Form_Load Form_Activate", "Form_Activate")]
    [InlineData("Text1", "Text1_KeyPress", "Text1_KeyPress")]
    [InlineData("Text1", "Text1_KeyUp Text1_KeyDown", "Text1_KeyDown")]
    public async Task A_double_click_goes_to_the_first_event_procedure_there_is(string clicked, string existing, string opened)
    {
        var bus = new EventBus();
        using var designer = Open("Form", "Form1", "Begin VB.TextBox Text1\r\nEnd\r\n", bus, Substitute.For<IEditorService>(),
            code: string.Concat(existing.Split(' ').Select(p => $"Private Sub {p}()\r\n    Beep\r\nEnd Sub\r\n")));
        using var editor = Editor(designer, bus);
        var before = editor.Document.Text;
        var expected = before.IndexOf($"Sub {opened}()", StringComparison.Ordinal) + $"Sub {opened}()\r\n".Length;

        if (clicked == "Form") designer.RequestCode(designer.RootDoubleClickProcedure, "Form", "Load");
        else designer.RequestControlDoubleClickCode(designer.AllComponents.Single(c => c.Name == clicked));
        for (var attempt = 0; attempt < 100 && editor.CaretOffset != expected; attempt++)
            await Task.Delay(10, TestContext.Current.CancellationToken);

        editor.CaretOffset.Should().Be(expected);
        editor.Document.Text.Should().Be(before);
    }

    // Measured in VB6 SP6 (#8356): the caption in the designer opens nothing. A single click never did.
    [AvaloniaTheory]
    [InlineData("caption", "60,12 double")]
    [InlineData("face", "120,90")]
    public async Task Pressing_the_caption_twice_or_the_face_once_opens_no_code(string part, string press)
    {
        var editors = Substitute.For<IEditorService>();
        using var designer = Open("Form", "Form1", editors: editors);
        await PressTwice(designer, 1, view => (view.FindControl<Control>(part == "caption" ? "FormContainer" : "GridPatternBorder")!, press));
        editors.DidNotReceive().EditCode(Arg.Any<FormDefinition>());
    }

    private static async Task PressTwice(FormEditViewModel designer, double scaling, Func<FormEditView, (Control Target, string Press)> where)
    {
        var view = new FormEditView { DataContext = designer };
        var window = new Window { Content = view, Width = 800, Height = 600 };
        if (scaling != 1) window.SetRenderScaling(scaling);
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            // Hit testing uses the rendered frame. Give the headless window its first frame before clicking.
            using var frame = window.CaptureRenderedFrame();
            var (target, press) = where(view);
            var click = await UiAutomationDriver.FinishAsync(await UiAutomationDriver.InteractAsync(target, "click", press));
            click.Success.Should().BeTrue(click.Error);
            Dispatcher.UIThread.RunJobs();
        }
        finally { window.Close(); }
    }

    // The stubs VB6 SP6 wrote for File1, from the oracle's "The VB library's FileListBox class".
    [AvaloniaTheory]
    [InlineData("Validate", "Cancel As Boolean")]
    [InlineData("OLEDragOver", "Data As DataObject, Effect As Long, Button As Integer, Shift As Integer, X As Single, Y As Single, State As Integer")]
    public void A_FileListBox_stub_has_the_measured_arguments_and_empty_body(string name, string arguments)
    {
        var bus = new EventBus();
        using var designer = Open("Form", "Form1", "Begin VB.FileListBox File1\r\nEnd\r\n");
        using var editor = Editor(designer, bus);
        editor.ObjectNames.Should().Contain("File1");
        editor.SelectedObject = "File1";
        editor.ProcedureNames.Should().Contain(name);
        bus.Publish(new CreateOrNavigateToSubEvent(designer.FormDefinition!, $"File1_{name}", "File1", name));
        editor.Document.Text.ReplaceLineEndings("\n").Should().Contain($"Private Sub File1_{name}({arguments})\n\nEnd Sub");
    }

    // Measured in VB6 SP6 (#164, oracle PR #6278).
    [AvaloniaTheory]
    [InlineData("Dir", "MouseDown", "Button As Integer, Shift As Integer, X As Single, Y As Single")]
    [InlineData("Drive", "Validate", "Cancel As Boolean")]
    public void A_filesystem_list_box_stub_has_the_measured_arguments_and_empty_body(string name, string eventName, string arguments)
    {
        var bus = new EventBus();
        var control = name + "1";
        using var designer = Open("Form", "Form1", $"Begin VB.{name}ListBox {control}\r\nEnd\r\n");
        using var editor = Editor(designer, bus);
        editor.ObjectNames.Should().Contain(control);
        editor.SelectedObject = control;
        editor.ProcedureNames.Should().Contain(eventName);
        bus.Publish(new CreateOrNavigateToSubEvent(designer.FormDefinition!, $"{control}_{eventName}", control, eventName));
        editor.Document.Text.ReplaceLineEndings("\n").Should().Contain($"Private Sub {control}_{eventName}({arguments})\n\nEnd Sub");
    }

    [AvaloniaFact]
    public async Task A_TextBox_double_tap_routes_to_Change()
    {
        var bus = new EventBus();
        var editors = Substitute.For<IEditorService>();
        using var designer = Open("Form", "Form1", "Begin VB.TextBox Text1\r\nEnd\r\n", bus, editors);
        CreateOrNavigateToSubEvent? request = null;
        using var subscription = bus.Subscribe<CreateOrNavigateToSubEvent>(e => request = e);
        var view = new FormEditView { DataContext = designer };
        var window = new Window { Content = view, Width = 800, Height = 600 };
        try
        {
            window.Show();
            window.UpdateLayout();
            var item = view.GetVisualDescendants().OfType<ControlItem>().Single();
            item.RaiseEvent(new TappedEventArgs(InputElement.DoubleTappedEvent,
                new PointerEventArgs(InputElement.PointerPressedEvent, item, new Pointer(1, PointerType.Mouse, true),
                    item, default, 0, default, KeyModifiers.None)));
            for (var i = 0; i < 100 && request is null; i++)
                await Task.Delay(10, TestContext.Current.CancellationToken);
            editors.Received().EditCode(designer.FormDefinition);
            request.Should().NotBeNull();
            request!.Sub.Should().Be("Text1_Change");
        }
        finally { window.Close(); }
    }

    private static CodeEditorViewModel Editor(FormEditViewModel designer, EventBus bus, ILspClient? lsp = null)
    {
        var settings = Substitute.For<ISettingsService>();
        settings.TabWidth.Returns(4);
        return new CodeEditorViewModel(Substitute.For<IWindowManager>(), Substitute.For<IEditorService>(),
            Substitute.For<IProjectService>(), bus, lsp ?? Substitute.For<ILspClient>(), settings,
            Substitute.For<IStatusBarService>(), Substitute.For<IBookmarkService>(), Substitute.For<IBreakpointService>(),
            Substitute.For<IDebugController>(), new RunScope(), Substitute.For<ILocalizationService>())
            .Initialize(designer.FormDefinition!);
    }

    // The selections and absence of a stub were measured in VB6 SP6 (oracle PR #4460).
    [AvaloniaTheory]
    [InlineData("Shape", "Shape1")]
    [InlineData("Line", "Line1")]
    public async Task Eventless_control_double_tap_opens_declarations(string kind, string name)
    {
        var bus = new EventBus();
        var editors = Substitute.For<IEditorService>();
        using var designer = Open("Form", "Form1", $"Begin VB.{kind} {name}\r\nEnd\r\n", bus, editors,
            "Option Explicit\r\nPrivate Sub Existing()\r\nEnd Sub\r\n");
        using var editor = Editor(designer, bus);
        var before = editor.Document.Text;
        editor.CaretOffset = before.Length;
        var view = new FormEditView { DataContext = designer };
        var window = new Window { Content = view, Width = 800, Height = 600 };
        try
        {
            window.Show();
            window.UpdateLayout();
            var item = view.GetVisualDescendants().OfType<ControlItem>().Single();
            item.RaiseEvent(new TappedEventArgs(InputElement.DoubleTappedEvent,
                new PointerEventArgs(InputElement.PointerPressedEvent, item, new Pointer(1, PointerType.Mouse, true),
                    item, default, 0, default, KeyModifiers.None)));
            for (var i = 0; i < 100 && editor.SelectedProcedure != "(Declarations)"; i++)
                await Task.Delay(10, TestContext.Current.CancellationToken);
            editors.Received().EditCode(designer.FormDefinition);
            editor.SelectedObject.Should().Be("(General)");
            editor.SelectedProcedure.Should().Be("(Declarations)");
            editor.CaretOffset.Should().Be(before.IndexOf("Option Explicit", StringComparison.Ordinal));
            editor.Document.Text.Should().Be(before);
            editor.IsModified.Should().BeFalse();
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Choosing_declarations_moves_to_the_start_of_code()
    {
        var bus = new EventBus();
        using var designer = Open("Form", "Form1", code: "Option Explicit\r\nPrivate Sub Existing()\r\nEnd Sub\r\n");
        using var editor = Editor(designer, bus);
        editor.CaretOffset = editor.Document.TextLength;
        editor.SelectedProcedure = "(Declarations)";
        editor.CaretOffset.Should().Be(editor.Document.Text.IndexOf("Option Explicit", StringComparison.Ordinal));
    }

    [AvaloniaFact]
    public async Task CommandButton_double_tap_creates_and_navigates_to_Click()
    {
        var bus = new EventBus();
        using var designer = Open("Form", "Form1", "Begin VB.CommandButton Command1\r\nEnd\r\n", bus,
            Substitute.For<IEditorService>());
        using var editor = Editor(designer, bus);
        var view = new FormEditView { DataContext = designer };
        var window = new Window { Content = view, Width = 800, Height = 600 };
        try
        {
            window.Show();
            window.UpdateLayout();
            var item = view.GetVisualDescendants().OfType<ControlItem>().Single();
            item.RaiseEvent(new TappedEventArgs(InputElement.DoubleTappedEvent,
                new PointerEventArgs(InputElement.PointerPressedEvent, item, new Pointer(1, PointerType.Mouse, true),
                    item, default, 0, default, KeyModifiers.None)));
            for (var i = 0; i < 100 && !editor.Document.Text.Contains("Private Sub Command1_Click()", StringComparison.Ordinal); i++)
                await Task.Delay(10, TestContext.Current.CancellationToken);
            editor.Document.Text.ReplaceLineEndings("\n").Should().Contain("Private Sub Command1_Click()\n\nEnd Sub");
            var end = editor.Document.GetLineByOffset(editor.Document.Text.IndexOf("End Sub", StringComparison.Ordinal));
            editor.CaretOffset.Should().Be(editor.Document.GetLineByNumber(end.LineNumber - 1).Offset);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData("(Declarations)")]
    [InlineData("Existing")]
    public async Task Symbol_refresh_preserves_the_caret_and_its_current_procedure(string procedure)
    {
        var bus = new EventBus();
        var lsp = Substitute.For<ILspClient>();
        lsp.IsRunning.Returns(true);
        using var designer = Open("Form", "Form1", code:
            "Option Explicit\r\nPrivate Sub Existing()\r\n    ' body\r\nEnd Sub\r\n");
        using var editor = Editor(designer, bus, lsp);
        var line = editor.Document.GetLineByOffset(editor.Document.Text.IndexOf("Private Sub", StringComparison.Ordinal)).LineNumber - 1;
        var range = new HexIDE.Lsp.Messages.Range(new Position(line, 0), new Position(line + 2, 7));
        var symbol = new DocumentSymbol("Existing", SymbolKind.Method, range, range);
        lsp.RequestDocumentSymbolsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns([symbol]);
        var view = new CodeEditorView { DataContext = editor };
        var window = new Window { Content = view, Width = 800, Height = 600 };
        try
        {
            window.Show();
            window.UpdateLayout();
            await editor.RefreshSymbolsAsync();
            Dispatcher.UIThread.RunJobs();
            var combo = view.FindControl<ComboBox>("ProcedureCombo")!;
            combo.SelectedItem = procedure;
            editor.SelectedProcedure.Should().Be(procedure);
            var caret = editor.Document.Text.IndexOf("' body", StringComparison.Ordinal) + 6;
            editor.CaretOffset = caret;
            var before = editor.Document.Text;
            var rebuilds = 0;
            var selectionDroppedDuringClear = false;
            editor.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(editor.SelectedProcedure) && editor.SelectedProcedure is null)
                    selectionDroppedDuringClear = editor.ProcedureNames.Count == 0;
            };
            editor.ProcedureNames.CollectionChanged += (_, _) => rebuilds++;

            lsp.DiagnosticsPublished += Raise.Event<EventHandler<PublishDiagnosticsParams>>(
                lsp, new PublishDiagnosticsParams(editor.GetDocumentUriPublic(), []));
            for (var i = 0; i < 100 && rebuilds == 0; i++)
                await Task.Delay(10, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            rebuilds.Should().BeGreaterThan(0);
            selectionDroppedDuringClear.Should().BeTrue();
            editor.CaretOffset.Should().Be(caret);
            editor.Document.Text.Should().Be(before);
            editor.IsModified.Should().BeFalse();
            editor.SelectedProcedure.Should().Be("Existing");
            combo.SelectedItem.Should().Be("Existing");
        }
        finally { window.Close(); }
    }

    private const string DropdownControls = "Begin VB.TextBox Text1\r\nEnd\r\n"
        + "Begin VB.Frame Frame1\r\nEnd\r\nBegin VB.CommandButton Command1\r\nEnd\r\n";

    // Closed-box arrow keys measured in VB6 SP6's IDE (#6298, oracle PR #6319).
    [AvaloniaTheory]
    [InlineData(1, false)]
    [InlineData(3, false)]
    [InlineData(3, true)]
    public void Object_box_Down_opens_and_moves_without_choosing(int downs, bool escape)
    {
        using var designer = Open("Form", "Form1", DropdownControls);
        using var editor = Editor(designer, new EventBus());
        var view = new CodeEditorView { DataContext = editor };
        var window = new Window { Content = view, Width = 800, Height = 600 };
        try
        {
            window.Show();
            window.UpdateLayout();
            var combo = view.FindControl<ComboBox>("ObjectCombo")!;
            combo.Focus().Should().BeTrue();
            editor.SelectedObject.Should().Be("(General)");
            var before = editor.Document.Text;

            for (var i = 0; i < downs; i++)
                PressDropdownKey(window, Key.Down, PhysicalKey.ArrowDown);
            if (escape)
                PressDropdownKey(window, Key.Escape, PhysicalKey.Escape);

            using var scope = new AwesomeAssertions.Execution.AssertionScope();
            combo.IsDropDownOpen.Should().Be(!escape);
            editor.SelectedObject.Should().Be("(General)");
            editor.Document.Text.Should().Be(before);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Object_box_Enter_chooses_the_highlight_and_writes_one_stub()
    {
        using var designer = Open("Form", "Form1", DropdownControls);
        using var editor = Editor(designer, new EventBus());
        var view = new CodeEditorView { DataContext = editor };
        var window = new Window { Content = view, Width = 800, Height = 600 };
        try
        {
            window.Show();
            window.UpdateLayout();
            var combo = view.FindControl<ComboBox>("ObjectCombo")!;
            combo.Focus().Should().BeTrue();
            editor.SelectedObject.Should().Be("(General)");
            var expected = editor.ObjectNames[2];
            var handler = expected == "Form"
                ? designer.RootDoubleClickProcedure
                : designer.ControlDoubleClickProcedure(designer.AllComponents.Single(c => c.Name == expected));

            for (var i = 0; i < 3; i++)
                PressDropdownKey(window, Key.Down, PhysicalKey.ArrowDown);
            PressDropdownKey(window, Key.Enter, PhysicalKey.Enter);

            using var scope = new AwesomeAssertions.Execution.AssertionScope();
            combo.IsDropDownOpen.Should().BeFalse();
            editor.SelectedObject.Should().Be(expected);
            editor.Document.Text.ReplaceLineEndings("\n").Split('\n')
                .Where(line => line.StartsWith("Private Sub ", StringComparison.Ordinal))
                .Should().SatisfyRespectively(line => line.Should().StartWith($"Private Sub {handler}("));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Object_box_Up_does_nothing_when_closed()
    {
        using var designer = Open("Form", "Form1", DropdownControls);
        using var editor = Editor(designer, new EventBus());
        var view = new CodeEditorView { DataContext = editor };
        var window = new Window { Content = view, Width = 800, Height = 600 };
        try
        {
            window.Show();
            window.UpdateLayout();
            var combo = view.FindControl<ComboBox>("ObjectCombo")!;
            combo.SetCurrentValue(ComboBox.SelectedItemProperty, "Text1");
            editor.SelectedObject.Should().Be("Text1");
            editor.Document.Text.Should().Contain("Private Sub Text1_Change()");
            var before = editor.Document.Text;
            combo.Focus().Should().BeTrue();

            PressDropdownKey(window, Key.Up, PhysicalKey.ArrowUp);
            PressDropdownKey(window, Key.Up, PhysicalKey.ArrowUp);

            using var scope = new AwesomeAssertions.Execution.AssertionScope();
            combo.IsDropDownOpen.Should().BeFalse();
            editor.SelectedObject.Should().Be("Text1");
            editor.Document.Text.Should().Be(before);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Procedure_box_Down_opens_and_moves_without_choosing()
    {
        using var designer = Open("Form", "Form1", "Begin VB.TextBox Text1\r\nEnd\r\n",
            code: "Private Sub Text1_Change()\r\n    ' body\r\nEnd Sub\r\n");
        using var editor = Editor(designer, new EventBus());
        var view = new CodeEditorView { DataContext = editor };
        var window = new Window { Content = view, Width = 800, Height = 600 };
        try
        {
            window.Show();
            window.UpdateLayout();
            view.FindControl<ComboBox>("ObjectCombo")!.SetCurrentValue(ComboBox.SelectedItemProperty, "Text1");
            var before = editor.Document.Text;
            editor.CaretOffset = before.IndexOf("' body", StringComparison.Ordinal);
            editor.SelectedProcedure.Should().Be("Change");
            var combo = view.FindControl<ComboBox>("ProcedureCombo")!;
            combo.Focus().Should().BeTrue();

            PressDropdownKey(window, Key.Down, PhysicalKey.ArrowDown);
            PressDropdownKey(window, Key.Down, PhysicalKey.ArrowDown);

            using var scope = new AwesomeAssertions.Execution.AssertionScope();
            combo.IsDropDownOpen.Should().BeTrue();
            editor.SelectedProcedure.Should().Be("Change");
            editor.Document.Text.Should().Be(before);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Object_box_Alt_Down_still_opens_without_choosing()
    {
        using var designer = Open("Form", "Form1", DropdownControls);
        using var editor = Editor(designer, new EventBus());
        var view = new CodeEditorView { DataContext = editor };
        var window = new Window { Content = view, Width = 800, Height = 600 };
        try
        {
            window.Show();
            window.UpdateLayout();
            var combo = view.FindControl<ComboBox>("ObjectCombo")!;
            var before = editor.Document.Text;
            combo.Focus().Should().BeTrue();

            PressDropdownKey(window, Key.Down, PhysicalKey.ArrowDown, RawInputModifiers.Alt);

            combo.IsDropDownOpen.Should().BeTrue();
            editor.SelectedObject.Should().Be("(General)");
            editor.Document.Text.Should().Be(before);
        }
        finally { window.Close(); }
    }

    private const string WheelControls = "Begin VB.TextBox Text1\r\nEnd\r\nBegin VB.CommandButton Command1\r\nEnd\r\n";

    // VB6 SP6 measurements (#6298), docs/vb6-fidelity-oracle/code-window-boxes-wheel-and-other-roots.md.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Object_box_wheel_preserves_choices_when_closed(bool focused)
    {
        using var designer = Open("Form", "Form1", WheelControls);
        using var editor = Editor(designer, new EventBus());
        var view = new CodeEditorView { DataContext = editor };
        var window = new Window { Content = view, Width = 800, Height = 600 };
        try
        {
            window.Show();
            window.UpdateLayout();
            var combo = view.FindControl<ComboBox>("ObjectCombo")!;
            view.FindControl<ComboBox>("ProcedureCombo")!.SetCurrentValue(ComboBox.SelectedItemProperty, "(Declarations)");
            var focusTarget = focused ? (Control)combo : view.FindControl<TextEditor>("TextEditor")!.TextArea;
            focusTarget.Focus().Should().BeTrue();
            editor.SelectedObject.Should().Be("(General)");
            editor.SelectedProcedure.Should().Be("(Declarations)");

            AssertClosedBoxWheel(window, combo, editor, -1, -1, 1);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Procedure_box_wheel_preserves_choices_when_closed_and_focused()
    {
        using var designer = Open("Form", "Form1", WheelControls,
            code: "Private Sub Text1_Change()\r\n    ' body\r\nEnd Sub\r\n");
        using var editor = Editor(designer, new EventBus());
        var view = new CodeEditorView { DataContext = editor };
        var window = new Window { Content = view, Width = 800, Height = 600 };
        try
        {
            window.Show();
            window.UpdateLayout();
            view.FindControl<ComboBox>("ObjectCombo")!.SetCurrentValue(ComboBox.SelectedItemProperty, "Text1");
            editor.CaretOffset = editor.Document.Text.IndexOf("' body", StringComparison.Ordinal);
            var combo = view.FindControl<ComboBox>("ProcedureCombo")!;
            combo.Focus().Should().BeTrue();
            editor.SelectedObject.Should().Be("Text1");
            editor.SelectedProcedure.Should().Be("Change");

            AssertClosedBoxWheel(window, combo, editor, -1, -1);
        }
        finally { window.Close(); }
    }

    private static void AssertClosedBoxWheel(Window window, ComboBox combo, CodeEditorViewModel editor, params int[] notches)
    {
        combo.IsDropDownOpen.Should().BeFalse();
        var point = combo.TranslatePoint(new Point(combo.Bounds.Width / 2, combo.Bounds.Height / 2), window)!.Value;
        var selectedObject = editor.SelectedObject;
        var selectedProcedure = editor.SelectedProcedure;
        var before = editor.Document.Text;

        using var scope = new AwesomeAssertions.Execution.AssertionScope();
        for (var i = 0; i < notches.Length; i++)
        {
            window.MouseWheel(point, new Vector(0, notches[i]));
            combo.IsDropDownOpen.Should().BeFalse("the list should stay closed after notch {0}", i + 1);
            editor.SelectedObject.Should().Be(selectedObject, "the object should stay selected after notch {0}", i + 1);
            editor.SelectedProcedure.Should().Be(selectedProcedure, "the procedure should stay selected after notch {0}", i + 1);
            editor.Document.Text.Should().Be(before, "the code should stay unchanged after notch {0}", i + 1);
        }
    }

    private static void PressDropdownKey(Window window, Key key, PhysicalKey physicalKey,
        RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPress(key, modifiers, physicalKey, null);
        window.KeyRelease(key, modifiers, physicalKey, null);
        window.UpdateLayout();
    }
}
