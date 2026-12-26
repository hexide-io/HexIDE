using System.Text;
using System.Text.Json.Nodes;
using HexIDE.PackageFormat;

namespace HexIDE.Tests.PackageFormat;

/// <summary>What a <c>package.json</c> must say (#1208, the package format's A8, points 1 and 2).</summary>
public class PackageManifestTests
{
    private static readonly Version Running = new(1, 0, 0, 0);

    private static PackageManifest Read(Action<JsonObject>? change = null) => PackageManifest.Read(Package.Manifest(change: change), Running);

    private static PackageRefusedException Refused(Action<JsonObject> change, string why) =>
        FluentActions.Invoking(() => Read(change)).Should().Throw<PackageRefusedException>().WithMessage($"*{why}*").Which;

    private static JsonObject File(JsonObject manifest) => manifest["files"]![0]!.AsObject();
    private static JsonObject Contribution(JsonObject manifest) => manifest["contributions"]![0]!.AsObject();

    [Fact]
    public void Everything_it_may_say_is_read()
    {
        var manifest = PackageManifest.Read(Package.Manifest(publisherId: "acme", change: m =>
        {
            (m["description"], m["links"], m["x"]) = ("Themes from Acme \u2014 dark ones.", new JsonObject { ["site"] = "https://example.com" }, new JsonObject { ["own"] = 1 });
            File(m)["sha256"] = File(m)["sha256"]!.GetValue<string>().ToUpperInvariant();
            File(m)["executable"] = false;
            Contribution(m)["kind"] = "keymap";
        }), Running);

        manifest.Should().BeEquivalentTo(new
        {
            Id = "local.themes", Version = "1.2.0", MinHexideVersion = "0.1", Title = "Acme's themes",
            Description = "Themes from Acme \u2014 dark ones.", PublisherId = "acme",
        });
        manifest.Files.Should().Equal(new PackageFile("themes/dark.json", HexIDE.Addins.PackageCrypto.Sha256Hex(Package.Dark)));
        manifest.Contributions.Should().Equal(new PackageContribution("c0", PackageContributionKind.Keymap, "themes/dark.json"));
    }

    [Theory]
    [InlineData("schema")]
    [InlineData("id")]
    [InlineData("version")]
    [InlineData("minHexideVersion")]
    [InlineData("title")]
    [InlineData("files")]
    [InlineData("contributions")]
    public void What_it_cant_do_without(string field) => Refused(m => m.Remove(field), $"no {field}").IsIncompatible.Should().BeFalse();

    public static TheoryData<string, string, string> Values() => new()
    {
        { "schema", "0", "whole number from 1" },
        { "schema", "1.5", "whole number from 1" },
        { "schema", "\"1\"", "whole number from 1" },
        { "id", "\"Local.themes\"", "its id is 'Local.themes'" },
        { "id", "\"local.the/mes\"", "its id is 'local.the/mes'" },
        { "id", "\"local...themes\"", "its id is 'local...themes'" },
        { "id", "5", "id isn't text" },
        { "version", "\"1.2\"", "its version is '1.2'" },
        { "version", "\"1.2.0+build\"", "its version is '1.2.0+build'" },
        { "version", "\"01.2.0\"", "its version is '01.2.0'" },
        { "version", "\"latest\"", "its version is 'latest'" },
        { "minHexideVersion", "\"soon\"", "minHexideVersion is 'soon'" },
        { "minHexideVersion", "\"0.1 \"", "minHexideVersion is '0.1 '" },
        { "title", "\"\"", "isn't 1 to 100 characters" },
        { "title", "\" \\u200B\"", "isn't 1 to 100 characters that can be seen" },
        { "title", "\"a\\u202Eb\"", "holds U+202E" },
        { "title", "\"a\\nb\"", "holds U+000A" },
        { "title", "\"a\\u2028b\"", "holds U+2028" },
        { "title", "\"a\\u200Bb\"", "holds U+200B" },
        { "title", "\"a\\uDB40\\uDC41b\"", "holds U+E0041" },
        { "title", "\"\\u3164\"", "isn't 1 to 100 characters that can be seen" },
        { "title", "\"\\uD800\"", "can't be read" },
        { "description", "\"a\\u2066b\"", "holds U+2066" },
        { "description", "null", "description isn't text" },
        { "publisherId", "\"Ac me\"", "its publisherId is 'Ac me'" },
        { "links", "[]", "links isn't an object" },
        { "links", "{ \"site\": 1 }", "links isn't an object" },
        { "x", "1", "x isn't an object" },
        { "files", "{}", "files isn't a list" },
        { "files", "[1]", "files[0] isn't an object" },
        { "contributions", "[]", "it contributes nothing" },
        { "contributions", "\"none\"", "contributions isn't a list" },
    };

    [Theory]
    [MemberData(nameof(Values))]
    public void A_value_it_cant_have_is_refused(string field, string json, string why)
    {
        // Written as text, so that a value JsonNode wouldn't make can be tried too.
        var text = Encoding.UTF8.GetString(Package.Manifest(change: m => m[field] = "@here@")).Replace("\"@here@\"", json);
        FluentActions.Invoking(() => PackageManifest.Read(Encoding.UTF8.GetBytes(text), Running))
            .Should().Throw<PackageRefusedException>().WithMessage($"*{why}*").Which.IsIncompatible.Should().BeFalse();
    }

