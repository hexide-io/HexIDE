using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// <c>Module2.a(1)</c>, <c>Project1.a(1)</c> and <c>Project1.Module2.a(1)</c> are <c>a(1)</c>, whatever stands there and however many indexes follow
/// (#9007). VB6 SP6, native and p-code, 1,258 statements: docs/vb6-fidelity-oracle/members-qualified-by-the-projects-name.md.
/// </summary>
public class NamesBehindTheirModuleTests : BaseVBTestFixture
{
    private static readonly string[] Leads = ["", "Module2.", "Project1.Module2.", "Project1."];

    [Theory]
    [InlineData("table(1)(0)", "Integer 2")]
    [InlineData("deep(2)(1)(0)", "Double 1.5")]
    [InlineData("deep(1)(0)", "String x")]
    [InlineData("deep(1)", "Variant()")]
    [InlineData("longs(1)", "Long 7")]
    [InlineData("grid(1, 1)", "Long 9")]
    [InlineData("books(0)(1)", "Integer 5")]
    [InlineData("book(1)", "Integer 6")]
    [InlineData("held(1)(1)", "Integer 6")]
    [InlineData("items(1)", "Integer 5")]
    [InlineData("recs(1).V(0)", "Integer 8")]
    [InlineData("Pair(4)(0)", "Long 4")]
    [InlineData("Pair(4)", "Variant()")]
    [InlineData("Nested()(1)(0)", "Integer 2")]
    [InlineData("Nested(1)(0)", "Integer 2")]
    [InlineData("Nested()(1)", "Variant()")]
    [InlineData("TheBook()(1)", "Integer 6")]
    [InlineData("TheBook(1)", "Integer 6")]
    [InlineData("PairOf(4)(0)", "Long 4")]
    [InlineData("NestedOf(1)(0)", "Integer 2")]
    public async Task What_it_reads(string name, string expected)
    {
        var code = string.Concat(Leads.Select(lead => $"x = {lead}{name}\nShow x\nShow {lead}{name}\nDebug.Print TypeName({lead}{name})\n"));
        await RunModulesAndClasses(Show + "Module2.Fill\nDim x As Variant\n" + code, [("Module2", Other)], Classes);
        AssertDebugLog([.. Leads.SelectMany(_ => new Vb6Value[] { new(expected), new(expected), new(expected.Split(' ')[0]) })]);
    }

    [Theory]
    [InlineData("table(1)(0) + 1", "3")]
    [InlineData("table(1)(0) & \"!\"", "2!")]
    [InlineData("CStr(table(1)(0))", "2")]
    [InlineData("IIf(True, table(1)(0), 0)", "2")]
    [InlineData("Array(table(1)(0))(0)", "2")]
    [InlineData("VarType(table(1)(0))", "2")]
    [InlineData("Len(books(0)(1))", "1")]
    [InlineData("books(0)(1) & \"\"", "5")]
    public async Task What_an_expression_makes_of_it(string expression, string expected)
    {
        var code = string.Concat(Leads.Select(lead => "Debug.Print CStr(" + expression.Replace("table", lead + "table").Replace("books", lead + "books") + ")\n"));
        await RunModulesAndClasses("Module2.Fill\n" + code, [("Module2", Other)], Classes);
        AssertDebugLog([.. Leads.Select(_ => new Vb6Value(expected))]);
    }

    // Each index is worked out once, in the order that the bare name has.
    [Theory]
    [InlineData("Two(I(1), I(2))(I(3))", "I1 I3 I2 String 12")]
    [InlineData("deep(I(2))(I(1))(I(0))", "I0 I1 I2 Double 1.5")]
    [InlineData("Pair(I(1))(I(0))", "I0 I1 Long 1")]
    [InlineData("Nested(I(1))(I(0))", "I0 I1 Integer 2")]
    public async Task In_which_order(string name, string expected)
    {
        var code = string.Concat(Leads.Select(lead => $"x = {lead}{name}\nShow x\n"));
        await RunModulesAndClasses(Show + "Private Function I(ByVal n As Long) As Long\nDebug.Print \"I\" & n\nI = n\nEnd Function\nModule2.Fill\nDim x As Variant\n" + code,
            [("Module2", Other)], Classes);
        var parts = expected.Split(' ');
        AssertDebugLog([.. Leads.SelectMany(_ => (Vb6Value[])[.. parts[..^2].Select(part => new Vb6Value(part)), new(string.Join(' ', parts[^2..]))])]);
    }

