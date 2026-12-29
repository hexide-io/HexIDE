using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// A For Each whose variable has a longer name, a Type's field, an array's element or a module's variable (#9024). VB6 SP6, native and p-code,
/// 386 statements: docs/vb6-fidelity-oracle/for-each-with-longer-names.md.
/// </summary>
public class ForEachNamesTests : BaseVBTestFixture
{
    private static readonly string[] Variants =
    [
        "v", "t.V", "t.I.V", "u(1).V", "w(1)", "t.W(1)", "Module1.own", "Module2.gv", "Project1.gv", "Project1.Module2.gv", "Module2.r.V", "Module2.gw(1)",
        "Project1.Module2.gu(1).V",
    ];

    private static readonly string[] Objects =
    [
        "o", "t.O", "oa(1)", "Module2.go", "Project1.Module2.r.O", "Module2.goa(1)", "kk", "t.C", "ka(1)", "Module2.gc", "Module2.r.C",
    ];

    public static readonly MatrixTheoryData<string, string> OverVariants = new(Variants,
    [
        "For Each {0} In arr: Say {0}: Next|7 8|Empty",
        "For Each {0} In arr: Say {0}: Next {0}|7 8|Empty",
        "For Each {0} In col: Say {0}.N: Next|1 2|Empty",
        "For Each {0} In arr: Exit For: Next: Say {0}|7|Integer",
        "For j = 1 To 2: For Each {0} In arr: Say j & {0}: Next {0}, j|17 18 27 28|Empty",
        "For Each {0} In arr: Say {0}: {0} = 5: Next|7 8|Empty",
        "For Each {0} In longs: Say TypeName({0}): Next|Long Long|Empty",
        "{0} = arr: For Each {0} In {0}: Say TypeName({0}): Next: Say Err.Number|Variant() 10|Variant()",
        "Set {0} = k: For Each {0} In Nob: Say 1: Next: Say Err.Number|1 92|Empty",
        "Set {0} = k: For Each {0} In dyn: Say 1: Next: Say Err.Number|1 92|Thing",
        "For Each {0} In mixed: Say TypeName({0}): Next|Integer Thing|Empty",
    ]);

    public static readonly MatrixTheoryData<string, string> OverObjects = new(Objects,
    [
        "For Each {0} In col: Say {0}.N: Next|1 2|Nothing",
        "For Each {0} In col: Say {0}.N: Next {0}|1 2|Nothing",
        "For Each {0} In col: Exit For: Next: Say {0}.N|1|Thing",
        "Set {0} = k: For Each {0} In arr: Say 1: Next: Say Err.Number|1 92|Thing",
        "Set {0} = k: For Each {0} In Nob: Say 1: Next: Say Err.Number|1 92|Thing",
        "Set {0} = k: For Each {0} In five: Say 1: Next: Say Err.Number|1 92|Thing",
        "For Each {0} In mixed: Say TypeName({0}): Next: Say Err.Number|Nothing Thing 424|Nothing",
    ]);

    [Theory]
    [MemberData(nameof(OverVariants))]
    [MemberData(nameof(OverObjects))]
    public async Task What_the_body_sees_and_what_is_left(string variable, string row)
    {
        var parts = row.Split('|');
        await Run(string.Format(parts[0], variable), $"TypeName({variable})");
        AssertDebugLog([parts[1], parts[2]]);
    }

    // The object is let go before an item that's no object is looked at, where the variable is declared As Object, and after it where it's a class's.
    [Theory]
    [InlineData("o", "Nothing")]
    [InlineData("t.O", "Nothing")]
    [InlineData("oa(1)", "Nothing")]
    [InlineData("kk", "Thing")]
    [InlineData("t.C", "Thing")]
    [InlineData("ka(1)", "Thing")]
    public async Task An_item_that_is_no_object(string variable, string held)
    {
        await Run($"Set {variable} = k: For Each {variable} In mixed: Say TypeName({variable}): Exit For: Next: Say Err.Number", $"TypeName({variable})");
        AssertDebugLog([held + " 424", held]);
    }

