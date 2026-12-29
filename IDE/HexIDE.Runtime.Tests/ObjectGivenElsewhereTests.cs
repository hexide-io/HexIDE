using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// An object given without <c>Set</c> where what takes it isn't a plain variable (#8946): a parameter, also a ByRef Variant one that shares a
/// caller's object variable, a Function's own name, a record's field, what a class's Function returns, an interface with an index, and a
/// receiver found as the program runs. And a parameter beside an operator (#8155). Every row is VB6's own answer, in the order it did things.
/// </summary>
public class ObjectGivenElsewhereTests : BaseVBTestFixture
{
    private static readonly string[][] Rows = new[] { "held-elsewhere.txt", "held-in-a-result.txt" }
        .SelectMany(file => File.ReadAllLines(Path.Join(RepoTree.Root(), "IDE", "HexIDE.Runtime.Tests", "TestData", "PropertyLet", file)))
        .Where(line => line.Length > 0 && line[0] != '#').Select(line => line.Split('\t')).ToArray();

    // A row's name starts with the number of its group.
    public static TheoryData<char> Groups => new(Rows.Select(row => row[0][0]).Distinct());

    private static string Got(string name) => $"Lg \"{name} got \" & TypeName(q) & \", object \" & IsObject(q)\nEnd Property\n";

    private static string Let(string name, string type, string index = "", string attribute = "") =>
        $"Public Property Let {name}({index}ByVal q As {type})\n{attribute}{Got(name)}";

    private static string Default(string type) => Let("Value", type, attribute: "Attribute Value.VB_UserMemId = 0\n");

    private static string List(string type) =>
        $"Public Property Get Item(ByVal k As Variant) As {type}\nAttribute Item.VB_UserMemId = 0\nEnd Property\n" + Let("Item", type, "ByVal k As Variant, ");

    private static string Implemented(string list, string type) =>
        $"Private Property Get {list}_Item(ByVal k As Variant) As {type}\nEnd Property\nPrivate Property Let {list}_Item(ByVal k As Variant, ByVal q As {type})\n{Got(list + "_Item")}";

    private static string Returning(string name, string type) => $"""
        Public Function F{name}() As {type}
        Lg "function runs"
        Set F{name} = K
        End Function
        Public Function M{name}(ByVal i As Long) As {type}
        Lg "function runs"
        Set M{name} = K
        End Function
        Public Property Get G{name}() As {type}
        Lg "get runs"
        Set G{name} = K
        End Property

        """;

    // A module's own Function, and one with an argument.
    private static readonly string Making = string.Concat(new[]
    {
        ("DVar", "DVar"), ("DLng", "DLng"), ("BVar", "BVar"), ("BLng", "BLng"), ("Plain", "Plain"), ("Rec", "Rec"), ("Obj", "Object"), ("Var", "Variant"),
    }.Select(made => $"""
        Public Function Make{made.Item1}() As {made.Item2}
        Lg "make runs"
        Set Make{made.Item1} = gKeep
        End Function
        Public Function Pick{made.Item1}(ByVal i As Long) As {made.Item2}
        Lg "pick runs " & i
        Set Pick{made.Item1} = gKeep
        End Function

        """));

    private static readonly (string, string)[] Classes =
    [
        ("Held", "Public Property Get D() As Long\nAttribute D.VB_UserMemId = 0\nLg \"default read\"\nD = 7\nEnd Property\n"),
        ("Plain", "Public N As Long\nPrivate Sub Class_Terminate()\nLg \"Plain \" & N & \" ended\"\nEnd Sub\n"),
        ("Rec", "Public Child As Object\n" + Let("PVar", "Variant") + Let("PHel", "Held") + Let("PLng", "Long")),
        ("DVar", Default("Variant")), ("DHel", Default("Held")), ("DLng", Default("Long")),
        ("BVar", List("Variant")), ("BLng", List("Long")), ("IVar", List("Variant")), ("ILng", List("Long")),
        ("Impl", "Implements IVar\nImplements ILng\n" + Implemented("IVar", "Variant") + Implemented("ILng", "Long")),
        ("Hold", "Public K As Object\n" + Returning("DVar", "DVar") + Returning("DLng", "DLng") + Returning("BVar", "BVar") + Returning("BLng", "BLng")
            + Returning("Obj", "Object") + Returning("Var", "Variant") + Returning("Plain", "Plain") + Returning("Rec", "Rec")),
    ];

