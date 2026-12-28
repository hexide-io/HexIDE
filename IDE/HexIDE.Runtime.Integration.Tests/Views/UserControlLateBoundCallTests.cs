using System;
using System.Linq;
using Avalonia.Headless.XUnit;

namespace HexIDE.Runtime.Integration.Tests.Views;

public partial class UserControlKeyTests
{
    // The members of a placed UserControl's own, given the right arguments and the wrong ones, through every kind of variable that can
    // hold it: each line, and what VB6 SP6 printed for it, native and p-code (2026-12-24, #8230).
    [AvaloniaTheory]
    [InlineData("Object", "Uc1")]
    [InlineData("Variant", "Uc1")]
    [InlineData("Control", "Uc1")]
    [InlineData("Object", "Controls(\"Uc1\")")]
    public void Late_bound_calls_to_a_placed_control(string type, string control)
    {
        using var run = new Run("", blocks: Block("P.Dial", "Uc1", 0), controlCode: LateBoundMembers,
            formCode: LateBoundCalls.Replace("$$", type).Replace("@@", control));

        run.Faults.Should().BeEmpty();
        run.CompileErrors.Should().BeEmpty();
        run.Lib.Printed.Select(v => v.Value?.ToString()?.TrimEnd()).Should().Equal(LateBoundResults.ReplaceLineEndings("\n").Split('\n'));
    }

    private const string LateBoundMembers = """
        Option Explicit
        Public Sub S0()
            Debug.Print "    in S0"
        End Sub
        Public Sub S1(ByVal a As Variant)
            Debug.Print "    in S1 " & a
        End Sub
        Public Function F0() As Long
            Debug.Print "    in F0": F0 = 7
        End Function
        Public Property Get P0() As Long
            Debug.Print "    in P0": P0 = 3
        End Property
        Public Property Let P0(ByVal v As Long)
            Debug.Print "    in Let P0 " & v
        End Property
        Public Property Get P1(ByVal i As Long) As Long
            Debug.Print "    in P1 " & i: P1 = i
        End Property
        Public Property Let P1(ByVal i As Long, ByVal v As Long)
            Debug.Print "    in Let P1 " & i & " " & v
        End Property
        """;

