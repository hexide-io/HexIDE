using System.IO;
using System.Text.Json;
using AwesomeAssertions.Execution;
using HexIDE.Conversations;
using HexIDE.Desktop.Server;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Lsp.Messages;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.Tools.Diagnostics;

namespace HexIDE.Tests.Infrastructure;

public class GroupDiagnosticProjectTests
{
    private static (ProjectDefinition First, ProjectDefinition Second, string Shared) Projects()
    {
        var first = TestHelpers.CreateProject("First");
        var second = TestHelpers.CreateProject("Second");
        foreach (var project in new[] { first, second })
        {
            project.AddModule(new ModuleDefinition(project, project.Name + "Only", ModuleKind.StandardModule));
            var shared = new ModuleDefinition(project, "Shared", ModuleKind.StandardModule)
            {
                AbsolutePath = Path.Combine(Path.GetTempPath(), "HexIDE-261", "Shared.bas")
            };
            project.AddModule(shared);
        }
        return (first, second, DocumentWireName.For(first.Modules[1]));
    }

    private static Diagnostic Problem() => new(new HexIDE.Lsp.Messages.Range(new Position(0, 0), new Position(0, 1)), "problem");

    [AvaloniaFact]
    public async Task ToolNamesEachOwnerAndRecomputesSharedOwnerWithoutAnotherPublication()
    {
        var (first, second, shared) = Projects();
        var projects = new ProjectManager(Substitute.For<IEditorService>(), Substitute.For<IEventBus>());
        projects.AddProject(first);
        projects.AddProject(second);
        projects.StartupProject = second;
        var client = Substitute.For<ILspClient>();
        await using var capture = new ConversationLog();
        using var context = new IdeContext(projects, Substitute.For<IDocumentDockService>(), client,
            null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!,
            capture, null!, null!, null!);
        var uris = new[] { DocumentWireName.For(first.Modules[0]), DocumentWireName.For(second.Modules[0]), shared, "file:///outside/none.bas" };
        foreach (var uri in uris)
            client.DiagnosticsPublished += Raise.Event<EventHandler<PublishDiagnosticsParams>>(client, new PublishDiagnosticsParams(uri, [Problem()]));
        var tools = new HexIdeTools(context);
        var reply = await tools.GetDiagnosticsAsync(TestContext.Current.CancellationToken);
        reply.Diagnostics.Single(d => d.Uri == uris[0]).Project.Should().Be("First");
        reply.Diagnostics.Single(d => d.Uri == uris[1]).Project.Should().Be("Second");
        reply.Diagnostics.Single(d => d.Uri == shared).Project.Should().Be("Second");
        reply.Diagnostics.Single(d => d.Uri == uris[3]).Project.Should().BeNull();
        projects.StartupProject = first;
        reply = await tools.GetDiagnosticsAsync(TestContext.Current.CancellationToken);
        reply.Diagnostics.Single(d => d.Uri == shared).Project.Should().Be("First");
        reply.Diagnostics.Single(d => d.Uri == shared).Document.Should().Be("Shared");
        projects.UnloadProject(second);
        reply = await tools.GetDiagnosticsAsync(TestContext.Current.CancellationToken);
        foreach (var item in reply.Diagnostics)
        {
            var previous = NamedDocuments.ForUri(projects.LoadedProjects, item.Uri);
            item.Project.Should().Be(previous.Project, "single-project replies retain their existing values");
            item.Document.Should().Be(previous.Name);
        }
    }

