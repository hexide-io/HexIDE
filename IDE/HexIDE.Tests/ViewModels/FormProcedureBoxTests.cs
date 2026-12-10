using Avalonia.Threading;
using HexIDE.Bookmarks;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Lsp.Messages;
using HexIDE.Projects;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.VisualDesigner;

namespace HexIDE.Tests.ViewModels;

public class FormProcedureBoxTests : IClassFixture<Vb6FormatFixture>
{
    private const string UnloadDeclaration = "Private Sub Form_Unload(Cancel As Integer)";
    private const string UnloadBody = "    ' Existing handler";

    private static FormDefinition NewForm() =>
        FormDefinition.NewForm(new ProjectDefinition(VBProjectType.EXE, "Project1"), FormComponentClass.Instance, "Form1");

    private static FormDefinition FormWithUnload()
    {
        var form = NewForm();
        form.UpdateCode(form.Code + UnloadDeclaration + "\r\n" + UnloadBody + "\r\nEnd Sub\r\n");
        return form;
    }

    private static CodeEditorViewModel Open(FormDefinition form, ILspClient? lsp = null, IEventBus? bus = null) =>
        new CodeEditorViewModel(
            Substitute.For<IWindowManager>(), Substitute.For<IEditorService>(), Substitute.For<IProjectService>(),
            bus ?? new EventBus(), lsp ?? Substitute.For<ILspClient>(), Substitute.For<ISettingsService>(),
            Substitute.For<IStatusBarService>(), Substitute.For<IBookmarkService>(),
            Substitute.For<HexIDE.Debugging.IBreakpointService>(), Substitute.For<HexIDE.Runtime.Debugging.IDebugController>(),
            Substitute.For<HexIDE.Debugging.IRunScope>(), Substitute.For<ILocalizationService>()).Initialize(form);

    // The list and stubs were measured in VB6 SP6 on 2026-12-04: docs/vb6-fidelity-oracle/a-forms-procedure-box.md.
    [AvaloniaFact]
    public void The_Procedure_box_lists_all_form_events_in_VB6_order()
    {
        using var vm = Open(NewForm());

        vm.SelectedObject = "Form";

        vm.ProcedureNames.Should().Equal(
            "Activate", "Click", "DblClick", "Deactivate", "DragDrop", "DragOver", "GotFocus", "Initialize",
            "KeyDown", "KeyPress", "KeyUp", "LinkClose", "LinkError", "LinkExecute", "LinkOpen", "Load", "LostFocus",
            "MouseDown", "MouseMove", "MouseUp", "OLECompleteDrag", "OLEDragDrop", "OLEDragOver", "OLEGiveFeedback",
            "OLESetData", "OLEStartDrag", "Paint", "QueryUnload", "Resize", "Terminate", "Unload");
    }

    [AvaloniaTheory]
    [InlineData("Activate", "")]
    [InlineData("Click", "")]
    [InlineData("DblClick", "")]
    [InlineData("Deactivate", "")]
    [InlineData("DragDrop", "Source As Control, X As Single, Y As Single")]
    [InlineData("DragOver", "Source As Control, X As Single, Y As Single, State As Integer")]
    [InlineData("GotFocus", "")]
    [InlineData("Initialize", "")]
    [InlineData("KeyDown", "KeyCode As Integer, Shift As Integer")]
    [InlineData("KeyPress", "KeyAscii As Integer")]
    [InlineData("KeyUp", "KeyCode As Integer, Shift As Integer")]
    [InlineData("LinkClose", "")]
    [InlineData("LinkError", "LinkErr As Integer")]
    [InlineData("LinkExecute", "CmdStr As String, Cancel As Integer")]
    [InlineData("LinkOpen", "Cancel As Integer")]
    [InlineData("Load", "")]
    [InlineData("LostFocus", "")]
    [InlineData("MouseDown", "Button As Integer, Shift As Integer, X As Single, Y As Single")]
    [InlineData("MouseMove", "Button As Integer, Shift As Integer, X As Single, Y As Single")]
    [InlineData("MouseUp", "Button As Integer, Shift As Integer, X As Single, Y As Single")]
    [InlineData("OLECompleteDrag", "Effect As Long")]
    [InlineData("OLEDragDrop", "Data As DataObject, Effect As Long, Button As Integer, Shift As Integer, X As Single, Y As Single")]
    [InlineData("OLEDragOver", "Data As DataObject, Effect As Long, Button As Integer, Shift As Integer, X As Single, Y As Single, State As Integer")]
    [InlineData("OLEGiveFeedback", "Effect As Long, DefaultCursors As Boolean")]
    [InlineData("OLESetData", "Data As DataObject, DataFormat As Integer")]
    [InlineData("OLEStartDrag", "Data As DataObject, AllowedEffects As Long")]
    [InlineData("Paint", "")]
    [InlineData("QueryUnload", "Cancel As Integer, UnloadMode As Integer")]
    [InlineData("Resize", "")]
    [InlineData("Terminate", "")]
    [InlineData("Unload", "Cancel As Integer")]
    public void Choosing_a_form_event_writes_the_measured_stub(string eventName, string arguments)
    {
        using var vm = Open(NewForm());
        var before = vm.Document.Text;
        vm.SelectedObject = "Form";

        // Undo the Object box's automatic Form_Load so the Procedure box starts without a handler.
        vm.Document.UndoStack.Undo();
        vm.Document.Text.Should().Be(before);
        vm.SelectedProcedure = null;

        vm.ProcedureNames.Should().Contain(eventName);
        vm.SelectedProcedure = eventName;

        vm.Document.Text.ReplaceLineEndings("\r\n").Should().EndWith(
            $"Private Sub Form_{eventName}({arguments})\r\n\r\nEnd Sub\r\n");
    }

