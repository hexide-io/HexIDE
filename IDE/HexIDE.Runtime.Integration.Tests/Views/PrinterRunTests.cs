using System;
using System.Collections.Generic;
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
        failure!.Text.Should().Contain("saving a printed document").And.Contain("#7107");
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
        public void Deliver(string title, IReadOnlyList<PdfPage> pages) => Pages.Add(pages.Count);
    }
}
