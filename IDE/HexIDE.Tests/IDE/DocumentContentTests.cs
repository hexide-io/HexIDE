using HexIDE.Bookmarks;
using HexIDE.Debugging;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.Language;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Tests.Projects;

namespace HexIDE.Tests.IDE;

/// <summary>
/// Reading a form's, module's or class's content and writing it back: the rule behind <c>get_file_content</c>
/// and <c>set_file_content</c> (hexide-io/HexIDE#273 task 3.18).
/// </summary>
/// <remarks>
/// The tools themselves are compiled into an executable no test references, so these prove the rule they
/// relay. Which text a tool reads, and the save that follows a write, are the live check's (task 3.22).
/// </remarks>
public class DocumentContentTests : IDisposable
{
    private readonly List<CodeEditorViewModel> made = [];

    public void Dispose()
    {
        foreach (var vm in made) vm.Dispose();
        GC.SuppressFinalize(this);
    }

    private const string FormCode =
        "Option Explicit\r\n" +
        "\r\n" +
        "Private Sub Command1_Click()\r\n" +
        "    Command1.Enabled = False\r\n" +
        "End Sub\r\n";

    private const string ClassCode =
        "Option Explicit\r\n" +
        "\r\n" +
        "Public Function Total() As Currency\r\n" +
        "    Total = 0\r\n" +
        "End Function\r\n";

    private static ProjectDefinition NewProject() =>
        new(VBProjectType.EXE, "P") { Format = new StandInFormat { Regions = StandInFormat.HeaderRegions } };

    private static FormDefinition NewForm()
    {
        var form = StandInForms.CreateForm(NewProject(), "frmOrders");
        form.UpdateCode(FormCode);
        return form;
    }

    private static ModuleDefinition NewModule(ProjectDefinition project, ModuleKind kind)
    {
        var module = TestHelpers.CreateModule(project, name: kind == ModuleKind.ClassModule ? "Order" : "Helpers", kind: kind);
        module.UpdateCode(ClassCode);
        return module;
    }

    private CodeEditorViewModel NewEditor()
    {
        var eventBus = Substitute.For<IEventBus>();
        eventBus.Subscribe<CreateOrNavigateToSubEvent>(Arg.Any<Action<CreateOrNavigateToSubEvent>>()).Returns(Substitute.For<IDisposable>());
        eventBus.Subscribe<ApplyAllUnsavedChangesEvent>(Arg.Any<Action<ApplyAllUnsavedChangesEvent>>()).Returns(Substitute.For<IDisposable>());
        eventBus.Subscribe<FormUnloadedEvent>(Arg.Any<Action<FormUnloadedEvent>>()).Returns(Substitute.For<IDisposable>());
        var vm = new CodeEditorViewModel(
            Substitute.For<IWindowManager>(), Substitute.For<IEditorService>(),
            Substitute.For<IProjectService>(), eventBus, Substitute.For<ILspClient>(),
            Substitute.For<ISettingsService>(), Substitute.For<IStatusBarService>(),
            Substitute.For<IBookmarkService>(), Substitute.For<IBreakpointService>(),
            Substitute.For<HexIDE.Runtime.Debugging.IDebugController>(),
            Substitute.For<IRunScope>(), Substitute.For<ILocalizationService>());
        made.Add(vm);
        return vm;
    }

    [AvaloniaTheory]
    [InlineData(false, "\r\n", "\n")]
    [InlineData(true, "\r\n", "\n")]
    [InlineData(false, "\n", "\r\n")]
    [InlineData(true, "\n", "\r\n")]
    [InlineData(false, "\r", "\n")]
    [InlineData(true, "\r", "\n")]
    public void Writers_follow_the_document_line_ending(bool opened, string newline, string incomingNewline)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P") { Format = new StandInFormat { Prefix = "" } };
        var module = NewModule(project, ModuleKind.StandardModule);
        module.UpdateCode(ClassCode.ReplaceLineEndings(newline));
        var editor = opened ? NewEditor().Initialize(module) : null;
        var before = DocumentContent.Read(DocumentIdentity.For(module), editor);
        var incoming = before.ReplaceLineEndings(incomingNewline);

        var result = DocumentContent.Write(DocumentIdentity.For(module), editor, incoming);

