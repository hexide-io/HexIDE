using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using HexIDE.VbLspServer;

namespace HexIDE.VbLspServer.Tests;

/// <summary>
/// Whether the bundled server's grammar accepts a WHOLE VB6 file — header and designer block included —
/// and not only the body the IDE's code window shows today.
///
/// <para>
/// The other half of this measurement lives in <c>HexIDE.Runtime.Tests/WholeFileGrammarTests.cs</c>, and
/// the duplication is deliberate: the two halves carry two grammars and do not reference each other, so a
/// shared harness would either merge them or make one half depend on the other. Both ask the same question
/// for hexide-io/HexIDE#273 — does prepending what load splits off introduce an error the body alone did
/// not have — and both classify the same three ways: an error in the prefix, an error that leaks into the
/// body only when the prefix is in front of it, and a body that already fails on its own.
/// </para>
/// </summary>
public class WholeFileGrammarTests
{
    private static readonly string ReportPath =
        Path.Join(AppContext.BaseDirectory, "hexide-whole-file-grammar-lsp.txt");

    /// <summary>A report line's tail: the stage that produced the whole file's tree, the parse's wall-clock time and how
    /// it ended, tab-separated so a script can read the three columns after the line's own text.</summary>
    internal static string ParseTiming(ParseReport parse, TimeSpan elapsed) =>
        "\t" + parse.Prediction + "\t" + elapsed.TotalMilliseconds.ToString("0", CultureInfo.InvariantCulture) + " ms\t"
        + parse.Outcome;

    /// <summary>The report header's line of totals: how many whole files each stage answered, and the time they took.</summary>
    internal static string ParseTotals(IReadOnlyDictionary<ParsePrediction, int> predictions, TimeSpan parseTime) =>
        string.Join(", ", predictions.Select(p => p.Value + " by " + p.Key)) + "; whole-file parses took "
        + parseTime.TotalMilliseconds.ToString("0", CultureInfo.InvariantCulture) + " ms in all";

    [Fact]
    public void A_report_line_ends_with_the_stage_the_time_and_the_outcome()
    {
        var parse = new ParseReport();
        VbDiagnosticsProvider.GetDiagnosticsAndTreeIncludingProtectedLines("Sub A()\r\nEnd Sub\r\n", parse);

        parse.Prediction.Should().Be(ParsePrediction.Sll, "the whole-file entry point fills in the report it is given");
        ParseTiming(parse, TimeSpan.FromMilliseconds(12.4)).Should().Be("\tSll\t12 ms\tParsed");
        ParseTotals(new SortedDictionary<ParsePrediction, int> { [ParsePrediction.Sll] = 3, [ParsePrediction.Ll] = 1 },
                TimeSpan.FromMilliseconds(40))
            .Should().Be("3 by Sll, 1 by Ll; whole-file parses took 40 ms in all");
    }

    [Fact]
    public void ReportIsBesideTestAssembly()
    {
        ReportPath.Should().Be(Path.Join(AppContext.BaseDirectory, "hexide-whole-file-grammar-lsp.txt"));
    }

    private static readonly string[] Extensions = [".frm", ".cls", ".bas", ".ctl", ".pag"];

    /// <summary>
    /// Bodies that already fail, and why. Only the corpus this repository owns is held to this: the VB6
    /// template tree is on some machines and not others, so a list naming its files would pass or fail by
    /// accident of who ran it. What is in the tree is everywhere, CI included, which is what makes it
    /// assertable.
    /// </summary>
    private static readonly Dictionary<string, string> KnownBodyFailures = new(StringComparer.OrdinalIgnoreCase)
    {
        ["TideTable.bas"] = "spring-tide carries a deliberate syntax error — the demo exists to show a "
                          + "foreign server's diagnostics in HexIDE's editor (demo/README.md).",
    };

