namespace HexIDE.Runtime.Tests;

/// <summary>
/// <c>b("x") = h</c> without <c>Set</c>, where <c>b</c>'s default property takes an index (#8946): a variable, also at the first use of one
/// declared <c>As New</c> and where it's Nothing, an array's element, a Function's result, a module's variable, a class's, and what a member
/// with an index of its own gives. Early-bound the value is made ready before the object is looked at, late-bound after. Every row is VB6's
/// own answer, in the order it did things.
/// </summary>
public class ObjectGivenAtAnIndexTests : BaseVBTestFixture
{
    private static readonly string[] Bags = ["BVar", "BObj", "BHel", "BLng"];

    private static readonly string[][] Rows = File.ReadAllLines(Path.Join(RepoTree.Root(), "IDE", "HexIDE.Runtime.Tests", "TestData", "PropertyLet", "at-an-index.txt"))
        .Where(line => line.Length > 0 && line[0] != '#').Select(line => line.Split('\t')).ToArray();

    // By the bag a row is about, and those about none.
    public static TheoryData<string> Batches => new([.. Bags, ""]);

    private static string[][] Of(string bag) => bag.Length > 0 ? [.. Rows.Where(row => string.Join(' ', row).Contains(bag))]
        : [.. Rows.Where(row => !Bags.Any(string.Join(' ', row).Contains))];

    private static string Bag(string name, string type) => $"""
        Private Sub Class_Initialize()
        Lg "{name} made"
        End Sub
        Public Property Get Item(ByVal k As Variant) As {type}
        Attribute Item.VB_UserMemId = 0
        End Property
        Public Property Let Item(ByVal k As Variant, ByVal q As {type})
        Lg "Item got " & TypeName(q) & ", object " & IsObject(q)
        End Property
        Public Property Let P(ByVal q As {type})
        Lg "P got " & TypeName(q) & ", object " & IsObject(q)
        End Property
        """;

    private static string ForEach(string text) => string.Concat(Bags.Select(bag => text.Replace("{0}", bag)));

    private static readonly (string, string)[] Classes =
    [
        ("BVar", Bag("BVar", "Variant")), ("BObj", Bag("BObj", "Object")), ("BHel", Bag("BHel", "Held")), ("BLng", Bag("BLng", "Long")),
        ("Plain", "Public X As Long\n"),
        ("Held", "Public Property Get D() As Variant\nAttribute D.VB_UserMemId = 0\nLg \"default read\"\nD = 7\nEnd Property\n"),
        ("Has", ForEach("Public F{0} As New {0}\nPublic N{0} As {0}\n") + "Public VA As Variant, OB As Object\n" + Held + ForEach(Items("I{0}(ByVal i As Long)", "{0}", "items read")
            + Items("G{0}()", "{0}", "get read")) + Items("IObj(ByVal i As Long)", "Object", "items read") + Items("IVar(ByVal i As Long)", "Variant", "items read")),
        .. Bags.Select(bag => ($"Sh{bag}", Shelf(bag))), ("ShObj", Shelf("Object")),
    ];

    private const string Held = "Private m As Object\nPublic Property Set Held(q As Object)\nSet m = q\nEnd Property\n";

    private static string Items(string name, string type, string told) =>
        $"Public Property Get {name} As {type}\nLg \"{told}\"\nSet {name[..name.IndexOf('(')]} = m\nEnd Property\n";

    private static string Shelf(string type) =>
        $"{Held}Public Property Get Item(ByVal k As Variant) As {type}\nAttribute Item.VB_UserMemId = 0\nLg \"shelf read\"\nSet Item = m\nEnd Property\n";

    private static readonly string Module = ForEach("Private m{0} As New {0}\nPublic q{0} As New {0}\nPublic n{0} As {0}\nPublic ar{0}(1) As {0}\n") + """
        Public nObj As Object, nVar As Variant
        Private gKeep As Object, gOn As Boolean
        Public Sub Lg(ByVal s As String)
        If gOn Then Debug.Print s
        End Sub
        Private Function Ix() As Variant
        Lg "index"
        Ix = "x"
        End Function
        Private Function MakeHeld() As Held
        Lg "value"
        Set MakeHeld = New Held
        End Function
        Private Function FObj() As Object
        Set FObj = gKeep
        End Function
        Private Function FVar() As Variant
        Set FVar = gKeep
        End Function

        """ + ForEach("Private Function F{0}() As {0}\nSet F{0} = gKeep\nEnd Function\nPublic Function PF{0}() As {0}\nSet PF{0} = gKeep\nEnd Function\n");

    [Theory]
    [MemberData(nameof(Batches))]
    public async Task What_the_default_property_gets_and_when(string bag)
    {
        var rows = Of(bag);
        var program = "Attribute VB_Name = \"M\"\n" + Module + string.Concat(rows.Select((row, i) => $"""
            Private Sub S{i}()
            Dim h As Held, p As Plain, v As Variant, o As Object
            Set h = New Held: Set p = New Plain: Set v = h
            {(row[1].Contains("Dim s As") ? "" : "Dim s As Has, so As Object\nSet s = New Has: Set so = s")}
            {row[1].Replace("\\n", "\n")}
            On Error Resume Next
            Debug.Print "> {i}"
            gOn = True
            {row[2].Replace("\\n", "\n")}
            Lg "Err " & Err.Number
            gOn = False
            End Sub

            """)) + "Sub Main()\n" + string.Concat(rows.Select((_, i) => $"S{i}\n")) + "End Sub\n";

        await RunModulesAndClasses("M.Main", [("M", program)], Classes);

        var told = string.Join("; ", debug.Select(line => line.Value)).Split("> ", StringSplitOptions.RemoveEmptyEntries).Select(text => text.TrimEnd(' ', ';'));
        told.Should().Equal(rows.Select((row, i) => $"{i}; {row[3]}"));
    }
}
