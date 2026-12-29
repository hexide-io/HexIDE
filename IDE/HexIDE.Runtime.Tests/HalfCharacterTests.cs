using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// A String of an odd number of bytes, whose last byte is half a character, compared, searched and read as a number. Every row is what
/// VB6 SP6 answered, native and p-code alike (docs/vb6-fidelity-oracle/text-to-bytes-and-back.md). A text is written as its bytes.
/// </summary>
public class HalfCharacterTests : BaseVBTestFixture
{
    private const string FromHex = """
        Private Function T(ByVal h As String) As String
            Dim b() As Byte, i As Long
            If Len(h) = 0 Then Exit Function
            ReDim b(0 To Len(h) \ 2 - 1)
            For i = 0 To UBound(b): b(i) = CByte("&H" & Mid$(h, i * 2 + 1, 2)): Next
            T = b
        End Function

        """;

    // The two texts, then StrComp as the module compares, as binary and as text.
    private static readonly string[] Binary =
    [
        "4100e9:4100e9 0 0 0", "2000c90000:2000c90062 -1 -1 0", "61004100620061:6200ff -1 -1 -1", "df002000ff:df00200061 1 1 0",
        "610062:61006100 1 1 -1", "62007300e90061:62007300e900 1 1 0", "6100c90062:6100c900 1 1 0", "c900200020:c90020002d -1 -1 0",
        "c9002d00:c9002d002d -1 -1 0", "c90041007300:c90041007300ff -1 -1 0", "c900c9003100ff:730061 1 1 -1", "20006200:200061 1 1 1",
        "c9002000e900e9:c9002000e900e9 0 0 0", "c900ff:c90041 1 1 0", "2d006200:2d00e9 -1 -1 1", "e90041:c900ff 1 1 0",
        "610020:610061 -1 -1 0", "2000410020:200041006100 -1 -1 -1", "620062:620061 1 1 0", "610041006200:6100410061 1 1 1",
        "c90041002d00:c90041002d 1 1 1", "410020:41002d -1 -1 0", "7300df00:73002d 1 1 1", "61006100e9:61006100e900 -1 -1 -1",
        "df00e9006200:df00e90061 1 1 1", "df00ff:df00 1 1 0", "31002d00e90000:31002d00e90000 0 0 0", "6200:6200ff -1 -1 0",
        "e90062:20 1 1 1", "df00730000:df00730000 0 0 0", "2d00610020:2d0061002000 -1 -1 -1", "410020:410020 0 0 0",
        "620020002d:62002000 1 1 0", "310073002000e9:31005300200062 1 1 0", "2000c9005300530041:2000e900df002d -1 -1 0",
        "e9002d:c90000 1 1 0", "5300e900530000:7300c900730062 -1 -1 0", "5300530061:df0062 -1 -1 0",
        "c900df00200020:c900df002000e9 -1 -1 0", "200020002d:20002000 1 1 0", "73002000ff:73002000 1 1 0", "df004100:df0041002d -1 -1 0",
        "df006200e9:df00620062 1 1 0", "31003100df002d:310031005300530000 1 1 0", "62003100c9002d00:62003100c90061 -1 -1 1",
        "df00:df0062 -1 -1 0", "620020002000:62002000200061 -1 -1 0", "c900310053005300e9:e9003100df0061 -1 -1 0", "df002d:df0000 1 1 0",
        "7300310000:73003100ff -1 -1 0", "4200420041:6200620061 -1 -1 0", "3100410041:310041002d 1 1 0", "2d00310061:2d00310020 1 1 0",
        "73002d:7300 1 1 0", "62:3100ff 1 1 -1", "6100ff:6100 1 1 0", "e90062:e90062 0 0 0", "df003100730041:df0031007300 1 1 0",
        "e900e90041:e900e900ff -1 -1 0", "4100730061:41007300df00 -1 -1 -1", "6200df0020:6200df0041 -1 -1 0",
        "c9007300e9:61006200df0061 1 1 1", "df003100e9:df00310020 1 1 0", "31004100c90062:c9002000c90041 -1 -1 -1",
        "c900410041:c900410061 -1 -1 0", "6200c900e900:6200c900e90020 -1 -1 0", "20004100ff:2000410062 1 1 0",
        "6100df002d00:41006200e9 1 1 1", "2d00310020:2d003100ff -1 -1 0",
    ];