    // The place is worked out for each item and once more for the end.
    [Theory]
    [InlineData("For Each w(Ix(1)) In arr: Say w(1): Next", "i1 7 i1 8 i1")]
    [InlineData("For Each w(Ix(1)) In arr: Say w(1): Next w(Ix(2))", "i1 7 i1 8 i1")]
    [InlineData("For Each w(Ix(1)) In col: Exit For: Next", "i1")]
    [InlineData("For Each oa(Ix(1)) In col: Say oa(1).N: Next", "i1 1 i1 2 i1")]
    [InlineData("For Each w(Ix(1)) In Pair(): Say w(1): Next", "pair i1 7 i1 8 i1")]
    [InlineData("For Each w(Ix(1)) In Nob: Say 1: Next: Say Err.Number", "i1 1 i1 92")]
    [InlineData("For Each w(Ix(1)) In dyn: Say 1: Next: Say Err.Number", "i1 1 i1 92")]
    [InlineData("For Each w(i) In arr: i = i + 1: Next: Say w(0): Say w(1): Say TypeName(w(2))", "7 8 Empty")]
    [InlineData("For Each u(i).V In arr: i = i + 1: Next: Say u(0).V: Say u(1).V: Say TypeName(u(2).V)", "7 8 Empty")]
    // One that isn't there: the header goes on into the body, and Next ends the loop.
    [InlineData("For Each w(9) In arr: Say 1: Next: Say Err.Number", "1 9")]
    [InlineData("For Each w(9) In col: Say 1: Next: Say Err.Number", "1 9")]
    [InlineData("i = 9: For Each w(i) In arr: i = 1: Say TypeName(w(1)): Next: Say Err.Number", "Empty 92")]
    [InlineData("i = 9: For Each w(i) In col: i = 1: Say TypeName(w(1)): Next: Say Err.Number", "Empty 92")]
    [InlineData("i = 1: For Each w(i) In arr: i = 9: Say 1: Next: Say Err.Number: Say w(1)", "1 9 7")]
    public async Task How_often_the_place_is_looked_for(string statement, string expected)
    {
        await Run(statement);
        AssertDebugLog([expected]);
    }

    [Theory]
    [InlineData("i = 9: For Each w(i) In arr", "", "Resume Next", "h9 in h9 after")]
    [InlineData("i = 9: For Each w(i) In col", "", "Resume Next", "h9 in h9 after")]
    [InlineData("i = 9: For Each w(i) In arr", "", "i = 1: Resume", "h9 in in after")]
    [InlineData("i = 9: For Each w(i) In col", "", "i = 1: Resume", "h9 in in after")]
    [InlineData("i = 1: For Each w(i) In arr", ": i = 9", "Resume Next", "in h9 after")]
    [InlineData("i = 1: For Each w(i) In arr", ": Say w(1): i = 9", "i = 1: Resume", "in 7 h9 in 8 h9 after")]
    [InlineData("For Each oa(1) In arr", "", "Resume Next", "h424 in h92 after")]
    public async Task With_a_handler(string header, string body, string resume, string expected)
    {
        await Run($"On Error GoTo h\n{header}\nSay \"in\"{body}\nNext\nSay \"after\"\nGoTo done\nh: Say \"h\" & Err.Number\n{resume}\ndone:");
        AssertDebugLog([expected]);
    }

    // The array is free again when the handler leaves for good.
    [Fact]
    public async Task A_loop_that_a_handler_leaves_holds_no_array()
    {
        await RunModulesAndClasses(Declarations + "Sub Leave(a() As Variant)\nDim w(3) As Variant, i As Long\nOn Error GoTo h\ni = 1\nFor Each w(i) In a\ni = 9\nNext\nExit Sub\nh:\nEnd Sub\n"
            + "Sub Test()\nDim a() As Variant\nReDim a(1)\nLeave a\nReDim a(2)\nDebug.Print CStr(UBound(a))\nEnd Sub\nTest", [("Module2", Other)], [("Thing", Class)]);
        AssertDebugLog(["2"]);
    }

