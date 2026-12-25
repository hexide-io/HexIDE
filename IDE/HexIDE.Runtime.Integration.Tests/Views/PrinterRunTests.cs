using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using HexIDE.IDE;
using HexIDE.Pdf;
using HexIDE.Runtime.Printing;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Running;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

public class PrinterRunTests
{
    [AvaloniaFact]
    public async Task Unloading_the_last_form_delivers_the_document()
    {
        // VB6's last-form exit was measured in row 8, oracle PR #7240.
        var project = FormProject("""
            Private Sub Form_Load()
                Printer.NewPage
                Unload Me
            End Sub
            """);
        var window = (VBFormRuntime)VBLoader.OpenWindow(project.StartupForm!);
        var program = VBLoader.PrepareForm(project.StartupForm!, window.Context, content => window.Content = content,
            null, VBLoader.OpenWindow);
        var output = new RecordingOutput();
        program.Interpreter.PrinterOutput = output;
        using var cancellation = new CancellationTokenSource();
        try
        {
            var run = VBLoader.StartAndShow(window.Context, cancellation.Token, window.Close, () =>
            {
                window.ShowForm();
                return new TaskCompletionSource().Task;
            }, window.Close);
            Dispatcher.UIThread.RunJobs();
            await run.WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
            output.Pages.Should().Equal(1);
            window.IsVisible.Should().BeFalse();
        }
        finally
        {
            cancellation.Cancel();
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaFact]
    public async Task Ide_stop_finalizes_the_open_document_and_reports_the_output_refusal()
    {
        // Stop follows #7107's provisional design rule. The oracle measured program-controlled exit only.
        var project = FormProject("""
            Private Sub Form_Load()
                Printer.NewPage
            End Sub
            """);
        var host = Substitute.For<IProgramHost>();
        host.NotImplementedYet.Returns("Not implemented yet: {0}");
        using var engine = new InterpreterRunEngine(new RunEngineServices(host,
            Substitute.For<IProgramDialogWindows>(), () => false, () => false));
        var start = engine.Prepare(project);
        start.Failure.Should().BeNull();
        var run = start.Run!;
        var completion = run.RunToEndAsync();
        try
        {
            Dispatcher.UIThread.RunJobs();
            completion.IsCompleted.Should().BeFalse("the form stays open until Stop");
        }
        finally
        {
            run.End();
            Dispatcher.UIThread.RunJobs();
        }

        var failure = await completion.WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
        failure.Should().NotBeNull();
        failure!.Text.Should().Contain("the IDE has no printed-documents folder for this run").And.Contain("#7107");
    }

    // The program is over by then, so the failure isn't its own to trap, and the run still ends by itself (#8551).
    [AvaloniaTheory]
    [InlineData("Unload Me")]
    [InlineData("End")]
    public async Task A_program_that_ends_with_a_page_still_open_ends_and_says_the_page_isn_t_saved(string ending)
    {
        var project = FormProject($"""
            Private Sub Form_Load()
                On Error Resume Next
                Printer.NewPage
                {ending}
                Debug.Print "went on"
            End Sub
            """);
        var printed = new List<string>();
        VBDebugConsole.Output += printed.Add;
        using var engine = new InterpreterRunEngine(Services(Host()));
        var run = engine.Prepare(project).Run!;
        try
        {
            var completion = run.RunToEndAsync();
            Dispatcher.UIThread.RunJobs();

            var failure = await completion.WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
            failure.Should().NotBeNull();
            failure!.Text.Should().Contain("What the program printed isn't saved.").And.Contain("#7107");
        }
        finally
        {
            VBDebugConsole.Output -= printed.Add;
            run.End();
            Dispatcher.UIThread.RunJobs();
        }
        // Unload ends a program once its code has finished. End ends it there.
        printed.Should().Equal(ending == "End" ? [] : ["went on"]);
    }

    // The program had the error from its own EndDoc and dealt with it. Its end has nothing to add (#8551).
    [AvaloniaTheory]
    [InlineData("Unload Me", true)]
    [InlineData("End", true)]
    [InlineData("", false)]
    public async Task A_program_that_handled_a_document_that_couldn_t_be_saved_ends_with_no_more_said(string ending, bool byItself)
    {
        var project = FormProject($"""
            Private Sub Form_Load()
                On Error Resume Next
                Printer.NewPage
                Printer.EndDoc
                Debug.Print Err.Number
                {ending}
            End Sub
            """);
        var printed = new List<string>();
        VBDebugConsole.Output += printed.Add;
        using var engine = new InterpreterRunEngine(Services(Host()));
        var run = engine.Prepare(project).Run!;
        try
        {
            var completion = run.RunToEndAsync();
            Dispatcher.UIThread.RunJobs();
            completion.IsCompleted.Should().Be(byItself);
            run.End();
            Dispatcher.UIThread.RunJobs();
            (await completion.WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken)).Should().BeNull();
        }
        finally
        {
            VBDebugConsole.Output -= printed.Add;
            run.End();
            Dispatcher.UIThread.RunJobs();
        }
        printed.Should().ContainSingle().Which.Trim().Should().Be("482");
    }

