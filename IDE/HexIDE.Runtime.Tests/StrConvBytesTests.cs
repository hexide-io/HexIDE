using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// Text to bytes and back (#8828): <c>StrConv</c> with vbFromUnicode and vbUnicode, a Byte array stored into a String, and where such a
/// String can go. Every row was measured on vb6.exe SP6, native code and p-code: docs/vb6-fidelity-oracle/text-to-bytes-and-back.md.
/// </summary>
public class StrConvBytesTests : BaseVBTestFixture
{
    // D shows a value as its type, its length in bytes and the bytes. By fills a Byte array.
    private const string Helpers = """
        Private Type T
            s As String
            b() As Byte
        End Type
        Private Function D(v As Variant) As String
            Dim b() As Byte, i As Long
            If IsNull(v) Then D = "Null": Exit Function
            D = TypeName(v) & " " & LenB(v) & ":"
            b = v
            For i = LBound(b) To UBound(b)
                D = D & " " & Right$("0" & Hex$(b(i)), 2)
            Next
        End Function
        Private Function U(ParamArray c()) As String
            Dim i As Integer
            For i = 0 To UBound(c): U = U & ChrW(c(i)): Next
        End Function
        Private Sub By(b() As Byte, ParamArray c())
            Dim i As Integer
            ReDim b(0 To UBound(c))
            For i = 0 To UBound(c): b(i) = c(i): Next
        End Sub
        Private Function Arg(ByVal s As String) As String
            Arg = D(s)
        End Function
        Private Function ArgRef(s As String) As String
            ArgRef = D(s)
        End Function
        Private Function ArgVar(ByVal s As Variant) As String
            ArgVar = D(s)
        End Function
        Private Function Opt(Optional ByVal s As String = "x") As String
            Opt = D(s)
        End Function
        Private Function Ret(ByVal s As String) As String
            Ret = StrConv(s, vbFromUnicode)
        End Function
        Private Function RetBytes(ByVal s As String) As Byte()
            RetBytes = StrConv(s, vbFromUnicode)
        End Function
        Private Function Cnt(b() As Byte) As String
            Cnt = LBound(b) & " " & UBound(b) & " " & b(LBound(b))
        End Function
        Private Function Many(ParamArray a()) As String
            Many = UBound(a) & " " & D(a(UBound(a)))
        End Function
        Private Sub Whole(s As String)
            s = "xy"
        End Sub
        Private Sub More(s As String)
            s = s & ChrB(68)
        End Sub

        """;

    private Task Go(string body) =>
        Run($"{Helpers}Sub Go()\nOn Error GoTo bad\n{body}\nExit Sub\nbad: Debug.Print \"error \" & Err.Number\nEnd Sub\nGo");

    private async Task Prints(string expected, string body)
    {
        await Go(body);
        AssertDebugLog([new Vb6Value(expected)]);
    }

    [Theory]
    [InlineData("\"ABC\"", "String 3: 41 42 43")]
    [InlineData("\"AB\"", "String 2: 41 42")]
    [InlineData("\"\"", "String 0:")]
    [InlineData("U(&HE9, &H20AC)", "String 2: E9 80")]
    [InlineData("U(&H416)", "String 1: 3F")]
    [InlineData("U(&H81, &H8D)", "String 2: 81 8D")]
    [InlineData("U(&HD83D, &HDE00)", "String 2: 3F 3F")]   // each half of a surrogate pair by itself
    [InlineData("12.5", "String 4: 31 32 2E 35")]
    [InlineData("True", "String 4: 54 72 75 65")]
    [InlineData("Null", "Null")]
    [InlineData("Empty", "String 0:")]
    [InlineData("\"A\" & Chr$(0) & \"B\"", "String 3: 41 00 42")]
    [InlineData("ChrB(65)", "String 0:")]   // half a character is dropped
    [InlineData("\"A\" & ChrB(66)", "String 1: 41")]
    public Task Text_becomes_its_bytes_in_the_code_page(string text, string expected) =>
        Prints(expected, $"Debug.Print D(StrConv({text}, vbFromUnicode))");

