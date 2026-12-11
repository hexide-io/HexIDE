using Avalonia.Threading;
using HexIDE.Bookmarks;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Lsp.Messages;
using HexIDE.Projects;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Tests.ViewModels;

// VB6 SP6 IDE measurements: docs/vb6-fidelity-oracle/the-procedure-a-designer-double-click-writes-for-each-control.md
// ("Where a new event procedure goes" and "The Object box's order, a new stub after comments", #6320).
public class EventStubPlacementTests : IClassFixture<Vb6FormatFixture>
{
    private Action<CreateOrNavigateToSubEvent>? navigate;

    private const string Text1 = "   Begin VB.TextBox Text1\n   End\n";
    private const string Text2 = "   Begin VB.TextBox Text2\n   End\n";
    private const string Timer1 = "   Begin VB.Timer Timer1\n   End\n";
    private const string KeyArguments = "KeyCode As Integer, Shift As Integer";
    private const string Text1Click = "Private Sub Text1_Click()\n    ' Click handler\nEnd Sub\n";
    private const string Text1KeyUp = "Private Sub Text1_KeyUp(" + KeyArguments + ")\n    ' KeyUp handler\nEnd Sub\n";
    private const string Text2Click = "Private Sub Text2_Click()\n    ' Text2 Click handler\nEnd Sub\n";
    private const string Text2Change = "Private Sub Text2_Change()\n    ' Text2 Change handler\nEnd Sub\n";
    private const string Resize = "Private Sub Form_Resize()\n    ' Resize handler\nEnd Sub\n";
    private const string Zed = "Private Sub Zed()\n    ' Ordinary procedure\nEnd Sub\n";
    private const string ChangeColour = "Private Sub Text1_ChangeColour()\n    ' Ordinary procedure\nEnd Sub\n";
    private const string KeyDownHandler = "Private Sub Text1_KeyDownHandler()\n    ' Ordinary procedure\nEnd Sub\n";
    private const string Timer = "Private Sub Timer1_Timer()\n    ' Timer handler\nEnd Sub\n";
    private const string Comment = "' Sub Text1_Change is gone\n";
    private const string OptionExplicit = "Option Explicit\n";
    private const string CodeStart = OptionExplicit + "\n";

    [AvaloniaTheory]
    [InlineData("", Text1KeyUp + "\n" + Text1Click, "Text1_Click", "Change", "")]
    [InlineData(Text1Click + "\n", Text1KeyUp, "Text1_Click", "KeyDown", KeyArguments)]
    [InlineData("", Text1Click + "\n" + Text1KeyUp, "Text1_KeyUp", "Change", "")]
    [InlineData("", Text2Click + "\n" + Text1KeyUp, "Text1_KeyUp", "Change", "")]
    [InlineData("", Text2Change + "\n" + Text1KeyUp, "Text1_KeyUp", "Click", "")]
    [InlineData(Text1Click + "\n", "' about KeyUp\n" + Text1KeyUp, "Text1_Click", "KeyDown", KeyArguments)]
    [InlineData(Zed + "\n", Text1KeyUp, "Text1_KeyUp", "Change", "")]
    [InlineData(Text1Click + "\n" + KeyDownHandler, "", "Text1_Click", "KeyDown", KeyArguments)]
    [InlineData("", Text1Click + "' trailing comment\n", "Text1_Click", "Change", "")]
    [InlineData("", Resize, "Form_Resize", "Load", "")]
    public async Task The_Procedure_box_places_the_stub_relative_to_event_declarations(
        string beforeStub, string afterStub, string caretHandler, string eventName, string arguments)
    {
        var form = CreateForm(Text1 + Text2, CodeStart + beforeStub + afterStub);
        var lsp = Substitute.For<ILspClient>();
        using var vm = Open(form, lsp: lsp);
        var before = vm.Document.Text;
        var declarationOffset = before.IndexOf($"Sub {caretHandler}(", StringComparison.Ordinal);
        var line = vm.Document.GetLineByOffset(declarationOffset);
        var start = line.LineNumber - 1;
        var range = new HexIDE.Lsp.Messages.Range(new Position(start, 0), new Position(start + 2, 7));
        lsp.IsRunning.Returns(true);
        lsp.RequestDocumentSymbolsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(
            [new DocumentSymbol(caretHandler, SymbolKind.Method, range, range)]);
        await vm.RefreshSymbolsAsync();
        Dispatcher.UIThread.RunJobs();
        vm.CaretOffset = line.NextLine!.Offset;
        var separator = caretHandler.IndexOf('_');
        var objectName = caretHandler[..separator];
        vm.SelectedObject.Should().Be(objectName);
        vm.SelectedProcedure.Should().Be(caretHandler[(separator + 1)..]);
        vm.ProcedureNames.Should().Contain(eventName);

        vm.SelectedProcedure = eventName;

        var expectedBefore = CodeStart + beforeStub;
        if (afterStub.Length == 0) expectedBefore += "\n";
        AssertStub(vm, before, expectedBefore, $"{objectName}_{eventName}({arguments})", afterStub);
    }

