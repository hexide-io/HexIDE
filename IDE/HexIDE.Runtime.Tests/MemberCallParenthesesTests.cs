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

    // Measured on VB6 SP6 in native code and p-code. https://github.com/hexide-io/HexIDE/issues/5866
    [Theory]
    [InlineData("Module2.Bar .Objs(0).Value", 7L)]
    [InlineData("Module2.Bar .Objs(0).Child.X", 11L)]
    [InlineData("Module2.Foo .Objs(0).Child.X, 1", 11L, 1L)]
    [InlineData("Module2.Bar .Objs(0).Value ' a comment", 7L)]
    [InlineData("Module2.Bar .Objs(0).Value: Module2.Bar 9", 7L, 9L)]
    [InlineData("Bar .Objs(0).Child.X", 11L)]
    [InlineData("Bar .Objs(0).Value", 7L)]
    [InlineData("Module2.Foo .Objs(0).Value, 1", 7L, 1L)]
    [InlineData("Module2.Bar .Items(0)", 5L)]
    public async Task Statement_call_evaluates_single_and_longer_With_relative_arguments(string call, params long[] expected)
    {
        var vb = new BasicInterpreter(new MockStdLib(debug, written, dialogs, SettingsStore), context, rootEnv,
            $"""
            Option Explicit

            Public Sub Bar4()
                Dim x As T1
                Set x.Objs(0) = New Class1
                x.Objs(0).Value = 7
                Set x.Objs(0).Child = New Class2
                x.Objs(0).Child.X = 11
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

            Public Sub Bar(ByVal a As Long)
                Debug.Print a
            End Sub

            Public Sub Foo(ByVal a As Long, ByVal b As Long)
                Debug.Print a
                Debug.Print b
            End Sub

            Sub Main()
                Bar4
            End Sub
            """)],
            [("Class1", "Option Explicit\nPublic Value As Long\nPublic Child As Class2\n"),
             ("Class2", "Option Explicit\nPublic X As Long\n")]);

        await vb.RunStartupSubMain();

        AssertDebugLog([.. expected.Select(value => new Vb6Value(value))]);
    }
}
