using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

public class MemberCallParenthesesTests : BaseVBTestFixture
{
    [Theory]
    [InlineData("k.Bump(x)", 7)]
    [InlineData("k.Bump (x)", 7)]
    [InlineData("k.Bump x", 8)]
    [InlineData("Call k.Bump(x)", 8)]
    public async Task Parenthesised_statement_argument_is_a_copy(string call, int expected)
    {
        // #1064: the unspaced form runs as the spaced form does; parentheses pass a copy.
        await RunClasses($"Dim k As Counter, x As Long\nSet k = New Counter\nx = 7\n{call}\nDebug.Print x\n",
            ("Counter", "Public Sub Bump(ByRef x As Long)\nx = x + 1\nEnd Sub\n"));
        AssertDebugLog([new Vb6Value((long)expected)]);
    }

    // The oracle built these four forms in native and p-code. The printed values follow from these assignments.
    // https://github.com/hexide-io/HexIDE/issues/5832
    [Theory]
    [InlineData("Module2.Foo .Objs(0).Value, 1", 7L)]
    [InlineData("Foo .Items(0), 1", 5L)]
    [InlineData("Module2.Foo .Items(0), 1", 5L)]
    [InlineData("Foo .Objs(0).Value, 1", 7L)]
    public async Task Statement_call_evaluates_its_arguments_against_the_With_target(string call, long expected)
    {
        var vb = new BasicInterpreter(new MockStdLib(debug, written, dialogs, SettingsStore), context, rootEnv,
            $"""
            Option Explicit

            Public Sub Bar4()
                Dim x As T1
                Set x.Objs(0) = New Class1
                x.Objs(0).Value = 7
                x.Items(0) = 5
                With x
                    {call}
                End With
            End Sub
            """, "ModD", [("Module2", """
            Option Explicit

            Public Type T1
                Items(1) As Long
                Objs(1) As Class1
            End Type

            Public Sub Foo(ByVal a As Long, ByVal b As Long)
                Debug.Print a
                Debug.Print b
            End Sub

            Sub Main()
                Bar4
            End Sub
            """)], [("Class1", "Option Explicit\nPublic Value As Long\n")]);

        await vb.RunStartupSubMain();

        AssertDebugLog([new Vb6Value(expected), new Vb6Value(1L)]);
    }
}
