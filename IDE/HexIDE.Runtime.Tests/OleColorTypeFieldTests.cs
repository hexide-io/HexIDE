using System.IO;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

// VB6 SP6, native and p-code: https://github.com/hexide-io/HexIDE/issues/6817 (oracle PR #6822).
public class OleColorTypeFieldTests : BaseVBTestFixture
{
    private const string Pair = """
        Private Type Pair
            A As OLE_COLOR
            B As Long
        End Type
        """;

    [Theory]
    [InlineData("OLE_COLOR")]
    [InlineData("stdole.OLE_COLOR")]
    [InlineData("Long")] // The control already runs on main.
    public async Task Local_Swatch_reads_back_red(string fieldType)
    {
        await Run($"""
            Private Type Swatch
                Label As String
                Shade As {fieldType}
            End Type
            Private Sub Paint()
                Dim s As Swatch
                s.Shade = vbRed
                Debug.Print s.Shade
            End Sub
            Paint
            """);
        AssertDebugLog([new Vb6Value(255L)]);
    }

    [Fact]
    public async Task Module_level_Swatch_reads_back_blue()
    {
        await Run("""
            Private Type Swatch
                Label As String
                Shade As OLE_COLOR
            End Type
            Private mS As Swatch
            mS.Shade = vbBlue
            Debug.Print mS.Shade
            """);
        AssertDebugLog([new Vb6Value(16711680L)]);
    }

    [Fact]
    public async Task Ole_color_field_has_Long_type()
    {
        await Run("""
            Private Type Swatch
                Label As String
                Shade As OLE_COLOR
            End Type
            Private Sub Paint()
                Dim s As Swatch
                Debug.Print VarType(s.Shade)
                Debug.Print TypeName(s.Shade)
            End Sub
            Paint
            """);
        AssertDebugLog([new Vb6Value(3L), "Long"]);
    }

    [Theory]
    [InlineData("&H80000005", -2147483643L)]
    [InlineData("-1", -1L)]
    public async Task Ole_color_field_stores_a_signed_Long(string value, long expected)
    {
        await Run($"""
            {Pair}
            Dim p As Pair
            p.A = {value}
            Debug.Print p.A
            """);
        AssertDebugLog([new Vb6Value(expected)]);
    }

    [Theory]
    [InlineData("4294967295#", 6L)]
    [InlineData("\"abc\"", 13L)]
    public async Task Ole_color_field_uses_Long_store_errors(string value, long error)
    {
        await Run($"""
            {Pair}
            Dim p As Pair
            On Error Resume Next
            p.A = {value}
            Debug.Print Err.Number
            """);
        AssertDebugLog([new Vb6Value(error)]);
    }

    [Fact]
    public async Task Ole_handle_field_reads_back_as_Long()
    {
        await Run("""
            Private Type Handles
                Hd As OLE_HANDLE
            End Type
            Dim h1 As Handles
            h1.Hd = 7
            Debug.Print h1.Hd
            Debug.Print VarType(h1.Hd)
            """);
        AssertDebugLog([new Vb6Value(7L), new Vb6Value(3L)]);
    }

    [Fact]
    public async Task Public_Type_from_another_standard_module_accepts_a_store()
    {
        await RunModules("""
            Public gT As Swatch
            gT.Shade = 99
            Debug.Print gT.Shade
            """, ("Colours", """
            Public Type Swatch
                Label As String
                Shade As OLE_COLOR
            End Type
            """));
        AssertDebugLog([new Vb6Value(99L)]);
    }

    [Fact]
    public async Task Pair_length_is_eight()
    {
        await Run($"""
            {Pair}
            Dim p As Pair
            Debug.Print CLng(Len(p))
            """);
        AssertDebugLog([new Vb6Value(8L)]);
    }

    [Fact]
    public async Task Plain_Ole_color_variable_keeps_Long_type()
    {
        await Run("""
            Dim c As OLE_COLOR
            c = vbGreen
            Debug.Print VarType(c)
            """);
        AssertDebugLog([new Vb6Value(3L)]);
    }

    // vb6.exe SP6 native and p-code: hexide-io/HexIDE#4925, 2026-12-14, section 5.
    // #6817 leaves the unmeasured array case under HexIDE's #4925 refusal.
    [Theory]
    [InlineData("OLE_COLOR", "Long", "2.5", "2", "7", 12)]
    [InlineData("stdole.OLE_COLOR", "Long", "2.5", "2", "7", 12)]
    [InlineData("OLE_HANDLE", "Long", "2.5", "2", "7", 12)]
    [InlineData("OLE_XPOS_CONTAINER", "Single", "2.5", "2.5", "7", 12)]
    [InlineData("OLE_OPTEXCLUSIVE", "Boolean", "2.5", "True", "True", 6)]
    [InlineData("FONTNAME", "String", "\"xy\"", "xy", "7", 12)]
    [InlineData("FONTSIZE", "Currency", "2.5", "2.5", "7", 24)]
    public async Task Aliases_coerce_scalar_and_array_fields_and_keep_measured_lengths(
        string alias, string typeName, string input, string first, string second, int lenB)
    {
        await Run($"""
            Private Type T
                a(1) As {alias}
                s As {alias}
            End Type
            Private Type DynamicT
                a() As {alias}
            End Type
            Dim u As T, d As DynamicT
            u.a(0) = {input}
            u.a(1) = "7"
            u.s = {input}
            Debug.Print TypeName(u.a(0)), CStr(u.a(0)), CStr(u.a(1)), CStr(u.s)
            u.s = "7"
            Debug.Print TypeName(u.s), CStr(u.s), CLng(Len(u)), CLng(LenB(u))
            ReDim d.a(1)
            d.a(0) = {input}
            d.a(1) = "7"
            Debug.Print TypeName(d.a(0)), CStr(d.a(0)), CStr(d.a(1))
            """);
        AssertDebugLog([typeName, first, second, first, typeName, second,
            new Vb6Value(12L), new Vb6Value((long)lenB), typeName, first, second]);
    }

    [Theory]
    [InlineData("s As OLE_COLOR")]
    [InlineData("a(1) As OLE_COLOR")]
    [InlineData("a() As OLE_COLOR")]
    [InlineData("s As FONTNAME")]
    public async Task Put_of_a_Type_with_an_alias_field_reports_the_object_reference_error(string field)
    {
        var dir = Directory.CreateTempSubdirectory("hexide-alias-record-");
        var path = Path.Combine(dir.FullName, "alias.dat");
        var vb = new BasicInterpreter(new MockStdLib(debug), context, rootEnv, $"""
            Private Type T
                {field}
            End Type
            Dim u As T
            Open "{path}" For Binary As #1
            Put #1, 1, u
            Close #1
            """);
        try
        {
            var run = () => vb.Execute();
            (await run.Should().ThrowAsync<VBCompileErrorException>()).Which.Message.Should().EndWith(VbRecordFormat.ObjectRefused);
        }
        finally
        {
            vb.BuiltIns.Files.CloseAll();
            dir.Delete(true);
        }
    }
}
