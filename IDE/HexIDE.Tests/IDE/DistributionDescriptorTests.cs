using System.Buffers.Binary;
using System.IO;
using System.Text;
using HexIDE.Desktop;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;

namespace HexIDE.Tests.IDE;

/// <summary>The installation descriptor that makes a build another product (#2042).</summary>
public sealed class DistributionDescriptorTests
{
    private const string Minimal = """{"schemaVersion":1,"id":"acme-ide","name":"Acme IDE"}""";

    [Theory]
    [InlineData(".a")]
    [InlineData(".rdcore")]
    [InlineData(".r-d_c.ore")]
    [InlineData(".hexide")]
    [InlineData(".aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public void Project_folder_names_are_accepted_at_the_decided_limits(string name)
    {
        var identity = Parse(Minimal.Replace("}", ",\"projectFolder\":\"" + name + "\"}"));
        identity.ProjectFolder.Should().Be(name);
    }

    [Theory]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("...")]
    [InlineData(".-")]
    [InlineData("._x")]
    [InlineData(".a..b")]
    [InlineData(".rdcore.")]
    [InlineData(".HEXIDE-x")]
    [InlineData(".hexide-x")]
    [InlineData(".git")]
    [InlineData(".GIT")]
    [InlineData(".svn")]
    [InlineData(".hg")]
    [InlineData(".bzr")]
    [InlineData(".a/b")]
    [InlineData(".a\\b")]
    [InlineData(".aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public void Unsafe_project_folder_names_refuse_startup_with_the_localized_reason(string name)
    {
        var json = Minimal.Replace("}", ",\"projectFolder\":" + System.Text.Json.JsonSerializer.Serialize(name) + "}");
        var parse = () => Parse(json);
        parse.Should().Throw<DistributionDescriptorException>().Which.LocalizationKey
            .Should().Be("Str.Startup.Descriptor.ProjectLocalName");
    }

    [Theory]
    [InlineData(".user.a")]
    [InlineData(".user.aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public void Sidecar_suffixes_are_accepted_at_the_decided_limits(string suffix)
    {
        var identity = Parse(Minimal.Replace("}", ",\"userSidecar\":\"" + suffix + "\"}"));
        identity.UserSidecar.Should().Be(suffix);
    }

    [Theory]
    [InlineData(".user.")]
    [InlineData(".user.aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    [InlineData(".user.A")]
    [InlineData(".user.a.recovery")]
    [InlineData("../other")]
    public void Unsafe_sidecar_suffixes_refuse_startup_with_the_localized_reason(string suffix)
    {
        var parse = () => Parse(Minimal.Replace("}", ",\"userSidecar\":\"" + suffix + "\"}"));
        parse.Should().Throw<DistributionDescriptorException>().Which.LocalizationKey
            .Should().Be("Str.Startup.Descriptor.ProjectLocalName");
    }

    private static byte[] Png(uint width = 1, uint height = 1)
    {
        var bytes = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAAC0lEQVR4nGNgAAIAAAUAAXpeqz8AAAAASUVORK5CYII=");
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(16), width);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(20), height);
        return bytes;
    }

    private static DistributionIdentity Parse(string json, Func<string, byte[]>? assets = null) =>
        DistributionDescriptor.Parse(Encoding.UTF8.GetBytes(json), "brand.json", assets ?? (_ => throw new FileNotFoundException()));

    private static string Temporary()
    {
        var directory = Path.Combine(Path.GetTempPath(), "hexide-brand-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }

    [Fact]
    public void A_folder_with_no_descriptor_is_stock_HexIDE()
    {
        var directory = Temporary();
        try
        {
            DistributionDescriptor.Resolve(directory).Should().BeSameAs(DistributionIdentity.Stock);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public void A_descriptor_beside_the_executable_is_read()
    {
        var directory = Temporary();
        try
        {
            File.WriteAllText(Path.Combine(directory, DistributionDescriptor.FileName), Minimal);

            var identity = DistributionDescriptor.Resolve(directory);

            identity.Id.Should().Be("acme-ide");
            identity.Name.Should().Be("Acme IDE");
            identity.IsStock.Should().BeFalse();
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public void A_broken_descriptor_is_refused_and_names_the_file()
    {
        var directory = Temporary();
        try
        {
            File.WriteAllText(Path.Combine(directory, DistributionDescriptor.FileName), "{");

            var read = () => DistributionDescriptor.Resolve(directory);

            read.Should().Throw<DistributionDescriptorException>().WithMessage($"*{DistributionDescriptor.FileName}*");
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public void A_logo_outside_the_installation_is_refused()
    {
        var directory = Temporary();
        try
        {
            File.WriteAllText(Path.Combine(directory, DistributionDescriptor.FileName),
                """{"schemaVersion":1,"id":"acme-ide","name":"Acme IDE","logo":"../logo.png"}""");

            var read = () => DistributionDescriptor.Resolve(directory);

            read.Should().Throw<DistributionDescriptorException>().WithMessage("*logo.png*");
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public void A_logo_with_a_backslash_is_refused_before_reading_the_asset()
    {
        var readAsset = Substitute.For<Func<string, byte[]>>();
        readAsset(Arg.Any<string>()).Returns(Png());
        var parse = () => Parse("""{"schemaVersion":1,"id":"a","name":"A","logo":"branding\\logo.png"}""", readAsset);

        parse.Should().Throw<DistributionDescriptorException>()
            .WithMessage("brand.json: 'logo' is 'branding\\logo.png'; it must be written with '/'.");
        readAsset.DidNotReceive()(Arg.Any<string>());
    }

    [Fact]
    public void A_logo_with_slashes_is_read_as_written()
    {
        var readAsset = Substitute.For<Func<string, byte[]>>();
        var bytes = Png();
        readAsset("branding/logo.png").Returns(bytes);

        var identity = Parse("""{"schemaVersion":1,"id":"a","name":"A","logo":"branding/logo.png"}""", readAsset);

        using var logo = identity.OpenLogo();
        logo.Should().NotBeNull();
        using var copy = new MemoryStream();
        logo!.CopyTo(copy);
        copy.ToArray().Should().Equal(bytes);
        readAsset.Received(1)("branding/logo.png");
    }

    [Fact]
    public void Everything_a_descriptor_may_say_is_captured()
    {
        var identity = Parse("""
            {
              "schemaVersion": 1, "id": "acme", "name": "Acme", "tagline": "For widgets", "copyright": "(c) Acme",
              "credits": ["Thanks to Bob"], "logo": "art/logo.png",
              "links": { "home": "https://acme.example/", "support": "https://acme.example/help",
                         "repository": "https://example.com/acme/ide" }
            }
            """, reference => reference == "art/logo.png" ? Png() : throw new FileNotFoundException());

        identity.Tagline.Should().Be("For widgets");
        identity.Copyright.Should().Be("(c) Acme");
        identity.AdditionalCredits.Should().Equal("Thanks to Bob");
        identity.HomeUrl.Should().Be("https://acme.example/");
        identity.SupportUrl.Should().Be("https://acme.example/help");
        identity.RepositoryUrl.Should().Be("https://example.com/acme/ide");
        identity.OpenLogo().Should().NotBeNull();
    }

    [Fact]
    public void Localized_entries_keep_their_plain_text_fallbacks()
    {
        var identity = Parse("""
            {"schemaVersion":1,"id":"a","name":"A",
             "tagline":{"text":"For widgets","translations":{"fr":"Pour les widgets"}},
             "credits":[{"text":"Team","translations":{"fr":"Équipe"}},"Sponsors"]}
            """);

        identity.Tagline.Should().Be("For widgets");
        identity.AdditionalCredits.Should().Equal("Team", "Sponsors");
    }

    [Theory]
    [InlineData("fr-CA", "Au Québec", "Équipe")]
    [InlineData("fr-FR", "En français", "Équipe")]
    [InlineData("de", "English", "Team")]
    [InlineData("zh-TW", "繁體", "Team")]
    [InlineData("zh-CN", "简体", "Team")]
    [InlineData("en", "English", "Team")]
    public void Brand_text_uses_the_pack_chain_and_falls_back_per_entry(string language, string tagline, string credit)
    {
        var identity = Parse("""
            {"schemaVersion":1,"id":"a","name":"A",
             "tagline":{"text":"Default","translations":{"en":"English","fr":"En français",
                 "fr-CA":"Au Québec","zh-Hant":"繁體","zh-Hans":"简体"}},
             "credits":[{"text":"Team","translations":{"fr":"Équipe"}},"Sponsors"]}
            """);
        var localization = Substitute.For<ILocalizationService>();
        localization.ResolvedLanguage.Returns(language);
        localization.GetString(BrandText.UpstreamCreditsKey).Returns("HexIDE upstream thanks");
        var chain = BrandText.LanguageChain(localization);
        var about = new HexIDE.Forms.ViewModels.AboutDialogViewModel(new AboutDialogOptions
        {
            SubTitle = identity.LocalizedTagline!.Resolve(chain),
            AdditionalCredits = identity.LocalizedCredits.Select(text => text.Resolve(chain)).ToArray()
        }, localization);

        about.SubTitle.Should().Be(tagline);
        about.Credits.Should().Equal("HexIDE upstream thanks", credit, "Sponsors");
    }

    [Fact]
    public void Each_localized_entry_uses_its_own_text_when_no_translation_matches()
    {
        var identity = Parse("""
            {"schemaVersion":1,"id":"a","name":"A",
             "tagline":{"text":"Default","translations":{"fr":"Français"}},
             "credits":[{"text":"Team","translations":{"fr":"Équipe"}}]}
            """);

        identity.LocalizedTagline!.Resolve(["de-DE", "de", "en"]).Should().Be("Default");
        identity.LocalizedCredits[0].Resolve(["de-DE", "de", "en"]).Should().Be("Team");
    }

    [Theory]
    [InlineData("{\"text\":\"Fallback\",\"translations\":[]}", "translations")]
    [InlineData("{\"text\":\"Fallback\",\"translations\":{\"fr\":42}}", "translations.fr")]
    [InlineData("{\"text\":\"Fallback\",\"translations\":{\"not a locale\":\"Text\"}}", "language id")]
    [InlineData("{\"translations\":{\"fr\":\"Text\"}}", "'text' is required")]
    [InlineData("{\"text\":\"Fallback\",\"hideCredits\":true}", "hideCredits")]
    [InlineData("{\"text\":\"Fallback\",\"translations\":{\"fr\":\" \"}}", "empty")]
    [InlineData("{\"text\":\"Fallback\",\"translations\":{\"fr\":\"a\\nb\"}}", "control")]
    public void Unusable_localized_taglines_are_refused(string entry, string reason)
    {
        var parse = () => Parse($$"""{"schemaVersion":1,"id":"a","name":"A","tagline":{{entry}}}""");

        parse.Should().Throw<DistributionDescriptorException>().WithMessage($"*{reason}*");
    }

    [Theory]
    [InlineData("""{"schemaVersion":2,"id":"a","name":"A"}""", "schemaVersion")]
    [InlineData("""{"id":"a","name":"A"}""", "schemaVersion")]
    [InlineData("""{"schemaVersion":1,"name":"A"}""", "'id'")]
    [InlineData("""{"schemaVersion":1,"id":"a"}""", "'name'")]
    [InlineData("""{"schemaVersion":1,"id":"hexide","name":"A"}""", "share HexIDE")]
    [InlineData("""{"schemaVersion":1,"id":"HexIDE","name":"A"}""", "folder name")]
    [InlineData("""{"schemaVersion":1,"id":"con","name":"A"}""", "folder name")]
    [InlineData("""{"schemaVersion":1,"id":"lpt1","name":"A"}""", "folder name")]
    [InlineData("""{"schemaVersion":1,"id":"..","name":"A"}""", "folder name")]
    [InlineData("""{"schemaVersion":1,"id":"a/b","name":"A"}""", "folder name")]
    [InlineData("""{"schemaVersion":1,"id":"a-","name":"A"}""", "folder name")]
    [InlineData("""{"schemaVersion":1,"id":"a","name":"A","id":"b"}""", "repeats")]
    [InlineData("""{"schemaVersion":1,"id":"a","name":"A_B"}""", "'name'")]
    [InlineData("""{"schemaVersion":1,"id":"a","name":"{0}"}""", "'name'")]
    [InlineData("""{"schemaVersion":1,"id":"a","name":" A"}""", "'name'")]
    [InlineData("""{"schemaVersion":1,"id":"a","name":"A\u202EB"}""", "format")]
    [InlineData("""{"schemaVersion":1,"id":"a","name":"A\uDB40\uDC59B"}""", "format")]
    [InlineData("""{"schemaVersion":1,"id":"a","name":"A","links":{"home":"http://a.example/"}}""", "https")]
    [InlineData("""{"schemaVersion":1,"id":"a","name":"A","links":{"home":"https://u:p@a.example/"}}""", "https")]
    [InlineData("""{"schemaVersion":1,"id":"a","name":"A","links":{"docs":"https://a.example/"}}""", "docs")]
    [InlineData("""{"schemaVersion":1,"id":"a","name":"A","logo":"logo.svg"}""", ".png")]
    public void An_unusable_descriptor_is_refused(string json, string reason)
    {
        var parse = () => Parse(json);

        parse.Should().Throw<DistributionDescriptorException>().WithMessage($"*{reason}*");
    }

    // There is no member for any of these, which is the whole of the protection, so each must stay an error.
    [Theory]
    [InlineData("userDataDirectory")]
    [InlineData("trustRoot")]
    [InlineData("onStart")]
    [InlineData("replaceCredits")]
    [InlineData("hideCredits")]
    public void A_descriptor_cannot_ask_for_what_it_is_not_allowed(string member)
    {
        var parse = () => Parse($$"""{"schemaVersion":1,"id":"a","name":"A","{{member}}":"x"}""");

        parse.Should().Throw<DistributionDescriptorException>().WithMessage($"*{member}*");
    }

    [Fact]
    public void A_file_that_is_not_a_PNG_is_refused_as_a_logo()
    {
        var parse = () => Parse("""{"schemaVersion":1,"id":"a","name":"A","logo":"l.png"}""", _ => new byte[64]);

        parse.Should().Throw<DistributionDescriptorException>().WithMessage("*not a PNG*");
    }

    [Theory]
    [InlineData("truncated")]
    [InlineData("crc")]
    [InlineData("empty")]
    public void A_corrupt_logo_is_refused_with_both_file_names(string corruption)
    {
        var bytes = Png();
        if (corruption == "truncated") bytes = bytes[..33];
        if (corruption == "crc") bytes[29] ^= 1;
        if (corruption == "empty") bytes = [];
        var parse = () => Parse("""{"schemaVersion":1,"id":"a","name":"A","logo":"art/logo.png"}""", _ => bytes);

        parse.Should().Throw<DistributionDescriptorException>().WithMessage("*brand.json*art/logo.png*");
    }

    // Complete chunks with recalculated CRCs isolate header and inflation validation (#4063).
    [Theory]
    [InlineData("illegal depth", "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABAwYAAABoxfWYAAAAC0lEQVR4nGNgAAIAAAUAAXpeqz8AAAAASUVORK5CYII=")]
    [InlineData("illegal colour", "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAEAAACCwvwwAAAAC0lEQVR4nGNgAAIAAAUAAXpeqz8AAAAASUVORK5CYII=")]
    [InlineData("illegal interlace", "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAALxG6WlAAAAC0lEQVR4nGNgAAIAAAUAAXpeqz8AAAAASUVORK5CYII=")]
    [InlineData("short inflation", "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADElEQVR4nGNgYGAAAAAEAAH2FzhVAAAAAElFTkSuQmCC")]
    [InlineData("long inflation", "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAAC0lEQVR4nGNgAAEAAAYAAf6MZ8gAAAAASUVORK5CYII=")]
    [InlineData("bad deflate", "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAAB0lEQVRpbnZhbGlkL6N+2gAAAABJRU5ErkJggg==")]
    [InlineData("missing trailer", "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAACUlEQVR4nGNgAAIAAAX6rRQGAAAAAElFTkSuQmCC")]
    [InlineData("bad filter", "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAAC0lEQVR4nGNlAAIAAB4ABrypfGkAAAAASUVORK5CYII=")]
    [InlineData("missing IDAT", "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAAAElFTkSuQmCC")]
    [InlineData("missing IEND", "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAAC0lEQVR4nGNgAAIAAAUAAXpeqz8=")]
    [InlineData("trailing bytes", "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAAC0lEQVR4nGNgAAIAAAUAAXpeqz8AAAAASUVORK5CYIJ4")]
    [InlineData("oversized chunk", "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJ/////0lEQVR4nGNgAAIAAAUAAXpeqz8AAAAASUVORK5CYII=")]
    public void Malformed_PNG_structure_and_image_data_are_refused(string reason, string encoded)
    {
        var parse = () => Parse("""{"schemaVersion":1,"id":"a","name":"A","logo":"art/logo.png"}""",
            _ => Convert.FromBase64String(encoded));

        parse.Should().Throw<DistributionDescriptorException>(reason).WithMessage("*brand.json*art/logo.png*");
    }

    [Theory]
    [InlineData("rgba", "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAAC0lEQVR4nGNgAAIAAAUAAXpeqz8AAAAASUVORK5CYII=")]
    [InlineData("Adam7", "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAFoEvQfAAAAC0lEQVR4nGNgAAIAAAUAAXpeqz8AAAAASUVORK5CYII=")]
    [InlineData("packed grayscale", "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABAQAAAAA3bvkkAAAACklEQVR4nGNgAAAAAgABSK+kcQAAAABJRU5ErkJggg==")]
    [InlineData("16 bit RGB", "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABEAIAAADA54+dAAAAC0lEQVR4nGNgAAMAAAcAAbKGrPQAAAAASUVORK5CYII=")]
    public void Complete_logos_are_captured_without_a_UI_toolkit(string format, string encoded)
    {
        var bytes = Convert.FromBase64String(encoded);
        var identity = Parse("""{"schemaVersion":1,"id":"a","name":"A","logo":"art/logo.png"}""", _ => bytes);

        using var captured = identity.OpenLogo();
        using var copy = new MemoryStream();
        captured.Should().NotBeNull(format);
        captured!.CopyTo(copy);
        copy.ToArray().Should().Equal(bytes);
    }

    // The validator is stricter than a decoder needs to be, so real files are the check that it isn't too
    // strict: the repository's own PNGs (screenshots, captures and logos) were made by different tools.
    [Fact]
    public void Every_PNG_the_repository_ships_within_the_logo_limits_is_accepted()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !(Directory.Exists(Path.Combine(root.FullName, "IDE")) && Directory.Exists(Path.Combine(root.FullName, "LspServer"))))
            root = root.Parent;
        root.Should().NotBeNull("the tests run inside the repository");

        var accepted = new List<string>();
        foreach (var folder in new[] { "IDE", "corpus", "demo", "screenshots" })
        {
            var path = Path.Combine(root!.FullName, folder);
            if (!Directory.Exists(path))
                continue;
            foreach (var png in Directory.EnumerateFiles(path, "*.png", SearchOption.AllDirectories))
            {
                var segments = png.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (segments.Any(s => s is "bin" or "obj" or "TestResults"))
                    continue;
                var bytes = File.ReadAllBytes(png);
                if (bytes.Length < 24 || BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(16)) > 1024
                    || BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(20)) > 1024)
                    continue;

                var identity = Parse("""{"schemaVersion":1,"id":"a","name":"A","logo":"art/logo.png"}""", _ => bytes);
                using var captured = identity.OpenLogo();
                captured.Should().NotBeNull(png);
                accepted.Add(png);
            }
        }

        accepted.Should().HaveCountGreaterThanOrEqualTo(2, "HexIDE's own logo and the test add-in's are within the limits");
    }

    [Theory]
    [InlineData(0u, 10u)]
    [InlineData(10u, 0u)]
    [InlineData(5000u, 10u)]
    [InlineData(10u, 5000u)]
    public void A_logo_of_an_unreasonable_size_is_refused(uint width, uint height)
    {
        var parse = () => Parse("""{"schemaVersion":1,"id":"a","name":"A","logo":"l.png"}""", _ => Png(width, height));

        parse.Should().Throw<DistributionDescriptorException>().WithMessage("*pixels*");
    }

    [Fact]
    public void State_follows_the_id_and_not_the_name()
    {
        var before = new DistributionIdentity("acme", "Acme");
        var renamed = new DistributionIdentity("acme", "Acme Studio");

        renamed.StateDirectoryName.Should().Be(before.StateDirectoryName).And.Be("acme");
        DistributionIdentity.Stock.StateDirectoryName.Should().Be("HexIDE");
    }

    [Fact]
    public void The_identity_cannot_change_once_something_has_read_it()
    {
        var holder = new DistributionHolder();
        _ = holder.Current;

        var establish = () => holder.Establish(new DistributionIdentity("acme", "Acme"));

        establish.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void The_identity_is_established_once()
    {
        var holder = new DistributionHolder();
        holder.Establish(new DistributionIdentity("acme", "Acme"));

        var again = () => holder.Establish(new DistributionIdentity("other", "Other"));

        again.Should().Throw<InvalidOperationException>();
        holder.Current.Id.Should().Be("acme");
    }

    [Fact]
    public void Recovery_files_live_under_the_distributions_own_folder()
    {
        // A real path on whichever host runs this: the method refuses one that is not rooted, as a drive letter is not on Linux.
        var local = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "local"));

        RecoveryPath.For(null, windows: true, local, null, "/home/u", "acme")
            .Should().Be(Path.Combine(local, "acme", "Recovery"));
        RecoveryPath.For(null, windows: false, "", "/state", "/home/u", "acme")
            .Should().Be(Path.Combine("/state", "acme", "Recovery"));
    }

    [Fact]
    public void Stock_recovery_files_stay_where_they_have_always_been() =>
        RecoveryPath.For(null, windows: false, "", "/state", "/home/u")
            .Should().Be(Path.Combine("/state", "HexIDE", "Recovery"));

    [Fact]
    public void The_bundled_server_is_told_where_a_brand_logs()
    {
        var acme = new DistributionIdentity("acme", "Acme");

        LanguageServerDefaults.BundledArguments("", acme).Should().Be($"--log-root \"{acme.LogsDirectory}\"");
        LanguageServerDefaults.BundledArguments("--x", acme).Should().StartWith("--x --log-root ");
        acme.LogsDirectory.Should().Contain("acme").And.NotContain("HexIDE");
    }

    [Fact]
    public void Stock_starts_the_bundled_server_exactly_as_before() =>
        LanguageServerDefaults.BundledArguments("--x", DistributionIdentity.Stock).Should().Be("--x");

    [Fact]
    public void Help_names_the_brand_and_drops_HexIDEs_mark()
    {
        var help = ServerOptions.HelpText(new ConsoleTarget(false, 120),
            new DistributionIdentity("acme", "Acme Studio", "For widgets"), "Acme.IDE");

        help.Should().Contain("Acme.IDE [options]");
        help.Should().Contain("Acme Studio - For widgets").And.Contain("An argument Acme Studio does not");
        help.Should().NotContain("open, cross-platform IDE").And.NotContain("docs/command-line.md");
        help.Should().NotContain("_-----------_");
    }

    [Theory]
    [InlineData("HexIDE")]
    [InlineData("HexIDE.Desktop")]
    public void Stock_help_names_the_running_executable(string invocation)
    {
        var help = ServerOptions.HelpText(new ConsoleTarget(false, 120), DistributionIdentity.Stock, invocation);

        help.Should().Contain("HexIDE - an open, cross-platform IDE").And.Contain($"{invocation} [options]");
        help.Should().Contain("_-----------_").And.Contain("docs/command-line.md");
    }

    [Theory]
    [InlineData("C:/x/HexIDE.exe", true, "HexIDE")]
    [InlineData("C:/x/HexIDE.Desktop.exe", true, "HexIDE.Desktop")]
    [InlineData("C:/x/HexIDE.EXE", true, "HexIDE")]
    [InlineData("/x/HexIDE.Desktop", false, "HexIDE.Desktop")]
    [InlineData("/x/Acme.IDE", false, "Acme.IDE")]
    [InlineData("/x/Acme.exe", false, "Acme.exe")]
    [InlineData("C:/x/Acme.IDE", true, "Acme.IDE")]
    [InlineData(null, true, "HexIDE")]
    [InlineData(null, false, "HexIDE")]
    [InlineData("", false, "HexIDE")]
    public void Invocation_name_strips_only_a_Windows_exe_suffix(string? path, bool isWindows, string expected) =>
        ServerOptions.InvocationName(path, isWindows, "HexIDE").Should().Be(expected);

    // A brand's fallback is its own name, never HexIDE's (#4175 review).
    [Fact]
    public void Invocation_name_falls_back_to_the_brand_name() =>
        ServerOptions.InvocationName(null, true, "Acme Studio").Should().Be("Acme Studio");

    [Fact]
    public void The_product_name_replaces_HexIDE_in_the_IDEs_own_strings()
    {
        var strings = new Dictionary<string, string> { ["Str.Menu.Help.About"] = "_About HexIDE...", ["Other"] = "Nothing here" };

        BrandText.Apply(strings, "Acme");

        strings["Str.Menu.Help.About"].Should().Be("_About Acme...");
        strings["Other"].Should().Be("Nothing here");
    }

    [Fact]
    public void Home_and_repository_Help_headers_are_distinct()
    {
        var localization = new LocalizationService();
        var strings = new Dictionary<string, string>
        {
            ["Str.Menu.Help.ProductOnWeb"] = localization.GetStringFrom("en", "Str.Menu.Help.ProductOnWeb"),
            ["Str.Menu.Help.About"] = localization.GetStringFrom("en", "Str.Menu.Help.About")
        };
        BrandText.Apply(strings, "Acme Basic", hasRepository: true);

        var headers = new[]
        {
            string.Format(localization.GetStringFrom("en", "Str.Menu.Help.BrandHome"), "Acme Basic"),
            string.Format(localization.GetStringFrom("en", "Str.Menu.Help.BrandSupport"), "Acme Basic"),
            strings["Str.Menu.Help.ProductOnWeb"],
            strings["Str.Menu.Help.About"]
        };
        headers.Should().OnlyHaveUniqueItems();
        headers[0].Replace("_", "").Should().Be("Acme Basic Home Page");
        strings["Str.Menu.Help.ProductOnWeb"].Should().Be("Acme Basic on the _Web");
    }

    [Fact]
    public void A_brand_without_a_repository_keeps_HexIDEs_name_on_the_web_entry()
    {
        var strings = new Dictionary<string, string> { ["Str.Menu.Help.ProductOnWeb"] = "HexIDE on the _Web" };

        BrandText.Apply(strings, "Acme Basic");

        strings["Str.Menu.Help.ProductOnWeb"].Should().Be("HexIDE on the _Web");
    }

    [Theory]
    [InlineData("Build HexIDE.Standalone first.", "Build HexIDE.Standalone first.")]
    [InlineData("Close HexIDE. Then retry.", "Close Acme. Then retry.")]
    [InlineData("Ends with HexIDE.", "Ends with Acme.")]
    [InlineData("HexIDE's safety", "Acme's safety")]
    public void A_file_name_keeps_its_name_and_a_sentence_does_not(string before, string after)
    {
        var strings = new Dictionary<string, string> { ["Key"] = before };

        BrandText.Apply(strings, "Acme");

        strings["Key"].Should().Be(after);
    }

    [Fact]
    public void A_product_name_is_substituted_literally()
    {
        var strings = new Dictionary<string, string> { ["Key"] = "About HexIDE" };

        BrandText.Apply(strings, "Cash $1 Studio");

        strings["Key"].Should().Be("About Cash $1 Studio");
    }

    [Theory]
    [InlineData("Str.Dialog.About.Credits.Thanks")]
    [InlineData("Str.Dialog.About.Provenance")]
    [InlineData("Str.Dialog.About.SigningKeys.RootKey")]
    [InlineData("Str.Dialog.About.SigningKeys.FirstPartyKey")]
    [InlineData("Str.Addins.Incompatible")]
    [InlineData("Str.MemberOrigin.HexIde")]
    [InlineData("Str.Dialog.Components.NotImplemented")]
    [InlineData("Str.Designer.Unmodelled.NotSupported")]
    [InlineData("Str.ProjectRunner.NotImplementedYet")]
    [InlineData("Str.Dialog.UnfaithfulSave.Body.One")]
    [InlineData("Str.Dialog.UnfaithfulSave.Body.Many")]
    [InlineData("Str.Designer.ReadOnly.Banner")]
    [InlineData("Str.CodeEditor.FileNotSaved.Banner")]
    [InlineData("Str.ProjectLoad.ActiveXDocuments")]
    public void Statements_about_HexIDE_itself_keep_saying_so(string key)
    {
        var strings = new Dictionary<string, string> { [key] = "HexIDE made this" };

        BrandText.Apply(strings, "Acme");

        strings[key].Should().Be("HexIDE made this");
    }

    [Theory]
    [InlineData("vba")]
    [InlineData("acme-defaults")]
    [InlineData("branding/profile")]
    public void A_default_profile_may_be_a_name_or_a_folder_in_the_installation(string reference) =>
        Parse($$"""{"schemaVersion":1,"id":"a","name":"A","defaultProfile":"{{reference}}"}""").DefaultProfile.Should().Be(reference);

    [Theory]
    [InlineData("none")]
    [InlineData("../outside")]
    [InlineData("/rooted/profile")]
    [InlineData("C:/rooted/profile")]
    [InlineData("a/../../b")]
    [InlineData("Upper")]
    public void An_unusable_default_profile_is_refused(string reference)
    {
        var parse = () => Parse($$"""{"schemaVersion":1,"id":"a","name":"A","defaultProfile":"{{reference}}"}""");

        parse.Should().Throw<DistributionDescriptorException>().WithMessage("*defaultProfile*");
    }

    [Fact]
    public void An_installations_default_profile_is_used_when_none_is_named_and_is_relative_to_the_installation()
    {
        var brand = new DistributionIdentity("a", "A", defaultProfile: "branding/profile");

        ServerOptions.SelectProfile(null, "/where/typed", brand, "/installed").Should().Be(("branding/profile", "/installed"));
    }

    [Theory]
    [InlineData("vb6")]
    [InlineData("vba")]
    [InlineData("none")]
    [InlineData("./mine")]
    public void A_profile_named_on_the_command_line_beats_the_installations_default(string selector)
    {
        var brand = new DistributionIdentity("a", "A", defaultProfile: "branding/profile");

        ServerOptions.SelectProfile(selector, "/where/typed", brand, "/installed").Should().Be((selector, "/where/typed"));
    }

    [Fact]
    public void Stock_HexIDE_selects_a_profile_as_it_always_has() =>
        ServerOptions.SelectProfile(null, "/where/typed", DistributionIdentity.Stock, "/installed").Should().Be(((string?)null, "/where/typed"));

    [Fact]
    public void HexIDEs_credits_and_trust_labels_are_the_protected_rows()
    {
        new HexIDE.Tools.TranslationEditor.TranslationRowViewModel(BrandText.UpstreamCreditsKey).IsProtected.Should().BeTrue();
        new HexIDE.Tools.TranslationEditor.TranslationRowViewModel("Str.Dialog.About.SigningKeys.RootKey").IsProtected.Should().BeTrue();
        new HexIDE.Tools.TranslationEditor.TranslationRowViewModel("Str.Menu.Help").IsProtected.Should().BeFalse();
    }

    private static IUserTranslationsService Overrides(string packId, string key, string value)
    {
        var service = Substitute.For<IUserTranslationsService>();
        service.GetOverrides(Arg.Any<string>()).Returns(new Dictionary<string, string>());
        service.GetOverrides(packId).Returns(new Dictionary<string, string> { [key] = value });
        return service;
    }

    [Theory]
    [InlineData("A brand's own thanks")]
    [InlineData(" ")]
    public void A_translation_override_cannot_replace_HexIDEs_credits(string attempt)
    {
        var shipped = new LocalizationService().GetStringFrom("en", BrandText.UpstreamCreditsKey);

        var service = new LocalizationService(Overrides("en", BrandText.UpstreamCreditsKey, attempt));

        service.GetStringFrom("en", BrandText.UpstreamCreditsKey).Should().Be(shipped).And.Contain("Claude").And.Contain("Codex");
    }

    [Fact]
    public void Other_translation_overrides_still_apply()
    {
        var service = new LocalizationService(Overrides("en", "Str.Menu.Help", "Assistance"));

        service.GetStringFrom("en", "Str.Menu.Help").Should().Be("Assistance");
    }

    [Fact]
    public void A_shipped_translation_of_the_credits_is_kept()
    {
        var english = new LocalizationService().GetStringFrom("en", BrandText.UpstreamCreditsKey);

        new LocalizationService().GetStringFrom("de", BrandText.UpstreamCreditsKey).Should().NotBe(english);
    }
}
