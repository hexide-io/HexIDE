using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// When a procedure's variables let go of their objects, and in what order: undeclared ones too (#8014), and Erase of a Variant
/// array (#7929). VB6 SP6, native and p-code alike:
/// docs/vb6-fidelity-oracle/the-order-a-procedures-locals-let-go-of-their-objects.md.
/// </summary>
public class LocalReleaseOrderTests : BaseVBTestFixture
{
    private const string Made = "Public Function Mk(ByVal s As String) As K\nSet Mk = New K\nMk.Nm = s\nEnd Function\n";
    private const string K = "Public Nm As String\nPrivate Sub Class_Terminate()\nDebug.Print \"gone \" & Nm\nSee\nEnd Sub\n";

    private async Task Logs(string body, string expected, string module = "", string see = "")
    {
        await RunClasses($"{module}{Made}Public Sub See()\n{see}\nEnd Sub\nSub Use()\n{body}\nDebug.Print \"last\"\nEnd Sub\nUse\nDebug.Print \"after\"", ("K", K));
        string.Join(" / ", debug.Select(line => line.Value)).Should().Be(expected);
    }

    private static string Make(string names) => string.Join('\n', names.Split(' ').Select(name => $"Set {name} = Mk(\"{name}\")"));
    private static string Gone(string names) => string.Join(" / ", names.Split(' ').Select(name => "gone " + name));

    private const string Ordinary = "alpha beta gamma delta count index name total rs conn fso ts obj item frm lst x y z i";
    private const string Longer = "m_Conn m_Log o1 o2 o10 oCustomer colItems frmMain clsReader AVeryLongVariableNameThatGoesOnAndOn k Zed tmp cache writer reader a_b a_b_c source target result parent child node list map2 p r w e";

    // The same names give the same order, declared or not, and whatever order they're set in.
    [Theory]
    [InlineData("o", "o")]
    [InlineData("b a", "a b")]
    [InlineData("c b a", "a b c")]
    [InlineData("v1 v2 v3 v4 v5 v6 v7", "v1 v2 v3 v4 v5 v6 v7")]
    [InlineData("q zebra m apple x1", "m zebra q apple x1")]
    [InlineData("x1 apple m zebra q", "zebra m q apple x1")]
    [InlineData(Ordinary, "i name count z obj index rs frm lst conn total gamma item fso y ts alpha delta beta x")]
    [InlineData(Longer, "cache colItems o1 node k o10 o2 AVeryLongVariableNameThatGoesOnAndOn result writer p source r child frmMain m_Conn list a_b_c tmp m_Log e target a_b w Zed oCustomer parent map2 reader clsReader")]
    public async Task Locals_go_in_the_order_of_their_names(string names, string expected)
    {
        await Logs(Make(names), $"last / {Gone(expected)} / after");
        debug.Clear();
        await Logs(string.Join('\n', names.Split(' ').Select(name => $"Dim {name} As K")) + "\n" + Make(names), $"last / {Gone(expected)} / after");
    }

    [Theory]
    [InlineData("Dim a(0) As K, o\nSet a(0) = Mk(\"a\")\nSet o = Mk(\"o\")", "last / gone o / gone a / after")]
    [InlineData("Dim z(0) As K, a\nSet z(0) = Mk(\"z\")\nSet a = Mk(\"a\")", "last / gone z / gone a / after")]
    [InlineData("Dim d1\nDim a(0)\nSet a(0) = Mk(\"a\")\nSet d1 = Mk(\"d1\")", "last / gone a / gone d1 / after")]
    [InlineData("Dim b() As K, a() As K, o As K\nReDim a(0)\nReDim b(0)\nSet a(0) = Mk(\"a\")\nSet b(0) = Mk(\"b\")\nSet o = Mk(\"o\")", "last / gone o / gone a / gone b / after")]
    [InlineData("Dim d1, d2 As K\nSet u1 = Mk(\"u1\")\nSet d1 = Mk(\"d1\")\nSet u2 = Mk(\"u2\")\nSet d2 = Mk(\"d2\")", "last / gone u2 / gone d1 / gone d2 / gone u1 / after")]
    [InlineData("ReDim z(1)\nSet z(0) = Mk(\"z0\")\nSet z(1) = Mk(\"z1\")\nSet u1 = Mk(\"u1\")", "last / gone z0 / gone z1 / gone u1 / after")]
    public async Task An_array_takes_its_place_among_them(string body, string expected) => await Logs(body, expected);