    [Theory]
    [InlineData("\"AB\"", "String 8: 41 00 00 00 42 00 00 00")]
    [InlineData("\"\"", "String 0:")]
    [InlineData("ChrB(65)", "String 2: 41 00")]
    [InlineData("StrConv(\"ABC\", vbFromUnicode)", "String 6: 41 00 42 00 43 00")]
    [InlineData("Null", "Null")]
    [InlineData("12", "String 8: 31 00 00 00 32 00 00 00")]
    public Task A_strings_bytes_become_text(string text, string expected) =>
        Prints(expected, $"Debug.Print D(StrConv({text}, vbUnicode))");

    [Theory]
    [InlineData("65, 66, 67", "", "String 6: 41 00 42 00 43 00")]
    [InlineData("233, 128", "", "String 4: E9 00 AC 20")]
    [InlineData("129, 141, 143", "", "String 6: 81 00 8D 00 8F 00")]
    [InlineData("65, 0, 66", "", "String 6: 41 00 00 00 42 00")]
    [InlineData("198", ", 1049", "String 2: 16 04")]
    [InlineData("130, 160", ", 1041", "String 2: 42 30")]
    public Task A_byte_arrays_bytes_become_text(string bytes, string locale, string expected) =>
        Prints(expected, $"Dim b() As Byte\nBy b, {bytes}\nDebug.Print D(StrConv(b, vbUnicode{locale}))");

    [Theory]
    [InlineData("U(&HE9), vbFromUnicode, 1033", "String 1: E9")]
    [InlineData("U(&H416), vbFromUnicode, 1049", "String 1: C6")]
    [InlineData("U(&H3042), vbFromUnicode, 1041", "String 2: 82 A0")]
    [InlineData("\"A\", vbFromUnicode, 99999", "error 5")]
    [InlineData("\"A\", 129", "error 5")]
    [InlineData("\"A\", 192", "error 5")]
    [InlineData("String:=\"ABC\", Conversion:=vbFromUnicode", "String 3: 41 42 43")]
    public Task A_locale_picks_the_code_page(string arguments, string expected) =>
        Prints(expected, $"Debug.Print D(StrConv({arguments}))");

    [Theory]
    [InlineData("Dim b(1 To 3) As Byte\nb(1) = 65: b(2) = 66: b(3) = 67\nDebug.Print D(StrConv(b, vbUnicode))", "String 6: 41 00 42 00 43 00")]
    [InlineData("Dim b() As Byte\nDebug.Print D(StrConv(b, vbUnicode))", "String 0:")]
    [InlineData("Dim a(0 To 1) As Integer\nDebug.Print D(StrConv(a, vbUnicode))", "error 13")]
    [InlineData("Dim b() As Byte, v\nBy b, 65, 66, 67\nv = b\nDebug.Print D(StrConv(v, vbUnicode))", "String 6: 41 00 42 00 43 00")]
    [InlineData("Dim b() As Byte\nBy b, 65, 0, 66\nDebug.Print D(StrConv(b, vbFromUnicode))", "String 1: 41")]
    [InlineData("Dim b() As Byte\nb = \"ab\"\nDebug.Print D(StrConv(b, vbUpperCase))", "String 4: 41 00 42 00")]
    public Task An_array_converts_only_from_bytes(string body, string expected) => Prints(expected, body);