    [Theory]
    [InlineData("marks(1)", "New Mark", "TypeName(Module2.marks(1))", "0", "Mark")]
    [InlineData("marks(1)", "Nothing", "TypeName(Module2.marks(1))", "0", "Nothing")]
    [InlineData("marks(1)", "New Book", "TypeName(Module2.marks(1))", "13", "Mark")]
    [InlineData("marks(9)", "New Mark", "TypeName(Module2.marks(1))", "9", "Mark")]
    [InlineData("objects(1)", "New Mark", "TypeName(Module2.objects(1))", "0", "Mark")]
    [InlineData("deep(1)", "New Mark", "TypeName(Module2.deep(1))", "0", "Mark")]
    [InlineData("deep(1)(0)", "New Mark", "TypeName(deep(1)(0))", "0", "Mark")]
    [InlineData("books(0)(1)", "New Mark", "CStr(books(0)(1))", "0", "set Mark")]
    [InlineData("book(1)", "New Mark", "CStr(book(1))", "0", "set Mark")]
    [InlineData("any", "New Mark", "TypeName(Module2.any)", "0", "Mark")]
    [InlineData("recs(1).V", "New Mark", "TypeName(Module2.recs(1).V)", "0", "Mark")]
    [InlineData("none(0)", "New Mark", "\"\"", "9", "")]
    public async Task What_Set_stores(string target, string given, string shown, string error, string expected)
    {
        var code = string.Concat(Leads.Select(lead => $"Module2.Fill\nSet {lead}{target} = {given}\nDebug.Print CStr(Err.Number)\nErr.Clear\nDebug.Print {shown}\n"));
        await RunModulesAndClasses("On Error Resume Next\n" + code, [("Module2", Other)], Classes);
        AssertDebugLog([.. Leads.SelectMany(_ => new Vb6Value[] { new(error), new(expected) })]);
    }

    // What the element held before goes, and what it holds now stays.
    [Fact]
    public async Task Set_counts_the_objects()
    {
        await RunModulesAndClasses("""
            Dim m As Loud
            Set m = New Loud: m.Name = "first"
            Set Module2.objects(1) = m
            Set m = New Loud: m.Name = "second"
            Set Project1.objects(1) = m
            Set m = Nothing
            Debug.Print Module2.objects(1).Name
            Set Project1.Module2.objects(1) = Nothing
            Debug.Print "end"
            """, [("Module2", Other)], [.. Classes, ("Loud", "Public Name As String\nPrivate Sub Class_Terminate()\nDebug.Print Name & \" goes\"\nEnd Sub")]);
        AssertDebugLog(["first goes", "second", "second goes", "end"]);
    }

    [Theory]
    [InlineData("longs(1)", "5", "CStr(Module2.longs(1))", "5")]
    [InlineData("table(1)(0)", "5", "CStr(table(1)(0))", "5")]
    [InlineData("books(0)(1)", "\"new\"", "CStr(books(0)(1))", "new")]
    [InlineData("grid(1, 1)", "5", "CStr(Module2.grid(1, 1))", "5")]
    [InlineData("recs(1).V", "5", "CStr(Module2.recs(1).V)", "5")]
    [InlineData("any", "5", "CStr(Module2.any)", "5")]
    public async Task What_a_plain_store_does(string target, string given, string shown, string expected)
    {
        var code = string.Concat(Leads.Select(lead => $"Module2.Fill\n{lead}{target} = {given}\nDebug.Print {shown}\n"));
        await RunModulesAndClasses(code, [("Module2", Other)], Classes);
        AssertDebugLog([.. Leads.Select(_ => new Vb6Value(expected))]);
    }

