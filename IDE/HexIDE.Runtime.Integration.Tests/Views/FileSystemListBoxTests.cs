using System.IO;
using System.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

// #164, measured on VB6 SP6, native and p-code (oracle PRs #6408 and #6409).
public sealed class FileSystemListBoxTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("hexide-fs-list-").FullName;
    private string Start => Path.Join(root, "start");
    private string Other => Path.Join(root, "other");

    public FileSystemListBoxTests()
    {
        Directory.CreateDirectory(Other);
        Directory.CreateDirectory(Path.Join(Other, "x"));
        foreach (var name in new[] { "beta", "Alpha", "gamma dir", "sysd" })
            Directory.CreateDirectory(Path.Join(Start, name));
        foreach (var name in new[] { "b.txt", "A.TXT", "c.frm", "d", "Long Name File.txt", "r.txt" })
            File.WriteAllText(Path.Join(Start, name), "");
        File.WriteAllText(Path.Join(Other, "o1.txt"), "");
        File.WriteAllText(Path.Join(Other, "o2.frm"), "");
    }

    public void Dispose()
    {
        File.SetAttributes(Path.Join(Start, "r.txt"), FileAttributes.Normal);
        var readOnly = Path.Join(root, "d", "ro.txt");
        if (File.Exists(readOnly))
            File.SetAttributes(readOnly, FileAttributes.Normal);
        Directory.Delete(root, recursive: true);
    }

    // The file controls' part of LateBoundControlMemberTests, whose harness has no files to list (#7909).
    [AvaloniaTheory]
    [InlineData("Drive1", "Style")]
    [InlineData("Drive1", "RightToLeft")]
    [InlineData("Dir1", "MultiSelect")]
    [InlineData("Dir1", "RightToLeft")]
    [InlineData("File1", "RightToLeft")]
    [InlineData("File1", "Columns")]
    public async Task A_name_off_the_controls_list_is_438_through_an_object(string control, string name)
    {
        var printed = await Run($"""
            Dim o As Object, v
            Set o = {control}
            On Error Resume Next
            v = o.{name}
            Debug.Print Err.Number
            Err.Clear
            o.{name} = 1
            Debug.Print Err.Number
            """, recordLoad: false);

        printed.TakeLast(2).Should().Equal(" 438 ", " 438 ");
    }

    // They hold a list, and still haven't got these three, though the type library names them for each (callbyname.md).
    [AvaloniaTheory]
    [InlineData("Drive1")]
    [InlineData("Dir1")]
    [InlineData("File1")]
    public async Task AddItem_RemoveItem_and_Clear_are_438_through_an_object(string control)
    {
        var printed = await Run($"""
            Dim o As Object
            Set o = {control}
            On Error Resume Next
            o.AddItem "x"
            Debug.Print Err.Number
            Err.Clear
            o.RemoveItem 0
            Debug.Print Err.Number
            Err.Clear
            o.Clear
            Debug.Print Err.Number
            """, recordLoad: false);

        printed.TakeLast(3).Should().Equal(" 438 ", " 438 ", " 438 ");
    }

    [AvaloniaTheory]
    [InlineData("Dir1.Path", "{start}")]
    [InlineData("Dir1.ListIndex & \"|\" & Dir1.ListCount", "-1|4")]
    [InlineData("Dir1.List(-1) & \"|\" & Dir1.List(-2) & \"|\" & Dir1.List(-3)", "{start}|{root}|{parent}")]
    [InlineData("Dir1.List(0) & \"|\" & Dir1.List(1) & \"|\" & Dir1.List(2) & \"|\" & Dir1.List(3)", "{alpha}|{beta}|{gamma}|{sysd}")]
    [InlineData("File1.Path & \"|\" & File1.Pattern & \"|\" & File1.ListIndex & \"|\" & File1.ListCount & \"|\" & File1.FileName", "{start}|*.*|-1|6|")]
    [InlineData("File1.List(0) & \"|\" & File1.List(1) & \"|\" & File1.List(2) & \"|\" & File1.List(3) & \"|\" & File1.List(4) & \"|\" & File1.List(5)",
        "A.TXT|b.txt|c.frm|d|Long Name File.txt|r.txt")]
    [InlineData("Dir1.List(-100) & \"|\" & Dir1.List(4) & \"|\" & File1.List(-1) & \"|\" & File1.List(6)", "|||")]
    [InlineData("Dir1 & \"|\" & File1", "{start}|")]
    [InlineData("TypeName(Dir1) & \"|\" & TypeName(File1) & \"|\" & TypeName(Drive1)", "DirListBox|FileListBox|DriveListBox")]
    public async Task Reads_during_Load_and_after_Show_match(string expression, string expected)
    {
        var wanted = Expand(expected);
        (await Run("Debug.Print " + expression, "Debug.Print Form1.ReadValue", extraCode: $"""
            Public Function ReadValue() As String
                ReadValue = {expression}
            End Function
            """)).Should().Equal(wanted, wanted);
    }

    [AvaloniaTheory]
    [InlineData("", "Dir1.Path = \"{other}\"", "Dir1.ListCount & \"|\" & Dir1.List(0)", "dir {other}|-1\n1|{x}")]
    [InlineData("Dir1.Path = \"{other}\"", "Dir1.Path = \"{other}\"", "Dir1.Path", "{other}")]
    [InlineData("Dir1.Path = \"{other}\"", "Dir1.Path = \"..\\\"", "Dir1.Path & \"|\" & CurDir", "dir {root}|-1\n{root}|{start}")]
    [InlineData("", "Dir1.Path = \"{missing}\"", "Err.Number & \"|\" & Dir1.Path", "76|{start}")]
    [InlineData("Dir1.Path = \"{other}\"", "Dir1.Path = \"{start}\": Dir1.ListIndex = 1", "Dir1.Path", "dir {start}|-1\ndir click 1\n{start}")]
    [InlineData("", "Dir1.ListIndex = -2", "Dir1.Path", "dir click -2\n{start}")]
    [InlineData("", "Dir1.ListIndex = 99", "Err.Number & \"|\" & Dir1.ListIndex", "381|-1")]
    [InlineData("", "Dir1.Path = \"{volume}\"", "Dir1.List(-1) & \"|\" & Dir1.List(-2)", "dir {volume}|-1\n{volume}|")]
    public async Task DirListBox_path_and_selection(string setup, string statement, string read, string expected) =>
        (await Assignment(setup, statement, read)).Should().Equal(Expand(expected).Split('\n'));

    // The oracle's "The chain at run time" records ~MSSETUP.T first among the root's subfolders.
    [AvaloniaFact]
    public async Task DirListBox_orders_the_measured_tilde_name_before_letters()
    {
        var folder = Directory.CreateDirectory(Path.Join(Start, "~MSSETUP.T")).FullName;
        (await Run("Debug.Print Dir1.List(0)")).Should().Equal(folder);
    }

    // Measured in VB6 SP6 on 2026-12-07 (the-order-a-dirlistbox-and-a-filelistbox-list-names-in.md): both lists take
    // Windows' word sort, which skips a hyphen and an apostrophe. Elsewhere the host's ICU orders some of these otherwise.
    [AvaloniaFact]
    public async Task Both_lists_order_the_measured_names_as_VB6_does()
    {
        RequireWindows();
        var folder = Path.Join(root, "sorted");
        string[] measured = ["!x", "#n", "_u", "~t", "10", "9", "a b", "a_b", "ab", "a-c", "Alpha", "beta", "-h", "q", "'q", "Zed"];
        for (var i = measured.Length - 1; i >= 0; i--)
        {
            Directory.CreateDirectory(Path.Join(folder, measured[i]));
            File.WriteAllText(Path.Join(folder, measured[i] + ".txt"), "");
        }
        var printed = await Run($"""
            Dir1.Path = "{folder}"
            File1.Path = "{folder}"
            Dim i As Integer
            For i = 0 To Dir1.ListCount - 1
                Debug.Print Dir1.List(i)
            Next
            For i = 0 To File1.ListCount - 1
                Debug.Print File1.List(i)
            Next
            """, recordLoad: false);
        printed.Should().Equal([.. measured.Select(name => Path.Join(folder, name)), .. measured.Select(name => name + ".txt")]);
    }

    [AvaloniaTheory]
    [InlineData("", "File1.Path = \"{other}\"", "File1.List(0) & \"|\" & File1.List(1)", "path {other}\no1.txt|o2.frm")]
    [InlineData("File1.Path = \"{other}\"", "File1.Path = \"{other}\"", "File1.Path", "{other}")]
    [InlineData("File1.Path = \"{other}\"", "File1.Path = \"{start}\"", "File1.Path", "path {start}\n{start}")]
    [InlineData("", "File1.Pattern = \"*.txt\"", "FileNames", "pattern *.txt\nA.TXT|b.txt|Long Name File.txt|r.txt")]
    [InlineData("File1.Pattern = \"*.txt\"", "File1.Pattern = \"*.txt\"", "File1.Pattern", "*.txt")]
    [InlineData("File1.Pattern = \"*.txt\"", "File1.Pattern = \"*.txt;*.frm\"", "FileNames", "pattern *.txt;*.frm\nA.TXT|b.txt|c.frm|Long Name File.txt|r.txt")]
    [InlineData("", "File1.FileName = \"*.frm\"", "File1.Pattern & \"|\" & File1.Path & \"|\" & File1.FileName", "pattern *.frm\n*.frm|{start}|")]
    [InlineData("", "File1.FileName = \"{other}\\*.txt\"", "File1.Path & \"|\" & File1.Pattern & \"|\" & File1.FileName", "path {other}\npattern *.txt\n{other}|*.txt|")]
    // #9119 also recorded DblClick, which #164's probe didn't handle.
    [InlineData("File1.FileName = \"{other}\\*.txt\"", "File1.FileName = \"o1.txt\"", "File1.Pattern & \"|\" & File1.ListIndex & \"|\" & File1.FileName", "pattern o1.txt\nfile double-click\no1.txt|0|o1.txt")]
    [InlineData("File1.FileName = \"{other}\\o1.txt\"", "File1.ListIndex = 0", "File1.FileName", "o1.txt")]
    [InlineData("File1.Path = \"{other}\"", "File1.Path = \"{missing}\"", "Err.Number & \"|\" & File1.Path", "76|{other}")]
    [InlineData("", "File1.ListIndex = 1", "File1.FileName", "file click 1\nb.txt")]
    [InlineData("File1.ListIndex = 1", "File1.ListIndex = -1", "File1.FileName", "file click -1\n")]
    [InlineData("", "File1.ListIndex = 99", "Err.Number & \"|\" & File1.ListIndex", "381|-1")]
    [InlineData("", "File1.Path = \"{volume}\"", "File1.Path", "path {volume}\n{volume}")]
    public async Task FileListBox_path_pattern_and_selection(string setup, string statement, string read, string expected) =>
        (await Assignment(setup, statement, read)).Should().Equal(Expand(expected).Split('\n'));

    // #8002, VB6 SP6 native and p-code, 2026-12-24. Each assignment starts with b.txt selected.
    [AvaloniaTheory]
    [InlineData("nofile.txt", 53)]
    [InlineData("a<b", 53)]
    [InlineData("a>b", 53)]
    [InlineData("a|b", 53)]
    [InlineData("a\"b", 53)]
    [InlineData(@"nofolder\a.txt", 76)]
    [InlineData("a/b", 380)]
    [InlineData("sub/s.txt", 380)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(@"{d}\sub", 0, "{sub}", null, "s.txt", -1, "path")]
    [InlineData("sub", 0, "{sub}", null, "s.txt", -1, "path")]
    [InlineData(@"sub\", 0, "{sub}", null, "s.txt", -1, "path")]
    [InlineData(".")]
    [InlineData("..", 0, "{root}", null, "parent.dat|parent.txt", -1, "path")]
    [InlineData("a.txt", 0, null, "a.txt", "a.txt", 0, "pattern")]
    [InlineData("A.TXT", 0, null, "A.TXT", "a.txt", 0, "pattern")]
    [InlineData("b.txt", 0, null, "b.txt", "b.txt", 0, "pattern")]
    [InlineData("*.txt", 0, null, "*.txt", "a.txt|b.txt", -1, "pattern")]
    [InlineData("?.txt", 0, null, "?.txt", "a.txt|b.txt", -1, "pattern")]
    [InlineData("*.zzz", 0, null, "*.zzz", "", -1, "pattern")]
    [InlineData(@"{d}\sub\s.txt", 0, "{sub}", "s.txt", "s.txt", 0, "path pattern")]
    [InlineData(@"sub\s.txt", 0, "{sub}", "s.txt", "s.txt", 0, "path pattern")]
    [InlineData(@"sub\*.txt", 0, "{sub}", "*.txt", "s.txt", -1, "path pattern")]
    [InlineData(@"sub\no.txt", 53)]
    [InlineData(@"nofolder\*.txt", 76)]
    [InlineData("*.txt;*.dat", 0, null, "*.txt;*.dat", "a.txt|b.txt|c.dat", -1, "pattern")]
    [InlineData("a.txt;b.txt", 0, null, "a.txt;b.txt", "a.txt|b.txt", -1, "pattern")]
    [InlineData(";", 380)]
    [InlineData(" a.txt", 53)]
    [InlineData("a.txt ", 0, null, "a.txt", "a.txt", 0, "pattern")]
    [InlineData("=5", 53)]
    [InlineData("=Null", 94)]
    [InlineData("=String$(300, \"a\")", 380)]
    public Task FileName_assignments_from_all_files(string value, int error = 0, string? path = null,
        string? pattern = null, string? names = null, int index = -1, string events = "") =>
        FileAssignment("FileName", value, false, error, path, pattern, names, index, events);

    [AvaloniaTheory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData(";", 380)]
    [InlineData("*.txt;", 380)]
    [InlineData(";*.txt", 0, ";*.txt", "a.txt|b.txt", "pattern")]
    [InlineData("a/b", 380)]
    [InlineData(@"a\b", 380)]
    [InlineData("a:b", 380)]
    [InlineData("a<b", 0, "a<b", "", "pattern")]
    [InlineData("a>b", 0, "a>b", "", "pattern")]
    [InlineData("a|b", 0, "a|b", "", "pattern")]
    [InlineData("a\"b", 0, "a\"b", "", "pattern")]
    [InlineData("*.txt;*.dat", 0, "*.txt;*.dat", "a.txt|b.txt|c.dat", "pattern")]
    [InlineData("*.txt; *.dat", 0, "*.txt; *.dat", "a.txt|b.txt", "pattern")]
    [InlineData(" *.txt", 0, " *.txt", "", "pattern")]
    [InlineData("*.txt ", 0, "*.txt", "a.txt|b.txt", "pattern")]
    [InlineData(@"sub\*.txt", 380)]
    [InlineData("sub", 0, "sub", "", "pattern")]
    [InlineData("..", 0, "..", "", "pattern")]
    [InlineData(".", 0, ".", "", "pattern")]
    [InlineData("=Null", 94)]
    public Task Pattern_assignments_from_all_files(string value, int error = 0, string? pattern = null,
        string? names = null, string events = "") =>
        FileAssignment("Pattern", value, false, error, pattern: pattern, names: names, events: events);

    [AvaloniaTheory]
    [InlineData(200, 0)]
    [InlineData(255, 0)]
    [InlineData(256, 0)]
    [InlineData(259, 0)]
    [InlineData(260, 380)]
    [InlineData(300, 380)]
    public Task Pattern_length(int length, int error)
    {
        var pattern = new string('a', length);
        return error == 0
            ? FileAssignment("Pattern", pattern, false, 0, pattern: pattern, names: "", events: "pattern")
            : FileAssignment("Pattern", pattern, false, error);
    }

    [AvaloniaTheory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("sub", 0, "{sub}", null, "s.txt", -1, "path")]
    [InlineData(@"{d}\sub", 0, "{sub}", null, "s.txt", -1, "path")]
    [InlineData(".")]
    [InlineData(@"sub\", 0, "{sub}", null, "s.txt", -1, "path")]
    [InlineData("..", 0, "{root}", null, "parent.txt", -1, "path")]
    [InlineData("{d}")]
    [InlineData("ro.txt", 0, null, "ro.txt", "ro.txt", 0, "pattern")]
    [InlineData("c.dat", 0, null, "c.dat", "c.dat", 0, "pattern")]
    [InlineData("a.txt;nofile.txt", 0, null, "a.txt;nofile.txt", "a.txt", -1, "pattern")]
    [InlineData("nofile.txt;zz.txt", 0, null, "nofile.txt;zz.txt", "", -1, "pattern")]
    [InlineData("*.txt;", 380)]
    [InlineData(@"sub\a.txt;b.txt", 0, "{sub}", "a.txt;b.txt", "", -1, "path pattern")]
    [InlineData("*.*", 0, null, "*.*", "a.txt|b.txt|c.dat|ro.txt", -1, "pattern")]
    [InlineData("*.txt")]
    [InlineData("*", 0, null, "*", "a.txt|b.txt|c.dat|ro.txt", -1, "pattern")]
    [InlineData(@"a.txt\", 0, null, "a.txt", "a.txt", 0, "pattern")]
    [InlineData(@".\a.txt", 0, null, "a.txt", "a.txt", 0, "pattern")]
    [InlineData(@"..\d\a.txt", 0, null, "a.txt", "a.txt", 0, "pattern")]
    [InlineData(" ")]
    [InlineData("=\"a.txt\" & Chr$(0) & \"z\"", 0, null, "a.txt", "a.txt", 0, "pattern")]
    [InlineData(@"\\localhost\{absentShare}\a.txt", 76)]
    [InlineData("=5", 53)]
    [InlineData("=Null", 94)]
    [InlineData("=String$(255, \"a\")", 380)]
    [InlineData("=String$(256, \"a\")", 380)]
    [InlineData("=String$(259, \"a\")", 380)]
    [InlineData("=String$(260, \"a\")", 380)]
    public Task FileName_assignments_from_txt_files(string value, int error = 0, string? path = null,
        string? pattern = null, string? names = null, int index = -1, string events = "") =>
        FileAssignment("FileName", value, true, error, path, pattern, names, index, events);

    [AvaloniaTheory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(";", 380)]
    [InlineData("*.txt")]
    [InlineData("*.TXT", 0, "*.TXT", "a.txt|b.txt|ro.txt", "pattern")]
    [InlineData("*.txt ")]
    [InlineData("*.*", 0, "*.*", "a.txt|b.txt|c.dat|ro.txt", "pattern")]
    [InlineData("*.*;", 380)]
    [InlineData("a*b;;c", 380)]
    [InlineData("*.dat;;*.txt", 380)]
    [InlineData(";;", 380)]
    [InlineData("; ", 380)]
    [InlineData("a.txt", 0, "a.txt", "a.txt", "pattern")]
    [InlineData("=5", 0, "5", "", "pattern")]
    [InlineData("*.d?t", 0, "*.d?t", "c.dat", "pattern")]
    [InlineData("=Null", 94)]
    public Task Pattern_assignments_from_txt_files(string value, int error = 0, string? pattern = null,
        string? names = null, string events = "") =>
        FileAssignment("Pattern", value, true, error, pattern: pattern, names: names, events: events);

    [AvaloniaTheory]
    [InlineData("{absentDrive}:b")]
    [InlineData(@"{absentDrive}:\a.txt")]
    public Task Windows_FileName_refuses_a_missing_drive(string value)
    {
        RequireWindows();
        var present = DriveInfo.GetDrives().Select(drive => char.ToUpperInvariant(drive.Name[0])).ToHashSet();
        var absent = Enumerable.Range('A', 26).Select(letter => (char)letter).First(letter => !present.Contains(letter));
        return FileAssignment("FileName", value.Replace("{absentDrive}", absent.ToString()), false, 68);
    }

    [AvaloniaTheory]
    [InlineData("{drive}:")]
    [InlineData("{drive}:a.txt", "a.txt", "a.txt", 0, "pattern")]
    [InlineData("h.txt", "h.txt", "", -1, "pattern")]
    public Task Windows_FileName_assignments_from_txt_files(string value, string? pattern = null,
        string? names = null, int index = -1, string events = "")
    {
        RequireWindows();
        return FileAssignment("FileName", value.Replace("{drive}", root[0].ToString()), true, 0,
            pattern: pattern, names: names, index: index, events: events, hidden: true);
    }

    [AvaloniaFact]
    public Task Windows_FileName_can_name_the_drive_root()
    {
        RequireWindows();
        var volume = Path.GetPathRoot(root)!;
        var names = new DirectoryInfo(volume).EnumerateFiles()
            .Where(file => file.Extension.Equals(".txt", StringComparison.OrdinalIgnoreCase)
                && (file.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0)
            .Select(file => file.Name).OrderBy(name => name, ListMembers.SortedOrder);
        return FileAssignment("FileName", @"\", true, 0, path: volume, names: string.Join("|", names), events: "path");
    }

    private async Task FileAssignment(string member, string value, bool filtered, int error, string? path = null,
        string? pattern = null, string? names = null, int index = -1, string events = "", bool hidden = false)
    {
        var directory = Path.Join(root, "d");
        var sub = Directory.CreateDirectory(Path.Join(directory, "sub")).FullName;
        foreach (var name in new[] { "a.txt", "b.txt", "c.dat" })
            File.WriteAllText(Path.Join(directory, name), "");
        File.WriteAllText(Path.Join(sub, "s.txt"), "");
        File.WriteAllText(Path.Join(root, "parent.dat"), "");
        File.WriteAllText(Path.Join(root, "parent.txt"), "");
        if (filtered)
        {
            var readOnly = Path.Join(directory, "ro.txt");
            File.WriteAllText(readOnly, "");
            File.SetAttributes(readOnly, File.GetAttributes(readOnly) | FileAttributes.ReadOnly);
        }
        if (hidden)
        {
            var hiddenFile = Path.Join(directory, "h.txt");
            File.WriteAllText(hiddenFile, "");
            File.SetAttributes(hiddenFile, File.GetAttributes(hiddenFile) | FileAttributes.Hidden);
        }

        string ExpandFilePath(string text) => text.Replace("{d}", directory).Replace("{sub}", sub)
            .Replace("{absentShare}", Path.GetFileName(root));
        value = ExpandFilePath(value);
        var expression = value.StartsWith('=') ? value[1..] : "\"" + value.Replace("\"", "\"\"") + "\"";
        var initialPattern = filtered ? "*.txt" : "*.*";
        var printed = await Run($"""
            File1.Path = "{directory}"
            File1.Pattern = "{initialPattern}"
            File1.ListIndex = 1
            Recording = True
            On Error Resume Next
            File1.{member} = {expression}
            Debug.Print Err.Number & "|" & File1.Path & "|" & File1.Pattern & "|" & File1.ListIndex & "|" & File1.ListCount & "|" & File1.FileName & "|" & FileNames
            """, recordLoad: false, beforeLoad: $"ChDir \"{root}\"");

        path = Expand(ExpandFilePath(path ?? "{d}"));
        pattern ??= initialPattern;
        if (names is null)
        {
            names = filtered ? "a.txt|b.txt|ro.txt" : "a.txt|b.txt|c.dat";
            index = 1;
        }
        var listed = names.Length == 0 ? [] : names.Split('|');
        var expected = new List<string>();
        foreach (var raised in events.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            expected.Add(raised == "path" ? $"path {path}" : $"pattern {pattern}");
        expected.Add($"{error}|{path}|{pattern}|{index}|{listed.Length}|{(index < 0 ? "" : listed[index])}|{names}");
        // #8002's probe didn't log a DblClick. ControlAssignmentEventTests has #9119's rows for it.
        printed.Where(line => !Equals(line, "file double-click")).Should().Equal(expected);
    }

    // What each handler finds, and what's left after them. VB6's answers, native code and p-code (SP6, 2026-12-24, #8002).
    [AvaloniaTheory]
    [InlineData("a.txt", "pattern a.txt|1|-1|; end a.txt|1|0|a.txt")]
    [InlineData("a.txt;b.txt", "pattern a.txt;b.txt|2|-1|; end a.txt;b.txt|2|-1|")]
    [InlineData("sub\\s.txt", "path s.txt|1|0|s.txt; pattern s.txt|1|0|s.txt; end s.txt|1|0|s.txt")]
    [InlineData("sub\\*.txt", "path *.txt|1|-1|; pattern *.txt|1|-1|; end *.txt|1|-1|")]
    [InlineData("sub", "path *.*|1|-1|; end *.*|1|-1|")]
    [InlineData("sub;alt", "path *.*|2|-1|; end *.*|2|-1|")]
    [InlineData("sub;alt\\z.txt", "path z.txt|1|-1|; pattern z.txt|1|-1|; end z.txt|1|-1|")]
    [InlineData("sub;zzz", "pattern sub;zzz|0|-1|; end sub;zzz|0|-1|")]
    public async Task A_FileName_is_in_place_before_the_handlers_run(string assigned, string expected)
    {
        RequireWindows();
        var folder = Path.Combine(root, "d");
        Directory.CreateDirectory(Path.Combine(folder, "sub"));
        foreach (var name in new[] { "a.txt", "b.txt", "c.dat", Path.Combine("sub", "s.txt") })
            File.WriteAllText(Path.Combine(folder, name), "");
        Directory.CreateDirectory(Path.Combine(folder, "sub;alt"));
        File.WriteAllText(Path.Combine(folder, "sub;alt", "z.txt"), "");
        File.WriteAllText(Path.Combine(folder, "sub;alt", "q.dat"), "");

        var printed = await Run($"""
            File1.Path = "{folder}"
            Recording = True
            File1.FileName = "{assigned}"
            See "end"
            Debug.Print Seen
            """, recordLoad: false, beforeLoad: $"ChDir \"{root}\"");

        printed[^1].Should().Be(expected + "; ");
    }

    [AvaloniaTheory]
    [InlineData("Dir", "dir {caseOther}|-1")]
    [InlineData("File", "path {caseOther}")]
    public async Task Windows_paths_keep_the_assigned_casing_and_drop_the_trailing_separator(string name, string notification)
    {
        RequireWindows();
        (await Assignment($"{name}1.Path = \"{{other}}\"", $"{name}1.Path = \"{{caseOther}}\\\"", $"{name}1.Path"))
            .Should().Equal(Expand(notification), Expand("{caseOther}"));
    }

    [AvaloniaFact]
    public async Task Windows_DirListBox_resolves_parent_against_its_own_cased_path()
    {
        RequireWindows();
        (await Assignment("Dir1.Path = \"{caseOther}\"", "Dir1.Path = \"..\"", "Dir1.Path & \"|\" & CurDir"))
            .Should().Equal(Expand("dir {caseRoot}|-1"), Expand("{caseRoot}|{start}"));
    }

    [AvaloniaFact]
    public async Task Windows_DirListBox_lists_System_but_omits_Hidden_folders()
    {
        RequireWindows();
        MakeSpecialEntries();
        (await Run("Debug.Print Dir1.ListCount & \"|\" & Dir1.List(3)")).Should().Equal(Expand("4|{sysd}"));
    }

    [AvaloniaTheory]
    [InlineData("", "Debug.Print FileNames", "A.TXT|b.txt|c.frm|d|Long Name File.txt|r.txt")]
    [InlineData("File1.Pattern = \"*.txt\"", "File1.Pattern = \"*.*\": File1.Hidden = True\nDebug.Print FileNames", "pattern *.*\nA.TXT|b.txt|c.frm|d|h.txt|Long Name File.txt|r.txt")]
    [InlineData("File1.Hidden = True", "File1.Hidden = False: File1.FileName = \"*.frm\"\nDebug.Print File1.Pattern & \"|\" & File1.Path & \"|\" & File1.FileName", "pattern *.frm\n*.frm|{start}|")]
    [InlineData("File1.Path = \"{other}\"", "File1.Path = \"{start}\": File1.System = True\nDebug.Print FileNames", "path {start}\nA.TXT|b.txt|c.frm|d|Long Name File.txt|r.txt|s.txt")]
    [InlineData("File1.System = True", "File1.System = False: File1.ReadOnly = False\nDebug.Print FileNames", "A.TXT|b.txt|c.frm|d|Long Name File.txt|r.txt")]
    public async Task Windows_FileListBox_attributes(string setup, string statements, string expected)
    {
        RequireWindows();
        MakeSpecialEntries();
        (await Run(Expand(setup + "\nRecording = True\n" + statements), recordLoad: false))
            .Should().Equal(Expand(expected).Split('\n'));
    }

    [AvaloniaFact]
    public async Task ReadOnly_False_leaves_the_read_only_file_listed_without_an_event()
    {
        var file = Path.Join(Start, "r.txt");
        File.SetAttributes(file, File.GetAttributes(file) | FileAttributes.ReadOnly);
        File.GetAttributes(file).Should().HaveFlag(FileAttributes.ReadOnly);
        (await Assignment("", "File1.ReadOnly = False", "FileNames"))
            .Should().Equal("A.TXT|b.txt|c.frm|d|Long Name File.txt|r.txt");
    }

    [AvaloniaFact]
    public async Task Off_Windows_the_drive_list_is_empty_and_setting_Drive_is_68()
    {
        if (OperatingSystem.IsWindows()) throw Xunit.Sdk.SkipException.ForSkip("Requires a host without drive letters");
        (await Assignment("", "Drive1.Drive = \"c:\"", "Err.Number & \"|\" & Drive1.Drive & \"|\" & Drive1.ListCount & \"|\" & Drive1.ListIndex"))
            .Should().Equal("68||0|-1");
    }

    [AvaloniaTheory]
    [InlineData("", "c:")]
    [InlineData("PROBELBL", "c: [PROBELBL]")]
    public async Task A_single_drive_reads_its_label_list_and_default_member_at_load_and_show(string label, string text)
    {
        const string read = """
            Drive1.Drive & "|" & Drive1.ListIndex & "|" & Drive1.ListCount & "|" & Drive1.List(0) & "|" & Drive1.List(1) & "|" & Drive1
            """;
        var expected = $"{text}|0|1|{text}||{text}";
        (await Run("Debug.Print " + read, "Debug.Print Form1.ReadDrive", extraCode: $"""
            Public Function ReadDrive() As String
                ReadDrive = {read}
            End Function
            """, drives: [new('C', root, label)])).Should().Equal(expected, expected);
    }

    [AvaloniaTheory]
    [InlineData("", "c:", "0|c:|0")]
    [InlineData("", "C:\\Windows", "0|c:|0")]
    [InlineData("", "q:", "68|c:|0")]
    [InlineData("PROBELBL", "c: [anything]", "0|c: [PROBELBL]|0")]
    [InlineData("PROBELBL", "C", "0|c: [PROBELBL]|0")]
    public async Task Assignments_with_one_drive_raise_no_event(string label, string target, string expected)
    {
        (await Assignment("", $"Drive1.Drive = \"{target}\"",
            "Err.Number & \"|\" & Drive1.Drive & \"|\" & Drive1.ListIndex", [new('C', root, label)]))
            .Should().Equal(expected);
    }

    [AvaloniaFact]
    public async Task A_labelled_drive_given_to_DirListBox_resolves_the_programs_current_folder()
    {
        // In the Windows probe the drive prefix changes case. The injected root has no synthetic drive prefix.
        var fromDrive = OperatingSystem.IsWindows() && Start.StartsWith("C:", StringComparison.Ordinal)
            ? "c" + Start[1..] : Start;
        var setup = fromDrive == Start ? "Dir1.Path = \"{other}\"" : "";
        (await Assignment(setup, "Dir1.Path = Drive1.Drive", "Dir1.Path & \"|\" & CurDir", [new('C', root, "PROBELBL")]))
            .Should().Equal($"dir {fromDrive}|-1", $"{fromDrive}|{Start}");
    }

    [AvaloniaTheory]
    [InlineData("", "", "Drive1.ListCount & \"|\" & Drive1.List(1)", "2|q:")]
    [InlineData("", "Drive1.Drive = \"q:\"", "Drive1.Drive & \"|\" & Drive1.ListIndex & \"|\" & CurDir & \"|\" & Dir1.Path", "drive q:\nq:|1|{start}|{start}")]
    [InlineData("Drive1.Drive = \"q:\"", "Drive1.Drive = \"q:\"", "Drive1.Drive", "q:")]
    [InlineData("Drive1.Drive = \"q:\"", "Drive1.ListIndex = 0", "Drive1.Drive & \"|\" & Drive1.ListIndex", "drive c:\nc:|0")]
    [InlineData("", "Drive1.ListIndex = 0", "Drive1.Drive", "c:")]
    [InlineData("", "Drive1.Drive = \"Q:\\x\"", "Drive1.Drive", "drive q:\nq:")]
    [InlineData("Drive1.Drive = \"q:\"", "Dir1.Path = Drive1.Drive", "Dir1.Path", "dir {other}|-1\n{other}")]
    [InlineData("Drive1.Drive = \"q:\"", "Drive1.ListIndex = -1", "Drive1.Drive & \"|\" & Drive1.ListIndex", "drive \n|-1")]
    [InlineData("Drive1.ListIndex = -1", "Drive1.ListIndex = 5", "Err.Number & \"|\" & Drive1.ListIndex", "381|-1")]
    public async Task Assignments_with_two_drives_raise_only_Change(string setup, string statement, string read, string expected) =>
        (await Assignment(setup, statement, read, [new('C', root), new('Q', Other)]))
            .Should().Equal(Expand(expected).Split('\n'));

    // Reasoned from #6424's program drive table. These drive roots are real folders on one volume.
    [AvaloniaFact]
    public async Task DriveListBox_starts_on_the_programs_current_drive()
    {
        (await Run("Debug.Print Drive1.Drive & \"|\" & Dir1.Path", drives: [new('C', root), new('Q', Other)],
            beforeLoad: Expand("""ChDir "{x}" """))).Should().Equal(Expand("c:|{start}"));
    }

    [AvaloniaFact]
    public async Task Assigning_Drive_to_DirListBox_uses_that_drives_remembered_folder()
    {
        (await Run("""
            Drive1.Drive = "q:"
            Dir1.Path = Drive1.Drive
            Debug.Print Dir1.Path
            """, recordLoad: false, drives: [new('C', root), new('Q', Other)],
            beforeLoad: Expand("""
                ChDir "{x}"
                ChDir "{start}"
                """))).Should().Equal(Expand("{x}"));
    }

    [AvaloniaFact]
    public async Task Windows_drive_list_includes_the_programs_drive()
    {
        RequireWindows();
        var volume = Path.GetPathRoot(Start)!;
        var label = new DriveInfo(volume).VolumeLabel;
        var prefix = $"{char.ToLowerInvariant(volume[0])}:";
        var expected = string.IsNullOrEmpty(label) ? prefix : $"{prefix} [{label}]";
        (await Run("Debug.Print Drive1.Drive & \"|\" & Drive1.List(Drive1.ListIndex)"))
            .Should().Equal($"{expected}|{expected}");
    }

    [AvaloniaTheory]
    [InlineData("Drive1.Width = 7: Drive1.Height = 7", "Err.Number & \"|\" & Drive1.Width & \"|\" & Drive1.Height", "383|270|315")]
    [InlineData("Dir1.Width = 7: Dir1.Height = 7", "Err.Number & \"|\" & Dir1.Width & \"|\" & Dir1.Height", "0|135|315")]
    [InlineData("File1.Width = 7: File1.Height = 7", "Err.Number & \"|\" & File1.Width & \"|\" & File1.Height", "0|105|90")]
    public async Task Sizes_use_the_measured_floors(string statement, string read, string expected) =>
        (await Assignment("", statement, read)).Should().Equal(expected);

    [AvaloniaTheory]
    [InlineData("File1.Archive = False", "Archive")]
    [InlineData("File1.Normal = False", "Normal")]
    [InlineData("Debug.Print File1.Selected(0)", "Selected")]
    [InlineData("File1.Selected(0) = True", "Selected")]
    [InlineData("File1.List(0) = \"changed\"", "List property")]
    [InlineData("File1.Path = \"..\"", "relative Path")]
    public async Task Unmeasured_file_filters_and_selection_name_the_issue(string statement, string member)
    {
        Func<Task> run = () => Run(statement);
        await run.Should().ThrowAsync<NotImplementedException>().WithMessage($"*{member}*#164*");
    }

    [AvaloniaFact]
    public async Task Nonzero_saved_MultiSelect_names_the_issue()
    {
        Func<Task> run = () => Run("", savedFileProperties: "MultiSelect = 1");
        await run.Should().ThrowAsync<NotImplementedException>().WithMessage("*MultiSelect*#164*");
    }

    [AvaloniaFact]
    public async Task Loading_an_additional_array_element_names_the_issue()
    {
        Func<Task> run = () => Run("Load File1(1)", fileArray: true);
        await run.Should().ThrowAsync<NotImplementedException>().WithMessage("*array element*#164*");
    }

    [AvaloniaFact]
    public async Task An_unsaved_project_without_ChDir_has_no_program_folder()
    {
        Func<Task> run = () => Run("Debug.Print Dir1.Path", changeDirectory: false);
        await run.Should().ThrowAsync<NotImplementedException>().WithMessage("*no current folder*#164*");
    }

    [AvaloniaTheory]
    [InlineData(1.0)]
    [InlineData(1.5)]
    public async Task Double_clicking_a_directory_changes_Path_and_runs_the_FileListBox_chain(double scaling)
    {
        var printed = await Run("", interact: window =>
        {
            window.SetRenderScaling(scaling);
            window.UpdateLayout();
            var dir = window.GetVisualDescendants().OfType<VBListBox>().Single(c => VBProps.GetName(c) == "Dir1");
            // The parent of start contains other and start, so select the parent first.
            var point = AtRow(window, dir, dir.Items.Count - 6);
            ClickAt(window, point);
            ClickAt(window, point);
        }, extraCode: """
            Private Sub Dir1_Change()
                Debug.Print "dir " & Dir1.Path & "|" & Dir1.ListIndex
                File1.Path = Dir1.Path
            End Sub
            Private Sub Dir1_DblClick()
                Debug.Print "unexpected DblClick"
            End Sub
            """, replaceDirChange: true);
        printed.Should().Equal("dir click -2", $"dir {root}|-1", $"path {root}");
    }

    [AvaloniaFact]
    public async Task Clicking_a_file_selects_it_and_the_second_press_raises_DblClick()
    {
        (await Run("", interact: window =>
        {
            var list = window.GetVisualDescendants().OfType<VBListBox>().Single(c => VBProps.GetName(c) == "File1");
            var point = AtRow(window, list, 1);
            ClickAt(window, point);
            ClickAt(window, point);
        })).Should().Equal("file click 1", "file double-click");
    }

    [AvaloniaFact]
    public async Task Choosing_a_drive_in_the_dropdown_runs_the_chain_without_Click()
    {
        (await Run("", interact: window =>
        {
            var drive = window.GetVisualDescendants().OfType<ComboBox>().Single(c => VBProps.GetName(c) == "Drive1");
            ClickAt(window, drive.TranslatePoint(new Point(drive.Bounds.Width - 5, drive.Bounds.Height / 2), window)!.Value);
            drive.IsDropDownOpen.Should().BeTrue();
            var item = drive.ContainerFromIndex(1)!;
            var top = TopLevel.GetTopLevel(item)!;
            ClickAt(top, item.TranslatePoint(new Point(item.Bounds.Width / 2, item.Bounds.Height / 2), top)!.Value);
        }, extraCode: """
            Private Sub Drive1_Click()
                Debug.Print "unexpected Click"
            End Sub
            Private Sub Drive1_DropDown()
                Debug.Print "unexpected DropDown"
            End Sub
            """, driveChange: "Dir1.Path = Drive1.Drive", drives: [new('C', root), new('Q', Other)]))
            .Should().Equal("drive q:", $"dir {Other}|-1");
    }

    private static Point AtRow(Window window, VBListBox list, int index)
    {
        list.ScrollIntoView(index);
        window.UpdateLayout();
        var row = list.ContainerFromIndex(index)!;
        return row.TranslatePoint(new Point(4, row.Bounds.Height / 2), window)!.Value;
    }

    private static void ClickAt(TopLevel window, Point point)
    {
        window.MouseDown(point, MouseButton.Left, RawInputModifiers.None);
        window.MouseUp(point, MouseButton.Left, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
    }

    private static void RequireWindows()
    {
        if (!OperatingSystem.IsWindows()) throw Xunit.Sdk.SkipException.ForSkip("Requires Windows casing or file attributes");
    }

    private void MakeSpecialEntries()
    {
        SetAttributes(Directory.CreateDirectory(Path.Join(Start, "hid")).FullName, FileAttributes.Hidden);
        SetAttributes(Path.Join(Start, "sysd"), FileAttributes.System);
        foreach (var (name, attribute) in new[] { ("h.txt", FileAttributes.Hidden), ("s.txt", FileAttributes.System), ("r.txt", FileAttributes.ReadOnly) })
        {
            var path = Path.Join(Start, name);
            File.WriteAllText(path, "");
            SetAttributes(path, attribute);
        }

        static void SetAttributes(string path, FileAttributes attribute) =>
            File.SetAttributes(path, File.GetAttributes(path) | attribute);
    }

    private string Expand(string text)
    {
        var volume = Path.GetPathRoot(root)!;
        string Cased(string path) => char.ToLowerInvariant(path[0]) + path[1..].ToUpperInvariant();
        return text.Replace("{start}", Start).Replace("{other}", Other).Replace("{root}", root)
            .Replace("{parent}", Path.GetDirectoryName(root)!)
            .Replace("{x}", Path.Join(Other, "x")).Replace("{alpha}", Path.Join(Start, "Alpha"))
            .Replace("{beta}", Path.Join(Start, "beta")).Replace("{gamma}", Path.Join(Start, "gamma dir"))
            .Replace("{sysd}", Path.Join(Start, "sysd")).Replace("{missing}", Path.Join(root, "absent"))
            .Replace("{volume}", volume).Replace("{caseOther}", Cased(Other)).Replace("{caseRoot}", Cased(root));
    }

    // Refresh, measured on VB6 SP6 on 2026-12-24, native and p-code (f1 to f7, d1, v1 and v2 in the-filesystem-controls-at-run-time.md).
    private const string LookAtFiles = """
        Private Sub Look()
            Debug.Print File1.ListCount & "|" & File1.ListIndex & "|" & File1.FileName & "|" & FileNames()
        End Sub
        Private Sub Touch(ByVal name As String)
            Open File1.Path & "\" & name For Output As #1
            Close #1
        End Sub
        Private Sub File1_Scroll()
            Debug.Print "scroll"
        End Sub
        """;

    [AvaloniaFact]
    public async Task Refresh_of_a_FileListBox_lists_what_the_folder_has_now_with_nothing_selected()
    {
        (await Run("""
            MkDir "f1"
            File1.Path = CurDir & "\f1"
            Touch "b.txt": Touch "d.txt": Touch "f.txt"
            Look
            File1.Refresh
            Look
            Touch "a.txt"
            Look
            File1.Refresh
            Look
            File1.ListIndex = 2
            Look
            File1.Refresh
            Look
            File1.ListIndex = 1
            Touch "c.txt"
            Kill File1.Path & "\b.txt"
            File1.Refresh
            Look
            File1.Pattern = "*.dat"
            Touch "z.dat"
            Look
            File1.Refresh
            Look
            """, extraCode: LookAtFiles, recordLoad: false)).Should().Equal("0|-1||", "3|-1||b.txt|d.txt|f.txt", "3|-1||b.txt|d.txt|f.txt",
            "4|-1||a.txt|b.txt|d.txt|f.txt", "4|2|d.txt|a.txt|b.txt|d.txt|f.txt", "4|-1||a.txt|b.txt|d.txt|f.txt",
            "4|-1||a.txt|c.txt|d.txt|f.txt", "0|-1||", "1|-1||z.dat");
    }

    [AvaloniaFact]
    public async Task Refresh_raises_no_event_of_its_own_and_reads_a_hidden_or_disabled_list_too()
    {
        (await Run("""
            File1.Path = CurDir & "\beta"
            Dir1.Path = CurDir & "\beta"
            Recording = True
            Touch "a.txt"
            File1.Refresh: Dir1.Refresh: Drive1.Refresh
            Look
            """, "Form1.AfterShow", LookAtFiles + "\r\n" + """
            Public Sub AfterShow()
                File1.Visible = False
                Touch "c.txt"
                File1.Refresh
                Look
                File1.Visible = True
                File1.Enabled = False
                Touch "e.txt"
                File1.Refresh
                Look
                Dim o As Object
                Set o = File1
                On Error Resume Next
                o.Refresh
                Debug.Print CStr(Err.Number)
                o.Refresh 1
                Debug.Print CStr(Err.Number)
                Debug.Print TypeName(CallByName(File1, "Refresh", vbMethod)) & TypeName(CallByName(Dir1, "Refresh", vbMethod)) & TypeName(CallByName(Drive1, "Refresh", vbMethod))
            End Sub
            """, recordLoad: false)).Should().Equal("1|-1||a.txt", "2|-1||a.txt|c.txt", "3|-1||a.txt|c.txt|e.txt", "0", "450",
            "EmptyEmptyEmpty");
    }

    // f3 and f7 set TopIndex, which these lists don't have yet (#7123). A person's scrolling gets there too.
    [AvaloniaFact]
    public async Task Refresh_keeps_the_row_number_at_the_top_and_goes_to_the_first_row_when_there_is_none()
    {
        var folder = Path.Join(Start, "beta");
        void Touch(string name) => File.WriteAllText(Path.Join(folder, name), "");
        for (var i = 0; i < 40; i++)
            Touch($"n{i:00}.txt");
        var seen = new List<string>();
        var printed = await Run($"""
            File1.Height = 1260
            File1.Path = "{folder}"
            """, extraCode: LookAtFiles, recordLoad: false, interact: window =>
            {
                var list = window.GetVisualDescendants().OfType<VBFileListBox>().Single();
                void Refresh()
                {
                    ControlRefresh.Refresh(list);
                    Dispatcher.UIThread.RunJobs();
                    seen.Add($"{list.ItemCount}|{list.TopIndex}");
                }
                list.SetTopIndexFromCode(20);
                Refresh();
                foreach (var name in new[] { "a1.txt", "a2.txt", "a3.txt" })
                    Touch(name);
                Refresh();
                for (var i = 5; i < 40; i++)
                    File.Delete(Path.Join(folder, $"n{i:00}.txt"));
                Refresh();
            });
        seen.Should().Equal("40|20", "43|20", "8|0");
        // The first scroll's own event, and none from a Refresh.
        printed.Should().Equal("scroll");
    }

    [AvaloniaFact]
    public async Task Refresh_of_a_folder_that_has_gone_empties_the_lists_without_an_error()
    {
        var gone = Path.Join(Start, "gone");
        (await Run("""
            MkDir "gone": MkDir "gone\kid"
            File1.Path = CurDir & "\gone"
            Dir1.Path = CurDir & "\gone"
            Touch "x.txt"
            File1.Refresh
            Look
            Debug.Print Dir1.ListCount
            Kill File1.Path & "\x.txt"
            RmDir "gone\kid": RmDir "gone"
            On Error Resume Next
            File1.Refresh
            Dir1.Refresh
            Debug.Print CStr(Err.Number)
            Look
            Debug.Print Dir1.ListCount & "|" & Dir1.ListIndex & "|" & Dir1.Path & "|" & File1.Path & "|" & Dir1.List(-1)
            """, extraCode: LookAtFiles, recordLoad: false)).Should().Equal("1|-1||x.txt", " 1 ", "0", "0|-1||", $"0|-1|{gone}|{gone}|{gone}");
    }

    [AvaloniaFact]
    public async Task Refresh_of_a_DirListBox_lists_the_folders_there_now_with_the_current_one_selected()
    {
        (await Run("""
            Dir1.Path = CurDir & "\beta"
            Recording = True
            MkDir "beta\s1": MkDir "beta\s3"
            Debug.Print Dir1.ListCount & "|" & Dir1.ListIndex
            Dir1.Refresh
            Debug.Print Dir1.ListCount & "|" & Dir1.ListIndex & "|" & Mid$(Dir1.List(1), Len(Dir1.Path) + 2)
            Dir1.ListIndex = 1
            Dir1.Refresh
            Debug.Print Dir1.ListCount & "|" & Dir1.ListIndex
            Dir1.ListIndex = 0
            RmDir "beta\s1"
            Dir1.Refresh
            Debug.Print Dir1.ListCount & "|" & Dir1.ListIndex & "|" & Mid$(Dir1.List(0), Len(Dir1.Path) + 2)
            Dir1.ListIndex = -2
            Dir1.Refresh
            Debug.Print Dir1.ListCount & "|" & Dir1.ListIndex
            """, recordLoad: false)).Should().Equal("0|-1", "2|-1|s3", "dir click 1", "2|-1", "dir click 0", "1|-1|s3", "dir click -2", "1|-1");
    }

    [AvaloniaTheory]
    [InlineData("c:")]
    [InlineData("b:")]
    public async Task Refresh_of_a_DriveListBox_keeps_the_chosen_drive_or_goes_to_the_programs_own(string current)
    {
        var drives = new List<FileSystemDrive> { new('C', Start), new('Q', root) };
        void Change(string line)
        {
            if (line == "b comes")
                drives.Insert(0, new('B', Other));
            else if (line == "q goes")
                drives.RemoveAt(2);
        }
        VBDebugConsole.Output += Change;
        try
        {
            // The program starts on c:. Its own drive changes to the one that has come, or doesn't.
            var printed = await Run(Expand($"""
                Recording = True
                Drive1.Refresh
                Debug.Print "b comes"
                Debug.Print Drive1.ListCount & "|" & Drive1.ListIndex
                Drive1.Refresh
                Debug.Print Drive1.ListCount & "|" & Drive1.ListIndex & "|" & Drive1.Drive
                Drive1.Drive = "q:"
                Drive1.Refresh
                Debug.Print Drive1.ListCount & "|" & Drive1.ListIndex & "|" & Drive1.Drive
                ChDrive "{current}"
                Debug.Print "q goes"
                Drive1.Refresh
                Debug.Print Drive1.ListCount & "|" & Drive1.Drive
                """), recordLoad: false, drives: drives);
            printed.Should().Equal("b comes", "2|0", "3|1|c:", "drive q:", "3|2|q:", "q goes", $"drive {current}", $"2|{current}");
        }
        finally
        {
            VBDebugConsole.Output -= Change;
        }
    }

    private Task<List<string>> Assignment(string setup, string statement, string read, IReadOnlyList<FileSystemDrive>? drives = null) =>
        Run(Expand($"""
            {setup}
            Recording = True
            {(read.Contains("Err.Number", StringComparison.Ordinal) ? "On Error Resume Next" : "")}
            {statement}
            Debug.Print {read}
            """), recordLoad: false, drives: drives);

    private async Task<List<string>> Run(string load, string afterShow = "", string extraCode = "",
        string savedFileProperties = "", bool recordLoad = true, Action<VBFormRuntime>? interact = null,
        bool replaceDirChange = false, string driveChange = "", IReadOnlyList<FileSystemDrive>? drives = null,
        bool changeDirectory = true, bool fileArray = false, string beforeLoad = "")
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P") { StartsAtSubMain = true };
        var fileEventArgs = fileArray ? "Index As Integer" : "";
        var source = $$"""
            VERSION 5.00
            Begin VB.Form Form1
               ClientWidth = 7800
               ClientHeight = 5400
               Begin VB.DriveListBox Drive1
                  Width = 2400
                  Height = 315
               End
               Begin VB.DirListBox Dir1
                  Top = 480
                  Width = 3600
                  Height = 3900
               End
               Begin VB.FileListBox File1
                  Left = 3900
                  Top = 480
                  Width = 3600
                  Height = 3900
                  {{savedFileProperties}}
                  {{(fileArray ? "Index = 0" : "")}}
               End
            End
            Attribute VB_Name = "Form1"
            Dim Recording As Boolean
            Dim Seen As String
            Private Sub See(raised As String)
                If Recording Then Seen = Seen & raised & " " & File1.Pattern & "|" & File1.ListCount & "|" & File1.ListIndex & "|" & File1.FileName & "; "
            End Sub
            Private Sub Form_Load()
                Recording = {{(recordLoad ? "True" : "False")}}
                {{load}}
            End Sub
            {{(replaceDirChange ? "" : """
            Private Sub Dir1_Change()
                If Recording Then Debug.Print "dir " & Dir1.Path & "|" & Dir1.ListIndex
            End Sub
            """)}}
            Private Sub Dir1_Click()
                If Recording Then Debug.Print "dir click " & Dir1.ListIndex
            End Sub
            Private Sub File1_Click({{fileEventArgs}})
                If Recording Then Debug.Print "file click " & File1.ListIndex
            End Sub
            Private Sub File1_DblClick({{fileEventArgs}})
                If Recording Then Debug.Print "file double-click"
            End Sub
            Private Sub File1_PathChange({{fileEventArgs}})
                If Recording Then Debug.Print "path " & File1.Path
                See "path"
            End Sub
            Private Sub File1_PatternChange({{fileEventArgs}})
                If Recording Then Debug.Print "pattern " & File1.Pattern
                See "pattern"
            End Sub
            Private Sub Drive1_Change()
                If Recording Then Debug.Print "drive " & Drive1.Drive
                {{driveChange}}
            End Sub
            Private Function FileNames() As String
                Dim i As Integer
                For i = 0 To File1.ListCount - 1
                    If i > 0 Then FileNames = FileNames & "|"
                    FileNames = FileNames & File1.List(i)
                Next
            End Function
            {{extraCode}}
            """;
        project.AddForm(new FormDeserializer().Deserialize(project, source.ReplaceLineEndings("\r\n"), new ErrorSink())!);
        var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
        module.UpdateCode($"""
            Sub Main()
                {(changeDirectory ? $"ChDir \"{Start}\"" : "")}
                {beforeLoad}
                Load Form1
                Form1.Show
                {afterShow}
                {(interact is null ? "Unload Form1" : "")}
            End Sub
            """.ReplaceLineEndings("\r\n"));
        project.AddModule(module);

        var printed = new List<string>();
        var faults = new List<Exception>();
        void OnFault(VBWindowContext context, Exception error) => faults.Add(error);
        using var cancel = new CancellationTokenSource();
        var owner = new Window();
        VBFormRuntime? window = null;
        var program = new VBProgram(project, new VBWindowContext(new StandaloneStandardLib(owner, "")), null,
            definition => window = (VBFormRuntime)VBLoader.OpenWindow(definition));
        if (drives is not null)
            program.Interpreter.BuiltIns.Files.ReadFileSystemDrives = () => [.. drives];
        VBDebugConsole.Output += printed.Add;
        VBWindowContext.Faulted += OnFault;
        VBWindowContext.CompileError += OnFault;
        VBWindowContext.RunTimeError += OnFault;
        try
        {
            var run = VBLoader.RunSubMain(program, cancel.Token);
            Dispatcher.UIThread.RunJobs();
            if (interact is not null && !run.IsCompleted)
            {
                window!.IsVisible.Should().BeTrue();
                interact(window);
                cancel.Cancel();
            }
            await run;
            if (faults.FirstOrDefault() is { } fault)
                throw fault;
            return printed;
        }
        finally
        {
            VBDebugConsole.Output -= printed.Add;
            VBWindowContext.Faulted -= OnFault;
            VBWindowContext.CompileError -= OnFault;
            VBWindowContext.RunTimeError -= OnFault;
            cancel.Cancel();
            owner.Close();
        }
    }

    private sealed class ErrorSink : IDeserializeErrorSink
    {
        public void LogError(string message) => throw new InvalidOperationException(message);
    }
}
