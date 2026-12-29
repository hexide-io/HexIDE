namespace HexIDE.Runtime.Tests;

/// <summary>
/// An object in parentheses, by what it is, how the parameter that takes it is declared, and where the parentheses are (#8155, #8885): every
/// row that VB6 SP6 gave the same answer for as native code and as p-code, or p-code's where they differ. The rows' rules are in the oracle's
/// <c>what-parentheses-give-of-an-object.md</c>.
/// </summary>
public class ParenthesesRowsTests : BaseVBTestFixture
{
    private const int BatchSize = 85;

    private static readonly string[][] Rows = Lines("rows.txt")
        .Where(line => line.Length > 0 && line[0] != '#').Select(line => line.Split('\t')).ToArray();

    // By the program they ran in: the first two of a class each, and then those of the second table.
    private static readonly string[][][] Batches = Rows.GroupBy(row => row[1].Contains(", Sub Foo(") ? row[0] : "")
        .SelectMany(group => group.Chunk(BatchSize)).ToArray();

    public static TheoryData<int> BatchNumbers => new(Enumerable.Range(0, Batches.Length));

    private const string DefaultMember = """
        Public Property Get D() As Variant
        Attribute D.VB_UserMemId = 0
        D = 5
        End Property
        """;

    private const string Holder = """
        Public F As Variant, O As Object
        Public Property Get PV() As Variant
        Set PV = F
        End Property
        Public Property Get PO() As Object
        Set PO = O
        End Property
        Public Function MV() As Variant
        Set MV = F
        End Function
        Public Sub TakeS(ByVal x As Variant)
        gS = TypeName(x)
        End Sub
        """;

    private const string Common = """
        Private Type TT
        V As Variant
        End Type
        Private Function GV() As Variant
        Set GV = gKeep
        End Function
        Private Function GO() As Object
        Set GO = gKeep
        End Function
        Private Sub Lg(ByVal t As String)
        Debug.Print t
        End Sub
        """;

    private static readonly string[] Parameters = ["x", "ByVal x", "x As Variant", "ByVal x As Variant", "x As Object", "ByVal x As Object",
        "x As {0}", "ByVal x As {0}", "Optional x As {0}"];

    private static string Unescaped(string escaped) => escaped.Replace("\\n", "\n");

    // One class's subs, a Foo and a Two for each way to declare the parameter.
    private static string ByParameter(string type, string[][] rows)
    {
        var subs = Parameters.Select((parameter, i) => string.Format(parameter, type) is var declared
            ? $"Private Sub Foo{i}({declared})\ngS = gS & TypeName(x)\nEnd Sub\n"
              + $"Private Sub Two{i}({declared.Replace("Optional ", "")}, ByVal y As Long)\ngS = gS & TypeName(x)\nEnd Sub\n" : "");
        return string.Concat(subs) + string.Concat(rows.Select((row, i) => $"""
            Private Sub S{i}()
            Dim r As Variant, v As Variant, o As Object, pe As {type}, c As New Collection, a(0 To 1) As Variant, t As TT
            Set gKeep = New {type}: Set v = gKeep: Set o = gKeep: Set pe = gKeep: c.Add gKeep: Set a(1) = gKeep: Set a(0) = gKeep: Set t.V = gKeep: gS = ""
            On Error Resume Next
            {Unescaped(row[2])}
            Lg gS & IIf(Err.Number, " e" & Err.Number, "")
            End Sub

            """));
    }

