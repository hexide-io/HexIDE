using System.Collections;
using System.Diagnostics;
using System.Text.RegularExpressions;
using HexIDE.AddinPacker;
using HexIDE.Addins;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.Addins;

/// <summary>
/// A publisher can build the packer in a release workflow of their own from a part of the tree, and its README names that part (#8182). A file that the packer newly
/// takes from anywhere else builds here and stops at the publisher's, so the packer is built from exactly what the README names.
/// </summary>
public sealed class PackerFromPartOfTheTreeTests : IDisposable
{
    private static readonly string Tree = RepoTree.Root();

    private readonly string _work = ResolvedTemp.CreateDirectory("packer-part-");

    public void Dispose() => Directory.Delete(_work, recursive: true);

    private static string[] Paths()
    {
        var readme = File.ReadAllText(Path.Combine(Tree, "IDE", "HexIDE.AddinPacker", "README.md")).ReplaceLineEndings("\n");
        var list = Regex.Matches(readme, @"(?m)^ +sparse-checkout: \|\n((?: +/\S+\n)+)");
        list.Should().ContainSingle("the list is in one place");
        return list[0].Groups[1].Value.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
    }

    // As git has them: neither what a build has left there, nor a private key that somebody keeps in the development chain's folder.
    private static IEnumerable<string> FilesOf(string path)
    {
        var full = Path.Combine(Tree, path.Trim('/'));
        if (!path.EndsWith('/'))
            return [full];
        return Directory.EnumerateFiles(full, "*", SearchOption.AllDirectories)
            .Where(file => !Path.GetRelativePath(full, file).Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj") && Path.GetExtension(file) != ".key");
    }

    [Fact]
    public async Task The_packer_builds_from_the_paths_its_readme_names_and_signs_a_package()
    {
        var part = Path.Combine(_work, "part");
        foreach (var path in Paths())
        {
            var files = FilesOf(path).ToList();
            files.Should().NotBeEmpty($"{path} is in the tree");
            foreach (var file in files)
            {
                var copy = Path.Combine(part, Path.GetRelativePath(Tree, file));
                Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
                File.Copy(file, copy);
            }
        }

        // The packages are there from this project's own build, and the audit is all that would ask the network.
        await Dotnet(part, "build", "IDE/HexIDE.AddinPacker/HexIDE.AddinPacker.csproj", "-c", "Release", "-o", Path.Combine(_work, "packer"),
            "-p:NuGetAudit=false", "--disable-build-servers", "-nologo", "-v", "quiet");

        var chain = Path.Combine(_work, "chain");
        PackageSigner.GenerateDevTrust(chain);
        var source = Directory.CreateDirectory(Path.Combine(_work, "source")).FullName;
        File.WriteAllBytes(Path.Combine(source, "test.dll"), [1]);
        var package = Path.Combine(_work, "package");
        await Dotnet(_work, Path.Combine(_work, "packer", "HexIDE.AddinPacker.dll"), "pack", "--src", source, "--out", package, "--id", "test", "--title", "Test",
            "--version", "1.0", "--entry", "test.dll", "--trust", chain);

        PackageVerification.Verify(package, File.ReadAllText(Path.Combine(chain, "hexide-root.pub"))).IsVerified.Should().BeTrue();
    }

    private static async Task Dotnet(string folder, params string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet", arguments) { WorkingDirectory = folder, RedirectStandardOutput = true, RedirectStandardError = true };
        // What the build that runs these tests has set is its own.
        foreach (DictionaryEntry variable in Environment.GetEnvironmentVariables())
            if (variable.Key is string name && name.StartsWith("MSBUILD", StringComparison.OrdinalIgnoreCase))
                start.Environment.Remove(name);
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var error = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        process.ExitCode.Should().Be(0, $"dotnet {arguments[0]} said: {await output}{await error}");
    }
}
