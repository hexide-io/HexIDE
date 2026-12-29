using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit;
using HexIDE.Dialogs;
using HexIDE.Forms.ViewModels;
using HexIDE.Forms.Views;
using HexIDE.IDE;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Integration.Tests.Running;

public class EditAndContinueTests
{
    [AvaloniaTheory]
    [InlineData(true, false, false)]
    [InlineData(true, true, false)]
    [InlineData(false, false, false)]
    [InlineData(true, false, true)]
    public async Task Typing_only_skips_the_reset_prompt_at_a_stop_that_takes_edits(bool takesEdits, bool hasRange, bool running)
    {
        await using var session = new Session(takesEdits, hasRange);
        if (running)
            session.Debugger.State.Returns(DebugState.Running);
        session.Type("'");

        session.Editor.Document.Text.Should().Contain("'Debug.Print");
        if (takesEdits && !running)
            session.Prompts.Should().BeEmpty("the current stop takes this edit");
        else
            session.Prompts.Should().ContainSingle("the ordinary reset prompt still asks");
    }

    [AvaloniaTheory]
    [InlineData(MessageBoxResult.Cancel, "Module1", 3)]
    [InlineData(MessageBoxResult.Ok, null, 0)]
    public async Task A_refusal_reports_before_asking_and_either_answer_keeps_the_edits(
        MessageBoxResult answer, string? module, int line)
    {
        await using var session = new Session();
        var beforeEdit = session.Editor.Document.Text;
        session.Type("'");
        session.Debugger.When(debugger => debugger.Continue()).Do(_ => session.Refuse(module, line));
        var message = module is null ? "cannot apply this edit" : "Module1(3): cannot apply this edit";

        session.Continue();

        session.Prompts.Should().ContainSingle().Which.Text.Should().Be("This action will reset your project, proceed anyway?");
        (session.ImmediateAtPrompt?.ReplaceLineEndings("\n")).Should().Be(message + "\n");
        session.Runner.CodeEditNote().Should().Contain("P.Module1");
        session.Answer(answer);

        session.Editor.Document.Text.Should().NotBe(beforeEdit, "the response to a refused resume leaves the edit in place")
            .And.Contain("'Debug.Print");
        if (answer == MessageBoxResult.Cancel)
        {
            session.Runner.IsRunning.Should().BeTrue();
            session.Debugger.State.Should().Be(DebugState.Paused);
            session.Runner.CodeEditNote().Should().Contain("P.Module1");
            session.Continue();
            session.Prompts.Should().ContainSingle("each refused resume asks again");
            session.Root.Immediate.Document.Text.ReplaceLineEndings("\n").Should().Be($"{message}\n{message}\n");
        }
        else
        {
            session.Runner.IsRunning.Should().BeFalse();
            session.Debugger.State.Should().Be(DebugState.Stopped);
        }
    }

    [AvaloniaFact]
    public async Task A_restart_to_apply_edits_is_reported_in_Immediate()
    {
        await using var session = new Session();
        session.Debugger.EditsApplied += Raise.Event<Action<IReadOnlyList<string>>>(new List<string> { "Main", "Refresh" });
        Dispatcher.UIThread.RunJobs();

        session.Root.Immediate.Document.Text.ReplaceLineEndings("\n").Should().Be("Restarted procedures to apply edits: Main, Refresh.\n");
    }

    [AvaloniaFact]
    public async Task An_applied_edit_is_removed_from_the_runs_note()
    {
        await using var session = new Session();
        session.Type("'");
        session.Debugger.When(d => d.Continue()).Do(_ => session.ContinueAccepted());
        session.Runner.CodeEditNote().Should().Contain("Documents changed since the run started: P.Module1.");

        session.Continue();

        session.Runner.CodeEditNote().Should().BeNull("the run has the edited code");
    }