    // The whole variable, with an array in it or to be stored in it.
    [Theory]
    [InlineData("any = Array(1, 2)", "any = Array(3, 4, 5)", "TypeName(Module2.any) & UBound(Module2.any)", "Variant()2")]
    [InlineData("any = Array(1, 2)", "any = {0}longs", "TypeName(Module2.any) & Module2.any(1)", "Long()7")]
    [InlineData("any = Array(1, 2)", "any = Split(\"a b\")", "TypeName(Module2.any)", "String()")]
    [InlineData("any = Array(1, 2)", "any = {0}table(1)", "TypeName(Module2.any) & UBound(Module2.any)", "Variant()1")]
    [InlineData("any = Array(1, 2)", "any = 5", "TypeName(Module2.any)", "Integer")]
    [InlineData("any = Array(1, 2)", "any = {0}Pair(4)", "TypeName(Module2.any) & Module2.any(0)", "Variant()4")]
    [InlineData("ReDim grows(1)", "grows = {0}longs", "CStr(UBound(Module2.grows)) & Module2.grows(1)", "27")]
    [InlineData("any = 1", "any = Array(3, 4, 5)", "TypeName(Module2.any) & UBound(Module2.any)", "Variant()2")]
    public async Task What_a_store_of_the_whole_does(string before, string statement, string shown, string expected)
    {
        var code = string.Concat(Leads.Select(lead => $"Module2.Fill\n{before}\n{lead}{string.Format(statement, lead)}\nDebug.Print {shown}\n"));
        await RunModulesAndClasses(code, [("Module2", Other)], Classes);
        AssertDebugLog([.. Leads.Select(_ => new Vb6Value(expected))]);
    }

    [Theory]
    [InlineData("ReDim {0}grows(3)", "CStr(UBound(Module2.grows)) & Module2.grows(1)", "30")]
    [InlineData("ReDim Preserve {0}grows(3)", "CStr(UBound(Module2.grows)) & Module2.grows(1)", "38")]
    [InlineData("ReDim {0}grows(1 To 2) As Long", "CStr(LBound(Module2.grows))", "1")]
    [InlineData("ReDim {0}any(3)", "TypeName(Module2.any)", "Variant()")]
    [InlineData("Erase {0}longs", "CStr(Module2.longs(1))", "0")]
    [InlineData("ReDim {0}wides(1).D(3)", "CStr(UBound(Module2.wides(1).D)) & Module2.wides(1).D(1)", "30")]
    [InlineData("ReDim Preserve {0}wides(1).D(3)", "CStr(UBound(Module2.wides(1).D)) & Module2.wides(1).D(1)", "36")]
    [InlineData("ReDim Preserve {0}rec.D(3)", "CStr(UBound(Module2.rec.D)) & Module2.rec.D(1)", "35")]
    [InlineData("ReDim {0}rec.Inner.D(2)", "CStr(UBound(Module2.rec.Inner.D))", "2")]
    [InlineData("Erase {0}rec.F", "CStr(Module2.rec.F(1)) & Module2.rec.N", "07")]
    [InlineData("Erase {0}wides(1).F", "CStr(Module2.wides(1).F(1))", "0")]
    public async Task What_ReDim_and_Erase_do(string statement, string shown, string expected)
    {
        var code = string.Concat(Leads.Select(lead => $"Module2.Fill\nModule2.FillWide\nReDim grows(1)\ngrows(1) = 8\nany = Array(1)\n{string.Format(statement, lead)}\nDebug.Print {shown}\n"));
        await RunModulesAndClasses(code, [("Module2", Other)], Classes);
        AssertDebugLog([.. Leads.Select(_ => new Vb6Value(expected))]);
    }

    [Theory]
    [InlineData("Len({0}small)", "2")]
    [InlineData("Len({0}longs(1))", "4")]
    [InlineData("Len({0}when)", "8")]
    [InlineData("LenB({0}small)", "2")]
    [InlineData("Len({0}any)", "3")]
    [InlineData("Len({0}rec.N)", "4")]
    [InlineData("LenB({0}rec.N)", "4")]
    [InlineData("Len({0}rec.F(1))", "4")]
    [InlineData("Len({0}rec.Inner.K)", "2")]
    [InlineData("Len({0}rec.S)", "5")]
    public async Task What_Len_says(string expression, string expected)
    {
        await RunModulesAndClasses("Module2.any = 123\nModule2.FillWide\n" + string.Concat(Leads.Select(lead => $"Debug.Print CStr({string.Format(expression, lead)})\n")), [("Module2", Other)], Classes);
        AssertDebugLog([.. Leads.Select(_ => new Vb6Value(expected))]);
    }