    // `x = w` for a parameter, and for a Function's own name: PByValDVarObject has `ByVal x As Object`, and ODVarObject is a Function As Object.
    private static readonly string Taking = string.Concat(new[] { "DVar", "DHel", "DLng", "Plain" }.SelectMany(held => new[] { "Object", held }.Select(type => $"""
        Private Sub PByVal{held}{type}(ByVal x As {type}, ByVal w As Object)
        On Error Resume Next
        x = w
        Er
        Lg "afterwards " & TypeName(x)
        End Sub
        Private Sub PByRef{held}{type}(ByRef x As {type}, ByVal w As Object)
        On Error Resume Next
        x = w
        Er
        Lg "afterwards " & TypeName(x)
        End Sub
        Private Function O{held}{type}(ByVal w As Object) As {type}
        On Error Resume Next
        Set O{held}{type} = New {held}
        O{held}{type} = w
        Er
        Lg "afterwards " & TypeName(O{held}{type})
        End Function

        """)));

    // Which numbers seven operators raise with a parameter, and four with a Function's own name.
    private static readonly string Operators = string.Concat(new[] { "Object", "Variant" }.Select(type => $"""
        Private Sub OpByVal{type}(ByVal o As {type})
        Dim r As Variant, z As String
        {Raised("\"x\" & o", "o & \"x\"", "o + 1", "-o", "Not o", "(o = 1)", "o And 1")}
        End Sub
        Private Sub OpByRef{type}(ByRef o As {type})
        Dim r As Variant, z As String
        {Raised("\"x\" & o", "o & \"x\"", "o + 1", "-o", "Not o", "(o = 1)", "o And 1")}
        End Sub
        Private Function Own{type}(ByVal w As Object) As {type}
        Dim r As Variant, z As String
        On Error Resume Next
        Set Own{type} = w
        {Raised($"\"x\" & Own{type}", $"Own{type} + 1", $"-Own{type}", $"(Own{type} = 1)")}
        End Function

        """));

    private static string Raised(params string[] expressions) => "On Error Resume Next\n"
        + string.Concat(expressions.Select(expression => $"r = {expression}: z = z & \" \" & Err.Number: Err.Clear\n")) + "Lg Mid(z, 2)";

    private const string Module = """
        Public Type TRec
            bv As BVar
            bl As BLng
            ad(1) As DVar
            al(1) As DLng
            d As DVar
            p As Plain
            o As Object
        End Type
        Public mb(1) As BVar, ml(1) As BLng, nObj As Object, gKeep As Object
        Private gOn As Boolean
        Public Sub Lg(ByVal s As String)
        If gOn Then Debug.Print s
        End Sub
        Public Sub Er()
        Lg "Err " & Err.Number
        Err.Clear
        End Sub
        Private Function Nw(ByVal n As Long) As Plain
        Set Nw = New Plain
        Nw.N = n
        End Function
        Private Function Ix() As Variant
        Lg "index"
        Ix = 0
        End Function
        Private Function Ik() As Variant
        Lg "key"
        Ik = "k"
        End Function
        Private Function V_() As Held
        Lg "value"
        Set V_ = New Held
        End Function
        Public Function MakeNum() As Variant
        Lg "make runs"
        MakeNum = 3
        End Function
        Private Function Ia() As Long
        Lg "index"
        Ia = 1
        End Function
        Private Function Va() As Held
        Lg "value"
        Set Va = New Held
        End Function
        Private Function FObj() As Object
        Set FObj = gKeep
        End Function
        Private Sub LetRef(v As Variant, ByVal what As Object)
        On Error Resume Next
        v = what
        Er
        End Sub
        Private Sub GiveByVal(ByVal o As Object, x As Rec)
        On Error Resume Next
        x.PVar = (o)
        Er
        x.PVar = o
        Er
        x.PLng = o
        Er
        End Sub
        Private Sub GiveByRef(ByRef o As Object, x As Rec)
        On Error Resume Next
        x.PVar = (o)
        Er
        x.PVar = o
        Er
        x.PLng = o
        Er
        End Sub
        Private Sub LetNum(v As Variant)
        On Error Resume Next
        v = 5
        Er
        End Sub

        """;

