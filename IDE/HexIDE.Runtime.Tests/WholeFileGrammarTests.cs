using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using HexIDE.IDE;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.Interpreter.ConditionalCompilation;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// Whether the interpreter's grammar accepts a WHOLE VB6 file — header and designer block included — and
/// not only the body the code window shows today.
///
/// <para>
/// This is the corpus conformance check <see cref="GrammarParityTests"/> names as its stronger follow-up,
/// narrowed to the one question hexide-io/HexIDE#273 has to answer before it can put the whole file in the
/// code window: does prepending what load splits off introduce a syntax error that the body alone did not
/// have? A grammar that rejects a header is a reason to fix the grammar, not a reason to keep hiding the
/// header — so what this asserts is deliberately narrow.
/// </para>
///
/// <para>
/// Three outcomes, kept apart on purpose. A file whose BODY already fails is a pre-existing grammar gap:
/// recorded, not fatal here, because the composition did not cause it and #273 does not make it worse. A
/// file whose whole-file parse fails inside the prefix, or fails in the body only when the prefix is in
/// front of it (a context leak), is what blocks the change. Collapsing the three into "no diagnostics"
/// would let a body that already fails read as a composition defect, and would hide a leak behind a
/// pre-existing failure.
/// </para>
/// </summary>
public class WholeFileGrammarTests
{
    private static readonly string ReportPath =
        Path.Join(AppContext.BaseDirectory, "hexide-whole-file-grammar-interpreter.txt");

    [Fact]
    public void ReportIsBesideTestAssembly()
    {
        ReportPath.Should().Be(Path.Join(AppContext.BaseDirectory, "hexide-whole-file-grammar-interpreter.txt"));
    }

    /// <summary>
    /// The same roots as <c>SerializationCorpusTests</c>, PLUS the repository's own demo folder always.
    /// That differs deliberately: there, an explicit HEXIDE_ROUNDTRIP_CORPUS replaces the defaults, and a
    /// developer who points it at a VB6 install would silently stop covering the demos. Here the demos are
    /// the files hexide-io/HexIDE#273 re-composes, so they are never dropped.
    /// </summary>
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

    private static IReadOnlyList<string> CorpusFiles()
    {
        var files = new List<string>();
        foreach (var root in CorpusRoots())
            foreach (var ext in Extensions)
                files.AddRange(Directory.EnumerateFiles(root, "*" + ext, SearchOption.AllDirectories));
        return files.Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
    }

    // Whole-file parser coverage for the EOF comments in #6605 and the related terminators.
    public static TheoryData<string, string> FinalCommentRows()
    {
        const string header = "Attribute VB_Name = \"M\"\r\nOption Explicit\r\n\r\n";
        const string classHeader = "VERSION 1.0 CLASS\r\nBEGIN\r\n  MultiUse = -1  'True\r\nEND\r\n";
        var rows = new TheoryData<string, string>();
        foreach (var source in new[]
        {
            header + "Public Sub Go()\r\nEnd Sub ' c",
            header + "Public Function Answer() As Long\r\nAnswer = 42\r\nEnd Function ' c",
            classHeader + header + "Public Property Get Answer() As Long\r\nAnswer = 42\r\nEnd Property ' c",
            header + "Public Sub Go()\r\nEnd Sub: Rem c",
            header + "Public Sub Go()\r\nEnd Sub : ' c",
            header + "Private Type TRecord\r\n    Value As Long\r\nEnd Type ' c",
            header + "Private Enum EKind\r\n    First = 1\r\nEnd Enum ' c",
        })
            foreach (var ending in new[] { "", "\r\n", "\r\n\r\n" })
                rows.Add(source, ending);
        return rows;
    }

    [Theory]
    [MemberData(nameof(FinalCommentRows))]
    public void A_comment_can_follow_the_last_terminator(string source, string ending)
    {
        var error = Parse(source + ending);

        error.Should().BeNull(error?.Message);
    }

    [Theory]
    [InlineData(" ' c\r\n\r\nPublic Sub Later()\r\nEnd Sub\r\n")]
    [InlineData("\r\n")]
    [InlineData("")]
    public void An_ordinary_procedure_separator_or_file_ending_still_parses(string ending)
    {
        var error = Parse("Public Sub Go()\r\nEnd Sub" + ending);

        error.Should().BeNull(error?.Message);
    }

