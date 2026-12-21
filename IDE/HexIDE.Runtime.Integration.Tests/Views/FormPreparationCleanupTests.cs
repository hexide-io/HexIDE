using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Threading;
using HexIDE.IDE;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.Running;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

// The unshown window from a refused form must be closed by the route that allocated it (#7544).
public class FormPreparationCleanupTests
{
    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(3)]
    public async Task A_refused_desktop_startup_closes_every_window_it_created(int attempts)
    {
        var project = await UnloadedUserControlTests.LoadProject(insidePictureBox: false);
        var windows = new List<VBFormRuntime>();
        using var cancel = new CancellationTokenSource();
        try
        {
            for (var i = 0; i < attempts; i++)
            {
                VBFormRuntime? window = null;
                try
                {
                    Action run = () => { _ = VBLoader.RunForm(project.StartupForm!, cancel.Token, out window); };
                    run.Should().ThrowExactly<NotImplementedException>();
                }
                finally
                {
                    if (window is not null)
                        windows.Add(window);
                }
            }

            windows.Should().HaveCount(attempts).And.OnlyHaveUniqueItems();
            windows.Should().AllSatisfy(window => window.PlatformImpl.Should().BeNull("the unshown window should have closed"));
        }
        finally
        {
            cancel.Cancel();
            foreach (var window in windows)
                window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaFact]
    public async Task A_refused_secondary_form_closes_its_window()
    {
        var project = await UnloadedUserControlTests.LoadProject(insidePictureBox: false, gaugeFormName: "Form2");
        const string source = """
            VERSION 5.00
            Begin VB.Form Form1
               ClientHeight = 1500
               ClientWidth = 3000
            End
            Attribute VB_Name = "Form1"
            Private Sub Form_Load()
                Form2.Show
            End Sub
            """;
        var form = new FormDeserializer().Deserialize(project, source.ReplaceLineEndings("\r\n"),
            Substitute.For<IDeserializeErrorSink>())!;
        project.AddForm(form);
        project.StartupForm = form;

        var startup = (VBFormRuntime)VBLoader.OpenWindow(form);
        var secondary = new List<VBFormRuntime>();
        var faults = new List<Exception>();
        void OnFaulted(VBWindowContext _, Exception error) => faults.Add(error);
        VBWindowContext.Faulted += OnFaulted;
        using var cancel = new CancellationTokenSource();
        try
        {
            VBLoader.PrepareForm(form, startup.Context, startup.SetContent, debugController: null, openForm: definition =>
            {
                definition.Name.Should().Be("Form2");
                var window = (VBFormRuntime)VBLoader.OpenWindow(definition);
                secondary.Add(window);
                return window;
            });
            _ = VBLoader.StartAndShow(startup.Context, cancel.Token, startup.Close, () =>
            {
                startup.ShowForm();
                return Task.CompletedTask;
            }, closeUnshown: startup.Close);
            Dispatcher.UIThread.RunJobs();

            faults.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>();
            secondary.Should().NotBeEmpty();
            secondary.Should().AllSatisfy(window => window.PlatformImpl.Should().BeNull("Form2 was refused during preparation"));
        }
        finally
        {
            VBWindowContext.Faulted -= OnFaulted;
            cancel.Cancel();
            startup.Close();
            foreach (var window in secondary)
                window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    // The failure is the refusal itself, also when closing the hosted form throws (Astra's first-pass review of #7544).
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_refused_single_view_startup_closes_its_hosted_form(bool closeThrows)
    {
        var project = await UnloadedUserControlTests.LoadProject(insidePictureBox: false);
        var hosted = Substitute.For<IHostedForm>();
        hosted.Window.Returns(new ContentControl());
        if (closeThrows)
            hosted.When(form => form.Close()).Do(_ => throw new InvalidOperationException("The close failed."));
        var host = Substitute.For<IProgramHost>();
        host.CreateForm(Arg.Any<HostedFormRequest>()).Returns(hosted);
        // Formats of the test's own, so the failure reads as a refusal without pinning the refusal's wording.
        host.NotImplementedYet.Returns("refused<{0}>");
        host.StartupFormFailedToLoad(Arg.Any<string>(), Arg.Any<string>())
            .Returns(call => $"{call.ArgAt<string>(0)}|{call.ArgAt<string>(1)}");
        var services = new RunEngineServices(host, Substitute.For<IProgramDialogWindows>(), () => false, () => true);
        using var engine = new InterpreterRunEngine(services);

        // Prepare sets the process-wide default form icon (#5707).
        var previousIcon = VBLoader.DefaultFormIcon;
        RunStart start;
        try
        {
            start = engine.Prepare(project);
        }
        finally
        {
            VBLoader.DefaultFormIcon = previousIcon;
        }

        start.Failure.Should().NotBeNull();
        start.Failure!.Text.Should().StartWith("Form1|refused<");
        host.Received(1).CreateForm(Arg.Any<HostedFormRequest>());
        hosted.Received(1).Close();
        _ = hosted.DidNotReceive().Show(Arg.Any<bool>());
    }

    [AvaloniaFact]
    public async Task A_prepared_desktop_startup_keeps_its_window_until_it_is_shown()
    {
        var project = await UnloadedUserControlTests.LoadProject(insidePictureBox: false, validControl: true);
        using var cancel = new CancellationTokenSource();
        // Yield at the first debugger gate so the window can be checked before the form is shown.
        var debug = new DebugController { TimeSliceMs = -1 };
        debug.Reset();
        try
        {
            _ = VBLoader.RunForm(project.StartupForm!, cancel.Token, out var window, debug);

            window.IsVisible.Should().BeFalse();
            window.PlatformImpl.Should().NotBeNull();
            Dispatcher.UIThread.RunJobs();
            window.IsVisible.Should().BeTrue();
        }
        finally
        {
            cancel.Cancel();
            Dispatcher.UIThread.RunJobs();
        }
    }
}
