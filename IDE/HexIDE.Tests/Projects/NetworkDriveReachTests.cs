using HexIDE.IO;
using HexIDE.Runtime.Serialization;
using HexIDE.Tests.Infrastructure;
using HexIDE.TypeLibrary;

namespace HexIDE.Tests.Projects;

/// <summary>
/// A drive mapped to another computer, such as Z: to <c>\\host\share</c>, isn't local, though it has a drive root's shape
/// (#6001). Asking anything on it reaches that host with the signed-in account's credentials. A stand-in says which letters
/// are network drives, and every attribute the walk reads is recorded, so nothing here reaches a network, and a read on a
/// network drive shows in the record. The drive a project was opened from is the exception, as the share it was opened
/// from is.
/// </summary>
public sealed class NetworkDriveReachTests : IDisposable
{
    private readonly Func<string, DriveType> _driveTypeOf = LocalPath.DriveTypeOf;
    private readonly Func<string, FileAttributes> _attributesOf = LocalPath.Attributes;
    private readonly List<string> _asked = [];
    private readonly HashSet<char> _network = [];
    private readonly string _dir;

    public NetworkDriveReachTests()
    {
        _dir = ResolvedTemp.CreateDirectory("hexide-6001-");
        // A letter other than the temp folder's. Nothing on this machine need have it mapped: the stand-in types it, and a
        // read on it is recorded and answered as a missing folder.
        Other = char.ToUpperInvariant(_dir[0]) == 'Q' ? 'R' : 'Q';
        LocalPath.DriveTypeOf = root => _network.Contains(char.ToUpperInvariant(root[0])) ? DriveType.Network : _driveTypeOf(root);
        LocalPath.Attributes = path =>
        {
            _asked.Add(path);
            return OnOther(path) ? throw new DirectoryNotFoundException(path) : _attributesOf(path);
        };
    }

    public void Dispose()
    {
        LocalPath.DriveTypeOf = _driveTypeOf;
        LocalPath.Attributes = _attributesOf;
        Directory.Delete(_dir, true);
    }

    public static bool OnWindows => OperatingSystem.IsWindows();

    public static bool OnWindowsWithLinks => OperatingSystem.IsWindows() && SymbolicLinks.RunTests;

    private char Other { get; }

    private string OtherRoot => Other + @":\";

    private bool OnOther(string path) => path.Length > 0 && char.ToUpperInvariant(path[0]) == Other;

    private string ProjectPath => Path.Combine(_dir, "P.vbp");

    private Task<ProjectLoader.Result> Load(string text, Sink sink) =>
        new ProjectLoader().LoadTextAsync(ProjectPath, $"Type=Exe\r\n{text}Name=\"P\"\r\n", new(1252), sink);

    [WindowsOnlyFact]
    public void A_path_on_a_network_drive_is_not_local_and_nothing_on_it_is_asked()
    {
        _network.Add(Other);
        var path = OtherRoot + @"Shared\Util.bas";

        LocalPath.IsLocal(path).Should().BeFalse();
        LocalPath.Follow(path, null).Should().Be((path, false));
        TypeLibReader.IsLocalPath(OtherRoot + @"Libraries\Remote.tlb").Should().BeFalse("a type library's path is judged the same way");
        _asked.Should().BeEmpty();
    }

    // Only a drive Windows reports as Network, or can't type, leaves this computer. A letter nothing is mapped to stays local:
    // asking a path on it fails at once, which was measured for a letter remembered in the profile but not reconnected.
    [Theory(Skip = "A drive letter is Windows'.", SkipUnless = nameof(OnWindows))]
    [InlineData(DriveType.Fixed, true)]
    [InlineData(DriveType.Removable, true)]
    [InlineData(DriveType.CDRom, true)]
    [InlineData(DriveType.Ram, true)]
    [InlineData(DriveType.NoRootDirectory, true)]
    [InlineData(DriveType.Network, false)]
    [InlineData(DriveType.Unknown, false)]
    public void Only_a_drive_windows_reports_as_network_or_cannot_type_leaves_this_computer(DriveType type, bool local)
    {
        LocalPath.DriveTypeOf = _ => type;

        LocalPath.IsLocal(OtherRoot + @"Shared\Util.bas").Should().Be(local);
        _asked.Should().HaveCount(local ? 1 : 0, local ? "a local drive's path is walked" : "nothing on that drive is asked");
    }

