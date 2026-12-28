using System.IO.Compression;
using Avalonia.Threading;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Standalone;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Runtime.Integration.Tests.Standalone;

/// <summary>
/// A made program's <c>App.Path</c> is the folder the program is in, as VB6's is, wherever it was started from
/// (docs/vb6-fidelity-oracle/app-path-and-exename-under-f5-and-in-the-made-exe.md, #8525). It used to be the temporary
/// folder its archive was unpacked to, a new one at every start, so what a program saved beside itself was never found
/// again.
/// </summary>
public sealed class MadeProgramFolderTests : IDisposable
{
    // Reads the count the last start left beside the program, and leaves one more.
    private const string CountsItsStarts = """
        Dim n As Long, p As String
        p = App.Path & "/starts.txt"
        If Dir$(p) <> "" Then
            Open p For Input As #1
            Input #1, n
            Close #1
        End If
        Open p For Output As #1
        Write #1, n + 1
        Close #1
        """;

    private readonly string directory = ResolvedTemp.CreateDirectory("hexide-made-folder-");

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_made_program_reads_what_it_saved_beside_itself_at_its_last_start(bool startsAtSubMain)
    {
        var folder = Make("Programs", CountsItsStarts, startsAtSubMain);

        await Start(folder);
        await Start(folder);

        File.ReadAllText(Path.Combine(folder, "starts.txt")).Trim().Should().Be("2");
    }

    [AvaloniaFact]
    public async Task A_copy_of_the_program_keeps_its_own_files()
    {
        var first = Make("Programs", CountsItsStarts);
        await Start(first);
        var copy = Directory.CreateDirectory(Path.Combine(directory, "Copied")).FullName;
        File.Copy(Path.Combine(first, "Made.dll"), Path.Combine(copy, "Made.dll"));

        await Start(copy);

        File.ReadAllText(Path.Combine(copy, "starts.txt")).Trim().Should().Be("1");
        File.ReadAllText(Path.Combine(first, "starts.txt")).Trim().Should().Be("1");
    }

    // The runner's own route to the same archive: the program beside it would see the archive's folder.
    [AvaloniaFact]
    public async Task An_archive_the_runner_is_given_runs_from_the_archives_folder()
    {
        var folder = Make("Programs", CountsItsStarts);

        Run(await Load(Path.Combine(folder, "Made.dll"), program: null));

        File.Exists(Path.Combine(folder, "starts.txt")).Should().BeTrue();
    }

    // Nothing is unpacked here, so the project's own folder is right, as it is under F5.
    [AvaloniaFact]
    public async Task A_project_the_runner_is_given_runs_from_its_own_folder()
    {
        var sources = Sources("Project", CountsItsStarts, startsAtSubMain: true);

        Run(await Load(Path.Combine(sources, "Made.vbp"), program: null));

        File.Exists(Path.Combine(sources, "starts.txt")).Should().BeTrue();
    }

    // App.Path is read, not used: when it was empty, a program's file went into the drive's root (#8804).
    [AvaloniaTheory]
    [InlineData(".", "Made.vbp")]
    [InlineData(".", "./Made.vbp")]
    [InlineData(".", "../Project/Made.vbp")]
    [InlineData("..", "Project/Made.vbp")]
    [InlineData("..", null)]
    public async Task App_Path_is_a_full_path_however_the_project_is_named(string startedIn, string? given)
    {
        var sources = Sources("Project", CountsItsStarts, startsAtSubMain: true);
        ZipFile.CreateFromDirectory(sources, Path.Combine(directory, "Made.dll"));
        var before = Environment.CurrentDirectory;
        try
        {
            Environment.CurrentDirectory = Path.GetFullPath(Path.Combine(sources, startedIn));

            // Null stands for an archive, which is beside its program and not in the project's folder.
            var project = await Load(given ?? "Made.dll", program: null);

            Interpreter.AppInfo.FromProject(project).Path.Should().Be(given is null ? directory : sources);
        }
        finally
        {
            Environment.CurrentDirectory = before;
        }
    }

    [Fact]
    public void A_full_path_keeps_a_short_name_as_it_was_typed()
    {
        var typed = Path.Combine(directory, "PROJEC~1", "x", "..", "Made.vbp");
        Program.FullPath(typed).Should().Be(Path.Combine(directory, "PROJEC~1", "Made.vbp"));
        Path.IsPathFullyQualified(Program.FullPath(directory[..1] + ":Made.vbp")).Should().BeTrue();
    }

    // What the project carries was unpacked, and is still read from there.
    [AvaloniaFact]
    public async Task The_projects_own_files_are_still_the_unpacked_ones()
    {
        var folder = Make("Programs", CountsItsStarts);

        var project = await Load(folder);

        Path.GetDirectoryName(project.AbsolutePath).Should().NotBe(folder);
        project.Modules.Should().ContainSingle().Which.AbsolutePath.Should().StartWith(Path.GetDirectoryName(project.AbsolutePath));
    }