    private static string ByPlace(string[][] rows) => """
        Private Sub TakeS(ByVal x As Variant)
        gS = TypeName(x)
        End Sub
        Private Sub TakeR(x As Variant)
        gS = TypeName(x)
        End Sub
        Private Sub TakeO(ByVal x As Object)
        gS = TypeName(x)
        End Sub
        Private Sub Take2(ByVal x As Variant, ByVal y As Variant)
        gS = TypeName(x) & TypeName(y)
        End Sub
        Private Function Take(ByVal x As Variant) As String
        Take = TypeName(x): gT = Take
        End Function

        """ + string.Concat(rows.Select((row, i) => $"""
        Private Sub S{i}()
        Dim r As Variant, v As Variant, w As Variant, o As Object, h As New Hx, l As Object, c As New Collection, c2 As New Collection, a(2) As Variant, oa(2) As Object, t As TT
        Set gKeep = {(row[0] == "Nothing" ? "Nothing" : "New " + row[0])}: Set v = {(row[0] == "Nothing" ? "Nothing" : "gKeep")}: Set o = gKeep: Set h.F = gKeep: Set h.O = gKeep: Set l = h: c.Add gKeep, "k": Set a(1) = gKeep: Set oa(1) = gKeep: Set t.V = gKeep: gS = "-": gT = "-"
        On Error Resume Next
        r = "-"
        {Unescaped(row[2])}
        Lg r & IIf(Err.Number, " e" & Err.Number, "")
        End Sub

        """));

    // The same in nine more places: late-bound calls, an index, a named argument, a ParamArray, an event, CallByName, a call through the module or Me, and as a value.
    private static readonly string[][] NineForms = Lines("nine-forms.txt").Where(line => line.Length > 0 && line[0] != '#')
        .Select(line => line.Split('\t')).ToArray();

    private static string[] Lines(params string[] file) =>
        File.ReadAllLines(Path.Join([RepoTree.Root(), "IDE", "HexIDE.Runtime.Tests", "TestData", "Parentheses", .. file]));

    public static TheoryData<int> NineFormsBatches => new(Enumerable.Range(0, (NineForms.Length + BatchSize - 1) / BatchSize));

    [Theory]
    [MemberData(nameof(NineFormsBatches))]
    public async Task So_is_every_row_of_nine_more_places(int batch)
    {
        var rows = NineForms.Skip(batch * BatchSize).Take(BatchSize).ToArray();
        var program = string.Join("\n", Lines("nine-forms.Module.bas")) + "\n" + string.Concat(rows.Select((row, i) => $"""
            Private Sub S{i}()
            {row[1]}
            On Error Resume Next
            gS = ""
            {Unescaped(row[2])}
            gE = Err.Number: Err.Clear
            Debug.Print gS & IIf(gE, " e" & gE, "")
            End Sub

            """)) + string.Concat(rows.Select((_, i) => $"S{i}\n"));

        await RunClasses(program, ("Pe", "Public Name As String\n"), ("De", "Public Name As String\n" + DefaultMember),
            ("Hc", string.Join("\n", Lines("nine-forms.Hc.bas")) + "\n"), ("Sk", string.Join("\n", Lines("nine-forms.Sk.bas")) + "\n"));

        var got = written.ToString().TrimEnd('\n', '\r').Split('\n').Select(line => line.Trim()).ToArray();
        got.Should().HaveCount(rows.Length);
        string.Join("\n", rows.Zip(got).Where(pair => pair.First[3] != pair.Second)
            .Select(pair => $"{pair.First[0]} is {pair.First[3]} in VB6, and {pair.Second} here")).Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(BatchNumbers))]
    public async Task Every_row_is_VB6s(int batch)
    {
        var rows = Batches[batch];
        var procedures = rows[0][1].Contains(", Sub Foo(") ? ByParameter(rows[0][0], rows) : ByPlace(rows);

        await RunClasses($"Public gKeep As Object, gS As String, gT As String\n{Common}\n{procedures}" + string.Concat(rows.Select((_, i) => $"S{i}\n")),
            ("Pe", "Public Name As String\n"), ("De", "Public Name As String\n" + DefaultMember), ("Hx", Holder));

        var got = written.ToString().TrimEnd('\n', '\r').Split('\n').Select(line => line.Trim()).ToArray();
        got.Should().HaveCount(rows.Length);
        // Joined, so that a failure names every row that differs, and every one still to do that has come right.
        string.Join("\n", rows.Zip(got).Where(pair => pair.First[3] != pair.Second)
            .Select(pair => $"{pair.First[0]} : {pair.First[1]} is {pair.First[3]} in VB6, and {pair.Second} here")).Should().BeEmpty();
    }
}
