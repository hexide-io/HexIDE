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

    [Fact]
    public async Task Alias_array_field_keeps_its_explicit_refusal()
    {
        // #6817 leaves the unmeasured array case under HexIDE's #4925 refusal.
        var run = () => Run("""
            Private Type Palette
                Shades(1) As OLE_COLOR
            End Type
            Dim p As Palette
            """);
        await run.Should().ThrowAsync<NotImplementedException>()
            .WithMessage("Array field 'Shades' has an unsupported element type (#4925)");
    }
}
