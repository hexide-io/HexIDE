using System.IO;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

public class FileSystemTests : BaseVBTestFixture, IDisposable
{
    private readonly string dir = Directory.CreateTempSubdirectory("hexide-fs-").FullName;

    public FileSystemTests()
    {
        foreach (var (name, contents) in new[] { ("a.txt", "abc"), ("b.txt", "ab"), ("c.htm", "c"), ("d.html", "d"), ("x.tmp", "x"), ("y.tmp", "y"), ("q1.dat", "q"), ("q2.dat", "q"), ("h.txt", "h"), ("r.txt", "r"), ("s.txt", "s") })
            File.WriteAllText(Path.Combine(dir, name), contents);
        if (OperatingSystem.IsWindows())
        {
            File.SetAttributes(Path.Combine(dir, "h.txt"), FileAttributes.Hidden);
            File.SetAttributes(Path.Combine(dir, "r.txt"), FileAttributes.ReadOnly);
            File.SetAttributes(Path.Combine(dir, "s.txt"), FileAttributes.System);
        }
        Directory.CreateDirectory(Path.Combine(dir, "sub"));
        File.WriteAllText(Path.Combine(dir, "sub", "in.txt"), "i");
        Directory.CreateDirectory(Path.Combine(dir, "empty"));
    }

