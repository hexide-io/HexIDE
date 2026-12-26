using System.Security.Cryptography;
using HexIDE.AddinPacker;
using HexIDE.Addins;
using HexIDE.PackageFormat;
using HexIDE.Tests.Addins;

namespace HexIDE.Tests.PackageFormat;

/// <summary><c>pack-package</c> makes a <c>.hexpkg</c> HexIDE takes, or writes nothing (#1208, the package format's A8).</summary>
public sealed class PackagePackerTests : IDisposable
{
    private readonly string work = Directory.CreateTempSubdirectory("package-packer-").FullName;
    private readonly string source, trust, output;

    public PackagePackerTests()
    {
        (source, trust, output) = (Path.Combine(work, "src"), Path.Combine(work, "trust"), Path.Combine(work, "out", "acme.hexpkg"));
        Directory.CreateDirectory(Path.Combine(source, "themes"));
        File.WriteAllBytes(Path.Combine(source, "themes", "dark.json"), Package.Dark);
        File.WriteAllText(Path.Combine(source, "vim.json"), """{ "keys": [] }""");
    }

    public void Dispose() => Directory.Delete(work, true);

    private PackageRequest Request(string id = "local.themes", string? trustDir = null, string? key = null, string[]? themes = null, string? outFile = null,
        string version = "1.2.0") => new()
    {
        SrcDir = source, OutFile = outFile ?? output, Id = id, Title = "Acme's themes", Version = version, MinHexideVersion = "0.12.0",
        Themes = themes ?? ["themes/dark.json"], Keymaps = ["vim.json"], TrustDir = trustDir, KeyFile = key,
    };

    private void Refuses(PackageRequest request, string why)
    {
        FluentActions.Invoking(() => PackagePacker.Pack(request)).Should().Throw<Exception>().WithMessage($"*{why}*").WithMessage("*Nothing was packed.");
        File.Exists(output).Should().BeFalse("a refusal writes nothing");
        Directory.Exists(Path.GetDirectoryName(output)).Should().BeFalse();
    }

    private static VerifiedPackage Read(string file, string root = "", string? firstParty = null)
    {
        using var archive = File.OpenRead(file);
        return PackageArchive.Read(archive, root, firstParty, new Version(1, 0, 0, 0), (_, _) => null);
    }

    [Fact]
    public void An_unsigned_package_holds_each_file_named_under_an_id_from_its_name()
    {
        PackagePacker.Pack(Request());

        var package = Read(output);
        package.Chain.Should().BeNull();
        package.Manifest.Contributions.Should().Equal(
            new PackageContribution("dark", PackageContributionKind.Theme, "themes/dark.json"),
            new PackageContribution("vim", PackageContributionKind.Keymap, "vim.json"));
        package.Files["themes/dark.json"].Should().Equal(Package.Dark);
        package.Manifest.MinHexideVersion.Should().Be("0.12.0");
    }

    [Fact]
    public void The_same_files_make_the_same_package()
    {
        var second = Path.Combine(work, "second.hexpkg");
        PackagePacker.Pack(Request());
        File.SetLastWriteTimeUtc(Path.Combine(source, "themes", "dark.json"), new DateTime(2020, 5, 5, 5, 5, 5, DateTimeKind.Utc));
        PackagePacker.Pack(Request(outFile: second));

        File.ReadAllBytes(second).Should().Equal(File.ReadAllBytes(output));
    }

    [Fact]
    public void A_signed_package_carries_its_whole_chain()
    {
        PackageSigner.GenerateDevTrust(trust);

        PackagePacker.Pack(Request("hexide.themes", trust));

        var package = Read(output, File.ReadAllText(Path.Combine(trust, "hexide-root.pub")).Trim(), File.ReadAllText(Path.Combine(trust, "hexide-firstparty.pub")).Trim());
        package.Chain!.IsFirstParty.Should().BeTrue();
        package.Envelope.Should().HaveCount(7);
        File.ReadAllBytes(output).AsSpan().IndexOf("PRIVATE"u8).Should().Be(-1);
    }

    [Fact]
    public void A_package_HexIDE_would_refuse_isnt_written()
    {
        PackageSigner.GenerateDevTrust(trust);

        Refuses(Request("acme.themes"), "HexIDE would refuse this package: nobody has signed it");
        Refuses(Request("acme.themes", trust), "HexIDE would refuse this package");
        Refuses(Request(version: "1.2"), "version");
    }

    [Fact]
    public void Files_that_cant_go_in_are_refused()
    {
        Refuses(Request(themes: ["../trust/firstparty.key"]), "a package can't hold '../trust/firstparty.key'");
        Refuses(Request(themes: [@"C:\dark.json"]), "a package can't hold 'C:/dark.json'");
        Refuses(Request(outFile: Path.ChangeExtension(output, ".zip")), "--out names a .hexpkg file");
        Refuses(Request(key: "some.key"), "there's no --trust");
    }

    [Fact]
    public void The_publishers_key_is_never_packed()
    {
        PackageSigner.GenerateDevTrust(trust);
        File.Copy(Path.Combine(trust, "firstparty.key"), Path.Combine(source, "themes", "spare.json"));

        Refuses(Request("hexide.themes", trust, themes: ["themes/spare.json"]), "holds, your private key");
    }

    // Nothing else in the packer looks inside a file of an unsigned package.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void No_private_key_is_packed_signed_or_not(bool pem)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        File.WriteAllText(Path.Combine(source, "themes", "mine.json"), pem ? key.ExportPkcs8PrivateKeyPem() : PackageCrypto.ExportPrivateKey(key) + "\n");

        Refuses(Request(themes: ["themes/mine.json"]), "'themes/mine.json' is a private key");
        PackageSigner.GenerateDevTrust(trust);
        Refuses(Request("hexide.themes", trust, themes: ["themes/mine.json"]), "'themes/mine.json' is a private key");
    }

    [Fact]
    public void A_file_that_is_there_already_is_left_alone()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        File.WriteAllText(output, "mine");

        FluentActions.Invoking(() => PackagePacker.Pack(Request())).Should().Throw<InvalidOperationException>().WithMessage("*is there already*");

        File.ReadAllText(output).Should().Be("mine");
    }

    [Theory]
    [InlineData("--entry", "x.dll", "pack-package doesn't take --entry")]
    [InlineData("--id", "local.b", "pack-package takes --id once")]
    [InlineData("--theme", null, "pack-package takes only --option value pairs")]
    public void An_option_it_doesnt_know_or_takes_once_is_refused(string option, string? value, string why)
    {
        string[] args = ["pack-package", "--src", source, "--theme", "themes/dark.json", "--id", "local.themes", "--title", "T", "--version", "1.0.0",
            "--min-hexide-version", "0.12.0", "--out", output, option, .. value is null ? Array.Empty<string>() : [value]];

        var (exitCode, _, error) = PackerCliRefusalTests.RunPacker(work, args);

        exitCode.Should().Be(1);
        error.Should().Contain(why);
        File.Exists(output).Should().BeFalse();
    }

    [Fact]
    public void The_command_line_packs_one()
    {
        var (exitCode, said, error) = PackerCliRefusalTests.RunPacker(work, "pack-package", "--src", source, "--theme", "themes/dark.json", "--keymap", "vim.json",
            "--id", "local.themes", "--title", "T", "--version", "1.0.0", "--min-hexide-version", "0.12.0", "--out", output);

        error.Should().BeEmpty();
        exitCode.Should().Be(0);
        said.Should().Contain("Packed 'local.themes'").And.Contain("2 file(s), unsigned");
        Read(output).Manifest.Contributions.Should().HaveCount(2);
    }
}
