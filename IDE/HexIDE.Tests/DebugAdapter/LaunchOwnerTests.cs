using HexIDE.Addins;
using HexIDE.Conversations;
using HexIDE.Debugging;
using HexIDE.Projects;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Tests.DebugAdapter;

/// <summary>
/// Which add-in's launch a key names (#7702). Nothing stops an add-in's id or a launch's title holding a <c>/</c>, so
/// <c>owner</c>'s <c>tools/Debug</c> and <c>owner/tools</c>'s <c>Debug</c> once read alike, and F5 could start the one its user
/// never chose.
/// </summary>
public sealed class LaunchOwnerTests : IAsyncDisposable
{
    private readonly ConversationLog _log = new();
    private readonly string _profile = Directory.CreateTempSubdirectory("hexide-owner-").FullName;

    public async ValueTask DisposeAsync()
    {
        await _log.DisposeAsync();
        Directory.Delete(_profile, recursive: true);
    }

    private DebugLaunchService Service(string? defaultRunner = null) => new(new ExternalDebugService(_log), defaultRunner, null);

    private static AddinDebugLaunch Launch(string title, Func<bool>? claims = null) => new(title)
    {
        Claims = _ => claims?.Invoke() ?? true,
        CreateConfigurationAsync = (_, _) => throw new InvalidOperationException("nothing starts here"),
    };

    private static ProjectDefinition OwnersProject(string owner = "owner") =>
        new(VBProjectType.EXE, "Invoices") { ContributedBy = owner, Offers = ProjectOffers.Nothing };

    private string ProjectFile => Path.Combine(_profile, "Invoices.vbp");

    // What a session after this one reads: the profile's record alone, by a store that has never seen the choice.
    private RunChoiceStore NextSession() => new(new ProjectRunRecords(_profile));

    private ProjectDefinition SavedProject() => new(VBProjectType.EXE, "Invoices") { AbsolutePath = ProjectFile };

    [Fact]
    public void TheDefaultIsNeverALaunchOfAnAddinWhoseIdOnlyStartsWithTheOwners()
    {
        var service = Service();
        var asked = 0;
        service.Register(Launch("Declined", () => false), "owner", "Owner");
        service.Register(Launch("Debug", () => { asked++; return true; }), "owner/tools", "Another");

        service.ChoiceFor(OwnersProject(), new RunChoiceStore(), engineRuns: false).Should().BeNull();

        asked.Should().Be(0, "it isn't the owner's, so it isn't a candidate");
        service.ChoiceFor(OwnersProject("owner/tools"), new RunChoiceStore(), engineRuns: false).Should().Be("owner%2Ftools/Debug");
    }

    [Fact]
    public void TwoAddinsWhoseIdAndTitleReadAlikeKeepTheirLaunchesApart()
    {
        var service = Service();
        service.Register(Launch("tools/Debug"), "owner", "Owner");
        service.Register(Launch("Debug"), "owner/tools", "Another");

        service.Launches.Select(launch => launch.Key).Should().Equal("owner/tools/Debug", "owner%2Ftools/Debug");
        service.Find("owner/tools/Debug")!.Origin.Should().Be("Owner");
        service.Find("owner%2Ftools/Debug")!.Origin.Should().Be("Another");
    }

    [Theory]
    [InlineData("owner", "Debug", "owner/Debug")]
    [InlineData("owner", "tools/Debug", "owner/tools/Debug")]
    [InlineData("owner/tools", "Debug", "owner%2Ftools/Debug")]
    [InlineData("owner%2Ftools", "Debug", "owner%252Ftools/Debug")]
    [InlineData("owner", "50% off", "owner/50% off")]
    public void AKeyNamesOneIdAndOneTitle(string id, string title, string key)
    {
        ContributedDebugLaunch.KeyOf(id, title).Should().Be(key);
        ContributedDebugLaunch.Named(key).Should().Be((id, title));
        ContributedDebugLaunch.TitleOf(key).Should().Be(title);
    }

    [Theory]
    [InlineData("owner", "Debug")]
    [InlineData("owner", "tools/Debug")]
    [InlineData("owner/tools", "Debug")]
    public void AStoredChoiceNamesTheSameLaunchInTheNextSession(string id, string title)
    {
        var service = Service();
        service.Register(Launch("tools/Debug"), "owner", "Owner");
        service.Register(Launch("Debug"), "owner", "Owner");
        service.Register(Launch("Debug"), "owner/tools", "Another");
        var chosen = service.Launches.Single(launch => (launch.OriginId, launch.Title) == (id, title));
        NextSession().Set(SavedProject(), chosen.Key);

        var key = service.ChoiceFor(SavedProject(), NextSession(), engineRuns: true);

        service.Find(key!).Should().BeSameAs(chosen);
    }

