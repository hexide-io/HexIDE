using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Printing;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Running;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Integration.Tests.Running;

/// <summary>
/// A run's printed documents from the writer to the IDE's bar (#7107, task 3.6): the interpreter saves each one in the
/// folder the IDE's program host pinned, reports its name, and the bar's check accepts the file the writer left. Blank pages
/// only, so no face is needed on any host. The documents folder is a temporary one.
/// </summary>
public sealed class PrintedDocumentsRunTests : IDisposable
{
    private readonly string documents = Directory.CreateTempSubdirectory("hexide-documents-").FullName;
    private readonly PrintedDocumentsViewModel bar;

    public PrintedDocumentsRunTests()
    {
        var localization = Substitute.For<ILocalizationService>();
        localization.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>());
        bar = new PrintedDocumentsViewModel(localization, Substitute.For<IStatusBarService>(), Substitute.For<ISettingsService>())
        {
            DocumentsFolder = () => documents,
        };
    }

    public void Dispose()
    {
        bar.RunEnded();
        bar.DismissAllCommand.Execute(null);
        try { Directory.Delete(documents, recursive: true); }
        catch (IOException) { }
    }

    [AvaloniaFact]
    public async Task Each_document_a_run_saves_is_checked_and_listed_and_held()
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "Probe") { StartsAtSubMain = true };
        var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
        // The last document is still open at End, which finishes it as the end of the program does.
        module.UpdateCode("""
            Sub Main()
                Printer.Copies = 2
                Printer.NewPage
                Printer.EndDoc
                Printer.NewPage
                Printer.NewPage
                Printer.EndDoc
                Printer.NewPage
                End
            End Sub
            """.ReplaceLineEndings("\r\n"));
        project.AddModule(module);
        var host = new ProgramHost(Substitute.For<IWindowManager>(), Substitute.For<ILocalizationService>(), bar);
        using var engine = new InterpreterRunEngine(TestRunners.Services(host));

        bar.RunStarted();
        var start = engine.Prepare(project);
        start.Failure.Should().BeNull();
        var failure = await start.Run!.RunToEndAsync().WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
        Dispatcher.UIThread.RunJobs();
        bar.RunEnded();

        failure.Should().BeNull();
        bar.Documents.Select(entry => entry.Details).Should().Equal(
            "Str.PrintedDocuments.Pages", "Str.PrintedDocuments.Pages", "Str.PrintedDocuments.PagesCopies");
        var folder = Path.Join(documents, PrintedDocumentsViewModel.DefaultFolderName);
        Directory.GetFiles(folder).Select(Path.GetFileName).Should().BeEquivalentTo(bar.Documents.Select(entry => entry.Name));
        bar.HoldsFolder.Should().BeTrue();
        if (OperatingSystem.IsWindows())
        {
            var listed = Path.Join(folder, bar.Documents[0].Name);
            FluentActions.Invoking(() => File.Delete(listed)).Should().Throw<IOException>("a listed document is held");
            bar.Documents[0].DismissCommand.Execute(null);
            File.Delete(listed);
        }
    }

    [AvaloniaFact]
    public async Task A_document_Stop_finishes_is_listed()
    {
        // The form stays open with its document unfinished until Stop, which finishes it (#7107's Stop rule).
        var project = new ProjectDefinition(VBProjectType.EXE, "Probe");
        var source = """
            VERSION 5.00
            Begin VB.Form Form1
                Caption = "Printer lifecycle"
            End
            Attribute VB_Name = "Form1"
            Private Sub Form_Load()
                Printer.NewPage
            End Sub
            """.ReplaceLineEndings("\r\n");
        project.AddForm(new FormDeserializer().Deserialize(project, source, new Sink())!);
        var host = new ProgramHost(Substitute.For<IWindowManager>(), Substitute.For<ILocalizationService>(), bar);
        using var engine = new InterpreterRunEngine(TestRunners.Services(host));

        bar.RunStarted();
        var start = engine.Prepare(project);
        start.Failure.Should().BeNull();
        var completion = start.Run!.RunToEndAsync();
        try
        {
            Dispatcher.UIThread.RunJobs();
            completion.IsCompleted.Should().BeFalse("the form stays open until Stop");
            bar.Documents.Should().BeEmpty();
        }
        finally
        {
            start.Run.End();
            Dispatcher.UIThread.RunJobs();
        }
        await completion.WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
        Dispatcher.UIThread.RunJobs();
        bar.RunEnded();

        bar.Documents.Should().ContainSingle().Which.Details.Should().Be("Str.PrintedDocuments.Pages");
        bar.HoldsFolder.Should().BeTrue("the run has ended, but its document is still listed");
    }

    private sealed class Sink : IDeserializeErrorSink
    {
        public void LogError(string message) => throw new InvalidOperationException(message);
    }
}
