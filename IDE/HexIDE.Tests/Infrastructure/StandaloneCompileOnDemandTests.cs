namespace HexIDE.Tests.Infrastructure;

public class StandaloneCompileOnDemandTests
{
    [Fact]
    public void Standalone_source_does_not_opt_into_compile_on_demand()
    {
        var standalone = Path.Combine(RepoTree.Root(), "IDE", "HexIDE.Standalone");
        var files = Directory.EnumerateFiles(standalone, "*.cs", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(standalone, file))
            .Where(file => !file.Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj"))
            .ToArray();

        files.Should().NotBeEmpty();
        files.Where(file =>
        {
            var source = File.ReadAllText(Path.Combine(standalone, file));
            return source.Contains("RunAtF5ForCorpus", StringComparison.Ordinal)
                || source.Contains("compileOnDemand", StringComparison.Ordinal);
        }).Should().BeEmpty("made programs always parse the entire project before startup (#7204)");
    }
}
