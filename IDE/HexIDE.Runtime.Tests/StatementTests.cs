using System.IO;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

public class StatementTests : BaseVBTestFixture
{
    // ChDir/ChDrive gap-audit fix: the old code used a string-unpack that never succeeds, so they ALWAYS threw
    // (never applied anything). Now oracle-pinned (vb6.exe): ChDir failures → Path Not Found (76); ChDrive with a
    // non-drive-letter first char → Invalid Procedure Call (5); empty ChDrive → no-op. These error/no-op paths do
    // not mutate the process-global working directory, so they're CI-safe (a failed ChDir leaves CWD unchanged).
    [Fact]
    public async Task ChDir_NonexistentPath_RaisesPathNotFound()
    {
        await Run("On Error Resume Next\nChDir \"/no_such_dir_hexide_zzz_9999\"\nDebug.Print Err.Number\n");
        AssertDebugLog([new Vb6Value(76L)]);
    }

    [Fact]
    public async Task ChDrive_NonDriveLetter_RaisesInvalidProcedureCall()
    {
        // `ChDrive 5` coerces to "5"; '5' is not a valid drive letter → Error 5 (oracle-verified). Deterministic.
        await Run("On Error Resume Next\nChDrive 5\nDebug.Print Err.Number\n");
        AssertDebugLog([new Vb6Value(5L)]);
    }

    [Fact]
    public async Task ChDrive_EmptyString_IsNoOp()
    {
        await Run("On Error Resume Next\nChDrive \"\"\nDebug.Print Err.Number\n");
        AssertDebugLog([new Vb6Value(0L)]);
    }

