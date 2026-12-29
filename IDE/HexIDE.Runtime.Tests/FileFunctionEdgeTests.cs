using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// The file functions where a program can't do much about it: a folder it may not list, a path with a NUL in it, a file of 2 GB and more. Each is VB6's answer, and one that On Error can catch
/// (docs/vb6-fidelity-oracle/filesystem.md, "At the edges").
/// </summary>
public sealed class FileFunctionEdgeTests : BaseVBTestFixture, IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("hexide-file-edges-").FullName;

    private async Task<string[]> Answers(params string[] lines)
    {
        await Run($"""
            Dim r As Variant, n As String
            On Error Resume Next
            n = Chr$(0)
            ChDir "{folder}"
            {string.Join("\n", lines)}
            """);
        return [.. debug.Select(line => line.Value!.ToString()!)];
    }

    private static string Says(string expression) => $"Err.Clear: r = \"\": r = {expression}: Debug.Print IIf(Err.Number = 0, CStr(r), \"E\" & Err.Number)";

    private static string Does(string statement) => $"Err.Clear: {statement}: Debug.Print \"E\" & Err.Number";

    // A path in a String * 260 that an API filled, or in a record's field.
    [Theory]
    [InlineData("\"a.txt\" & n & \"xyz\"")]
    [InlineData("\"a.txt\" & n")]
    [InlineData("\"a.txt\" & n & n & \"z\"")]
    [InlineData("\"a.txt\" & String$(200, 0)")]
    public async Task A_path_ends_at_a_NUL(string path)
    {
        File.WriteAllText(Path.Join(folder, "a.txt"), "x\r\n");

        (await Answers(Says($"Dir$({path})"), Says($"FileLen({path})"), Says($"FileDateTime({path}) > 0"), Says($"GetAttr({path}) >= 0"), Does($"SetAttr {path}, 32"),
            Does($"Open {path} For Input As #3"), "Close #3", Does($"Open {path} & \".new\" For Append As #3"), "Close #3", Does($"FileCopy {path}, \"b.txt\""), Does($"FileCopy \"b.txt\", {path}"),
            Does($"Name {path} As \"c.txt\""), Does($"Name \"c.txt\" As {path}"), Does($"MkDir {path} & \"d\""), Does("ChDir CurDir$ & n & \"zz\""), Does("RmDir \"nod\" & n & \"zz\""), Does($"Kill {path}"),
            Says("Dir$(\"*\")"), Says("Dir$")))
            .Should().Equal("a.txt", "3", "True", "True", "E0", "E0", "E0", "E0", "E0", "E0", "E0", "E75", "E0", "E76", "E0", "b.txt", "");
    }

    [Fact]
    public async Task A_path_that_begins_with_a_NUL_is_empty()
    {
        File.WriteAllText(Path.Join(folder, "a.txt"), "x\r\n");
        const string path = "n & \"a.txt\"";

        (await Answers(Says($"Dir$({path})"), Says($"FileLen({path})"), Says($"FileDateTime({path})"), Says($"GetAttr({path})"), Does($"SetAttr {path}, 32"), Does($"Open {path} For Input As #3"),
            Does($"Open {path} For Output As #3"), Does($"FileCopy {path}, \"b.txt\""), Does($"FileCopy \"a.txt\", {path}"), Does($"Name {path} As \"c.txt\""), Does($"MkDir {path}"), Does($"RmDir {path}"), Does($"Kill {path}"),
            Says("Dir$(\"*\")"), Says("Dir$")))
            .Should().Equal("a.txt", "E53", "E53", "E53", "E53", "E75", "E75", "E75", "E75", "E75", "E76", "E76", "E53", "a.txt", "");
    }

    [Theory]
    [InlineData("FileCopy \"\", \"b.txt\"", "E75")]
    [InlineData("Name \"\" As \"b.txt\"", "E75")]
    [InlineData("FileCopy \"a.txt\", \"\"", "E75")]
    [InlineData("Name \"a.txt\" As \"\"", "E58")]
    [InlineData("FileCopy \"\", \"\"", "E75")]
    [InlineData("Name \"\" As \"\"", "E75")]
    [InlineData("FileCopy \"no\", \"\"", "E53")]
    [InlineData("Name \"no\" As \"\"", "E53")]
    [InlineData("FileCopy \"\", \"nodir\\b.txt\"", "E75")]
    [InlineData("FileCopy \"no\", \"nodir\\b.txt\"", "E53")]
    public async Task An_empty_name_is_told_first(string statement, string expected)
    {
        File.WriteAllText(Path.Join(folder, "a.txt"), "x");
        (await Answers(Does(statement))).Should().Equal(expected);
    }

    // One file by two names: opened to be written, it would be empty before the first of it is read.
    [Theory]
    [InlineData("hard.txt")]
    [InlineData("A.TXT")]
    public Task A_file_copied_onto_another_name_of_itself_is_70_and_stays_whole(string name) => CopiedOntoItself(name);

    [Theory(Skip = "Windows lets this user make no symbolic link.", SkipUnless = nameof(CanMakeSymbolicLinks))]
    [InlineData("soft.txt")]
    [InlineData("folder/a.txt")]
    public Task A_file_copied_onto_a_symbolic_link_to_itself_is_70_and_stays_whole(string name) => CopiedOntoItself(name);

    public static bool CanMakeSymbolicLinks { get; } = TryASymbolicLink();

    private static bool TryASymbolicLink()
    {
        var folder = Directory.CreateTempSubdirectory("hexide-link-").FullName;
        try
        {
            File.CreateSymbolicLink(Path.Join(folder, "link"), Path.Join(folder, "file"));
            return true;
        }
        catch (Exception e) when (OperatingSystem.IsWindows() && e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private async Task CopiedOntoItself(string name)
    {
        var whole = string.Concat(Enumerable.Repeat("whole text ", 1000));
        var file = Path.Join(folder, "a.txt");
        File.WriteAllText(file, whole);
        if (name == "hard.txt")
            File.CreateHardLink(Path.Join(folder, name), file);
        else if (name == "soft.txt")
            File.CreateSymbolicLink(Path.Join(folder, name), file);
        else if (name != "A.TXT")
            Directory.CreateSymbolicLink(Path.Join(folder, "folder"), folder);
        // Linux tells A.TXT from a.txt, so there it's a copy like any other.
        var other = File.Exists(Path.Join(folder, name));

        (await Answers(Does($"FileCopy \"a.txt\", \"{name.Replace('/', '\\')}\""), other ? Does($"FileCopy \"{name.Replace('/', '\\')}\", \"a.txt\"") : "Debug.Print \"E70\"\n"))
            .Should().Equal(other ? "E70" : "E0", "E70");
        File.ReadAllText(file).Should().Be(whole);
    }

    // Whatever the other lets others do with it.
    [Theory]
    [InlineData("b.txt", FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, "E70")]
    [InlineData("b.txt", FileAccess.Write, FileShare.ReadWrite, "E70")]
    [InlineData("a.txt", FileAccess.Read, FileShare.Read, "E0")]
    [InlineData("a.txt", FileAccess.Read, FileShare.None, "E70")]
    public async Task What_another_program_has_open_can_be_read_and_not_written_over(string held, FileAccess access, FileShare share, string expected)
    {
        File.WriteAllText(Path.Join(folder, "a.txt"), "source");
        File.WriteAllText(Path.Join(folder, "b.txt"), "a longer target");
        using (new FileStream(Path.Join(folder, held), FileMode.Open, access, share))
            (await Answers(Does("FileCopy \"a.txt\", \"b.txt\""))).Should().Equal(expected);

        File.ReadAllText(Path.Join(folder, "a.txt")).Should().Be("source");
        File.ReadAllText(Path.Join(folder, "b.txt")).Should().Be(expected == "E0" ? "source" : "a longer target");
    }

    [Fact]
    public async Task A_copy_onto_a_link_to_another_file_goes_into_that_file()
    {
        File.WriteAllText(Path.Join(folder, "a.txt"), "source");
        File.WriteAllText(Path.Join(folder, "b.txt"), "a longer target");
        File.CreateHardLink(Path.Join(folder, "link.txt"), Path.Join(folder, "b.txt"));

        (await Answers(Does("FileCopy \"a.txt\", \"link.txt\""))).Should().Equal("E0");

        File.ReadAllText(Path.Join(folder, "b.txt")).Should().Be("source");
    }

    [Fact]
    public async Task A_file_is_no_folder_to_look_in()
    {
        File.WriteAllText(Path.Join(folder, "a.txt"), "x");
        (await Answers(Says("Dir$(\"a.txt\\x\")"), Says("Dir$(\"nodir\\x\")"))).Should().Equal("E52", "");
    }

    // Such as C:\System Volume Information, which any program that walks a disk comes past.
    [Fact]
    public async Task A_folder_that_may_not_be_listed_is_52()
    {
        var closed = Directory.CreateDirectory(Path.Join(folder, "closed")).FullName;
        File.WriteAllText(Path.Join(closed, "a.txt"), "x");
        using var _ = Close(closed);
        // Such as root, or an administrator whose backup right is on, as Git Bash hands it to what it starts.
        if (CanList(closed))
            return;

        (await Answers(Says("Dir$(\"closed\\*\")"), Says("Dir$(\"closed\\\", 55)"), Says("Dir$(\"closed\\a.txt\")"), Says("Dir$"), Says("Dir$(\"closed\", 16)"), Does("Kill \"closed\\*\""), Does("Kill \"closed\\a.txt\""),
            Says("Dir$(\"*\")")))
            .Should().Equal("E52", "E52", "E52", "", "closed", "E53", "E53", "");
    }

    private static bool CanList(string path)
    {
        try
        {
            Directory.GetFileSystemEntries(path);
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static Opener Close(string path)
    {
        if (OperatingSystem.IsWindows())
            Deny(path, add: true);
        else
            File.SetUnixFileMode(path, UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return new(path);
    }

    [SupportedOSPlatform("windows")]
    private static void Deny(string path, bool add)
    {
        var (info, rule) = (new DirectoryInfo(path), new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.WorldSid, null), FileSystemRights.ListDirectory, AccessControlType.Deny));
        var rights = info.GetAccessControl();
        if (add)
            rights.AddAccessRule(rule);
        else
            rights.RemoveAccessRule(rule);
        info.SetAccessControl(rights);
    }

    private sealed class Opener(string path) : IDisposable
    {
        public void Dispose()
        {
            if (OperatingSystem.IsWindows())
                Deny(path, add: false);
            else
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    // A Long has 32 bits. LOF gives up past them, and FileLen doesn't.
    [Theory]
    [InlineData(2147483647, "2147483647", "2147483647")]
    [InlineData(2147483648, "-2147483648", "-2147483648")]
    [InlineData(3000000000, "-1294967296", "-1294967296")]
    [InlineData(4294967301, "5", "E52")]
    public async Task A_big_files_length_is_its_low_32_bits(long length, string fileLen, string lof)
    {
        await using (var file = File.Create(Path.Join(folder, "big.bin")))
        {
            // Without this the disk would have to have the room.
            if (OperatingSystem.IsWindows())
                await Process.Start(new ProcessStartInfo("fsutil", ["sparse", "setflag", file.Name]) { CreateNoWindow = true, RedirectStandardOutput = true })!.WaitForExitAsync(TestContext.Current.CancellationToken);
            file.SetLength(length);
        }

        (await Answers(Says("FileLen(\"big.bin\")"), Does("Open \"big.bin\" For Binary Access Read As #3"), Says("LOF(3)"), "Close #3", Says("Dir$(\"big.bin\")")))
            .Should().Equal(fileLen, "E0", lof, "big.bin");
    }

    [Fact]
    public async Task A_copy_has_every_byte_and_is_an_archive_of_the_same_time()
    {
        var bytes = new byte[300_000];
        new Random(1).NextBytes(bytes);
        var from = Path.Join(folder, "a.bin");
        File.WriteAllBytes(from, bytes);
        File.WriteAllBytes(Path.Join(folder, "b.bin"), new byte[400_000]);
        File.SetLastWriteTimeUtc(from, new DateTime(2001, 2, 3, 4, 5, 6, DateTimeKind.Utc));

        (await Answers(Does("FileCopy \"a.bin\", \"b.bin\""))).Should().Equal("E0");

        File.ReadAllBytes(Path.Join(folder, "b.bin")).Should().Equal(bytes);
        File.GetLastWriteTimeUtc(Path.Join(folder, "b.bin")).Should().Be(File.GetLastWriteTimeUtc(from));
    }

    // "If Dir(f) <> "" Then" is how a VB6 program asks for a file. In a folder of many every name was read for that, each time.
    [WindowsOnlyFact]
    [SupportedOSPlatform("windows")]
    public void Windows_is_asked_for_one_name_and_not_for_all()
    {
        File.WriteAllText(Path.Join(folder, "Read Me.txt"), "");
        File.SetAttributes(Path.Join(folder, "Read Me.txt"), FileAttributes.Hidden);
        var closed = Directory.CreateDirectory(Path.Join(folder, "closed")).FullName;
        File.WriteAllText(Path.Join(closed, "a.txt"), "");

        WindowsFileEntry.Find(Path.Join(folder, "READ me.TXT")).Should().Be(("Read Me.txt", FileAttributes.Hidden));
        WindowsFileEntry.Find(closed)!.Value.Should().Be(("closed", FileAttributes.Directory));
        WindowsFileEntry.Find(Path.Join(folder, "none.txt")).Should().BeNull();
        WindowsFileEntry.Find(Path.Join(folder, "none", "none.txt")).Should().BeNull();
        using (Close(closed))
            if (!CanList(closed))
                FluentActions.Invoking(() => WindowsFileEntry.Find(Path.Join(closed, "a.txt"))).Should().Throw<IOException>();
        File.SetAttributes(Path.Join(folder, "Read Me.txt"), FileAttributes.Normal);
    }

    // Windows takes < and > and " for wildcards of its own, and VB6 hands them on.
    [Theory]
    [InlineData("a<")]
    [InlineData("a.>>>")]
    [InlineData("a\"\"txt")]
    public async Task Signs_that_no_name_has_find_nothing_and_delete_nothing(string name)
    {
        File.WriteAllText(Path.Join(folder, "a.txt"), "x");

        (await Answers(Says($"Dir$(\"{name}\")"), Does($"Kill \"{name}\""), Says("Dir$(\"*\")"))).Should().Equal("", "E53", "a.txt");
    }

    public void Dispose() => Directory.Delete(folder, recursive: true);
}
