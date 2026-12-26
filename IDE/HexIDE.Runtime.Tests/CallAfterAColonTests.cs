using Antlr4.Runtime;
using Antlr4.Runtime.Atn;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// A name and a colon are a label at the start of a line, and a call anywhere else on it (#7969). `Case 1: Foo: Bar` never called Foo.
/// VB6 SP6, native and p-code: docs/vb6-fidelity-oracle/line-continuations-and-statement-separators.md.
/// </summary>
public class CallAfterAColonTests : BaseVBTestFixture
{
    private async Task Prints(string body, params string[] expected)
    {
        await Run($"Sub Foo()\nDebug.Print \"Foo\"\nEnd Sub\nSub One(): Foo: Debug.Print \"a\": End Sub\nSub Main()\nDim z, i, v\n{body}\nEnd Sub\nMain");

        AssertDebugLog([.. expected.Select(line => new Vb6Value(line))]);
    }

    [Theory]
    [InlineData("Select Case 1\nCase 1: Foo: Debug.Print \"a\"\nEnd Select")]
    [InlineData("Select Case 1\nCase 2\nCase Else: Foo: Debug.Print \"a\"\nEnd Select")]
    [InlineData("Select Case 1\nCase 1\nz = 1: Foo: Debug.Print \"a\"\nEnd Select")]
    [InlineData("If False Then\nElse: Foo: Debug.Print \"a\"\nEnd If")]
    [InlineData("If False Then\nElseIf True Then: Foo: Debug.Print \"a\"\nEnd If")]
    [InlineData("If True Then\nz = 1: Foo: Debug.Print \"a\"\nEnd If")]
    [InlineData("With Err: Foo: Debug.Print \"a\": End With")]
    [InlineData("Do: Foo: Debug.Print \"a\": Loop Until True")]
    [InlineData("Do While z < 1: Foo: Debug.Print \"a\": z = 1: Loop")]
    [InlineData("While z < 1: Foo: Debug.Print \"a\": z = 1: Wend")]
    [InlineData("For i = 1 To 1: Foo: Debug.Print \"a\": Next")]
    [InlineData("For Each v In Array(1): Foo: Debug.Print \"a\": Next")]
    [InlineData("One")]
    [InlineData("z = 1: Foo: Debug.Print \"a\"")]
    [InlineData("z = 1:: Foo: Debug.Print \"a\"")]
    [InlineData("Here: Foo: Debug.Print \"a\"")]
    [InlineData("10: Foo: Debug.Print \"a\"")]
    [InlineData(": Foo: Debug.Print \"a\"")]
    [InlineData("GoTo 10\nDebug.Print \"skipped\"\n10: Foo: Debug.Print \"a\"")]
    [InlineData("Select Case 1\nCase 1\nEnd Select: Foo: Debug.Print \"a\"")]
    [InlineData("If True Then\nEnd If: Foo: Debug.Print \"a\"")]
    [InlineData("For i = 1 To 1\nNext: Foo: Debug.Print \"a\"")]
    [InlineData("Do\nLoop Until True: Foo: Debug.Print \"a\"")]
    // A continued line is one line, so the name on its second half isn't at the start of it.
    [InlineData("Select Case 1\nCase 1: _\nFoo: Debug.Print \"a\"\nEnd Select")]
    [InlineData("z = 1: _\nFoo: Debug.Print \"a\"")]
    [InlineData("If True Then _\nFoo: Debug.Print \"a\"")]
    [InlineData("If True Then Foo: Debug.Print \"a\"")]
    [InlineData("If True Then z = 1: Foo: Debug.Print \"a\"")]
    [InlineData("If False Then z = 1 Else Foo: Debug.Print \"a\"")]
    [InlineData("If True Then Foo: Debug.Print \"a\" Else Debug.Print \"b\"")]
    public Task A_call_before_another_statement_is_made(string body) => Prints(body, "Foo", "a");