    // And when it goes on: after the loop, into the body, and at the header once more.
    [Theory]
    [InlineData("For Each w(i) In a", "i = 9", "Resume Next", "h9 2")]
    [InlineData("For Each w(i) In a", "i = 9", "i = 1: Resume", "h9 h9 2")]
    [InlineData("For Each w(i) In a", "i = 9", "j = j + 1: If j = 1 Then Resume Else Resume Next", "h9 h9 2")]
    [InlineData("For Each p In a", "Say 1", "Resume Next", "h13 1 h13 2")]
    [InlineData("For Each p In a", "Say 1", "j = j + 1: If j = 1 Then Resume Else Resume Next", "h13 h13 1 h13 2")]
    public async Task A_loop_that_a_handler_goes_on_with_holds_no_array(string header, string body, string resume, string expected)
    {
        await RunModulesAndClasses(Declarations + $"Sub Leave(p As Variant)\nDim w(3) As Variant, i As Long, j As Long, a() As Variant\nReDim a(1)\nOn Error GoTo h\ni = 1\n{header}\n{body}\nNext\nOn Error GoTo 0\n"
            + $"ReDim a(2)\nSay UBound(a)\nExit Sub\nh: Say \"h\" & Err.Number\n{resume}\nEnd Sub\nSub Test()\nDim n As Long\nLeave n\nDebug.Print Mid$(said, 2)\nEnd Sub\nTest", [("Module2", Other)], [("Thing", Class)]);
        AssertDebugLog([expected]);
    }

    // As with a For, Next names a declaration (#8943), and the two kinds of loop share that rule.
    [Theory]
    [InlineData("For Each t.V In arr: Next tt.V")]
    [InlineData("For Each t.V In arr: Next u(1).V")]
    [InlineData("For Each w(1) In arr: Next w(2)")]
    [InlineData("For Each w(1) In arr: Next w")]
    [InlineData("For Each Module2.gv In arr: Next gv")]
    [InlineData("For Each gv In arr: Next Module2.gv")]
    [InlineData("With t: For Each .V In arr: Next t.V: End With")]
    [InlineData("With t: For Each t.V In arr: Next .V: End With")]
    public async Task Which_Next_ends_it(string statement)
    {
        await Run("On Error GoTo 0: " + statement + ": Say 1");
        AssertDebugLog(["1"]);
    }

    [Theory]
    [InlineData("With t: For Each .V In arr: Say .V: Next: End With", "7 8")]
    [InlineData("With t: For Each .O In col: Say .O.N: Next .O: End With", "1 2")]
    [InlineData("With t: For j = 1 To 2: For Each .W(1) In arr: Say j & .W(1): Next .W(1), j: End With", "17 18 27 28")]
    [InlineData("With t.I: For Each .V In arr: Say t.I.V: Next: End With", "7 8")]
    [InlineData("For Each t.V In arr: For Each t.I.V In arr: Say t.V & t.I.V: Next t.I.V, t.V", "77 78 87 88")]
    [InlineData("Set w(1) = col: For Each w(2) In w(1): Say w(2).N: Next", "1 2")]
    public async Task Together(string statement, string expected)
    {
        await Run("On Error GoTo 0: " + statement);
        AssertDebugLog([expected]);
    }

