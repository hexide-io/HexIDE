using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// The other ways to write an array that's stored into: an element with its type character, <c>a$(1) = "x"</c> (#8817), and a whole array with
/// its empty parentheses, <c>a() = b()</c> (#8819). Every row was measured on vb6.exe SP6, native code and p-code:
/// docs/vb6-fidelity-oracle/an-array-written-with-its-type-character-or-its-empty-parentheses.md.
/// </summary>
public class ArrayTargetSpellingTests : BaseVBTestFixture
{
    private const string Declarations = """
        Private Type T
            b() As Integer
            f(0 To 2) As Integer
            n(0 To 1) As String
        End Type
        Private m$(0 To 2), held As Integer
        Public Property Let P(ByVal i As Integer, ByVal v As Integer)
            held = v + i
        End Property
        Public Property Let Bare(ByVal v As Integer)
            held = v
        End Property
        Public Property Get Bare() As Integer
            Bare = held
        End Property
        Private Sub Fill(a$())
            a$(1) = "x"
        End Sub
        Private Function Seven() As Integer()
            Dim r%(0 To 2)
            r%(1) = 7
            Seven = r%()
        End Function
        Private Function Num%(ByVal n As Integer)
            Num% = n
        End Function
        Private Function Said%(ByVal n As Integer)
            Debug.Print "T" & n
            Said% = n
        End Function

        """;

    private Task Go(string body) => Run($"{Declarations}Sub Go()\nOn Error GoTo bad\n{body}\nExit Sub\nbad: Debug.Print \"error \" & Err.Number\nEnd Sub\nGo");

    private void Printed(params string[] lines) => AssertDebugLog([.. lines.Select(line => new Vb6Value(line))]);

    [Theory]
    [InlineData("%", "Integer", "7", "7")]
    [InlineData("&", "Long", "70000", "70000")]
    [InlineData("!", "Single", "1.5", "1.5")]
    [InlineData("#", "Double", "1.5", "1.5")]
    [InlineData("@", "Currency", "1.5", "1.5")]
    [InlineData("$", "String", "\"x\"", "x")]
    public async Task An_element_is_stored_into_through_its_character(string character, string type, string value, string text)
    {
        await Go($"""
            Dim a{character}(0 To 2), b(0 To 2) As {type}
            a{character}(1) = {value}
            b{character}(1) = {value}
            Debug.Print TypeName(a(1)) & " " & a(1) & "/" & TypeName(b(1)) & " " & b{character}(1)
            """);

        Printed($"{type} {text}/{type} {text}");
    }

    [Theory]
    [InlineData("Dim s$(0 To 2)\nLet s$(1) = \"x\"\nDebug.Print s$(1)", "x")]
    [InlineData("Dim s$(0 To 2)\ns$ (1) = \"x\"\nDebug.Print s$(1)", "x")]
    [InlineData("Dim s$(0 To 2), n%\nn% = 1\ns$(n%) = \"x\"\nDebug.Print s$(n%)", "x")]
    [InlineData("Dim s$(0 To 2)\ns$(1) = \"a\"\ns$(1) = s$(1) & \"b\"\nDebug.Print s$(1)", "ab")]
    [InlineData("Dim s$(0 To 2), t$\ns$(1) = \"a\": s$(2) = \"b\"\nt$ = s$(1): s$(1) = s$(2): s$(2) = t$\nDebug.Print s$(1) & s$(2)", "ba")]
    [InlineData("Dim a%(0 To 1, 0 To 1)\na%(1, 0) = 7\nDebug.Print a(1, 0) & a%(0, 1)", "70")]
    [InlineData("Dim s$()\nReDim s$(2)\ns$(1) = \"x\"\nReDim Preserve s$(3)\ns$(3) = \"y\"\nDebug.Print s$(1) & s$(3) & UBound(s$)", "xy3")]
    [InlineData("ReDim s$(2)\ns$(1) = \"x\"\nDebug.Print s(1)", "x")]
    [InlineData("Static a%(0 To 2)\na%(1) = 7\nDebug.Print a%(1) & \"\"", "7")]
    [InlineData("m$(1) = \"x\"\nDebug.Print m(1)", "x")]
    [InlineData("Dim s$(0 To 2)\nFill s$()\nDebug.Print s$(1)", "x")]
    [InlineData("Dim a%(0 To 2)\na%(1) = \"7\"\nDebug.Print a%(1) & \"\"", "7")]
    [InlineData("Dim a%(0 To 2)\na%(1) = 2.5\nDebug.Print a%(1) & \"\"", "2")]
    [InlineData("Dim a%(0 To 2)\na%(1) = 40000", "error 6")]
    [InlineData("Dim s$(0 To 2)\ns$(1) = Null", "error 94")]
    [InlineData("Dim s$(0 To 2)\ns$(3) = \"x\"", "error 9")]
    [InlineData("Dim s$()\ns$(1) = \"x\"", "error 9")]
    [InlineData("Dim a(0 To 2) As String * 3\na$(1) = \"x\"\nDebug.Print a(1) & \"|\"", "x  |")]
    [InlineData("Dim a%(0 To 2)\nIf held = 0 Then a%(1) = 7 Else a%(1) = 8\nDebug.Print a%(1) & \"\"", "7")]
    [InlineData("Dim r(0 To 1) As T\nr(1).n$(1) = \"x\"\nWith r(1)\n.n$(0) = \"y\"\nEnd With\nDebug.Print r(1).n(0) & r(1).n$(1)", "yx")]
    [InlineData("P%(2) = 7\nDebug.Print held & \"\"", "9")]
    [InlineData("Bare% = 7\nDebug.Print Bare% & \"\"", "7")]
    public async Task What_a_character_on_the_target_leaves(string body, string printed)
    {
        await Go(body);

        Printed(printed);
    }