    private static readonly string[] Text =
    [
        "310000:31002d 0 -1 0", "6100730062:61007300 0 1 0", "c9002000:c900200000 0 -1 0", "610061002d0041:610061002d0061 0 -1 0",
        "4100200020:4100200041 0 -1 0", "31006100ff:310061006200 -1 1 -1", "df00310020:df00310020 0 0 0", "e90000:e90041 0 -1 0",
        "310020:310000 0 1 0", "c900e9002d00:c900e9002d00e9 0 -1 0", "e900310041:e9003100 0 1 0", "620073007300:62007300730020 0 -1 0",
        "c900c900df00:c900c90000 1 1 1", "df00df007300ff:200062 1 1 1", "4100e900ff:4100e90041 0 1 0", "c900610061:410041 1 1 1",
        "2d0041:2d002d 0 1 0", "2000610062:2000610041 0 1 0", "7300df00e900e900:7300df00e900ff 1 -1 1", "610020:610062 0 -1 0",
        "2d00df00310041:2d00df003100ff 0 -1 0", "2d00c900730062:2d00c900730061 0 1 0", "2d0000:2d0041 0 -1 0",
        "31006100e90061:31006100e9006200 -1 -1 -1", "6200c900e900ff:4200e900c9002d 0 1 0", "4100620062:4100620062 0 0 0",
        "e900410020:200000 1 1 1", "73007300730062:730073007300 0 1 0", "7300e9:73002d 0 1 0", "62006200e9:e900e9 -1 -1 -1",
        "730000:73006200 -1 -1 -1", "e9002d00610041:c9002d00410000 0 1 0", "6100e900ff:6100e900ff 0 0 0",
        "e900df004100ff:e900df00410020 0 1 0", "200020:200020 0 0 0", "2000df0061:2000df002d 0 1 0", "4100df00:4100df0020 0 -1 0",
        "2d006200:2d0062 1 1 1", "310020:62006100410020 -1 -1 -1", "2d00e9006100e9:2d00c900410041 0 1 0",
        "6200df00e90041:6200df00e900 0 1 0", "df004100:200020 1 1 1", "73007300730000:7300730073002000 -1 -1 -1",
        "df00610061:df006100ff 0 -1 0", "2d002d00c90020:2d00ff 1 -1 1", "730061:2d002000310041 1 1 1", "31002d:310000 0 1 0",
        "7300ff:730041 0 1 0", "c900e90061:c900e9006100 -1 -1 -1", "e900620041:e900620000 0 1 0", "62:4100e9 -1 1 -1",
        "6100200020:610020002d00 -1 -1 -1", "df006100e9002d:2000ff 1 1 1", "6100:61002d 0 -1 0", "2d0062002d00:2d00620041 1 -1 1",
        "7300e900730061:7300e900730000 0 1 0", "73006100e900:e90062 1 -1 1", "31002000c900:31002000c90041 0 -1 0",
        "7300610000:73006100 0 1 0", "e900200041:e9002000 0 1 0", "2d002d00410000:2d002d0041002d 0 -1 0", "e90020:e90020 0 0 0",
        "e9:2000df0000 -1 1 -1", "df0000:200062 1 1 1", "2d0041002d0020:2d0041002d0000 0 1 0", "4100e9:4100e900 -1 -1 -1",
        "e9006100:e900610020 0 -1 0", "31003100c900e9:31003100c900 0 1 0", "62006200:6200620061 0 -1 0", "2000:200061 0 -1 0",
    ];