    // A parameter As Object is left Nothing as well. It was Empty.
    [Theory]
    [InlineData("ThroughAParameter o, col", "Thing Thing 0 Nothing")]
    [InlineData("ThroughAParameter t.O, col", "Thing Thing 0 Nothing")]
    [InlineData("ThroughAParameter o, arr", "Nothing 92 Nothing")]
    // It lets go of what's there before an item that's no object, though it stands for a variable of a class.
    [InlineData("Set kk = k: ThroughAParameter kk, mixed: Say TypeName(kk)", "Nothing Thing 424 Nothing Nothing")]
    [InlineData("Set kk = k: col.Add 5: ThroughAParameter kk, col: Say TypeName(kk)", "Thing Thing 424 Nothing Nothing")]
    public async Task An_object_parameter(string statement, string expected)
    {
        await Run(statement);
        AssertDebugLog([expected]);
    }

    // Whatever a Variant holds, and however it's declared, it takes an array's elements and is Empty afterwards.
    [Theory]
    [InlineData("Dim x", "x")]
    [InlineData("Dim x As Variant", "x")]
    [InlineData("Static x", "x")]
    [InlineData("", "undeclared")]
    [InlineData("", "own")]
    [InlineData("", "Module2.gv")]
    [InlineData("", "gv")]
    public async Task A_Variant_that_holds_an_object(string declaration, string variable)
    {
        await Run($"{declaration}\nOn Error GoTo 0\nSet {variable} = k: For Each {variable} In arr: Say {variable}: Next: Set {variable} = k: For Each {variable} In col: Say {variable}.N: Next", $"TypeName({variable})");
        AssertDebugLog(["7 8 1 2", "Empty"]);
    }

    // So does a Function's own name, a parameter and a class's field.
    [Theory]
    [InlineData("Private Function Mine()", "End Function", "TypeName(Mine())")]
    [InlineData("Private Function Mine() As Variant", "End Function", "TypeName(Mine())")]
    [InlineData("Private Property Get Mine()", "End Property", "TypeName(Mine)")]
    [InlineData("Private Function Other_(Mine)", "End Function", "TypeName(Other_(0))")]
    [InlineData("Private Function Other_(ByVal Mine As Variant)", "End Function", "TypeName(Other_(0))")]
    [InlineData("Private Function Other_(Optional Mine As Variant)", "End Function", "TypeName(Other_())")]
    public async Task A_name_of_a_procedure_that_holds_an_object(string header, string end, string call)
    {
        await RunModulesAndClasses(Declarations + $"{header}\nDim k As New Thing, c As New Collection\nk.N = 3: c.Add k\nSet Mine = k: For Each Mine In Array(7, 8): Say Mine: Next: Set Mine = k: For Each Mine In c: Say Mine.N: Next: Say TypeName(Mine)\n{end}\n"
            + $"Sub Test()\nDebug.Print {call}\nDebug.Print Mid$(said, 2)\nEnd Sub\nTest", [("Module2", Other)], [("Thing", Class)]);
        AssertDebugLog(["Empty", "7 8 3 Empty"]);
    }

    [Fact]
    public async Task A_field_of_the_class_itself()
    {
        await RunModulesAndClasses("Dim h As New Holder\nh.Go\n", [], [("Holder", "Public F, F2 As Variant\nPrivate p\nPublic Sub Go()\nDim s\nSet F = Me: For Each F In Array(1, 2): s = s & F: Next\n"
            + "Set F2 = Me: For Each F2 In Array(3): s = s & F2: Next\nSet p = Me: For Each p In Array(4): s = s & p: Next\nDebug.Print s & TypeName(F) & TypeName(F2) & TypeName(p)\nEnd Sub")]);
        AssertDebugLog(["1234EmptyEmptyEmpty"]);
    }

