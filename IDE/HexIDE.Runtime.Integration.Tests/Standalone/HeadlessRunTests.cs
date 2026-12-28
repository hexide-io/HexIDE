using System.Diagnostics;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Runtime.Integration.Tests.Standalone;

// Process outcomes and Command$ inputs are specified in https://github.com/hexide-io/HexIDE/issues/6390.
public sealed class HeadlessRunTests : IDisposable
{
    private readonly string directory = ResolvedTemp.CreateDirectory("hexide-headless-");

    [Theory]
    [InlineData("  a b  ", "  a b  ")]
    [InlineData("", "")]
    [InlineData(null, "from project")]
    public async Task Main_writes_its_files_and_keeps_stdout_empty(string? command, string expected)
    {
        // A made program has no Debug.Print output (docs/vb6-fidelity-oracle/what-the-corpus-prints-not-just-whether-it-parses.md).
        WriteProject("""
            Debug.Print "quiet"
            Open "result.txt" For Output As #1
            Print #1, "[" & Command$ & "]";
            Close #1
            """);

        await CheckExit(0, "", command);
        File.ReadAllText(Path.Combine(directory, "result.txt")).Should().Be($"[{expected}]");
    }

    // The IDE names such a line as it opens the project, and goes on (#8508).
    [Theory]
    [InlineData("Hello")]
    [InlineData("=======")]
    [InlineData("Type=Wrong")]
    public async Task A_line_of_the_project_file_that_cant_be_read_stops_nothing(string line)
    {
        WriteProject("""
            Open "result.txt" For Output As #1
            Print #1, "ran";
            Close #1
            """);
        File.AppendAllText(Directory.GetFiles(directory, "*.vbp").Single(), $"\r\n{line}\r\n");

        await CheckExit(0, "");
        File.ReadAllText(Path.Combine(directory, "result.txt")).Should().Be("ran");
    }

    [Fact]
    public async Task End_exits_successfully_before_the_next_statement()
    {
        // docs/vb6-fidelity-oracle/end-fires-no-class_terminate.md (#775).
        WriteProject("Load Form1\r\nEnd\r\nErr.Raise 1234, , \"after End\"", formCode: "");

        await CheckExit(0, "");
    }

    [Fact]
    public async Task Main_returns_successfully_with_a_hidden_form_loaded()
    {
        WriteProject("Load Form1", formCode: "");

        await CheckExit(0, "");
    }

    // #8003 and docs/vb6-fidelity-oracle/two-controls-of-one-name.md.
    [Theory]
    [InlineData("VB.CommandButton")]
    [InlineData("VB.Data")]
    public async Task A_repeated_control_name_warns_and_the_program_runs_without_either_control(string firstType)
    {
        WriteProject("""
            Load Form1
            Open "count.txt" For Output As #1
            Print #1, CStr(Form1.Controls.Count);
            Close #1
            Unload Form1
            """, formCode: "", controls: "   Begin VB.CommandButton Keep\r\n   End\r\n"
                + $"   Begin {firstType} Data1\r\n   End\r\n"
                + "   Begin VB.TextBox DATA1\r\n   End\r\n");

        await CheckExit(0, "load warning: Line 8: more than one control is named DATA1, and they have no Index."
            + " As in VB6, a running program has none of them. Rename them to use them.");
        File.ReadAllText(Path.Combine(directory, "count.txt")).Should().Be("1");
    }

    // VB6's figures (#8123): docs/vb6-fidelity-oracle/an-images-size-when-its-picture-is-set.md. The 40 x 30 picture's own size is by the same
    // rule, 2540 to the inch of 96 pixels, and not measured.
    [Theory]
    [InlineData(14, 10, "370,265,210,150")]
    [InlineData(40, 30, "1058,794,600,450")]
    public async Task A_loaded_picture_has_its_size(int width, int height, string expected)
    {
        WriteProject("""
            Dim p As Object
            Set p = LoadPicture("s.bmp")
            Load Form1
            Set Form1.Image1.Picture = p
            Open "result.txt" For Output As #1
            Print #1, p.Width & "," & p.Height & "," & Form1.Image1.Width & "," & Form1.Image1.Height;
            Close #1
            """, formCode: "", controls: "   Begin VB.Image Image1\r\n      Height = 1500\r\n      Width = 1500\r\n   End\r\n");
        File.WriteAllBytes(Path.Combine(directory, "s.bmp"), Bitmap(width, height));

        await CheckExit(0, "");
        File.ReadAllText(Path.Combine(directory, "result.txt")).Should().Be(expected);
    }

