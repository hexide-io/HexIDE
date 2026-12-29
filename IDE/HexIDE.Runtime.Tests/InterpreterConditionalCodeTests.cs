using HexIDE.Language;
using HexIDE.Runtime.Interpreter.ConditionalCompilation;
using HexIDE.Runtime.Making;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Runtime.Tests;

// What the IDE gets back when it asks which lines an #If leaves out (#3559). The evaluation itself is ConditionalCompilerTests'.
public class InterpreterConditionalCodeTests
{
    private const string Win32Branches = "#If Win32 Then\nDebug.Print 1\n#Else\nDebug.Print 2\n#End If\n";

    private static readonly IConditionalCodeReader Reader = new InterpreterConditionalCode();

    private static ConditionalConstants NoConstants => new(ConditionalConstants.NoArguments);

    private static ConditionalConstants WithBuiltIns(params (string Name, object? Value)[] builtIns)
    {
        var table = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in builtIns) table[name] = value;
        return NoConstants with { BuiltIns = table };
    }

    [Fact]
    public void With_no_built_ins_given_the_interpreter_uses_VB6s_own() =>
        Reader.InactiveLines(Win32Branches, NoConstants, TestContext.Current.CancellationToken).Should().Equal(new LineRange(4, 4));

    // #5404: the reader supplies the same defaults as the code window did.
    [Theory]
    [InlineData(VbaBitness.None, false, null)]
    [InlineData(VbaBitness.Bit32, false, "vba32")]
    [InlineData(VbaBitness.Bit64, false, "vba64")]
    [InlineData(VbaBitness.Bit64, true, "rdcore")]
    public void Default_preview_follows_project_target_then_bitness(VbaBitness bitness, bool rdcore, string? expected)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P")
        {
            VbaBitness = bitness,
            ExtensionTail = rdcore ? "[HexIDE]\r\nTargets=RDCore\r\n" : null,
        };

        Reader.DefaultTarget(project).Should().Be(expected);
    }

    // #5813: a .vbp selecting the RDCore target still gets its greying from the reader.
    [Theory]
    [InlineData(@"C:\Projects\P.rdproj", "rdcore", null, true)]
    [InlineData(null, null, "[HexIDE]\r\nTargets=RDCore\r\n", false)]
    [InlineData(@"C:\Projects\P.rdproj", null, null, false)]
    [InlineData(@"C:\Projects\P.rdproj", Vb6ProjectMaker.Vb6ProjectTypeId, null, false)]
    [InlineData(@"C:\Projects\P.other", "rdcore", null, false)]
    [InlineData(null, "rdcore", null, false)]
    public void Only_contributed_rdproj_projects_get_server_greying(string? path, string? contributedBy,
        string? extensionTail, bool expected)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P")
        {
            AbsolutePath = path,
            ContributedBy = contributedBy,
            ExtensionTail = extensionTail,
        };

        Reader.ServerGreys(project).Should().Be(expected);
    }

    // #5404: selecting the RDCore preview uses the same measured host table as #4821 and #4890.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RDCore_preview_id_uses_the_same_built_ins_as_an_explicit_table(bool windowsOnly)
    {
        const string source = "#If VBA7 And (Win32 Or Mac Or Linux) Then\nDebug.Print 1\n#Else\nDebug.Print 2\n#End If\n";
        var table = PredefinedCompilationConstants.ForTarget(ProjectTarget.RDCore, VbaBitness.None, win64OnlySetOnWindows: windowsOnly);
        var explicitTable = WithBuiltIns(table.Select(pair => (pair.Key, (object?)pair.Value)).ToArray());

        var expected = Reader.InactiveLines(source, explicitTable, TestContext.Current.CancellationToken);
        expected.Should().Equal(new LineRange(4, 4));
        Reader.InactiveLines(source, NoConstants with { Target = "rdcore", Win64OnlySetOnWindows = windowsOnly }, TestContext.Current.CancellationToken)
            .Should().Equal(expected);
    }

    [Theory]
    [InlineData("rdcore")]
    [InlineData("unknown")]
    public void Explicit_built_ins_take_precedence_over_the_preview_id(string target)
    {
        const string source = "#If VBA7 Then\nDebug.Print 1\n#Else\nDebug.Print 2\n#End If\n";
        Reader.InactiveLines(source, WithBuiltIns(("VBA7", 0)) with { Target = target }, TestContext.Current.CancellationToken).Should().Equal(new LineRange(2, 2));
    }

    [Fact]
    public void A_project_argument_shadows_a_built_in()
    {
        var arguments = new Dictionary<string, short>(StringComparer.OrdinalIgnoreCase) { ["Win32"] = 0 };
        Reader.InactiveLines(Win32Branches, new ConditionalConstants(arguments), TestContext.Current.CancellationToken).Should().Equal(new LineRange(2, 2));
    }

    [Fact]
    public void Built_ins_given_as_numbers_and_strings_are_what_an_If_reads()
    {
        var source = "#If N = 7 And S = \"x\" Then\nDebug.Print 1\n#Else\nDebug.Print 2\n#End If\n";
        Reader.InactiveLines(source, WithBuiltIns(("N", 7), ("S", "x")), TestContext.Current.CancellationToken).Should().Equal(new LineRange(4, 4));
        Reader.InactiveLines(source, WithBuiltIns(("N", 8), ("S", "x")), TestContext.Current.CancellationToken).Should().Equal(new LineRange(2, 2));
    }

    [Fact]
    public void Given_built_ins_replace_the_interpreters_own() =>
        Reader.InactiveLines(Win32Branches, WithBuiltIns(("VBA7", 1)), TestContext.Current.CancellationToken).Should().Equal(new LineRange(2, 2));

    [Fact]
    public void A_block_on_a_null_built_in_stays_ungreyed_and_the_others_do_not()
    {
        var source = "#If U Then\nDebug.Print 1\n#Else\nDebug.Print 2\n#End If\n#If 0 Then\nDebug.Print 3\n#End If\n";
        Reader.InactiveLines(source, WithBuiltIns(("U", null)) with { NullIsUndetermined = true }, TestContext.Current.CancellationToken)
            .Should().Equal(new LineRange(7, 7));
    }

    [Fact]
    public void A_function_call_reads_as_zero_only_when_asked_to()
    {
        var source = "#If CBool(1) Then\nDebug.Print 1\n#End If\n";
        Reader.InactiveLines(source, NoConstants with { CallsReadZero = true }, TestContext.Current.CancellationToken).Should().Equal(new LineRange(2, 2));
        Reader.InactiveLines(source, NoConstants, TestContext.Current.CancellationToken).Should().BeEmpty("vb6.exe calls CBool, and CBool(1) holds");
    }

    [Theory]
    [InlineData("#Else\n")]
    [InlineData("#If 0 Then\nDebug.Print 1\n")]
    [InlineData("#Const A = 1\n#Const A = 2\n#If 0 Then\nDebug.Print 1\n#End If\n")]
    public void A_directive_that_cannot_be_read_greys_nothing(string source) =>
        Reader.InactiveLines(source, NoConstants, TestContext.Current.CancellationToken).Should().BeEmpty();

    public static TheoryData<string> Stalls => new()
    {
        string.Concat(Enumerable.Repeat("Not ", 300)) + "1",
        string.Concat(Enumerable.Repeat("Not (", 100)) + "1" + new string(')', 100),
        string.Concat(Enumerable.Repeat("Len(", 100)) + "1" + new string(')', 100),
        string.Concat(Enumerable.Repeat("a(b, ", 100)) + "1" + new string(')', 100),
    };

    // Each of these keeps the parser busy for 4 to 30 s (measured, #6180, #9232). It asks for a token before it can go on, and stops there.
    [Theory]
    [MemberData(nameof(Stalls))]
    public void A_condition_that_stalls_the_parser_stops_when_told_to(string condition)
    {
        using var stop = new CancellationTokenSource();
        Exception? thrown = null;
        // On a thread the test can leave behind: one that didn't stop would hold the run up, and the test should fail instead.
        var reading = new Thread(() =>
        {
            try { Reader.InactiveLines($"#If {condition} Then\nx\n#End If\n", new ConditionalConstants(ConditionalConstants.NoArguments), stop.Token); }
            catch (Exception e) { thrown = e; }
        }, 8 * 1024 * 1024) { IsBackground = true };

        reading.Start();
        // Told from here. A timer of the token's own waits for a free thread of the pool, and on a busy machine none came in 7 s: the shortest had been read by then.
        Thread.Sleep(300);
        stop.Cancel();

        reading.Join(TimeSpan.FromSeconds(20)).Should().BeTrue("the parser stops when the caller has gone");
        thrown.Should().BeAssignableTo<OperationCanceledException>("an answer would say the module had been read");
    }

    [Fact]
    public void A_condition_read_before_it_is_told_to_stop_is_answered()
    {
        using var stop = new CancellationTokenSource();
        const string source = "#If Win32 And Not (Win64 = 1) Then\nyes\n#Else\nno\n#End If\n";
        var constants = new ConditionalConstants(ConditionalConstants.NoArguments);

        Reader.InactiveLines(source, constants, stop.Token).Should().Equal(new LineRange(4, 4));
    }
}