    // A Let into such a parameter converts, as `p = 7` does. A For Each doesn't.
    [Theory]
    [InlineData("ThroughAVariantParameter n, longs", "Long 13 Long")]
    [InlineData("ThroughAVariantParameter n, col", "Long 13 Long")]
    [InlineData("ThroughAVariantParameter t.N, arr", "Long 13 Long")]
    [InlineData("ThroughAVariantParameter longs(1), arr", "Long 13 Long")]
    [InlineData("ThroughAVariantParameter t.V, arr", "Integer Integer 0 Empty")]
    [InlineData("ThroughAVariantParameter v, arr", "Integer Integer 0 Empty")]
    // One of an object keeps it, whatever is walked, and though there's nothing to walk (#9006).
    [InlineData("Set o = k: ThroughAVariantParameter o, col", "Thing 13 Thing")]
    [InlineData("Set o = k: ThroughAVariantParameter o, New Collection", "Thing 13 Thing")]
    [InlineData("Set o = k: ThroughAVariantParameter o, arr", "Thing 13 Thing")]
    [InlineData("Set kk = k: ThroughAVariantParameter kk, col", "Thing 13 Thing")]
    [InlineData("Set kk = k: ThroughAVariantParameter kk, New Collection", "Thing 13 Thing")]
    [InlineData("Set kk = k: ThroughAVariantParameter kk, arr", "Thing 13 Thing")]
    [InlineData("Set t.O = k: ThroughAVariantParameter t.O, col", "Thing 13 Thing")]
    [InlineData("Set t.O = k: ThroughAVariantParameter t.O, New Collection", "Thing 13 Thing")]
    [InlineData("Set t.O = k: ThroughAVariantParameter t.O, arr", "Thing 13 Thing")]
    [InlineData("Set t.C = k: ThroughAVariantParameter t.C, col", "Thing 13 Thing")]
    [InlineData("Set t.C = k: ThroughAVariantParameter t.C, New Collection", "Thing 13 Thing")]
    [InlineData("Set t.C = k: ThroughAVariantParameter t.C, arr", "Thing 13 Thing")]
    [InlineData("Set oa(1) = k: ThroughAVariantParameter oa(1), col", "Thing 13 Thing")]
    [InlineData("Set oa(1) = k: ThroughAVariantParameter oa(1), New Collection", "Thing 13 Thing")]
    [InlineData("Set oa(1) = k: ThroughAVariantParameter oa(1), arr", "Thing 13 Thing")]
    [InlineData("Set ka(1) = k: ThroughAVariantParameter ka(1), col", "Thing 13 Thing")]
    [InlineData("Set ka(1) = k: ThroughAVariantParameter ka(1), New Collection", "Thing 13 Thing")]
    [InlineData("Set ka(1) = k: ThroughAVariantParameter ka(1), arr", "Thing 13 Thing")]
    [InlineData("Set v = k: ThroughAVariantParameter v, col", "Thing Thing 0 Empty")]
    [InlineData("Set v = k: ThroughAVariantParameter v, New Collection", "0 Empty")]
    [InlineData("Set v = k: ThroughAVariantParameter v, arr", "Integer Integer 0 Empty")]
    [InlineData("Set t.V = k: ThroughAVariantParameter t.V, col", "Thing Thing 0 Empty")]
    [InlineData("Set t.V = k: ThroughAVariantParameter t.V, New Collection", "0 Empty")]
    [InlineData("Set t.V = k: ThroughAVariantParameter t.V, arr", "Integer Integer 0 Empty")]
    [InlineData("Set w(1) = k: ThroughAVariantParameter w(1), col", "Thing Thing 0 Empty")]
    [InlineData("Set w(1) = k: ThroughAVariantParameter w(1), New Collection", "0 Empty")]
    [InlineData("Set w(1) = k: ThroughAVariantParameter w(1), arr", "Integer Integer 0 Empty")]
    public async Task A_Variant_parameter(string statement, string expected)
    {
        await Run(statement);
        AssertDebugLog([expected]);
    }

