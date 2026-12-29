using System.Collections.Generic;
using System.Reflection;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using HexIDE.Debugging;
using HexIDE.Desktop.Server;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Integration.Tests.Views;

/// <summary>
/// A start that never becomes a run is reported as one (#759): a syntax error outside a procedure's body in any module the run loads, no startup
/// form, and a Sub Main project with no usable Main or with two. Each was a message box nothing recorded, or arrived
/// as a run that ended, so <c>run_project</c> answered that the program had run.
/// </summary>
public class SyntaxErrorAtStartTests
{
    private sealed class NullSink : IDeserializeErrorSink
    {
        public static readonly NullSink Instance = new();
        public void LogError(string _) { }
    }

    // VB6's own words, as a compile error, whichever path finds it.
    private const string MustHaveStartupForm = "Compile error:\n\nMust have startup form or Sub Main()";

    // #7204 uses the /make page's module-level End Sub row for failed starts.
    private const string OutsideProcedure = "Compile error:\n\nInvalid outside procedure";

    private static string EndSubDetail(string module, int line, bool classModule = false)
    {
        var diagnostic = classModule ? "no viable alternative at input 'End Sub'" : "mismatched input 'End Sub' expecting <EOF>";
        return $"Parser: {diagnostic} in {module}, line {line}:0\nOffending symbol: End Sub";
    }

    private static string FormWithLoad(string body, string beforeLoad) =>
        "VERSION 5.00\r\n"
      + "Begin VB.Form Form1 \r\n"
      + "   Caption         =   \"Form1\"\r\n"
      + "   ClientHeight    =   3000\r\n"
      + "   ClientWidth     =   4000\r\n"
      + "End\r\n"
      + "Attribute VB_Name = \"Form1\"\r\n"
      + beforeLoad
      + "Private Sub Form_Load()\r\n"
      + body
      + "End Sub\r\n";

    private sealed record Harness(
        ProjectRunnerService Runner, IWindowManager Windows, DebugController Controller,
        List<(string Text, ErrorLocation? Where, string? ParserDetail)> Reported);

    private static Harness Runner(ProjectDefinition project)
    {
        var windows = Substitute.For<IWindowManager>();
        var controller = new DebugController();
        var projects = Substitute.For<IProjectManager>();
        projects.StartupProject.Returns(project);
        var localization = Substitute.For<ILocalizationService>();
        localization.GetString("Str.ProjectRunner.StartupFormFailedToLoad")
            .Returns("Form '{0}' could not be loaded, so the project did not start.\n\n{1}");
        localization.GetString("Str.ProjectRunner.NotImplementedYet").Returns("HexIDE does not implement this yet:\n\n{0}");
        var runner = TestRunners.WithInterpreter(
            Substitute.For<IEventBus>(), windows, projects, localization, controller, Substitute.For<IBreakpointService>(),
            new WatchService(), new RunScope());
        var reported = new List<(string, ErrorLocation?, string?)>();
        runner.StartFailed += message => reported.Add((message, runner.FailureLocation,
            ((IProjectRunnerService)runner).ReportedFailure?.Failure.ParserDetail));
        return new Harness(runner, windows, controller, reported);
    }

    private static ModuleDefinition AddModule(ProjectDefinition project, string name, ModuleKind kind, string code)
    {
        var module = new ModuleDefinition(project, name, kind);
        module.UpdateCode(code);
        project.AddModule(module);
        return module;
    }