    [WindowsOnlyFact]
    public void A_drive_whose_type_cannot_be_read_is_not_local()
    {
        LocalPath.DriveTypeOf = _ => throw new IOException("The drive table couldn't be read.");

        LocalPath.IsLocal(OtherRoot + "Util.bas").Should().BeFalse();
        _asked.Should().BeEmpty();
    }

    [WindowsOnlyFact]
    public void The_network_drive_a_folder_is_on_is_its_share()
    {
        _network.Add(Other);

        LocalPath.ShareOf(OtherRoot + @"Projects\P").Should().Be(OtherRoot);
        LocalPath.ShareOf(char.ToLowerInvariant(Other) + @":/Projects/P").Should().Be(OtherRoot);
        LocalPath.ShareOf(_dir).Should().BeNull("a folder on a local drive is on no share");
        LocalPath.ShareOf(@"\\192.0.2.1\hexide\P").Should().Be(@"\\192.0.2.1\hexide");
        _asked.Should().BeEmpty();
    }

    // The case #6001 was filed for: a downloaded project whose folder holds a link to a mapped drive. The open refuses the
    // member, and the save counts it as outside the folder, and neither asks anything on that drive.
    [Fact(Skip = SymbolicLinks.SkipReason + ", on Windows", SkipUnless = nameof(OnWindowsWithLinks))]
    public async Task A_link_in_a_projects_folder_to_a_network_drive_is_refused_at_open_and_is_outside_at_save()
    {
        _network.Add(Other);
        var target = OtherRoot + @"Shared\Util.bas";
        var link = Path.Combine(_dir, "Util.bas");
        File.CreateSymbolicLink(link, target);
        var sink = new Sink();

        var project = (await Load("Module=Util; Util.bas\r\n", sink)).Project;

        sink.Keys.Should().Equal("Str.ProjectLoad.MemberRefused");
        project.Modules.Should().BeEmpty();
        ProjectPathReach.MayOpen("Util.bas", link, _dir).Should().BeFalse();
        ConfinedPath.Landing(_dir, link).Should().Be(target, "a save through the link would write on that drive");
        ConfinedPath.LeavesLocal(_dir, link).Should().BeTrue();
        _asked.Where(OnOther).Should().BeEmpty();
    }

    // The same for a folder link on the way, which the walk meets before the file.
    [Fact(Skip = SymbolicLinks.SkipReason + ", on Windows", SkipUnless = nameof(OnWindowsWithLinks))]
    public async Task A_folder_link_to_a_network_drive_is_refused_at_open()
    {
        _network.Add(Other);
        Directory.CreateSymbolicLink(Path.Combine(_dir, "Shared"), OtherRoot + "Shared");
        var sink = new Sink();

        var project = (await Load(@"Module=Util; Shared\Util.bas" + "\r\n", sink)).Project;

        sink.Keys.Should().Equal("Str.ProjectLoad.MemberRefused");
        project.Modules.Should().BeEmpty();
        _asked.Where(OnOther).Should().BeEmpty();
    }

    // A project opened from a network drive still opens its members there, and saves them in its folder, as one opened from a
    // share does. The temp folder's own drive stands in for that drive. Another network drive is still refused.
    [WindowsOnlyFact]
    public async Task A_project_opened_from_a_network_drive_opens_and_saves_its_members_there()
    {
        var own = char.ToUpperInvariant(_dir[0]);
        _network.Add(own);
        _network.Add(Other);
        var member = Path.Combine(_dir, "Util.bas");
        File.WriteAllText(member, "Attribute VB_Name = \"Util\"\r\n");
        var sink = new Sink();

        var project = (await Load("Module=Util; Util.bas\r\n", sink)).Project;

        sink.Keys.Should().BeEmpty();
        project.Modules.Should().ContainSingle();
        LocalPath.ShareOf(_dir).Should().Be(own + @":\");
        ProjectPathReach.MayOpen("Util.bas", member, _dir).Should().BeTrue();
        ConfinedPath.Landing(_dir, member).Should().BeNull("a member saved in the project's own folder stays inside it");
        ProjectPathReach.MayOpen(OtherRoot + @"Shared\Util.bas", OtherRoot + @"Shared\Util.bas", _dir)
            .Should().BeFalse("another network drive is still another computer");
        _asked.Where(OnOther).Should().BeEmpty();
    }

    private sealed class Sink : IDeserializeErrorSink
    {
        public readonly List<string> Keys = [];
        public void LogError(string error) { }
        public void LogError(string key, string fallback, params object[] arguments) => Keys.Add(key);
    }
}