    // `For Project1.Module2.small = 1 To 3` doesn't parse yet.
    [Theory]
    [InlineData("")]
    [InlineData("Module2.")]
    [InlineData("Project1.")]
    public async Task A_loops_counter(string lead)
    {
        await RunModulesAndClasses($"Dim n As Long\nFor {lead}small = 1 To 3\nn = n + small\nNext\nDebug.Print CStr(n) & CStr(Module2.small)", [("Module2", Other)], Classes);
        AssertDebugLog(["64"]);
    }

    [Theory]
    [InlineData("Width = 5", "Module2.Width", "5")]
    [InlineData("Cell(2) = 5", "Module2.Cell(2)", "5")]
    [InlineData("Cell(1) = {0}Width + 1", "Module2.Cell(1)", "8")]
    public async Task What_a_property_takes(string statement, string shown, string expected)
    {
        var code = string.Concat(Leads.Select(lead => $"Module2.Width = 7\n{lead}{string.Format(statement, lead)}\nDebug.Print CStr({shown})\n"));
        await RunModulesAndClasses(code, [("Module2", Other)], Classes);
        AssertDebugLog([.. Leads.Select(_ => new Vb6Value(expected))]);
    }

    // With the project's name alone, a local isn't meant, and neither is the module's own Private.
    [Theory]
    [InlineData("Dim small As Long: small = 50: Debug.Print CStr(Project1.small)", "2")]
    [InlineData("Dim small As Long: small = 50: Project1.small = 9: Debug.Print CStr(Module2.small) & \"|\" & CStr(small)", "9|50")]
    [InlineData("Dim longs(2) As Long: longs(1) = 50: Debug.Print CStr(Project1.longs(1))", "7")]
    [InlineData("Debug.Print CStr(Project1.both)", "2")]
    [InlineData("Debug.Print CStr(Project1.boths(1))", "2")]
    [InlineData("Debug.Print CStr(Project1.BothF)", "2")]
    [InlineData("Debug.Print CStr(Project1.BothF(1))", "2")]
    [InlineData("Debug.Print CStr(Project1.BothP)", "2")]
    [InlineData("Debug.Print CStr(Project1.BothC)", "2")]
    [InlineData("Debug.Print CStr(Project1.BothE)", "2")]
    [InlineData("Debug.Print CStr(Len(Project1.sized))", "2")]
    [InlineData("Project1.both = 9: Debug.Print CStr(Module2.both) & \"|\" & CStr(both)", "9|1")]
    [InlineData("Project1.boths(1) = 9: Debug.Print CStr(Module2.boths(1)) & \"|\" & CStr(boths(1))", "9|1")]
    [InlineData("Project1.BothP = 9: Debug.Print CStr(Module2.BothP) & \"|\" & CStr(BothP)", "9|1")]
    [InlineData("Project1.BothSub 5: Debug.Print CStr(Module2.both) & \"|\" & CStr(both)", "7|1")]
    [InlineData("Call Project1.BothSub(5): Debug.Print CStr(Module2.both) & \"|\" & CStr(both)", "7|1")]
    [InlineData("ReDim Project1.bothd(3): Debug.Print CStr(UBound(Module2.bothd)) & \"|\" & CStr(UBound(bothd))", "3|1")]
    [InlineData("For Project1.both = 1 To 3: Next: Debug.Print CStr(Module2.both) & \"|\" & CStr(both)", "4|1")]
    [InlineData("Raise Project1.both: Debug.Print CStr(Module2.both) & \"|\" & CStr(both)", "9|1")]
    [InlineData("Module1.both = 9: Debug.Print CStr(Module2.both) & \"|\" & CStr(both)", "2|9")]
    [InlineData("Module1.boths(1) = 9: Debug.Print CStr(Module1.boths(1))", "9")]
    [InlineData("ReDim Module1.bothd(4): Debug.Print CStr(UBound(bothd))", "4")]
    [InlineData("Dim Module2 As Long: Debug.Print CStr(Project1.Module2.both)", "2")]
    public async Task Whose_name_it_is(string statement, string expected)
    {
        await RunModulesAndClasses(OwnPrivates + $"both = 1: boths(1) = 1: ownP = 1: ReDim bothd(1)\nSecond\n{statement}", [("Module2", Other)], Classes);
        AssertDebugLog([expected]);
    }