    // VB6 SP6 native and p-code, measured in #6424 (oracle PR #6441). Run the prefix for each row so that
    // a failure in an earlier row's output cannot hide a later difference.
    public static TheoryData<int, string, string> CurrentDriveRows => new()
    {
        { 0, "", @"0|C:\project|C:\project|Q:\" },
        { 1, """ChDir "C:\a" """, @"0|C:\a|C:\a|Q:\" },
        { 2, """ChDir "Q:\sub" """, @"0|C:\a|C:\a|Q:\sub" },
        { 3, """ChDrive "C" """, @"0|C:\a|C:\a|Q:\sub" },
        { 4, """ChDir "rel" """, @"0|C:\a\rel|C:\a\rel|Q:\sub" },
        { 5, """ChDrive "Q" """, @"0|Q:\sub|C:\a\rel|Q:\sub" },
        { 6, """ChDir "rel" """, @"0|Q:\sub\rel|C:\a\rel|Q:\sub\rel" },
        { 7, """ChDrive "c:\no\such" """, @"0|C:\a\rel|C:\a\rel|Q:\sub\rel" },
        { 8, """ChDrive "" """, @"0|C:\a\rel|C:\a\rel|Q:\sub\rel" },
        { 9, """ChDrive "W" """, @"68|C:\a\rel|C:\a\rel|Q:\sub\rel" },
    };

    [WindowsOnlyTheory]
    [MemberData(nameof(CurrentDriveRows))]
    public async Task ChDir_ChDrive_and_CurDir_keep_one_folder_per_drive(int step, string statement, string expected)
    {
        var earlier = string.Join("\n", CurrentDriveRows.Take(step).Select(row => row.Data.Item2));
        var program = DriveProgram($"""
            On Error Resume Next
            {earlier}
            Err.Clear
            {statement}
            Debug.Print Err.Number & "|" & CurDir & "|" & CurDir("C") & "|" & CurDir("Q")
            """, @"C:\project", new('C', @"C:\"), new('Q', @"Q:\"));
        program.BuiltIns.Files.DirectoryExists = path => path is
            @"C:\" or @"C:\project" or @"C:\a" or @"C:\a\rel" or @"Q:\" or @"Q:\sub" or @"Q:\sub\rel";

        var before = Environment.CurrentDirectory;
        try
        {
            await program.Execute();
            AssertDebugLog([new Vb6Value(expected)]);
        }
        finally
        {
            if (Environment.CurrentDirectory != before)
                Environment.CurrentDirectory = before;
        }
    }

    [Fact]
    public async Task ChDrive_and_ChDir_leave_the_process_folder_alone()
    {
        var folder = Directory.CreateTempSubdirectory("hexide-chdrive-").FullName;
        var root = Path.GetPathRoot(folder)!;
        var drive = OperatingSystem.IsWindows() ? char.ToUpperInvariant(root[0]) : 'C';
        var program = DriveProgram($"""
            ChDrive "{drive}"
            ChDir "{folder}"
            Debug.Print CurDir
            """, folder, new FileSystemDrive(drive, OperatingSystem.IsWindows() ? root : folder));
        var before = Environment.CurrentDirectory;
        try
        {
            await program.Execute();
            Environment.CurrentDirectory.Should().Be(before);
            AssertDebugLog([new Vb6Value(folder)]);
        }
        finally
        {
            if (Environment.CurrentDirectory != before)
                Environment.CurrentDirectory = before;
            Directory.Delete(folder);
        }
    }

    // The HexIDE path policy requested in #6424. VB6 drive-relative paths were not measured.
    [WindowsOnlyFact]
    public async Task ChDir_resolves_a_drive_relative_path_from_that_drives_folder()
    {
        var program = DriveProgram("""
            ChDir "Q:\sub"
            ChDir "Q:rel"
            Debug.Print CurDir & "|" & CurDir("Q")
            """, @"C:\project", new('C', @"C:\"), new('Q', @"Q:\"));
        program.BuiltIns.Files.DirectoryExists = path => path is @"Q:\" or @"Q:\sub" or @"Q:\sub\rel";

        await program.Execute();

        AssertDebugLog([new Vb6Value(@"C:\project|Q:\sub\rel")]);
    }

    [Fact]
    public async Task File_statements_use_the_selected_drives_folder()
    {
        var folder = Directory.CreateTempSubdirectory("hexide-drive-files-").FullName;
        var before = Environment.CurrentDirectory;
        try
        {
            var other = Directory.CreateDirectory(Path.Join(folder, "other")).FullName;
            var sub = Directory.CreateDirectory(Path.Join(other, "sub")).FullName;
            File.WriteAllText(Path.Join(folder, "keep.txt"), "keep");
            var drives = new FileSystemDrive[] { new('C', folder), new('Q', other) };
            await DriveProgram($"""
                ChDir "{sub}"
                ChDrive "Q"
                Open "created.txt" For Output As #1
                Print #1, "file"
                Close #1
                Debug.Print CurDir
                Debug.Print Dir("created.txt")
                Debug.Print Dir("{Path.Join(sub, "created.txt")}")
                ChDrive "C"
                Debug.Print Dir("keep.txt")
                ChDrive "Q"
                Kill "created.txt"
                """, folder, drives).Execute();
            await DriveProgram("""Debug.Print CurDir("Q")""", folder, drives).Execute();

            AssertDebugLog([new Vb6Value(sub), new Vb6Value("created.txt"), new Vb6Value("created.txt"),
                new Vb6Value("keep.txt"), new Vb6Value(other)]);
            Directory.GetFiles(sub).Should().BeEmpty();
            Directory.GetFiles(folder).Should().Equal(Path.Join(folder, "keep.txt"));
        }
        finally
        {
            if (Environment.CurrentDirectory != before)
                Environment.CurrentDirectory = before;
            Directory.Delete(folder, recursive: true);
        }
    }

    private BasicInterpreter DriveProgram(string code, string projectFolder, params FileSystemDrive[] drives)
    {
        var program = new BasicInterpreter(new MockStdLib(debug, written, dialogs, SettingsStore), context, new(), code);
        program.BuiltIns.Files.ProjectFolder = () => projectFolder;
        program.BuiltIns.Files.ReadFileSystemDrives = () => drives;
        return program;
    }

    public static TheoryData<int, int, int[], int> ForLoopData => new()
    {
        { 1, 5, new[] { 1, 2, 3, 4, 5, 6 }, 1 },          // Simple increment loop
        { 5, 1, new[] { 5, 4, 3, 2, 1, 0 }, -1 },         // Simple decrement loop
        { 5, 1, new[] { 5 }, 1 },                          // No-step decrement (step defaults 1)
        { 1, 5, new[] { 1, 3, 5, 7 }, 2 },                // Increment by step 2
        { 10, 2, new[] { 10, 8, 6, 4, 2, 0 }, -2 },       // Decrement by step -2
        { 1, 1, new[] { 1, 2 }, 1 },                       // Single iteration (start = end)
    };

    [Theory]
    [MemberData(nameof(ForLoopData))]
    public async Task ForLoop_ShouldIterateCorrectly(int start, int end, int[] expectedValues, int step)
    {
        string code = $@"
            For i = {start} To {end}" + (step == 1 ? "" : $" Step {step}") + $@"
                Debug.Print i
            Next
            Debug.Print i
        ";

        await Run(code);

        var expectedLog = expectedValues.Select(value => new Vb6Value(value)).ToList();

        AssertDebugLog(expectedLog);
    }

    [Fact]
    public async Task ExitFor_ShouldTerminateLoopEarly()
    {
        string code = @"
            Dim result
            For i = 1 To 10
                If i = 2 Then
                    Exit For
                End If
                Debug.Print i
            Next
            Debug.Print i
        ";

        await Run(code);

        var expectedLog = new[]
        {
            new Vb6Value(1),
            new Vb6Value(2)
        };

        AssertDebugLog(expectedLog.ToList());
    }

    [Fact]
    public async Task ExitSub_ShouldTerminateLoopEarly()
    {
        string code = @"
            Dim result
            Public Sub Test()
                For i = 1 To 10
                    If i = 2 Then
                        Exit Sub
                    End If
                    Debug.Print i
                Next
            End Sub
            Call Test
        ";

        await Run(code);

        var expectedLog = new[]
        {
            new Vb6Value(1)
        };

        AssertDebugLog(expectedLog.ToList());
    }

    [Theory]
    [InlineData(1, "One")]                          // Simple case / condition and operator
    [InlineData(2, "Two")]                          // Simple case
    [InlineData(3, "Three")]                        // Simple case
    [InlineData(4, "Number greater than 3")]        // Case with Else
    [InlineData(5, "Number greater than 3")]        // Case with Else
    [InlineData(10, "Between 10 and 20")]           // Case with a range
    [InlineData(15, "14, 15, 16")]
    [InlineData(0, "Out of range")]                 // Case with a range
    [InlineData(100, "Number greater than 3")]      // Case with a range
    [InlineData(20, "Between 10 and 20")]           // Case with To range
    public async Task SelectCaseTests(int input, string expectedOutput)
    {
        string code = $@"
        Select Case {input}
            Case 1
                Debug.Print ""One""
            Case 2
                Debug.Print ""Two""
            Case 3
                Debug.Print ""Three""
            Case 14,15,16
                Debug.Print ""14, 15, 16""
            Case 10 To 20
                Debug.Print ""Between 10 and 20""
            Case Is > 3
                Debug.Print ""Number greater than 3""
            Case Else
                Debug.Print ""Out of range""
        End Select
    ";

        await Run(code);
        AssertDebugLog([new Vb6Value(expectedOutput)]);
    }
}