    // #7107, task 3.5: the IDE's run engine hands a run's printed documents to the folder its program host offers, asked
    // once, at the run's first EndDoc, and reports each one saved. Blank pages only, so no face is needed on any host.
    [AvaloniaFact]
    public async Task A_host_folder_is_asked_once_and_each_document_saved_there_is_reported()
    {
        var folder = Directory.CreateTempSubdirectory("hexide-host-printouts-").FullName;
        try
        {
            var project = FormProject("""
                Private Sub Form_Load()
                    Printer.Copies = 2
                    Printer.NewPage
                    Printer.EndDoc
                    Printer.NewPage
                    Printer.NewPage
                    Printer.EndDoc
                End Sub
                """);
            var host = Host();
            host.PrintedDocumentsFolder().Returns(folder);
            var reports = new List<PrintedDocumentReport>();
            host.When(h => h.DocumentPrinted(Arg.Any<PrintedDocumentReport>()))
                .Do(call => reports.Add(call.Arg<PrintedDocumentReport>()));

            var failure = await RunUntilStopped(host, project);

            failure.Should().BeNull();
            host.Received(1).PrintedDocumentsFolder();
            reports.Select(report => (report.Pages, report.Copies)).Should().Equal((1, 2), (2, 1));
            Directory.GetFiles(folder).Select(Path.GetFileName).Should()
                .BeEquivalentTo(reports.Select(report => report.Name));
            reports.Should().OnlyContain(report => PrintedDocumentName.Pattern().IsMatch(report.Name));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [AvaloniaTheory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("hexide-relative-printouts")]
    public async Task A_host_with_no_folder_or_a_relative_one_gives_EndDoc_a_printer_error_and_writes_nothing(string? offered)
    {
        // The program traps it and goes on, with whatever it had open (#8551).
        var project = FormProject("""
            Private Sub Form_Load()
                On Error Resume Next
                Printer.NewPage
                Printer.EndDoc
                Debug.Print Err.Number & " " & Err.Description
            End Sub
            """);
        var host = Host();
        host.PrintedDocumentsFolder().Returns(offered);
        var printed = new List<string>();
        VBDebugConsole.Output += printed.Add;

        try { (await RunUntilStopped(host, project)).Should().BeNull(); }
        finally { VBDebugConsole.Output -= printed.Add; }

        printed.Should().Equal("482 Printer error");
        host.DidNotReceive().DocumentPrinted(Arg.Any<PrintedDocumentReport>());
        if (offered is { Length: > 0 })
            Directory.Exists(Path.GetFullPath(offered)).Should().BeFalse();
    }

    [AvaloniaFact]
    public void Withdrawing_an_engine_puts_back_only_the_printing_hooks_it_set()
    {
        var first = new InterpreterRunEngine(Services(Host()));
        var firstFolder = HostPrinting.Folder;
        firstFolder.Should().NotBeNull();
        using (var second = new InterpreterRunEngine(Services(Host())))
        {
            HostPrinting.Folder.Should().NotBeSameAs(firstFolder);
            first.Dispose();
            HostPrinting.Folder.Should().NotBeNull("the engine registered last set it");
            HostPrinting.Printed.Should().NotBeNull();
        }
        HostPrinting.Folder.Should().BeNull("nothing a withdrawn engine installed outlives it");
        HostPrinting.Printed.Should().BeNull();
    }

    private static IProgramHost Host()
    {
        var host = Substitute.For<IProgramHost>();
        host.NotImplementedYet.Returns("Not implemented yet: {0}");
        return host;
    }

    private static RunEngineServices Services(IProgramHost host) =>
        new(host, Substitute.For<IProgramDialogWindows>(), () => false, () => false);

    // Runs the program until its Form_Load has run, then stops it as the IDE's Stop does, and returns what the run reported.
    private static async Task<RunFailure?> RunUntilStopped(IProgramHost host, ProjectDefinition project)
    {
        using var engine = new InterpreterRunEngine(Services(host));
        var start = engine.Prepare(project);
        start.Failure.Should().BeNull();
        var run = start.Run!;
        var completion = run.RunToEndAsync();
        try
        {
            Dispatcher.UIThread.RunJobs();
        }
        finally
        {
            run.End();
            Dispatcher.UIThread.RunJobs();
        }
        return await completion.WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
    }

    private static ProjectDefinition FormProject(string code)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "Probe");
        var source = $"""
            VERSION 5.00
            Begin VB.Form Form1
                Caption = "Printer lifecycle"
            End
            Attribute VB_Name = "Form1"
            {code}
            """.ReplaceLineEndings("\r\n");
        project.AddForm(new FormDeserializer().Deserialize(project, source, new Sink())!);
        return project;
    }

    private sealed class Sink : IDeserializeErrorSink
    {
        public void LogError(string message) => throw new InvalidOperationException(message);
    }

    private sealed class RecordingOutput : IPrinterOutput
    {
        internal List<int> Pages { get; } = [];
        public void Deliver(string title, IReadOnlyList<PdfPage> pages, int copies = 1) => Pages.Add(pages.Count);
    }
}
