using System.Text.RegularExpressions;
using AwesomeAssertions.Execution;

namespace HexIDE.Tests.Infrastructure;

public class PublicApiOrderTests
{
    private const string NullableDirective = "#nullable enable";

    [Fact]
    public void PublicApiFilesAreInOrdinalOrder()
    {
        var root = RepoTree.Root();
        var core = Path.Combine(root, "IDE", "HexIDE.Core");
        var files = Directory.GetFiles(Path.Combine(root, "IDE"), "PublicAPI*.txt", SearchOption.AllDirectories);
        files.Should().Contain([
            Path.Combine(core, "PublicAPI.Shipped.txt"),
            Path.Combine(core, "PublicAPI.Unshipped.txt"),
            Path.Combine(core, "PublicAPI.Debug", "PublicAPI.Shipped.txt")
        ]);

        var problems = files.Order(StringComparer.Ordinal)
            .Select(file => OrderProblem(root, file))
            .OfType<string>()
            .ToArray();
        AssertionChain.GetOrCreate().ForCondition(problems.Length == 0).FailWith(
            $"PublicAPI files must be in ordinal order.{Environment.NewLine}{string.Join(Environment.NewLine, problems)}");
    }

    [Theory]
    [InlineData(new[] { NullableDirective, "HexIDE.Z", "HexIDE.A" }, "3: \"HexIDE.A\" sorts before \"HexIDE.Z\"")]
    [InlineData(new[] { NullableDirective, "HexIDE.a", "HexIDE.B" }, "3: \"HexIDE.B\" sorts before \"HexIDE.a\"")]
    [InlineData(new[] { NullableDirective, " " }, "2: blank line")]
    [InlineData(new[] { NullableDirective, "HexIDE.A", "HexIDE.A" }, "3: repeated line \"HexIDE.A\"")]
    [InlineData(new[] { NullableDirective, NullableDirective }, "2: repeated line \"#nullable enable\"")]
    [InlineData(new[] { "HexIDE.A" }, "1: expected \"#nullable enable\", found \"HexIDE.A\"")]
    public void ReportsTheFirstInvalidLine(string[] lines, string expected)
    {
        var root = RepoTree.Root();
        var directory = Path.Combine(root, "artifacts", "public-api-order-tests", Guid.NewGuid().ToString("N"));
        var file = Path.Combine(directory, "PublicAPI.Unshipped.txt");
        Directory.CreateDirectory(directory);
        try
        {
            File.WriteAllLines(file, lines);
            OrderProblem(root, file).Should().Contain($"PublicAPI.Unshipped.txt:{expected}")
                .And.Contain("[StringComparer]::Ordinal");
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    private static string? OrderProblem(string root, string file)
    {
        var lines = File.ReadAllLines(file);
        var header = lines.FirstOrDefault();
        if (header != NullableDirective)
            return Problem(1, $"expected \"{NullableDirective}\", found \"{header}\"");

        for (var i = 1; i < lines.Length; i++)
        {
            var line = lines[i];
            if (string.IsNullOrWhiteSpace(line))
                return Problem(i + 1, "blank line");
            if (line == NullableDirective || (i > 1 && line == lines[i - 1]))
                return Problem(i + 1, $"repeated line \"{line}\"");
            if (i > 1 && string.CompareOrdinal(line, lines[i - 1]) < 0)
                return Problem(i + 1, $"\"{line}\" sorts before \"{lines[i - 1]}\"");
        }

        return null;

        string Problem(int line, string detail)
        {
            var relative = Path.GetRelativePath(root, file).Replace(Path.DirectorySeparatorChar, '/');
            // PowerShell also treats typographic single quotes as delimiters.
            var quotedPath = Regex.Replace(relative, @"['\u2018-\u201B]", "$0$0");
            return $"""
                {relative}:{line}: {detail}
                To sort the entries, run this command in PowerShell from the repository root.
                $path = (Resolve-Path -LiteralPath '{quotedPath}').ProviderPath; $lines = [IO.File]::ReadAllLines($path); [Array]::Sort($lines, 1, ($lines.Length - 1), [StringComparer]::Ordinal); [IO.File]::WriteAllLines($path, $lines)
                """;
        }
    }
}