    // The Form_Unload row in the event-procedure placement probe (hexide-io/HexIDE#6336).
    [AvaloniaFact]
    public async Task The_boxes_follow_the_caret_into_Form_Unload()
    {
        var lsp = Substitute.For<ILspClient>();
        using var vm = Open(FormWithUnload(), lsp);
        var before = vm.Document.Text;
        var start = vm.Document.GetLineByOffset(before.IndexOf(UnloadDeclaration, StringComparison.Ordinal)).LineNumber - 1;
        var range = new HexIDE.Lsp.Messages.Range(new Position(start, 0), new Position(start + 2, 7));
        lsp.IsRunning.Returns(true);
        lsp.RequestDocumentSymbolsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(
            [new DocumentSymbol("Form_Unload", SymbolKind.Method, range, range)]);
        await vm.RefreshSymbolsAsync();
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

        var body = before.IndexOf(UnloadBody, StringComparison.Ordinal);
        vm.CaretOffset = body;

        vm.SelectedObject.Should().Be("Form");
        vm.SelectedProcedure.Should().Be("Unload");
        vm.CaretOffset.Should().Be(body);
        vm.Document.Text.Should().Be(before);
    }

    // The Object box's rule, measured for a TextBox in #6261: the first existing handler by event name. Not measured
    // for a form; this applies it.
    [AvaloniaFact]
    public void Choosing_Form_in_the_Object_box_opens_its_existing_Unload_handler()
    {
        using var vm = Open(FormWithUnload());
        var before = vm.Document.Text;

        vm.SelectedObject = "Form";

        vm.SelectedProcedure.Should().Be("Unload");
        vm.Document.Text.Should().Be(before);
    }

    [AvaloniaFact]
    public void A_UserControls_Procedure_box_keeps_its_own_events()
    {
        var control = FormDefinition.NewDesignerHalf(new ProjectDefinition(VBProjectType.EXE, "Project1"),
            UserControlRootClass.Instance, "UserControl1", "VB.UserControl");
        using var vm = Open(control);

        vm.SelectedObject = "UserControl";

        vm.ProcedureNames.Should().Equal(
            "AccessKeyPress", "AmbientChanged", "AsyncReadComplete", "AsyncReadProgress", "Click", "DblClick", "DragDrop",
            "DragOver", "EnterFocus", "ExitFocus", "GetDataMember", "GotFocus", "Hide", "HitTest", "Initialize",
            "InitProperties", "KeyDown", "KeyPress", "KeyUp", "LostFocus", "MouseDown", "MouseMove", "MouseUp",
            "OLECompleteDrag", "OLEDragDrop", "OLEDragOver", "OLEGiveFeedback", "OLESetData", "OLEStartDrag", "Paint",
            "ReadProperties", "Resize", "Show", "Terminate", "WriteProperties");
    }

    [AvaloniaFact]
    public async Task The_form_designers_double_click_request_still_writes_Form_Load()
    {
        var form = NewForm();
        var bus = new EventBus();
        var localization = Substitute.For<ILocalizationService>();
        var toolbox = new ToolBoxToolViewModel(Substitute.For<IDocumentDockService>(), InBoxRegistry.Create(), localization);
        using var designer = new FormEditViewModel(toolbox, bus, Substitute.For<IProjectService>(),
            Substitute.For<IEditorService>(), Substitute.For<IWindowManager>(), Substitute.For<ISettingsService>(),
            localization).Initialize(form);
        using var vm = Open(form, bus: bus);
        var raised = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var subscription = bus.Subscribe<CreateOrNavigateToSubEvent>(_ => raised.SetResult());

        var root = designer.Form.Instance.BaseClass;
        designer.RequestCode(designer.RootDoubleClickProcedure, root.Name, root.DesignerDoubleClickEvent);
        await raised.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        vm.Document.Text.ReplaceLineEndings("\r\n").Should().EndWith("Private Sub Form_Load()\r\n\r\nEnd Sub\r\n");
    }
}