    [Theory]
    [InlineData("Debug.Print Project1.alone", "Method or data member not found")]
    [InlineData("Debug.Print Project1.boths2", "Method or data member not found")]
    [InlineData("Debug.Print Project1.twice", "Ambiguous name detected: twice")]
    [InlineData("Debug.Print Project1.TwiceF(1)", "Ambiguous name detected: TwiceF")]
    [InlineData("Project1.twice = 5", "Ambiguous name detected: twice")]
    [InlineData("Project1.BothC = 5", "Assignment to constant not permitted")]
    [InlineData("Module2.longs = Module2.grows", "Can't assign to array")]
    [InlineData("Set Project1.longs = New Mark", "Can't assign to array")]
    [InlineData("Set Module2.grows = New Mark", "Can't assign to array")]
    [InlineData("Set longs = New Mark", "Can't assign to array")]
    [InlineData("Set boths = New Mark", "Can't assign to array")]
    public async Task Whose_name_it_cannot_be(string statement, string error)
    {
        var run = () => RunModulesAndClasses(OwnPrivates + "Private alone As Long\nPublic twice As Long\nPublic Function TwiceF(ByVal n As Long) As Long\nEnd Function\n" + statement,
            [("Module2", Other + "\nPublic Function TwiceF(ByVal n As Long) As Long\nEnd Function"), ("Module3", "Public twice As Long")], Classes);
        (await run.Should().ThrowAsync<Exception>()).Which.Message.Should().Contain(error);
    }

    // Inside a Function that has the target's name, the name behind its module is the module's all the same.
    [Theory]
    [InlineData("longs(1) = 5", "CStr(Module2.longs(1))", "5")]
    [InlineData("table(1)(0) = 5", "CStr(Module2.table(1)(0))", "5")]
    [InlineData("any = 5", "CStr(Module2.any)", "5")]
    [InlineData("any = Array(1, 2)", "TypeName(Module2.any)", "Variant()")]
    [InlineData("rate = 5", "TypeName(Module2.rate) & Module2.rate.Rate", "Coin5")]
    [InlineData("rate = Array(1, 2)(1)", "TypeName(Module2.rate) & Module2.rate.Rate", "Coin2")]
    [InlineData("grows = Module2.longs", "CStr(UBound(Module2.grows))", "2")]
    [InlineData("small = 5", "CStr(Module2.small)", "5")]
    [InlineData("wide = 5", "CStr(Module2.wide)", "5")]
    [InlineData("book(1) = 5", "CStr(Module2.book(1))", "5")]
    [InlineData("recs(1).V = 5", "CStr(Module2.recs(1).V)", "5")]
    public async Task In_a_Function_of_that_name(string statement, string shown, string expected)
    {
        var name = new string([.. statement.TakeWhile(char.IsLetter)]);
        foreach (var kind in (string[])["", " As Object", " As Long", " As Variant()"])
        {
            debug.Clear();
            await RunModulesAndClasses($"Private Function {name}(){kind}\nModule2.{statement}\nDebug.Print {shown}\nModule2.Fill\nProject1.{statement}\nDebug.Print {shown}\n"
                + $"Module2.Fill\nProject1.Module2.{statement}\nEnd Function\nModule2.Fill\nSet Module2.rate = New Coin\n{name}\nDebug.Print {shown}", [("Module2", Other)], Classes);
            AssertDebugLog([expected, expected, expected]);
        }
    }

