using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using HexIDE.IDE.PackageFormat;
using HexIDE.IDE.Profiles;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.Profiles;

// #2904 slice 1: openspec/changes/2026-12-14-first-start-suite-offers, design section 1 and the profile-catalog delta.
public class ProfileSuitesTests
{
    private const string Rdcore = """{"package":"rdcore.addin","version":"0.4.1-alpha","manifest":"suites/rdcore.addin"}""";

    [Theory]
    [InlineData("{}", "suites", "InvalidType")]
    [InlineData("null", "suites", "InvalidType")]
    [InlineData("[1]", "suites[0]", "InvalidType")]
    [InlineData("""[{"version":"1.0.0","manifest":"s"}]""", "suites[0].package", "RequiredField")]
    [InlineData("""[{"package":"a","manifest":"s"}]""", "suites[0].version", "RequiredField")]
    [InlineData("""[{"package":"a","version":"1.0.0"}]""", "suites[0].manifest", "RequiredField")]
    [InlineData("""[{"package":"a","version":"1.0.0","manifest":"s","url":"https://example.com"}]""", "suites[0].url", "UnknownField")]
    [InlineData("""[{"package":"a","package":"b","version":"1.0.0","manifest":"s"}]""", "suites[0].package", "DuplicateField")]
    [InlineData("""[{"package":1,"version":"1.0.0","manifest":"s"}]""", "suites[0].package", "InvalidType")]
    [InlineData("""[{"package":"a","version":1,"manifest":"s"}]""", "suites[0].version", "InvalidType")]
    [InlineData("""[{"package":"a","version":"1.0.0","manifest":""}]""", "suites[0].manifest", "InvalidValue")]
    [InlineData("""[{"package":"a","version":"1.0.0","manifest":"../s"}]""", "suites[0].manifest", "UnsafePath")]
    [InlineData("""[{"package":"a","version":"1.0.0","manifest":"/s"}]""", "suites[0].manifest", "UnsafePath")]
    [InlineData("""[{"package":"a","version":"1.0.0","manifest":"C:/s"}]""", "suites[0].manifest", "UnsafePath")]
    [InlineData("""[{"package":"a","version":"1.0.0","manifest":"suites/con"}]""", "suites[0].manifest", "UnsafePath")]
    public void A_malformed_entry_is_attributed(string suites, string field, string code) =>
        Refused("\"suites\":" + suites, field, code);

    [Theory]
    [InlineData("RDCore")]
    [InlineData("rdcore..addin")]
    [InlineData(".rdcore")]
    [InlineData("rdcore.")]
    [InlineData("1rdcore")]
    [InlineData("rdcore.-addin")]
    [InlineData("rd_core")]
    [InlineData("rd core")]
    [InlineData("a.b.c.d.e")]
    [InlineData("con")]
    [InlineData("rdcore.lpt1")]
    [InlineData("a234567890123456789012345678901234567890b")]
    public void A_package_outside_the_id_grammar_is_refused(string package) =>
        Refused($$"""
            "suites":[{"package":"{{package}}","version":"1.0.0","manifest":"s"}]
            """, "suites[0].package", "InvalidId");

    [Fact]
    public void An_id_over_100_characters_is_refused()
    {
        var segment = new string('a', 40);
        var id = $"{segment}.{segment}.{new string('b', 19)}";
        id.Length.Should().Be(101);
        Refused($$"""
            "suites":[{"package":"{{id}}","version":"1.0.0","manifest":"s"}]
            """, "suites[0].package", "InvalidId");
    }

    // The spec's "A suite named by a version range": ranges, wildcards and floating names, then SemVer's own refusals,
    // then A7's lower case and A5's character set.
    [Theory]
    [InlineData("^1.0.0")]
    [InlineData("~1.0.0")]
    [InlineData(">=1.0.0")]
    [InlineData("1.0.0 - 2.0.0")]
    [InlineData("1.x")]
    [InlineData("1.0.x")]
    [InlineData("*")]
    [InlineData("latest")]
    [InlineData("1.0")]
    [InlineData("1")]
    [InlineData("v1.0.0")]
    [InlineData("01.0.0")]
    [InlineData("1.0.0-")]
    [InlineData("1.0.0-alpha..1")]
    [InlineData("1.0.0-01")]
    [InlineData("1.0.0-Alpha")]
    [InlineData("1.0.0+build.1")]
    [InlineData("1.0.0.0")]
    [InlineData("")]
    public void A_version_that_is_not_exact_is_refused(string version) =>
        Refused($$"""
            "suites":[{"package":"rdcore.addin","version":"{{version}}","manifest":"s"}]
            """, "suites[0].version", "InvalidVersion");

