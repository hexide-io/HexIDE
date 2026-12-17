using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.Corpus;

public class ProjectCorpusSmokeTests
{
    private static string RepositoryRoot() => RepoTree.Root();

    internal static IEnumerable<string> AdditionalRoots(string? corpus, string? templates)
    {
        if (!string.IsNullOrWhiteSpace(corpus))
            foreach (var root in corpus.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                yield return root;
        if (!string.IsNullOrWhiteSpace(templates)) yield return templates;
    }

    internal static int ParseWindowSeconds(string variable, string? value, int defaultSeconds)
    {
        if (string.IsNullOrWhiteSpace(value)) return defaultSeconds;
        if (value.All(char.IsAsciiDigit) && int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
            && seconds > 0)
            return seconds;
        throw new InvalidOperationException($"{variable} must be a positive whole number in seconds. Received '{value}'.");
    }

    internal static SortedDictionary<string, int> RunStatusCounts(IEnumerable<ProjectSmokeResult> results)
    {
        var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var result in results)
            counts[result.Run.Status] = counts.GetValueOrDefault(result.Run.Status) + 1;
        return counts;
    }

    [Fact]
    public void Optional_corpus_and_template_roots_are_both_included()
    {
        AdditionalRoots("first; second;; ", "templates").Should().Equal("first", "second", "templates");
        AdditionalRoots(null, null).Should().BeEmpty();
    }

    [Theory]
    [InlineData(null, 30)]
    [InlineData("", 30)]
    [InlineData("   ", 30)]
    [InlineData("45", 45)]
    public void Blank_windows_use_the_default_and_digits_set_the_window(string? value, int expected)
    {
        ParseWindowSeconds("HEXIDE_SMOKE_SHOW_SECONDS", value, 30).Should().Be(expected);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("1.5")]
    [InlineData("abc")]
    [InlineData("4 5")]
    [InlineData("+5")]
    [InlineData(" 45 ")]
    [InlineData("2147483648")]
    public void Invalid_windows_name_the_variable_and_value(string value)
    {
        const string variable = "HEXIDE_SMOKE_SHOW_SECONDS";
        var parse = () => ParseWindowSeconds(variable, value, 30);
        parse.Should().Throw<InvalidOperationException>().WithMessage($"*{variable}*'{value}'*");
    }

    [Fact]
    public void Run_status_counts_are_in_ordinal_order()
    {
        ProjectSmokeResult[] results =
        [
            new("first", true, "identical", [], null) { Run = new("did not show") },
            new("second", true, "identical", [], null) { Run = new("Sub Main did not start") },
            new("third", true, "identical", [], null) { Run = new("did not show") },
            new("fourth", true, "identical", [], null) { Run = new("still loading") }
        ];

        var counts = RunStatusCounts(results);
        counts.Keys.Should().Equal("Sub Main did not start", "did not show", "still loading");
        counts["Sub Main did not start"].Should().Be(1);
        counts["did not show"].Should().Be(2);
        counts["still loading"].Should().Be(1);
    }

    [Fact]
    public void Repository_root_requires_both_project_trees_despite_a_nearer_corpus_directory()
    {
        var decoy = Path.Join(AppContext.BaseDirectory, "corpus");
        var existed = Directory.Exists(decoy);
        Directory.CreateDirectory(decoy);
        try
        {
            var repo = RepositoryRoot();
            Directory.Exists(Path.Join(repo, "IDE")).Should().BeTrue();
            Directory.Exists(Path.Join(repo, "LspServer")).Should().BeTrue();
        }
        finally
        {
            if (!existed) Directory.Delete(decoy);
        }
    }

