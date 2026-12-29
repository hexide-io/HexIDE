using System.Text;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// True beside a Byte, and Empty and the words of a String as a Boolean and a Date (#8383). Every row is VB6 SP6's, p-code, from
/// docs/vb6-fidelity-oracle/true-in-a-byte-and-the-words-cbool-reads.md. The words CBool takes are in <see cref="BooleanWordTests"/>.
/// </summary>
public class BooleanInAByteTests : BaseVBTestFixture
{
    private const string Declared = "Dim bt As Boolean, bf As Boolean, vt As Variant, vf As Variant, by As Byte, r As Variant, e As Variant, n As Integer, i As Integer\n"
        + "bt = True: vt = True: vf = False\nOn Error Resume Next\n";

    [Theory]
    [InlineData("r = CByte(bt)", "0 255")]
    [InlineData("r = CByte(CVar(bt))", "0 255")]
    [InlineData("r = CByte(vt)", "0 255")]
    [InlineData("r = CByte(bf)", "0 0")]
    [InlineData("by = (i < 0): r = by", "0 0")]
    [InlineData("by = (i = 0): r = by", "0 255")]
    [InlineData("by = 9: by = vf: r = by", "0 0")]
    [InlineData("r = LenB(ChrB(bt)) & \" \" & AscB(ChrB(bt))", "0 1 255")]
    [InlineData("r = Len(String$(2, bt)) & \" \" & Asc(String$(2, bt))", "0 2 255")]
    [InlineData("r = CInt(CByte(bt))", "0 255")]
    [InlineData("r = CByte(bt) + 1", "0 256")]
    [InlineData("by = 9: by = bt + 0: r = by", "6 9")]
    [InlineData("by = 9: by = Not bt: r = by", "0 0")]
    [InlineData("by = bt And 1: r = by", "0 1")]
    [InlineData("by = Abs(bt): r = by", "0 1")]
    [InlineData("by = -bt: r = by", "0 1")]
    [InlineData("by = 255: r = (by = bt) & (by = vt)", "0 TrueTrue")]
    [InlineData("by = 254: r = by < bt", "0 True")]
    [InlineData("by = 5: r = by + bt", "0 4")]
    [InlineData("by = 5: r = by * bt", "0 -5")]
    [InlineData("by = 5: r = by And bt", "0 5")]
    [InlineData("by = 5: r = by Xor bt", "0 -6")]
    [InlineData("by = 5: r = by Eqv bt", "0 5")]
    [InlineData("by = 5: r = TypeName(by * bt) & TypeName(by Eqv bt)", "0 IntegerInteger")]
    [InlineData("by = 2: r = bt ^ by", "0 1")]
    [InlineData("Dim dd As Date: dd = bt: r = CDbl(dd)", "0 -1")]
    [InlineData("r = CDec(bt)", "0 -1")]
    [InlineData("n = 0: For by = bt To 255: n = n + 1: If n > 8 Then Exit For\nNext\nr = n & \" \" & by", "6 1 255")]
    [InlineData("n = 0: For by = vt To 255: n = n + 1: If n > 8 Then Exit For\nNext\nr = n & \" \" & by", "6 1 255")]
    [InlineData("n = 0: For by = 0 To bt: n = n + 1: If n > 8 Then Exit For\nNext\nr = n & \" \" & by", "0 9 8")]
    [InlineData("n = 0: For by = 0 To vt: n = n + 1: If n > 8 Then Exit For\nNext\nr = n & \" \" & by", "0 9 8")]
    [InlineData("n = 0: For by = 0 To 5 Step bt: n = n + 1: If n > 8 Then Exit For\nNext\nr = n & \" \" & by", "0 1 255")]
    [InlineData("n = 0: For by = 5 To 0 Step bt: n = n + 1: If n > 8 Then Exit For\nNext\nr = n & \" \" & by", "0 0 5")]
    [InlineData("n = 0: For by = False To 2: n = n + 1: If n > 8 Then Exit For\nNext\nr = n & \" \" & by", "0 3 3")]
    [InlineData("If \"#TRUE#\" Then r = \"then\"", "0 then")]
    [InlineData("r = \"\": If \" True \" Then n = 1", "13 ")]
    [InlineData("r = \"\": r = Not \"#TRUE#\"", "13 ")]
    [InlineData("n = 3: n = \"True\": r = n", "13 3")]
    [InlineData("by = 3: by = \"#TRUE#\": r = by", "13 3")]
    [InlineData("Dim x As Double: x = 3: x = \"False\": r = x", "13 3")]
    [InlineData("r = TypeName(CDate(e)) & CDbl(CDate(e))", "0 Date0")]
    [InlineData("r = TypeName(CVDate(e)) & CDbl(CVDate(e))", "0 Date0")]
    public async Task A_Boolean_beside_a_Byte(string statements, string expected)
    {
        await Run($"{Declared}{statements}\nDebug.Print Err.Number & \" \" & r");
        AssertDebugLog([new Vb6Value(expected)]);
    }