    // The default member that an index goes to can write to the variable that's written there (#8357), to read and to store.
    [Theory]
    [InlineData("{0}bump(v) = 5", "11")]
    [InlineData("{0}bumps(0)(v) = 5", "11")]
    [InlineData("{0}MakeBump()(v) = 5", "11")]
    [InlineData("r = {0}bump(v)", "2")]
    [InlineData("r = {0}bumps(0)(v)", "2")]
    [InlineData("r = {0}MakeBump()(v)", "2")]
    [InlineData("r = {0}bump((v))", "1")]
    public async Task An_index_that_is_written_to(string statement, string expected)
    {
        var code = string.Concat(Leads.Select(lead => $"v = 1\n{string.Format(statement, lead)}\nDebug.Print CStr(v)\n"));
        await RunModulesAndClasses("Dim v As Variant, r As Variant\nModule2.Fill\n" + code, [("Module2", Other)], Classes);
        AssertDebugLog([.. Leads.Select(_ => new Vb6Value(expected))]);
    }

    [Theory]
    [InlineData("{0}coins(1).Rate = 5", "CStr(Module2.coins(1).Rate)", "5")]
    [InlineData("{0}deep(1)(0).Rate = 5", "CStr(Module2.deep(1)(0).Rate)", "5")]
    [InlineData("{0}shelf(1)!k.Rate = 5", "CStr(Module2.shelf(1)!k.Rate)", "5")]
    [InlineData("{0}Shelves()!k.Rate = 5", "CStr(Module2.shelf(1)!k.Rate)", "5")]
    public async Task Further_stores(string statement, string shown, string expected)
    {
        var code = string.Concat(Leads.Select(lead => $"Module2.Fill\nSet deep(1)(0) = New Coin\n{string.Format(statement, lead)}\nDebug.Print {shown}\n"));
        await RunModulesAndClasses(code, [("Module2", Other)], Classes);
        AssertDebugLog([.. Leads.Select(_ => new Vb6Value(expected))]);
    }

    // An Enum of this module hides its name, and not the other module's variable.
    [Fact]
    public async Task A_variable_with_an_Enums_name()
    {
        await RunModules("""
            Private Enum Shade
                Dark
            End Enum
            Module2.Shade = 5: Debug.Print CStr(Module2.Shade)
            Project1.Shade = Project1.Shade + 1: Debug.Print CStr(Module2.Shade)
            Project1.Module2.Shade = Project1.Module2.Shade + 1: Debug.Print CStr(Module2.Shade)
            """, ("Module2", "Public Shade As Long"));
        AssertDebugLog(["5", "6", "7"]);
    }

    // At module level the project's name finds the same: `Project1.M` isn't the module's own Private M.
    [Fact]
    public async Task At_module_level()
    {
        await RunModules("""
            Private Const M = 1
            Private Enum Mine
                PE = 1
            End Enum
            Const C = Project1.M
            Const C2 = Project1.M + 1
            Const C3 = Project1.PE
            Const C4 = Project1.L
            Private Const L = 1
            Const C5 = Project1.E & "x"
            Const C6 = Project1.W
            Private d(Project1.M) As Long, d2(Project1.PE To 5) As Long
            Enum Later
                A = Project1.M
                B = Project1.PE + 10
            End Enum
            Private Type T
                F(Project1.M) As Long
            End Type
            Private Function Opt(Optional ByVal v As Long = Project1.M) As Long
                Opt = v
            End Function
            Private Function Loc() As String
                Const M = 9
                Const K = Project1.M
                Dim z(Project1.M) As Long
                Loc = K & UBound(z)
            End Function
            Dim r As T
            Debug.Print C & "|" & C2 & "|" & C3 & "|" & C4 & "|" & C5 & "|" & C6 & "|" & UBound(d) & "|" & LBound(d2) & "|" & A & "|" & B & "|" & UBound(r.F) & "|" & Opt() & "|" & Loc()
            """, ("Module2", "Public Const M = 3, L = 3, E = \"two\"\nPublic Enum Theirs\nPE = 3\nEnd Enum\nPublic Const W = Project1.Module3.X + 1"), ("Module3", "Public Const X = 7"));
        AssertDebugLog(["3|4|3|3|twox|8|3|3|3|13|3|3|33"]);
    }

