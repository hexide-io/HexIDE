using System.Text;
using HexIDE.Automation;

namespace HexIDE.Tests.Automation;

/// <summary>The automation pipe's name and place (#6843): no user name in it, and a refusal rather than a cut path.</summary>
public class AutomationEndpointTests
{
    public static bool IsWindows => OperatingSystem.IsWindows();
    public static bool IsUnix => !OperatingSystem.IsWindows();

    [Theory]
    [InlineData("default", true)]
    [InlineData("docs-pass", true)]
    [InlineData("a.b_c-1", true)]
    [InlineData("9lives", true)]
    [InlineData("", false)]
    [InlineData("Default", false)]
    [InlineData("-lead", false)]
    [InlineData(".lead", false)]
    [InlineData("trail.", false)]
    [InlineData("has space", false)]
    [InlineData("café", false)]
    [InlineData("con", false)]
    [InlineData("com1.x", false)]
    [InlineData("lpt9", false)]
    [InlineData("comet", true)]
    public void Session_names_follow_dev_ide_grammar(string session, bool valid) =>
        AutomationEndpoint.IsValidSession(session).Should().Be(valid);

    [Fact]
    public void A_session_name_past_the_length_limit_is_refused() =>
        AutomationEndpoint.IsValidSession(new string('a', AutomationEndpoint.MaxSessionLength + 1)).Should().BeFalse();

    [Fact]
    public void No_session_means_the_default_one()
    {
        var endpoint = AutomationEndpoint.For(null, out var refusal, Path.GetTempPath());

        refusal.Should().BeNull();
        endpoint!.Session.Should().Be("default");
        endpoint.Address.Should().EndWith("-default");
    }

    [Fact]
    public void An_invalid_session_is_refused_with_its_name_and_the_rule()
    {
        AutomationEndpoint.For("Bad Name", out var refusal, Path.GetTempPath()).Should().BeNull();

        refusal.Should().Contain("'Bad Name'").And.Contain("lower-case letters");
    }

    [Fact]
    public void The_name_carries_a_hash_and_the_session_but_no_user_name()
    {
        var endpoint = AutomationEndpoint.For("names", out _, Path.GetTempPath())!;
        var name = Path.GetFileName(endpoint.Address);

        name.Should().MatchRegex(OperatingSystem.IsWindows() ? "^hexide-mcp-[0-9a-f]{12}-names$" : "^[0-9a-f]{12}-names$");
        name.Should().NotContainEquivalentOf(Environment.UserName);
    }

    [Fact]
    public void The_same_user_and_session_always_get_the_same_name() =>
        AutomationEndpoint.For("same", out _, Path.GetTempPath())!.Address.Should()
            .Be(AutomationEndpoint.For("same", out _, Path.GetTempPath())!.Address);

    [Fact(Skip = "Unix sockets only", SkipUnless = nameof(IsUnix))]
    public void A_socket_path_too_long_for_sun_path_is_refused_not_cut()
    {
        var deep = "/" + string.Join('/', Enumerable.Repeat("directory", 12));

        AutomationEndpoint.For("long", out var refusal, deep).Should().BeNull();

        refusal.Should().Contain("session 'long'").And.Contain($"{AutomationEndpoint.MaxSocketPathBytes + 1} bytes")
            .And.NotContain(deep);
    }

    [Fact(Skip = "Unix sockets only", SkipUnless = nameof(IsUnix))]
    public void The_socket_directory_prefers_XDG_RUNTIME_DIR()
    {
        var directory = AutomationEndpoint.SocketDirectory();
        var runtime = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");

        directory.Should().Be(!string.IsNullOrEmpty(runtime) && Path.IsPathFullyQualified(runtime)
            ? Path.Combine(runtime, "hexide")
            : Path.Combine(Environment.GetEnvironmentVariable("HOME")!, ".local", "state", "hexide", "run"));
        Encoding.UTF8.GetByteCount(directory!).Should().BeLessThan(AutomationEndpoint.MaxSocketPathBytes);
    }
}