    private static IEnumerable<string> CorpusRoots(Func<string, string?>? findRoot = null)
    {
        findRoot ??= FindUpwards;
        var env = Environment.GetEnvironmentVariable("HEXIDE_ROUNDTRIP_CORPUS");
        if (!string.IsNullOrWhiteSpace(env))
            foreach (var p in env.Split(';', StringSplitOptions.RemoveEmptyEntries))
                if (Directory.Exists(p)) yield return p;

        var vb98 = Environment.GetEnvironmentVariable("VB6_TEMPLATES")
                   ?? @"C:\Program Files (x86)\Microsoft Visual Studio\VB98\Template";
        if (Directory.Exists(vb98)) yield return vb98;

        var demo = findRoot("demo");
        demo.Should().NotBeNull("demo/ ships with the repository");
        yield return demo!;

        // The only .ctl and .pag this repository owns. Everything else with those extensions lives in a
        // VB6 install, which CI does not have — see corpus/designer/README.md.
        var designer = findRoot(Path.Join("corpus", "designer"));
        designer.Should().NotBeNull("corpus/designer ships with the repository");
        yield return designer!;

        // The only files that carry members' attribute lines, as VB6's own IDE writes them, so the only ones that
        // hand the grammar an Attribute statement below the header (#273 task 4.6).
        foreach (var root in MemberAttributeCorpus())
            yield return root;
    }

    /// <summary>
    /// <c>corpus/member-attributes</c>' round-trip half, and the output VB6 saved for each hand-written project of its
    /// evidence half: every file there that VB6 wrote. Not the hand-written inputs, one of which declares what VB6
    /// itself rejects. Required, like the other repository roots: the folder ships with the
    /// repository, and a lane that lost it would pass on the rest without a word.
    /// </summary>
    private static IEnumerable<string> MemberAttributeCorpus()
    {
        var root = FindUpwards(Path.Join("corpus", "member-attributes"));
        root.Should().NotBeNull("corpus/member-attributes ships with the repository");
        var roundTrip = Path.Join(root!, "round-trip");
        Directory.Exists(roundTrip).Should().BeTrue("its round-trip half is the lane's proof");
        yield return roundTrip;
        foreach (var saved in Directory.EnumerateDirectories(Path.Join(root!, "evidence"), "saved*", SearchOption.AllDirectories)
                     .Order(StringComparer.Ordinal))
            yield return saved;
    }

    [Theory]
    [InlineData("demo")]
    [InlineData("corpus/designer")]
    public void MissingRepositoryRootFailsTheLane(string missing)
    {
        string? FindRoot(string relative) => relative.Replace('\\', '/') == missing ? null : FindUpwards(relative);
        Action enumerate = () => CorpusRoots(FindRoot).ToList();

        enumerate.Should().Throw<Exception>().WithMessage("*" + missing + "*ships with the repository*");
    }

    private static string? FindUpwards(string folderName)
    {
        var candidate = Path.Join(RepoTree.Root(), folderName);
        return Directory.Exists(candidate) ? candidate : null;
    }

    private static IReadOnlyList<string> CorpusFiles()
    {
        var files = new List<string>();
        foreach (var root in CorpusRoots())
            foreach (var ext in Extensions)
                files.AddRange(Directory.EnumerateFiles(root, "*" + ext, SearchOption.AllDirectories));
        return files.Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
    }

    [Fact]
    public void WholeFileWithAccentedIdentifiersParses()
    {
        var source = """
            Attribute VB_Name = "Tally"
            Option Explicit

            Public Sub Zähle()
                Dim Bär As Long
                Bär = 1
            End Sub
            """.ReplaceLineEndings("\r\n") + "\r\n";

        var encodings = new[] { new UTF8Encoding(true), CodePagesEncodingProvider.Instance.GetEncoding(1252)! };
        foreach (var encoding in encodings)
        {
            byte[] bytes = [.. encoding.GetPreamble(), .. encoding.GetBytes(source)];
            var (diagnostics, tree) = VbDiagnosticsProvider.GetDiagnosticsAndTreeIncludingProtectedLines(DecodeSource(bytes, 1252));

            tree.Should().NotBeNull("a null tree would make an empty diagnostic list meaningless");
            diagnostics.Should().BeEmpty($"{encoding.WebName} source should parse, but reported "
                + string.Join(", ", diagnostics.Select(d => $"line {d.Range.Start.Line + 1} ({d.Message})")));
        }
    }