    // P-code works the value out first, as for `a(i) = v`. Native code takes the index first.
    [Fact]
    public async Task The_value_comes_before_the_index()
    {
        await Go("Dim a%(0 To 2)\na%(Said%(1)) = Said%(2)\nDebug.Print a%(1) & \"\"");

        Printed("T2", "T1", "2");
    }

    [Theory]
    [InlineData("a() = b()")]
    [InlineData("a() = b")]
    [InlineData("a = b()")]
    [InlineData("a% = b%")]
    [InlineData("a%() = b%()")]
    [InlineData("a% = b")]
    [InlineData("a() = Seven()")]
    [InlineData("a% = Seven()")]
    [InlineData("a() = b(): a() = a()")]
    public async Task A_whole_array_is_copied_however_its_written(string statement)
    {
        await Go($"Dim a() As Integer, b(0 To 2) As Integer\nb(1) = 7\n{statement}\nb(1) = 8\nDebug.Print a(1) & \"/\" & UBound(a)");

        Printed("7/2");
    }

    [Theory]
    [InlineData("Dim a() As String\na() = Split(\"x,y\", \",\")\nDebug.Print a(1)", "y")]
    [InlineData("Dim a$()\na$() = Split(\"x,y\", \",\")\nDebug.Print a$(1)", "y")]
    [InlineData("Dim b() As Byte\nb() = \"AB\"\nDebug.Print UBound(b) & \"\"", "3")]
    [InlineData("Dim r As T, a%(0 To 2)\na%(1) = 7\nr.b() = a%()\nDebug.Print r.b(1) & \"\"", "7")]
    [InlineData("Dim r As T, a%()\nr.f(1) = 7\na%() = r.f()\nDebug.Print a%(1) & \"\"", "7")]
    [InlineData("Dim v, b%(0 To 2)\nb%(1) = 7\nv = b%()\nDebug.Print v(1) & \"\"", "7")]
    public async Task What_a_whole_array_takes_through_its_parentheses(string body, string printed)
    {
        await Go(body);

        Printed(printed);
    }

    [Theory]
    [InlineData("a%")]
    [InlineData("a()")]
    [InlineData("a%()")]
    [InlineData("a%(), s$")]
    public async Task Erase_clears_an_array_however_its_written(string erased)
    {
        await Go($"Dim a%(0 To 2), s$()\nReDim s$(2)\na%(1) = 7\nErase {erased}\nDebug.Print a%(1) & \"/\" & UBound(s$)");

        Printed(erased.Contains("s$") ? "error 9" : "0/2");
    }

    // Another module's array, by its own name and by the module's.
    [Theory]
    [InlineData("q$(1) = @x@", "x")]
    [InlineData("N.q$(1) = @x@", "x")]
    [InlineData("q$(1) = @x@~Erase q$", "")]
    [InlineData("q$(1) = @x@~Erase N.q", "")]
    [InlineData("q$(1) = @x@~Erase N.q$()", "")]
    [InlineData("Dim q%(0 To 1)~N.q$(1) = @x@~Erase N.q()", "")]
    public async Task Another_modules_array_is_written_the_same_ways(string body, string left)
    {
        await RunModules($"Sub Go()~{body}~Debug.Print @[@ & N.q(1) & @]@~End Sub~Go~".Replace('~', '\n').Replace('@', '"'),
            ("N", "Public q$(0 To 2)~".Replace('~', '\n')));

        Printed($"[{left}]");
    }

    [Theory]
    [InlineData("Dim a(0 To 2) As Long\na%(1) = 7")]
    [InlineData("Dim a(0 To 2) As Byte\na%(1) = 7")]
    [InlineData("Dim a(0 To 2) As Date\na#(1) = 7")]
    [InlineData("Dim a(0 To 2)\na$(1) = \"x\"")]
    [InlineData("Dim v\nv = Array(1, 2)\nv%(1) = 7")]
    [InlineData("Dim s As Long\ns$(1) = \"x\"")]
    [InlineData("Dim a() As Integer, b(0 To 2) As Integer\na& = b")]
    [InlineData("Dim a(0 To 2) As Long\nErase a%")]
    [InlineData("P&(2) = 7")]
    [InlineData("Bare& = 7")]
    [InlineData("Fill%(1) = 2")]
    public async Task The_character_has_to_be_the_arrays(string body) => await Refused(body, "Type-declaration character does not match declared data type");

    [Theory]
    [InlineData("Dim s As String\ns$(1) = \"x\"", "Expected array")]
    [InlineData("Const c% = 1\nc%(1) = 2", "Expected array")]
    [InlineData("Dim n As Integer\nn() = 7", "Expected array")]
    [InlineData("z%(1) = 7", "Sub or Function not defined")]
    [InlineData("Num%(1) = 2", "Function call on left-hand side of assignment must return Variant or Object")]
    [InlineData("Dim a%(0 To 2), b%(0 To 2)\na% = b%", "Can't assign to array")]
    [InlineData("Dim a() As Long, b%(0 To 2)\na() = b%()", "Can't assign to array")]
    public async Task What_VB6_doesnt_compile_is_refused_in_its_words(string body, string message) => await Refused(body, message);

    private async Task Refused(string body, string message)
    {
        var run = () => Go(body);

        (await run.Should().ThrowAsync<VBCompileErrorException>()).WithMessage($"*{message}*");
    }
}