    [AvaloniaTheory]
    [InlineData("step into")]
    [InlineData("step over")]
    [InlineData("step out")]
    [InlineData("run to cursor")]
    public async Task An_accepted_resume_clears_the_runs_note_before_the_next_stop(string action)
    {
        await using var session = new Session();
        session.Type("'");
        session.Runner.CodeEditNote().Should().Contain("P.Module1");

        session.Debugger.When(d => d.StepInto()).Do(_ => RunWithoutStopping());
        session.Debugger.When(d => d.StepOver()).Do(_ => RunWithoutStopping());
        session.Debugger.When(d => d.StepOut()).Do(_ => RunWithoutStopping());
        session.Debugger.When(d => d.Continue()).Do(_ => RunWithoutStopping());

        switch (action)
        {
            case "step into": session.Root.StepInto(); break;
            case "step over": session.Root.StepOver(); break;
            case "step out": session.Root.StepOut(); break;
            case "run to cursor": session.Root.RunToCursor(); break;
        }

        Dispatcher.UIThread.RunJobs();
        session.Debugger.State.Should().Be(DebugState.Running);
        session.Runner.CodeEditNote().Should().BeNull("the engine took the edit before the next stop");

        void RunWithoutStopping()
        {
            session.Debugger.State.Returns(DebugState.Running);
            session.Debugger.CurrentStop.Returns((StoppedInfo?)null);
        }
    }

    [AvaloniaTheory]
    [InlineData("continue")]
    [InlineData("step into")]
    [InlineData("step over")]
    [InlineData("step out")]
    [InlineData("run to cursor")]
    [InlineData("set next statement")]
    public async Task An_edited_modules_breakpoints_are_resent_before_the_resume(string action)
    {
        await using var session = new Session();
        var before = session.Editor.Document.GetLineByOffset(session.Editor.CaretOffset).LineNumber;
        session.Composition.BreakpointService.Toggle(session.Code.Identity, before);
        session.Type("' added line\n    ");
        session.Composition.BreakpointService.GetBreakpoints(session.Code.Identity).Should().Equal(before + 1);
        session.Runner.CodeEditNote().Should().Contain("P.Module1");

        var calls = new List<string>();
        var line = before + 1;
        session.Debugger.When(d => d.SetBreakpoints("Module1", Arg.Any<IReadOnlyCollection<int>>())).Do(call =>
            calls.Add("breakpoints " + string.Join(", ", call.Arg<IReadOnlyCollection<int>>())));
        session.Debugger.When(d => d.Continue()).Do(_ =>
        {
            if (action != "run to cursor") calls.Add("continue");
            session.ContinueAccepted();
        });
        session.Debugger.When(d => d.StepInto()).Do(_ => Stepped("step into"));
        session.Debugger.When(d => d.StepOver()).Do(_ => Stepped("step over"));
        session.Debugger.When(d => d.StepOut()).Do(_ => Stepped("step out"));
        session.Debugger.When(d => d.RunToCursor("Module1", line)).Do(_ => calls.Add("run to cursor"));
        session.Debugger.SetNextStatement("Module1", line).Returns(_ =>
        {
            calls.Add("set next statement");
            return true;
        });

        switch (action)
        {
            case "continue": session.Continue(); break;
            case "step into": session.Root.StepInto(); break;
            case "step over": session.Root.StepOver(); break;
            case "step out": session.Root.StepOut(); break;
            case "run to cursor": session.Root.RunToCursor(); break;
            case "set next statement": session.Root.SetNextStatement(); break;
        }

        calls.Should().Equal($"breakpoints {line}", action);
        session.Module.Code.Should().Contain("' added line", "the edited text reached the model the engine reads");
        session.Runner.CodeEditNote().Should().BeNull("the resume took the edited document");

        void Stepped(string step)
        {
            calls.Add(step);
            session.Debugger.Stopped += Raise.Event<Action<StoppedInfo>>(session.Stop with { Line = line });
        }
    }

    private sealed class Session : IAsyncDisposable
    {
        private readonly Application app = Application.Current!;
        private readonly FieldInfo lifetime = typeof(Application).GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
            .Single(field => field.FieldType == typeof(IApplicationLifetime));
        private readonly object? previousLifetime;
        private readonly Window window = new() { Width = 900, Height = 600 };
        private readonly NoProviderComposition noProvider = new();
        private readonly IDisposable registration;

        internal DISetup Composition => noProvider.Composition;
        internal MainViewViewModel Root { get; }
        internal IProjectRunnerService Runner => Composition.ProjectRunnerService;
        internal IDebugController Debugger { get; } = Substitute.For<IDebugController>();
        internal ModuleDefinition Module { get; }
        internal CodeEditorViewModel Code { get; }
        internal TextEditor Editor { get; }
        internal StoppedInfo Stop { get; }
        internal string? ImmediateAtPrompt { get; private set; }
        internal IEnumerable<MessageBox> Prompts => window.OwnedWindows.Select(w => w.Content).OfType<MessageBox>();

