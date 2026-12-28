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
    [InlineData("Module2.Bar .Objs(0).Child.Items(1)", 21L)]
    [InlineData("Module2.Foo .Objs(0).Child.Items(1), 1", 21L, 1L)]
    [InlineData("Module2.Bar .Objs(0).Fn(2)", 102L)]
    [InlineData("Module2.Bar .Objs(0).Value + 1", 8L)]
    [InlineData("Module2.Bar .Objs(0).Value = 7", -1L)]
    [InlineData("y.Child.M .Objs(0).Value", "Class2.M", 7L)]
    [InlineData("Module2.Bar (.Objs(0).Value)", 7L)]
    [InlineData("Call Module2.Bar(.Objs(0).Value)", 7L)]
    [InlineData("y.M .Objs(0).Value", "Class1.M", 7L)]
    public async Task Statement_call_evaluates_single_and_longer_With_relative_arguments(string call, params object[] expected)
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
                Dim y As Class1
                Set y = New Class1
                Set y.Child = New Class2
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
            [("Class1", """
                Option Explicit
                Public Value As Long
                Public Child As Class2

                Public Function Fn(ByVal n As Long) As Long
                    Fn = 100 + n
                End Function

                Public Sub M(ByVal a As Long)
                    Debug.Print "Class1.M"
                    Debug.Print a
                End Sub
                """),
             ("Class2", """
                Option Explicit
                Public X As Long

                Public Function Items(ByVal i As Long) As Long
                    Items = 20 + i
                End Function

                Public Sub M(ByVal a As Long)
                    Debug.Print "Class2.M"
                    Debug.Print a
                End Sub
                """)]);

        await vb.RunStartupSubMain();

        AssertDebugLog([.. expected.Select(value => value is string name ? new Vb6Value(name) : new Vb6Value((long)value))]);
    }

    // Measured on VB6 SP6 (#8630), native and p-code alike: a space before the dot always starts an argument inside a With.
    [Theory]
    [InlineData("o.Take .Sub1.Label", "inner 0")]
    [InlineData("o.Take .Sub1.Label, 1", "inner 1")]
    [InlineData("o.Inner.Take .Sub1.Label", "inner 0")]
    [InlineData("o.Take .Label", "outer 0")]
    [InlineData("o.Take 1, .N", "1 3")]
    [InlineData("o.Take v:=.Sub1.Label", "inner 0")]
    [InlineData("o.Take .Sub1.Label & .Label", "innerouter 0")]
    [InlineData("Call o.Take(.Sub1.Label)", "inner 0")]
    [InlineData("o.Take _\n(.Sub1.Label)", "inner 0")]
    [InlineData("If True Then o.Take .Sub1.Label Else o.Take .Label", "inner 0")]
    [InlineData("If False Then o.Take .Sub1.Label Else o.Take .Label", "outer 0")]
    [InlineData(".Sub1.Echo .Sub1.Label", "echo inner")]
    [InlineData("c.Add .Sub1.Label\nDebug.Print c(1)", "inner")]
    // A line continuation counts as no space, so the dot carries on the expression above it.
    [InlineData("o.Inner _\n    .Inner _\n    .Take .Sub1.Label", "inner 0")]
    public async Task A_With_member_after_a_space_is_the_argument(string call, string shown)
    {
        await RunClasses("Dim p As New Part, o As New Taker, c As New Collection\nSet p.Sub1 = New Part\np.Label = \"outer\"\np.N = 3\np.Sub1.Label = \"inner\"\n"
                + $"With p\n{call}\nEnd With\n",
            ("Part", "Public Label As String\nPublic N As Long\nPublic Sub1 As Part\nPublic Sub Echo(ByVal v As Variant)\nDebug.Print \"echo \" & v\nEnd Sub\n"),
            ("Taker", "Public Sub Take(ByVal v As Variant, Optional ByVal n As Long)\nDebug.Print v & \" \" & n\nEnd Sub\n"
                + "Public Property Get Inner() As Taker\nSet Inner = Me\nEnd Property\n"));

        AssertDebugLog([shown]);
    }
}
