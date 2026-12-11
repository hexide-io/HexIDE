using System.IO;
using HexIDE.IO;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// The loader refuses a member that a link leads to a drive mapped to another computer, such as Z: to <c>\\host\share</c>
/// (#6001), and still opens a project's members on the network drive it was opened from. A stand-in says which letters are
/// network drives, and every attribute the walk reads is recorded, so nothing here reaches a network, and a read on a
/// network drive shows in the record.
/// </summary>
[Collection<LocalPathSeamCollection>]
public sealed class NetworkDriveLoadTests : IDisposable
{
    private readonly Func<string, DriveType> _driveTypeOf = LocalPath.DriveTypeOf;
    private readonly Func<string, FileAttributes> _attributesOf = LocalPath.Attributes;
    private readonly List<string> _asked = [];
    private readonly HashSet<char> _network = [];
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "hexide-6001-" + Guid.NewGuid().ToString("N"));

    public NetworkDriveLoadTests()
    {
        Directory.CreateDirectory(_dir);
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
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    public static bool OnWindows => OperatingSystem.IsWindows();

    private char Other { get; }

    private string OtherRoot => Other + @":\";

    private bool OnOther(string path) => path.Length > 0 && char.ToUpperInvariant(path[0]) == Other;

    private Task<ProjectLoader.Result> Load(string text, Sink sink) =>
        new ProjectLoader().LoadTextAsync(Path.Combine(_dir, "P.vbp"), $"Type=Exe\r\n{text}Name=\"P\"\r\n", new(1252), sink);

    // The case #6001 was filed for: a downloaded project whose folder holds a link to a mapped drive.
    [Fact(Skip = "A drive letter and a link to one are Windows'.", SkipUnless = nameof(OnWindows))]
    public async Task A_file_link_to_a_network_drive_is_refused_and_nothing_on_that_drive_is_asked()
    {
        _network.Add(Other);
        File.CreateSymbolicLink(Path.Combine(_dir, "Util.bas"), OtherRoot + @"Shared\Util.bas");
        var sink = new Sink();

        var project = (await Load("Module=Util; Util.bas\r\n", sink)).Project;

        sink.Keys.Should().Equal("Str.ProjectLoad.MemberRefused");
        project.Modules.Should().BeEmpty();
        _asked.Where(OnOther).Should().BeEmpty();
    }

    // The same for a folder link on the way, which the walk meets before the file.
    [Fact(Skip = "A drive letter and a link to one are Windows'.", SkipUnless = nameof(OnWindows))]
    public async Task A_folder_link_to_a_network_drive_is_refused_and_nothing_on_that_drive_is_asked()
    {
        _network.Add(Other);
        Directory.CreateSymbolicLink(Path.Combine(_dir, "Shared"), OtherRoot + "Shared");
        var sink = new Sink();

        var project = (await Load(@"Module=Util; Shared\Util.bas" + "\r\n", sink)).Project;

        sink.Keys.Should().Equal("Str.ProjectLoad.MemberRefused");
        project.Modules.Should().BeEmpty();
        _asked.Where(OnOther).Should().BeEmpty();
    }

    // A project opened from a network drive still opens its members there, as one opened from a share does. The temp
    // folder's own drive stands in for that drive.
    [Fact(Skip = "A drive letter is Windows'.", SkipUnless = nameof(OnWindows))]
    public async Task A_project_opened_from_a_network_drive_opens_its_members_there()
    {
        _network.Add(char.ToUpperInvariant(_dir[0]));
        File.WriteAllText(Path.Combine(_dir, "Util.bas"), "Attribute VB_Name = \"Util\"\r\n");
        var sink = new Sink();

        var project = (await Load("Module=Util; Util.bas\r\n", sink)).Project;

        sink.Keys.Should().BeEmpty();
        project.Modules.Should().ContainSingle();
    }

    private sealed class Sink : IDeserializeErrorSink
    {
        public readonly List<string> Keys = [];
        public void LogError(string error) { }
        public void LogError(string key, string fallback, params object[] arguments) => Keys.Add(key);
    }
}