    public void Dispose()
    {
        foreach (var path in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)) File.SetAttributes(path, FileAttributes.Normal);
        Directory.Delete(dir, true);
    }

    private static Vb6Value Long(int value) => new((long)value);

    private Task Execute(string code) => Run($"ChDir \"{dir}\"\n" + code);

    [Theory]
    [InlineData("MkDir \"new\"", "Dir(\"new\", 16)", "new")]
    [InlineData("MkDir \"slash\\\"", "Dir(\"slash\", 16)", "slash")]
    [InlineData("RmDir \"empty\"", "Dir(\"empty\", 16)", "")]
    [InlineData("FileCopy \"a.txt\", \"e.txt\"", "Dir(\"e.txt\")", "e.txt")]
    [InlineData("FileCopy \"a.txt\", \"b.txt\"", "CStr(FileLen(\"b.txt\"))", "3")]
    [InlineData("Name \"a.txt\" As \"f.txt\"", "Dir(\"f.txt\")", "f.txt")]
    [InlineData("Name \"a.txt\" As \"a.txt\"", "Dir(\"a.txt\")", "a.txt")]
    [InlineData("Name \"a.txt\" As \"A.TXT\"", "Dir(\"a.txt\")", "A.TXT")]
    [InlineData("Name \"empty\" As \"renamed\"", "Dir(\"renamed\",16)", "renamed")]
    [InlineData("Name \"a.txt\" As \"sub\\moved.txt\"", "Dir(\"sub\\moved.txt\")", "moved.txt")]
    [InlineData("Kill \"a.txt\"", "Dir(\"a.txt\")", "")]
    [InlineData("Kill \"*.tmp\"", "Dir(\"*.tmp\")", "")]
    [InlineData("Kill \"q?.dat\"", "Dir(\"q?.dat\")", "")]
    public async Task Mutation_rows(string statement, string expression, string expected)
    {
        await Execute(statement + "\nDebug.Print " + expression);
        AssertDebugLog([new Vb6Value(expected)]);
    }

    /// <summary>
    /// A path with no name at its end deletes nothing and raises 53 (#7956; vb6.exe SP6, native and p-code, 2026-12-23,
    /// docs/vb6-fidelity-oracle/filesystem.md, "Kill given a folder and no name"). It used to delete every normal file in the
    /// folder.
    /// </summary>
    [Theory]
    [InlineData(@"sub\")]
    [InlineData("sub/")]
    [InlineData(@"sub\\")]
    [InlineData(@"sub\ ")]
    [InlineData(@"sub\   ")]
    [InlineData(@"sub\.")]
    [InlineData(@"sub\ .")]
    [InlineData(@"sub\...")]
    [InlineData(@"sub\. .")]
    [InlineData(@"sub\..")]
    [InlineData(@"sub\..\")]
    [InlineData(@".\")]
    [InlineData(".")]
    [InlineData(" ")]
    [InlineData("sub")]
    public async Task Kill_of_a_folder_and_no_name_deletes_nothing(string path)
    {
        var before = Listing();
        await Execute($"On Error Resume Next\nKill \"{path}\"\nDebug.Print Err.Number\nErr.Clear\nKill CurDir & \"\\\" & \"{path}\"\nDebug.Print Err.Number");
        Listing().Should().Equal(before);
        AssertDebugLog([Long(53), Long(53)]);
    }

    [Fact]
    public async Task Kill_of_the_programs_folder_and_an_empty_name_deletes_nothing()
    {
        var before = Listing();
        await Execute("""
            Dim sName As String
            On Error Resume Next
            Kill CurDir & "\" & sName
            Debug.Print Err.Number
            """);
        Listing().Should().Equal(before);
        AssertDebugLog([Long(53)]);
    }

    [Fact]
    public async Task Kill_still_deletes_what_a_name_or_a_pattern_in_a_folder_matches()
    {
        File.WriteAllText(Path.Combine(dir, "sub", "keep.log"), "k");
        await Execute(@"Kill ""sub\in.txt""");
        Listing().Should().Contain("sub/keep.log").And.NotContain("sub/in.txt");
        await Execute(@"Kill ""sub\*""");
        Listing().Should().NotContain("sub/keep.log").And.Contain("a.txt");
    }

    private string[] Listing() => Directory.EnumerateFileSystemEntries(dir, "*", new EnumerationOptions
            { RecurseSubdirectories = true, AttributesToSkip = 0 })
        .Select(path => Path.GetRelativePath(dir, path).Replace('\\', '/')).Order(StringComparer.Ordinal).ToArray();

    [Theory]
    [InlineData("MkDir \"empty\"",75)]
    [InlineData("MkDir \"a.txt\"",75)]
    [InlineData("MkDir \"missing\\new\"",76)]
    [InlineData("MkDir \"\"",76)]
    [InlineData("RmDir \"sub\"",75)]
    [InlineData("RmDir \"missing\"",76)]
    [InlineData("RmDir \"a.txt\"",76)]
    [InlineData("RmDir \"e*\"",76)]
    [InlineData("RmDir \"\"",76)]
    [InlineData("Debug.Print FileLen(\"missing\")",53)]
    [InlineData("Debug.Print FileLen(\"\")",53)]
    [InlineData("Debug.Print FileLen(\"*.txt\")",52)]
    [InlineData("Debug.Print FileDateTime(\"missing\")",53)]
    [InlineData("Debug.Print FileDateTime(\"*.txt\")",52)]
    [InlineData("Debug.Print GetAttr(\"missing\")",53)]
    [InlineData("Debug.Print GetAttr(\"\")",53)]
    [InlineData("Debug.Print GetAttr(\"*.txt\")",52)]
    [InlineData("SetAttr \"a.txt\",16",5)]
    [InlineData("SetAttr \"a.txt\",8",5)]
    [InlineData("SetAttr \"missing\",0",53)]
    [InlineData("SetAttr \"*.txt\",0",52)]
    [InlineData("Open \"a.txt\" For Append As #1\nSetAttr \"a.txt\",0",55)]
    [InlineData("FileCopy \"missing\",\"e.txt\"",53)]
    [InlineData("FileCopy \"a.txt\",\"missing\\e.txt\"",76)]
    [InlineData("FileCopy \"a.txt\",\"empty\"",75)]
    [InlineData("FileCopy \"empty\",\"e.txt\"",75)]
    [InlineData("FileCopy \"a.txt\",\"a.txt\"",70)]
    [InlineData("FileCopy \"*.txt\",\"e.txt\"",52)]
    [InlineData("Open \"a.txt\" For Output As #1\nFileCopy \"a.txt\",\"e.txt\"",55)]
    [InlineData("Open \"b.txt\" For Output As #1\nFileCopy \"a.txt\",\"b.txt\"",55)]
    [InlineData("Name \"a.txt\" As \"b.txt\"",58)]
    [InlineData("Name \"missing\" As \"b.txt\"",53)]
    [InlineData("Name \"a.txt\" As \"missing\\b.txt\"",53)]
    [InlineData("Name \"*.txt\" As \"e.txt\"",52)]
    [InlineData("Open \"a.txt\" For Input As #1\nName \"a.txt\" As \"e.txt\"",55)]
    [InlineData("Kill \"missing\"",53)]
    [InlineData("Kill \"\"",53)]
    [InlineData("Kill \"*.zzz\"",53)]
    [InlineData("Kill \"empty\"",53)]
    [InlineData("Open \"a.txt\" For Input As #1\nKill \"a.txt\"",55)]
    [InlineData("Debug.Print Dir()",5)]
    [InlineData("Dim s As String\ns=Dir(\"missing\")\ns=Dir()",5)]
    [InlineData("Debug.Print Dir(\"*\",1024)",5)]
    [InlineData("Debug.Print Dir(\"*\",-1)",5)]
    [InlineData("Debug.Print Dir(Null)",13)]
    [InlineData("Debug.Print CurDir(Null)",13)]
    [InlineData("Dim e\nDebug.Print Dir(e)",13)]
    [InlineData("Dim e\nDebug.Print CurDir(e)",13)]
    [InlineData("Debug.Print CurDir(\"1\")",5)]
    [InlineData("Debug.Print CurDir(\"Q\")",68)]
    public async Task Error_rows(string statement, int number)
    {
        await Execute("On Error Resume Next\n" + statement + "\nDebug.Print Err.Number\nClose");
        AssertDebugLog([Long(number)]);
    }

    [Theory]
    [InlineData("Dir(\"A.TXT\")", "a.txt")]
    [InlineData("Dir(\"empty\",16)", "empty")]
    [InlineData("Dir(\"empty\")", "")]
    [InlineData("Dir(\"missing\\*\")", "")]
    [InlineData("Dir(\"*.zzz\")", "")]
    [InlineData("Dir(\"\")", "a.txt")]
    [InlineData("Dir(\".\\\")", "a.txt")]
    [InlineData("Dir(\".\\\",16)", ".")]
    [InlineData("Dir(\"*\",24)", ".")]
    [InlineData("Dir(\"*\",8)", "")]
    [InlineData("Dir(\"*.htm\")", "c.htm")]
    [InlineData("Dir$(\"A.TXT\")", "a.txt")]
    [InlineData("Dir(\"*.txt\",0)", "a.txt")]
    [InlineData("Dir(\"*.txt\",1)", "a.txt")]
    public async Task Dir_rows(string expression, string expected)
    {
        await Execute("Debug.Print " + expression);
        AssertDebugLog([new Vb6Value(expected)]);
    }

    [Fact]
    public async Task FileLen_reads_disk_before_and_after_Close()
    {
        await Execute("Open \"new\" For Output As #1\nPrint #1, \"abc\"\nDebug.Print FileLen(\"new\")\nClose\nDebug.Print FileLen(\"new\")");
        AssertDebugLog([Long(0),Long(5)]);
    }

    [Fact]
    public async Task Types_lengths_dates_and_current_directory()
    {
        await Execute("Debug.Print FileLen(\"a.txt\")\nDebug.Print FileLen(\"empty\")\nDebug.Print GetAttr(\"sub\\\")\nDebug.Print TypeName(FileDateTime(\"a.txt\"))\nDebug.Print TypeName(FileDateTime(\"sub\"))\nDebug.Print CurDir\nDebug.Print CurDir$(\"\")");
        AssertDebugLog([Long(3),Long(0),Long(16),new Vb6Value("Date"),new Vb6Value("Date"),new Vb6Value(dir),new Vb6Value(dir)]);
    }

    [Fact]
    public async Task Listing_is_sorted_snapshot_and_new_pattern_restarts_it()
    {
        await Execute("Debug.Print Dir(\"*.tmp\")\nKill \"x.tmp\"\nDebug.Print Dir()\nDebug.Print Dir()\nDebug.Print Dir(\"?.htm\")\nDebug.Print Dir(\"?.dat\")");
        AssertDebugLog([new Vb6Value("x.tmp"),new Vb6Value("y.tmp"),new Vb6Value(""),new Vb6Value("c.htm"),new Vb6Value("")]);
    }

    [Fact]
    public async Task Input_allows_SetAttr_and_FileCopy()
    {
        await Execute("Open \"a.txt\" For Input As #1\nSetAttr \"a.txt\",0\nFileCopy \"a.txt\",\"e.txt\"\nClose\nDebug.Print FileLen(\"e.txt\")");
        AssertDebugLog([Long(3)]);
    }
    [WindowsOnlyFact]
    public async Task Windows_attribute_rows()
    {
        await Execute("SetAttr \"h.txt\",2\nSetAttr \"r.txt\",1\nSetAttr \"s.txt\",4\nDebug.Print GetAttr(\"h.txt\")\nDebug.Print GetAttr(\"r.txt\")\nDebug.Print GetAttr(\"s.txt\")\nDebug.Print FileLen(\"h.txt\")");
        AssertDebugLog([Long(2),Long(1),Long(4),Long(1)]);
    }

    [Theory]
    [InlineData("Debug.Print FileLen(\"a.txt\")", 3)]
    [InlineData("Debug.Print FileLen(\"empty\")", 0)]
    [InlineData("Debug.Print GetAttr(\"sub\")", 16)]
    [InlineData("Debug.Print GetAttr(\"sub\\\")", 16)]
    [InlineData("SetAttr \"a.txt\",0\nDebug.Print GetAttr(\"a.txt\")", 0)]
    [InlineData("SetAttr \"sub\",0\nDebug.Print GetAttr(\"sub\")", 16)]
    public async Task Numeric_rows(string code, int expected)
    {
        await Execute(code);
        AssertDebugLog([Long(expected)]);
    }

    [Theory]
    [InlineData("a.txt")]
    [InlineData("sub")]
    public async Task Date_rows(string path)
    {
        var date = File.GetLastWriteTime(Path.Combine(dir,path));
        date = new DateTime(date.Ticks - date.Ticks % TimeSpan.TicksPerSecond);
        await Execute($"Debug.Print FileDateTime(\"{path}\")");
        AssertDebugLog([new Vb6Value(VbDate.FromDateTime(date))]);
    }

    // #8005 measured these rows with VB6 SP6, in native and p-code builds.
    [Theory]
    [InlineData("e.txt", false)]
    [InlineData("b.txt", false)]
    [InlineData("e.txt", true)]
    public async Task FileCopy_preserves_the_source_date(string destination, bool readOnly)
    {
        var source = Path.Combine(dir, "a.txt");
        var date = new DateTime(2001, 2, 3, 4, 5, 6);
        File.SetLastWriteTime(source, date);
        if (readOnly)
            File.SetAttributes(source, FileAttributes.ReadOnly);

        await Execute($"FileCopy \"a.txt\", \"{destination}\"\nDebug.Print FileDateTime(\"{destination}\")");
        AssertDebugLog([new Vb6Value(VbDate.FromDateTime(date))]);
    }

    // #8005 ran each statement alone under On Error Resume Next.
    [Theory]
    [InlineData("Kill nul", 94)]
    [InlineData("MkDir nul", 94)]
    [InlineData("RmDir nul", 94)]
    [InlineData("ChDir nul", 94)]
    [InlineData("SetAttr nul, 0", 94)]
    [InlineData("ChDrive nul", 94)]
    [InlineData("v = FileDateTime(nul)", 94)]
    [InlineData("FileCopy nul, \"x\"", 94)]
    [InlineData("FileCopy \"a.txt\", nul", 94)]
    [InlineData("Name nul As \"x\"", 94)]
    [InlineData("Name \"a.txt\" As nul", 94)]
    [InlineData("Kill emp", 13)]
    [InlineData("FileCopy \"sub\\\", \"x1.txt\"", 76)]
    [InlineData("FileCopy \"a.txt\", \"sub\\\"", 76)]
    [InlineData("n = FileLen(\"sub\\\")", 53)]
    [InlineData("v = FileDateTime(\"sub\\\")", 53)]
    [InlineData("SetAttr \"sub\\\", 0", 0)]
    [InlineData("Kill \"sub\\\"", 53)]
    [InlineData("SetAttr \"a.txt\", nul", 94)]
    [InlineData("v = Dir(nul)", 13)]
    [InlineData("Open nul For Input As #1", 94)]
    [InlineData("MkDir emp", 76)]
    [InlineData("ChDir emp", 76)]
    [InlineData("ChDrive emp", 0)]
    [InlineData("Open emp For Input As #1", 75)]
    public async Task Path_error_rows(string statement, int number)
    {
        await Execute($"""
            Dim nul As Variant, emp As Variant, v As Variant, n As Variant
            nul = Null
            On Error Resume Next
            {statement}
            Debug.Print Err.Number
            """);
        AssertDebugLog([Long(number)]);
    }

    // #8005 measured 76 on Windows. On Linux, FileStream refuses the directory with UnauthorizedAccessException (75).
    [WindowsOnlyFact]
    public async Task Open_for_Input_rejects_a_folder_with_a_trailing_backslash()
    {
        await Execute("On Error Resume Next\nOpen \"sub\\\" For Input As #1\nDebug.Print Err.Number");
        AssertDebugLog([Long(76)]);
    }

    [Theory]
    [InlineData("Name \"empty\" As \"moved2\\\"", "empty", "moved2")]
    [InlineData("Name \"sub\\\" As \"moved\"", "sub", "moved")]
    public async Task Name_renames_a_folder_with_a_trailing_backslash(string statement, string source, string destination)
    {
        await Execute(statement);
        Directory.Exists(Path.Combine(dir, source)).Should().BeFalse();
        Directory.Exists(Path.Combine(dir, destination)).Should().BeTrue();
    }

    [Fact]
    public async Task MkDir_accepts_a_folder_with_a_trailing_backslash()
    {
        await Execute("MkDir \"made\\\"");
        Directory.Exists(Path.Combine(dir, "made")).Should().BeTrue();
    }

    [Fact]
    public async Task RmDir_accepts_a_folder_with_a_trailing_backslash()
    {
        await Execute("RmDir \"empty\\\"");
        Directory.Exists(Path.Combine(dir, "empty")).Should().BeFalse();
    }

    [Theory]
    [InlineData("""FileLen("sub")""", 0)]
    [InlineData("""GetAttr("sub\")""", 16)]
    public async Task Folder_query_rows(string expression, int expected)
    {
        await Execute("Debug.Print " + expression);
        AssertDebugLog([Long(expected)]);
    }

    [Fact]
    public async Task Dir_question_mark_and_sorted_order()
    {
        await Execute("Dim s As String, result As String\ns=Dir(\"?.txt\")\nDo While s<>\"\"\nresult=result & s & \",\"\ns=Dir()\nLoop\nDebug.Print result");
        AssertDebugLog([new Vb6Value(OperatingSystem.IsWindows() ? "a.txt,b.txt,r.txt," : "a.txt,b.txt,h.txt,r.txt,s.txt,")]);
    }

    [Fact]
    public async Task Dir_directory_names_follow_dot_entries_in_sorted_order()
    {
        await Execute("Debug.Print Dir(\"*\",16)\nDebug.Print Dir()\nDebug.Print Dir()\nDebug.Print Dir(\"*.tmp\")\nDebug.Print Dir(\"*.htm\")\nDebug.Print Dir()");
        AssertDebugLog([new Vb6Value("."),new Vb6Value(".."),new Vb6Value("a.txt"),new Vb6Value("x.tmp"),new Vb6Value("c.htm"),new Vb6Value("")]);
    }

    [WindowsOnlyTheory]
    [InlineData("Debug.Print GetAttr(\"a.txt\")",32)]
    [InlineData("SetAttr \"a.txt\",32\nDebug.Print GetAttr(\"a.txt\")",32)]
    [InlineData("SetAttr \"a.txt\",39\nDebug.Print GetAttr(\"a.txt\")",39)]
    [InlineData("SetAttr \"a.txt\",39\nSetAttr \"a.txt\",0\nDebug.Print GetAttr(\"a.txt\")",0)]
    [InlineData("SetAttr \"sub\",2\nDebug.Print GetAttr(\"sub\")",18)]
    [InlineData("SetAttr \"sub\",2\nSetAttr \"sub\",0\nDebug.Print GetAttr(\"sub\")",16)]
    [InlineData("SetAttr \"h.txt\",2\nDebug.Print FileLen(\"h.txt\")",1)]
    [InlineData("SetAttr \"a.txt\",1\nFileCopy \"a.txt\",\"e.txt\"\nDebug.Print GetAttr(\"e.txt\")",32)]
    public async Task Windows_numeric_rows(string code, int expected)
    {
        await Execute(code);
        AssertDebugLog([Long(expected)]);
    }

    [WindowsOnlyTheory]
    [InlineData("SetAttr \"b.txt\",1\nFileCopy \"a.txt\",\"b.txt\"",75)]
    [InlineData("SetAttr \"b.txt\",2\nFileCopy \"a.txt\",\"b.txt\"",75)]
    [InlineData("SetAttr \"r.txt\",1\nKill \"r.txt\"",75)]
    [InlineData("SetAttr \"h.txt\",2\nKill \"h.txt\"",53)]
    [InlineData("SetAttr \"s.txt\",4\nKill \"s.txt\"",53)]
    public async Task Windows_error_rows(string code, int expected)
    {
        await Execute("On Error Resume Next\n" + code + "\nDebug.Print Err.Number");
        AssertDebugLog([Long(expected)]);
    }

    [WindowsOnlyTheory]
    [InlineData("SetAttr \"h.txt\",2\nDebug.Print Dir(\"h.txt\")", "")]
    [InlineData("SetAttr \"h.txt\",2\nDebug.Print Dir(\"h.txt\",2)", "h.txt")]
    [InlineData("SetAttr \"s.txt\",4\nDebug.Print Dir(\"s.txt\")", "")]
    [InlineData("SetAttr \"s.txt\",4\nDebug.Print Dir(\"s.txt\",4)", "s.txt")]
    [InlineData("SetAttr \"r.txt\",1\nDebug.Print Dir(\"r.txt\")", "r.txt")]
    [InlineData("SetAttr \"r.txt\",1\nName \"r.txt\" As \"new.txt\"\nDebug.Print Dir(\"new.txt\")", "new.txt")]
    [InlineData("FileCopy \"a.txt\",\"h.log\"\nFileCopy \"a.txt\",\"n.log\"\nSetAttr \"h.log\",2\nKill \"*.log\"\nDebug.Print Dir(\"*.log\",2)", "h.log")]
    public async Task Windows_name_rows(string code, string expected)
    {
        await Execute(code);
        AssertDebugLog([new Vb6Value(expected)]);
    }

    [UnixOnlyTheory]
    [InlineData("Debug.Print GetAttr(\".hidden\")",2)]
    [InlineData("SetAttr \".hidden\",0\nDebug.Print GetAttr(\".hidden\")",2)]
    [InlineData("On Error Resume Next\nKill \".hidden\"\nDebug.Print Err.Number",53)]
    [InlineData("SetAttr \"a.txt\",1\nOn Error Resume Next\nKill \"a.txt\"\nDebug.Print Err.Number",75)]
    [InlineData("FileCopy \"a.txt\",\"e.txt\"\nDebug.Print GetAttr(\"e.txt\")",0)]
    [InlineData("SetAttr \"a.txt\",1\nFileCopy \"a.txt\",\"e.txt\"\nDebug.Print GetAttr(\"e.txt\")",0)]
    [InlineData("SetAttr \"b.txt\",1\nOn Error Resume Next\nFileCopy \"a.txt\",\"b.txt\"\nDebug.Print Err.Number",75)]
    [InlineData("SetAttr \"r.txt\",1\nName \"r.txt\" As \"renamed.txt\"\nDebug.Print FileLen(\"renamed.txt\")",1)]
    public async Task Unix_attribute_rows(string code, int expected)
    {
        File.WriteAllText(Path.Combine(dir,".hidden"),"h");
        await Execute(code);
        AssertDebugLog([Long(expected)]);
    }

    // The attributes a Unix host keeps: none on Linux, while macOS keeps Hidden as a file flag. GetAttr reads what the
    // host kept, so the same SetAttr reads back differently there.
    [UnixOnlyFact]
    public async Task Unix_host_keeps_only_the_attributes_it_can()
    {
        await Execute("SetAttr \"a.txt\",38\nDebug.Print GetAttr(\"a.txt\")");
        AssertDebugLog([Long(OperatingSystem.IsMacOS() ? 2 : 0)]);
    }

    [UnixOnlyTheory]
    [InlineData("Dir(\".hidden\")", "")]
    [InlineData("Dir(\".hidden\",2)", ".hidden")]
    [InlineData("Dir(\".hidden\",4)", "")]
    public async Task Unix_Dir_hidden_rows(string expression, string expected)
    {
        File.WriteAllText(Path.Combine(dir,".hidden"),"h");
        await Execute("Debug.Print " + expression);
        AssertDebugLog([new Vb6Value(expected)]);
    }

    [Fact]
    public async Task ChDir_uses_Open_resolution_and_is_local_to_the_interpreter()
    {
        var before = Environment.CurrentDirectory;
        await Execute("ChDir \"sub\"\nDebug.Print CurDir\nOpen \"in.txt\" For Input As #1\nDebug.Print FileLen(\"in.txt\")\nClose");
        AssertDebugLog([new Vb6Value(Path.Combine(dir,"sub")),Long(1)]);
        Environment.CurrentDirectory.Should().Be(before);
    }

    [WindowsOnlyTheory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task CurDir_uses_only_the_first_drive_character(int form)
    {
        var drive = Path.GetPathRoot(dir)![..1];
        if (form == 1) drive = drive.ToLowerInvariant();
        if (form == 2) drive += ":\\Windows";
        await Execute($"Debug.Print CurDir(\"{drive}\")");
        AssertDebugLog([new Vb6Value(dir)]);
    }

    [Theory]
    [InlineData("CurDir")]
    [InlineData("CurDir(\"\")")]
    [InlineData("CurDir$")]
    public async Task Current_directory_rows(string expression)
    {
        await Execute("Debug.Print " + expression);
        AssertDebugLog([new Vb6Value(dir)]);
    }

    [UnixOnlyTheory]
    [InlineData("CurDir(\"C\")")]
    [InlineData("CurDir(\"c\")")]
    [InlineData("CurDir(\"C:\\Windows\")")]
    public async Task Unix_drive_queries_are_unavailable(string expression)
    {
        await Execute("On Error Resume Next\nDebug.Print " + expression + "\nDebug.Print Err.Number");
        AssertDebugLog([Long(68)]);
    }

    [Fact]
    public async Task Unix_hidden_is_excluded_from_wildcard_Kill_unless_the_host_has_real_hidden_attributes()
    {
        // A leading dot is reported as Hidden by .NET on Unix and an ordinary name on Windows.
        File.WriteAllText(Path.Combine(dir,".hidden.log"),"h");
        File.WriteAllText(Path.Combine(dir,"normal.log"),"n");
        await Execute("Kill \"*.log\"\nDebug.Print Dir(\"normal.log\")");
        AssertDebugLog([new Vb6Value("")]);
        File.Exists(Path.Combine(dir,".hidden.log")).Should().Be(!OperatingSystem.IsWindows());
    }

    [Theory]
    [InlineData("Debug.Print Dir()", "Invalid procedure call or argument")]
    [InlineData("Debug.Print Dir(Null)", "Type mismatch")]
    [InlineData("Debug.Print FileLen(\"*\")", "Bad file name or number")]
    [InlineData("Kill \"missing\"", "File not found")]
    [InlineData("Open \"a.txt\" For Input As #1\nKill \"a.txt\"", "File already open")]
    [InlineData("Name \"a.txt\" As \"b.txt\"", "File already exists")]
    [InlineData("Debug.Print CurDir(\"Q\")", "Device unavailable")]
    [InlineData("FileCopy \"a.txt\",\"a.txt\"", "Permission denied")]
    [InlineData("RmDir \"sub\"", "Path/File access error")]
    [InlineData("MkDir \"missing\\new\"", "Path not found")]
    public async Task Errors_use_the_measured_descriptions(string code, string description)
    {
        await Execute("On Error Resume Next\n" + code + "\nDebug.Print Err.Description\nClose");
        AssertDebugLog([new Vb6Value(description)]);
    }

}