        result.Refusal.Should().BeNull();
        DocumentContent.Read(DocumentIdentity.For(module), editor).Should().Be(before);
        result.NewText.Should().Be(before);
    }

    [AvaloniaFact]
    public void ReadingAndWritingBackAFormWithItsCodeWindowOpen()
    {
        var form = NewForm();
        var document = DocumentIdentity.For(form);
        var vm = NewEditor().Initialize(form);

        var read = DocumentContent.Read(document, vm);
        read.Should().Be(DocumentContent.TextOf(document, null).Text, "an open window's buffer is the whole file");

        DocumentContent.Write(document, vm, read).Refusal.Should().BeNull();

        vm.Document.Text.Should().Be(DocumentContent.TextOf(document, null).Text);
        DocumentContent.CodeAheadOfModel(document, vm).Should().BeFalse();
    }

    // ── What the read returns ──────────────────────────────────────────────────────────────────────────

    public static TheoryData<string> Kinds => new() { "form", "class", "module" };

    private static DocumentIdentity DocumentOf(string kind) => kind switch
    {
        "form" => DocumentIdentity.For(NewForm()),
        "class" => DocumentIdentity.For(NewModule(NewProject(), ModuleKind.ClassModule)),
        _ => DocumentIdentity.For(NewModule(NewProject(), ModuleKind.StandardModule)),
    };

    [Theory]
    [MemberData(nameof(Kinds))]
    public void AClosedDocumentReadsAsTheTextItsLineNumbersCountIn(string kind)
    {
        // Line N of what the read returns is line N to set_breakpoints and the other mark tools, which count in
        // the same composition.
        var document = DocumentOf(kind);
        var read = DocumentContent.Read(document, editor: null);

        read.Should().Be(DocumentContent.TextOf(document, null).Text);
        read.Should().EndWith(document.Module?.Code ?? document.Form!.Code);
        read.Length.Should().BeGreaterThan((document.Module?.Code ?? document.Form!.Code).Length, "the header comes first");
    }

    [AvaloniaTheory]
    [MemberData(nameof(Kinds))]
    public void AnOpenDocumentReadsAsItsBuffer(string kind)
    {
        var document = DocumentOf(kind);
        var vm = document.Module is { } module ? NewEditor().Initialize(module) : NewEditor().Initialize(document.Form!);

        DocumentContent.Read(document, vm).Should().Be(vm.CodeWindowText.Text)
            .And.Be(DocumentContent.TextOf(document, null).Text, "open or not, the read is the same file");
    }

    // ── hasUnsavedChanges stays a question about the code ──────────────────────────────────────────────

    [AvaloniaFact]
    public void AnUntouchedOpenDocumentHasNoCodeAheadOfItsModel()
    {
        // The trap the read sets: what it returns is never equal to the model's Code, so comparing them would
        // call every open document edited.
        var form = NewForm();
        var document = DocumentIdentity.For(form);
        var vm = NewEditor().Initialize(form);

        DocumentContent.Read(document, vm).Should().NotBe(form.Code);
        DocumentContent.CodeAheadOfModel(document, vm).Should().BeFalse();
    }

    [AvaloniaFact]
    public void CodeTypedInAnOpenDocumentIsAheadOfItsModel()
    {
        var form = NewForm();
        var document = DocumentIdentity.For(form);
        var vm = NewEditor().Initialize(form);

        vm.Document.Insert(vm.Document.TextLength, "' typed\r\n");

        DocumentContent.Read(document, vm).Should().EndWith("' typed\r\n");
        DocumentContent.CodeAheadOfModel(document, vm).Should().BeTrue();
    }

    [Fact]
    public void AClosedDocumentHasNoCodeAheadOfItsModel() =>
        DocumentContent.CodeAheadOfModel(DocumentOf("form"), editor: null).Should().BeFalse();

    // ── What the reply reports ─────────────────────────────────────────────────────────────────────────

    [Theory]
    [MemberData(nameof(Kinds))]
    public void TheLinesAWriteReportsAreTheRangeTheMarkToolsAccept(string kind)
    {
        // The reply's range is the code window's: a refusal from set_breakpoints names the same last line.
        var document = DocumentOf(kind);
        var text = DocumentContent.TextOf(document, editor: null);

        MarkLineRules.Refusal(text, document.Name, [text.LineCount], [], first: 1, "breakpoint").Should().BeNull();
        MarkLineRules.Refusal(text, document.Name, [text.LineCount + 1], [], first: 1, "breakpoint")
            .Should().Contain($"1..{text.LineCount}");
    }
}