    [Fact]
    public void A_version_over_64_characters_is_refused()
    {
        var version = "1.0.0-" + new string('a', PackageNames.MaximumVersionLength - 5);
        Refused($$"""
            "suites":[{"package":"rdcore.addin","version":"{{version}}","manifest":"s"}]
            """, "suites[0].version", "InvalidVersion");
        PackageNames.IsExactVersion(version[..PackageNames.MaximumVersionLength]).Should().BeTrue();
    }

    [Fact]
    public void Two_entries_naming_one_package_are_refused() =>
        Refused("""
            "suites":[{"package":"rdcore.addin","version":"1.0.0","manifest":"a"},
                      {"package":"rdcore.addin","version":"2.0.0","manifest":"b"}]
            """, "suites[1].package", "DuplicateId");

    [Theory]
    [InlineData("suites/a", "suites/a")]
    [InlineData("suites/a", "Suites/A")]
    [InlineData("suites/a", @"suites\a")]
    public void Two_entries_naming_one_folder_are_refused(string first, string second) =>
        Refused($$"""
            "suites":[{"package":"rdcore.addin","version":"1.0.0","manifest":"{{first.Replace(@"\", @"\\")}}"},
                      {"package":"rdcore.platform","version":"1.0.0","manifest":"{{second.Replace(@"\", @"\\")}}"}]
            """, "suites[1].manifest", "DuplicateId");

    [Fact]
    public void Nine_entries_are_refused()
    {
        var entries = Enumerable.Range(0, 9)
            .Select(i => $$"""{"package":"p{{i}}","version":"1.0.0","manifest":"s{{i}}"}""");
        Refused("\"suites\":[" + string.Join(",", entries) + "]", "suites", "TooMany");
    }

    [Fact]
    public void Valid_entries_are_kept_in_order_without_opening_any_file()
    {
        var entries = Enumerable.Range(0, 8)
            .Select(i => $$"""{"package":"publisher.p{{i}}","version":"{{i}}.0.0-rc.{{i}}","manifest":"suites/p{{i}}"}""");
        var profile = Parse("\"suites\":[" + string.Join(",", entries) + "]");
        profile.Suites.Should().HaveCount(8);
        profile.Suites[0].Should().Be(new ProfileSuite("publisher.p0", "0.0.0-rc.0", "suites/p0"));
        profile.Suites[7].Should().Be(new ProfileSuite("publisher.p7", "7.0.0-rc.7", "suites/p7"));
    }

    [Theory]
    [InlineData("0.4.1-alpha")]
    [InlineData("10.20.30")]
    [InlineData("1.0.0-0a")]
    [InlineData("1.0.0-alpha.beta-2.10")]
    [InlineData("0.0.0")]
    public void An_exact_version_is_accepted(string version) =>
        Parse($$"""
            "suites":[{"package":"rdcore.addin","version":"{{version}}","manifest":"s"}]
            """).Suites.Single().Version.Should().Be(version);

    [Fact]
    public void A_profile_with_no_suites_has_an_empty_list()
    {
        Parse("\"suites\":[]").Suites.Should().BeEmpty();
        Parse("\"theme\":\"t.json\"").Suites.Should().BeEmpty();
    }

    [Fact]
    public void A_built_in_profile_cannot_name_a_suite()
    {
        using var document = JsonDocument.Parse("""{"schemaVersion":1,"id":"example","suites":[""" + Rdcore + "]}");
        var parse = () => ProfileCatalog.ParseBuiltin(document.RootElement, "HexIDE.IDE.Profiles.Builtins.example.json");
        parse.Should().Throw<InvalidOperationException>().WithMessage("*names a suite*");
        ProfileCatalog.Builtins.Should().OnlyContain(profile => profile.Suites.IsEmpty);
    }

    // The spec's "Envelope bytes change after assembly", and the folder read by name only.
    [Fact]
    public void The_six_envelope_files_are_captured_as_bytes_and_nothing_else_is_read()
    {
        WithBundle(directory =>
        {
            WriteProfile(directory, Rdcore);
            var folder = WriteEnvelope(directory, "suites/rdcore.addin");
            File.WriteAllText(Path.Combine(folder, "unlisted.dll"), "never read");
            var opened = new List<string>();

            var bundle = ProfileBundleLoader.Load(directory, "example", opened.Add);

            opened.Should().Equal(["profile.json",
                .. PackageEnvelope.FileNames.Select(name => "suites/rdcore.addin/" + name), "profile.json"]);
            var envelope = bundle.Suites.Single();
            envelope.Suite.Should().Be(bundle.Manifest.Suites.Single());
            envelope.Files.Keys.Should().BeEquivalentTo(PackageEnvelope.FileNames);
            foreach (var name in PackageEnvelope.FileNames)
                envelope.Files[name].Should().Equal(Contents(name));

            File.WriteAllBytes(Path.Combine(folder, "package.sig"), [1, 2, 3]);
            envelope.Files["package.sig"].Should().Equal(Contents("package.sig"));
        });
    }