    [Theory]
    [InlineData("z = 1: Foo:")]
    [InlineData("z = 1: Foo: ")]
    [InlineData("z = 1: Foo::")]
    [InlineData("z = 1: Foo: ' a remark")]
    [InlineData("If True Then Foo:")]
    [InlineData("If False Then z = 1 Else Foo:")]
    [InlineData("Select Case 1\nCase 1: Foo:\nEnd Select")]
    [InlineData("Select Case 1\nCase 1: Foo\nEnd Select")]
    [InlineData("For i = 1 To 1: Foo: Next")]
    [InlineData("With Err\nEnd With: Foo:")]
    [InlineData("Here: Foo:")]
    [InlineData("Case1: z = 1: Foo:")]
    public Task So_is_one_that_ends_its_line(string body) => Prints(body, "Foo");

    // Else ends the Then part, whatever stands before it. Taken for Bar's argument, it left Foo in the wrong branch.
    [Theory]
    [InlineData("Bar", "Bar")]
    [InlineData("Module1.Bar", "Bar")]
    [InlineData("Call Bar", "Bar")]
    [InlineData("Bar 1", "Bar!")]
    [InlineData("z = 1: Bar", "Bar")]
    [InlineData("Randomize")]
    [InlineData("Beep")]
    [InlineData("For i = 1 To 2: z = z + 1: Next i")]
    [InlineData("Do: z = z + 1: Loop Until z > 1")]
    [InlineData("While z < 2: z = z + 1: Wend")]
    [InlineData("With Err: z = 1: End With")]
    [InlineData("Debug.Print", "")]
    public async Task What_follows_Else_and_its_colon_is_the_Else_part(string then, string? printed = null)
    {
        const string code = "Sub Foo()\nDebug.Print \"Foo\"\nEnd Sub\nSub Bar(Optional ByVal v As Variant)\nDebug.Print \"Bar\" & IIf(IsMissing(v), \"\", \"!\")\nEnd Sub\n";
        foreach (var rest in new[] { "Foo", "Foo:", "Foo: Debug.Print \"e\"" })
        {
            debug.Clear();
            await Run($"{code}Sub Main()\nDim z, i, v\nIf True Then {then} Else: {rest}\nDebug.Print \"n\"\nEnd Sub\nMain");
            AssertDebugLog([.. printed is null ? [] : new[] { new Vb6Value(printed) }, new("n")]);

            debug.Clear();
            await Run($"{code}Sub Main()\nDim z, i, v\nIf False Then {then} Else: {rest}\nDebug.Print \"n\"\nEnd Sub\nMain");
            AssertDebugLog([new("Foo"), .. rest.EndsWith('"') ? new[] { new Vb6Value("e") } : [], new("n")]);
        }
    }

    [Theory]
    [InlineData("Print #1, \"x\";", "x")]
    [InlineData("Print #1, \"x\"", "x\r\n")]
    [InlineData("Write #1,", "\r\n")]
    public async Task Else_is_nothing_to_write_to_a_file(string then, string written)
    {
        foreach (var taken in new[] { true, false })
        {
            var path = Path.GetTempFileName();
            try
            {
                debug.Clear();
                await Prints($"Open \"{path}\" For Output As #1\nIf {taken} Then {then} Else: Foo:\nClose\nDebug.Print \"n\"", taken ? ["n"] : ["Foo", "n"]);
                File.ReadAllText(path).Should().Be(taken ? written : "");
            }
            finally
            {
                File.Delete(path);
            }
        }
    }

    [Theory]
    [InlineData("Resume", "1")]
    [InlineData("Resume Next", "n")]
    public Task Nor_is_it_where_Resume_goes(string resume, params string[] expected) =>
        Prints($"On Error GoTo H\nDebug.Print CStr(1 / z)\nDebug.Print \"n\"\nExit Sub\nH: z = 1\nIf True Then {resume} Else: Foo:", [.. expected.Where(line => line != "n"), "n"]);