        internal Session(bool takesEdits = true, bool hasRange = false)
        {
            Root = Composition.Root;
            var desktop = Substitute.For<IClassicDesktopStyleApplicationLifetime>();
            desktop.MainWindow.Returns(window);
            desktop.Windows.Returns(new[] { window });
            previousLifetime = lifetime.GetValue(app);
            lifetime.SetValue(app, desktop);
            window.PropertyChanged += (_, change) =>
            {
                if (change.Property == InputElement.IsEnabledProperty && !window.IsEnabled)
                    ImmediateAtPrompt = Root.Immediate.Document.Text;
            };

            var project = new ProjectDefinition(VBProjectType.EXE, "P") { StartsAtSubMain = true };
            Module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
            Module.UpdateCode("Sub Main()\r\n    Debug.Print 1\r\nEnd Sub\r\n");
            project.AddModule(Module);
            Composition.ProjectManager.AddProject(project);
            Composition.ProjectManager.StartupProject = project;

            var finished = new TaskCompletionSource<RunFailure?>();
            var run = Substitute.For<IEngineRun>();
            run.RunToEndAsync().Returns(finished.Task);
            run.When(r => r.End()).Do(_ => finished.TrySetResult(null));
            var engine = Substitute.For<IRunEngine>();
            engine.Debugger.Returns(Debugger);
            engine.Program.Returns(new EmptyRunningProgram());
            engine.Runs(project).Returns(true);
            engine.RefusesToStart(project).Returns((string?)null);
            engine.PrepareAsync(default!, default).ReturnsForAnyArgs(RunStart.Started(run));
            var host = new HexIDE.Addins.AddinOwnedHost(Composition.HexIdeHost, null!, HexIDE.Desktop.BasicProviderComposition.Origin);
            registration = host.RegisterRunEngine(_ => engine);
            Debugger.IsSessionActive.Returns(true);
            Debugger.When(d => d.Stop()).Do(_ => Debugger.State.Returns(DebugState.Stopped));

            Composition.EditorService.EditCode(Module);
            Code = (CodeEditorViewModel)Composition.DocumentDockService.ActiveDocument!;
            var view = new CodeEditorView { DataContext = Code };
            window.Content = view;
            window.Show();
            Runner.RunProject(project);
            Dispatcher.UIThread.RunJobs();
            Editor = view.FindControl<TextEditor>("TextEditor")!;
            Editor.TextArea.Focus();
            Editor.CaretOffset = Code.Document.Text.IndexOf("Debug.Print", StringComparison.Ordinal);
            Stop = new StoppedInfo(StopReason.Breakpoint, "Module1", 3)
            {
                TakesEditsOnResume = takesEdits,
                EditableLines = hasRange ? new EditableLineRange(2, 2, false) : null,
            };
            Debugger.State.Returns(DebugState.Paused);
            Debugger.CurrentStop.Returns(Stop);
            Debugger.Stopped += Raise.Event<Action<StoppedInfo>>(Stop);
            Dispatcher.UIThread.RunJobs();
            Editor.CaretOffset = Code.Document.Text.IndexOf("Debug.Print", StringComparison.Ordinal);
        }

        internal void Type(string text)
        {
            Editor.TextArea.RaiseEvent(new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = text });
            Dispatcher.UIThread.RunJobs();
        }

        internal void Continue()
        {
            Root.StartDefaultProjectCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
        }

        internal void Refuse(string? module, int line) => Debugger.ResumeRefused += Raise.Event<Action<ResumeRefusal>>(
            new ResumeRefusal("cannot apply\r\n\r\nthis edit", module, line));

        internal void ContinueAccepted()
        {
            Debugger.State.Returns(DebugState.Running);
            Debugger.CurrentStop.Returns((StoppedInfo?)null);
            Debugger.Continued += Raise.Event<Action>();
        }

        internal void Answer(MessageBoxResult answer)
        {
            var button = Prompts.Single().GetVisualDescendants().OfType<Button>()
                .Single(b => Equals(b.Content, answer == MessageBoxResult.Ok ? "OK" : "Cancel"));
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
        }

        public async ValueTask DisposeAsync()
        {
            foreach (var prompt in window.OwnedWindows.ToArray()) prompt.Close();
            Runner.EndProject();
            window.Close();
            Composition.DocumentDockService.CloseDocument(Code);
            Composition.ProjectManager.UnloadProject(Module.Owner);
            lifetime.SetValue(app, previousLifetime);
            registration.Dispose();
            await noProvider.DisposeAsync();
        }
    }
}
