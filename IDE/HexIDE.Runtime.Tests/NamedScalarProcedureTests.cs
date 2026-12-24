using System.Globalization;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

// https://github.com/hexide-io/HexIDE/issues/7994, 2026-12-23, VB6 SP6 native and p-code.
public class NamedScalarProcedureTests : BaseVBTestFixture
{
    public static TheoryData<string, string, string, object?> ScalarCases
    {
        get
        {
            var cases = new TheoryData<string, string, string, object?>();
            Add("Long", 0L, 3L,
                "VbCompareMethod", "VbMsgBoxResult", "VbDayOfWeek", "OLE_COLOR", "OLE_HANDLE", "OLE_TRISTATE",
                "OLE_XPOS_PIXELS", "OLE_YPOS_PIXELS", "OLE_XSIZE_PIXELS", "OLE_XPOS_HIMETRIC", "OLE_XSIZE_HIMETRIC");
            Add("Single", 0f, 2.6f, "OLE_XPOS_CONTAINER", "OLE_YPOS_CONTAINER", "OLE_XSIZE_CONTAINER", "OLE_YSIZE_CONTAINER");
            Add("Boolean", false, true, "OLE_OPTEXCLUSIVE", "OLE_CANCELBOOL", "OLE_ENABLEDEFAULTBOOL",
                "FONTBOLD", "FONTITALIC", "FONTUNDERSCORE", "FONTSTRIKETHROUGH");
            Add("Currency", 0m, 2.6m, "FONTSIZE");
            Add("String", "", "2.6", "FONTNAME");
            return cases;

            void Add(string type, object zero, object fraction, params string[] names)
            {
                foreach (var name in names)
                {
                    cases.Add(name, "", type, zero);
                    cases.Add(name, "2.6", type, fraction);
                    cases.Add(name, "\"abc\"", type, type == "String" ? "abc" : null);
                }
            }
        }
    }

    [Theory]
    [MemberData(nameof(ScalarCases))]
    public async Task ByVal_parameter_uses_the_named_type(string name, string argument, string type, object? expected)
    {
        using var locale = VbLocale.Use(CultureInfo.GetCultureInfo("en-GB"));
        var optional = argument.Length == 0 ? "Optional " : "";
        var call = argument.Length == 0 ? "P" : $"P {argument}";
        await Run($"""
            Sub P({optional}ByVal c As {name})
                Debug.Print TypeName(c)
                Debug.Print IsMissing(c)
                Debug.Print c
            End Sub

            On Error Resume Next
            {call}
            Debug.Print Err.Number
            """);

        if (expected is null)
            AssertDebugLog([new Vb6Value(13L)]);
        else
            AssertDebugLog([type, false, ScalarValue(expected), new Vb6Value(0L)]);
    }

    [Theory]
    [MemberData(nameof(ScalarCases))]
    public async Task Function_result_uses_the_named_type(string name, string expression, string type, object? expected)
    {
        using var locale = VbLocale.Use(CultureInfo.GetCultureInfo("en-GB"));
        var assignment = expression.Length == 0 ? "" : $"R = {expression}";
        await Run($"""
            Function R() As {name}
                {assignment}
            End Function

            Dim result
            On Error Resume Next
            result = R()
            Debug.Print Err.Number
            If Err.Number = 0 Then
                Debug.Print TypeName(result)
                Debug.Print result
            End If
            """);

        if (expected is null)
            AssertDebugLog([new Vb6Value(13L)]);
        else
            AssertDebugLog([new Vb6Value(0L), type, ScalarValue(expected)]);
    }

    private static Vb6Value ScalarValue(object value) => value switch
    {
        long n => new Vb6Value(n),
        float n => new Vb6Value(n),
        decimal n => Vb6Value.NewCurrency(n),
        bool b => new Vb6Value(b),
        string s => new Vb6Value(s),
        _ => throw new ArgumentException("Expected a measured scalar value", nameof(value)),
    };

    [Theory]
    [InlineData("Optional c As VbCompareMethod", 0L)]
    [InlineData("Optional ByVal c As VbCompareMethod = vbTextCompare", 1L)]
    public async Task Optional_enum_parameter_uses_its_default(string declaration, long expected)
    {
        await Run($"""
            Sub P({declaration})
                Debug.Print TypeName(c)
                Debug.Print IsMissing(c)
                Debug.Print c
            End Sub
            P
            """);

        AssertDebugLog(["Long", false, new Vb6Value(expected)]);
    }

    [Fact]
    public async Task ByRef_enum_parameter_updates_the_callers_enum()
    {
        await Run("""
            Sub P(c As VbCompareMethod)
                c = 2.6
            End Sub
            Dim c As VbCompareMethod
            P c
            Debug.Print TypeName(c)
            Debug.Print c
            """);

        AssertDebugLog(["Long", new Vb6Value(3L)]);
    }

    [Fact]
    public async Task Project_enum_takes_precedence()
    {
        await Run("""
            Public Enum VbDayOfWeek
                Mine = 42
            End Enum
            Sub P(ByVal c As VbDayOfWeek)
                Debug.Print TypeName(c)
                Debug.Print c
            End Sub
            P VbDayOfWeek.Mine
            """);

        AssertDebugLog(["Long", new Vb6Value(42L)]);
    }