    // The only names VB6 lets it be: a member's, after a dot or an exclamation mark, and a Type's field.
    [Theory]
    [InlineData("Dim c As New Collection\nc.Add 5, \"Else\"\nDebug.Print CStr(c!Else)", "5")]
    [InlineData("Dim c As New Collection\nc.Add 5, \"Else\"\nDebug.Print CStr(c![Else])", "5")]
    [InlineData("Dim t As T\nt.Else = 5\nWith t\nIf .Else = 5 Then Debug.Print CStr(.Else) Else: Foo:\nEnd With", "5")]
    [InlineData("Dim t As T\nt.ElseIf = 5\nDebug.Print CStr(t.ElseIf)", "5")]
    public async Task It_can_be_a_members_name(string body, string printed)
    {
        await Run($"Private Type T\nElse As Long\nElseIf As Long\nEnd Type\nSub Foo()\nEnd Sub\nSub Main()\n{body}\nEnd Sub\nMain");

        AssertDebugLog([new(printed)]);
    }

    [Theory]
    [InlineData("", "Dim Else")]
    [InlineData("", "z = Else")]
    [InlineData("", "Foo Else")]
    [InlineData("", "Debug.Print Else")]
    [InlineData("", "Err.Raise Else:=1")]
    [InlineData("Private Enum E\nElse = 1\nEnd Enum\n", "")]
    public async Task And_no_other(string declaration, string body)
    {
        var run = () => Run($"{declaration}Sub Foo(Optional v)\nEnd Sub\nSub Main()\nDim z\n{body}\nEnd Sub\nMain");

        await run.Should().ThrowAsync<VBCompileErrorException>();
        AssertDebugLog([]);
    }

    // VB6 won't build these. HexIDE runs them, and what follows the colon is still the Else part.
    [Theory]
    [InlineData("If {0} Then Close Else: Foo:")]
    [InlineData("If {0} Then For i = 1 To 2: z = z + 1: Next Else: Foo:")]
    [InlineData("If {0} Then For Each v In Array(1, 2): z = z + 1: Next Else: Foo:")]
    public async Task What_VB6_refuses_goes_to_the_right_branch(string line)
    {
        await Prints(string.Format(line, true) + "\nDebug.Print \"n\"", "n");
        debug.Clear();
        await Prints(string.Format(line, false) + "\nDebug.Print \"n\"", "Foo", "n");
    }

    // A call on the line that closes a block is the body's last statement, and the closing word still closes it.
    [Theory]
    [InlineData("For i = 1 To {0}", "Next")]
    [InlineData("Do While z < {0}\nz = z + 1", "Loop")]
    [InlineData("While z < {0}\nz = z + 1", "Wend")]
    [InlineData("For Each v In Array(1): If {0} = 0 Then Exit For", "Next")]
    [InlineData("Do: If {0} = 0 Then Exit Do", "Loop Until True")]
    [InlineData("If {0} Then", "End If")]
    [InlineData("If {0} Then", "Else\nEnd If")]
    [InlineData("If {0} Then", "ElseIf False Then\nEnd If")]
    [InlineData("Select Case {0}\nCase 1", "End Select")]
    [InlineData("Select Case {0}\nCase 1", "Case Else\nEnd Select")]
    public async Task One_on_the_line_that_closes_a_block_is_made(string opens, string closes)
    {
        foreach (var head in new[] { "10: ", ": ", "z = 1\n10: ", "z = 1\n: " })
            foreach (var taken in new[] { true, false })
            {
                debug.Clear();
                await Prints($"{string.Format(opens, taken ? 1 : 0)}\n{head}Foo: {closes}\nDebug.Print \"n\"", taken ? ["Foo", "n"] : ["n"]);
            }
    }

    [Theory]
    [InlineData("10: ")]
    [InlineData(": ")]
    [InlineData("z = 1\n10: ")]
    [InlineData("z = 1\n: ")]
    public Task And_on_End_With(string head) => Prints($"With Err\n{head}Foo: End With\nDebug.Print \"n\"", "Foo", "n");

    [Fact]
    public Task Each_of_several_is_made() =>
        Prints("Select Case 1\nCase 1: One: Foo: One: Select Case 2\nCase 2: Foo:\nEnd Select: Foo:\nEnd Select", "Foo", "a", "Foo", "Foo", "a", "Foo", "Foo");

