using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// An optional parameter declared As Object, As Form, As Control or As Collection, or as a class or form of the project's, with the
/// caller leaving it out, is Nothing and not missing (#8198). Every row was run on VB6 SP6, native and p-code agreeing, on 2026-12-23.
/// </summary>
public class OmittedObjectArgumentTests : BaseVBTestFixture
{
    private static readonly (string Use, string Expected)[] Uses =
    [
        ("r = TypeName(p)", "0 Nothing"), ("r = VarType(p)", "0 9"), ("r = IsMissing(p)", "0 False"), ("r = p Is Nothing", "0 True"),
        ("Set q = p: r = q Is Nothing", "0 True"), ("Set v = p: r = TypeName(v)", "0 Nothing"), ("v = p: r = TypeName(v)", "91 Empty"),
        ("r = p.Name", "91 "), ("r = IsObject(p)", "0 True"), ("r = IsEmpty(p)", "0 False"), ("r = Take(p)", "0 Nothing"),
        ("r = TakeV(p)", "0 Nothing False"), ("Set p = Nothing: r = TypeName(p)", "0 Nothing"),
    ];

    public static TheoryData<string, string, string> EveryUse()
    {
        var rows = new TheoryData<string, string, string>();
        foreach (var type in new[] { "Object", "Thing", "Form", "Control", "Collection" })
            foreach (var (use, expected) in Uses)
                if (type != "Collection" || use != "r = p.Name")   // VB6's compile error: a Collection has no Name
                    rows.Add(type, use, expected);
        return rows;
    }

    [Theory]
    [MemberData(nameof(EveryUse))]
    public async Task An_omitted_object_argument_is_Nothing(string type, string use, string expected)
    {
        await Omitting($"Optional p As {type}", use);
        AssertDebugLog([new Vb6Value(expected)]);
    }

    [Theory]
    [InlineData("Optional ByVal p As Object")]
    [InlineData("Optional ByVal p As Thing")]
    [InlineData("Optional p As Project1.Thing")]
    [InlineData("Optional p As MainForm")]           // a form of the project's
    [InlineData("Optional p As Project1.MainForm")]
    [InlineData("Optional ByVal p As Form")]
    [InlineData("Optional p As VB.Form")]
    [InlineData("Optional p As VB.Control")]
    [InlineData("Optional ByVal p As VB.Control")]
    [InlineData("Optional p As VBA.Collection")]
    [InlineData("Optional ByVal p As VBA.Collection")]
    [InlineData("Optional p As TextBox")]            // a library's, measured 2026-12-24
    [InlineData("Optional p As StdFont")]
    public async Task However_the_type_is_written(string parameter)
    {
        await Omitting(parameter, "Set q = p: r = q Is Nothing");
        AssertDebugLog([new Vb6Value("0 True")]);
    }

    // Each way of leaving it out, of a procedure, a class's members, and one called late bound or by its name.
    [Theory]
    [InlineData("Show")]
    [InlineData("Call Show")]
    [InlineData("Show 1")]
    [InlineData("Show 1, , 3")]
    [InlineData("Show c:=3")]
    [InlineData("t.Method")]
    [InlineData("t.Method 1, , 3")]
    [InlineData("late.Method")]
    [InlineData("late.Method c:=3")]
    [InlineData("CallByName t, \"Method\", VbMethod")]
    [InlineData("n = t.Reader")]
    [InlineData("n = t.Reader(1)")]
    [InlineData("n = late.Reader(1)")]
    [InlineData("n = CallByName(t, \"Reader\", VbGet, 1)")]
    [InlineData("n = Answer(1)")]
    [InlineData("Show 1, t: Debug.Print \"given\": Show", "Thing", "given", "Nothing")]
    public async Task However_it_is_called(string call, params string[] expected)
    {
        await RunClasses($"""
            Sub Show(Optional a As Long, Optional p As Object, Optional c As Long)
                Debug.Print TypeName(p)
            End Sub
            Function Answer(a As Long, Optional p As Thing) As Long
                Debug.Print TypeName(p)
            End Function
            Sub Probe()
                Dim t As New Thing, late As Object, n As Variant
                Set late = New Thing
                {call}
            End Sub
            Probe

            """, ("Thing", """
            Public Name As String
            Public Sub Method(Optional a As Long, Optional p As Object, Optional c As Long)
                Debug.Print TypeName(p)
            End Sub
            Public Property Get Reader(Optional a As Long, Optional p As Thing) As Long
                Debug.Print TypeName(p)
            End Property

            """));
        debug.Select(line => line.Value).Should().Equal(expected.Length == 0 ? ["Nothing"] : expected);
    }

    // The two lines that stopped a program: keeping the parent it wasn't given, and handing it on.
    [Fact]
    public async Task A_parent_that_was_not_given_can_be_kept_and_handed_on()
    {
        await RunClasses("""
            Sub Open2(Optional Parent As Object)
                Debug.Print Parent Is Nothing
            End Sub
            Sub Probe()
                Dim t As New Thing
                t.Init
                Debug.Print t.HasParent
                t.Init t
                Debug.Print t.HasParent
                t.Init
                Debug.Print t.HasParent
            End Sub
            Probe

            """, ("Thing", """
            Private mParent As Object
            Public Sub Init(Optional ByVal Parent As Object)
                Set mParent = Parent
                Open2 Parent
            End Sub
            Public Property Get HasParent() As Boolean
                HasParent = Not mParent Is Nothing
            End Property

            """));
        AssertDebugLog([.. new[] { true, false, false, true, true, false }.Select(line => new Vb6Value(line))]);
    }