    private const string LateBoundCalls = """"
        Option Explicit
        Private Function Boom(ByVal n As Long) As Variant
            Debug.Print "    boom " & n: Boom = n
        End Function
        Private Sub Form_Load()
            C0
            C1
            C2
            C3
            C4
            C5
            C6
            C7
            C8
            C9
            C10
            C11
            C12
            C13
            C14
            C15
            C16
            C17
            C18
            C19
            C20
        End Sub
        Sub C0()
            Dim h As $$, v As Variant
            Set h = @@
            On Error Resume Next
            Debug.Print "h.S0"
            h.S0
            Debug.Print "  " & Err.Number & " " & TypeName(v) & " " & v
        End Sub
        Sub C1()
            Dim h As $$, v As Variant
            Set h = @@
            On Error Resume Next
            Debug.Print "h.S0 1"
            h.S0 1
            Debug.Print "  " & Err.Number & " " & TypeName(v) & " " & v
        End Sub
        Sub C2()
            Dim h As $$, v As Variant
            Set h = @@
            On Error Resume Next
            Debug.Print "h.S1"
            h.S1
            Debug.Print "  " & Err.Number & " " & TypeName(v) & " " & v
        End Sub
        Sub C3()
            Dim h As $$, v As Variant
            Set h = @@
            On Error Resume Next
            Debug.Print "h.S1 1, 2"
            h.S1 1, 2
            Debug.Print "  " & Err.Number & " " & TypeName(v) & " " & v
        End Sub
        Sub C4()
            Dim h As $$, v As Variant
            Set h = @@
            On Error Resume Next
            Debug.Print "h.S1 z:=Boom(1)"
            h.S1 z:=Boom(1)
            Debug.Print "  " & Err.Number & " " & TypeName(v) & " " & v
        End Sub
        Sub C5()
            Dim h As $$, v As Variant
            Set h = @@
            On Error Resume Next
            Debug.Print "h.S1 a:=1"
            h.S1 a:=1
            Debug.Print "  " & Err.Number & " " & TypeName(v) & " " & v
        End Sub
        Sub C6()
            Dim h As $$, v As Variant
            Set h = @@
            On Error Resume Next
            Debug.Print "v = h.S0"
            v = h.S0
            Debug.Print "  " & Err.Number & " " & TypeName(v) & " " & v
        End Sub
        Sub C7()
            Dim h As $$, v As Variant
            Set h = @@
            On Error Resume Next
            Debug.Print "v = h.F0"
            v = h.F0
            Debug.Print "  " & Err.Number & " " & TypeName(v) & " " & v
        End Sub
        Sub C8()
            Dim h As $$, v As Variant
            Set h = @@
            On Error Resume Next
            Debug.Print "v = h.F0(1)"
            v = h.F0(1)
            Debug.Print "  " & Err.Number & " " & TypeName(v) & " " & v
        End Sub
        Sub C9()
            Dim h As $$, v As Variant
            Set h = @@
            On Error Resume Next
            Debug.Print "h.F0 1"
            h.F0 1
            Debug.Print "  " & Err.Number & " " & TypeName(v) & " " & v
        End Sub
        Sub C10()
            Dim h As $$, v As Variant
            Set h = @@
            On Error Resume Next
            Debug.Print "v = h.F0(z:=1)"
            v = h.F0(z:=1)
            Debug.Print "  " & Err.Number & " " & TypeName(v) & " " & v
        End Sub
        Sub C11()
            Dim h As $$, v As Variant
            Set h = @@
            On Error Resume Next
            Debug.Print "v = h.P0(1)"
            v = h.P0(1)
            Debug.Print "  " & Err.Number & " " & TypeName(v) & " " & v
        End Sub
        Sub C12()
            Dim h As $$, v As Variant
            Set h = @@
            On Error Resume Next
            Debug.Print "h.P0(1) = 2"
            h.P0(1) = 2
            Debug.Print "  " & Err.Number & " " & TypeName(v) & " " & v
        End Sub
        Sub C13()
            Dim h As $$, v As Variant
            Set h = @@
            On Error Resume Next
            Debug.Print "v = h.P1"
            v = h.P1
            Debug.Print "  " & Err.Number & " " & TypeName(v) & " " & v
        End Sub
        Sub C14()
            Dim h As $$, v As Variant
            Set h = @@
            On Error Resume Next
            Debug.Print "v = h.P1(1, 2)"
            v = h.P1(1, 2)
            Debug.Print "  " & Err.Number & " " & TypeName(v) & " " & v
        End Sub
        Sub C15()
            Dim h As $$, v As Variant
            Set h = @@
            On Error Resume Next
            Debug.Print "h.P1(1) = 3"
            h.P1(1) = 3
            Debug.Print "  " & Err.Number & " " & TypeName(v) & " " & v
        End Sub
        Sub C16()
            Dim h As $$, v As Variant
            Set h = @@
            On Error Resume Next
            Debug.Print "h.P1(i:=1) = 3"
            h.P1(i:=1) = 3
            Debug.Print "  " & Err.Number & " " & TypeName(v) & " " & v
        End Sub
        Sub C17()
            Dim h As $$, v As Variant
            Set h = @@
            On Error Resume Next
            Debug.Print "h.P1 = 2"
            h.P1 = 2
            Debug.Print "  " & Err.Number & " " & TypeName(v) & " " & v
        End Sub
        Sub C18()
            Dim h As $$, v As Variant
            Set h = @@
            On Error Resume Next
            Debug.Print "h.Gone"
            h.Gone
            Debug.Print "  " & Err.Number & " " & TypeName(v) & " " & v
        End Sub
        Sub C19()
            Dim h As $$, v As Variant
            Set h = @@
            On Error Resume Next
            Debug.Print "v = h.Gone"
            v = h.Gone
            Debug.Print "  " & Err.Number & " " & TypeName(v) & " " & v
        End Sub
        Sub C20()
            Dim h As $$, v As Variant
            Set h = @@
            On Error Resume Next
            Debug.Print "h.Tag = ""x"""
            h.Tag = "x"
            Debug.Print "  " & Err.Number & " " & TypeName(v) & " " & v
        End Sub
        """";

    private const string LateBoundResults = """
        h.S0
            in S0
          0 Empty
        h.S0 1
          450 Empty
        h.S1
          449 Empty
        h.S1 1, 2
          450 Empty
        h.S1 z:=Boom(1)
            boom 1
          448 Empty
        h.S1 a:=1
            in S1 1
          0 Empty
        v = h.S0
            in S0
          0 Empty
        v = h.F0
            in F0
          0 Long 7
        v = h.F0(1)
            in F0
          451 Empty
        h.F0 1
          450 Empty
        v = h.F0(z:=1)
          448 Empty
        v = h.P0(1)
            in P0
          451 Empty
        h.P0(1) = 2
            in P0
          451 Empty
        v = h.P1
          449 Empty
        v = h.P1(1, 2)
          450 Empty
        h.P1(1) = 3
            in Let P1 1 3
          0 Empty
        h.P1(i:=1) = 3
            in Let P1 1 3
          0 Empty
        h.P1 = 2
          449 Empty
        h.Gone
          438 Empty
        v = h.Gone
          438 Empty
        h.Tag = "x"
          0 Empty
        """;
}