    [Theory]
    [InlineData("Dim s As String\ns = X\nDebug.Print Len(s) & \" \" & D(s)", "1 String 3: 41 42 43")]
    [InlineData("Dim v\nv = X\nDebug.Print D(v)", "String 3: 41 42 43")]
    [InlineData("Dim a(0 To 1) As String\na(1) = X\nDebug.Print D(a(1))", "String 3: 41 42 43")]
    [InlineData("Dim r As T\nr.s = X\nDebug.Print D(r.s)", "String 3: 41 42 43")]
    [InlineData("Dim f As String * 4\nf = X\nDebug.Print D(f)", "String 8: 41 42 20 00 20 00 20 00")]   // whole characters only
    [InlineData("Dim b() As Byte\nb = X\nDebug.Print LBound(b) & \" \" & UBound(b) & \" \" & b(0) & \" \" & b(2)", "0 2 65 67")]
    [InlineData("Dim b() As Byte\nReDim b(1 To 9)\nb = X\nDebug.Print LBound(b) & \" \" & UBound(b)", "0 2")]
    [InlineData("Dim b() As Byte\nb = X\nReDim Preserve b(4)\nDebug.Print UBound(b) & \" \" & b(2) & \" \" & b(3)", "4 67 0")]
    [InlineData("Dim r As T\nr.b = X\nDebug.Print UBound(r.b) & \" \" & r.b(2)", "2 67")]
    [InlineData("Dim b() As Byte\nb = StrConv(\"\", vbFromUnicode)\nDebug.Print LBound(b) & \" \" & UBound(b)", "0 -1")]
    [InlineData("Dim c As New Collection\nc.Add X\nDebug.Print D(c(1))", "String 3: 41 42 43")]
    public Task The_bytes_can_be_stored_anywhere(string body, string expected) =>
        Prints(expected, body.Replace("X", "StrConv(\"ABC\", vbFromUnicode)"));

    [Theory]
    [InlineData("Debug.Print Arg(X)", "String 3: 41 42 43")]
    [InlineData("Debug.Print ArgVar(X)", "String 3: 41 42 43")]
    [InlineData("Debug.Print Opt(X)", "String 3: 41 42 43")]
    [InlineData("Debug.Print Many(X)", "0 String 3: 41 42 43")]
    [InlineData("Debug.Print Many(1, X)", "1 String 3: 41 42 43")]
    [InlineData("Dim s As String\ns = X\nDebug.Print ArgRef(s)", "String 3: 41 42 43")]
    [InlineData("Dim s As String\ns = X\nMore s\nDebug.Print D(s)", "String 4: 41 42 43 44")]
    [InlineData("Dim s As String\ns = X\nWhole s\nDebug.Print D(s)", "String 4: 78 00 79 00")]
    [InlineData("Dim s As String, i As Long, r As String\ns = X\nFor i = 1 To LenB(s)\nr = r & Hex$(AscB(MidB$(s, i, 1)))\nNext\nDebug.Print D(StrConv(r, vbFromUnicode))", "String 6: 34 31 34 32 34 33")]
    [InlineData("Debug.Print D(Left$(X, 1) & RightB$(X, 1))", "String 3: 41 42 43")]
    [InlineData("Debug.Print D(Ret(\"ABC\"))", "String 3: 41 42 43")]
    [InlineData("Dim b() As Byte\nb = Ret(\"ABC\")\nDebug.Print UBound(b) & \" \" & b(2)", "2 67")]
    [InlineData("Dim b() As Byte\nb = RetBytes(\"ABC\")\nDebug.Print UBound(b) & \" \" & b(2)", "2 67")]
    public Task The_bytes_can_be_handed_on(string body, string expected) =>
        Prints(expected, body.Replace("X", "StrConv(\"ABC\", vbFromUnicode)"));

    // A variable or a literal doesn't compile there in VB6.
    [Theory]
    [InlineData("StrConv(\"ABC\", vbFromUnicode)", "0 2 65")]
    [InlineData("b:=StrConv(\"ABC\", vbFromUnicode)", "0 2 65")]
    [InlineData("s & \"B\"", "0 3 65")]
    [InlineData("(s)", "0 1 65")]
    [InlineData("UCase$(\"ab\")", "0 3 65")]
    public Task A_byte_array_parameter_takes_the_bytes_of_an_expression(string argument, string expected) =>
        Prints(expected, $"Dim s As String\ns = \"A\"\nDebug.Print Cnt({argument})");

    [Theory]
    [InlineData("AscB(s) & \" \" & AscB(MidB(s, 2, 1)) & \" \" & AscB(RightB(s, 1)) & \" \" & InStrB(s, ChrB(66))", "65 66 67 2")]
    [InlineData("D(LeftB(s, 2))", "String 2: 41 42")]
    [InlineData("StrConv(LeftB(s, 2), vbUnicode) & \"|\" & StrConv(MidB$(s, 2, 9), vbUnicode)", "AB|BC")]
    [InlineData("D(s & StrConv(\"D\", vbFromUnicode)) & \" \" & StrConv(s & StrConv(\"D\", vbFromUnicode), vbUnicode)", "String 4: 41 42 43 44 ABCD")]
    [InlineData("(s = StrConv(\"ABC\", vbFromUnicode)) & (s = StrConv(\"ABD\", vbFromUnicode))", "TrueFalse")]
    public Task The_byte_functions_read_an_odd_number_of_bytes(string expression, string expected) =>
        Prints(expected, $"Dim s As String\ns = StrConv(\"ABC\", vbFromUnicode)\nDebug.Print {expression}");

