using HexIDE.Lsp;
using Microsoft.Extensions.Logging;

// NB: namespace deliberately avoids a `Lsp` segment — see VBLspClientTests.
namespace HexIDE.Tests.LspClient;

/// <summary>
/// HexIDE's own server is the located binary, not the bundled id (#7484): a user's entry may reuse the id with a command of
/// its own, and then it is someone else's server and waits for a project's code-trust answer as theirs do. A server not
/// HexIDE's own is given the workspace that leaves out held projects, for its root and its process alike.
/// </summary>
public sealed class OwnServerTests
{
    private static readonly LspServerInfo Located = new(@"C:\HexIDE\HexIDE.VbLspServer.exe", "", "");

    private static LanguageServerEntry Bundled() => LanguageServerDefaults.For(
        new FixedLocator(Located), Substitute.For<ILogger>()).Single();

    private sealed class FixedLocator(LspServerInfo info) : ILspServerLocator
    {
        public LspServerInfo? FindLspServer() => info;
    }

    [Fact]
    public void The_located_bundled_entry_is_HexIDEs_own()
    {
        LanguageServerDefaults.IsOwnServer(Bundled(), Located).Should().BeTrue();
    }

    [Fact]
    public void The_bundled_id_with_anything_else_is_someone_elses()
    {
        LanguageServerEntry With(Action<LanguageServerEntry> change)
        {
            var entry = Bundled();
            change(entry);
            return entry;
        }

        LanguageServerDefaults.IsOwnServer(With(e => e.Command = @"C:\Elsewhere\server.exe"), Located).Should().BeFalse();
        LanguageServerDefaults.IsOwnServer(With(e => e.Arguments = "--other"), Located).Should().BeFalse();
        LanguageServerDefaults.IsOwnServer(With(e => e.Environment = new() { ["X"] = "1" }), Located).Should().BeFalse();
        LanguageServerDefaults.IsOwnServer(With(e => e.WorkingDirectory = @"C:\Somewhere"), Located).Should().BeFalse();
        LanguageServerDefaults.IsOwnServer(With(e => e.Id = "theirs"), Located).Should().BeFalse();
        LanguageServerDefaults.IsOwnServer(Bundled(), null).Should().BeFalse("nothing located is nothing of ours");
    }

    private sealed class Workspace(string? directory) : ILspWorkspace
    {
        public string? Directory => directory;
        public IReadOnlyList<LspWorkspaceFolder> Folders => directory is null ? [] : [new("P", directory)];
    }

    [Fact]
    public void A_server_not_HexIDEs_own_is_rooted_in_the_told_workspace()
    {
        var root = Path.GetFullPath(Path.GetTempPath());
        var factory = new LanguageServerRegistrationFactory(Substitute.For<ILoggerFactory>(), new Workspace(root))
        {
            IsOwnServer = entry => entry.Id == "own",
            ExternalWorkspace = new Workspace(null),
        };
        var registrations = factory.Create(
        [
            new LanguageServerEntry { Id = "own", Transport = "stdio", Command = "own.exe", Extensions = [".bas"] },
            new LanguageServerEntry { Id = "theirs", Transport = "stdio", Command = "theirs.exe", Extensions = [".bas"] },
        ]);

        var own = registrations.Single(r => r.Id == "own");
        var theirs = registrations.Single(r => r.Id == "theirs");
        own.OwnServer.Should().BeTrue();
        theirs.OwnServer.Should().BeFalse();
        var ownClient = (VBLspClient)own.CreateClient();
        var theirClient = (VBLspClient)theirs.CreateClient();
        ownClient.WorkspaceRootUri().Should().NotBeNull();
        ownClient.WorkspaceFolders().Should().ContainSingle();
        // The folders are what the files watched for a server are registered under, too.
        theirClient.WorkspaceRootUri().Should().BeNull("its workspace leaves the held project out");
        theirClient.WorkspaceFolders().Should().BeNull();
    }
}