    [Theory]
    [InlineData("title", 100)]
    [InlineData("description", 1000)]
    public void Text_has_a_longest(string field, int most)
    {
        FluentActions.Invoking(() => Read(m => m[field] = new string('a', most))).Should().NotThrow();
        Refused(m => m[field] = new string('a', most + 1), $"its {field} isn't 1 to {most}");
    }

    // One it doesn't know could be one the publisher counts on, so a later HexIDE is what the package needs (A7).
    [Fact]
    public void A_field_it_doesnt_know_needs_a_later_HexIDE()
    {
        Refused(m => m["scripts"] = "run.sh", "package.json has 'scripts'").IsIncompatible.Should().BeTrue();
        Refused(m => File(m)["mode"] = 1, "files[0] has 'mode'").IsIncompatible.Should().BeTrue();
        Refused(m => Contribution(m)["run"] = true, "contributions[0] has 'run'").IsIncompatible.Should().BeTrue();
        Refused(m => Contribution(m)["payload"]!["arguments"] = "-x", "contributions[0]'s payload has 'arguments'").IsIncompatible.Should().BeTrue();
        Refused(m => m["schema"] = 2, "package format 2").IsIncompatible.Should().BeTrue();
        // Asked first, so a later format's own fields don't make the package look broken.
        Refused(m => (m["schema"], m["scripts"]) = (2, "run.sh"), "package format 2").IsIncompatible.Should().BeTrue();
    }

    // Two readers could take different ones.
    [Theory]
    [InlineData("\"title\":", "\"title\":\"Other\",\"title\":")]
    [InlineData("\"path\":", "\"path\":\"themes/other.json\",\"path\":")]
    public void A_field_given_twice_is_refused(string once, string twice)
    {
        var text = Encoding.UTF8.GetString(Package.Manifest());
        var at = text.IndexOf(once, StringComparison.Ordinal);
        FluentActions.Invoking(() => PackageManifest.Read(Encoding.UTF8.GetBytes(text[..at] + twice + text[(at + once.Length)..]), Running))
            .Should().Throw<PackageRefusedException>().WithMessage("*can't be read*");
    }

    [Fact]
    public void A_file_it_lists_is_checked()
    {
        Refused(m => File(m)["path"] = "package.sig", "files[0] is 'package.sig'");
        Refused(m => File(m)["path"] = "Package.JSON", "files[0] is 'Package.JSON'");
        Refused(m => File(m)["sha256"] = "abc", "files[0]'s sha256 isn't 64");
        Refused(m => File(m)["sha256"] = new string('g', 64), "files[0]'s sha256 isn't 64");
        Refused(m => File(m)["executable"] = true, "files[0] is marked executable");
        Refused(m => File(m)["executable"] = "no", "files[0]'s executable isn't true or false");
    }

    [Fact]
    public void A_contribution_is_checked()
    {
        Refused(m => Contribution(m)["kind"] = "virus", "holds a 'virus', a kind this HexIDE doesn't know").IsIncompatible.Should().BeTrue();
        Refused(m => Contribution(m)["kind"] = "addin", "holds a 'addin', a kind this HexIDE can't install yet").IsIncompatible.Should().BeTrue();
        Refused(m => Contribution(m)["id"] = "a.b", "contributions[0]'s id is 'a.b'");
        Refused(m => Contribution(m)["id"] = "Dark", "contributions[0]'s id is 'Dark'");
        Refused(m => Contribution(m)["payload"] = "themes/dark.json", "contributions[0]'s payload isn't an object");
        Refused(m => Contribution(m)["payload"]!["path"] = "themes/light.json", "'themes/light.json', which isn't in files");
        Refused(m => m["contributions"]!.AsArray().Add(Contribution(m).DeepClone()), "two contributions have the id 'c0'");
    }

    // It could be anything, and would be put at a place whoever made the package chose.
    [Fact]
    public void A_file_nothing_uses_is_refused() =>
        FluentActions.Invoking(() => PackageManifest.Read(Package.Manifest(change: m => m["contributions"]!.AsArray().RemoveAt(1),
            files: [("themes/dark.json", Package.Dark), ("tools/clangd.exe", [1])]), Running))
            .Should().Throw<PackageRefusedException>().WithMessage("*'tools/clangd.exe' is in files, and none of its contributions uses it*");

    [Fact]
    public void One_file_can_serve_two_contributions() =>
        Read(m =>
        {
            var second = Contribution(m).DeepClone();
            (second["id"], second["kind"]) = ("keys", "keymap");
            m["contributions"]!.AsArray().Add(second);
        }).Contributions.Should().HaveCount(2);

    [Theory]
    [InlineData("1.0", true)]
    [InlineData("1.0.0.0", true)]
    [InlineData("1.0.1", false)]
    [InlineData("2.0", false)]
    public void The_HexIDE_it_needs(string minimum, bool taken)
    {
        if (taken)
            Read(m => m["minHexideVersion"] = minimum).MinHexideVersion.Should().Be(minimum);
        else
            Refused(m => m["minHexideVersion"] = minimum, $"it needs HexIDE {minimum} or later").IsIncompatible.Should().BeTrue();
    }

    [Fact]
    public void The_limits_are_the_designs() =>
        new PackageLimits().Should().BeEquivalentTo(new { ArchiveBytes = 32L << 20, Entries = 20_000, EnvelopeFileBytes = 1 << 20, ExpandedBytes = 16L << 20, Ratio = 100 });
}