    [Fact]
    public async Task StdFont_parameter_takes_an_object_and_Nothing()
    {
        await Run("""
            Dim supplied As StdFont
            Set supplied = New StdFont
            Sub P(ByVal f As StdFont)
                Debug.Print (f Is supplied)
                Debug.Print (f Is Nothing)
            End Sub
            P supplied
            P Nothing
            """);

        AssertDebugLog([true, false, false, true]);
    }

    [Fact]
    public async Task Property_Get_converts_its_OLE_COLOR_result()
    {
        await RunClasses("""
            Dim obj As K
            Set obj = New K
            Debug.Print TypeName(obj.C)
            Debug.Print obj.C
            """, ("K", """
            Public Property Get C() As OLE_COLOR
                C = 2.6
            End Property
            """));

        AssertDebugLog(["Long", new Vb6Value(3L)]);
    }

    [Fact]
    public async Task A_library_enum_result_multiplies_as_a_Long()
    {
        await Run("""
            Function Q() As VbMsgBoxResult
                Q = 5
            End Function
            Debug.Print TypeName(Q() * 7000)
            Debug.Print Q() * 7000
            """);

        AssertDebugLog(["Long", new Vb6Value(35000L)]);
    }

    [Theory]
    [InlineData("OLE_COLOR", "OLE_COLOR", true)]
    [InlineData("stdole.OLE_HANDLE", "OLE_HANDLE", true)]
    [InlineData("OLE_XPOS_PIXELS", "OLE_XPOS_PIXELS", false)]
    [InlineData("OLE_TRISTATE", "OLE_TRISTATE", false)]
    public async Task A_parameter_without_stdole_follows_Dim(string name, string typeName, bool refused)
    {
        var interpreter = WithoutStdole($"""
            Sub P(Optional ByVal c As {name})
                Debug.Print TypeName(c)
                Debug.Print IsMissing(c)
                Debug.Print c
            End Sub
            P
            """);

        var run = interpreter.Execute;
        if (refused)
            await run.Should().ThrowAsync<VBCompileErrorException>()
                .WithMessage("*User-defined type not defined: " + typeName);
        else
        {
            await run();
            AssertDebugLog(["Long", false, new Vb6Value(0L)]);
        }
    }

    [Theory]
    [InlineData("OLE_COLOR", "OLE_COLOR", true)]
    [InlineData("stdole.OLE_HANDLE", "OLE_HANDLE", true)]
    [InlineData("OLE_XPOS_PIXELS", "OLE_XPOS_PIXELS", false)]
    [InlineData("OLE_TRISTATE", "OLE_TRISTATE", false)]
    public async Task A_result_without_stdole_follows_Dim(string name, string typeName, bool refused)
    {
        var interpreter = WithoutStdole($"""
            Function R() As {name}
                R = 2.6
            End Function
            Debug.Print TypeName(R())
            Debug.Print R()
            """);

        var run = interpreter.Execute;
        if (refused)
            await run.Should().ThrowAsync<VBCompileErrorException>()
                .WithMessage("*User-defined type not defined: " + typeName);
        else
        {
            await run();
            AssertDebugLog(["Long", new Vb6Value(3L)]);
        }
    }

    // An object's name is refused there too, as a Dim of it is.
    [Theory]
    [InlineData("Sub P(ByVal f As StdFont)\nEnd Sub\nP Nothing", "StdFont")]
    [InlineData("Function F() As StdFont\nEnd Function\nDebug.Print F() Is Nothing", "StdFont")]
    [InlineData("Function F() As stdole.StdPicture\nEnd Function\nDebug.Print F() Is Nothing", "StdPicture")]
    [InlineData("Dim f As StdFont", "StdFont")]
    public async Task An_object_of_stdoles_without_it_follows_Dim(string code, string typeName)
    {
        var run = WithoutStdole(code).Execute;
        await run.Should().ThrowAsync<VBCompileErrorException>()
            .WithMessage("*User-defined type not defined: " + typeName);
    }

    // Another module's Private Type of the name can't be seen, so it's still the library's.
    [Theory]
    [InlineData("OLE_COLOR")]
    [InlineData("VbCompareMethod")]
    [InlineData("VbMsgBoxResult")]
    public async Task Another_modules_private_Type_does_not_hide_the_librarys(string name)
    {
        await RunModules($"""
            Function R() As {name}
                R = 2.6
            End Function
            Sub P(ByVal c As {name})
                Debug.Print TypeName(c) & c
            End Sub
            Debug.Print TypeName(R()) & R()
            P 2.6
            """, ("Module2", $"Private Type {name}\n    X As Long\nEnd Type\n"));
        AssertDebugLog(["Long3", "Long3"]);
    }

    private BasicInterpreter WithoutStdole(string code) =>
        new(new MockStdLib(debug, written, dialogs, SettingsStore), context, rootEnv, code) { ReferencesStdole = false };
}