    // The bytes are kept uninterpreted: a signature isn't JSON, and a manifest's JSON isn't parsed here either.
    [Fact]
    public void Envelope_bytes_are_not_parsed()
    {
        WithBundle(directory =>
        {
            WriteProfile(directory, Rdcore);
            var folder = WriteEnvelope(directory, "suites/rdcore.addin");
            File.WriteAllText(Path.Combine(folder, "package.json"), "{ not json");
            ProfileBundleLoader.Load(directory, "example").Suites.Single().Files["package.json"]
                .Should().Equal(System.Text.Encoding.UTF8.GetBytes("{ not json"));
        });
    }

    // The spec's "A suite folder is incomplete".
    [Theory]
    [InlineData("package.json")]
    [InlineData("package.sig")]
    [InlineData("publisher.json")]
    [InlineData("publisher.sig")]
    [InlineData("intermediate.json")]
    [InlineData("intermediate.sig")]
    public void A_missing_envelope_file_refuses_the_bundle_naming_the_folder_and_file(string missing)
    {
        WithBundle(directory =>
        {
            WriteProfile(directory, Rdcore);
            var folder = WriteEnvelope(directory, "suites/rdcore.addin");
            File.Delete(Path.Combine(folder, missing));
            var error = Load(directory);
            error.Data["file"].Should().Be(Path.Combine(folder, missing));
            error.Data["field"].Should().Be("suites[0].manifest");
            error.Data["code"].Should().Be("UnreadablePath");
        });
    }

    [Fact]
    public void An_envelope_file_over_the_reader_cap_is_refused()
    {
        WithBundle(directory =>
        {
            WriteProfile(directory, Rdcore);
            var folder = WriteEnvelope(directory, "suites/rdcore.addin");
            File.WriteAllBytes(Path.Combine(folder, "package.sig"), new byte[1024 * 1024 + 1]);
            var error = Load(directory);
            error.Data["field"].Should().Be("suites[0].manifest");
            error.Data["code"].Should().Be("TooLarge");
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_linked_suite_folder_or_file_is_refused(bool folderLink)
    {
        WithBundle(directory =>
        {
            var outside = ResolvedTemp.CreateDirectory("hexide-2904-outside-");
            try
            {
                WriteProfile(directory, Rdcore);
                var away = WriteEnvelope(outside, "envelope");
                var folder = Path.Combine(directory, "suites", "rdcore.addin");
                if (folderLink)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(folder)!);
                    Directory.CreateSymbolicLink(folder, away);
                }
                else
                {
                    WriteEnvelope(directory, "suites/rdcore.addin");
                    File.Delete(Path.Combine(folder, "publisher.json"));
                    File.CreateSymbolicLink(Path.Combine(folder, "publisher.json"), Path.Combine(away, "publisher.json"));
                }
                var error = Load(directory);
                error.Data["field"].Should().Be("suites[0].manifest");
                error.Data["code"].Should().Be("UnsafePath");
            }
            finally { Directory.Delete(outside, true); }
        });
    }

    private static ProfileSnapshot Parse(string member)
    {
        using var document = JsonDocument.Parse("{\"schemaVersion\":1,\"id\":\"example\"," + member + "}");
        return ProfileCatalog.ParseManifest(document.RootElement, "bundle/profile.json", "example");
    }

    private static void Refused(string member, string field, string code)
    {
        var parse = () => Parse(member);
        var error = parse.Should().Throw<InvalidDataException>().Which;
        error.Data["field"].Should().Be(field);
        error.Data["code"].Should().Be(code);
    }

    private static InvalidDataException Load(string directory) =>
        ((Action)(() => ProfileBundleLoader.Load(directory, "example"))).Should().Throw<InvalidDataException>().Which;

    private static void WriteProfile(string directory, string suite) =>
        File.WriteAllText(Path.Combine(directory, "profile.json"),
            "{\"schemaVersion\":1,\"id\":\"example\",\"suites\":[" + suite + "]}");

    private static byte[] Contents(string name) => System.Text.Encoding.UTF8.GetBytes("contents of " + name);

    private static string WriteEnvelope(string directory, string reference)
    {
        var folder = Path.Combine([directory, .. reference.Split('/')]);
        Directory.CreateDirectory(folder);
        foreach (var name in PackageEnvelope.FileNames)
            File.WriteAllBytes(Path.Combine(folder, name), Contents(name));
        return folder;
    }

    private static void WithBundle(Action<string> action)
    {
        var directory = ResolvedTemp.CreateDirectory("hexide-2904-");
        try { action(directory); }
        finally { Directory.Delete(directory, true); }
    }
}
