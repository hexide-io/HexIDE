using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// <c>Dim o As New C1</c> (#435), which stopped the program before it ran. The variable holds Nothing until it is used, and
/// every use makes the object: <c>o Is Nothing</c> and <c>TypeName(o)</c> as much as <c>o.Go</c>. After
/// <c>Set o = Nothing</c> the next use makes another. Each transcript is what <c>vb6.exe</c> logged for the same program
/// under en-GB, native and p-code agreeing (the oracle's "As New").
/// </summary>
public class AsNewTests : BaseVBTestFixture
{
    private static List<Vb6Value> Lines(string transcript) =>
        [.. transcript.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0).Select(l => new Vb6Value(l))];

    // Each statement's outcome: "ok", or the error it raised.
    private const string Helper = """
        Public Made As Long
        Private Sub R(ByVal label As String)
            If Err.Number <> 0 Then Debug.Print label & " -> err " & Err.Number Else Debug.Print label & " -> ok"
            Err.Clear
        End Sub

        """;

    // Numbers each object it makes, and says when it starts and ends.
    private const string C1 = """
        Public Name As String
        Public Id As Long
        Private Sub Class_Initialize()
            Made = Made + 1
            Id = Made
            Debug.Print "  init " & Id
        End Sub
        Private Sub Class_Terminate()
            If Name = "" Then Debug.Print "  term " & Id Else Debug.Print "  term " & Id & " " & Name
        End Sub
        Public Sub Go()
            Debug.Print "  go " & Id
        End Sub

        """;

    private const string C2 = """
        Private Sub Class_Initialize()
            Debug.Print "  C2 init raises"
            Err.Raise 5
        End Sub
        Public Sub Go()
            Debug.Print "  C2 go"
        End Sub

        """;

    private const string H = """
        Private m As New C1
        Public o As New C1
        Public c As New Collection
        Public Sub Touch()
            m.Name = "field"
            m.Go
        End Sub
        Private Sub Class_Terminate()
            Debug.Print "  H term"
        End Sub

        """;

    // The issue's own class.
    private const string Went = """
        Public Sub Go()
            Debug.Print "went"
        End Sub

        """;

    [Fact]
    public async Task The_issues_own_program_runs()
    {
        await RunClasses("""
            Dim o As New Went
            o.Go

            """, ("Went", Went));

        AssertDebugLog(Lines("""
            went
            """));
    }

    [Fact]
    public async Task Every_use_makes_the_object_and_nothing_else_does()
    {
        await RunClasses(Helper + """
            Private Sub TakesRef(x As C1)
                Debug.Print "  in TakesRef, x Is Nothing " & (x Is Nothing)
            End Sub
            Private Sub TakesVal(ByVal x As C1)
                Debug.Print "  in TakesVal, x Is Nothing " & (x Is Nothing)
            End Sub
            Private Sub TakesVariant(ByVal x As Variant)
                Debug.Print "  in TakesVariant, TypeName(x) " & TypeName(x)
            End Sub
            Private Sub Untouched()
                Dim o As New C1
                Debug.Print "untouched:"
            End Sub
            Private Sub Uses()
                On Error Resume Next
                Dim o As New C1, p As C1, v As Variant
                Debug.Print "uses:"
                Debug.Print "  Is Nothing " & (o Is Nothing)
                Set o = Nothing
                Debug.Print "  TypeName " & TypeName(o)
                Set o = Nothing
                Debug.Print "  VarType " & VarType(o) & ", IsObject " & IsObject(o) & ", TypeOf Is C1 " & (TypeOf o Is C1)
                Set o = Nothing
                Set p = o: Debug.Print "  Set p = o, p Is Nothing " & (p Is Nothing)
                Set p = Nothing: Set o = Nothing
                Set v = o: Debug.Print "  Set v = o, TypeName(v) " & TypeName(v)
                Set v = Nothing: Set o = Nothing
                v = o: R "  v = o"
                Set o = Nothing
                TakesRef o: Debug.Print "  after TakesRef, o.Id " & o.Id
                Set o = Nothing
                TakesVal o
                Set o = Nothing
                TakesVariant o
                Set o = Nothing
                With o: .Name = "w": End With
                Set o = Nothing
                Debug.Print "  o Is p " & (o Is p)
                Set o = Nothing
                Debug.Print "  p Is o " & (p Is o)
                Debug.Print "  leaving"
            End Sub
            Private Sub NotUses()
                Dim o As New C1, q As New C1
                Debug.Print "not uses:"
                Set o = Nothing
                Debug.Print "  after Set o = Nothing, untouched"
                Set q = New C1
                Debug.Print "  after Set q = New C1"
                Debug.Print "  leaving"
            End Sub

            Untouched
            Uses
            NotUses

            """, ("C1", C1));

        AssertDebugLog(Lines("""
            untouched:
            uses:
              init 1
              Is Nothing False
              term 1
              init 2
              TypeName C1
              term 2
              init 3
              VarType 9, IsObject True, TypeOf Is C1 True
              term 3
              init 4
              Set p = o, p Is Nothing False
              term 4
              init 5
              Set v = o, TypeName(v) C1
              term 5
              init 6
              v = o -> err 438
              term 6
              init 7
              in TakesRef, x Is Nothing False
              after TakesRef, o.Id 7
              term 7
              init 8
              in TakesVal, x Is Nothing False
              term 8
              init 9
              in TakesVariant, TypeName(x) C1
              term 9
              init 10
              term 10 w
              init 11
              o Is p False
              term 11
              init 12
              p Is o False
              leaving
              term 12
            not uses:
              after Set o = Nothing, untouched
              init 13
              after Set q = New C1
              leaving
              term 13
            """));
    }

    [Fact]
    public async Task Set_to_Nothing_the_next_use_makes_another()
    {
        await RunClasses(Helper + """
            Private Sub Clear(x As C1)
                Set x = Nothing
                Debug.Print "  in Clear, x Is Nothing " & (x Is Nothing)
            End Sub
            Private Sub ClearSameName(o As C1)
                Set o = Nothing
                Debug.Print "  in ClearSameName, o Is Nothing " & (o Is Nothing)
            End Sub
            Private Sub Again()
                Dim o As New C1, p As C1
                Debug.Print "again:"
                o.Name = "first": o.Go
                Set o = Nothing
                Debug.Print "  after Set o = Nothing"
                o.Go
                Debug.Print "  o.Name now [" & o.Name & "]"
                Set o = p
                Debug.Print "  after Set o = p, p Nothing"
                o.Go
                Set p = o
                Set o = Nothing
                Debug.Print "  p still holds " & p.Id
                o.Go
                Debug.Print "  p Is o " & (p Is o)
                Debug.Print "  leaving"
            End Sub
            Private Sub ByRefClear()
                Dim o As New C1
                Debug.Print "a ByRef callee:"
                o.Go
                Clear o
                Debug.Print "  back"
                o.Go
                ClearSameName o
                Debug.Print "  back again"
                o.Go
                Debug.Print "  leaving"
            End Sub
            Private Sub TwoInOne()
                Dim a As New C1, b As New C1
                Debug.Print "two in one Dim:"
                b.Go
                a.Go
                Debug.Print "  leaving"
            End Sub
            Private Sub LoopVariable()
                Dim o As New C1, c As Collection, x As C1
                Debug.Print "a For Each variable:"
                Set c = New Collection
                Set x = New C1: x.Name = "a": c.Add x
                Set x = New C1: x.Name = "b": c.Add x
                Set x = Nothing
                For Each o In c
                    Debug.Print "  loop " & o.Name
                Next
                Debug.Print "  after the loop"
                o.Go
                Set c = Nothing
                Dim q As New C1, e As Collection
                Set e = New Collection
                Debug.Print "  over an empty Collection:"
                For Each q In e
                    Debug.Print "  never"
                Next
                Debug.Print "  after the empty loop"
                Debug.Print "  leaving"
            End Sub
            Private Sub InLoop()
                Dim i As Long
                Debug.Print "Dim in a loop:"
                For i = 1 To 3
                    Dim q As New C1
                    q.Go
                Next
                Debug.Print "  leaving"
            End Sub

            Again
            ByRefClear
            TwoInOne
            InLoop
            LoopVariable

            """, ("C1", C1));

        AssertDebugLog(Lines("""
            again:
              init 1
              go 1
              term 1 first
              after Set o = Nothing
              init 2
              go 2
              o.Name now []
              term 2
              after Set o = p, p Nothing
              init 3
              go 3
              p still holds 3
              init 4
              go 4
              p Is o False
              leaving
              term 4
              term 3
            a ByRef callee:
              init 5
              go 5
              term 5
              in Clear, x Is Nothing True
              back
              init 6
              go 6
              term 6
              in ClearSameName, o Is Nothing True
              back again
              init 7
              go 7
              leaving
              term 7
            two in one Dim:
              init 8
              go 8
              init 9
              go 9
              leaving
              term 9
              term 8
            Dim in a loop:
              init 10
              go 10
              go 10
              go 10
              leaving
              term 10
            a For Each variable:
              init 11
              init 12
              init 13
              term 13
              loop a
              loop b
              after the loop
              init 14
              go 14
              term 11 a
              term 12 b
              over an empty Collection:
              init 15
              term 15
              after the empty loop
              leaving
              term 14
            """));
    }

    [Fact]
    public async Task A_Collection_a_module_variable_and_a_class_field_make_theirs_the_same_way()
    {
        await RunClasses("""
            Public Made As Long
            Dim mo As New C1
            Private Sub Collections()
                Dim c As New Collection, d As New Collection, e As New Collection, f As New Collection, g As New Collection
                Dim v As Variant
                Debug.Print "collections:"
                c.Add 1: c.Add 2
                Debug.Print "  c.Count " & c.Count
                Set c = Nothing
                Debug.Print "  c.Count after Set c = Nothing " & c.Count
                For Each v In d
                    Debug.Print "  never"
                Next
                Debug.Print "  after For Each over an untouched one"
                Debug.Print "  e Is Nothing " & (e Is Nothing)
                Debug.Print "  TypeName(f) " & TypeName(f) & ", f.Count " & f.Count
                On Error Resume Next
                g(1) = 5
                Debug.Print "  g(1) = 5 on an untouched one -> err " & Err.Number & ", g.Count " & g.Count
            End Sub
            Private Sub Fields()
                Dim h As H
                Debug.Print "fields:"
                Set h = New H
                Debug.Print "  made H"
                h.Touch
                h.c.Add 5
                Debug.Print "  h.c.Count " & h.c.Count
                h.o.Go
                Set h.o = Nothing
                Debug.Print "  after Set h.o = Nothing"
                h.o.Go
                Set h.c = Nothing
                Debug.Print "  h.c.Count after Set h.c = Nothing " & h.c.Count
                Set h = Nothing
                Debug.Print "  after Set h = Nothing"
            End Sub

            Debug.Print "module:"
            mo.Go
            mo.Go
            Set mo = Nothing
            Debug.Print "  after Set mo = Nothing"
            mo.Go
            Set mo = Nothing
            Collections
            Fields
            Debug.Print "end"

            """, ("C1", C1), ("H", H));

        AssertDebugLog(Lines("""
            module:
              init 1
              go 1
              go 1
              term 1
              after Set mo = Nothing
              init 2
              go 2
              term 2
            collections:
              c.Count 2
              c.Count after Set c = Nothing 0
              after For Each over an untouched one
              e Is Nothing False
              TypeName(f) Collection, f.Count 0
              g(1) = 5 on an untouched one -> err 5, g.Count 0
            fields:
              made H
              init 3
              go 3
              h.c.Count 1
              init 4
              go 4
              term 4
              after Set h.o = Nothing
              init 5
              go 5
              h.c.Count after Set h.c = Nothing 0
              H term
              term 3 field
              term 5
              after Set h = Nothing
            end
            """));
    }

    [Fact]
    public async Task An_Initialize_that_raises_raises_at_every_use()
    {
        await RunClasses(Helper + """
            Private Sub Raises()
                On Error Resume Next
                Dim e As New C2
                Debug.Print "raises:"
                e.Go: R "  e.Go"
                e.Go: R "  e.Go again"
                Debug.Print "  Is Nothing " & (e Is Nothing): R "  Is Nothing"
            End Sub
            Private Sub Handled()
                On Error GoTo Handler
                Dim e As New C2
                Debug.Print "with a handler:"
                e.Go
                Debug.Print "  after"
                Exit Sub
            Handler:
                Debug.Print "  handler " & Err.Number
            End Sub

            Raises
            Handled

            """, ("C2", C2));

        AssertDebugLog(Lines("""
            raises:
              C2 init raises
              e.Go -> err 5
              C2 init raises
              e.Go again -> err 5
              C2 init raises
              Is Nothing -> err 5
            with a handler:
              C2 init raises
              handler 5
            """));
    }

    [Theory]
    [InlineData("Dim x As New Integer", "*Syntax error*")]
    [InlineData("Dim x As New String", "*Syntax error*")]
    [InlineData("Dim x As New Variant", "*Syntax error*")]
    [InlineData("Dim x As New Object", "*Syntax error*")]
    [InlineData("Dim x As New E", "*Invalid use of New keyword*")]
    [InlineData("Dim x As New U", "*Invalid use of New keyword*")]
    [InlineData("Dim d As New Collection: d = 5", "*Argument not optional*")]
    public async Task What_VB6_refuses_to_compile_is_refused(string statement, string message)
    {
        var run = () => Run("""
            Private Enum E
                One
            End Enum
            Private Type U
                n As Long
            End Type

            """ + statement + "\n");

        (await run.Should().ThrowAsync<VBCompileErrorException>()).WithMessage(message);
    }

    [Fact]
    public async Task An_undeclared_As_New_type_with_no_references_keeps_the_existing_diagnostic()
    {
        var run = () => Run("Dim x As New UnknownClass\n");
        await run.Should().ThrowAsync<VBCompileErrorException>().WithMessage("*User-defined type not defined: UnknownClass");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_Type_field_makes_its_object_on_use_and_a_copy_shares_it(bool copy)
    {
        await RunClasses(Helper + """
            Private Type T
                m As New C1
                n As Long
            End Type
            Sub Probe()
                Dim t As T
                Debug.Print Made
                t.n = 1
                Debug.Print Made
                t.m.Go
                Debug.Print t.m Is Nothing

            """ + (copy ? "Dim u As T\nu = t\nDebug.Print u.m Is t.m\n" : "") + """
            End Sub
            Probe

            """, ("C1", C1));

        var expected = new List<Vb6Value> { new(0L), new(0L), new("  init 1"), new("  go 1"), new(false) };
        if (copy) expected.Add(new Vb6Value(true));
        expected.Add(new Vb6Value("  term 1"));
        AssertDebugLog(expected);
    }

    // Measured native and p-code: #4150's 2026-11-16 table; core rules in
    // docs/vb6-fidelity-oracle/as-new.md, "Arrays, a Type's field, and a Static".
    private const string Counted = """
        Public Id As Long
        Public X As Long
        Private Sub Class_Initialize()
            Made = Made + 1
            Id = Made
        End Sub
        Private Sub Class_Terminate()
            Terms = Terms + 1
        End Sub
        """;

    [Fact]
    public async Task Array_elements_make_independently_and_Erase_releases_every_made_element()
    {
        await RunClasses("""
            Public Made As Long, Terms As Long
            Dim a(3) As New Class1
            Debug.Print Made
            a(1).X = 5
            Debug.Print Made, a(1).X, Made
            Debug.Print a(2) Is Nothing, Made
            Set a(1) = Nothing
            Debug.Print Terms, Made
            Debug.Print a(1) Is Nothing, a(1).Id, a(1).X
            Debug.Print TypeName(a(3)), Made
            Dim o As Variant, visits As Long, nothingCount As Long
            For Each o In a
                visits = visits + 1
                If o Is Nothing Then nothingCount = nothingCount + 1
            Next
            Debug.Print visits, nothingCount, Made
            Set o = Nothing
            Dim obj As Object
            Set obj = a(0)
            Debug.Print obj Is Nothing, Made
            Set obj = Nothing
            Erase a
            Debug.Print Terms
            Debug.Print a(0) Is Nothing, Made

            """, ("Class1", Counted));
        AssertDebugLog([new(0L), new(1L), new(5L), new(1L), new(false), new(2L),
            new(1L), new(2L), new(false), new(3L), new(0L), new("Class1"), new(4L),
            new(4L), new(1L), new(4L), new(false), new(5L), new(5L), new(false), new(6L)]);
    }

    [Theory]
    [InlineData("Dim c(1) As New Class1")]
    [InlineData("Dim c() As New Class1\nReDim c(2)")]
    [InlineData("ReDim c(1) As New Class1")]
    public async Task Local_and_redimensioned_arrays_make_nothing_until_use_and_release_on_return(string declaration)
    {
        await RunClasses("Public Made As Long, Terms As Long\nSub Probe()\n" + declaration + """

            Debug.Print Made
            c(0).X = 1
            Debug.Print Made
            End Sub
            Probe
            Debug.Print Terms

            """, ("Class1", Counted));
        AssertDebugLog([new(0L), new(1L), new(1L)]);
    }

    [Fact]
    public async Task Explicit_New_makes_only_one_and_intrinsics_each_make_their_element()
    {
        await RunClasses("""
            Public Made As Long, Terms As Long
            Dim d(1) As New Class1, e(1) As New Class1
            Set d(0) = New Class1
            Debug.Print Made, d(0).Id, Made
            Debug.Print IsObject(e(0)), Made, VarType(e(1)), Made

            """, ("Class1", Counted));
        AssertDebugLog([new(1L), new(1L), new(1L), new(true), new(2L), new(9L), new(3L)]);
    }

    [Theory]
    [InlineData("Dim s(1) As New Collection", "s(0)")]
    [InlineData("Public s(1) As New Collection", "Module1.s(0)")]
    [InlineData("Dim s(1, 1) As New Collection", "s(0, 1)")]
    [InlineData("Sub Probe()\nStatic s(1) As New Collection", "s(0)")]
    public async Task Collection_arrays_use_the_same_lazy_storage(string declaration, string element)
    {
        var store = element.Replace("Module1.", "");
        var code = declaration + "\n" + element + ".Add 1\nDebug.Print " + element + ".Count\nSet " + store
            + " = Nothing\nDebug.Print " + element + ".Count\n";
        if (declaration.StartsWith("Sub")) code += "End Sub\nProbe\n";
        await Run(code);
        AssertDebugLog([new(1L), new(0L)]);
    }
    // VB6 SP6 native/p-code measurements: #4605, rows 6–8.
    [Theory]
    [InlineData("Public g As New C", "g")]
    [InlineData("Public ga(1) As New C", "ga(1)")]
    [InlineData("Public Type TT\n m As New C\nEnd Type\nPublic t As TT", "t.m")]
    public async Task Initialize_can_read_its_own_auto_new_slot(string declaration, string slot)
    {
        await RunClasses("Public Made As Long\n" + declaration + "\nDim v As Long\nv = " + slot
            + ".Tag\nDebug.Print Made, Err.Number\n", ("C", """
            Public Tag As Long
            Private Sub Class_Initialize()
                Made = Made + 1
                If Made <= 3 Then

            """ + "Debug.Print " + slot + " Is Nothing, " + slot + " Is Me\n" + """
                End If
            End Sub

            """));
        AssertDebugLog([new(false), new(true), new(1L), new(0L)]);
    }
}
