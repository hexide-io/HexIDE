using System.IO;
using HexIDE.Runtime.Interpreter;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// Which names with a colon are a label at the start of a line, and which are a statement that runs (#9121). Each row of <c>rows.txt</c> is the body of a procedure of its own, its lines set apart
/// by <c>|</c>, and what VB6 SP6 answers: <c>r</c> at the end, with the program's own procedures that were called, or why it doesn't build. Native code and p-code agree on them. An answer that's
/// only a number was asked of p-code alone, with <c>r</c> a Long. <c>apart.txt</c> has the rows where HexIDE differs, and its answer. All but five are programs that VB6 doesn't build.
/// </summary>
public sealed class LineLabelNamesTests : BaseVBTestFixture
{
    private const string Second = """
        Public Declare Sub Fdecl Lib "kernel32" Alias "GetTickCount" ()
        Public Enum Eo
            Fenu = 3
        End Enum
        Public Type Ftyp
            a As Long
        End Type
        Public Sub Oth()
            Tr = Tr & "Oth "
        End Sub
        Public Function Othfun()
            Tr = Tr & "Othfun "
        End Function
        """;

    private const string Own = """
        Public Fvar As Long
        Public Const Fcon = 5
        Public Tr As String
        Public Sub Foo()
            Tr = Tr & "Foo "
        End Sub
        Private Sub Fpriv()
            Tr = Tr & "Fpriv "
        End Sub
        Public Sub Fopt(Optional a)
            Tr = Tr & "Fopt "
        End Sub
        Public Sub Farg(a)
            Tr = Tr & "Farg "
        End Sub
        Public Function Ffun()
            Tr = Tr & "Ffun "
        End Function
        Public Property Get Fprop()
            Tr = Tr & "Fprop "
        End Property
        """;

    private static string[] Lines(string file) => File.ReadAllLines(Path.Join(RepoTree.Root(), "IDE", "HexIDE.Runtime.Tests", "TestData", "LineLabels", file));

    [Fact]
    public async Task Every_name_is_what_it_is_in_VB6()
    {
        var wrong = new List<string>();
        var rows = Lines("rows.txt");
        foreach (var row in rows)
        {
            var answer = row.Split('\t')[1];
            var got = await Answer(row.Split('\t')[0]);
            if (got != answer && !(answer.StartsWith("refused") && got.StartsWith("refused")) && !(char.IsAsciiDigit(answer[0]) && got.EndsWith(" " + answer)))
                wrong.Add($"{row}\t{got}");
        }
        rows.Should().HaveCountGreaterThan(800);
        string.Join("\n", wrong).Should().Be(string.Join("\n", Lines("apart.txt")));
    }

    // DoEvents gives what waits, such as a click or a repaint, its turn.
    [Theory]
    [InlineData("DoEvents: x = 1", true)]
    [InlineData("doevents : x = 1", true)]
    [InlineData("DoEvents:", true)]
    [InlineData("DoEvents: DoEvents: x = 1", true)]
    [InlineData("Lab: DoEvents: x = 1", true)]
    [InlineData("Do\nx = x + 1\nDoEvents: Loop While x < 3", true)]
    [InlineData("For x = 1 To 2\nDoEvents: Next", true)]
    [InlineData("If x = 0 Then\nDoEvents: End If", true)]
    [InlineData("If x = 0 Then\n10 DoEvents: End If", true)]
    [InlineData("If x = 0 Then\n10\n\nDoEvents: End If", true)]
    [InlineData("If x = 1 Then\nElseIf x = 0 Then\nDoEvents: End If", true)]
    [InlineData("If x = 1 Then\nElse\nDoEvents: End If", true)]
    [InlineData("Do\nDoEvents: Loop Until True", true)]
    [InlineData("Do Until x = 1\nx = 1\nDoEvents: Loop", true)]
    [InlineData("Do Until x = 1: x = 1\nDoEvents: Loop", true)]
    [InlineData("While x = 0: x = 1\nDoEvents: Wend", true)]
    [InlineData("With Err\nDoEvents: End With", true)]
    [InlineData("Select Case x\nCase 0\nDoEvents: End Select", true)]
    [InlineData("Select Case x\nCase 0\nDoEvents: Case 1\nEnd Select", true)]
    [InlineData("If x = 0 Then DoEvents: x = 1", true)]
    [InlineData("GoSub Read\nExit Sub\nRead: DoEvents: Return", true)]
    [InlineData("[DoEvents]: x = 1", false)]
    public async Task A_DoEvents_at_the_start_of_a_line_gives_a_turn(string line, bool runs)
    {
        var turns = 0;
        var vb = Interpreter($"Sub Work()\nDim x\n{line}\nEnd Sub\n");
        vb.Events = new EventPump(() =>
        {
            turns++;
            return Task.CompletedTask;
        });
        await vb.Execute();

        await vb.ExecuteSub("Work");

        (turns > 0).Should().Be(runs);
    }

    private BasicInterpreter Interpreter(string code) =>
        new(new MockStdLib(debug), context, new ExecutionEnvironment(), code, "Module1", [("M2", Second)]) { ProjectName = "Prog" };

    private async Task<string> Answer(string body)
    {
        debug.Clear();
        var program = $"{Own}\nSub Main()\nDim r As Variant\nOn Error GoTo E\n{string.Join("\n", body.Split('|').Select(line => line.StartsWith('~') ? line[1..] : "    " + line))}\n"
            + "Debug.Print TypeName(r) & \" \" & r & IIf(Len(Tr), \" <\" & Trim$(Tr) & \">\", \"\")\nExit Sub\nE: Debug.Print \"err \" & Err.Number & \" \" & Err.Description\nEnd Sub\nMain\n";
        try
        {
            await Interpreter(program).Execute();
        }
        catch (VBCompileErrorException refusal)
        {
            return "refused: " + refusal.Message.ReplaceLineEndings("\n").Replace("Compile error:\n\n", "");
        }
        catch (Exception other)
        {
            return $"{other.GetType().Name}: {other.Message}";
        }
        return string.Join("; ", debug.Select(said => said.Value));
    }
}