    [Fact]
    public void AChoiceStoredForAnAddinThatHasGoneIsNotAnothers()
    {
        var chosen = Service();
        chosen.Register(Launch("Debug"), "owner/tools", "Another");
        NextSession().Set(SavedProject(), chosen.Launches.Single().Key);
        var now = Service();
        now.Register(Launch("tools/Debug"), "owner", "Owner");

        now.Find(NextSession().Get(SavedProject())!).Should().BeNull();
    }

    [Fact]
    public void AChoiceStoredBeforeIsStillRead()
    {
        var service = Service();
        service.Register(Launch("Debug"), "owner", "Owner");
        StoredBefore("owner/Debug");

        service.Find(NextSession().Get(SavedProject())!)!.Origin.Should().Be("Owner");
    }

    [Fact]
    public void AChoiceStoredBeforeThatCouldNameEitherLaunchCountsAsNone()
    {
        StoredBefore("owner/tools/Debug");

        NextSession().HasChoice(SavedProject()).Should().BeFalse("F5 asks again rather than guess whose launch it was");
    }

    // A build from before #7702 doesn't know the launch's field, so what's chosen there is written beside it.
    [Fact]
    public void AnOlderBuildsChoiceOfTheInterpreterStandsOverTheLaunchBefore()
    {
        NextSession().Set(SavedProject(), "owner/Debug");
        EditStored(json => json["runWith"] = "");

        NextSession().HasChoice(SavedProject()).Should().BeTrue();
        NextSession().Get(SavedProject()).Should().BeNull("it was the later choice");
    }

    [Fact]
    public void AnOlderBuildsChoiceOfAToolchainStandsOverTheLaunchBefore()
    {
        NextSession().Set(SavedProject(), "owner/Debug");
        EditStored(json => json["runWithToolchain"] = new System.Text.Json.Nodes.JsonObject { ["owner"] = "maker", ["toolchain"] = "vb6" });

        NextSession().Get(SavedProject()).Should().BeNull();
        NextSession().GetMakeAndStart(SavedProject()).Should().Be(("maker", "vb6"));
    }

    [Fact]
    public void TheInterpreterStaysAChoice()
    {
        NextSession().Set(SavedProject(), null);

        NextSession().HasChoice(SavedProject()).Should().BeTrue();
        NextSession().Get(SavedProject()).Should().BeNull();
    }

    [Theory]
    [InlineData("owner/tools/Debug", "Owner")]
    [InlineData("owner%2Ftools/Debug", "Another")]
    public void AProfilesRunnerNamesOneAddinsLaunch(string runner, string origin)
    {
        var service = Service(runner);
        service.Register(Launch("tools/Debug"), "owner", "Owner");
        service.Register(Launch("Debug"), "owner/tools", "Another");

        service.Find(service.ChoiceFor(SavedProject(), new RunChoiceStore(), engineRuns: true)!)!.Origin.Should().Be(origin);
    }

    [Fact]
    public void AProfilesRunnerThatDeclinesIsAskedOnce()
    {
        var service = Service("owner/Declined");
        var (declined, claimed) = (0, 0);
        service.Register(Launch("Declined", () => { declined++; return false; }), "owner", "Owner");
        service.Register(Launch("Debug", () => { claimed++; return true; }), "owner", "Owner");

        service.ChoiceFor(OwnersProject(), new RunChoiceStore(), engineRuns: false).Should().Be("owner/Debug");

        (declined, claimed).Should().Be((1, 1));
    }

    // The record as a build before #7702 wrote it: the id and the title in one text.
    private void StoredBefore(string runWith)
    {
        NextSession().Set(SavedProject(), "any/Launch");
        EditStored(json =>
        {
            json.Remove("runWithLaunch").Should().BeTrue();
            json["runWith"] = runWith;
        });
    }

    private void EditStored(Action<System.Text.Json.Nodes.JsonObject> edit)
    {
        var record = Directory.EnumerateFiles(_profile, "*.json", SearchOption.AllDirectories).Single();
        var json = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(record))!.AsObject();
        json.ContainsKey("runWithLaunch").Should().BeTrue("this build wrote it");
        edit(json);
        File.WriteAllText(record, json.ToJsonString());
    }
}
