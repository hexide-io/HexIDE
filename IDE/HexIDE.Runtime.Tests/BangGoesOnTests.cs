using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>What starts with a bang, or holds two in a row, goes on like any other expression: a dot, another bang, or an index (#8735, #8821). Each row is VB6 SP6's own
/// answer, native and p-code alike: docs/vb6-fidelity-oracle/a-collections-item-by-bang-or-index-and-what-follows-it.md and
/// a-control-reached-through-a-form-and-a-bang.md.</summary>
public class BangGoesOnTests : BaseVBTestFixture
{
    private const string Thing = "Public N As Long, Label As String\nPublic Kid As Collection, Col As Collection\nPublic Sub Take(ByVal a As Variant, Optional ByVal b As Long)\n"
        + "Debug.Print \"Take \" & a & \" \" & CStr(b)\nEnd Sub\n";

    // `c` holds A 5, B "x", Total 2.5, Next 7, `a b` 3, Loop 4, Sub (a Collection whose A is 11), Obj (a Thing whose N is 6) and k (a Collection with a Thing under m).
    private Task Go(string lines) => RunClasses("""
        Go
        Sub Go()
            Dim c As New Collection, s As New Collection, k As New Collection, col As New Collection, t As New Thing, m As New Thing, i As Integer, v As Variant, r As Variant, x As Variant
            c.Add 5, "A": c.Add "x", "B": c.Add 2.5, "Total": c.Add 7, "Next": c.Add 3, "a b": c.Add 4, "Loop"
            s.Add 11, "A": c.Add s, "Sub"
            t.N = 6: Set t.Kid = s: Set t.Col = col: c.Add t, "Obj"
            m.Label = "in m": k.Add m, "m": col.Add m, "m": c.Add k, "k"

        """ + lines + """

        End Sub
        Function Two(ByVal a As Variant, ByVal b As Variant) As String
            Two = "<" & a & "," & b & ">"
        End Function
        Sub Inc(ByVal a As Variant)
            Debug.Print "Inc " & a
        End Sub

        """, ("Thing", Thing));

    [Theory]
    [InlineData("r = !Obj.N", "6")]
    [InlineData("r = (!Obj.N)", "6")]
    [InlineData("r = ![Obj].N", "6")]
    [InlineData("r = .Item(\"Obj\").N", "6")]
    [InlineData("r = 1 + !Obj.N", "7")]
    [InlineData("r = Not !Obj.N", "-7")]
    [InlineData("r = !Obj.N & \"\"", "6")]
    [InlineData("r = !Obj.Kid.Count", "1")]
    [InlineData("r = !Sub!A & \"y\"", "11y")]
    [InlineData("r = !Sub.Item(\"A\")", "11")]
    [InlineData("r = !Sub(1)", "11")]
    [InlineData("r = !Sub.Count", "1")]
    [InlineData("r = Two(1, !Obj.N)", "<1,6>")]
    [InlineData("r = Two(!Obj.N, 1)", "<6,1>")]
    [InlineData("r = Array(!Obj.N)(0)", "6")]
    [InlineData("!Obj.N = 9\nr = c!Obj.N", "9")]
    [InlineData("!Sub.Add 7, \"new\"\nr = c!Sub!new", "7")]
    [InlineData("With !Obj\nr = .N\nEnd With", "6")]
    [InlineData("If !Obj.N = 6 Then r = \"six\"", "six")]
    [InlineData("Select Case !Obj.N\nCase 6\nr = \"six\"\nEnd Select", "six")]
    [InlineData("For i = 1 To !Obj.N\nr = i\nNext", "6")]
    [InlineData("Set v = !Obj.Kid\nr = v.Count", "1")]
    [InlineData("r = !A", "5")]
    [InlineData("r = ![a b]", "3")]
    [InlineData("r = !Loop + !Next", "11")]
    public async Task A_leading_bang_in_a_With_goes_on(string lines, string expected)
    {
        await Go($"With c\n{lines}\nEnd With\nDebug.Print CStr(r)");

        AssertDebugLog([new Vb6Value(expected)]);
    }

    [Theory]
    [InlineData("With c\nInc !Obj.N\nEnd With", "Inc 6")]
    [InlineData("With c\nCall Inc(!Obj.N)\nEnd With", "Inc 6")]
    [InlineData("With c\n!Obj.Take \"x\"\nEnd With", "Take x 0")]
    [InlineData("c!k!m.Take \"x\"", "Take x 0")]
    [InlineData("c!k!m.Take \"x\", 5", "Take x 5")]
    [InlineData("c!Obj.Col!m.Take \"x\", 5", "Take x 5")]
    [InlineData("With c!k!m\n.Take \"x\"\nEnd With", "Take x 0")]
    [InlineData("With c!k(\"m\")\n.Take \"x\"\nEnd With", "Take x 0")]
    public async Task A_member_after_it_can_be_called(string lines, string expected)
    {
        await Go(lines);

        AssertDebugLog([new Vb6Value(expected)]);
    }

    [Theory]
    [InlineData("x = c!k!m.Label", "in m")]
    [InlineData("x = c!k!m.Label & \"!\"", "in m!")]
    [InlineData("c!k!m.Label = \"z\"\nx = m.Label", "z")]
    [InlineData("c!Obj.Col!m.Label = \"z\"\nx = m.Label", "z")]
    [InlineData("x = c!Sub(\"A\")", "11")]
    [InlineData("x = c!k!m.N", "0")]
    public async Task Two_bangs_in_a_row_go_on_too(string lines, string expected)
    {
        await Go(lines + "\nDebug.Print CStr(x)");

        AssertDebugLog([new Vb6Value(expected)]);
    }

    // VB6 refuses to build both.
    [Theory]
    [InlineData("Call c!k!m.Take(\"x\", 2)")]
    [InlineData("With c\nr = (!Obj).N\nEnd With")]
    public async Task What_VB6_refuses_is_refused(string lines)
    {
        await FluentActions.Awaiting(() => Go(lines)).Should().ThrowAsync<Exception>();
    }
}