    [AvaloniaTheory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task ToolReportsDiagnosticTagsAndExplainsUnnecessaryHints(bool tagged, bool serverStarted)
    {
        var projects = new ProjectManager(Substitute.For<IEditorService>(), Substitute.For<IEventBus>());
        var client = Substitute.For<ILspClient>();
        await using var capture = new ConversationLog();
        if (serverStarted) capture.Arm("rdcore", true);
        using var context = new IdeContext(projects, Substitute.For<IDocumentDockService>(), client,
            null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!,
            capture, null!, null!, null!);
        var diagnostic = Problem() with { Severity = DiagnosticSeverity.Hint, Tags = tagged ? [1] : null };
        client.DiagnosticsPublished += Raise.Event<EventHandler<PublishDiagnosticsParams>>(client,
            new PublishDiagnosticsParams("file:///project/Module1.bas", [diagnostic]));

        var reply = await new HexIdeTools(context).GetDiagnosticsAsync(TestContext.Current.CancellationToken);
        var json = JsonSerializer.SerializeToElement(reply, ReplyJson.Options);
        var item = json.GetProperty("diagnostics").EnumerateArray().Should().ContainSingle().Which;
        item.GetProperty("severity").GetString().Should().Be("Hint");
        const string tagNote = "'tags' are LSP's diagnostic tags as the server sent them: 1 Unnecessary, 2 Deprecated. "
            + "The Diagnostics window doesn't list a Hint tagged 1; the code window fades its lines instead.";
        const string existingNote = "No language-server connection is recorded. Opening a document can start a server "
            + "that claims its language: open_file a form or module, then ask again. "
            + "The VB6 compiler can report diagnostics without a language-server connection.";
        using var assertions = new AssertionScope();
        var hasTags = item.TryGetProperty("tags", out var tags);
        hasTags.Should().Be(tagged);
        if (hasTags) tags.EnumerateArray().Select(t => t.GetInt32()).Should().Equal(1);
        var expectedNote = serverStarted ? null : existingNote;
        if (tagged) expectedNote = serverStarted ? tagNote : existingNote + " " + tagNote;
        reply.Note.Should().Be(expectedNote);
    }

    [AvaloniaFact]
    public async Task ToolReportsWhenNoDiagnosticsAreHeld()
    {
        var projects = new ProjectManager(Substitute.For<IEditorService>(), Substitute.For<IEventBus>());
        var client = Substitute.For<ILspClient>();
        var dock = Substitute.For<IDocumentDockService>();
        dock.OpenDocuments.Returns([]);
        await using var capture = new ConversationLog();
        capture.Arm("rdcore", true);
        using var context = new IdeContext(projects, dock, client,
            null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!,
            capture, null!, null!, null!);

        var reply = await new HexIdeTools(context).GetDiagnosticsAsync(TestContext.Current.CancellationToken);
        reply.Note.Should().Be("No diagnostics are held for any document, open or closed. open_file a form or module, "
            + "or if one was just opened or saved, ask again in a moment.");
    }

    [AvaloniaFact]
    public void PanelTracksGroupOwnersAndHidesThemForASingleProject()
    {
        var (first, second, shared) = Projects();
        var projects = new ProjectManager(Substitute.For<IEditorService>(), Substitute.For<IEventBus>());
        projects.AddProject(first);
        projects.AddProject(second);
        projects.StartupProject = second;
        var registry = Substitute.For<ILanguageConnectionRegistry>();
        var uris = new[] { DocumentWireName.For(first.Modules[0]), DocumentWireName.For(second.Modules[0]), shared, "file:///outside/none.bas" };
        registry.Diagnostics.Returns(uris.Select(uri => new OwnedDiagnostic(uri, "server", Problem())).ToArray());
        var vm = new DiagnosticsToolViewModel(registry, Substitute.For<ILspClient>(),
            Substitute.For<IDocumentDockService>(), Substitute.For<IEditorService>(), Substitute.For<ILocalizationService>(), projects);
        vm.ShowProjects.Should().BeTrue();
        vm.Rows.Select(r => r.Project).Should().Equal("First", "Second", "Second", null);
        projects.StartupProject = first;
        vm.Rows.Select(r => r.Project).Should().Equal("First", "Second", "First", null);
        projects.StartupProject = TestHelpers.CreateProject("NotLoaded");
        vm.Rows.Single(r => r.Uri == shared).Project.Should().Be("First", "without a loaded startup owner, load order wins");
        projects.UnloadProject(second);
        vm.ShowProjects.Should().BeFalse();
        vm.Rows.Should().OnlyContain(r => r.Project == null);
    }
}
