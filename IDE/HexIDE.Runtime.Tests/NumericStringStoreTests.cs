using System.Globalization;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

// Measured in #7985 on VB6 SP6, with native and p-code agreeing.
public class NumericStringStoreTests : BaseVBTestFixture
{
    private const string LargeCurrency = "123456789012345.6789";
    private const string HexInteger = "&HFFFF";

    [Theory]
    [InlineData("0.12345", "0.1234")]
    [InlineData("0.00005", "0")]
    [InlineData("0.00015", "0.0002")]
    [InlineData(LargeCurrency, LargeCurrency)]
    [InlineData("922337203685477.5807", "922337203685477.5807")]
    [InlineData("-922337203685477.5808", "-922337203685477.5808")]
    [InlineData(HexInteger, "65535")]
    [InlineData("1,234.5", "1234.5")]
    [InlineData(" 12.5 ", "12.5")]
    public async Task String_stored_in_Currency(string input, string expected)
    {
        using var locale = VbLocale.Use(CultureInfo.GetCultureInfo("en-GB"));
        await Run($$"""
            Dim c As Currency
            c = "{{input}}"
            Debug.Print c
            """);
        AssertDebugLog([Currency(expected)]);
    }

    [Theory]
    [InlineData("Currency", "922337203685477.5808", 6L)]
    [InlineData("Currency", "1E+30", 6L)]
    [InlineData("Currency", "", 13L)]
    [InlineData("Integer", "&HFFFF&", 13L)]
    [InlineData("Integer", "&H10000", 6L)]
    [InlineData("Integer", "40000", 6L)]
    public async Task String_store_raises_the_measured_error(string type, string input, long error)
    {
        using var locale = VbLocale.Use(CultureInfo.GetCultureInfo("en-GB"));
        await Run($$"""
            Dim n As {{type}}
            On Error Resume Next
            n = "{{input}}"
            Debug.Print Err.Number
            """);
        AssertDebugLog([new Vb6Value(error)]);
    }

    // Measured in #8913: each of these is 13 and leaves the variable as it was. The numbers used to become 0.
    [Theory]
    [InlineData("Byte")]
    [InlineData("Integer")]
    [InlineData("Long")]
    [InlineData("Single")]
    [InlineData("Double")]
    [InlineData("Currency")]
    [InlineData("Date")]
    [InlineData("Boolean")]
    [InlineData("String")]
    public async Task An_array_is_no_number_and_no_text(string type)
    {
        await Run($"""
            Dim n As {type}, before As {type}, v As Variant
            n = 5
            before = n
            v = Array(1, 2)
            On Error Resume Next
            n = v
            Debug.Print Err.Number, n = before
            """);
        AssertDebugLog([new Vb6Value(13L), new Vb6Value(true)]);
    }

    [Theory]
    [InlineData("0.12345", "0.1234")]
    [InlineData(HexInteger, "65535")]
    public async Task CCur_of_the_same_strings(string input, string expected)
    {
        using var locale = VbLocale.Use(CultureInfo.GetCultureInfo("en-GB"));
        await Run($"""Debug.Print CCur("{input}")""");
        AssertDebugLog([Currency(expected)]);
    }

    [Fact]
    public async Task CCur_of_an_out_of_range_exponent_raises_6()
    {
        using var locale = VbLocale.Use(CultureInfo.GetCultureInfo("en-GB"));
        await Run("""
            On Error Resume Next
            Debug.Print CCur("1E+30")
            Debug.Print Err.Number
            """);
        AssertDebugLog([new Vb6Value(6L)]);
    }

    [Theory]
    [InlineData(HexInteger, -1)]
    [InlineData("&O177777", -1)]
    [InlineData("&H8000", -32768)]
    [InlineData("&H100000001", 1)]   // wider than 32 bits, it wraps as CInt's does
    public async Task Radix_string_stored_in_Integer(string input, int expected)
    {
        await Run($$"""
            Dim i As Integer
            i = "{{input}}"
            Debug.Print i
            """);
        AssertDebugLog([new Vb6Value(expected)]);
    }