    // Which of the Bytes 0, 1, 254 and 255 each Case matches. Native code answers ten of these 34 another way.
    [Theory]
    [InlineData("True", "- - - -")]
    [InlineData("bt", "- - - -")]
    [InlineData("vt", "- - - Y")]
    [InlineData("False", "Y - - -")]
    [InlineData("bf", "Y - - -")]
    [InlineData("vf", "Y - - -")]
    [InlineData("True To 255", "Y Y Y Y")]
    [InlineData("0 To True", "Y Y Y Y")]
    [InlineData("bt To 255", "Y Y Y Y")]
    [InlineData("Is = True", "- - - -")]
    [InlineData("Is = bt", "- - - -")]
    [InlineData("Is < True", "Y Y Y -")]
    [InlineData("Is > True", "- - - -")]
    [InlineData("Is > bt", "- - - -")]
    [InlineData("Is <> True", "Y Y Y Y")]
    [InlineData("Is <> bt", "Y Y Y Y")]
    [InlineData("Is <> vt", "Y Y Y -")]
    [InlineData("Is >= True", "- - - Y")]
    [InlineData("Is <= True", "Y Y Y Y")]
    [InlineData("Is >= bt", "- - - Y")]
    [InlineData("Is <= bt", "Y Y Y Y")]
    [InlineData("Is < bt", "Y Y Y -")]
    [InlineData("Is < vt", "Y Y Y -")]
    [InlineData("Is > vt", "- - - -")]
    [InlineData("Is >= vt", "- - - Y")]
    [InlineData("Is <= vt", "Y Y Y Y")]
    [InlineData("vt To 255", "- - - Y")]
    [InlineData("0 To vt", "Y Y Y Y")]
    [InlineData("0 To bt", "Y Y Y Y")]
    [InlineData("True To True", "- - - -")]
    [InlineData("bt To bt", "- - - -")]
    [InlineData("False To True", "- - - -")]
    [InlineData("(by = by)", "- - - -")]
    [InlineData("i > 0", "Y - - -")]
    public async Task A_Byte_in_Select_Case(string test, string expected)
    {
        await Run($"""
            {Declared}
            Dim s As String, k As Integer
            For k = 1 To 4
                by = Choose(k, 0, 1, 254, 255)
                Select Case by
                    Case {test}
                        s = s & " Y"
                    Case Else
                        s = s & " -"
                End Select
            Next
            Debug.Print Err.Number & s
            """);
        AssertDebugLog([new Vb6Value("0 " + expected)]);
    }

    [Fact]
    public async Task A_Byte_in_a_range_with_a_Boolean()
    {
        var rows = File.ReadAllLines(Path.Join(RepoTree.Root(), "IDE", "HexIDE.Runtime.Tests", "TestData", "BooleanRanges", "rows.txt"))
            .Where(line => line[0] != '#').Select(line => line.Split('\t')).ToArray();
        rows.Should().HaveCount(132);
        var program = new StringBuilder("""
            Private bt As Boolean, bf As Boolean, vt As Variant, vf As Variant, vy As Variant, by As Byte, li As Long

            """);
        for (var n = 0; n < rows.Length; n++)
            program.Append($"""
                Private Sub T{n}()
                    Dim s As String, k As Integer
                    On Error GoTo E
                    For k = 1 To 4
                        by = Choose(k, 0, 1, 254, 255)
                        Select Case by
                            Case {rows[n][0]}
                                s = s & " Y"
                            Case Else
                                s = s & " -"
                        End Select
                    Next
                    Debug.Print Mid$(s, 2)
                    Exit Sub
                E:
                    Debug.Print "e" & Err.Number
                End Sub

                """);
        program.Append("bt = True: vt = True: vf = False: li = 5: vy = CByte(200)\n");
        for (var n = 0; n < rows.Length; n++)
            program.Append($"T{n}\n");

        await Run(program.ToString());

        var got = written.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => line.TrimEnd('\r'));
        string.Join("\n", rows.Zip(got).Where(pair => pair.First[1] != pair.Second)
            .Select(pair => $"{pair.First[0]} holds {pair.First[1]} in VB6, and {pair.Second} here")).Should().BeEmpty();
    }

    [Theory]
    [InlineData("True", "Y Y Y Y Y -")]
    [InlineData("False", "- - - - - Y")]
    public async Task A_Boolean_in_Select_Case(string value, string expected)
    {
        await Run($"""
            {Declared}
            Dim s As String, k As Integer
            bt = {value}: by = 7
            Select Case bt
                Case 255: s = s & " Y"
                Case Else: s = s & " -"
            End Select
            Select Case bt
                Case -1: s = s & " Y"
                Case Else: s = s & " -"
            End Select
            Select Case bt
                Case 1: s = s & " Y"
                Case Else: s = s & " -"
            End Select
            Select Case bt
                Case by: s = s & " Y"
                Case Else: s = s & " -"
            End Select
            Select Case bt
                Case 2 To 255: s = s & " Y"
                Case Else: s = s & " -"
            End Select
            Select Case bt
                Case 0: s = s & " Y"
                Case Else: s = s & " -"
            End Select
            Debug.Print Mid$(s, 2)
            """);
        AssertDebugLog([new Vb6Value(expected)]);
    }
}