    [Theory]
    [InlineData("Set u1 = Mk(\"u1\")\nSet u2 = Mk(\"u2\")\nIf True Then Exit Sub", "gone u2 / gone u1 / after")]
    [InlineData("Fill u1\nDebug.Print \"back\"", "back / last / gone filled / after")]
    [InlineData("Dim a(1)\nSet a(0) = Mk(\"a0\")\nSet a(1) = Mk(\"a1\")\nu = a\nErase a\nDebug.Print \"erased\"", "erased / last / gone a0 / gone a1 / after")]
    [InlineData("Set c = New Collection\nc.Add Mk(\"c1\")\nc.Add Mk(\"c2\")\nSet u1 = Mk(\"u1\")", "last / gone c1 / gone c2 / gone u1 / after")]
    [InlineData("Dim c As New Collection\nc.Add Mk(\"c1\")\nc.Add Mk(\"c2\")\nFor Each e In c\nIf e.Nm = \"c1\" Then Exit For\nNext\nSet c = Nothing\nDebug.Print \"emptied\"", "gone c2 / emptied / last / gone c1 / after")]
    [InlineData("Set u1 = Mk(\"u1\")\nSet u1 = Mk(\"u1b\")\nDebug.Print \"next\"\nu1 = 5\nDebug.Print \"five\"", "gone u1 / next / gone u1b / five / last / after")]
    [InlineData("Set u1 = Mk(\"u1\")\nSet u2 = u1\nSet u1 = Nothing\nDebug.Print \"still\"", "still / last / gone u1 / after")]
    public async Task An_undeclared_variable_lets_go_as_a_declared_one_does(string body, string expected) =>
        await Logs(body, expected, "Public Sub Fill(x)\nSet x = Mk(\"filled\")\nEnd Sub\n");

    [Fact]
    public async Task An_error_on_the_way_out_lets_go_of_them_before_the_caller_goes_on()
    {
        await RunClasses(Made + "Public Sub See()\nEnd Sub\nSub Fails()\nSet u1 = Mk(\"u1\")\nSet u2 = Mk(\"u2\")\nErr.Raise 5\nEnd Sub\nSub Use()\nOn Error Resume Next\nFails\nDebug.Print \"caught \" & Err.Number\nEnd Sub\nUse", ("K", K));

        debug.Select(line => line.Value).Should().Equal("gone u2", "gone u1", "caught 5");
    }

    [Fact]
    public async Task A_parameter_takes_its_place_among_them()
    {
        await RunClasses(Made + "Public Sub See()\nEnd Sub\nSub Takes(ByVal x1, ByVal m, ByVal apple As K)\nDim zebra, q\n" + Make("x1 m apple zebra q u1 u2") + "\nEnd Sub\nTakes 1, 2, Nothing", ("K", K));

        debug.Select(line => line.Value).Should().Equal("gone u2", "gone zebra", "gone m", "gone q", "gone apple", "gone x1", "gone u1");
    }

    [Fact]
    public async Task A_Static_procedure_keeps_a_variable_it_never_declared()
    {
        await RunClasses(Made + "Public Sub See()\nEnd Sub\nStatic Sub Counts()\nIf IsEmpty(u1) Then Set u1 = Mk(\"u1\")\nn = n + 1\nt% = t% + 2\nDebug.Print TypeName(u1) & n & t%\nEnd Sub\nCounts\nCounts\nCounts", ("K", K));

        debug.Select(line => line.Value).Should().Equal("K12", "K24", "K36");
    }