    [AvaloniaFact]
    public void The_Object_box_passes_over_a_longer_procedure_name()
    {
        var form = CreateForm(Text1, CodeStart + ChangeColour);
        using var vm = Open(form);
        var before = vm.Document.Text;

        vm.SelectedObject = "Text1";

        AssertStub(vm, before, CodeStart + ChangeColour + "\n", "Text1_Change()");
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_Object_box_and_designer_put_the_TextBox_stub_above_the_Timer_handler(bool doubleClick)
    {
        var form = CreateForm(Text1 + Timer1, CodeStart + Timer);
        using var vm = Open(form);
        var before = vm.Document.Text;

        if (doubleClick) navigate!(new CreateOrNavigateToSubEvent(form, "Text1_Change", "Text1", "Change"));
        else vm.SelectedObject = "Text1";

        AssertStub(vm, before, CodeStart, "Text1_Change()", Timer);
    }

    [AvaloniaFact]
    public void The_designer_puts_Form_Load_above_an_existing_Form_Unload()
    {
        // #6320 measured Form_Activate above Form_Unload. This applies the rule to Form_Load because
        // the Procedure box does not yet offer Activate (#6341).
        const string unload = "Private Sub Form_Unload(Cancel As Integer)\n    ' Unload handler\nEnd Sub\n";
        var form = CreateForm(Text1, CodeStart + unload);
        using var vm = Open(form);
        var before = vm.Document.Text;

        navigate!(new CreateOrNavigateToSubEvent(form, "Form_Load", "Form", "Load"));

        AssertStub(vm, before, CodeStart, "Form_Load()", unload);
    }

    [AvaloniaTheory]
    [InlineData(OptionExplicit, "\n", false)]
    [InlineData(CodeStart + Zed, "\n", false)]
    [InlineData(CodeStart + Comment, "", false)]
    [InlineData(CodeStart + "' first comment\n' second comment\n", "", false)]
    [InlineData(CodeStart + "Private Sub Foo()\nEnd Sub\n' trailing comment\n", "", false)]
    [InlineData(CodeStart + "' a comment\n\n", "", false)]
    [InlineData(CodeStart + Comment, "", true)]
    public void An_appended_stub_keeps_the_measured_spacing(string code, string spacing, bool doubleClick)
    {
        var form = CreateForm(Text1, code);
        using var vm = Open(form);
        var before = vm.Document.Text;

        if (doubleClick) navigate!(new CreateOrNavigateToSubEvent(form, "Text1_Change", "Text1", "Change"));
        else vm.SelectedObject = "Text1";

        AssertStub(vm, before, code + spacing, "Text1_Change()");
    }

    private static void AssertStub(CodeEditorViewModel vm, string original, string beforeStub, string signature,
        string afterStub = "")
    {
        var header = original[..original.IndexOf(OptionExplicit.ReplaceLineEndings("\r\n"), StringComparison.Ordinal)];
        var beforeBody = header + (beforeStub + $"Private Sub {signature}\n").ReplaceLineEndings("\r\n");
        var afterBody = afterStub.Length == 0 ? "\nEnd Sub\n" : "\nEnd Sub\n\n" + afterStub;
        vm.Document.Text.Should().Be(beforeBody + afterBody.ReplaceLineEndings("\r\n"));
        vm.CaretOffset.Should().Be(beforeBody.Length);
        vm.Document.UndoStack.Undo();
        vm.Document.Text.Should().Be(original);
    }

    private static FormDefinition CreateForm(string controls, string code)
    {
        var prefix = "VERSION 5.00\nBegin VB.Form Form1\n" + controls + "End\n" +
            "Attribute VB_Name = \"Form1\"\n";
        var project = new ProjectDefinition(VBProjectType.EXE, "Project1");
        return ProjectFormats.Of(project).ReadForm(project, (prefix + code).ReplaceLineEndings("\r\n"), null,
            Substitute.For<IDeserializeErrorSink>())!;
    }

    private CodeEditorViewModel Open(FormDefinition form, ILspClient? lsp = null)
    {
        var eventBus = Substitute.For<IEventBus>();
        eventBus.Subscribe(Arg.Do<Action<CreateOrNavigateToSubEvent>>(a => navigate = a)).Returns(Substitute.For<IDisposable>());
        return new CodeEditorViewModel(
            Substitute.For<IWindowManager>(), Substitute.For<IEditorService>(),
            Substitute.For<IProjectService>(), eventBus, lsp ?? Substitute.For<ILspClient>(),
            Substitute.For<ISettingsService>(), Substitute.For<IStatusBarService>(),
            Substitute.For<IBookmarkService>(), Substitute.For<HexIDE.Debugging.IBreakpointService>(),
            Substitute.For<HexIDE.Runtime.Debugging.IDebugController>(),
            Substitute.For<HexIDE.Debugging.IRunScope>(), Substitute.For<ILocalizationService>()).Initialize(form);
    }
}