    // A 24-bit BMP, all one colour.
    private static byte[] Bitmap(int width, int height)
    {
        var pixels = (width * 3 + 3) / 4 * 4 * height;
        var file = new byte[54 + pixels];
        void Write(int at, int value) => BitConverter.TryWriteBytes(file.AsSpan(at), value);
        "BM"u8.CopyTo(file);
        (int, int)[] header = [(2, file.Length), (10, 54), (14, 40), (18, width), (22, height), (26, 1 | 24 << 16), (34, pixels)];
        foreach (var (at, value) in header)
            Write(at, value);
        return file;
    }

    // Error 11: docs/vb6-fidelity-oracle/infinity-nan-and-division-by-zero.md.
    [Theory]
    [InlineData("Err.Raise 1234, , \"boom\"", "run-time 1234: boom")]
    [InlineData("x = 1 / 0", "run-time 11: Division by zero")]
    [InlineData("Err.Raise 1234, , \"first\" & Chr$(13) & Chr$(10) & \"second\"", "run-time 1234: first second")]
    public async Task An_unhandled_run_time_error_reports_its_number_and_description(string code, string diagnostic)
    {
        WriteProject(code);

        await CheckStop(1, diagnostic, "module Module1, procedure Main, line 4");
    }

    [Fact]
    public async Task A_compile_error_at_execution_reports_the_compile_diagnostic()
    {
        WriteProject("x = MissingProcedure()");

        await CheckStop(2, "compile: Sub or Function not defined (MissingProcedure)", "module Module1, procedure Main, line 4");
    }

    [Fact]
    public async Task A_native_declare_reports_the_refusal()
    {
        // A host-library Declare reaches the same refusal on Linux as on Windows (#7132).
        WriteProject("x = NativeCall()", declarations: "Private Declare Function NativeCall Lib \"native.so\" () As Long");

        await CheckStop(5, "internal: NotImplementedException: Calling NativeCall in native.so isn't implemented yet: HexIDE doesn't call native code (#6383)",
            "module Module1, procedure Main, line 4");
    }

    // The place's own line comes after what stopped the program, and says what isn't known (#6609).
    [Theory]
    [InlineData("Broken", "End Sub\r\nSub Broken()\r\nIf True Then", "compile: Block If without End If", "module Module1, procedure not known, line 8")]
    [InlineData("x = = 1", "", "compile: Syntax error", "module Module1, procedure not known, line 4")]
    [InlineData("Dim a\r\nDim a", "", "compile: Duplicate declaration in current scope", "not known")]
    public async Task A_compile_error_says_where_it_is_or_that_it_isnt_known(string main, string more, string diagnostic, string place)
    {
        WriteProject(main + "\r\n" + more);

        await CheckStop(2, diagnostic, place);
    }

    [Fact]
    public async Task A_project_with_nothing_to_start_has_no_place()
    {
        WriteProject("", startup: "(None)", formCode: null);
        File.WriteAllText(Path.Combine(directory, "Source", "Module1.bas"), "Attribute VB_Name = \"Module1\"\r\nSub Other()\r\nEnd Sub\r\n");

        await CheckStop(2, "compile: Must have startup form or Sub Main()", "not known");
    }

    [Fact]
    public async Task A_missing_project_reports_a_load_error()
    {
        await CheckExit(3, $"load: file not found: {ProjectPath}");
    }

    [Fact]
    public async Task An_unreadable_member_reports_a_load_error_before_the_program_runs()
    {
        WriteProject("Err.Raise 1234, , \"Main ran\"", formCode: "");
        File.Delete(Path.Combine(directory, "Source", "Form1.frm"));

        await CheckExit(3, @"load: Project file not found: Source\Form1.frm");
    }

    [Theory]
    [InlineData("MsgBox \"x\"", "MsgBox")]
    [InlineData("x = InputBox(\"x\")", "InputBox")]
    [InlineData("Form1.Show", "Form1")]
    public async Task Opening_a_window_exits_without_waiting_for_it(string code, string window)
    {
        WriteProject(code, formCode: "");

        await CheckExit(4, $"window: {window}");
    }

    // VB6 starts at Sub Main for each (#8012).
    [Theory]
    [InlineData(null, null)]
    [InlineData("Form9", null)]
    [InlineData("Form9", "")]
    [InlineData("(None)", "")]
    public async Task Main_runs_where_no_startup_form_is_named(string? startup, string? formCode)
    {
        WriteProject("Open \"ran.txt\" For Output As #1\r\nClose #1", startup, formCode: formCode);

        await CheckExit(0, "");
        File.Exists(Path.Combine(directory, "ran.txt")).Should().BeTrue();
    }