    // The caller's variable counts behind a ParamArray's element as well, and what is no variable is a Variant of the call's own.
    [Theory]
    [InlineData("ThroughAParamArray arr, n", "Long 13 Long")]
    [InlineData("ThroughAParamArray arr, t.N", "Long 13 Long")]
    [InlineData("Set o = k: ThroughAParamArray arr, o", "Thing 13 Thing")]
    [InlineData("Set ka(1) = k: ThroughAParamArray arr, ka(1)", "Thing 13 Thing")]
    [InlineData("ThroughAParamArray arr, v", "Integer Integer 0 Empty")]
    [InlineData("ThroughAParamArray arr, t.V", "Integer Integer 0 Empty")]
    [InlineData("ThroughAParamArray arr, w(1)", "Integer Integer 0 Empty")]
    [InlineData("ThroughAParamArray arr, 5", "Integer Integer 0 Empty")]
    [InlineData("ThroughAParamArray arr, (n)", "Integer Integer 0 Empty")]
    [InlineData("ThroughAParamArray arr, New Thing", "Integer Integer 0 Empty")]
    [InlineData("ThroughTwo arr, n", "Long 13 Long")]
    [InlineData("ThroughTwo arr, t.N", "Long 13 Long")]
    [InlineData("Set o = k: ThroughTwo arr, o", "Thing 13 Thing")]
    [InlineData("ThroughTwo arr, v", "Integer Integer 0 Empty")]
    [InlineData("ThroughTwo arr, 5", "Integer Integer 0 Empty")]
    [InlineData("v = OwnVariant(arr)", "Integer Integer 0 Empty")]
    [InlineData("v = OwnVariant(col)", "Thing Thing 0 Empty")]
    [InlineData("v = OwnProperty(arr)", "Integer Integer 0 Empty")]
    [InlineData("v = OwnLong(arr)", "Long 13 Long")]
    [InlineData("Set o = OwnObject(arr)", "Nothing 13 Nothing")]
    [InlineData("ThroughAVariantParameter 5, arr", "Integer Integer 0 Empty")]
    [InlineData("ThroughAVariantParameter (n), arr", "Integer Integer 0 Empty")]
    [InlineData("ThroughAVariantParameter n + 1, col", "Thing Thing 0 Empty")]
    [InlineData("ThroughAVariantParameter Nothing, col", "Thing Thing 0 Empty")]
    [InlineData("ThroughAVariantParameter New Thing, arr", "Integer Integer 0 Empty")]
    [InlineData("ThroughAVariantParameter Pair(), arr", "pair Integer Integer 0 Empty")]
    [InlineData("ThroughAVariantParameter k.N, arr", "Integer Integer 0 Empty")]
    public async Task What_a_Variant_parameter_stands_for(string statement, string expected)
    {
        await Run(statement);
        AssertDebugLog([expected]);
    }

    // The array has a declaration of its own, and the parameter that stands for it hasn't: an error that can be caught, not one before the run.
    [Theory]
    [InlineData("Dim la(2) As Long: ObjectOver la")]
    [InlineData("ObjectOver ka")]
    [InlineData("ObjectOver arr")]
    [InlineData("Dim la(2) As Long: ThingOver la")]
    [InlineData("ThingOver ka")]
    [InlineData("ThingOver arr")]
    public async Task An_object_variable_over_an_array_behind_a_Variant_parameter_is_424(string statement)
    {
        await Run(statement);
        AssertDebugLog(["Nothing 424 92"]);
    }

    [Fact]
    public async Task A_member_with_a_bang_is_no_loop_variable()
    {
        var run = () => Run("With t: For Each .V!k In arr: Debug.Print 1: Next: End With");
        (await run.Should().ThrowAsync<VBCompileErrorException>()).WithMessage("*Variable required - can't assign to this expression*");
    }