    // As two labels of one name it was "Duplicate declaration in current scope", so the module didn't run at all.
    [Fact]
    public Task The_same_call_in_two_Cases_is_no_duplicate() =>
        Prints("For i = 1 To 2\nSelect Case i\nCase 1: Foo: z = 1\nCase 2: Foo: Debug.Print \"a\"\nEnd Select\nNext", "Foo", "Foo", "a");

    // The names VB6 lets a label have include statements of its own.
    [Theory]
    [InlineData("Select Case 1\nCase 1: Beep: x = 1\nEnd Select", "beepStmt")]
    [InlineData("Select Case 1\nCase 1: Beep:\nEnd Select", "beepStmt")]
    [InlineData("Select Case 1\nCase 1: Reset: x = 1\nEnd Select", "resetStmt")]
    [InlineData("Do: Reset: x = 1: Loop Until True", "resetStmt")]
    [InlineData("Beep: x = 1", "lineLabel")]
    [InlineData("Reset: x = 1", "lineLabel")]
    public void And_so_is_a_statement_that_could_name_a_label(string body, string rule)
    {
        var parser = new VB6Parser(new CommonTokenStream(new VB6Lexer(new AntlrInputStream($"Sub P()\n{body}\nEnd Sub\n"))));

        var tree = parser.startRule().ToStringTree(parser);

        parser.NumberOfSyntaxErrors.Should().Be(0);
        foreach (var each in new[] { "beepStmt", "resetStmt", "lineLabel" })
            tree.Contains($"({each} ").Should().Be(each == rule, each);
    }

