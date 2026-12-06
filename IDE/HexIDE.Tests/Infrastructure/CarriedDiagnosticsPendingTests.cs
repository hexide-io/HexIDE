using HexIDE.Conversations;
using HexIDE.Desktop.Server;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Lsp.Messages;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Tests.Infrastructure;

public class CarriedDiagnosticsPendingTests
{
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ToolNamesOnlyClaimedCarriedFilesAwaitingDiagnostics(bool claimed)
    {
        var directory = Directory.CreateTempSubdirectory("hexide-6302-");
        try
        {
            var project = TestHelpers.CreateProject("Project1");
            var projects = new ProjectManager(Substitute.For<IEditorService>(), Substitute.For<IEventBus>());
            projects.AddProject(project);
            var path = Path.Combine(directory.FullName, "notes.md");
            File.WriteAllText(path, "# Notes");
            var client = Substitute.For<ILspClient>();
            client.IsRunning.Returns(true);
            using var editor = new RelatedDocumentEditorViewModel(client, Substitute.For<IWindowManager>(),
                Substitute.For<ILocalizationService>(), Substitute.For<ISettingsService>(), editors: null)
                .Initialize(new RelatedDocumentDefinition(project, "notes.md", path));
            var uri = editor.DocumentUri!;
            uri.Should().NotBeNull();
            client.HasRunningClaimant(uri).Returns(claimed);
            var dock = Substitute.For<IDocumentDockService>();
            dock.OpenDocuments.Returns([editor]);
            await using var capture = new ConversationLog();
            capture.Arm("markdown", true);
            using var context = new IdeContext(projects, dock, client,
                null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!,
                capture, null!, null!, null!);
            var tools = new HexIdeTools(context);
            var token = TestContext.Current.CancellationToken;

            var reply = await tools.GetDiagnosticsAsync(token);

            if (claimed)
            {
                reply.Note.Should().StartWith("Not analysed yet in its current form:").And.Contain(uri);

                client.DiagnosticsPublished += Raise.Event<EventHandler<PublishDiagnosticsParams>>(client,
                    new PublishDiagnosticsParams(uri, []));
                reply = await tools.GetDiagnosticsAsync(token);
                reply.Analysed.Should().ContainSingle().Which.Should().Be(uri);
            }

            reply.Note.Should().NotContain(uri);
        }
        finally { directory.Delete(recursive: true); }
    }
}