    // With any characters at all, by their numbers. VbTextCompare has no measured place for most of these as text.
    private static readonly string[] Numbers =
    [
        "016200e962:016200e9ff -1", "41:626120 -1", "01ffff:01ff01 1", "626162:626120 1", "e90000ff61:206220e9 -1", "626120:6261ff -1",
        "622041:622062 -1", "e9ff20ff41:e9ff20ff20 1", "6161e9:616161 1", "ff620120ff:ff620120e9 1", "614101:614141 -1",
        "616141:616162 -1", "6262016141:62620161e9 -1", "ff6262e901:ff6262e920 -1", "41e9414162:41e9414141 1", "00:012041 -1",
        "e9614141206262:e961414141 -1", "ffe9:41 1", "62ff62:62ff016161ff 1", "ff206241:ff2020 1", "41e900016162:41e9000120e901 -1",
        "616120:ff01 1", "20:01e9 1", "20:41ff01 -1", "20416200:2041e9 -1", "6162ffe901:6162ffe9ff -1", "0141e961200000:0141e961e9 -1",
        "61002062e9:61002062624141e9 1", "61204161:612001 1", "010162e962:010162e9ff -1", "ffffff6100416101:ffffff6101 -1",
        "20416161:41 -1", "624100ff20:6241e962 1", "6220:e9 -1", "e9:4101 1", "6200000001ff:62000000202062 1",
        "0100ff62ff:0100ff62410101 1", "4162:ff -1", "61ff20:61ff4162 -1", "0162:00 1", "6220ff:6220202001 1", "20ff00:6101e9 1",
        "62012000e9ff62:6201200001 1", "624120:2061 -1",
    ];

    [Fact]
    public Task Characters_compare_first_then_the_half_and_then_the_length() => Compares(Binary, "");

    [Fact]
    public async Task Any_characters_compare_by_their_numbers()
    {
        await Run(FromHex + string.Join("\n", Numbers.Select(row => row.Split(' ')[0].Split(':'))
            .Select(p => $"Debug.Print \"{p[0]}:{p[1]} \" & StrComp(T(\"{p[0]}\"), T(\"{p[1]}\"))")));
        AssertDebugLog([.. Numbers.Select(row => new Vb6Value(row))]);
    }

    [Fact]
    public Task As_text_the_halves_have_no_part() => Compares(Text, "Option Compare Text\n");

    private async Task Compares(string[] rows, string option)
    {
        await Run(option + FromHex + """
            Private Sub One(ByVal h As String, ByVal k As String)
                Dim a As String, b As String, c As Integer
                a = T(h): b = T(k): c = StrComp(a, b)
                If (a = b) <> (c = 0) Or (a <> b) <> (c <> 0) Or (a < b) <> (c < 0) Or (a > b) <> (c > 0) Or (a <= b) <> (c <= 0) _
                    Or (a >= b) <> (c >= 0) Then Debug.Print "operators"
                Select Case a
                    Case b: If c <> 0 Then Debug.Print "Case"
                    Case Is > b: If c <= 0 Then Debug.Print "Case Is >"
                    Case Else: If c >= 0 Then Debug.Print "Case Else"
                End Select
                Debug.Print h & ":" & k & " " & c & " " & StrComp(a, b, vbBinaryCompare) & " " & StrComp(a, b, vbTextCompare)
            End Sub

            """ + string.Join("\n", rows.Select(row => row.Split(' ')[0].Split(':')).Select(p => $"One \"{p[0]}\", \"{p[1]}\"")));
        AssertDebugLog([.. rows.Select(row => new Vb6Value(row))]);
    }