    [Theory]
    [MemberData(nameof(Groups))]
    public async Task What_takes_an_object_given_without_Set(char group)
    {
        var rows = Rows.Where(row => row[0][0] == group).ToArray();
        // A row that names its own error is one statement. The others call something that does.
        static string Ending(string[] row) => row[0][0] is '1' or '2' or '5' or '6' ? "" : "Er\n";
        var program = "Attribute VB_Name = \"M\"\n" + Module + Making + Taking + Operators + string.Concat(rows.Select((row, i) => $"""
            Private Sub S{i}()
            Dim h As Held, p As Plain, x As Rec, oo As Object
            Set h = New Held: Set p = New Plain: Set x = New Rec
            {(row[1].Contains(" o As ") ? "" : "Dim o As Object\nSet o = x")}
            {row[1].Replace("\\n", "\n")}
            On Error Resume Next
            Debug.Print "> {i}"
            gOn = True
            {row[2].Replace("\\n", "\n")}
            {Ending(row)}gOn = False
            End Sub

            """)) + "Sub Main()\n" + string.Concat(rows.Select((_, i) => $"S{i}\n")) + "End Sub\n";

        await RunModulesAndClasses("M.Main", [("M", program)], Classes);

        var told = string.Join("; ", debug.Select(line => line.Value)).Split("> ", StringSplitOptions.RemoveEmptyEntries).Select(text => text.TrimEnd(' ', ';'));
        string.Join("\n", rows.Zip(told, (row, told) => (Row: row, Told: told[(told.IndexOf(';') + 1)..].Trim())).Where(pair => pair.Row[3] != Without(pair.Told))
            .Select(pair => $"{pair.Row[0]}: {pair.Row[3]} in VB6, and {pair.Told} here")).Should().BeEmpty();
        told.Should().HaveCount(rows.Length);

        // What the test's own statement let go of at its end says nothing.
        static string Without(string told) => System.Text.RegularExpressions.Regex.Replace(told, "(; Plain \\d+ ended)+$", "");
    }

    // In a class's own code its Functions are called the same way, by their names alone.
    [Theory]
    [InlineData("DVar", "FDVar() = w", "function runs|Value got Held, object True|Err 0")]
    [InlineData("DVar", "FDVar = w", "function runs|Value got Held, object True|Err 0")]
    [InlineData("DVar", "FObj() = w", "function runs|Value got Held, object True|Err 0")]
    [InlineData("DLng", "FObj() = w", "function runs|default read|Value got Long, object False|Err 0")]
    [InlineData("Rec", "FObj().PLng = w", "function runs|default read|PLng got Long, object False|Err 0")]
    public async Task A_class_calls_its_own_Function(string held, string statement, string expected)
    {
        var classes = Classes.Select(type => type.Item1 != "Hold" ? type
            : (type.Item1, type.Item2 + $"Public Sub Own(ByVal w As Object)\nOn Error Resume Next\n{statement}\nEr\nEnd Sub\n")).ToArray();

        await RunModulesAndClasses("M.Main", [("M", "Attribute VB_Name = \"M\"\n" + Module + $"Sub Main()\nDim w As New Hold, h As New Held\nSet w.K = New {held}\ngOn = True\nw.Own h\ngOn = False\nEnd Sub\n")], classes);

        string.Join("|", debug.Select(line => line.Value)).Should().Be(expected);
    }

    // With parentheses the name isn't the Function's result.
    [Theory]
    [InlineData("Deep(n + 1) = 5")]
    [InlineData("M.Deep(n + 1) = 5")]
    public async Task A_Function_calls_itself_on_the_left_side(string statement)
    {
        await RunModulesAndClasses("M.Main", [("M", "Attribute VB_Name = \"M\"\n" + Module + $"""
            Private Function Deep(ByVal n As Long) As Variant
            On Error Resume Next
            Lg "deep " & n
            Set Deep = gKeep
            If n < 2 Then
            {statement}
            Er
            End If
            End Function
            Sub Main()
            Dim r As Variant
            Set gKeep = New DVar
            gOn = True
            Set r = Deep(0)
            gOn = False
            End Sub

            """)], Classes);

        string.Join("|", debug.Select(line => line.Value)).Should()
            .Be("deep 0|deep 1|deep 2|Value got Integer, object False|Err 0|Value got Integer, object False|Err 0");
    }

    // Each is VB6's own compile error, which comes as the statement runs here.
    [Theory]
    [InlineData("Function F() As Long", "F() = 5", "Function call on left-hand side of assignment must return Variant or Object")]
    [InlineData("Function F() As Long", "F = 5", "Function call on left-hand side of assignment must return Variant or Object")]
    [InlineData("Function F() As String", "F() = 5", "Function call on left-hand side of assignment must return Variant or Object")]
    [InlineData("Function F(ByVal i As Long) As Long", "F(1) = 5", "Function call on left-hand side of assignment must return Variant or Object")]
    [InlineData("Function F() As Long()", "F(1) = 5", "Function call on left-hand side of assignment must return Variant or Object")]
    [InlineData("Function F(ByVal i As Long) As Object", "F = 5", "Argument not optional")]
    [InlineData("Sub F()", "F = 5", "Expected Function or variable")]
    public async Task What_VB6_does_not_compile(string declaration, string statement, string message)
    {
        var run = async () => await RunModulesAndClasses("M.Main",
            [("M", $"Attribute VB_Name = \"M\"\nPrivate {declaration}\nDebug.Print \"runs\"\nEnd {declaration.Split(' ')[0]}\nSub Main()\n{statement}\nDebug.Print \"after\"\nEnd Sub\n")], []);

        (await run.Should().ThrowAsync<VBCompileErrorException>()).WithMessage($"*{message}*");
        debug.Should().BeEmpty();
    }
}