    [Fact]
    public async Task A_startup_form_is_refused_before_its_code_runs()
    {
        WriteProject("", startup: "Form1", formCode: """
            Private Sub Form_Load()
                Open "loaded.txt" For Output As #1
                Close #1
            End Sub
            """);

        await CheckExit(4, "window: startup form Form1");
        File.Exists(Path.Combine(directory, "loaded.txt")).Should().BeFalse();
    }

    [Fact]
    public async Task A_fault_in_the_runner_reports_the_exception_type_and_message()
    {
        WriteProject("AppActivate \"x\"");

        await CheckStop(5, "internal: NotImplementedException: AppActivate not implemented", "module Module1, procedure Main, line 4");
    }

    [Theory]
    [InlineData("Err.Raise 1234, , \"boom\"", 1, "run-time 1234: boom")]
    [InlineData("Call MissingProcedure()", 2, "compile: Sub or Function not defined (MissingProcedure)")]
    [InlineData("AppActivate \"x\"", 5, "internal: NotImplementedException: AppActivate not implemented")]
    public async Task A_fault_in_a_hidden_forms_load_event_ends_the_run(string code, int exitCode, string diagnostic)
    {
        WriteProject("Load Form1", formCode: $"Private Sub Form_Load()\r\n{code}\r\nEnd Sub");

        // The line is the .frm file's own, its designer block counted.
        await CheckStop(exitCode, diagnostic, "module Form1, procedure Form_Load, line 7");
    }

    public static bool OnWindows => OperatingSystem.IsWindows();

    private const string Usage =
        "load: usage: HexIDE.Standalone --headless <project.vbp> [--command <text>] [--allow-downloaded]";

    // #7015: the IDE asks before running code from outside this computer (#1121), and a headless run can't ask.
    [Fact(Skip = "The Mark of the Web is an NTFS stream.", SkipUnless = nameof(OnWindows))]
    public async Task A_downloaded_module_is_refused_before_any_code_runs()
    {
        WriteProject("Open \"ran.txt\" For Output As #1\r\nClose #1");
        var module = MarkDownloaded(Path.Combine(directory, "Source", "Module1.bas"));

        await CheckExit(6, $"trust: code from outside this computer: {module}; run with --allow-downloaded to run it anyway");
        File.Exists(Path.Combine(directory, "ran.txt")).Should().BeFalse();
    }

    [Fact(Skip = "The Mark of the Web is an NTFS stream.", SkipUnless = nameof(OnWindows))]
    public async Task A_downloaded_startup_forms_file_is_refused_before_the_window_check()
    {
        WriteProject("", startup: "Form1", formCode: "");
        var form = MarkDownloaded(Path.Combine(directory, "Source", "Form1.frm"));

        await CheckExit(6, $"trust: code from outside this computer: {form}; run with --allow-downloaded to run it anyway");
    }

    [Theory(Skip = "The Mark of the Web is an NTFS stream.", SkipUnless = nameof(OnWindows))]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Allow_downloaded_runs_a_downloaded_module(bool withCommand)
    {
        WriteProject("Open \"ran.txt\" For Output As #1\r\nPrint #1, Command$;\r\nClose #1");
        MarkDownloaded(Path.Combine(directory, "Source", "Module1.bas"));

        await CheckExit(0, "", withCommand ? "c" : null, "--allow-downloaded");
        File.ReadAllText(Path.Combine(directory, "ran.txt")).Should().Be(withCommand ? "c" : "from project");
    }

    // #7511: the IDE's Yes removes a mark, as Unblock does; the flag answers for one run and is no Yes, so the mark stays.
    [Fact(Skip = "The Mark of the Web is an NTFS stream.", SkipUnless = nameof(OnWindows))]
    public async Task Allow_downloaded_leaves_the_mark_on_the_file()
    {
        WriteProject("Open \"ran.txt\" For Output As #1\r\nClose #1");
        var module = MarkDownloaded(Path.Combine(directory, "Source", "Module1.bas"));

        await CheckExit(0, "", null, "--allow-downloaded");
        File.Exists(Path.Combine(directory, "ran.txt")).Should().BeTrue();
        File.ReadAllText(module + ":Zone.Identifier").Should().Be("[ZoneTransfer]\r\nZoneId=3\r\n");
    }

    [Fact]
    public async Task An_unmarked_project_runs_without_the_flag()
    {
        WriteProject("Open \"ran.txt\" For Output As #1\r\nClose #1");

        await CheckExit(0, "");
        File.Exists(Path.Combine(directory, "ran.txt")).Should().BeTrue();
    }

