using System.IO;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using HexIDE.Desktop.Server;
using HexIDE.IDE;
using HexIDE.IO;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.IDE;

/// <summary>
/// A save puts a new file in the old one's place, and a new file takes its folder's rights. Where the old one has rights of its own,
/// the new one is made with those (#8753). The folder here is open to this computer's users.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsRightsOnSaveTests : IDisposable
{
    private const string OnlyOnWindows = "Windows' access lists";
    private const string Folders = "D:P(A;OICI;FA;;;ME)(A;OICI;0x1301bf;;;BU)";

    public static bool OnWindows => OperatingSystem.IsWindows();
    public static bool Elevated => OperatingSystem.IsWindows() && Environment.IsPrivilegedProcess;
    public static bool CanLink => OperatingSystem.IsWindows() && SymbolicLinks.RunTests;

    // Git Bash turns on the privileges to back up and restore for what it starts, if it runs elevated. Nothing is refused then.
    private const string NothingIsRefused = "This process may read and replace any file, as one that an elevated Git Bash started may";
    private static readonly Lazy<bool> Probe = new(() =>
    {
        if (!OperatingSystem.IsWindows())
            return false;
        var path = Path.GetTempFileName();
        try
        {
            var security = new FileSecurity();
            security.SetSecurityDescriptorSddlForm(Unreadable, AccessControlSections.Access);
            new FileInfo(path).SetAccessControl(security);
            Rights(path);
            return false;
        }
        catch (UnauthorizedAccessException) { return true; }
        finally { File.Delete(path); }
    });
    public static bool IsRefused => Probe.Value;

    // Its owner may write to it, and not see who else may.
    private const string Unreadable = "D:P(A;;0x10116;;;OW)";

    // Closed: to its folder, and open to nobody else, or to guests for reading. Mixed: the folder's, and one or two of its own.
    // MeReadOnly: closed to its own user for writing, though the folder lets that user replace it.
    private const string Closed = "D:P(A;;FA;;;ME)";
    private const string ClosedButForGuests = "D:P(A;;FA;;;ME)(A;;FR;;;BG)";
    private const string Mixed = "D:(A;;FR;;;BG)";
    private const string MixedWithDenied = "D:(D;;0x116;;;BG)";
    private const string MeReadOnly = "D:P(A;;FR;;;ME)(A;;FR;;;BG)";
    private const string MeDenied = "D:P(D;;0x2;;;ME)(A;;FA;;;ME)(A;;FR;;;BG)";
    private const string MixedMeDenied = "D:(D;;0x2;;;ME)";

    // These keep the user from so much as moving the file: what icacls /deny Users:W makes, and a list with nobody on it.
    private const string DeniedByIcacls = "D:(D;;0x100116;;;BU)";
    private const string ClosedToAll = "D:P";

    // An entry for whoever owns the file, who may then not change its rights either.
    private const string OwnerMayRead = "D:P(A;;FR;;;OW)(A;;FR;;;BG)";
    private const string MineButForTheOwner = "D:P(A;;FA;;;ME)(A;;FR;;;OW)(A;;FR;;;BG)";
    private const string OwnerMayOnlyLook = "D:P(A;;0x20000;;;OW)(A;;FA;;;SY)";

    private readonly string folder = Directory.CreateTempSubdirectory("hexide-rights-").FullName;
    private readonly string me = OperatingSystem.IsWindows() ? WindowsIdentity.GetCurrent().User!.Value : "";

    public WindowsRightsOnSaveTests()
    {
        if (OperatingSystem.IsWindows())
            SetFolder(folder, Folders);
    }

    public void Dispose()
    {
        if (OperatingSystem.IsWindows())
            foreach (var directory in Directory.GetDirectories(folder, "*", SearchOption.AllDirectories).Append(folder))
                SetFolder(directory, "D:P(A;OICI;FA;;;ME)");
        DirectoryCleanup.DeleteWhenReleased(folder);
    }

    private string Mine(string sddl) => sddl.Replace("ME)", me + ")");

    private void SetFolder(string path, string sddl)
    {
        var security = new DirectorySecurity();
        security.SetSecurityDescriptorSddlForm(Mine(sddl), AccessControlSections.Access);
        new DirectoryInfo(path).SetAccessControl(security);
    }

    private static string Sddl(string path) =>
        new FileInfo(path).GetAccessControl(AccessControlSections.Access).GetSecurityDescriptorSddlForm(AccessControlSections.Access);

    private sealed record Entry(string Who, bool Allowed, int What, bool Inherited);
    private sealed record Listed(bool Closed, Entry[] Entries);

    private static Listed Rights(string path)
    {
        var security = new FileInfo(path).GetAccessControl(AccessControlSections.Access);
        return new(security.AreAccessRulesProtected, [.. security.GetAccessRules(true, true, typeof(SecurityIdentifier))
            .Cast<FileSystemAccessRule>().Select(rule => new Entry(rule.IdentityReference.Value, rule.AccessControlType == AccessControlType.Allow,
                (int)rule.FileSystemRights, rule.IsInherited))]);
    }

    private string Make(string name, string? sddl, string text = "old")
    {
        var path = Path.Join(folder, name);
        File.WriteAllText(path, text);
        if (sddl is not null)
            SetFile(path, sddl);
        return path;
    }

    private void SetFile(string path, string sddl)
    {
        var security = new FileSecurity();
        security.SetSecurityDescriptorSddlForm(Mine(sddl), AccessControlSections.Access);
        new FileInfo(path).SetAccessControl(security);
    }

    private Listed RightsOfAnyNewFile() => Rights(Make(Guid.NewGuid().ToString("N"), null));

    private string[] LeftBehind() => Directory.GetFiles(folder, "*.tmp");

    private bool IsMe(Entry entry) => entry.Who == me || entry.Who == "S-1-3-4";

    // For everybody but this user, who owns the new file: nothing is allowed that the old file didn't allow, and all it denied is denied.
    private void ShouldBeNoMoreOpenThan(Listed now, Listed old)
    {
        foreach (var allowed in now.Entries.Where(entry => entry.Allowed && !IsMe(entry)))
            (allowed.What & ~old.Entries.Where(entry => entry.Allowed && entry.Who == allowed.Who).Aggregate(0, (all, entry) => all | entry.What))
                .Should().Be(0, $"{allowed.Who} had no more than that");
        if (now.Entries.Any(entry => !IsMe(entry)))
            old.Entries.Where(entry => !entry.Allowed && !IsMe(entry)).Select(entry => (entry.Who, entry.What))
                .Except(now.Entries.Where(entry => !entry.Allowed).Select(entry => (entry.Who, entry.What))).Should().BeEmpty();
    }

    [Theory(Skip = OnlyOnWindows, SkipUnless = nameof(OnWindows))]
    [InlineData(Closed, false)]
    [InlineData(ClosedButForGuests, false)]
    [InlineData(Mixed, false)]
    [InlineData(MixedWithDenied, false)]
    [InlineData(MeReadOnly, false)]
    [InlineData(MeDenied, false)]
    [InlineData(MixedMeDenied, false)]
    [InlineData(DeniedByIcacls, false)]
    [InlineData(ClosedToAll, false)]
    [InlineData(OwnerMayRead, false)]
    [InlineData(OwnerMayOnlyLook, false)]
    [InlineData(MineButForTheOwner, false)]
    [InlineData(Closed, true)]
    [InlineData(ClosedButForGuests, true)]
    [InlineData(Mixed, true)]
    [InlineData(MixedWithDenied, true)]
    [InlineData(MeReadOnly, true)]
    [InlineData(MeDenied, true)]
    [InlineData(MixedMeDenied, true)]
    [InlineData(DeniedByIcacls, true)]
    [InlineData(ClosedToAll, true)]
    [InlineData(OwnerMayRead, true)]
    [InlineData(OwnerMayOnlyLook, true)]
    [InlineData(MineButForTheOwner, true)]
    public void A_file_with_rights_of_its_own_keeps_them_and_is_never_more_open(string sddl, bool marked)
    {
        var path = Make("Main.bas", sddl);
        var old = Rights(path);
        old.Should().NotBeEquivalentTo(RightsOfAnyNewFile(), "it has some of its own");
        old.Entries.Any(entry => entry.Inherited).Should().Be(!old.Closed);
        List<Listed> moments = [];
        var ownUserMayWrite = false;

        AtomicFileWriter.Write(path, stream =>
        {
            var temporary = LeftBehind().Should().ContainSingle().Subject;
            moments.Add(Rights(temporary));
            stream.Write("longer"u8);
            stream.Flush();
            moments.Add(Rights(temporary));
        }, null, !marked ? null : temporary =>
        {
            moments.Add(Rights(temporary));
            using (File.OpenWrite(temporary))
                ownUserMayWrite = true;
        });

        moments.Should().HaveCount(marked ? 3 : 2);
        moments[0].Should().BeEquivalentTo(old with { Entries = [.. old.Entries.Where(entry => entry.Who != "S-1-3-4")] },
            options => options.WithStrictOrdering(), "it has them before anything is written");
        foreach (var moment in moments)
            ShouldBeNoMoreOpenThan(moment, old);
        ownUserMayWrite.Should().Be(marked);

        var now = Rights(path);
        ShouldBeNoMoreOpenThan(now, old);
        now.Entries.Select(entry => entry with { Inherited = false }).Should()
            .Equal(old.Entries.Select(entry => entry with { Inherited = false }));
        // Only one that had to be opened to its user for a moment is closed to its folder afterwards.
        if (sddl is MixedMeDenied && marked || sddl is DeniedByIcacls && (marked || IsRefused))
            now.Closed.Should().BeTrue();
        else
            now.Should().BeEquivalentTo(old, options => options.WithStrictOrdering());
        LeftBehind().Should().BeEmpty();

        for (var again = 0; again < 2; again++)
        {
            AtomicFileWriter.WriteAllBytes(path, "longer"u8.ToArray(), marked ? _ => { } : null);
            Rights(path).Should().BeEquivalentTo(now, options => options.WithStrictOrdering(), "a later save changes them no more");
        }
        // The file doesn't always let itself be read, and its folder says how long it is.
        new DirectoryInfo(folder).GetFiles("Main.bas").Should().ContainSingle().Which.Length.Should().Be("longer".Length);
    }

    // Down to how Windows notes that its rights come from the folder.
    [Theory(Skip = OnlyOnWindows, SkipUnless = nameof(OnWindows))]
    [InlineData(false)]
    [InlineData(true)]
    public void A_file_with_none_of_its_own_is_made_as_any_other(bool marked)
    {
        var path = Make("Main.bas", null);
        string? made = null;

        AtomicFileWriter.Write(path, stream =>
        {
            LeftBehind().Should().Equal(made = ((FileStream)stream).Name);   // one made with given rights has no name to tell
            stream.Write("new"u8);
        }, null, marked ? temporary => temporary.Should().Be(made) : null);

        made.Should().NotBeNull();
        Sddl(path).Should().Be(Sddl(Make("Plain.bas", null)));
        File.ReadAllText(path).Should().Be("new");
    }

    [Fact(Skip = OnlyOnWindows, SkipUnless = nameof(OnWindows))]
    public void A_new_file_takes_its_folders_rights()
    {
        var path = Path.Join(folder, "New.bas");

        AtomicFileWriter.WriteAllText(path, "new");

        Sddl(path).Should().Be(Sddl(Make("Plain.bas", null)));
    }

    // It has the rights of the folder it came from until something sets them anew, and Windows marks them as inherited.
    [Fact(Skip = OnlyOnWindows, SkipUnless = nameof(OnWindows))]
    public void A_file_moved_here_from_another_folder_takes_this_ones_rights()
    {
        var other = Directory.CreateDirectory(Path.Join(folder, "closed")).FullName;
        SetFolder(other, "D:P(A;OICI;FA;;;ME)");
        File.WriteAllText(Path.Join(other, "Main.bas"), "old");
        var path = Path.Join(folder, "Main.bas");
        File.Move(Path.Join(other, "Main.bas"), path);
        Rights(path).Entries.Should().ContainSingle().Which.Should().Match<Entry>(entry => entry.Who == me && entry.Inherited);

        AtomicFileWriter.WriteAllText(path, "new");

        Rights(path).Should().BeEquivalentTo(RightsOfAnyNewFile());
    }

    [Fact(Skip = OnlyOnWindows, SkipUnless = nameof(OnWindows))]
    public void A_later_change_of_the_folders_rights_reaches_it()
    {
        var path = Make("Main.bas", Mixed);
        AtomicFileWriter.WriteAllText(path, "new");

        SetFolder(folder, Folders + "(A;OICI;FR;;;PU)");

        var powerUsers = new SecurityIdentifier(WellKnownSidType.BuiltinPowerUsersSid, null).Value;
        Rights(path).Entries.Should().ContainSingle(entry => entry.Who == powerUsers && entry.Inherited);
        Rights(path).Entries.Should().ContainSingle(entry => !entry.Inherited);
    }

    [Fact(Skip = OnlyOnWindows, SkipUnless = nameof(OnWindows))]
    public void A_file_with_a_long_path_keeps_its_rights()
    {
        var deep = Directory.CreateDirectory(Path.Join(folder, new string('a', 120), new string('b', 120))).FullName;
        var path = Path.Join(deep, "Main.bas");
        path.Length.Should().BeGreaterThan(260);
        File.WriteAllText(path, "old");
        SetFile(path, Closed);
        var old = Rights(path);

        AtomicFileWriter.WriteAllBytes(path, "new"u8.ToArray(), _ => { });

        File.ReadAllText(path).Should().Be("new");
        Rights(path).Should().BeEquivalentTo(old, options => options.WithStrictOrdering());
    }

    // The new one belongs to this user, as every file HexIDE has saved does. The old owner keeps what the list gives them.
    [Fact(Skip = "Only an administrator may give a file to somebody else", SkipUnless = nameof(Elevated))]
    public void One_that_belongs_to_somebody_else_keeps_its_rights()
    {
        var path = Make("Main.bas", null);
        using (var icacls = System.Diagnostics.Process.Start(
                   new System.Diagnostics.ProcessStartInfo("icacls", [path, "/setowner", "*S-1-5-18"]) { RedirectStandardOutput = true })!)
        {
            icacls.StandardOutput.ReadToEnd();
            icacls.WaitForExit();
        }
        SetFile(path, "D:P(A;;FA;;;SY)(A;;0x1301bf;;;ME)");
        OwnerOf(path).Should().Be("S-1-5-18");
        var old = Rights(path);

        AtomicFileWriter.WriteAllBytes(path, "new"u8.ToArray(), _ => { });

        Rights(path).Should().BeEquivalentTo(old, options => options.WithStrictOrdering());
        OwnerOf(path).Should().NotBe("S-1-5-18");
        File.ReadAllText(path).Should().Be("new");

        static string OwnerOf(string path) =>
            new FileInfo(path).GetAccessControl(AccessControlSections.Owner).GetOwner(typeof(SecurityIdentifier))!.Value;
    }

    [Fact(Skip = NothingIsRefused, SkipUnless = nameof(IsRefused))]
    public void One_that_doesnt_say_what_its_rights_are_is_saved_as_any_other()
    {
        var path = Make("Main.bas", Unreadable);
        var read = () => Rights(path);
        read.Should().Throw<UnauthorizedAccessException>();

        AtomicFileWriter.WriteAllText(path, "new");

        File.ReadAllText(path).Should().Be("new");
        Rights(path).Should().BeEquivalentTo(RightsOfAnyNewFile());
    }

    [Fact(Skip = OnlyOnWindows, SkipUnless = nameof(OnWindows))]
    public void Rights_that_cant_be_given_are_no_reason_to_fail()
    {
        var path = Path.Join(folder, "New.bas");

        using (var stream = FilePermissions.CreateNew(path, new(null, [1, 2, 3]), out var given))
        {
            given.Should().BeNull();
            stream.Write("new"u8);
        }

        File.ReadAllText(path).Should().Be("new");
        Rights(path).Should().BeEquivalentTo(RightsOfAnyNewFile());
    }

    // As a FAT drive says it.
    [Fact(Skip = OnlyOnWindows, SkipUnless = nameof(OnWindows))]
    public void Where_there_is_no_list_the_file_is_made_as_any_other()
    {
        var none = new RawSecurityDescriptor(ControlFlags.SelfRelative, null, null, null, null);
        var bytes = new byte[none.BinaryLength];
        none.GetBinaryForm(bytes, 0);

        using (FilePermissions.CreateNew(Path.Join(folder, "New.bas"), new(null, bytes), out var given))
            given.Should().BeNull();

        Sddl(Path.Join(folder, "New.bas")).Should().Be(Sddl(Make("Plain.bas", null)));
    }

    public static bool HasAdministratorsShare =>
        Elevated && Directory.Exists(@"\\localhost\" + Path.GetTempPath()[0] + "$");

    [Theory(Skip = "Needs this computer's own shares, which only an administrator may use", SkipUnless = nameof(HasAdministratorsShare))]
    [InlineData(null)]
    [InlineData(Closed)]
    [InlineData(Mixed)]
    [InlineData(MeReadOnly)]
    public void A_file_on_a_share_keeps_its_rights(string? sddl)
    {
        var path = Make("Main.bas", sddl);
        var old = Rights(path);
        var shared = @"\\localhost\" + path[0] + "$" + path[2..];

        AtomicFileWriter.WriteAllBytes(shared, "new"u8.ToArray(), _ => { });

        File.ReadAllText(path).Should().Be("new");
        Rights(path).Should().BeEquivalentTo(old, options => options.WithStrictOrdering());
        LeftBehind().Should().BeEmpty();
    }

    [Fact(Skip = OnlyOnWindows, SkipUnless = nameof(OnWindows))]
    public void A_temporary_file_that_is_there_already_isnt_touched()
    {
        var path = Make("Main.bas.tmp", null);

        var create = () => FilePermissions.CreateNew(path, FilePermissions.Of(Make("Main.bas", Closed)));

        create.Should().Throw<IOException>();
        File.ReadAllText(path).Should().Be("old");
    }

    [Theory(Skip = OnlyOnWindows, SkipUnless = nameof(OnWindows))]
    [InlineData(null)]
    [InlineData(Closed)]
    [InlineData(Mixed)]
    public void One_that_another_program_holds_stays_as_it_is(string? sddl)
    {
        var path = Make("Main.bas", sddl);
        var old = Sddl(path);
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var save = () => AtomicFileWriter.WriteAllBytes(path, "new"u8.ToArray(), _ => { });

            save.Should().Throw<Exception>().Which.Should().Match(e => e is IOException || e is UnauthorizedAccessException);
        }

        File.ReadAllText(path).Should().Be("old");
        Sddl(path).Should().Be(old);
        LeftBehind().Should().BeEmpty();
    }

    // As a virus scanner does with a new file. Its user has every right to it, so it isn't made another one.
    // The refusal is about the file to be replaced. If the other program lets go right after it, the save mustn't have closed the new one.
    [Theory(Skip = OnlyOnWindows, SkipUnless = nameof(OnWindows))]
    [InlineData(Mixed)]
    [InlineData(MixedWithDenied)]
    [InlineData(ClosedButForGuests)]
    public void A_move_refused_for_the_other_files_sake_leaves_the_new_ones_rights_alone(string sddl)
    {
        var old = Make("old.bas", sddl);
        var permissions = FilePermissions.Of(old);
        var made = Path.Combine(folder, "new.tmp");
        FilePermissions.CreateNew(made, permissions, out var given).Dispose();
        var before = Sddl(made);

        using (new FileStream(old, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            FluentActions.Invoking(() => FilePermissions.Move(made, old, given)).Should().Throw<UnauthorizedAccessException>();
        Sddl(made).Should().Be(before);

        FilePermissions.Move(made, old, given);
        Rights(old).Closed.Should().Be(sddl == ClosedButForGuests);
    }

    [Fact(Skip = OnlyOnWindows, SkipUnless = nameof(OnWindows))]
    public void A_new_file_that_another_program_holds_for_a_moment_stays_open_to_its_folder()
    {
        var path = Make("Main.bas", Mixed);
        FilePermissions.CreateNew(path + ".tmp", FilePermissions.Of(path), out var given).Dispose();
        var made = Rights(path + ".tmp");

        using (new FileStream(path + ".tmp", FileMode.Open, FileAccess.Read, FileShare.Read))
            FilePermissions.Change(path + ".tmp", given, temporary => Rights(temporary).Should().BeEquivalentTo(made));

        Rights(path + ".tmp").Should().BeEquivalentTo(Rights(path), options => options.WithStrictOrdering());
        File.Delete(path + ".tmp");
    }

    [Theory(Skip = OnlyOnWindows, SkipUnless = nameof(OnWindows))]
    [InlineData(null)]
    [InlineData(Closed)]
    public void A_read_only_file_is_refused(string? sddl)
    {
        var path = Make("Main.bas", sddl);
        var old = Rights(path);
        File.SetAttributes(path, FileAttributes.ReadOnly);

        var save = () => AtomicFileWriter.WriteAllText(path, "new");

        save.Should().Throw<UnauthorizedAccessException>();
        File.ReadAllText(path).Should().Be("old");
        Rights(path).Should().BeEquivalentTo(old);
        LeftBehind().Should().BeEmpty();
        File.SetAttributes(path, FileAttributes.Normal);
    }

    // It may be replaced there all the same, and .NET takes a file that shows nothing of itself for a missing one.
    [Theory(Skip = NothingIsRefused, SkipUnless = nameof(IsRefused))]
    [InlineData(false)]
    [InlineData(true)]
    public void A_folder_that_shows_nothing_doesnt_stop_a_save(bool marked)
    {
        var path = Make("Main.bas", ClosedToAll);
        SetFolder(folder, "D:P(A;;0x100062;;;ME)(A;OICIIO;FA;;;ME)");
        File.Exists(path).Should().BeFalse();

        AtomicFileWriter.WriteAllBytes(path, "longer"u8.ToArray(), marked ? _ => { } : null);

        SetFolder(folder, Folders);
        new DirectoryInfo(folder).GetFiles().Should().ContainSingle().Which.Length.Should().Be("longer".Length);
        Rights(path).Entries.Should().BeEmpty();
        Rights(path).Closed.Should().BeTrue();
    }

    // This user may write to the file and not delete it, and the folder doesn't let them either, so it can't be replaced. The temporary
    // file has the same rights.
    [Fact(Skip = NothingIsRefused, SkipUnless = nameof(IsRefused))]
    public void A_save_that_is_refused_leaves_no_temporary_file()
    {
        var path = Make("Main.bas", "D:P(A;;0x1201bf;;;ME)");
        SetFolder(folder, "D:P(A;;0x1201bf;;;ME)(A;OIIO;0x1301bf;;;ME)");

        var save = () => AtomicFileWriter.WriteAllText(path, "new");

        save.Should().Throw<UnauthorizedAccessException>();
        File.ReadAllText(path).Should().Be("old");
        LeftBehind().Should().BeEmpty();
    }

    // The copies are made before the save is refused, so they'd pile up in the folder.
    [Fact(Skip = NothingIsRefused, SkipUnless = nameof(IsRefused))]
    public void Old_recovery_copies_go_also_where_their_rights_keep_the_user_from_deleting_them()
    {
        var path = Make("Main.bas", "D:P(A;;0x1201bf;;;ME)");
        SetFolder(folder, "D:P(A;;0x1201bf;;;ME)(A;OIIO;0x1301bf;;;ME)");

        for (var i = 0; i < 8; i++)
        {
            var save = () => AtomicFileWriter.WriteRecoverableText(path, "new" + i);
            save.Should().Throw<UnauthorizedAccessException>();
        }

        SetFile(path, Closed);
        AtomicFileWriter.WriteRecoverableText(path, "new");
        Directory.GetFiles(folder, "*.recovery").Should().HaveCount(5);
    }

    [Theory(Skip = OnlyOnWindows, SkipUnless = nameof(OnWindows))]
    [InlineData(null)]
    [InlineData(Closed)]
    [InlineData(MeReadOnly)]
    public void A_downloaded_file_keeps_its_mark_and_its_rights(string? sddl)
    {
        var path = Make("Main.bas", null);
        DownloadMark.Write(path, DownloadMark.Fallback).Should().BeTrue();
        if (sddl is not null)
            SetFile(path, sddl);
        var (old, mark) = (Rights(path), DownloadMark.Read(path)!);

        AtomicFileWriter.WriteAllBytes(path, "new"u8.ToArray(), temporary => DownloadMark.Write(temporary, mark).Should().BeTrue());

        DownloadMark.IsDownloaded(path).Should().BeTrue();
        Rights(path).Should().BeEquivalentTo(old, options => options.WithStrictOrdering());
    }

    // Whether the mark goes with it is for the save to say, so no other part of the old file may come along.
    [Fact(Skip = OnlyOnWindows, SkipUnless = nameof(OnWindows))]
    public void The_rights_alone_come_along()
    {
        var path = Make("Main.bas", null);
        DownloadMark.Write(path, DownloadMark.Fallback).Should().BeTrue();
        SetFile(path, Closed);

        AtomicFileWriter.WriteAllText(path, "new");

        DownloadMark.IsDownloaded(path).Should().BeFalse();
    }

    [Theory(Skip = OnlyOnWindows, SkipUnless = nameof(OnWindows))]
    [InlineData(null)]
    [InlineData(ClosedButForGuests)]
    [InlineData(Mixed)]
    public void A_recovery_copy_has_the_rights_of_the_file_it_copies(string? sddl)
    {
        var path = Make("state.json", sddl);
        var old = Rights(path);

        AtomicFileWriter.WriteRecoverableText(path, "new");

        var copy = Directory.GetFiles(folder, "*.recovery").Should().ContainSingle().Subject;
        File.ReadAllText(copy).Should().Be("old");
        Rights(copy).Should().BeEquivalentTo(old, options => options.WithStrictOrdering());
        Rights(path).Should().BeEquivalentTo(old, options => options.WithStrictOrdering());
    }

    [Vb6Format]
    [Fact(Skip = OnlyOnWindows, SkipUnless = nameof(OnWindows))]
    public void So_has_the_copy_that_an_automated_edit_keeps()
    {
        var project = StandInForms.CreateProjectWithForm("Project1");
        project.AbsolutePath = Path.Join(folder, "Project1.vbp");
        var path = project.Forms[0].AbsolutePath = Make("Form1.frm", ClosedButForGuests);

        ProjectWriteSafety.Prepare(DocumentIdentity.For(project.Forms[0]), out _).Should().BeNull();

        var copy = Directory.GetFiles(folder, "Form1.frm.hexide-recovery-*").Should().ContainSingle().Subject;
        Rights(copy).Should().BeEquivalentTo(Rights(path), options => options.WithStrictOrdering());
    }

    [Fact(Skip = OnlyOnWindows, SkipUnless = nameof(OnWindows))]
    public void A_copy_over_a_file_keeps_that_files_rights()
    {
        var (source, path) = (Make("Runner.exe", Mixed, "runner"), Make("Made.exe", Closed));
        var old = Rights(path);

        AtomicFileWriter.Copy(source, path);

        File.ReadAllText(path).Should().Be("runner");
        Rights(path).Should().BeEquivalentTo(old, options => options.WithStrictOrdering());
    }

    // A save writes the file in the link's place.
    [Fact(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanLink))]
    public void A_file_in_the_place_of_a_link_has_the_rights_of_what_it_led_to()
    {
        var target = Make("Target.bas", Closed);
        var path = Path.Join(folder, "Main.bas");
        File.CreateSymbolicLink(path, target);

        AtomicFileWriter.WriteAllText(path, "new");

        new FileInfo(path).LinkTarget.Should().BeNull();
        Rights(path).Should().BeEquivalentTo(Rights(target), options => options.WithStrictOrdering());
        File.ReadAllText(target).Should().Be("old");
    }

    // Reading what a link leads to would contact that computer, and Windows offers it the user's sign-in.
    [Fact(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanLink))]
    public void A_link_to_another_computer_isnt_followed()
    {
        var path = Path.Join(folder, "Main.bas");
        File.CreateSymbolicLink(path, @"\\192.0.2.1\share\Main.bas");
        var clock = System.Diagnostics.Stopwatch.StartNew();

        var rights = FilePermissions.Of(path);

        clock.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(2));
        rights.Rights.Should().NotBeNull("the link has rights of its own");
        File.Delete(path);
    }
}
