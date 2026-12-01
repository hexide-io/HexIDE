using HexIDE.IDE;
using HexIDE.Localization;

namespace HexIDE.Tests.Projects;

/// <summary>
/// An add-in's project opened from a share (#5959). Opening its file already reached that share, so a member on the same
/// share is opened, as a .vbp's is (#5943), and one on another computer isn't. Only the <c>ReadFile</c> seam is asked:
/// nothing here touches a share.
/// </summary>
public sealed class ContributedMemberShareTests : IDisposable
{
    private readonly List<string> _asked = [];
    private readonly ContributedProjects _types;
    private readonly ProjectDefinition _project = new(VBProjectType.EXE, "Ledger") { AbsolutePath = @"\\192.0.2.10\share\ledger\Ledger.sproj" };
    private readonly Func<string, FileAttributes> _attributesOf = HexIDE.IO.LocalPath.Attributes;

    public ContributedMemberShareTests()
    {
        _types = new ContributedProjects
        {
            ReadFile = path =>
            {
                _asked.Add(path);
                return Task.FromResult(System.Text.Encoding.ASCII.GetBytes($"Attribute VB_Name = \"Module{_asked.Count}\"\r\n"));
            },
        };
        // Where the share's own paths are walked for links (#5958), each component's attributes are asked for. They're
        // answered here as plain folders, so nothing reaches the share.
        HexIDE.IO.LocalPath.Attributes = path => path.StartsWith(@"\\192.0.2.", StringComparison.Ordinal)
            ? FileAttributes.Directory
            : _attributesOf(path);
    }

    public void Dispose() => HexIDE.IO.LocalPath.Attributes = _attributesOf;

    private Task<object?> Add(string path) => _types.AddMemberAsync(_project, new AddinProjectMember(path, AddinMemberKind.StandardModule),
        Vb6TextEncoding.Ansi, null, new LocalizationService());

    [WindowsOnlyFact]
    public async Task A_member_on_the_project_s_own_share_is_opened()
    {
        string[] same =
        [
            @"\\192.0.2.10\share\ledger\Code.bas", @"\\192.0.2.10\SHARE\ledger\Sub\Upper.bas", @"\\192.0.2.10\share\Common\Shared.bas",
            "//192.0.2.10/share/ledger/Forward.bas",
        ];

        foreach (var path in same)
            (await Add(path)).Should().BeOfType<ModuleDefinition>();

        _asked.Should().Equal(same);
    }

    public static bool OnWindows => OperatingSystem.IsWindows();

    [Theory(Skip = "A share is a Windows path.", SkipUnless = nameof(OnWindows))]
    [InlineData(@"\\192.0.2.11\share\ledger\Code.bas")]
    [InlineData(@"\\192.0.2.10\other\Code.bas")]
    [InlineData(@"\\192.0.2.10\share\ledger\NUL.bas")]
    [InlineData(@"\\192.0.2.10\share\ledger\Code.bas:secret")]
    public async Task A_member_elsewhere_or_a_device_or_a_stream_is_not(string path)
    {
        var add = () => Add(path);

        await add.Should().ThrowAsync<ContributedProjects.MemberLeftOutException>();
        _asked.Should().BeEmpty();
        _project.Modules.Should().BeEmpty();
    }
}