    // Skipped, it left the file open. At the start of a line it is a label in VB6 too, and does.
    [Theory]
    [InlineData("Select Case 1\nCase 1: Reset: z = 1\nEnd Select", 52)]
    [InlineData("Reset: z = 1", 0)]
    public async Task Reset_closes_the_files_where_it_is_a_statement(string body, int error)
    {
        var path = Path.GetTempFileName();
        try
        {
            await Run($"Sub Main()\nDim z\nOpen \"{path}\" For Output As #1\n{body}\nOn Error Resume Next\nPrint #1, \"x\"\nDebug.Print CStr(Err.Number)\nClose\nEnd Sub\nMain");

            AssertDebugLog([new($"{error}")]);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData("Foo: Debug.Print \"a\"")]
    [InlineData("\tFoo: Debug.Print \"a\"")]
    [InlineData("  \t Foo: Debug.Print \"a\"")]
    [InlineData("10\tFoo: Debug.Print \"a\"")]
    [InlineData("10 _\nFoo: Debug.Print \"a\"")]
    [InlineData("Foo _\n: Debug.Print \"a\"")]
    [InlineData(" _\nFoo: Debug.Print \"a\"")]
    [InlineData("On Error GoTo Foo\nz = 1 / z\nDebug.Print \"skipped\"\nFoo: Debug.Print \"a\"")]
    [InlineData("On Error GoTo Handler\nz = 1 / z\nDebug.Print \"skipped\"\nFoo: Debug.Print \"a\"\nExit Sub\nHandler: Resume Foo")]
    [InlineData("GoSub Foo\nExit Sub\nFoo: Debug.Print \"a\"\nReturn")]
    [InlineData("On 1 GoTo Foo\nDebug.Print \"skipped\"\nFoo: Debug.Print \"a\"")]
    [InlineData("Select Case 1\nCase 1:\nFoo: Debug.Print \"a\"\nEnd Select")]
    [InlineData("Select Case 1\nCase 1: ' a remark\nFoo: Debug.Print \"a\"\nEnd Select")]
    [InlineData("    Foo: Debug.Print \"a\"")]
    [InlineData("Foo : Debug.Print \"a\"")]
    [InlineData("10 Foo: Debug.Print \"a\"")]
    [InlineData("Foo:\nDebug.Print \"a\"")]
    [InlineData("GoTo Foo\nDebug.Print \"skipped\"\nFoo: Debug.Print \"a\"")]
    [InlineData("GoTo Foo\nDebug.Print \"skipped\"\n10 Foo:\nDebug.Print \"a\"")]
    [InlineData("Select Case 1\nCase 1\nFoo: Debug.Print \"a\"\nEnd Select")]
    [InlineData("If True Then\nFoo: Debug.Print \"a\"\nEnd If")]
    [InlineData("For i = 1 To 1\nFoo: Debug.Print \"a\"\nNext")]
    public Task At_the_start_of_a_line_it_is_a_label(string body) => Prints(body, "a");

    [Theory]
    [InlineData("z = 1: Foo: Debug.Print \"a\"")]
    [InlineData("10: Foo: Debug.Print \"a\"")]
    [InlineData(": Foo: Debug.Print \"a\"")]
    [InlineData("z = 1: _\nFoo: Debug.Print \"a\"")]
    public async Task What_is_a_call_is_nowhere_to_go_to(string line)
    {
        var run = () => Run($"Sub Foo()\nEnd Sub\nSub Main()\nGoTo Foo\n{line}\nEnd Sub\nMain");

        await run.Should().ThrowAsync<VBCompileErrorException>();
        AssertDebugLog([]);
    }

    // A name nothing declares is a call to nothing, where it was skipped.
    [Fact]
    public async Task A_name_with_nothing_to_call_isnt_passed_over()
    {
        var run = () => Run("Sub Main()\nSelect Case 1\nCase 1: Nowhere: Debug.Print \"a\"\nEnd Select\nEnd Sub\nMain");

        await run.Should().ThrowAsync<VBSubOrFunctionNotDefinedException>().WithMessage("*Nowhere*");
        AssertDebugLog([]);
    }

    // Where the debugger can stop: on the Case, on the call, and inside what it calls. The breakpoint is on the first statement of its
    // line, so what follows the call doesn't pause for it (VB6 SP6, 2026-12-24, #8254).
    [Fact]
    public async Task Stepping_goes_into_it()
    {
        var (vb, dbg) = NewDebuggable("Go\nSub Go()\nSelect Case 1\nCase 1: Foo: Debug.Print \"a\"\nEnd Select\nEnd Sub\nSub Foo()\nDebug.Print \"Foo\"\nEnd Sub\n", "M");
        dbg.SetBreakpoints("M", new[] { 4 });
        var stop = NextStop(dbg);
        var run = vb.Execute();
        (await stop.Guarded()).Line.Should().Be(4);
        AssertDebugLog([]);

        stop = NextStop(dbg);
        dbg.StepInto();
        (await stop.Guarded()).Line.Should().Be(4);
        AssertDebugLog([]);

        stop = NextStop(dbg);
        dbg.StepInto();
        (await stop.Guarded()).Line.Should().Be(7);

        dbg.Continue();
        await run.Guarded();
        AssertDebugLog([new("Foo"), new("a")]);
    }

    private static Task<StoppedInfo> NextStop(DebugController dbg)
    {
        var stopped = new TaskCompletionSource<StoppedInfo>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Handler(StoppedInfo info) { dbg.Stopped -= Handler; stopped.TrySetResult(info); }
        dbg.Stopped += Handler;
        return stopped.Task;
    }

    // Asking where a label can stand mustn't send a module to the parser's slow second pass.
    [Fact]
    public void A_module_with_labels_and_calls_like_these_parses_in_one_pass()
    {
        const string line = "Here@: Foo: x = 1\nSelect Case x\nCase 1: Foo: x = 2\nCase Else: Foo: x = 3\nEnd Select\nIf x = 1 Then Foo:\nThere@:\n";
        var code = "Sub Foo()\nEnd Sub\nSub Main()\nDim x\n" + string.Concat(Enumerable.Range(0, 40).Select(i => line.Replace("@", $"{i}"))) + "End Sub\n";

        var vb = new BasicInterpreter(new MockStdLib(debug, written, dialogs), context, new ExecutionEnvironment(), code);

        vb.ModuleParsePredictionMode.Should().BeSameAs(PredictionMode.SLL);
    }
}