    [Theory]
    [InlineData(":")]
    [InlineData(" : \r\n")]
    public void A_bare_colon_after_the_last_procedure_still_reports_a_syntax_error(string ending)
    {
        Parse("Public Sub Go()\r\nEnd Sub" + ending).Should().NotBeNull();
    }

    // The interpreter parses each module with its conditional compilation applied (BasicInterpreter.BuildModule, #1112),
    // so the lane parses that text too. Both shapes compile in vb6.exe and pass the language server's lane, and failed
    // here only as raw text (#5837). The Type's Win64 branch also shows that an inactive branch is never parsed: VB6 has
    // no LongPtr, and Win64 is 0 under VB6's constants.
    [Theory]
    [InlineData("a directive inside a Type",
        "Attribute VB_Name = \"Handles\"\r\nOption Explicit\r\n\r\nPrivate Type Handle\r\n#If Win64 Then\r\n    Value As LongPtr\r\n"
        + "#Else\r\n    Value As Long\r\n#End If\r\nEnd Type\r\n")]
    [InlineData("a #Const among the declarations",
        "Attribute VB_Name = \"Tracing\"\r\nOption Explicit\r\n#Const TRACE_ON = 1\r\nPrivate mCount As Long\r\n\r\n"
        + "Public Sub Note()\r\n#If TRACE_ON Then\r\n    mCount = mCount + 1\r\n#End If\r\nEnd Sub\r\n")]
    public void The_lane_parses_a_module_with_its_conditional_compilation_applied(string shape, string source)
    {
        var error = Parse(source);

        error.Should().BeNull(shape + " compiles once its directives are applied, as the interpreter applies them: "
                              + error?.Message);
    }

    // Applying the directives blanks their lines rather than removing them, so an error keeps the line it has in the file.
    [Fact]
    public void A_syntax_error_in_the_active_branch_still_fails_at_its_own_line()
    {
        const string source = "Attribute VB_Name = \"Broken\"\r\nPublic Sub Go()\r\n#If 1 Then\r\n    x = = 1\r\n#End If\r\nEnd Sub\r\n";

        var error = Parse(source);

        error.Should().NotBeNull("the active branch is parsed");
        error!.Value.Line.Should().Be(4, error.Value.Message);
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
            var error = Parse(DecodeSource(bytes, 1252));

            error.Should().BeNull($"{encoding.WebName} source should parse, but line {error?.Line} reported {error?.Message}");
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

        Action check = () => new SyntaxChecker().Run(source);

        check.Should().NotThrow();
    }

    [Fact]
    public void WholeFilesParseThroughTheInterpreterGrammar()
    {
        var files = CorpusFiles();
        files.Should().NotBeEmpty("the corpus is the whole proof — an empty one passes vacuously");

        var report = new StringBuilder();
        var blocking = new List<string>();
        var preExisting = new List<string>();
        var newRepoFailures = new List<string>();
        var unsplittable = new List<string>();
        var counts = new SortedDictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var ownedRoots = new[] { FindUpwards("demo"), FindUpwards(Path.Join("corpus", "designer")) }
            .Select(r => r!).Concat(MemberAttributeCorpus()).ToList();

        foreach (var path in files)
        {
            var ext = Path.GetExtension(path);
            counts[ext] = counts.TryGetValue(ext, out var n) ? n + 1 : 1;

            var whole = DecodeSource(File.ReadAllBytes(path));
            var (prefix, body, split) = SplitAsLoadDoes(path, whole);
            if (!split)
                unsplittable.Add(path);

            var wholeError = Parse(whole);
            if (wholeError is null)
            {
                report.AppendLine("ok         " + path);
                continue;
            }

            var bodyError = Parse(body);
            if (bodyError is not null)
            {
                var note = "body line " + bodyError.Value.Line + ": " + First(bodyError.Value.Message);
                preExisting.Add(path + "\n    " + note);
                report.AppendLine("pre-exist  " + path + " — " + note);
                if (ownedRoots.Any(r => path.StartsWith(r, StringComparison.OrdinalIgnoreCase))
                    && !KnownBodyFailures.ContainsKey(Path.GetFileName(path)))
                    newRepoFailures.Add(path + "\n    " + note);
                continue;
            }

            var prefixLines = CountLines(prefix);
            var where = wholeError.Value.Line <= prefixLines ? "in the prefix" : "leaked into the body";
            blocking.Add(path + "\n    whole line " + wholeError.Value.Line + " (" + where + ", prefix is "
                         + prefixLines + " lines): " + First(wholeError.Value.Message));
            report.AppendLine("BLOCKING   " + path + " — whole line " + wholeError.Value.Line + " " + where
                              + ": " + First(wholeError.Value.Message));
        }

        var counted = string.Join(", ", counts.Select(c => c.Value + " " + c.Key));
        var header = files.Count + " files: " + counted + "\n"
                     + blocking.Count + " blocking, " + preExisting.Count + " pre-existing body failures, "
                     + unsplittable.Count + " with nothing split off\n\n";
        File.WriteAllText(ReportPath, header + report);

        blocking.Should().BeEmpty(
            "putting a file's own header in front of its body must not introduce a syntax error the body "
            + "alone did not have (report: " + ReportPath + ").\n" + string.Join("\n", blocking));

        newRepoFailures.Should().BeEmpty(
            "a file in this repository whose body the interpreter's grammar cannot parse is a grammar gap "
            + "— add it to " + nameof(KnownBodyFailures) + " with an issue number once it is filed, or fix "
            + "it.\n" + string.Join("\n", newRepoFailures));
    }