    // Measured on 2026-12-24, native and p-code alike: every way of storing the text in a Byte gives what CByte gives.
    [Theory]
    [InlineData("&HFF", "255 0")]
    [InlineData("&H100", "7 6")]
    [InlineData("&HFFFF", "7 6")]
    [InlineData("&HFFFFFFFF", "7 6")]
    [InlineData("&H100000000", "0 0")]   // wider than 32 bits, it wraps
    [InlineData("&H100000001", "1 0")]
    [InlineData("&H1000000FF", "255 0")]
    [InlineData("&H100000100", "7 6")]
    [InlineData("&O40000000001", "1 0")]
    [InlineData("&HFF&", "7 13")]
    [InlineData("255.5", "7 6")]
    public async Task Radix_string_stored_in_Byte(string input, string expected)
    {
        await Run($$"""
            Private Type Rec
                b As Byte
            End Type
            Private Function Take(ByVal n As Byte) As Variant
                Take = n
            End Function
            Dim t As String, v As Variant, x As Variant, b As Byte, r As Rec, a(1) As Byte
            t = "{{input}}": v = t
            On Error Resume Next
            x = 7: x = CByte(t): Debug.Print x & " " & Err.Number: Err.Clear
            b = 7: b = t: Debug.Print b & " " & Err.Number: Err.Clear
            b = 7: b = v: Debug.Print b & " " & Err.Number: Err.Clear
            r.b = 7: r.b = t: Debug.Print r.b & " " & Err.Number: Err.Clear
            a(1) = 7: a(1) = t: Debug.Print a(1) & " " & Err.Number: Err.Clear
            x = 7: x = Take(t): Debug.Print x & " " & Err.Number
            """);
        AssertDebugLog(Enumerable.Repeat(new Vb6Value(expected), 6).ToList());
    }

    [Theory]
    [InlineData(HexInteger, 65535L)]
    [InlineData("&HFFFFFFFF", -1L)]
    public async Task Radix_string_stored_in_Long(string input, long expected)
    {
        await Run($$"""
            Dim l As Long
            l = "{{input}}"
            Debug.Print l
            """);
        AssertDebugLog([new Vb6Value(expected)]);
    }

    [Theory]
    [InlineData("Currency", LargeCurrency)]
    [InlineData("Integer", HexInteger)]
    public async Task String_stored_in_a_Type_field(string type, string input)
    {
        using var locale = VbLocale.Use(CultureInfo.GetCultureInfo("en-GB"));
        await Run($$"""
            Private Type Record
                Amount As {{type}}
            End Type
            Dim entry As Record
            entry.Amount = "{{input}}"
            Debug.Print entry.Amount
            """);
        AssertStoredValue(type);
    }

    [Theory]
    [InlineData("Currency", LargeCurrency)]
    [InlineData("Integer", HexInteger)]
    public async Task String_stored_in_an_array_element(string type, string input)
    {
        using var locale = VbLocale.Use(CultureInfo.GetCultureInfo("en-GB"));
        await Run($$"""
            Dim amounts(0 To 1) As {{type}}
            amounts(1) = "{{input}}"
            Debug.Print amounts(1)
            """);
        AssertStoredValue(type);
    }

    [Theory]
    [InlineData("Currency", LargeCurrency)]
    [InlineData("Integer", HexInteger)]
    public async Task String_passed_to_a_ByVal_parameter(string type, string input)
    {
        using var locale = VbLocale.Use(CultureInfo.GetCultureInfo("en-GB"));
        await Run($$"""
            Private Sub ShowAmount(ByVal amount As {{type}})
                Debug.Print amount
            End Sub
            ShowAmount "{{input}}"
            """);
        AssertStoredValue(type);
    }

    [Theory]
    [InlineData("Currency", LargeCurrency)]
    [InlineData("Integer", HexInteger)]
    public async Task String_stored_in_a_Function_return(string type, string input)
    {
        using var locale = VbLocale.Use(CultureInfo.GetCultureInfo("en-GB"));
        await Run($$"""
            Private Function GetAmount() As {{type}}
                GetAmount = "{{input}}"
            End Function
            Debug.Print GetAmount()
            """);
        AssertStoredValue(type);
    }

    [Theory]
    [InlineData("Currency", LargeCurrency)]
    [InlineData("Integer", HexInteger)]
    public async Task Variant_holding_a_String_stored_in_a_typed_variable(string type, string input)
    {
        using var locale = VbLocale.Use(CultureInfo.GetCultureInfo("en-GB"));
        await Run($$"""
            Dim source As Variant, amount As {{type}}
            source = "{{input}}"
            amount = source
            Debug.Print amount
            """);
        AssertStoredValue(type);
    }

    private void AssertStoredValue(string type) =>
        AssertDebugLog([type == "Currency" ? Currency(LargeCurrency) : new Vb6Value(-1)]);

    private static Vb6Value Currency(string text) =>
        Vb6Value.NewCurrency(decimal.Parse(text, CultureInfo.InvariantCulture));
}
