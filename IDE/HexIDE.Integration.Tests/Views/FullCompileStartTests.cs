using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using HexIDE.Debugging;
using HexIDE.Events;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Runtime;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Integration.Tests.Views;

/// <summary>
/// Start With Full Compile, Ctrl+F5, compiles the whole project before any code runs (#7311). Measured on SP6 with
/// Compile On Demand on: an <c>End If</c> with no block <c>If</c> anywhere in the project refused the start at once, in a
/// form's Timer handler, in a standard module, in a form nothing shows and in a class nothing creates, while F5 ran the
/// code that compiles first (docs/vb6-fidelity-oracle/a-compile-error-met-while-a-program-runs.md, cases A to D).
/// </summary>
public class FullCompileStartTests
{
    private const string StrayEndIf = "End If without block If";

    private sealed class NullSink : IDeserializeErrorSink
    {
        public void LogError(string _) { }
    }

    private static string FormFile(string name, string code) =>
        "VERSION 5.00\r\n"
      + $"Begin VB.Form {name} \r\n"
      + $"   Caption         =   \"FullCompileStartTests {name}\"\r\n"
      + "   ClientHeight    =   3000\r\n"
      + "   ClientWidth     =   4000\r\n"
      + "End\r\n"
      + $"Attribute VB_Name = \"{name}\"\r\n"
      + code.ReplaceLineEndings("\r\n");

    private const string LoadsAndLogs = """
        Private Sub Form_Load()
            Debug.Print "load"
        End Sub
        """;

    private const string BrokenSub = """
        Public Sub Bad()
            Debug.Print "bad"
        End If
        End Sub
        """;

    private sealed record Outcome(ProjectRunnerService Runner, List<string> Printed, List<string> Failed,
        List<ErrorLocation?> Places) : IDisposable
    {
        public void Dispose()
        {
            if (Runner.CanEndProject)
                Runner.EndProject();
            Pump();
        }
    }

    private static Outcome Start(bool fullCompile, string form1Code, string? form2Code = null, bool subMain = false,
        params (string Name, ModuleKind Kind, string Code)[] modules)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P") { StartsAtSubMain = subMain };
        project.AddForm(new FormDeserializer().Deserialize(project, FormFile("Form1", form1Code), new NullSink())!);
        if (form2Code is not null)
            project.AddForm(new FormDeserializer().Deserialize(project, FormFile("Form2", form2Code), new NullSink())!);
        foreach (var (name, kind, code) in modules)
        {
            var module = new ModuleDefinition(project, name, kind);
            module.UpdateCode(code.ReplaceLineEndings("\r\n"));
            project.AddModule(module);
        }