    /// <summary>The corpus every project check runs over: the repository's own, and any the environment adds.</summary>
    internal static List<string> Roots()
    {
        var repo = RepositoryRoot();
        var roots = new List<string>
        {
            Path.Join(repo, "demo"),
            Path.Join(repo, "corpus", "designer"),
            Path.Join(repo, "corpus", "member-attributes", "round-trip"),
            Path.Join(repo, "corpus", "inbox-controls", "saved")
        };
        roots.AddRange(Directory.EnumerateDirectories(Path.Join(repo, "corpus", "member-attributes", "evidence"),
            "saved*", SearchOption.AllDirectories));
        roots.AddRange(AdditionalRoots(Environment.GetEnvironmentVariable("HEXIDE_ROUNDTRIP_CORPUS"),
            Environment.GetEnvironmentVariable("VB6_TEMPLATES")));
        return roots;
    }

    [Fact]
    public async Task Every_corpus_project_opens_saves_runs_for_three_seconds_and_makes_or_refuses()
    {
        var startupSeconds = WindowSeconds("HEXIDE_SMOKE_STARTUP_SECONDS", ProjectSmokeRunner.StartupSeconds);
        var showSeconds = WindowSeconds("HEXIDE_SMOKE_SHOW_SECONDS", ProjectSmokeRunner.ShowSeconds);
        var timerSeconds = WindowSeconds("HEXIDE_SMOKE_TIMER_SECONDS", ProjectSmokeRunner.TimerSeconds);
        var roots = Roots();
        var evidence = Path.Join(AppContext.BaseDirectory, "TestResults", "project-smoke-evidence");
        if (Directory.Exists(evidence)) Directory.Delete(evidence, true);
        var results = new List<ProjectSmokeResult>();
        foreach (var root in roots.Distinct(StringComparer.Ordinal))
        {
            Directory.Exists(root).Should().BeTrue("a configured corpus must exist: " + root);
            foreach (var project in ProjectSmokeHarness.Discover([root]))
                results.Add(await ProjectSmokeHarness.Check(root, project, ProjectSmokeService.OpenInCopy,
                    Path.Join(evidence, results.Count.ToString()),
                    run: path => ProjectSmokeRunner.RunCorpus(path, startupSeconds, showSeconds, timerSeconds),
                    make: path => ProjectSmokeService.Make(path)));
        }
        var report = Path.Join(AppContext.BaseDirectory, "TestResults", "hexide-project-smoke-report.json");
        Directory.CreateDirectory(Path.GetDirectoryName(report)!);
        File.WriteAllText(report, JsonSerializer.Serialize(results.Select((result, index) => new
        {
            result.Project, result.Opened, result.Save, result.Run, result.Make, result.Differences, result.Normalisations,
            Evidence = Path.Join("project-smoke-evidence", index.ToString()),
            Crash = result.Crash?.ToString(), result.Failed
        }), new JsonSerializerOptions { WriteIndented = true }));
        var summary = Path.Join(Path.GetDirectoryName(report)!, "hexide-project-smoke-summary.json");
        File.WriteAllText(summary, JsonSerializer.Serialize(RunStatusCounts(results), new JsonSerializerOptions { WriteIndented = true }));
        results.Should().NotBeEmpty("an empty corpus proves nothing");
        results.Where(result => result.Failed).Select(result => result.Project + ": " +
            (result.Crash?.ToString() ?? string.Join(", ", result.Differences))
            + (result.Run.Failed ? DescribeRunFailure(result.Run) : "")
            + (result.Make.Failed ? "\nMake: " + result.Make.Detail : ""))
            .Should().BeEmpty("see " + report);

        static int WindowSeconds(string variable, int defaultSeconds) =>
            ParseWindowSeconds(variable, Environment.GetEnvironmentVariable(variable), defaultSeconds);
    }

    private static string DescribeRunFailure(SmokeStage run)
    {
        var lines = new List<string> { "", "Run: " + run.Detail };
        if (run.Deferred is { } deferred)
            lines.AddRange(deferred.Select(item => $"  {item.Module}.{item.Member}, line {item.ErrorLine}: {item.Message}"));
        if (run.MadeProgram is { } made)
            lines.Add("Made program: " + made.Status + (string.IsNullOrEmpty(made.Detail) ? "" : "; " + made.Detail));
        return string.Join("\n", lines);
    }
}
