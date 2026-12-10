using System.ComponentModel;
using System.Diagnostics;
using HexIDE.Runtime.Interpreter;
using HexIDE.Tests.Corpus;

namespace HexIDE.Runtime.Integration.Tests.ProjectSmoke;

public class ProjectSmokeRunnerTests
{
    // A call to a procedure the program Declares from a DLL is HexIDE's refusal to call native code, not a crash; the
    // same error for a name nothing declares is still a crash (#4774). NeonAurora's Form_Load reaches winmm's midiOutOpen.
    [Theory]
    [InlineData("midiOutOpen", "refused")]
    [InlineData("MIDIOUTOPEN", "refused")]
    [InlineData("midiOutClose", "refused")]
    [InlineData("NotDeclared", "crashed")]
    public void A_call_to_a_Declared_procedure_is_a_refusal(string called, string expected)
    {
        var declared = SmokeStage.DeclaredProcedures([
            "Option Explicit\r\nPrivate Declare Function midiOutOpen Lib \"winmm.dll\" (lphMidiOut As Long) As Long\r\n",
            "Public Declare PtrSafe Sub midiOutClose Lib \"winmm.dll\" (ByVal h As LongPtr)\r\n' Declare Sub InAComment Lib \"x\" ()\r\n"
        ]);
        declared.Should().BeEquivalentTo(["midiOutOpen", "midiOutClose"]);
        var stage = SmokeStage.FromException(new VBSubOrFunctionNotDefinedException(called), declared);
        stage.Status.Should().Be(expected, stage.Detail);
        SmokeStage.FromException(new VBSubOrFunctionNotDefinedException(called)).Status.Should().Be("crashed",
            "with no declared names, as before");
    }

    // Off Windows the same call raises 53 naming its Lib string, as VBA on a Mac does (#4820), and NeonAurora's
    // Form_Load doesn't trap its gdi32 call. Only a library the project declares counts.
    [Theory]
    [InlineData(53, "File not found: winmm.dll", "refused")]
    [InlineData(53, "File not found: gdi32", "refused")]
    [InlineData(53, "File not found: other.dll", "crashed")]
    [InlineData(53, "File not found: kernel32", "crashed")]
    [InlineData(53, "File not found", "crashed")]
    [InlineData(5, "File not found: gdi32", "crashed")]
    public void A_missing_Declared_library_is_a_refusal(int number, string description, string expected)
    {
        var libraries = SmokeStage.DeclaredLibraries([
            "Private Declare Function midiOutOpen Lib \"winmm.dll\" (lphMidiOut As Long) As Long\r\n",
            "Public Declare Function CreateCompatibleDC LIB \"gdi32\" (ByVal hdc As Long) As Long\r\n"
            + "Private Declare Function Wrapped Lib _\r\n    \"kernel32\" () As Long\r\n' Declare Sub InAComment Lib \"x\" ()\r\n"
        ]);
        libraries.Should().BeEquivalentTo(["winmm.dll", "gdi32"], "a Lib on a continuation line is missed");
        var error = new VBRunTimeException(new VBStandardError(number, description));
        SmokeStage.FromException(error, libraries: libraries).Status.Should().Be(expected, description);
        SmokeStage.FromException(error).Status.Should().Be("crashed", "with no declared libraries");
    }