    [AvaloniaFact]
    public async Task Each_start_unpacks_into_a_new_folder_of_its_own()
    {
        var folder = Make("Programs", CountsItsStarts);

        var first = Path.GetDirectoryName((await Load(folder)).AbsolutePath)!;
        var second = Path.GetDirectoryName((await Load(folder)).AbsolutePath)!;

        second.Should().NotBe(first);
        foreach (var unpacked in new[] { first, second })
        {
            Path.GetFileName(unpacked).Should().StartWith("hexide-program-");
            Directory.GetFiles(unpacked).Select(Path.GetFileName).Should().BeEquivalentTo("Form1.frm", "Made.vbp", "Module1.bas");
            Directory.Delete(unpacked, recursive: true);
        }
    }

    // A form's file list has its folder from the moment it's made, which is before any of the program's code runs.
    [AvaloniaFact]
    public async Task A_file_list_on_the_startup_form_shows_the_programs_folder()
    {
        var folder = Make("Programs", """
            Open App.Path & "/seen.txt" For Output As #1
            Print #1, File1.ListCount & " " & File1.List(0);
            Close #1
            """, startsAtSubMain: false, controls: "   Begin VB.FileListBox File1\r\n      Pattern = \"*.dat\"\r\n   End\r\n");
        File.WriteAllText(Path.Combine(folder, "book.dat"), "");

        await Start(folder);

        File.ReadAllText(Path.Combine(folder, "seen.txt")).Should().Be("1 book.dat");
    }

    private static async Task Start(string folder) => Run(await Load(folder));

    private static Task<ProjectDefinition> Load(string folder)
    {
        // The program itself needn't be there: the runner is told where it is, and looks only for the archive beside it.
        return Load(given: null, Path.Combine(folder, "Made.exe"));
    }

    // Off this thread, because the runner loads its project before it has a UI thread, and waits for it.
    private static async Task<ProjectDefinition> Load(string? given, string? program)
    {
        var (project, error) = await Task.Run(() => Program.Load(given, allowDownloaded: true, program, runner: program is null));
        error.Should().BeNull();
        return project!;
    }

    private static void Pump()
    {
        for (var i = 0; i < 20; i++)
            Dispatcher.UIThread.RunJobs();
    }

    private static void Run(ProjectDefinition project)
    {
        Exception? fault = null;
        void OnFault(VBWindowContext context, Exception e) => fault = e;
        void OnRunTimeError(VBWindowContext context, Interpreter.VBRunTimeException e) => fault = e;
        VBWindowContext.Faulted += OnFault;
        VBWindowContext.RunTimeError += OnRunTimeError;
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        try
        {
            _ = VBLoader.RunMadeProgram(project, cancel.Token, out _);
            Pump();
            fault.Should().BeNull();
        }
        finally
        {
            cancel.Cancel();
            Pump();
            VBWindowContext.Faulted -= OnFault;
            VBWindowContext.RunTimeError -= OnRunTimeError;
        }
    }

    /// <summary>Lays a program out as Make does, less the runner: the archive named for it, with the project inside.</summary>
    private string Make(string name, string code, bool startsAtSubMain = true, string controls = "")
    {
        var sources = Sources("Sources", code, startsAtSubMain, controls);
        var folder = Directory.CreateDirectory(Path.Combine(directory, name)).FullName;
        ZipFile.CreateFromDirectory(sources, Path.Combine(folder, "Made.dll"));
        return folder;
    }

    private string Sources(string name, string code, bool startsAtSubMain, string controls = "")
    {
        var folder = Directory.CreateDirectory(Path.Combine(directory, name)).FullName;
        void Write(string file, string text) => File.WriteAllText(Path.Combine(folder, file), text.ReplaceLineEndings("\r\n"));
        Write("Module1.bas", "Attribute VB_Name = \"Module1\"\r\nPublic Sub Main()\r\n" + (startsAtSubMain ? code : "") + "\r\nEnd Sub\r\n");
        Write("Form1.frm", "VERSION 5.00\r\nBegin VB.Form Form1\r\n" + controls + "End\r\nAttribute VB_Name = \"Form1\"\r\n"
            + "Private Sub Form_Load()\r\n" + (startsAtSubMain ? "" : code) + "\r\nEnd Sub\r\n");
        Write("Made.vbp", "Type=Exe\r\nForm=Form1.frm\r\nModule=Module1; Module1.bas\r\nStartup=\"" + (startsAtSubMain ? "Sub Main" : "Form1")
            + "\"\r\nName=\"Made\"\r\n");
        return folder;
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);
}