    [Theory]
    [InlineData("Dim v(2)\nFor i = 0 To 2\nSet v(i) = Mk(\"v\" & i)\nNext\nErase v\nDebug.Print \"erased \" & UBound(v) & IsEmpty(v(1))", "gone v0 / gone v1 / gone v2 / erased 2True / last / after")]
    [InlineData("Dim v(3)\nSet v(0) = Mk(\"v0\")\nv(1) = 5\nv(2) = \"t\"\nSet v(3) = Mk(\"v3\")\nErase v\nDebug.Print \"erased\"", "gone v0 / gone v3 / erased / last / after")]
    [InlineData("Dim v(1)\nDim w(1)\nSet w(0) = Mk(\"w0\")\nSet w(1) = Mk(\"w1\")\nv(0) = w\nErase w\nDebug.Print \"w gone\"\nSet v(1) = Mk(\"v1\")\nErase v\nDebug.Print \"erased\"", "w gone / gone w0 / gone w1 / gone v1 / erased / last / after")]
    [InlineData("Dim v(1)\nDim c As New Collection\nc.Add Mk(\"c1\")\nSet v(0) = c\nSet c = Nothing\nDebug.Print \"held\"\nErase v\nDebug.Print \"erased\"", "held / gone c1 / erased / last / after")]
    public async Task Erase_lets_go_of_what_a_Variant_array_holds(string body, string expected) => await Logs(body, expected);

    // m and zebra share a place, so the one whose name the procedure mentions first goes last. A line that never runs counts, and a
    // member's name or a named argument's doesn't.
    [Theory]
    [InlineData("n = IsEmpty(m)\nSet zebra = Mk(\"zebra\")\nSet m = Mk(\"m\")", "zebra m")]
    [InlineData("Set m = Nothing\nSet zebra = Mk(\"zebra\")\nSet m = Mk(\"m\")", "zebra m")]
    [InlineData("If False Then n = m\nSet zebra = Mk(\"zebra\")\nSet m = Mk(\"m\")", "zebra m")]
    [InlineData("GoTo 10\nn = m\n10 Set zebra = Mk(\"zebra\")\nSet m = Mk(\"m\")", "zebra m")]
    [InlineData("n = IsEmpty(zebra)\nSet m = Mk(\"m\")\nSet zebra = Mk(\"zebra\")", "m zebra")]
    [InlineData("Set zebra = Mk(\"zebra\")\nDim m\nSet m = Mk(\"m\")", "m zebra")]
    [InlineData("Set m = Mk(\"m\")\nDim zebra\nSet zebra = Mk(\"zebra\")", "zebra m")]
    [InlineData("Dim q As New Other\nq.m = 5\nSet zebra = Mk(\"zebra\")\nSet m = Mk(\"m\")", "m zebra")]
    [InlineData("Named m:=1\nSet zebra = Mk(\"zebra\")\nSet m = Mk(\"m\")", "m zebra")]
    public async Task The_first_mention_of_a_name_places_it(string body, string expected)
    {
        await RunClasses($"{Made}Public Sub See()\nEnd Sub\nSub Named(m)\nEnd Sub\nSub Use()\n{body}\nDebug.Print \"last\"\nEnd Sub\nUse", ("K", K), ("Other", "Public m"));

        string.Join(" / ", debug.Select(line => line.Value)).Should().Be($"last / {Gone(expected)}");
    }

    [Theory]
    [InlineData("Optional ByVal o As K")]
    [InlineData("Optional ByVal o")]
    [InlineData("Optional o As K")]
    [InlineData("Optional o")]
    public async Task A_parameter_left_out_lets_go_of_what_it_was_given(string parameter)
    {
        await RunClasses($"{Made}Public Sub See()\nEnd Sub\nSub P({parameter})\nSet o = Mk(\"o\")\nDebug.Print \"last\"\nEnd Sub\nP\nDebug.Print \"after\"", ("K", K));

        debug.Select(line => line.Value).Should().Equal("last", "gone o", "after");
    }

    // The caller is waiting when the inner call makes the variable, and then uses the same one.
    [Theory]
    [InlineData("n = n + 1\nDebug.Print n", "1 2 3 4")]
    [InlineData("n% = n% + 1\nDebug.Print n%", "1 2 3 4")]
    [InlineData("If IsEmpty(o) Then Set o = Mk(\"o\")\nDebug.Print TypeName(o)", "K K K K")]
    public async Task A_recursive_Static_procedure_shares_a_variable_it_never_declared(string body, string expected)
    {
        await RunClasses($"{Made}Public Sub See()\nEnd Sub\nStatic Sub Walk(ByVal depth)\nIf depth > 0 Then Walk depth - 1\n{body}\nEnd Sub\nWalk 2\nWalk 0", ("K", K));

        string.Join(' ', debug.Select(line => line.Value?.ToString())).Should().Be(expected);
    }