    // #6601 measured both spellings in Form_Load. Use a host-library name to exercise the refusal on every platform.
    [Theory]
    [InlineData("GetCurrentProcessId")]
    [InlineData("GetCurrentProcessId()")]
    public async Task A_parameterless_declare_in_form_load_is_reported_as_a_refusal(string call)
    {
        var directory = Directory.CreateTempSubdirectory("hexide-startup-declare-").FullName;
        try
        {
            var project = Path.Join(directory, "Test.vbp");
            File.WriteAllText(project, "Type=Exe\r\nForm=Form1.frm\r\nStartup=\"Form1\"\r\nName=\"Test\"\r\n");
            File.WriteAllText(Path.Join(directory, "Form1.frm"), $"""
                VERSION 5.00
                Begin VB.Form Form1
                   Caption = "Test"
                End
                Attribute VB_Name = "Form1"
                Option Explicit
                Private Declare Function GetCurrentProcessId Lib "native.so" () As Long

                Private Sub Form_Load()
                    Dim p As Long
                    p = {call}
                End Sub
                """.ReplaceLineEndings("\r\n") + "\r\n");

            var result = await ProjectSmokeRunner.Run(project);
            result.Status.Should().Be("refused", result.Detail);
            result.Detail.Should().Contain("Sub or Function not defined (GetCurrentProcessId)");
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public void Slow_host_does_not_spend_the_workers_preparation_budget()
    {
        var budget = new ProjectSmokeRunner.PreparationBudget();
        budget.Timeout(false, TimeSpan.FromSeconds(90)).Should().BeNull();
        budget.Timeout(true, TimeSpan.FromSeconds(98)).Should().BeNull();
        budget.Timeout(true, TimeSpan.FromSeconds(157)).Should().BeNull();
        budget.Timeout(true, TimeSpan.FromSeconds(158)).Should()
            .Be("Startup worker did not become ready within 60 seconds of entering the worker.");
    }

    [Fact]
    public void Host_that_never_enters_the_worker_has_a_separate_bound()
    {
        var budget = new ProjectSmokeRunner.PreparationBudget();
        budget.Timeout(false, TimeSpan.FromSeconds(299)).Should().BeNull();
        budget.Timeout(false, TimeSpan.FromSeconds(300)).Should()
            .Be("Test host did not enter the startup worker within 300 seconds.");
    }

    [Fact]
    public void Preparation_hang_is_bounded_even_while_the_started_marker_stays_present()
    {
        var budget = new ProjectSmokeRunner.PreparationBudget();
        budget.Timeout(true, TimeSpan.FromSeconds(5)).Should().BeNull();
        budget.Timeout(true, TimeSpan.FromSeconds(64)).Should().BeNull();
        budget.Timeout(true, TimeSpan.FromSeconds(65)).Should()
            .Be("Startup worker did not become ready within 60 seconds of entering the worker.");
    }

    // Err.Raise 5: docs/vb6-fidelity-oracle/when-err-is-cleared-and-what-a-running-handler-traps.md (#877).
    [Theory]
    [InlineData(null, "refused", false)]
    [InlineData("", "ran to completion", false)]
    [InlineData("Do\r\nLoop", "ran to the time limit", false)]
    [InlineData("AppActivate \"missing\"", "refused", false)]
    [InlineData("Err.Raise 5", "crashed", false)]
    [InlineData("MsgBox \"hello\"\r\nDim answer As String\r\nanswer = InputBox(\"prompt\", , \"scripted\")", "ran to completion", false)]
    [InlineData("", "ran to completion", true)]
    [InlineData("AppActivate \"missing\"", "refused", true)]
    [InlineData("Err.Raise 5", "crashed", true)]
    public async Task Isolated_startup_reports_completion_timeout_refusal_fault_and_answers_dialogs(string? code, string expected, bool form)
    {
        var directory = Directory.CreateTempSubdirectory("hexide-startup-test-").FullName;
        try
        {
            var project = Path.Join(directory, "Test.vbp");
            var marker = Path.Join(directory, "marker.txt");
            File.WriteAllText(project, "Type=Exe\r\nModule=Module1; Module1.bas\r\nStartup=\"Sub Main\"\r\nName=\"Test\"\r\n");
            File.WriteAllText(Path.Join(directory, "Module1.bas"),
                "Attribute VB_Name = \"Module1\"\r\nSub Main()\r\n" + code
                + $"\r\nOpen \"{marker}\" For Output As #1\r\nPrint #1, \"executed\"\r\nClose #1\r\nEnd Sub\r\n");
            if (form)
            {
                File.WriteAllText(project, "Type=Exe\r\nForm=Form1.frm\r\nStartup=\"Form1\"\r\nName=\"Test\"\r\n");
                var body = File.ReadAllText(Path.Join(directory, "Module1.bas"))
                    .Replace("Sub Main()", "Private Sub Form_Load()")
                    .Replace("End Sub", "Unload Me\r\nEnd Sub")
                    .Replace("Attribute VB_Name = \"Module1\"", "Attribute VB_Name = \"Form1\"");
                File.WriteAllText(Path.Join(directory, "Form1.frm"),
                    "VERSION 5.00\r\nBegin VB.Form Form1 \r\n   Caption = \"Test\"\r\nEnd\r\n" + body);
            }
            if (code is null)
                File.WriteAllText(project, "Type=Exe\r\nStartup=\"(None)\"\r\nName=\"Test\"\r\n");
            var result = await ProjectSmokeRunner.Run(project, expected == "ran to the time limit" ? ProjectSmokeRunner.StartupSeconds : 30);
            result.Status.Should().Be(expected, result.Detail);
            if (expected == "ran to completion") File.ReadAllText(marker).Should().Contain("executed");
            if (expected == "refused") result.Detail.Should().Contain(code is null ? "no startup path" : "AppActivate");
            if (expected == "crashed") result.Detail.Should().Contain("Run-time error '5'");
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task A_refused_tree_kill_keeps_the_reported_startup_result()
    {
        var directory = Directory.CreateTempSubdirectory("hexide-startup-kill-").FullName;
        var kill = ProjectSmokeRunner.KillWorker;
        var failure = new Win32Exception(5);
        try
        {
            var project = WriteSubMainProject(directory, "");
            ProjectSmokeRunner.KillWorker = _ => throw new AggregateException(failure);
            var result = await ProjectSmokeHarness.Check(directory, project,
                _ => Task.FromResult<Func<Task<string?>>>(() => Task.FromResult<string?>(null)),
                run: path => ProjectSmokeRunner.Run(path, startupSeconds: 30));

            result.Run.Status.Should().Be("ran to completion", result.Run.Detail);
            result.Run.Detail.Should().Contain("worker's process tree").And.Contain(failure.Message);
        }
        finally
        {
            ProjectSmokeRunner.KillWorker = kill;
            Directory.Delete(directory, true);
        }
    }

    [Theory]
    [InlineData(typeof(UnauthorizedAccessException), false)]
    [InlineData(typeof(IOException), false)]
    [InlineData(typeof(UnauthorizedAccessException), true)]
    [InlineData(typeof(IOException), true)]
    public async Task A_held_marker_keeps_the_reported_startup_result(Type exceptionType, bool heldThroughout)
    {
        var directory = Directory.CreateTempSubdirectory("hexide-startup-marker-").FullName;
        var delete = ProjectSmokeRunner.DeleteMarker;
        const string message = "Marker is held.";
        Exception failure = exceptionType == typeof(UnauthorizedAccessException)
            ? new UnauthorizedAccessException(message) : new IOException(message);
        var readyAttempts = 0;
        var deleted = new List<string>();
        try
        {
            var project = WriteSubMainProject(directory, "");
            ProjectSmokeRunner.DeleteMarker = path =>
            {
                if (path.EndsWith(".smoke-result.json.ready", StringComparison.Ordinal))
                {
                    readyAttempts++;
                    if (heldThroughout || readyAttempts <= 2)
                        throw failure;
                }
                File.Delete(path);
                deleted.Add(Path.GetFileName(path));
            };
            var result = await ProjectSmokeHarness.Check(directory, project,
                _ => Task.FromResult<Func<Task<string?>>>(() => Task.FromResult<string?>(null)),
                run: path => ProjectSmokeRunner.Run(path, startupSeconds: 30));

            result.Run.Status.Should().Be("ran to completion", result.Run.Detail);
            deleted.Should().Contain("Test.vbp.smoke-result.json.main");
            if (heldThroughout)
            {
                readyAttempts.Should().BeGreaterThan(1);
                result.Run.Detail.Should().Contain($"Could not delete Test.vbp.smoke-result.json.ready. {message}");
            }
            else
            {
                readyAttempts.Should().Be(3);
                (result.Run.Detail ?? "").Should().NotContain("Could not delete");
            }
        }
        finally
        {
            ProjectSmokeRunner.DeleteMarker = delete;
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public async Task A_surviving_worker_cannot_hold_cleanup_open()
    {
        var directory = Directory.CreateTempSubdirectory("hexide-startup-kill-").FullName;
        var kill = ProjectSmokeRunner.KillWorker;
        var killAttempted = new TaskCompletionSource<Process>(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancellation = TestContext.Current.CancellationToken;
        var testBound = TimeSpan.FromSeconds(5);
        Task<SmokeStage>? run = null;
        try
        {
            var project = WriteSubMainProject(directory, "Do\r\nLoop");
            // Keep our own Process so the test can reap the worker even after Run disposes its instance.
            ProjectSmokeRunner.KillWorker = process => killAttempted.SetResult(Process.GetProcessById(process.Id));
            run = ProjectSmokeRunner.Run(project, startupSeconds: 1, showSeconds: 5, cleanupSeconds: 1);
            // Measure only cleanup. The test host's cold startup has a separate budget.
            await Task.WhenAny(run, killAttempted.Task).WaitAsync(cancellation);
            var result = await run.WaitAsync(testBound, cancellation);

            result.Status.Should().Be("ran to the time limit", result.Detail);
            result.Detail.Should().Contain("Sub Main started.")
                .And.Contain("The worker was still running").And.Contain("The worker's output was still open");
            Directory.EnumerateFiles(directory, "*.smoke-result.json*").Should().BeEmpty();
        }
        finally
        {
            ProjectSmokeRunner.KillWorker = kill;
            if (killAttempted.Task.IsCompletedSuccessfully)
            {
                using var worker = await killAttempted.Task;
                if (!worker.HasExited)
                    worker.Kill(entireProcessTree: true);
                await worker.WaitForExitAsync(cancellation).WaitAsync(testBound, cancellation);
                if (run is { IsCompleted: false })
                    await run.WaitAsync(testBound, cancellation);
            }
            Directory.Delete(directory, true);
        }
    }

    // #4863: preparation after .ready must not spend Sub Main's window. Err.Raise 5 is measured in
    // docs/vb6-fidelity-oracle/when-err-is-cleared-and-what-a-running-handler-traps.md (#877).
    // #5697: 30 seconds for the crash result mitigates the late report. The four-second delay in the Do loop
    // row carries #4863's check that the watch waits for Main to start.
    [Theory]
    [InlineData("Err.Raise 5", 4000, 30, 30, "crashed", "Run-time error '5'")]
    [InlineData("Do\r\nLoop", 0, 3, 30, "ran to the time limit", "Sub Main started.")]
    [InlineData("Do\r\nLoop", 4000, 3, 30, "ran to the time limit", "Sub Main started.")]
    [InlineData("Do\r\nLoop", 30000, 3, 2, "Sub Main did not start", "Sub Main did not start within 2 seconds.")]
    public async Task Sub_Main_is_watched_from_when_it_starts(string code, int preparationDelayMilliseconds,
        int startupSeconds, int showSeconds, string expected, string detail)
    {
        var directory = Directory.CreateTempSubdirectory("hexide-startup-main-").FullName;
        try
        {
            var project = WriteSubMainProject(directory, code);
            var result = await ProjectSmokeRunner.Run(project, startupSeconds, showSeconds,
                preparationDelayMilliseconds: preparationDelayMilliseconds);
            result.Status.Should().Be(expected, result.Detail);
            result.Detail.Should().Contain(detail);
        }
        finally { Directory.Delete(directory, true); }
    }

    // A Timer on the startup form, enabled in Form_Load as the corpus demos enable theirs: the Timer is saved with no
    // Interval, or disabled (#4774). The startup window opens when the form shows, and an armed Timer is watched until one
    // of its events has finished, so an error in its handler fails the run whenever its first tick comes.
    // A run that reaches a limit names what it saw, which each such row checks. Without the form's window marker the
    // clean tick would still pass, 30 seconds slower, so its detail is what keeps the marker honest.
    [Theory]
    [InlineData(true, "Timer1.Interval = 5000", "Err.Raise 5", "crashed", null)]
    [InlineData(false, "Timer1.Interval = 5000\r\nTimer1.Enabled = True", "Err.Raise 5", "crashed", null)]
    [InlineData(true, "Timer1.Interval = 5000", "Caption = \"ticked\"", "ran to the time limit",
        "the startup form showed; a Timer armed; a Timer event finished.")]
    [InlineData(true, "Dim t As Single\r\nt = Timer\r\nDo While Timer < t + 4\r\nLoop\r\nTimer1.Interval = 100", "Err.Raise 5",
        "crashed", null)]
    [InlineData(true, "Timer1.Interval = 60000", "Err.Raise 5", "timer did not fire",
        "the startup form showed; a Timer armed; none of its events finished within 5 seconds of the form showing.")]
    [InlineData(true, "Do\r\nLoop", "Err.Raise 5", "did not show", "the startup form did not show within 5 seconds.")]
    [InlineData(true, "Timer1.Interval = 100", null, "ran to the time limit", "the startup form showed.")]
    public async Task A_startup_Timer_is_watched_until_one_of_its_events_finishes(bool savedEnabled, string load, string? tick,
        string expected, string? watched)
    {
        var directory = Directory.CreateTempSubdirectory("hexide-startup-timer-").FullName;
        try
        {
            var project = Path.Join(directory, "Test.vbp");
            File.WriteAllText(project, "Type=Exe\r\nForm=Form1.frm\r\nStartup=\"Form1\"\r\nName=\"Test\"\r\n");
            File.WriteAllText(Path.Join(directory, "Form1.frm"),
                "VERSION 5.00\r\nBegin VB.Form Form1 \r\n   Caption = \"Test\"\r\n   Begin VB.Timer Timer1 \r\n"
                + (savedEnabled ? "" : "      Enabled = 0   'False\r\n")
                + "      Left = 0\r\n      Top = 0\r\n   End\r\nEnd\r\nAttribute VB_Name = \"Form1\"\r\n"
                + "Private Sub Form_Load()\r\n" + load + "\r\nEnd Sub\r\n"
                + (tick is null ? "" : "Private Sub Timer1_Timer()\r\n" + tick + "\r\nEnd Sub\r\n"));
            // The two bounds are shortened only where a case runs to them, to keep it quick.
            var result = await ProjectSmokeRunner.Run(project,
                showSeconds: load == "Do\r\nLoop" ? 5 : ProjectSmokeRunner.ShowSeconds,
                timerSeconds: expected == "timer did not fire" ? 5 : ProjectSmokeRunner.TimerSeconds);
            result.Status.Should().Be(expected, result.Detail);
            if (expected == "crashed") result.Detail.Should().Contain("Run-time error '5'");
            else result.Detail.Should().Be(watched);
        }
        finally { Directory.Delete(directory, true); }
    }

    private static string WriteSubMainProject(string directory, string code)
    {
        var project = Path.Join(directory, "Test.vbp");
        File.WriteAllText(project, "Type=Exe\r\nModule=Module1; Module1.bas\r\nStartup=\"Sub Main\"\r\nName=\"Test\"\r\n");
        File.WriteAllText(Path.Join(directory, "Module1.bas"),
            "Attribute VB_Name = \"Module1\"\r\nSub Main()\r\n" + code + "\r\nEnd Sub\r\n");
        return project;
    }
}