    // VB6 SP6 builds the one-band form without a load log (#6544).
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void IndexedDesignerBandPropertiesParse(int bandCount)
    {
        var secondBand = bandCount == 2 ? "\n      _Band(1).Cols   =   2" : "";
        var source = $$"""
            VERSION 5.00
            Object = "{0ECD9B60-23AA-11D0-B351-00A0C9055D8E}#6.0#0"; "MSHFLXGD.OCX"
            Begin VB.Form Form1
               Begin MSHierarchicalFlexGridLib.MSHFlexGrid Grid1
                  _NumberOfBands  =   {{bandCount}}
                  _Band(0).Cols   =   2{{secondBand}}
               End
            End
            Attribute VB_Name = "Form1"
            """.ReplaceLineEndings("\r\n") + "\r\n";

        var (diagnostics, tree) = VbDiagnosticsProvider.GetDiagnosticsAndTreeIncludingProtectedLines(source);

        tree.Should().NotBeNull();
        diagnostics.Should().BeEmpty("the whole form should parse, but reported "
            + string.Join(", ", diagnostics.Select(d => $"line {d.Range.Start.Line + 1} ({d.Message})")));
    }

    [Fact]
    public void WholeFilesParseThroughTheServerGrammar()
    {
        var files = CorpusFiles();
        files.Should().NotBeEmpty("the corpus is the whole proof — an empty one passes vacuously");

        var report = new StringBuilder();
        var blocking = new List<string>();
        var preExisting = new List<string>();
        var newRepoFailures = new List<string>();
        var counts = new SortedDictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var predictions = new SortedDictionary<ParsePrediction, int>();
        var parseTime = TimeSpan.Zero;
        var ownedRoots = new[] { FindUpwards("demo"), FindUpwards(Path.Join("corpus", "designer")) }
            .Select(r => r!).Concat(MemberAttributeCorpus()).ToList();

        foreach (var path in files)
        {
            var ext = Path.GetExtension(path);
            counts[ext] = counts.TryGetValue(ext, out var n) ? n + 1 : 1;

            var whole = DecodeSource(File.ReadAllBytes(path));
            var prefixLines = PrefixLineCount(path, whole);

            // Which prediction stage answered and what the whole file's parse took go at the end of each line, so a run
            // over a corpus can compare two builds file by file (#6212).
            var parse = new ParseReport();
            var started = Stopwatch.GetTimestamp();
            var (wholeDiagnostics, wholeTree) = VbDiagnosticsProvider.GetDiagnosticsAndTreeIncludingProtectedLines(whole, parse);
            var elapsed = Stopwatch.GetElapsedTime(started);
            parseTime += elapsed;
            predictions[parse.Prediction] = predictions.TryGetValue(parse.Prediction, out var seen) ? seen + 1 : 1;
            var timing = ParseTiming(parse, elapsed);
            wholeTree.Should().NotBeNull("a null tree would make an empty diagnostic list meaningless: " + path);

            if (wholeDiagnostics.Count == 0)
            {
                report.AppendLine("ok         " + path + timing);
                continue;
            }

            var body = string.Join("\r\n", SplitLines(whole).Skip(prefixLines));
            var (bodyDiagnostics, _) = VbDiagnosticsProvider.GetDiagnosticsAndTreeIncludingProtectedLines(body);
            if (bodyDiagnostics.Count > 0)
            {
                var note = "body line " + (bodyDiagnostics[0].Range.Start.Line + 1) + ": " + bodyDiagnostics[0].Message;
                preExisting.Add(path + "\n    " + note);
                report.AppendLine("pre-exist  " + path + " — " + note + timing);
                if (ownedRoots.Any(r => path.StartsWith(r, StringComparison.OrdinalIgnoreCase))
                    && !KnownBodyFailures.ContainsKey(Path.GetFileName(path)))
                    newRepoFailures.Add(path + "\n    " + note);
                continue;
            }

            var first = wholeDiagnostics[0];
            var line = first.Range.Start.Line + 1;
            var where = line <= prefixLines ? "in the prefix" : "leaked into the body";
            blocking.Add(path + "\n    whole line " + line + " (" + where + ", prefix is " + prefixLines
                         + " lines): " + first.Message);
            report.AppendLine("BLOCKING   " + path + " — whole line " + line + " " + where + ": " + first.Message + timing);
        }

        var counted = string.Join(", ", counts.Select(c => c.Value + " " + c.Key));
        var header = files.Count + " files: " + counted + "\n"
                     + blocking.Count + " blocking, " + preExisting.Count + " pre-existing body failures\n"
                     + ParseTotals(predictions, parseTime) + "\n\n";
        File.WriteAllText(ReportPath, header + report);

        blocking.Should().BeEmpty(
            "putting a file's own header in front of its body must not introduce a diagnostic the body "
            + "alone did not have (report: " + ReportPath + ").\n" + string.Join("\n", blocking));

        newRepoFailures.Should().BeEmpty(
            "a file in this repository whose body this grammar cannot parse is a grammar gap — add it to "
            + nameof(KnownBodyFailures) + " with an issue number once it is filed, or fix it.\n"
            + string.Join("\n", newRepoFailures));
    }