        var localization = Substitute.For<ILocalizationService>();
        localization.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>() switch
        {
            "Str.ProjectRunner.StartupFormFailedToLoad" => "Form '{0}' failed: {1}",
            var key => key + ": {0}",
        });
        var runner = TestRunners.WithInterpreter(
            Substitute.For<IEventBus>(), Substitute.For<IWindowManager>(), Substitute.For<IProjectManager>(),
            localization, new DebugController { TimeSliceMs = -1 }, Substitute.For<IBreakpointService>(), new WatchService(),
            new RunScope());
        // A deferred compile error halts; answering End ends the run, so a test that expected none sees it in Failed.
        var failed = new List<string>();
        runner.HaltHost = failure =>
        {
            failed.Add("halt: " + failure.Text);
            if (runner.CanEndProject)
                runner.EndProject();
            return System.Threading.Tasks.Task.FromResult(false);
        };
        var printed = new List<string>();
        var places = new List<ErrorLocation?>();
        Action<string> print = printed.Add;
        VBDebugConsole.Output += print;
        try
        {
            // Where the error is can be read only while the failure is being reported, as the IDE's dialog reads it.
            runner.StartFailed += message =>
            {
                failed.Add(message);
                places.Add(runner.FailureLocation);
            };
            runner.RunProject(project, fullCompile: fullCompile);
            Pump();
        }
        finally
        {
            VBDebugConsole.Output -= print;
        }
        return new Outcome(runner, printed, failed, places);
    }

    private static void Pump()
    {
        for (var i = 0; i < 20; i++)
            Dispatcher.UIThread.RunJobs();
    }

    private static void RefusedBeforeAnythingRan(Outcome outcome, string module)
    {
        outcome.Failed.Should().ContainSingle().Which.Should().Contain(StrayEndIf);
        outcome.Places.Should().ContainSingle().Which?.Module.Should().Be(module, "the error names the module that doesn't compile");
        outcome.Printed.Should().BeEmpty("nothing runs before a full compile has passed");
        outcome.Runner.IsRunning.Should().BeFalse();
        outcome.Runner.RunningProject.Should().BeNull();
    }

    // Case A: the startup form's own Timer handler. F5 runs Form_Load; Ctrl+F5 refuses first.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_broken_handler_in_the_startup_form(bool fullCompile)
    {
        const string code = LoadsAndLogs + """

            Private Sub Timer1_Timer()
                Debug.Print "tick"
            End If
            End Sub
            """;

        using var outcome = Start(fullCompile, code);

        if (fullCompile)
            RefusedBeforeAnythingRan(outcome, "Form1");
        else
        {
            outcome.Printed.Should().Equal("load");
            outcome.Failed.Should().BeEmpty("F5 reports the handler only when it's first called");
        }
    }

    // Case B: a standard module whose good sibling F5 would run first.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_broken_Sub_beside_a_good_one_in_a_standard_module(bool fullCompile)
    {
        const string module = """
            Public Sub Good()
                Debug.Print "goodmod"
            End Sub

            """ + BrokenSub;

        using var outcome = Start(fullCompile, """
            Private Sub Form_Load()
                Debug.Print "load"
                Good
            End Sub
            """, modules: ("Module2", ModuleKind.StandardModule, module));

        if (fullCompile)
            RefusedBeforeAnythingRan(outcome, "Module2");
        else
            outcome.Printed.Should().Equal("load", "goodmod");
    }

    // Case C: a form nothing shows. F5 never reaches it at all.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_broken_procedure_in_a_form_nothing_shows(bool fullCompile)
    {
        using var outcome = Start(fullCompile, LoadsAndLogs, form2Code: """
            Private Sub Form_Click()
                Debug.Print "click"
            End If
            End Sub
            """);

        if (fullCompile)
            RefusedBeforeAnythingRan(outcome, "Form2");
        else
        {
            outcome.Printed.Should().Equal("load");
            outcome.Failed.Should().BeEmpty();
        }
    }

    // Case D: a class nothing creates.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_broken_procedure_in_a_class_nothing_creates(bool fullCompile)
    {
        using var outcome = Start(fullCompile, LoadsAndLogs, modules: ("Class1", ModuleKind.ClassModule, BrokenSub));

        if (fullCompile)
            RefusedBeforeAnythingRan(outcome, "Class1");
        else
        {
            outcome.Printed.Should().Equal("load");
            outcome.Failed.Should().BeEmpty();
        }
    }

    // The Sub Main start builds the program another way, so it's pinned too.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_Sub_Main_start(bool fullCompile)
    {
        const string module = """
            Public Sub Main()
                Debug.Print "main"
            End Sub

            """ + BrokenSub;

        using var outcome = Start(fullCompile, "", subMain: true, modules: ("Module1", ModuleKind.StandardModule, module));

        if (fullCompile)
            RefusedBeforeAnythingRan(outcome, "Module1");
        else
            outcome.Printed.Should().Equal("main");
    }

    // VB6's Ctrl+F5 also refuses a call to a Sub that doesn't exist (case E). Telling that before running needs binding,
    // which HexIDE doesn't do, so the call still fails only when it runs: divergence D40.
    [AvaloniaFact]
    public void A_missing_Sub_still_waits_for_its_call()
    {
        using var outcome = Start(fullCompile: true, """
            Private Sub Form_Load()
                Debug.Print "load"
            End Sub

            Private Sub Timer1_Timer()
                NoSuchSub
            End Sub
            """);

        outcome.Printed.Should().Equal("load");
        outcome.Failed.Should().BeEmpty();
    }
}