    // InStr plainly, from 1, from 2, as text and as binary, then InStrRev plainly, as text and from 1.
    [Theory]
    [InlineData("616263", "62", "1 1 2 1 1 1 1 1")]
    [InlineData("616263", "6162", "1 1 0 1 1 1 1 1")]
    [InlineData("616263", "63", "1 1 2 1 1 1 1 1")]
    [InlineData("6100620063", "6200", "2 2 2 2 2 2 2 0")]
    [InlineData("6100620063", "62", "1 1 2 1 1 2 2 1")]
    [InlineData("6100620063", "63", "1 1 2 1 1 2 2 1")]
    [InlineData("6100620063", "620063", "2 2 2 2 2 2 2 0")]
    [InlineData("6100620062", "6200", "2 2 2 2 2 2 2 0")]
    [InlineData("61006200", "62", "1 1 2 1 1 2 2 1")]
    [InlineData("61006200", "6100", "1 1 0 1 1 1 1 1")]
    [InlineData("61006200", "610062", "1 1 0 1 1 1 1 1")]
    [InlineData("61", "61", "0 0 0 0 0 0 0 0")]
    [InlineData("61", "", "0 0 0 0 0 0 0 0")]
    [InlineData("", "61", "0 0 0 0 0 0 0 0")]
    [InlineData("6100", "61", "1 1 2 1 1 1 1 1")]
    [InlineData("610061006100", "610061", "1 1 2 1 1 3 3 1")]
    [InlineData("4100620063", "6100", "0 0 0 1 0 0 1 0")]
    public async Task A_search_goes_by_whole_characters(string text, string find, string expected)
    {
        await Run(FromHex + $"""
            a = T("{text}"): b = T("{find}")
            Debug.Print InStr(a, b) & " " & InStr(1, a, b) & " " & InStr(2, a, b) & " " & InStr(1, a, b, 1) & " " & InStr(1, a, b, 0) _
                & " " & InStrRev(a, b) & " " & InStrRev(a, b, -1, 1) & " " & InStrRev(a, b, 1)
            """);
        AssertDebugLog([new Vb6Value(expected)]);
    }

    [Theory]
    [InlineData("616263", "6100", false)]
    [InlineData("6100620063", "61002a00", true)]
    [InlineData("6100620063", "61006200", true)]
    [InlineData("6100620063", "6100620063", true)]
    [InlineData("6100620063", "61003f00", true)]
    [InlineData("6100620063", "61003f003f00", false)]
    [InlineData("61", "", true)]
    [InlineData("61", "2a00", true)]
    [InlineData("61", "3f00", false)]
    [InlineData("61", "61", true)]
    [InlineData("61006200", "6100620063", true)]
    [InlineData("6100", "61002a", true)]
    public async Task Like_goes_by_whole_characters(string text, string pattern, bool expected)
    {
        await Run($"{FromHex}Debug.Print T(\"{text}\") Like T(\"{pattern}\")");
        AssertDebugLog([new Vb6Value(expected)]);
    }

    // a is "12" and the byte of an 8, b is "ab" and the byte of a c, and v holds a.
    [Theory]
    [InlineData("a - 1", "Double 127")]
    [InlineData("1 - a", "Double -127")]
    [InlineData("10 / a", "Double 0.078125")]
    [InlineData("a \\ 5", "Long 25")]
    [InlineData("a Mod 5", "Long 3")]
    [InlineData("a ^ 2", "Double 16384")]
    [InlineData("-a", "Double -128")]
    [InlineData("Not a", "Long -129")]
    [InlineData("a And 7", "Long 0")]
    [InlineData("a Or 1", "Long 129")]
    [InlineData("a Xor 1", "Long 129")]
    [InlineData("CLng(a)", "Long 128")]
    [InlineData("CDbl(a)", "Double 128")]
    [InlineData("CSng(a)", "Single 128")]
    [InlineData("CByte(a)", "Byte 128")]
    [InlineData("CCur(a)", "Currency 128")]
    [InlineData("CDec(a)", "Decimal 128")]
    [InlineData("CBool(a)", "Boolean True")]
    [InlineData("Abs(a)", "Double 128")]
    [InlineData("Sgn(a)", "Integer 1")]
    [InlineData("Sqr(a)", "Double 11.3137084989848")]
    [InlineData("Int(a)", "Double 128")]
    [InlineData("Fix(a)", "Double 128")]
    [InlineData("Round(a, 1)", "Double 128")]
    [InlineData("Hex$(a)", "String 80")]
    [InlineData("Oct$(a)", "String 200")]
    [InlineData("Chr$(a)", "String €")]
    [InlineData("String$(2, a)", "String 11")]
    [InlineData("Left$(\"abcdefghijklmnop\", a)", "String abcdefghijklmnop")]
    [InlineData("Mid$(\"abcdefghijklmnop\", a)", "String ")]
    [InlineData("Str$(a)", "String 128")]
    [InlineData("InStr(\"x12\", a)", "Long 2")]
    [InlineData("Replace(\"x12y\", a, \"z\")", "String xzy")]
    [InlineData("Split(\"x12y\", a)(1)", "String y")]
    [InlineData("Val(a)", "Double 128")]
    [InlineData("IsNumeric(a)", "Boolean True")]
    [InlineData("Abs(b)", "error 13")]
    [InlineData("b - 1", "error 13")]
    [InlineData("CInt(b)", "error 13")]
    [InlineData("IsNumeric(b)", "Boolean False")]
    [InlineData("CBool(b)", "error 13")]
    [InlineData("b * 2", "error 13")]
    [InlineData("a = 12", "Boolean False")]
    [InlineData("v = 12", "Boolean False")]
    [InlineData("v < 13", "Boolean False")]
    [InlineData("v > 13", "Boolean True")]
    [InlineData("12 = a", "Boolean False")]
    [InlineData("a = b", "Boolean False")]
    [InlineData("IIf(a, 1, 2)", "Integer 1")]
    public async Task A_number_reads_the_half_as_a_character(string expression, string expected)
    {
        await Run(FromHex + $"""
            Sub Go()
                Dim a As String, b As String, v As Variant, x As Variant
                a = T("3100320038"): b = T("6100620063"): v = a
                On Error GoTo bad
                x = {expression}
                Debug.Print TypeName(x) & " " & LTrim$(x)
                Exit Sub
            bad:
                Debug.Print "error " & Err.Number
            End Sub
            Go
            """);
        AssertDebugLog([new Vb6Value(expected)]);
    }