    [Theory]
    [InlineData("Private Const Z = 1", "Z", "Method or data member not found")]
    [InlineData("Public Const M = 1", "M", "Ambiguous name detected: M")]
    [InlineData("Public Const O = 1", "O", "Circular dependencies between modules")]
    public async Task At_module_level_refused(string own, string name, string error)
    {
        var run = () => RunModules($"{own}\nConst C = Project1.{name}\nDebug.Print C", ("Module2", "Public Const M = 3"));
        (await run.Should().ThrowAsync<VBCompileErrorException>()).Which.Message.Should().Contain(error);
    }

    // A Declare is found by it too. It's the call that isn't done, and an error handler sees that.
    [Fact]
    public async Task A_Declare()
    {
        async Task<string> Said(string lead)
        {
            debug.Clear();
            try
            {
                await RunModules($"On Error Resume Next\n{lead}Nap 1\nDebug.Print CStr(Err.Number)", ("Module2", "Public Declare Sub Nap Lib \"no-such-library\" (ByVal n As Long)"));
                return debug.Single().ToString();
            }
            catch (Exception e)
            {
                return e.Message;
            }
        }
        var bare = await Said("");
        (await Said("Module2.")).Should().Be(bare);
        (await Said("Project1.")).Should().Be(bare);
        (await Said("Project1.Module2.")).Should().Be(bare);
    }

    // An array of values takes no Set. VB6 doesn't compile it.
    [Theory]
    [InlineData("Set longs(1) = New Mark")]
    [InlineData("Set Module2.longs(1) = New Mark")]
    [InlineData("Set Project1.longs(1) = New Mark")]
    [InlineData("Set Module2.grid(1, 1) = New Mark")]
    public async Task Set_into_an_array_of_values(string statement)
    {
        var run = () => RunModulesAndClasses(statement, [("Module2", Other)], Classes);
        (await run.Should().ThrowAsync<VBCompileErrorException>()).Which.Message.Should().Contain("Object required");
    }

    // The index is looked at before the value's own error, also where the value came from a variable.
    [Theory]
    [InlineData("deep(9) = q", "9")]
    [InlineData("Module2.deep(9) = q", "9")]
    [InlineData("deep(1) = q", "438")]
    [InlineData("longs(9) = q", "438")]
    [InlineData("items(1) = q", "424")]
    [InlineData("Module2.items(1) = q", "424")]
    public async Task An_object_without_a_value(string statement, string error)
    {
        await RunModulesAndClasses($"Module2.Fill\nDim q As New Mark\nOn Error Resume Next\n{statement}\nDebug.Print CStr(Err.Number)\nDebug.Print TypeName(Module2.deep(1))",
            [("Module2", Other)], Classes);
        AssertDebugLog([error, "Variant()"]);
    }

    private const string Show = """
        Private Sub Show(ByVal v As Variant)
            If IsArray(v) Then Debug.Print TypeName(v) Else Debug.Print TypeName(v) & " " & v
        End Sub

        """;

    private const string OwnPrivates = """
        Private both As Long, boths(2) As Long, ownP As Long, bothd() As Long, sized As Double
        Private Const BothC As Long = 1
        Private Enum Mine
            BothE = 1
        End Enum
        Private Function BothF(Optional ByVal i As Long) As Long
            BothF = 1
        End Function
        Private Property Get BothP() As Long
            BothP = ownP
        End Property
        Private Property Let BothP(ByVal v As Long)
            ownP = v
        End Property
        Private Sub BothSub(ByVal i As Long)
            both = both + i
        End Sub
        Private Sub Raise(x As Long)
            x = x + 7
        End Sub

        """;

