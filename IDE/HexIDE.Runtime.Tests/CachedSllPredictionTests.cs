using System.IO;
using Antlr4.Runtime;
using Antlr4.Runtime.Atn;
using Antlr4.Runtime.Dfa;
using Antlr4.Runtime.Misc;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// <see cref="CachedSllPrediction"/> (#6960) copies two of the ANTLR runtime's internals and changes one thing in them,
/// the cache its conflict check merges through. These check that it parses as the runtime's own simulator does, and
/// that the runtime is still the one it was copied from.
/// </summary>
/// <remarks>
/// Each simulator gets a DFA of its own. They would otherwise share the parser's static one, and whichever parsed second
/// would only read back the states the first had built, so the comparison would prove nothing.
/// <para>It runs on its own, in the collection of parser-cost tests. Parsing every input four times over fresh DFAs
/// takes up to about a minute and allocates heavily. While it ran beside the rest of the suite, #5449's debugger test
/// timed out in two of three runs of HexIDE.Runtime.Tests (2026-12-14), which fits #5449's GC pauses but wasn't shown to be them.
/// The project uses the server collector since, which pauses far less.</para>
/// </remarks>
[Collection(typeof(ParserPredictionCollection))]
public class CachedSllPredictionTests
{
    [Fact]
    public void The_ANTLR_runtime_is_the_one_CachedSllPrediction_was_copied_from() =>
        typeof(Parser).Assembly.GetName().Version.Should().Be(new Version(4, 13, 1, 0),
            "CachedSllPrediction copies ParserATNSimulator.ComputeTargetState and "
            + "PredictionMode.HasSLLConflictTerminatingPrediction from ANTLR 4.13.1: re-check it against the new runtime's "
            + "before moving this pin, in both copies (the language server has the other)");

    [Fact]
    public void It_parses_every_VB_source_in_the_repository_as_the_runtimes_own_simulator_does()
    {
        var stock = new Simulation();
        var cached = new Simulation();
        var inputs = Inputs().ToList();
        inputs.Should().HaveCountGreaterThan(30, "the repository's demos and test data hold over 30 VB sources");

        var sllParsed = 0;
        foreach (var (name, source) in inputs)
        {
            foreach (var mode in new[] { PredictionMode.SLL, PredictionMode.LL })
            {
                var expected = Parse(source, mode, stock, cached: false);
                Parse(source, mode, cached, cached: true).Should().Be(expected,
                    $"{name} parses the same in {(mode == PredictionMode.SLL ? "SLL" : "LL")}");
                if (mode == PredictionMode.SLL && !expected.StartsWith(Bailed, StringComparison.Ordinal))
                    sllParsed++;
            }
        }

        // 12 of the 37 inputs parsed in SLL when this was written (2026-12-14). The rest bail to LL, compared above too.
        sllParsed.Should().BeGreaterThanOrEqualTo(10, "the comparison covers trees SLL builds, not only its bails");
    }

    private const string Bailed = "SLL bailed at token ";

    private sealed class Simulation
    {
        public DFA[] Dfa { get; }
        public PredictionContextCache Contexts { get; } = new();

        public Simulation()
        {
            var atn = new VB6Parser(new CommonTokenStream(new VB6Lexer(new AntlrInputStream("")))).Atn;
            Dfa = new DFA[atn.NumberOfDecisions];
            for (var i = 0; i < Dfa.Length; i++)
                Dfa[i] = new DFA(atn.GetDecisionState(i), i);
        }
    }

    // What the interpreter parses (BasicInterpreter.ParseWithFallback): the counter list expanded, then SLL with a bail, or LL.
    private static string Parse(string source, PredictionMode mode, Simulation simulation, bool cached)
    {
        var lexer = new VB6Lexer(new AntlrInputStream(source));
        lexer.RemoveErrorListeners();
        var parser = new OwnDfaParser(NextCounterList.Tokens(lexer), simulation);
        if (cached)
            parser.CacheSllConflictMerges();
        parser.Interpreter.PredictionMode = mode;
        parser.RemoveErrorListeners();
        var errors = new Errors();
        parser.AddErrorListener(errors);
        if (mode == PredictionMode.SLL)
            parser.ErrorHandler = new BailErrorStrategy();
        try
        {
            return parser.startRule().ToStringTree(parser) + errors;
        }
        catch (ParseCanceledException e)
        {
            return Bailed + ((e.InnerException as RecognitionException)?.OffendingToken ?? parser.CurrentToken).TokenIndex;
        }
    }

    // The simulator's setter is the parser's own, so a parser of the runtime's own simulator over this DFA is a subclass.
    private sealed class OwnDfaParser : VB6Parser
    {
        public OwnDfaParser(ITokenStream tokens, Simulation simulation) : base(tokens) =>
            Interpreter = new ParserATNSimulator(this, Atn, simulation.Dfa, simulation.Contexts);
    }

    private sealed class Errors : BaseErrorListener
    {
        private readonly List<string> seen = [];

        public override void SyntaxError(TextWriter output, IRecognizer recognizer, IToken offendingSymbol, int line,
            int charPositionInLine, string msg, RecognitionException e) =>
            seen.Add($"{line}:{charPositionInLine} {msg}");

        public override string ToString() => seen.Count == 0 ? "" : "\nerrors:\n" + string.Join("\n", seen);
    }

    // The repository's own VB sources, and the shapes #6207 and #6960 were about, at depths the runtime's own simulator
    // still parses in about a second.
    private static IEnumerable<(string Name, string Source)> Inputs()
    {
        var root = RepoRoot();
        string[] extensions = [".bas", ".cls", ".frm", ".ctl", ".dob", ".pag", ".dsr"];
        foreach (var folder in new[] { "demo", "TestFiles", Path.Combine("IDE", "HexIDE.Runtime.Tests", "TestData") })
        {
            var path = Path.Combine(root, folder);
            if (!Directory.Exists(path))
                continue;
            foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
                if (extensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase))
                    yield return (Path.GetRelativePath(root, file), File.ReadAllText(file));
        }

        const string line = "    MsgBox \"Item \" & CStr(i) & \" of \" & Format$(Total(i, j), \"0.00\") & vbCrLf"
            + " & Trim$(Mid$(s, 1, Len(s) - 1)) & \" done\", vbOKOnly + vbInformation, \"T\"\n";
        yield return ("40 MsgBox lines (#6960)", "Sub Main()\n" + string.Concat(Enumerable.Repeat(line, 40)) + "End Sub\n");
        foreach (var level in new[] { "Pair({0}, 1)", "Wrap({0})", "UCase({0})" })
        {
            var expression = "x";
            for (var i = 0; i < 3; i++)
                expression = string.Format(level, expression);
            yield return ($"{level} three deep (#6207)",
                "Public Function Chain(ByVal x As Variant) As Variant\n    Chain = " + expression + "\n    Debug.Print "
                + expression + "\nEnd Function\n");
        }
    }

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (Directory.Exists(Path.Combine(dir.FullName, "IDE")) && Directory.Exists(Path.Combine(dir.FullName, "LspServer")))
                return dir.FullName;
        throw new DirectoryNotFoundException("No directory above the test holds both IDE and LspServer");
    }
}