    [Theory]
    [InlineData("Dim n As Integer: n = a: Debug.Print n", 128)]
    [InlineData("Dim n As Byte: n = a: Debug.Print CInt(n)", 128)]
    [InlineData("Dim n As Double: n = a: Debug.Print CInt(n)", 128)]
    [InlineData("Dim n As Boolean: n = a: Debug.Print CInt(n)", -1)]
    [InlineData("If a Then Debug.Print 1", 1)]
    [InlineData("Dim n As Integer, k As Integer: For n = a To a + 1: k = k + n: Next: Debug.Print k", 257)]
    [InlineData("Debug.Print Twice(a)", 256)]
    [InlineData("Dim k(0 To 200) As Integer: k(128) = 7: Debug.Print k(a)", 7)]
    [InlineData("Debug.Print CInt(LenB(a + b))", 10)]
    [InlineData("Debug.Print CInt(LenB(a + a & 1))", 12)]
    [InlineData("Debug.Print CInt(LenB(v + Empty))", 5)]
    [InlineData("Debug.Print CInt(LenB(Empty + v))", 5)]
    [InlineData("Debug.Print CInt(IsNull(v + Null))", -1)]
    [InlineData("Debug.Print CInt(AscW(a))", 49)]
    [InlineData("Debug.Print CInt(Asc(a))", 49)]
    public async Task A_statement_and_a_join_take_it_the_same_way(string code, int expected)
    {
        await Run(FromHex + $"""
            Function Twice(ByVal n As Integer) As Integer
                Twice = n * 2
            End Function
            Sub Go()
                Dim a As String, b As String, v As Variant
                a = T("3100320038"): b = T("6100620063"): v = a
                {code}
            End Sub
            Go
            """);
        AssertDebugLog([new Vb6Value(expected)]);
    }

    [Fact]
    public async Task A_Collection_key_goes_without_the_half()
    {
        await Run(FromHex + """
            Dim c As New Collection
            c.Add 1, T("3100320038")
            c.Add 2, T("310033")
            Debug.Print c("12") & c(T("310032003A")) & c("1") & c(T("310039"))
            On Error Resume Next
            c.Add 3, T("310032")
            c.Add 4, "12"
            Debug.Print Err.Number
            Err.Raise 5, , T("3100320038")
            Debug.Print Err.Description
            """);
        AssertDebugLog([new Vb6Value("1122"), new Vb6Value(457L), new Vb6Value("128")]);
    }

    [Theory]
    [InlineData("Debug.Print T(\"610062\")", "a")]
    [InlineData("Debug.Print T(\"61\")", "")]
    public async Task Debug_Print_writes_the_whole_characters(string code, string expected)
    {
        await Run(FromHex + code);
        AssertDebugLog([new Vb6Value(expected)]);
    }
}
