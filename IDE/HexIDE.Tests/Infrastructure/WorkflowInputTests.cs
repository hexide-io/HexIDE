using System.Text.RegularExpressions;

namespace HexIDE.Tests.Infrastructure;

// GitHub substitutes every ${{ }} in a step's run: value before the shell parses it. So a value someone else chose,
// pasted there, becomes source code: a quote in it ends the string it sits in, and the rest runs as shell. publish.yml
// pasted its tag input that way in two scripts, in jobs holding contents: write (#5924). GitHub's guidance is to pass such
// a value through env: and read it as "$NAME", and these tests fail on a script that pastes one instead.
//
// Counted as someone else's: a dispatch's inputs; anything under github.event, which carries the titles, bodies, branch
// names and commit messages others write; github.head_ref; and an env: variable set from any of those, since
// ${{ env.NAME }} pastes it just the same. Not counted, because reading the file can't follow them: a variable a script
// writes to $GITHUB_ENV, and a step's or a job's outputs.
public partial class WorkflowInputTests
{
    internal sealed record Paste(int Line, string Expression);

    [GeneratedRegex(@"^ *(?:- +)?(?<key>run):(?:[ \t](?<value>.*))?$")]
    private static partial Regex RunKey();

    [GeneratedRegex(@"\$\{\{(?<expression>.*?)\}\}")]
    private static partial Regex Expression();

    [GeneratedRegex(@"\binputs\b|\bgithub\s*(?:\.\s*|\[\s*'\s*)(?:event|head_ref)\b")]
    private static partial Regex SomeoneElses();

    [GeneratedRegex(@"^ *(?:- +)?(?<name>[A-Za-z_][\w-]*) *:(?<value>.*)$")]
    private static partial Regex Assignment();

    [GeneratedRegex(@"\benv\s*(?:\.\s*|\[\s*'\s*)(?<name>[A-Za-z_][\w-]*)")]
    private static partial Regex EnvRead();

    // Each script's lines: the rest of the run: key's own line, then every line indented past the key, blank lines
    // included. The key's column, not a leading dash's, so a sibling key after "- run:" isn't counted as script.
    internal static IReadOnlyList<IReadOnlyList<(int Line, string Text)>> Scripts(string workflow)
    {
        var lines = workflow.ReplaceLineEndings("\n").Split('\n');
        var scripts = new List<IReadOnlyList<(int, string)>>();
        for (var i = 0; i < lines.Length; i++)
        {
            var run = RunKey().Match(lines[i]);
            if (!run.Success)
                continue;
            var column = run.Groups["key"].Index;
            var script = new List<(int, string)> { (i + 1, run.Groups["value"].Value) };
            while (i + 1 < lines.Length
                   && (lines[i + 1].Trim().Length == 0 || lines[i + 1].Length - lines[i + 1].TrimStart().Length > column))
            {
                i++;
                script.Add((i + 1, lines[i]));
            }
            scripts.Add(script);
        }
        return scripts;
    }

    internal static IReadOnlyList<Paste> Pasted(string workflow)
    {
        // Every key set from someone else's value. That includes with: keys, which only matters if env.<that name> is read.
        var carriers = workflow.ReplaceLineEndings("\n").Split('\n')
            .Select(line => Assignment().Match(line)).Where(match => match.Success)
            .Where(match => Expression().Matches(match.Groups["value"].Value)
                .Any(expression => SomeoneElses().IsMatch(expression.Groups["expression"].Value)))
            .Select(match => match.Groups["name"].Value).ToHashSet(StringComparer.Ordinal);

        return Scripts(workflow).SelectMany(script => script)
            .SelectMany(line => Expression().Matches(line.Text).Select(expression => (line.Line, expression)))
            .Where(paste => SomeoneElses().IsMatch(paste.expression.Groups["expression"].Value)
                            || EnvRead().Matches(paste.expression.Groups["expression"].Value)
                                .Any(read => carriers.Contains(read.Groups["name"].Value)))
            .Select(paste => new Paste(paste.Line, paste.expression.Value)).ToList();
    }

    [Fact]
    public void No_workflow_script_pastes_a_value_someone_else_chose()
    {
        var directory = Path.Combine(RepoTree.Root(), ".github", "workflows");
        var workflows = Directory.GetFiles(directory, "*.yml").Concat(Directory.GetFiles(directory, "*.yaml"))
            .ToDictionary(path => Path.GetFileName(path), path => File.ReadAllText(path));

        workflows.Should().ContainKeys("build.yml", "publish.yml");
        workflows.Should().OnlyContain(workflow => Scripts(workflow.Value).Count > 0,
            "every workflow runs a script, so one where none is found means the scan is broken");
        workflows.SelectMany(workflow => Pasted(workflow.Value).Select(paste => $"{workflow.Key}:{paste.Line}: {paste.Expression}"))
            .ToList().Should().BeEmpty("a value someone else chose reaches a script through env:, and is read there as \"$NAME\"");
    }

    [Theory]
    // Pasted, in each form a script takes and each way an expression can name the value.
    [InlineData("      - run: echo ${{ inputs.tag }}\n", "1")]
    [InlineData("        run: |\n          set -e\n          tag='${{ inputs.tag }}'\n", "3")]
    [InlineData("        run: >-\n          echo\n          ${{ github.event.inputs.tag }}\n", "3")]
    [InlineData("        run: echo hi\n          ${{ github.head_ref }}\n", "2")]
    [InlineData("        run: |\n          # ${{ inputs.tag }}\n", "2")]
    [InlineData("        run: echo ${{inputs.tag}} ${{ format('{0}', inputs.tag) }} ${{ toJSON(inputs) }} ${{ inputs['tag'] }}\n", "1,1,1,1")]
    [InlineData("        run: echo ${{ github.event.pull_request.title }} ${{ github['head_ref'] }}\n", "1,1")]
    [InlineData("        env:\n          TAG: ${{ inputs.tag }}\n        run: echo ${{ env.TAG }}\n", "3")]
    [InlineData("      - run: |\n          echo hi\n\n          echo ${{ inputs.tag }}\n", "4")]
    // Not pasted: read from env:, outside a script, or not someone else's.
    [InlineData("        env:\n          TAG: ${{ inputs.tag }}\n        run: echo \"$TAG\"\n", "")]
    [InlineData("      - run: |\n          echo \"$TAG\"\n        env:\n          TAG: ${{ inputs.tag }}\n", "")]
    [InlineData("        with:\n          tag_name: ${{ inputs.tag }}\n        run: echo ${{ matrix.rid }} ${{ env.SHORT_SHA }} ${{ github.event_name }}\n", "")]
    [InlineData("        run: |\n          echo hi\n      - name: Release ${{ inputs.tag }}\n        with:\n          name: ${{ inputs.tag }}\n", "")]
    public void The_scan_finds_a_pasted_value_in_every_form_a_script_takes(string workflow, string lines)
    {
        Pasted(workflow).Select(paste => paste.Line)
            .Should().Equal(lines.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse));
    }
}