    // The array is walked itself, and is locked, with whichever names it's reached.
    [Theory]
    [InlineData("Module2.nums")]
    [InlineData("Project1.nums")]
    [InlineData("Project1.Module2.nums")]
    [InlineData("Project1.Module2.r.W")]
    public async Task An_array_named_through_its_module(string array)
    {
        await Run($"ReDim Module2.nums(2): For Each v In {array}: Say v: {array}(1) = 9: Next: For Each v In Project1.Module2.nums: Erase Project1.nums: Exit For: Next: Say Err.Number", $"CStr({array}(1))");
        AssertDebugLog([array.EndsWith('W') ? " 9   10" : "0 9 0 10", "9"]);
    }

    [Theory]
    [InlineData("For Each n In arr: Next", Unfit)]
    [InlineData("For Each n In col: Next", Unfit)]
    [InlineData("For Each t.N In arr: Next", Unfit)]
    [InlineData("For Each t.N In col: Next", Unfit)]
    [InlineData("For Each t.S In arr: Next", Unfit)]
    [InlineData("For Each t.I In arr: Next", Unfit)]
    [InlineData("For Each u(1) In arr: Next", Unfit)]
    [InlineData("For Each u(1).N In arr: Next", Unfit)]
    [InlineData("For Each longs(1) In arr: Next", Unfit)]
    [InlineData("For Each Module2.g In arr: Next", Unfit)]
    [InlineData("For Each Module2.gw In arr: Next", Unfit)]
    [InlineData("For Each Module2.r In arr: Next", Unfit)]
    [InlineData("For Each w In arr: Next", Unfit)]
    [InlineData("For Each t In arr: Next", Unfit)]
    [InlineData("For Each n% In arr: Next", "Type-declaration character does not match declared data type")]
    [InlineData("For Each v% In arr: Next", "Type-declaration character does not match declared data type")]
    [InlineData("For Each t.V% In arr: Next", "Type-declaration character does not match declared data type")]
    [InlineData("For Each unknown% In arr: Next", Unfit)]
    [InlineData("For Each t.W In arr: Next", Required)]
    [InlineData("For Each t.V(1) In arr: Next", Required)]
    [InlineData("For Each v.V In arr: Next", Required)]
    [InlineData("For Each k.N In arr: Next", Required)]
    [InlineData("For Each Module2.Five In arr: Next", Required)]
    [InlineData("For Each Module2.Fn In arr: Next", Required)]
    [InlineData("For Each t.Zz In arr: Next", "Method or data member not found")]
    [InlineData("For Each o In longs: Next", "For Each control variable on arrays must be Variant")]
    [InlineData("For Each t.O In things: Next", "For Each control variable on arrays must be Variant")]
    [InlineData("For Each ka(1) In things: Next", "For Each control variable on arrays must be Variant")]
    [InlineData("For Each oa(1) In dyn: Next", "For Each control variable on arrays must be Variant")]
    [InlineData("For Each t.V In arr: Next V", "Invalid Next control variable reference")]
    [InlineData("For Each t.V In arr: Next j", "Invalid Next control variable reference")]
    [InlineData("For Each t.V In arr: Next t.I.V", "Invalid Next control variable reference")]
    [InlineData("For Each v In arr: Next t.V", "Invalid Next control variable reference")]
    [InlineData("For Each v In arr: Next Module2.gv", "Invalid Next control variable reference")]
    [InlineData("For Each t.V In arr: For Each t.V In arr: Next: Exit For: Next", "For control variable already in use")]
    [InlineData("For Each t.V In arr: For Each tt.V In arr: Next: Exit For: Next", "For control variable already in use")]
    [InlineData("For Each t.V In arr: For t.V = 1 To 2: Next: Exit For: Next", "For control variable already in use")]
    [InlineData("For t.V = 1 To 2: For Each t.V In arr: Next: Exit For: Next", "For control variable already in use")]
    [InlineData("For Each w(1) In arr: For Each w(2) In arr: Next: Exit For: Next", "For control variable already in use")]
    public async Task What_doesnt_compile(string statement, string message)
    {
        var run = () => Run("On Error GoTo 0: " + statement);
        await run.Should().ThrowAsync<VBCompileErrorException>().WithMessage($"*{message}*");
    }