    private static ProjectDefinition FormProject(string loadBody = "", string beforeLoad = "")
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        project.AddForm(new FormDeserializer().Deserialize(project, FormWithLoad(loadBody, beforeLoad), NullSink.Instance)!);
        return project;
    }

    private static ProjectDefinition SubMainProject() => new(VBProjectType.EXE, "P") { StartsAtSubMain = true };

    /// <returns>The single failure reported, after checking that nothing ran or stayed claimed.</returns>
    private static string AssertAStartThatNeverRan(Harness h)
    {
        h.Windows.DidNotReceiveWithAnyArgs().MessageBox(default!, default, default, default);
        h.Runner.IsRunning.Should().BeFalse();
        h.Runner.RunningProject.Should().BeNull("a project that never started must not stay claimed");
        h.Controller.IsSessionActive.Should().BeFalse();
        return h.Reported.Should().ContainSingle("the failure is reported once, before the start call returns").Subject.Text;
    }

    // F5 dialog and current line measured in #5236, on the oracle page above.
    [AvaloniaTheory]
    [InlineData("frm", true, "End Sub", "Form1", 8)]
    [InlineData("bas", true, "End Sub", "Broken", 2)]
    [InlineData("bas", false, "End Sub", "Broken", 2)]
    [InlineData("bas", true, "x += 2", "Broken", 3)]
    public Task F5_shows_the_compile_error_after_revealing_its_line(
        string kind, bool loaded, string statement, string module, int line) =>
        CheckF5Error(kind, loaded, statement, module, line, deferred: false);

    // #7204: the dialog gives the fault's line, while Debug will break on the declaration.
    [AvaloniaFact]
    public Task F5_shows_the_deferred_error_location_in_the_dialog() =>
        CheckF5Error("frm", true, "If Then", "Form1", 9, deferred: true);

    private static async Task CheckF5Error(string kind, bool loaded, string statement, string module, int line, bool deferred)
    {
        await using var owned = new RealComposition();
        var c = owned.Composition;
        var root = c.Root;
        c.LocalizationService.Apply("en");
        var isParseFailure = statement == "End Sub" || deferred;
        var project = kind != "frm" ? SubMainProject()
            : deferred ? FormProject($"    {statement}\r\n") : FormProject(beforeLoad: statement + "\r\n");
        if (kind == "bas")
            AddModule(project, module, ModuleKind.StandardModule, FailedModule(statement));
        if (loaded)
            c.ProjectManager.AddProject(project);
        else
            c.ProjectManager.StartupProject = project;

        using var context = new IdeContext(c.ProjectManager, c.DocumentDockService, c.LspClient, c.EditorService,
            c.ProjectRunnerService, null!, null!, null!, null!, null!, root, null!, null!, null!, null!, null!, null!,
            c.LocalizationService, null!);
        var view = new MainView { DataContext = root, Focusable = true };
        var window = new Window { Content = view, Width = 1000, Height = 700 };
        var desktop = Substitute.For<IClassicDesktopStyleApplicationLifetime>();
        desktop.MainWindow.Returns(window);
        desktop.Windows.Returns([window]);
        var app = Application.Current!;
        var lifetime = typeof(Application).GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
            .Single(field => field.FieldType == typeof(IApplicationLifetime));
        var previousLifetime = lifetime.GetValue(app);
        var locator = new ViewLocator();
        app.DataTemplates.Add(locator);
        (string Module, int Line, string Text)? caret = null;
        using var opened = Window.WindowOpenedEvent.AddClassHandler<Window>((dialog, _) =>
        {
            if (dialog.DataContext is not RuntimeErrorViewModel || root.ActiveCodeDocument is not { } editor)
                return;
            var current = editor.Document.GetLineByOffset(editor.CaretOffset);
            caret = (editor.Identity.Name, current.LineNumber, editor.Document.GetText(current).Trim());
        });
        try
        {
            lifetime.SetValue(app, desktop);
            window.Show();
            view.Focus().Should().BeTrue();
            window.KeyPress(Key.F5, RawInputModifiers.None, PhysicalKey.F5, null);
            window.KeyRelease(Key.F5, RawInputModifiers.None, PhysicalKey.F5, null);
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

            var dialog = window.OwnedWindows.Single().DataContext.Should().BeOfType<RuntimeErrorViewModel>().Subject;
            var result = await new HexIdeTools(context).GetLastRuntimeErrorAsync(TestContext.Current.CancellationToken);
            using var json = JsonDocument.Parse(JsonSerializer.Serialize(result, ReplyJson.Options));
            using var assertions = new AwesomeAssertions.Execution.AssertionScope();
            var message = deferred ? "Syntax error" : isParseFailure ? "Invalid outside procedure"
                : "+= isn't part of VB6, VBA or VBScript, so this interpreter doesn't run it.";
            var expected = $"Compile error:\n\n{message}";
            if (loaded && !deferred)
                caret.Should().Be((module, line, statement));
            else
            {
                caret.Should().BeNull();
                expected += $"\nin {module}, line {line}";
            }
            dialog.ErrorText.ReplaceLineEndings("\n").Should().Be(expected);
            result.Message!.ReplaceLineEndings("\n").Should().Be($"Compile error:\n\n{message}");
            result.Module.Should().Be(module);
            result.Line.Should().Be(line);
            var hasDetail = json.RootElement.TryGetProperty("parserDetail", out var detail);
            hasDetail.Should().Be(isParseFailure);
            if (deferred)
            {
                c.ProjectRunnerService.IsRunning.Should().BeTrue();
                dialog.CanDebug(null).Should().BeTrue();
                result.ParserDetail.Should().Contain($"in {module}, line {line}:");
            }
            else if (hasDetail && isParseFailure)
                detail.GetString()!.ReplaceLineEndings("\n").Should().Be(EndSubDetail(module, line));
        }
        finally
        {
            if (c.ProjectRunnerService.IsRunning)
                c.ProjectRunnerService.EndProject();
            foreach (var dialog in window.OwnedWindows.ToArray()) dialog.Close();
            window.Close();
            app.DataTemplates.Remove(locator);
            lifetime.SetValue(app, previousLifetime);
            c.ProjectManager.UnloadAllProjects();
            c.ProjectManager.StartupProject = null;
        }
    }

    private static string FailedModule(string statement) => statement == "End Sub"
        ? "End Sub\r\nSub Main()\r\nEnd Sub\r\n"
        : $"Sub Main()\r\n    {statement}\r\nEnd Sub\r\n";

    // #3960: the same whole-file line the code window shows, through a real failed start.
    [AvaloniaTheory]
    [InlineData("bas", "End Sub", 2)]
    [InlineData("bas", "x += 2", 3)]
    [InlineData("cls", "End Sub", 14)]
    [InlineData("cls", "x += 2", 15)]
    [InlineData("frm", "End Sub", 8)]
    [InlineData("frm", "x += 2", 9)]
    public void A_parse_failure_reports_its_file_location(string kind, string statement, int line)
    {
        var project = kind == "frm"
            ? statement == "End Sub" ? FormProject(beforeLoad: "End Sub\r\n") : FormProject("    " + statement + "\r\n")
            : SubMainProject();
        if (kind != "frm")
            AddModule(project, "Broken", kind == "bas" ? ModuleKind.StandardModule : ModuleKind.ClassModule,
                FailedModule(statement));
        if (kind == "cls")
            AddModule(project, "Entry", ModuleKind.StandardModule, "Sub Main()\r\nEnd Sub\r\n");
        var h = Runner(project);
        var module = kind == "frm" ? "Form1" : "Broken";

        h.Runner.RunProject(project);

        var message = AssertAStartThatNeverRan(h).ReplaceLineEndings("\n");
        if (statement == "x += 2")
        {
            message.Should().Be("Compile error:\n\n+= isn't part of VB6, VBA or VBScript, so this interpreter doesn't run it.");
            h.Reported.Single().ParserDetail.Should().BeNull();
        }
        else
        {
            message.Should().Be(OutsideProcedure);
            h.Reported.Single().ParserDetail!.ReplaceLineEndings("\n").Should().Be(EndSubDetail(module, line, kind == "cls"));
        }
        h.Reported.Single().Where.Should().Be(new ErrorLocation(module, line));
        h.Runner.FailureLocation.Should().BeNull("only available while reporting");
    }

    [AvaloniaFact]
    public void A_startup_form_with_a_syntax_error_is_a_failed_start_naming_the_form()
    {
        var project = FormProject(beforeLoad: "End Sub\r\n");
        var h = Runner(project);

        h.Runner.RunProject(project);

        CheckOutsideProcedure(h, "Form1", 8);
    }

    [AvaloniaTheory]
    [InlineData("    If Then\r\n", false)]
    [InlineData("", true)]   // the positive control: a clean form is shown, once
    public void The_single_view_host_parses_a_form_before_it_shows_it(string loadBody, bool shown)
    {
        // RunFormInBrowser showed the form's window before parsing its code, so a syntax error left a window behind a
        // failed start, which nothing would close. It now parses first, as VBLoader.RunForm does.
        var project = FormProject(loadBody);
        var h = Runner(project);
        // The show may come after RunProject returns: any statement the debugger gates can yield to the dispatcher once
        // its time slice is due, and since #4449 a startup Form_Load's declaration and End Sub are gated too. Whether
        // 15 ms had passed decided this case, so it passed on one machine and failed on another. Yield at every gate,
        // then drain, so the case is the same everywhere: the worst case, under which the form must still be shown once.
        h.Controller.TimeSliceMs = -1;
        var wasSingleView = HexIDE.Static.SingleView;
        HexIDE.Static.SingleView = true;
        try
        {
            h.Runner.RunProject(project);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();

            if (shown)
            {
                h.Windows.ReceivedWithAnyArgs(1).ShowManagedWindow(default!);
                h.Reported.Should().BeEmpty();
            }
            else
            {
                AssertAStartThatNeverRan(h).Should().StartWith("Compile error:");
                h.Windows.DidNotReceiveWithAnyArgs().ShowManagedWindow(default!);
            }
        }
        finally
        {
            if (h.Runner.IsRunning)
                h.Runner.EndProject();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            HexIDE.Static.SingleView = wasSingleView;
        }
    }

    [AvaloniaFact]
    public void A_syntax_error_in_a_module_on_the_form_path_names_that_module()
    {
        // It was blamed on the startup form, whose code was fine, so the person fixed the wrong file.
        var project = FormProject();
        AddModule(project, "Helpers", ModuleKind.StandardModule, "End Sub\r\nSub Help()\r\nEnd Sub\r\n");
        var h = Runner(project);

        h.Runner.RunProject(project);

        // Line 2 of the file: the module's Attribute VB_Name line is line 1, as the code window counts (#273).
        CheckOutsideProcedure(h, "Helpers", 2);
    }

    [AvaloniaFact]
    public void A_Sub_Main_project_with_a_syntax_error_is_a_failed_start_naming_the_module()
    {
        var project = SubMainProject();
        AddModule(project, "Module1", ModuleKind.StandardModule, FailedModule("End Sub"));
        var h = Runner(project);

        h.Runner.RunProject(project);

        CheckOutsideProcedure(h, "Module1", 2);
    }

    [AvaloniaFact]
    public void A_syntax_error_in_a_class_on_the_Sub_Main_path_names_the_class()
    {
        // Class modules were not checked here, so the error surfaced from the pre-pass with no module named.
        var project = SubMainProject();
        AddModule(project, "Module1", ModuleKind.StandardModule, "Sub Main()\r\nEnd Sub\r\n");
        AddModule(project, "Widget", ModuleKind.ClassModule, "End Sub\r\nPublic Sub Spin()\r\nEnd Sub\r\n");
        var h = Runner(project);

        h.Runner.RunProject(project);

        // Line 14 of the file: a class's header, VERSION through its five Attribute lines, is thirteen lines.
        CheckOutsideProcedure(h, "Widget", 14, classModule: true);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Nesting_too_deep_names_its_module_on_both_paths(bool subMain)
    {
        // The depth guard raises its own compile error rather than going through the parser's listener, so it named no
        // module while a syntax error did.
        var project = subMain ? SubMainProject() : FormProject();
        AddModule(project, "Deep", ModuleKind.StandardModule,
            "Sub Main()\r\n    y = " + new string('(', 10000) + "1" + new string(')', 10000) + "\r\nEnd Sub\r\n");
        var h = Runner(project);

        h.Runner.RunProject(project);

        AssertAStartThatNeverRan(h).Should().StartWith("Compile error:").And.Contain("nesting too deep")
            .And.Contain("in Deep, line 3");
    }

    [AvaloniaFact]
    public void A_project_with_no_startup_form_is_a_failed_start()
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var h = Runner(project);

        h.Runner.RunProject(project);

        AssertAStartThatNeverRan(h).Should().Be(MustHaveStartupForm);
    }

    [AvaloniaFact]
    public void A_Sub_Main_project_with_no_module_is_a_failed_start()
    {
        var project = SubMainProject();
        var h = Runner(project);

        h.Runner.RunProject(project);

        AssertAStartThatNeverRan(h).Should().Be(MustHaveStartupForm);
    }

    [AvaloniaTheory]
    [InlineData("Sub Other()\r\nEnd Sub\r\n", null, "Must have startup form or Sub Main()")]
    [InlineData("Function Main()\r\nEnd Function\r\n", null, "Must have startup form or Sub Main()")]
    [InlineData("Sub Main()\r\nEnd Sub\r\n", "Sub Main()\r\nEnd Sub\r\n", "Ambiguous name detected: Main")]
    public void A_Sub_Main_project_without_one_usable_Main_is_a_failed_start(string first, string? second, string error)
    {
        // These arrived as a run that ended, which run_project answered as a success.
        var project = SubMainProject();
        AddModule(project, "Module1", ModuleKind.StandardModule, first);
        if (second is not null)
            AddModule(project, "Module2", ModuleKind.StandardModule, second);
        var h = Runner(project);

        h.Runner.RunProject(project);

        AssertAStartThatNeverRan(h).Should().EndWith(error);
    }

    [AvaloniaFact]
    public void A_declaration_HexIDE_cannot_load_is_described_the_same_way_on_both_paths()
    {
        // The form path gave the raw exception message after the form's name, and Sub Main said HexIDE does not
        // implement it. Both now describe it as a fault in a run would be, and the form path names the form.
        // The sample is a declaration the pre-pass still refuses: a Property Set without a parameter for the object
        // (PrePass.ParsePropertyMutator). It was a fixed-length String until #179, an array As New until #4150, and an indexed
        // one until #7580, each implemented in turn. When this one is, pick another the pre-pass refuses.
        const string module = "Public Property Set Many()\r\nEnd Property\r\n"
            + "Sub Main()\r\nEnd Sub\r\n";
        var formProject = FormProject();
        AddModule(formProject, "Module1", ModuleKind.StandardModule, module);
        var subMainProject = SubMainProject();
        AddModule(subMainProject, "Module1", ModuleKind.StandardModule, module);
        var viaForm = Runner(formProject);
        var viaSubMain = Runner(subMainProject);

        viaForm.Runner.RunProject(formProject);
        viaSubMain.Runner.RunProject(subMainProject);

        var described = AssertAStartThatNeverRan(viaSubMain);
        described.Should().StartWith("HexIDE does not implement this yet:");
        AssertAStartThatNeverRan(viaForm).Should()
            .Be("Form 'Form1' could not be loaded, so the project did not start.\n\n" + described);
    }

    [AvaloniaFact]
    public void A_Run_To_Cursor_whose_start_fails_leaves_nothing_armed()
    {
        // It stayed armed, so the next plain run paused at that line as though at a breakpoint.
        var project = FormProject(beforeLoad: "End Sub\r\n");
        var h = Runner(project);

        h.Runner.RunToCursorProject(DocumentIdentity.For(project.StartupForm!), 3);

        CheckOutsideProcedure(h, "Form1", 8);
        h.Runner.HasPendingRunToCursor.Should().BeFalse();
    }

    private static void CheckOutsideProcedure(Harness h, string module, int line, bool classModule = false)
    {
        AssertAStartThatNeverRan(h).ReplaceLineEndings("\n").Should().Be(OutsideProcedure);
        h.Reported.Single().Where.Should().Be(new ErrorLocation(module, line));
        h.Reported.Single().ParserDetail!.ReplaceLineEndings("\n").Should().Be(EndSubDetail(module, line, classModule));
    }
}