    // Left, Right and Mid count pairs of bytes, CStr and the choosing functions keep the odd one, and the rest drop it.
    [Theory]
    [InlineData("CStr(o)", "String 3: 61 62 43")]
    [InlineData("Left(o, 1)", "String 2: 61 62")]
    [InlineData("Left(o, 2)", "String 3: 61 62 43")]
    [InlineData("Left$(o, 0)", "String 0:")]
    [InlineData("Right(o, 1)", "String 2: 62 43")]
    [InlineData("Right(o, 2)", "String 3: 61 62 43")]
    [InlineData("Mid(o, 1)", "String 3: 61 62 43")]
    [InlineData("Mid(o, 2)", "String 1: 43")]
    [InlineData("Mid(o, 3)", "String 0:")]
    [InlineData("Mid(o, 1, 1)", "String 2: 61 62")]
    [InlineData("Mid(o, 1, 5)", "String 3: 61 62 43")]
    [InlineData("Mid(o, 2, 1)", "String 1: 43")]
    [InlineData("UCase(o)", "String 2: 61 62")]
    [InlineData("LCase(o)", "String 2: 61 62")]
    [InlineData("Trim(o)", "String 2: 61 62")]
    [InlineData("LTrim(o)", "String 2: 61 62")]
    [InlineData("RTrim(o)", "String 2: 61 62")]
    [InlineData("StrReverse(o)", "String 2: 61 62")]
    [InlineData("Replace(o, \"x\", \"y\")", "String 2: 61 62")]
    [InlineData("Split(o, \"x\")(0)", "String 2: 61 62")]
    [InlineData("Join(Array(o, o), \"\")", "String 4: 61 62 61 62")]
    [InlineData("StrConv(o, vbUpperCase)", "String 2: 3F 00")]
    [InlineData("CVar(o)", "String 3: 61 62 43")]
    [InlineData("IIf(True, o, 1)", "String 3: 61 62 43")]
    [InlineData("Choose(1, o)", "String 3: 61 62 43")]
    [InlineData("Switch(True, o)", "String 3: 61 62 43")]
    [InlineData("Array(o)(0)", "String 3: 61 62 43")]
    [InlineData("Space(1) & o", "String 5: 20 00 61 62 43")]
    [InlineData("o & 1", "String 5: 61 62 43 31 00")]
    [InlineData("1 & o", "String 5: 31 00 61 62 43")]
    [InlineData("o & True", "String 11: 61 62 43 54 00 72 00 75 00 65 00")]
    [InlineData("Str(1) & o", "String 7: 20 00 31 00 61 62 43")]
    public Task A_text_function_has_its_way_with_the_odd_byte(string expression, string expected) =>
        Prints(expected, $"Dim o As String\no = StrConv(\"abC\", vbFromUnicode)\nDebug.Print D({expression})");

    // What's written is the whole characters: 61 62 is one that code page 1252 hasn't got.
    [Theory]
    [InlineData("Print #1, StrConv(\"abC\", vbFromUnicode)", "String 3: 3F 0D 0A")]
    [InlineData("Write #1, StrConv(\"abC\", vbFromUnicode)", "String 5: 22 3F 22 0D 0A")]
    [InlineData("Dim b() As Byte\nBy b, 65, 0, 66\nPrint #1, b", "String 3: 41 0D 0A")]
    [InlineData("Dim b() As Byte, v\nBy b, 65, 0, 66, 0\nv = b\nWrite #1, v", "String 6: 22 41 42 22 0D 0A")]
    public async Task A_file_gets_the_whole_characters(string statement, string expected)
    {
        var path = System.IO.Path.GetTempFileName();
        try
        {
            await Prints(expected, $"Open \"{path}\" For Output As #1\n{statement}\nClose #1\n"
                + $"Open \"{path}\" For Binary As #1\nDebug.Print D(InputB(LOF(1), #1))\nClose #1");
        }
        finally { System.IO.File.Delete(path); }
    }

