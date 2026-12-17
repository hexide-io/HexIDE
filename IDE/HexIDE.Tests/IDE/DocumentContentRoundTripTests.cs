using System.IO;
using HexIDE.Bookmarks;
using HexIDE.Debugging;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.Language;
using HexIDE.Localization;
using HexIDE.Runtime.Serialization;
using HexIDE.Sidecar;

namespace HexIDE.Tests.IDE;

/// <summary>
/// These tests compose the Basic provider through <c>InBoxRegistry.Create()</c> and open and save VB6's own
/// files. They stay whole in the 3.1b composition set (separate-the-basic-provider tasks.md, #3663).
/// </summary>
public class DocumentContentRoundTripTests : IDisposable
{
    private readonly string dir = Path.Join(Path.GetTempPath(), "hexide-content-" + Guid.NewGuid().ToString("N"));
    private readonly List<ProjectDefinition> loaded = [];

    public DocumentContentRoundTripTests() => Directory.CreateDirectory(dir);

    public void Dispose()
    {
        try { Directory.Delete(dir, recursive: true); } catch { /* best effort */ }
        GC.SuppressFinalize(this);
    }

    private sealed class NullSink : IDeserializeErrorSink
    {
        public static readonly NullSink Instance = new();
        public void LogError(string _) { }
    }

    // Lines 1-7 the designer block, 8-9 the attribute run: the header is 9 lines, and the code starts at 10.
    private const string Frm =
        "VERSION 5.00\r\n" +
        "Begin VB.Form frmOrders \r\n" +
        "   Caption         =   \"Orders\"\r\n" +
        "   Begin VB.CommandButton Command1 \r\n" +
        "      Caption         =   \"OK\"\r\n" +
        "   End\r\n" +
        "End\r\n" +
        "Attribute VB_Name = \"frmOrders\"\r\n" +
        "Attribute VB_PredeclaredId = True\r\n" +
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

