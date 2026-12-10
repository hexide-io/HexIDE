using HexIDE.Bookmarks;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Projects;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Tests.ViewModels;

// VB6 SP6 IDE measurements: docs/vb6-fidelity-oracle/a-listviews-procedure-box-and-the-procedures-it-writes.md (#6261).
public class ActiveXEventStubTests : IClassFixture<Vb6FormatFixture>
{
    private const string BeforeLabelEdit = "Private Sub ListView1_BeforeLabelEdit(Cancel As Integer)";

    private sealed class NullSink : IDeserializeErrorSink
    {
        public void LogError(string _) { }
    }

    private static CodeEditorViewModel Open(string control = "ListView", string procedures = "", string properties = "")
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "Project1");
        var form = new FormDeserializer().Deserialize(project,
            "VERSION 5.00\r\nBegin VB.Form Form1\r\n" +
            $"   Begin MSComctlLib.{control} {control}1\r\n{properties}   End\r\n" +
            "End\r\nAttribute VB_Name = \"Form1\"\r\nOption Explicit\r\n" + procedures, new NullSink())!;
        return new CodeEditorViewModel(
            Substitute.For<IWindowManager>(), Substitute.For<IEditorService>(), Substitute.For<IProjectService>(),
            new EventBus(), Substitute.For<ILspClient>(), Substitute.For<ISettingsService>(),
            Substitute.For<IStatusBarService>(), Substitute.For<IBookmarkService>(),
            Substitute.For<HexIDE.Debugging.IBreakpointService>(), Substitute.For<HexIDE.Runtime.Debugging.IDebugController>(),
            Substitute.For<HexIDE.Debugging.IRunScope>(), Substitute.For<ILocalizationService>()).Initialize(form);
    }

    [AvaloniaFact]
    public void The_ListView_Procedure_box_lists_all_24_events_in_VB6_order()
    {
        using var vm = Open();

        vm.SelectedObject = "ListView1";

        vm.ProcedureNames.Should().Equal(
            "AfterLabelEdit", "BeforeLabelEdit", "Click", "ColumnClick", "DblClick", "DragDrop", "DragOver", "GotFocus",
            "ItemCheck", "ItemClick", "KeyDown", "KeyPress", "KeyUp", "LostFocus", "MouseDown", "MouseMove", "MouseUp",
            "OLECompleteDrag", "OLEDragDrop", "OLEDragOver", "OLEGiveFeedback", "OLESetData", "OLEStartDrag", "Validate");
    }

    [AvaloniaTheory]
    [InlineData("AfterLabelEdit", "Cancel As Integer, NewString As String")]
    [InlineData("ColumnClick", "ByVal ColumnHeader As MSComctlLib.ColumnHeader")]
    [InlineData("ItemCheck", "ByVal Item As MSComctlLib.ListItem")]
    [InlineData("ItemClick", "ByVal Item As MSComctlLib.ListItem")]
    [InlineData("DragDrop", "Source As Control, x As Single, y As Single")]
    [InlineData("MouseDown", "Button As Integer, Shift As Integer, x As Single, y As Single")]
    [InlineData("OLEDragDrop", "Data As MSComctlLib.DataObject, Effect As Long, Button As Integer, Shift As Integer, x As Single, y As Single")]
    [InlineData("OLEDragOver", "Data As MSComctlLib.DataObject, Effect As Long, Button As Integer, Shift As Integer, x As Single, y As Single, State As Integer")]
    [InlineData("OLEStartDrag", "Data As MSComctlLib.DataObject, AllowedEffects As Long")]
    [InlineData("Validate", "Cancel As Boolean")]
    public void Choosing_a_ListView_event_in_the_Procedure_box_writes_its_measured_declaration(string eventName, string arguments)
    {
        using var vm = Open(procedures: $"\r\n{BeforeLabelEdit}\r\nEnd Sub\r\n");
        vm.SelectedObject = "ListView1";

        vm.SelectedProcedure = eventName;

        var declaration = $"Private Sub ListView1_{eventName}({arguments})";
        vm.Document.Text.ReplaceLineEndings("\n").Should().Contain(declaration + "\n\nEnd Sub\n");
        vm.CaretOffset.Should().Be(vm.Document.Text.IndexOf(declaration, StringComparison.Ordinal) + declaration.Length + 2);
    }

    [AvaloniaFact]
    public void Choosing_ListView1_in_the_Object_box_writes_BeforeLabelEdit()
    {
        using var vm = Open();
        var before = vm.Document.Text.ReplaceLineEndings("\n");

        vm.SelectedObject = "ListView1";

        vm.Document.Text.ReplaceLineEndings("\n").Should().Be(before + $"\n{BeforeLabelEdit}\n\nEnd Sub\n");
        vm.CaretOffset.Should().Be(vm.Document.Text.IndexOf(BeforeLabelEdit, StringComparison.Ordinal) + BeforeLabelEdit.Length + 2);
        vm.SelectedProcedure.Should().Be("BeforeLabelEdit");
    }

    [AvaloniaFact]
    public void Choosing_ListView1_with_handlers_opens_the_first_by_name()
    {
        const string declaration = "Private Sub ListView1_AfterLabelEdit(Cancel As Integer, NewString As String)";
        using var vm = Open(procedures: "\r\nPrivate Sub ListView1_ItemClick(ByVal Item As MSComctlLib.ListItem)\r\n" +
            $"    ' Existing handler\r\nEnd Sub\r\n\r\n{declaration}\r\n    ' Existing handler\r\nEnd Sub\r\n");
        var before = vm.Document.Text;

        vm.SelectedObject = "ListView1";

        vm.Document.Text.Should().Be(before);
        vm.CaretOffset.Should().Be(before.IndexOf(declaration, StringComparison.Ordinal) + declaration.Length);
        vm.SelectedProcedure.Should().Be("AfterLabelEdit");
    }

    [AvaloniaTheory]
    [InlineData("TreeView", "")]
    [InlineData("ListView", "      Index = 0\r\n")]
    public void Choosing_an_unmeasured_ActiveX_object_leaves_the_code_and_caret_alone(string control, string properties)
    {
        using var vm = Open(control: control, properties: properties);
        var name = control + "1";
        vm.ObjectNames.Should().Contain(name);
        var before = vm.Document.Text;
        var caret = vm.CaretOffset;

        vm.SelectedObject = name;

        vm.Document.Text.Should().Be(before);
        vm.CaretOffset.Should().Be(caret);
        vm.SelectedProcedure.Should().BeNull();
    }
}