    // The objects a statement makes for its arguments go when it ends, in the order it made them (#8222).
    [Theory]
    [InlineData("Two Mk(\"first\"), Mk(\"second\")", "two / gone first / gone second")]
    [InlineData("TwoV Mk(\"first\"), Mk(\"second\")", "two / gone first / gone second")]
    [InlineData("Two Mk(Mk(\"inner\").Nm & \"x\"), Mk(\"second\")", "two / gone inner / gone innerx / gone second")]
    [InlineData("Debug.Print Mk(\"a\").Nm & Mk(\"b\").Nm", "ab / gone a / gone b")]
    public async Task A_statements_own_objects_go_in_the_order_it_made_them(string statement, string expected)
    {
        await RunClasses($"{Made}Public Sub See()\nEnd Sub\nSub Two(a, b)\nDebug.Print \"two\"\nEnd Sub\nSub TwoV(ByVal a, ByVal b)\nDebug.Print \"two\"\nEnd Sub\n{statement}", ("K", K));

        string.Join(" / ", debug.Select(line => line.Value)).Should().Be(expected);
    }

    // The array is still there while its objects go. A Variant is Empty by then, and an object's own array is as it was.
    [Theory]
    [InlineData("mv(2)", "", "TypeName", "gone m0 / 2 Empty K K / gone m1 / 2 Empty Empty K / gone m2 / 2 Empty Empty Empty / last / after")]
    [InlineData("mv()", "ReDim mv(2)\n", "TypeName", "gone m0 / 2 Empty K K / gone m1 / 2 Empty Empty K / gone m2 / 2 Empty Empty Empty / last / after")]
    [InlineData("mv(2) As K", "", "Nought", "gone m0 / 2 False False False / gone m1 / 2 False False False / gone m2 / 2 False False False / last / after")]
    public async Task A_Class_Terminate_finds_the_array_it_is_erased_from(string declared, string first, string read, string expected) =>
        await Logs($"{first}For i = 0 To 2\nSet mv(i) = Mk(\"m\" & i)\nNext\nErase mv", expected,
            $"Public {declared}\nPublic Function Nought(x) As String\nNought = CStr(x Is Nothing)\nEnd Function\n",
            $"Debug.Print UBound(mv) & \" \" & {read}(mv(0)) & \" \" & {read}(mv(1)) & \" \" & {read}(mv(2))");

    // VB6 crashes here, so all that's asked is that HexIDE goes on.
    [Theory]
    [InlineData("mv() As K")]
    [InlineData("mv()")]
    public async Task A_Class_Terminate_that_erases_the_array_itself_ends_cleanly(string declared) =>
        await Logs("ReDim mv(2)\nFor i = 0 To 2\nSet mv(i) = Mk(\"m\" & i)\nNext\nErase mv", "gone m0 / gone m1 / gone m2 / last / after",
            $"Public {declared}\nPrivate busy As Boolean\n", "If Not busy Then\nbusy = True\nErase mv\nEnd If");

    // VB6's program ends at an error that Class_Terminate doesn't handle. HexIDE raises it at the Erase, and the array mustn't keep the
    // objects that have gone: a second Erase would let go of them again.
    [Theory]
    [InlineData("mv(2) As K", "", "2")]
    [InlineData("mv(2)", "", "2")]
    [InlineData("mv() As K", "ReDim mv(2)\n", "none")]
    [InlineData("mv()", "ReDim mv(2)\n", "none")]
    public async Task An_error_in_Class_Terminate_leaves_the_array_erased(string declared, string first, string bound) =>
        await Logs($"{first}For i = 0 To 2\nSet mv(i) = Mk(\"m\" & i)\nNext\nraises = True\nOn Error Resume Next\nErase mv\nDebug.Print Err.Number\n"
            + "raises = False\nErase mv\nb = \"none\"\nb = UBound(mv)\nDebug.Print b", $"gone m0 / 5 / {bound} / last / after",
            $"Public {declared}\nPublic raises As Boolean\n", "If raises Then Err.Raise 5");
}