    private const string Unfit = "For Each control variable must be Variant or Object";
    private const string Required = "Variable required - can't assign to this expression";

    private Task Run(string statement, string? left = null) => RunModulesAndClasses(
        Declarations + $"Sub Test()\n{Locals}\n{Values}\nOn Error Resume Next\n{statement}\nDebug.Print Mid$(said, 2)\n{(left is null ? "" : "Debug.Print " + left)}\nEnd Sub\nTest", [("Module2", Other)], [("Thing", Class)]);

    private const string Declarations = """
        Private own As Variant, said As String
        Private Sub Say(ByVal x As Variant)
            said = said & " " & x
        End Sub
        Private Function Ix(ByVal n As Long) As Long
            Say "i" & n
            Ix = n
        End Function
        Private Function Pair() As Variant
            Say "pair"
            Pair = Array(7, 8)
        End Function
        Private Sub ThroughAVariantParameter(p As Variant, c As Variant)
            On Error Resume Next
            For Each p In c
                Say TypeName(p)
            Next
            Say Err.Number
            Say TypeName(p)
        End Sub
        Private Sub ThroughTwo(c As Variant, ParamArray p() As Variant)
            ThroughAParamArray c, p(0)
        End Sub
        Private Function OwnVariant(c As Variant) As Variant
            ThroughAVariantParameter OwnVariant, c
        End Function
        Private Property Get OwnProperty(c As Variant)
            ThroughAVariantParameter OwnProperty, c
        End Property
        Private Function OwnLong(c As Variant) As Long
            ThroughAVariantParameter OwnLong, c
        End Function
        Private Function OwnObject(c As Variant) As Object
            ThroughAVariantParameter OwnObject, c
        End Function
        Private Sub ObjectOver(c As Variant)
            On Error Resume Next
            Dim each1 As Object, s As String
            For Each each1 In c
                s = s & TypeName(each1) & " " & Err.Number & " ": Err.Clear
            Next
            Say s & Err.Number
        End Sub
        Private Sub ThingOver(c As Variant)
            On Error Resume Next
            Dim each1 As Thing, s As String
            For Each each1 In c
                s = s & TypeName(each1) & " " & Err.Number & " ": Err.Clear
            Next
            Say s & Err.Number
        End Sub
        Private Sub ThroughAParamArray(c As Variant, ParamArray p() As Variant)
            ThroughAVariantParameter p(0), c
        End Sub
        Private Sub ThroughAParameter(p As Object, c As Variant)
            On Error Resume Next
            For Each p In c
                Say TypeName(p)
            Next
            Say Err.Number
            Say TypeName(p)
        End Sub

        """;

    private const string Locals = "Dim n As Long, j As Long, i As Long, t As T1, tt As T1, u(3) As T1, k As New Thing, v As Variant, w(3) As Variant, arr As Variant, longs(1) As Long, o As Object, "
        + "oa(2) As Object, kk As Thing, ka(2) As Thing, things(1) As Thing, col As New Collection, mixed As New Collection, Nob As Object, five As Variant, dyn() As Variant";

    private const string Values = "arr = Array(7, 8): five = 5: k.N = 1: col.Add k: col.Add New Thing: col(2).N = 2: mixed.Add 5: mixed.Add k";

    private const string Class = "Public N As Long";

    private const string Other = """
        Public Type T2
            V As Variant
        End Type
        Public Type T1
            N As Long
            S As String
            I As T2
            V As Variant
            W(3) As Variant
            O As Object
            C As Thing
        End Type
        Public g As Long, r As T1, gu(3) As T1, gv As Variant, gw(3) As Variant, go As Object, goa(2) As Object, gc As Thing, nums() As Long
        Public Const Five As Long = 5
        Public Function Fn(Optional ByVal i As Long) As Long
        End Function
        """;
}