    [Theory]
    [InlineData("--allow-downloaded", "--allow-downloaded")]
    [InlineData("--unknown")]
    [InlineData("--command")]
    public async Task A_repeated_unknown_or_incomplete_option_is_a_usage_error(params string[] extra)
    {
        WriteProject("");

        await CheckExit(3, Usage, null, extra);
    }

    // As a browser or Explorer's unzipping writes it: zone 3 is the Internet.
    private static string MarkDownloaded(string path)
    {
        File.WriteAllText(path + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\n");
        return HexIDE.IO.LocalPath.Comparable(path);
    }

    private string ProjectPath => Path.Combine(directory, "Test.vbp");

    private void WriteProject(string main, string? startup = "Sub Main", string declarations = "", string? formCode = null, string controls = "")
    {
        Directory.CreateDirectory(Path.Combine(directory, "Source"));
        File.WriteAllText(ProjectPath, "Type=Exe\r\nModule=Module1; Source\\Module1.bas\r\n" +
            (formCode is null ? "" : "Form=Source\\Form1.frm\r\n") +
            (startup is null ? "" : $"Startup=\"{startup}\"\r\n") + "Name=\"Test\"\r\nCommand32=\"from project\"\r\n");
        File.WriteAllText(Path.Combine(directory, "Source", "Module1.bas"),
            $"Attribute VB_Name = \"Module1\"\r\n{declarations}\r\nSub Main()\r\n{main.ReplaceLineEndings("\r\n")}\r\nEnd Sub\r\n");
        if (formCode is not null)
            File.WriteAllText(Path.Combine(directory, "Source", "Form1.frm"),
                "VERSION 5.00\r\nBegin VB.Form Form1\r\n   Caption = \"Test\"\r\n" + controls + "End\r\nAttribute VB_Name = \"Form1\"\r\n" +
                formCode.ReplaceLineEndings("\r\n") + "\r\n");
    }

    // Two processes, with one log open at the same time (#8762). VB6's would write over each other's lines.
    [Fact]
    public async Task Two_programs_that_append_to_one_log_keep_every_line()
    {
        WriteProject("""
            Dim i As Integer, other As String
            other = IIf(Command$ = "A", "B", "A")
            Open "log.txt" For Append As #1
            Open Command$ & ".txt" For Output As #2
            Close #2
            Do While Dir$(other & ".txt") = ""
            Loop
            For i = 1 To 3000
                Print #1, Command$; i;
                Print #1, String$(i Mod 90, Command$)
                If i Mod 500 = 0 Then Close #1: Open "log.txt" For Append As #1
            Next
            Close #1
            """);

        await Task.WhenAll(CheckExit(0, "", "A"), CheckExit(0, "", "B"));

        var lines = File.ReadAllLines(Path.Combine(directory, "log.txt"));
        lines.Should().HaveCount(6000);
        foreach (var program in "AB")
            lines.Where(line => line[0] == program).Should().Equal(Enumerable.Range(1, 3000).Select(i => $"{program} {i} {new string(program, i % 90)}"));
    }

    // A program that an error stopped: what it was, then where, each on its own line.
    private Task CheckStop(int code, string diagnostic, string place) => CheckExit(code, diagnostic + Environment.NewLine + "at: " + place);

    private async Task CheckExit(int code, string diagnostic, string? command = null, params string[] extra)
    {
        var info = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
        {
            WorkingDirectory = directory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        info.ArgumentList.Add(typeof(HexIDE.Standalone.Program).Assembly.Location);
        info.ArgumentList.Add("--headless");
        info.ArgumentList.Add(ProjectPath);
        if (command is not null)
        {
            info.ArgumentList.Add("--command");
            info.ArgumentList.Add(command);
        }
        foreach (var argument in extra)
            info.ArgumentList.Add(argument);
        info.Environment.Remove("DISPLAY");
        info.Environment.Remove("WAYLAND_DISPLAY");

        using var process = Process.Start(info)!;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(60));
        try
        {
            var stdout = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var stderr = process.StandardError.ReadToEndAsync(timeout.Token);
            await Task.WhenAll(process.WaitForExitAsync(timeout.Token), stdout, stderr);
            process.ExitCode.Should().Be(code, "stderr was {0}", await stderr);
            (await stderr).Should().Be(diagnostic.Length == 0 ? "" : diagnostic + Environment.NewLine);
            (await stdout).Should().BeEmpty();
        }
        catch (OperationCanceledException) when (!TestContext.Current.CancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException("HexIDE.Standalone --headless did not finish within 60 seconds.");
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync(CancellationToken.None);
            }
        }
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);
}