    // What isn't an object type keeps what it had: a Variant is missing, and a scalar or an Enum is its zero.
    [Theory]
    [InlineData("Optional p", "0 Error True")]
    [InlineData("Optional p As Variant", "0 Error True")]
    [InlineData("Optional p As Long", "0 Long False")]
    [InlineData("Optional p As Colours", "0 Long False")]
    [InlineData("Optional p As Project1.Colours", "0 Long False")]
    public async Task Other_types_are_unchanged(string parameter, string expected)
    {
        await Omitting(parameter, "r = TypeName(p) & \" \" & IsMissing(p)");
        AssertDebugLog([new Vb6Value(expected)]);
    }

    // A library's Enum or alias left out beside an object: its zero, or its default, and Nothing (#7994, measured 2026-12-24).
    [Theory]
    [InlineData("OLE_COLOR")]
    [InlineData("stdole.OLE_COLOR")]
    [InlineData("OLE_HANDLE")]
    [InlineData("OLE_TRISTATE")]
    [InlineData("VbMsgBoxResult")]
    [InlineData("VbCompareMethod")]
    public async Task A_library_scalar_left_out_beside_an_object(string scalar)
    {
        foreach (var type in new[] { "Form", "Control", "Collection", "Object", "Thing", "MainForm" })
            await Interpret($"""
                Sub A(Optional c As {scalar}, Optional f As {type})
                    Debug.Print TypeName(c) & " " & IsMissing(c) & " " & c & "; " & TypeName(f) & " " & IsMissing(f) & " " & (f Is Nothing)
                End Sub
                Sub B(Optional ByVal f As {type}, Optional ByVal c As {scalar} = 3)
                    Debug.Print TypeName(c) & " " & IsMissing(c) & " " & c & "; " & TypeName(f) & " " & IsMissing(f) & " " & (f Is Nothing)
                End Sub
                A
                B

                """, false, "MainForm", ("Thing", "Public Name As String")).Execute();
        debug.Select(line => line.Value).Should().Equal(Enumerable.Repeat(
            new object[] { "Long False 0; Nothing False True", "Long False 3; Nothing False True" }, 6).SelectMany(lines => lines));
    }

    // The project's own class or form comes before a library's Enum of the same name, unless the library is named too. That's so
    // whether or not the project references a library HexIDE can't read. An Enum is no object.
    [Theory]
    [InlineData("VbMsgBoxResult", true)]             // a class of the project's
    [InlineData("Project1.VbMsgBoxResult", true)]
    [InlineData("VBA.VbMsgBoxResult", false)]
    [InlineData("VbCompareMethod", true)]            // a form of the project's
    [InlineData("Project1.VbCompareMethod", true)]
    [InlineData("VBA.VbCompareMethod", false)]
    [InlineData("VbDayOfWeek", false)]
    [InlineData("OLE_COLOR", false)]
    [InlineData("stdole.OLE_COLOR", false)]
    [InlineData("Colours", false)]
    [InlineData("Project1.Colours", false)]
    public async Task A_name_the_project_shares_with_a_library(string type, bool isObject)
    {
        foreach (var otherLibrary in new[] { false, true })
            await Interpret($"""
                Enum Colours
                    Red = 1
                End Enum
                Sub P1(Optional p As {type})
                    Debug.Print IsObject(p)
                End Sub
                Function F1() As {type}
                End Function
                P1
                Debug.Print IsObject(F1())

                """, otherLibrary, "VbCompareMethod", ("VbMsgBoxResult", "Public Name As String")).Execute();
        AssertDebugLog([new Vb6Value(isObject), new Vb6Value(isObject), new Vb6Value(isObject), new Vb6Value(isObject)]);
    }

    private Task Omitting(string parameter, string use) => Interpret($"""
        Enum Colours
            Red = 1
        End Enum
        Function Take(ByVal a As Object) As String
            Take = TypeName(a)
        End Function
        Function TakeV(a As Variant) As String
            TakeV = TypeName(a) & " " & IsMissing(a)
        End Function
        Sub P1({parameter})
            Dim r As Variant, q As Object, v As Variant
            On Error Resume Next
            {use}
            Debug.Print Err.Number & " " & r
        End Sub
        P1

        """, false, "MainForm", ("Thing", "Public Name As String")).Execute();

    private BasicInterpreter Interpret(string code, bool otherLibrary, string form, (string Name, string Code) classModule) =>
        new(new MockStdLib(debug, written, dialogs, SettingsStore), context, rootEnv, code,
            classModules: [(classModule.Name, classModule.Code + Environment.NewLine)])
        {
            ReferencesOtherLibraries = otherLibrary,
            ProjectFormNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { form },
        };
}