    /// <summary>
    /// What load keeps out of the code window today, and what it puts in. Designer files go through the
    /// production splitter rather than a re-derived one, so this measures the real boundary.
    /// </summary>
    private static (string Prefix, string Body, bool Split) SplitAsLoadDoes(string path, string whole)
    {
        var ext = Path.GetExtension(path);
        if (ext.Equals(".bas", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".cls", StringComparison.OrdinalIgnoreCase))
        {
            var kind = ext.Equals(".cls", StringComparison.OrdinalIgnoreCase)
                ? ModuleKind.ClassModule
                : ModuleKind.StandardModule;
            var (h, b) = ModuleFileFormat.SplitHeader(whole, kind);
            return (h, b, h.Length > 0);
        }

        try
        {
            var (_, code) = new VbFrmFormatDeserializer().Deserialize(whole);
            var prefix = whole.Length >= code.Length ? whole[..(whole.Length - code.Length)] : "";
            return (prefix, code, code.Length != whole.Length);
        }
        catch (Exception)
        {
            // A designer file the loader itself cannot read is a serialization question, not a grammar
            // one. Measure it whole against whole, which is what the composed buffer would be anyway.
            return ("", whole, false);
        }
    }

    // Match ProjectLoader's source read (#6611). A file read here has no project encoding or earlier read.
    // Unmarked non-ASCII bytes that form valid UTF-8 with all characters through U+00FF go through ANSI.
    private static string DecodeSource(byte[] bytes, int? codePage = null) =>
        Vb6TextFile.ReadDocument(bytes, null, codePage is { } page ? new Vb6TextEncoding(page) : null).Text;

    /// <summary>
    /// The interpreter's own syntax check — the production path, error listeners and depth guard included,
    /// rather than a parser built here with different settings — over the text the interpreter parses: the module
    /// with its conditional compilation applied, as <c>BasicInterpreter.BuildModule</c> applies it (#1112). Raw text
    /// refused directives the interpreter never sees (#5837). No project's arguments are known here, so only the file's
    /// own <c>#Const</c> lines count, as for a project that defines none. A directive's own error is a compile error at
    /// its line, as when the module loads.
    /// </summary>
    private static (int Line, string Message)? Parse(string source)
    {
        try
        {
            new SyntaxChecker().Run(ConditionalCompiler.Preprocess(source, CompilationConstants.Vb6).Text);
            return null;
        }
        catch (VBCompileErrorException e)
        {
            return (e.Line ?? 0, e.Message);
        }
        catch (Exception e)
        {
            return (0, e.GetType().Name + ": " + e.Message);
        }
    }

    private static int CountLines(string s)
    {
        if (s.Length == 0) return 0;
        var n = 0;
        foreach (var c in s)
            if (c == '\n') n++;
        return s.EndsWith('\n') ? n : n + 1;
    }

    /// <summary>
    /// The message without its "Compile error:" banner. <c>VBCompileErrorException</c> puts that on its own
    /// line and the substance two lines below, so taking the first line reports the same six characters for
    /// every failure — which is exactly as useful as no message at all.
    /// </summary>
    private static string First(string message)
    {
        var parts = message.Replace("\r", "").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var body = parts.Where(p => !p.StartsWith("Compile error", StringComparison.OrdinalIgnoreCase)).ToList();
        return body.Count > 0 ? string.Join(" | ", body) : message;
    }
}
