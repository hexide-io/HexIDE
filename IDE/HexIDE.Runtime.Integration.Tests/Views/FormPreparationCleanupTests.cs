using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using HexIDE.IDE;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.ProjectElements;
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
        var start = PrepareInSingleView(project, hosted);

        start.Failure.Should().NotBeNull();
        start.Failure!.Text.Should().StartWith("Form1|refused<");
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

    // #7622 records the saved 0 to 3 range. The out-of-range cases exercise HexIDE's refusal for hand-edited files.
    [AvaloniaTheory]
    [InlineData(99)]
    [InlineData(-1)]
    public void An_invalid_desktop_startup_position_refuses_before_allocating_a_window(int position)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var form = AddSavedForm(project, "Form1", position);
        var windows = new List<VBFormRuntime>();
        using var observation = ObserveDesktopWindows("Form1", windows);
        using var cancel = new CancellationTokenSource();
        try
        {
            for (var i = 0; i < 3; i++)
            {
                VBFormRuntime? window = null;
                Action run = () => { _ = VBLoader.RunForm(form, cancel.Token, out window); };

                run.Should().ThrowExactly<NotImplementedException>().Which.Message.Should()
                    .Contain(FormattableString.Invariant($"Form1.StartUpPosition = {position}"));
                window.Should().BeNull();
            }
            windows.Should().BeEmpty();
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
    public void An_invalid_single_view_startup_position_refuses_and_closes_its_hosted_form()
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        project.StartupForm = AddSavedForm(project, "Form1", 99);
        var hosted = Substitute.For<IHostedForm>();
        hosted.Window.Returns(new ContentControl());

        var start = PrepareInSingleView(project, hosted);

        hosted.Received(1).Close();
        start.Failure.Should().NotBeNull();
        start.Failure!.Text.Should().StartWith("Form1|refused<").And.Contain("Form1.StartUpPosition = 99");
        _ = hosted.DidNotReceive().Show(Arg.Any<bool>());
    }

    [AvaloniaFact]
    public void An_invalid_secondary_startup_position_refuses_before_allocating_its_window()
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var startup = AddSavedForm(project, "Form1", 0, """
            Private Sub Form_Load()
                Form2.Show
            End Sub
            """);
        project.StartupForm = startup;
        AddSavedForm(project, "Form2", 99);
        var secondary = new List<VBFormRuntime>();
        using var observation = ObserveDesktopWindows("Form2", secondary);
        var faults = new List<Exception>();
        void OnFaulted(VBWindowContext _, Exception error) => faults.Add(error);
        VBWindowContext.Faulted += OnFaulted;
        using var cancel = new CancellationTokenSource();
        VBFormRuntime? window = null;
        try
        {
            _ = VBLoader.RunForm(startup, cancel.Token, out window);
            Dispatcher.UIThread.RunJobs();

            faults.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>()
                .Which.Message.Should().Contain("Form2.StartUpPosition = 99");
            secondary.Should().BeEmpty();
        }
        finally
        {
            VBWindowContext.Faulted -= OnFaulted;
            cancel.Cancel();
            window?.Close();
            foreach (var created in secondary)
                created.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_hosted_form_whose_setup_throws_closes_and_reports_the_setup_failure(bool closeThrows)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        project.StartupForm = AddSavedForm(project, "Form1", 0);
        var hosted = Substitute.For<IHostedForm>();
        hosted.Window.Returns(new ContentControl());
        hosted.When(form => form.SetContent(Arg.Any<Control>()))
            .Do(_ => throw new InvalidOperationException("The hosted form setup failed."));
        if (closeThrows)
            hosted.When(form => form.Close()).Do(_ => throw new ArgumentException("The close failed."));

        var start = PrepareInSingleView(project, hosted);

        start.Failure.Should().NotBeNull();
        start.Failure!.Text.Should().StartWith("Form1|")
            .And.Contain("System.InvalidOperationException: The hosted form setup failed.");
        hosted.Received(1).Close();
    }

    [AvaloniaFact]
    public void A_desktop_form_whose_client_width_throws_during_setup_closes_its_window()
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var form = AddSavedForm(project, "Form1", 0);
        // The reader now recovers a negative saved width (#7675). Inject it into the model to exercise window setup.
        form.Components[0].SetProperty(VBProperties.WidthProperty, -1d);
        var windows = new List<VBFormRuntime>();
        using var observation = ObserveDesktopWindows("Form1", windows);
        using var cancel = new CancellationTokenSource();
        try
        {
            Action run = () => { _ = VBLoader.RunForm(form, cancel.Token, out _); };

            run.Should().ThrowExactly<ArgumentException>();
            windows.Should().ContainSingle().Which.PlatformImpl.Should().BeNull();
        }
        finally
        {
            cancel.Cancel();
            foreach (var window in windows)
                window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    // #7675, VB6 SP6 native and p-code (oracle PR #7676).
    [AvaloniaTheory]
    [InlineData(0)]
    [InlineData(2)]
    public void A_negative_saved_client_width_shows_the_default_rectangle(int startUpPosition)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var source = $"""
            VERSION 5.00
            Begin VB.Form Form1
               Caption = "Form1"
               ClientLeft = 9000
               ClientTop = 6000
               ClientWidth = -100
               ClientHeight = 3000
               StartUpPosition = {startUpPosition}
            End
            Attribute VB_Name = "Form1"
            """;
        var form = new FormDeserializer().Deserialize(project, source.ReplaceLineEndings("\r\n"),
            Substitute.For<IDeserializeErrorSink>())!;
        project.AddForm(form);
        using var cancel = new CancellationTokenSource();
        var debug = new DebugController { TimeSliceMs = -1 };
        debug.Reset();
        VBFormRuntime? window = null;
        try
        {
            _ = VBLoader.RunForm(form, cancel.Token, out window, debug);
            Dispatcher.UIThread.RunJobs();

            window.IsVisible.Should().BeTrue();
            var area = window.Screens.ScreenFromWindow(window)!.WorkingArea;
            FormPosition.Read(window, vertical: false).Should().Be(startUpPosition == 0 ? 0 : (area.Width * 15 - 4800) / 2);
            FormPosition.Read(window, vertical: true).Should().Be(startUpPosition == 0 ? 0 : (area.Height * 15 - 3600) / 2);
            FormFrame.Read(window, vertical: false).Should().Be(4800);
            FormFrame.Read(window, vertical: true).Should().Be(3600);
        }
        finally
        {
            cancel.Cancel();
            window?.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaTheory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void A_valid_saved_startup_position_makes_and_shows_its_window(int position)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var form = AddSavedForm(project, "Form1", position);
        using var cancel = new CancellationTokenSource();
        var debug = new DebugController { TimeSliceMs = -1 };
        debug.Reset();
        try
        {
            _ = VBLoader.RunForm(form, cancel.Token, out var window, debug);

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

    private static FormDefinition AddSavedForm(ProjectDefinition project, string name, int position, string code = "")
    {
        // Invariant, so a culture whose minus sign isn't "-" writes the line VB6 would (sv-SE writes U+2212).
        var source = FormattableString.Invariant($"""
            VERSION 5.00
            Begin VB.Form {name}
               Caption = "{name}"
               ClientHeight = 1500
               ClientWidth = 3000
               StartUpPosition = {position}
            End
            Attribute VB_Name = "{name}"
            {code}
            """);
        var form = new FormDeserializer().Deserialize(project, source.ReplaceLineEndings("\r\n"),
            Substitute.For<IDeserializeErrorSink>())!;
        project.AddForm(form);
        return form;
    }

    // The title is set before the width and startup location, so this sees even a window the caller never receives.
    private static IDisposable ObserveDesktopWindows(string caption, List<VBFormRuntime> windows) =>
        Window.TitleProperty.Changed.AddClassHandler<VBFormRuntime>((window, _) =>
        {
            if (window.Title == caption)
                windows.Add(window);
        });

    private static RunStart PrepareInSingleView(ProjectDefinition project, IHostedForm hosted)
    {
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
        host.Received(1).CreateForm(Arg.Any<HostedFormRequest>());
        return start;
    }
}