    [Theory]
    [InlineData("Dim s As String\ns = b\nDebug.Print D(s)", "String 4: 41 00 42 00")]
    [InlineData("Dim s As String\ns = b()\nDebug.Print D(s)", "String 4: 41 00 42 00")]
    [InlineData("Dim s As String\nBy b, 65, 0, 66\ns = b\nDebug.Print D(s)", "String 3: 41 00 42")]
    [InlineData("Dim s As String, n() As Byte\ns = \"old\"\ns = n\nDebug.Print D(s)", "String 0:")]
    [InlineData("Dim s As String, g(0 To 1, 0 To 1) As Byte\ns = g\nDebug.Print D(s)", "error 13")]
    [InlineData("Dim s As String, v\nv = b\ns = v\nDebug.Print D(s)", "String 4: 41 00 42 00")]
    [InlineData("Dim r As T\nr.s = b\nDebug.Print D(r.s)", "String 4: 41 00 42 00")]
    [InlineData("Dim a(0 To 1) As String\na(1) = b\nDebug.Print D(a(1))", "String 4: 41 00 42 00")]
    [InlineData("Dim f As String * 4\nf = b\nDebug.Print D(f)", "String 8: 41 00 42 00 20 00 20 00")]
    [InlineData("Debug.Print Arg(b)", "String 4: 41 00 42 00")]
    [InlineData("Debug.Print D(CStr(b))", "String 4: 41 00 42 00")]
    [InlineData("Dim v\nv = b\nDebug.Print D(\"x\" & v)", "String 6: 78 00 41 00 42 00")]
    [InlineData("Dim v\nv = b\nDebug.Print D(v & Null)", "String 4: 41 00 42 00")]
    [InlineData("Dim v\nBy b, 65, 0, 66\nv = b\nDebug.Print D(v & \"x\")", "String 5: 41 00 42 78 00")]
    public Task A_byte_array_is_the_string_of_its_bytes(string body, string expected) =>
        Prints(expected, $"Dim b() As Byte\nBy b, 65, 0, 66, 0\n{body}");

    [Theory]
    [InlineData("Left(b, 1)", "String 2: 41 00")]
    [InlineData("Left(b(), 1)", "String 2: 41 00")]
    [InlineData("Right(b, 1)", "String 2: 42 00")]
    [InlineData("Mid$(b, 2, 1)", "String 2: 42 00")]
    [InlineData("LCase(b)", "String 4: 61 00 62 00")]
    [InlineData("UCase$(b)", "String 4: 41 00 42 00")]
    [InlineData("Trim$(b)", "String 4: 41 00 42 00")]
    [InlineData("LTrim(b)", "String 4: 41 00 42 00")]
    [InlineData("RTrim(b)", "String 4: 41 00 42 00")]
    [InlineData("StrReverse(b)", "String 4: 42 00 41 00")]
    [InlineData("Replace(b, \"A\", \"C\")", "String 4: 43 00 42 00")]
    [InlineData("Split(b, \"A\")(1)", "String 2: 42 00")]
    [InlineData("LeftB(b, 2)", "String 2: 41 00")]
    [InlineData("RightB(b, 3)", "String 3: 00 42 00")]
    [InlineData("MidB(b, 1, 1)", "String 1: 41")]
    [InlineData("InStr(b, \"B\")", "error 13")]
    [InlineData("InStrB(b, ChrB(66))", "error 13")]
    [InlineData("Asc(b)", "error 13")]
    [InlineData("AscB(b)", "error 13")]
    [InlineData("Val(b)", "error 13")]
    [InlineData("StrComp(b, \"AB\")", "error 13")]
    public Task Some_text_functions_take_a_byte_array_and_others_dont(string expression, string expected) =>
        Prints(expected, $"Dim b() As Byte\nBy b, 65, 0, 66, 0\nDebug.Print D({expression})");
}