    // Re-derived from Vb6TextFile.ReadDocument (IDE/HexIDE.Core/IDE/Vb6TextFile.cs) for a fresh read
    // without a project encoding. Unmarked non-ASCII bytes that form valid UTF-8 with all characters
    // through U+00FF go through ANSI.
    private static string DecodeSource(byte[] bytes, int? codePage = null)
    {
        ReadOnlySpan<byte> bom = [0xEF, 0xBB, 0xBF];
        var marked = bytes.AsSpan().StartsWith(bom);
        var content = bytes.AsSpan(marked ? bom.Length : 0);
        var utf8 = new UTF8Encoding(false, true);
        var text = TryDecode(content, utf8);
        if (text is not null && (marked || text.Any(c => c > '\u00FF')))
            return text;

        var page = codePage ?? (OperatingSystem.IsWindows()
            ? CodePagesEncodingProvider.Instance.GetEncoding(0)?.CodePage ?? 1252
            : 1252);
        var ansi = page == 65001 ? utf8 : CodePagesEncodingProvider.Instance.GetEncoding(
            page, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback)
            ?? Encoding.GetEncoding(page, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
        return TryDecode(content, ansi) ?? Encoding.Latin1.GetString(content);

        static string? TryDecode(ReadOnlySpan<byte> source, Encoding encoding)
        {
            try
            {
                return encoding.GetString(source);
            }
            catch (DecoderFallbackException)
            {
                return null;
            }
        }
    }

    private static string[] SplitLines(string text) => text.Replace("\r\n", "\n").Split('\n');

    /// <summary>
    /// How many lines the IDE keeps out of the code window today.
    ///
    /// <para>
    /// Re-derived here rather than shared, because the IDE's splitters (<c>ModuleFileFormat.SplitHeader</c>
    /// and <c>VbFrmFormatDeserializer</c>) are in the other half of the monorepo and the server does not
    /// reference it. It is a boundary count only — nothing downstream depends on it beyond deciding which
    /// side of the file a diagnostic landed on — so an approximation that follows the same rules is enough,
    /// and a divergence between the two would show up as a misreported side rather than a missed error.
    /// </para>
    /// </summary>
    private static int PrefixLineCount(string path, string whole)
    {
        var lines = SplitLines(whole);
        var ext = Path.GetExtension(path);
        var i = 0;

        if (ext.Equals(".frm", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".ctl", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".pag", StringComparison.OrdinalIgnoreCase))
        {
            // Down to the root designer End. BeginProperty/EndProperty are their own tokens and do not
            // change the Begin depth.
            var depth = 0;
            var started = false;
            for (; i < lines.Length; i++)
            {
                var t = lines[i].Trim();
                if (t.StartsWith("Begin ", StringComparison.OrdinalIgnoreCase))
                {
                    depth++;
                    started = true;
                }
                else if (t.Equals("End", StringComparison.OrdinalIgnoreCase))
                {
                    depth--;
                    if (started && depth == 0) { i++; break; }
                }
            }
            return started ? i : 0;
        }

        if (ext.Equals(".cls", StringComparison.OrdinalIgnoreCase)
            && i < lines.Length
            && lines[i].TrimStart().StartsWith("VERSION", StringComparison.OrdinalIgnoreCase)
            && lines[i].Contains("CLASS", StringComparison.OrdinalIgnoreCase))
        {
            i++;
            if (i < lines.Length && lines[i].Trim().Equals("BEGIN", StringComparison.OrdinalIgnoreCase))
            {
                i++;
                while (i < lines.Length && !lines[i].Trim().Equals("END", StringComparison.OrdinalIgnoreCase)) i++;
                if (i < lines.Length) i++;
            }
        }

        while (i < lines.Length && lines[i].TrimStart().StartsWith("Attribute ", StringComparison.OrdinalIgnoreCase))
            i++;

        return i;
    }
}