    private const string Other = """
        Public Type Rec
            V As Variant
        End Type
        Public Type Narrow
            K As Integer
            D() As Long
        End Type
        Public Type Broad
            N As Long
            S As String
            D() As Long
            F(1) As Long
            Inner As Narrow
        End Type
        Public rec As Broad, wides(1) As Broad, rate As Object, bump As Bump, bumps(1) As Bump, coins As Collection, shelf As Collection
        Public Function Shelves() As Collection
            Set Shelves = shelf(1)
        End Function
        Public Function MakeBump() As Bump
            Set MakeBump = New Bump
        End Function
        Public table As Variant, deep(2) As Variant, longs(2) As Long, grid(2, 2) As Long, books(1) As Book, book As Book, held(1) As Variant
        Public items As Collection, recs(1) As Rec, marks(2) As Mark, objects(1) As Object, none() As Object, any As Variant
        Public grows() As Long, small As Integer, when As Date, cells(3) As Long, wide As Long
        Public both As Long, boths(2) As Long, theirP As Long, bothd() As Long, sized As Integer
        Public Const BothC As Long = 2
        Public Enum Theirs
            BothE = 2
        End Enum
        Public Sub Second()
            small = 2: longs(1) = 7: both = 2: boths(1) = 2: theirP = 2: ReDim bothd(1)
        End Sub
        Public Function BothF(Optional ByVal i As Long) As Long
            BothF = 2
        End Function
        Public Property Get BothP() As Long
            BothP = theirP
        End Property
        Public Property Let BothP(ByVal v As Long)
            theirP = v
        End Property
        Public Sub BothSub(ByVal i As Long)
            both = both + i
        End Sub
        Public Property Get Width() As Long
            Width = wide
        End Property
        Public Property Let Width(ByVal v As Long)
            wide = v
        End Property
        Public Property Get Cell(ByVal i As Long) As Long
            Cell = cells(i)
        End Property
        Public Property Let Cell(ByVal i As Long, ByVal v As Long)
            cells(i) = v
        End Property
        Public Sub FillWide()
            rec.N = 7: rec.S = "field": rec.F(1) = 8: ReDim rec.D(1): rec.D(1) = 5
            wides(1).F(1) = 8: ReDim wides(1).D(1): wides(1).D(1) = 6
        End Sub
        Public Sub Fill()
            table = Array(1, Array(2, 3), 4)
            Set rate = New Coin: Set bump = New Bump: Set bumps(0) = New Bump
            Set coins = New Collection: coins.Add New Coin
            Set shelf = New Collection: shelf.Add New Collection: shelf(1).Add New Coin, "k"
            deep(1) = Array("x"): deep(2) = Array(1, Array(1.5))
            longs(1) = 7: grid(1, 1) = 9
            Set books(0) = New Book: books(0)(1) = 5
            Set book = New Book: book(1) = 6
            Set held(1) = book
            Set items = New Collection: items.Add 5
            recs(1).V = Array(8)
            Set marks(1) = New Mark
        End Sub
        Public Function Pair(ByVal i As Long) As Variant
            Pair = Array(i, 9)
        End Function
        Public Function Two(ByVal i As Long, ByVal j As Long) As Variant
            Two = Array(0, 0, 0, i & j)
        End Function
        Public Function Nested() As Variant
            Nested = Array(1, Array(2, 3))
        End Function
        Public Function TheBook() As Book
            Set TheBook = book
        End Function
        Public Property Get PairOf(ByVal i As Long) As Variant
            PairOf = Array(i, 9)
        End Property
        Public Property Get NestedOf() As Variant
            NestedOf = Array(1, Array(2, 3))
        End Property
        """;

    private static readonly (string, string)[] Classes =
    [
        ("Mark", "Public N As Long"),
        ("Coin", "Private m As Variant\nPublic Property Get Rate() As Variant\nAttribute Rate.VB_UserMemId = 0\nRate = m\nEnd Property\nPublic Property Let Rate(ByVal v As Variant)\nm = v\nEnd Property"),
        ("Bump", "Public Property Get Item(x As Variant) As Variant\nAttribute Item.VB_UserMemId = 0\nx = x + 1\nItem = x\nEnd Property\n"
            + "Public Property Let Item(x As Variant, ByVal v As Variant)\nx = x + 10\nEnd Property"),
        ("Book", """
            Private m As Variant
            Public Property Get Item(ByVal i As Long) As Variant
            Attribute Item.VB_UserMemId = 0
                Item = m
            End Property
            Public Property Let Item(ByVal i As Long, ByVal v As Variant)
                m = v
            End Property
            Public Property Set Item(ByVal i As Long, ByVal v As Object)
                m = "set " & TypeName(v)
            End Property
            """),
    ];
}