    private static FormDefinition NewForm() =>
        new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), Frm, NullSink.Instance)!;

    private static ModuleDefinition NewModule(ModuleKind kind)
    {
        var module = TestHelpers.CreateModule(name: kind == ModuleKind.ClassModule ? "Order" : "Helpers", kind: kind);
        module.UpdateCode(ClassCode);
        return module;
    }

    /// <summary>
    /// A project service with the real header refresher, so a save leaves the model holding the header it
    /// wrote, as the IDE's does.
    /// </summary>
    private ProjectService MakeService()
    {
        var projectManager = Substitute.For<IProjectManager>();
        projectManager.LoadedProjects.Returns(_ => loaded);
        projectManager.When(m => m.AddProject(Arg.Any<ProjectDefinition>()))
                      .Do(ci => loaded.Add(ci.Arg<ProjectDefinition>()));

        var sidecar = Substitute.For<IUserSidecarService>();
        sidecar.LoadAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        sidecar.SaveAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);

        var dock = Substitute.For<IDocumentDockService>();
        dock.OpenDocuments.Returns(new List<BaseEditorWindowViewModel>());

        return new ProjectService(            () => throw new InvalidOperationException("new-project dialog must not be reached"),
            Substitute.For<IWindowManager>(),
            Substitute.For<IEventBus>(),
            projectManager,
            Substitute.For<IRecentProjectsService>(),
            Substitute.For<IReferenceLibraryService>(),
            sidecar,
            new FileBaselineStore(),
            Substitute.For<ILocalizationService>(),
            new HeaderRefresher(new EventBus(), dock, new BreakpointService(), new BookmarkService()), InBoxRegistry.Create());
    }

    private static string? FindUpwards(string relative)
    {
        var candidate = Path.Join(HexIDE.Tests.Infrastructure.RepoTree.Root(), relative);
        return Directory.Exists(candidate) ? candidate : null;
    }

    private static readonly string[] SourceExtensions =
        [".vbp", ".frm", ".frx", ".bas", ".cls", ".ctl", ".ctx", ".pag", ".pgx"];

    /// <summary>
    /// A copy of a repository project's source files in a directory of its own, so that a save writes there
    /// and never into the repository. Returns the copied <c>.vbp</c>.
    /// </summary>
    private string Stage(string projectDirectory)
    {
        // Named after the project's folder, and numbered where two share a name: each of the member-attribute
        // evidence's four projects keeps VB6's output in a folder called saved.
        var target = Path.Join(dir, Path.GetFileName(projectDirectory));
        for (var n = 2; Directory.Exists(target); n++)
            target = Path.Join(dir, Path.GetFileName(projectDirectory) + n);
        Directory.CreateDirectory(target);
        foreach (var file in Directory.EnumerateFiles(projectDirectory))
        {
            if (SourceExtensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase))
                File.Copy(file, Path.Join(target, Path.GetFileName(file)));
        }
        return Directory.EnumerateFiles(target, "*.vbp").Single();
    }

    /// <summary>
    /// Every project the repository carries VB6 source for: the demos, the designer corpus, and the projects VB6's own
    /// IDE wrote members' attribute lines into (#273 task 4.6), which are the round-trip half of
    /// <c>corpus/member-attributes</c> and the project VB6 saved for each hand-written one of its evidence half. Not
    /// those hand-written inputs, which are not VB6's bytes.
    /// </summary>
    private static IEnumerable<string> RepositoryProjects()
    {
        var memberAttributes = FindUpwards(Path.Join("corpus", "member-attributes"));
        var roots = new[]
        {
            FindUpwards("demo"), FindUpwards(Path.Join("corpus", "designer")),
            memberAttributes is null ? null : Path.Join(memberAttributes, "round-trip"),
        }.OfType<string>().ToList();
        roots.Should().HaveCount(3, "the repository's own VB6 projects are the corpus here, and must be found");
        roots.AddRange(Directory.EnumerateDirectories(Path.Join(memberAttributes!, "evidence"), "saved*", SearchOption.AllDirectories));
        return roots.SelectMany(root => Directory.EnumerateFiles(root, "*.vbp", SearchOption.AllDirectories))
            .Select(Path.GetDirectoryName).OfType<string>().Distinct().Order(StringComparer.Ordinal);
    }

    // ── The hexide-mcp-server delta's scenario ───────────────────────────────────────────────────────────

    [Fact]
    public async Task ReadingAndWritingBackAForm()
    {
        // A form VB6 wrote, read the way get_file_content reads it, written back the way set_file_content
        // writes it, and saved as that tool always saves. "Unchanged" is asserted on the bytes on disk, which is
        // only meaningful for a form the serializer reproduces exactly. BillOfFare is one, and this assertion is
        // what holds it there: SerializationCorpusTests counts everything under demo/ as HexIDE's own and does
        // not hold that bucket to zero differences.
        var vbp = Stage(Path.Join(FindUpwards("demo")!, "bill-of-fare"));
        var service = MakeService();
        await service.OpenProject(vbp);
        var form = loaded.Single().Forms.Single();
        var document = DocumentIdentity.For(form);
        var bytes = await File.ReadAllBytesAsync(form.AbsolutePath!, TestContext.Current.CancellationToken);
        var code = form.Code;

        var read = DocumentContent.Read(document, editor: null);
        read.Should().Be(Vb6TextFile.ReadDocument(bytes).Text, "reading a form returns its whole file, designer block included");
        read.Should().StartWith("VERSION ");

        var written = DocumentContent.Write(document, editor: null, read);
        written.Refusal.Should().BeNull("the write takes back exactly what the read returned");
        written.NewText.Should().Be(read);
        DocumentContent.LeftOutLeadingRegion(document, read).HasValue.Should().BeFalse("nothing was left out, so nothing is reported kept");
        (await service.SaveForm(form, saveAs: false, interactive: false)).Should().BeTrue();

        var after = await File.ReadAllBytesAsync(form.AbsolutePath!, TestContext.Current.CancellationToken);
        after.Should().Equal(bytes, "the form is unchanged");
        form.Code.Should().Be(code);
        DocumentContent.Read(document, editor: null).Should().Be(read);
    }

    [Fact]
    public async Task Writing_LF_content_to_a_CRLF_form_saves_the_original_bytes()
    {
        var vbp = Stage(Path.Join(FindUpwards("demo")!, "bill-of-fare"));
        var service = MakeService();
        await service.OpenProject(vbp);
        var form = loaded.Single().Forms.Single();
        var document = DocumentIdentity.For(form);
        var bytes = await File.ReadAllBytesAsync(form.AbsolutePath!, TestContext.Current.CancellationToken);
        var incoming = DocumentContent.Read(document, null).ReplaceLineEndings("\n");

        DocumentContent.Write(document, null, incoming).Refusal.Should().BeNull();
        (await service.SaveForm(form, saveAs: false, interactive: false)).Should().BeTrue();

        (await File.ReadAllBytesAsync(form.AbsolutePath!, TestContext.Current.CancellationToken))
            .Should().Equal(bytes);
    }

    [Fact]
    public async Task ReadingAndWritingBackAFormWhoseAttributeLineNamesAnotherName()
    {
        // The scenario's "but for": set_file_content saves as the form's own Save does, and VB6's own Save of a
        // document nobody changed writes its runs afresh (the oracle's third IDE session), so a stale qualifier read
        // and written back comes out naming its member, and nothing else of the file moves (#273 task 4.4).
        var vbp = Stage(Path.Join(FindUpwards("demo")!, "bill-of-fare"));
        var frm = Directory.EnumerateFiles(Path.GetDirectoryName(vbp)!, "*.frm").Single();
        const string stale = "Public Function Total() As Long\r\nAttribute Gone.VB_Description = \"Names nothing.\"\r\n"
                             + "    Total = 1\r\nEnd Function\r\n";
        await File.AppendAllTextAsync(frm, "\r\n" + stale, TestContext.Current.CancellationToken);
        var bytes = await File.ReadAllBytesAsync(frm, TestContext.Current.CancellationToken);
        var service = MakeService();
        await service.OpenProject(vbp);
        var form = loaded.Single().Forms.Single();
        var document = DocumentIdentity.For(form);

        var read = DocumentContent.Read(document, editor: null);
        DocumentContent.Write(document, editor: null, read).Refusal.Should().BeNull();
        (await service.SaveForm(form, saveAs: false, interactive: false)).Should().BeTrue();

        var after = Vb6TextFile.ReadDocument(await File.ReadAllBytesAsync(frm, TestContext.Current.CancellationToken)).Text;
        after.Should().Be(Vb6TextFile.ReadDocument(bytes).Text.Replace("Attribute Gone.", "Attribute Total."),
            "the form is unchanged but for the qualifier, which names its member as the form's own Save writes it");
    }

    [Vb6Format]
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SavingReportsTheMemberQualifierItRewrote(bool moduleFile)
    {
        var service = MakeService();
        var report = new SaveRewriteReport();
        const string code = "Public Function Total() As Long\r\nAttribute Gone.VB_Description = \"Names nothing.\"\r\nEnd Function\r\n";
        if (moduleFile)
        {
            var module = NewModule(ModuleKind.StandardModule);
            module.AbsolutePath = Path.Join(dir, "Module1.bas");
            module.UpdateCode(code);
            (await service.SaveModule(module, false, interactive: false, rewrites: report)).Should().BeTrue();
        }
        else
        {
            var form = NewForm();
            form.AbsolutePath = Path.Join(dir, "Form1.frm");
            form.UpdateCode(code);
            (await service.SaveForm(form, false, interactive: false, rewrites: report)).Should().BeTrue();
        }
        report.Note.Should().Be(" The save wrote Total's Attribute lines with its name (they said Gone), as VB6's own Save does.");
    }

    [Fact]
    public async Task EveryDocumentTheRepositoryCarriesReadsAsItsFileAndTakesItBack()
    {
        // The header a write compares against is found two ways: the document's by the prefix it was composed
        // with, the incoming text's by walking it. Nothing else compares the two over files VB6 wrote, and a file
        // where they disagreed would refuse its own round trip. Forms, modules, classes, a UserControl and a
        // PropertyPage are all here, and the last two go through the module's half.
        var checkedDocuments = new List<string>();
        foreach (var project in RepositoryProjects())
        {
            loaded.Clear();
            await MakeService().OpenProject(Stage(project));
            foreach (var document in DocumentLookup.DocumentsOf(loaded.Single()))
            {
                var file = Vb6TextFile.ReadDocument(File.ReadAllBytes(document.AbsolutePath!)).Text;
                var code = document.Module?.Code ?? document.Form!.Code;

                var read = DocumentContent.Read(document, editor: null);
                read.Should().Be(file, $"{document.Name} reads as its whole file");

                var written = DocumentContent.Write(document, editor: null, read);
                written.Refusal.Should().BeNull($"{document.Name} takes back what reading it returned");
                written.NewText.Should().Be(read);
                (document.Module?.Code ?? document.Form!.Code).Should().Be(code);
                checkedDocuments.Add(Path.GetFileName(document.AbsolutePath!));
            }
        }

        checkedDocuments.Should().Contain(["BillOfFare.frm", "Gauge.ctl", "GaugeGeneral.pag", "TideTable.bas", "Game.cls"],
            "every kind is covered, or the claim above is about fewer kinds than it says");
        checkedDocuments.Should().Contain(["Main.frm", "Panel.ctl", "Helpers.bas", "Ledger.cls"],
            "and every kind again with members' attribute lines in it, as VB6's IDE writes them");
        checkedDocuments.Should().Contain(["BothRuns.cls", "ConstMulti.bas"],
            "and what VB6 saved of the evidence's hand-written projects, a property's two runs and a constant's among it");
    }
}
