using System.Text.Json;
using HexIDE.Dap;
using HexIDE.Debugging;

namespace HexIDE.Tests.DebugAdapter;

public class DebuggerErrorTextTests
{
    private static string? Of(string? text, string? description, string? info = null)
    {
        using var body = info is null ? null : JsonDocument.Parse(info);
        return DebuggerErrorText.Of(new DapStop(Guid.Empty, 1, 1, "exception") { Text = text, Description = description },
            body?.RootElement);
    }

    // One division by zero in each, as the debuggers sent it: RDCore 0.6.2, debugpy 1.8.22 and netcoredbg 3.2.0-1092 (#8922).
    [Theory]
    [InlineData("Division by zero\nConsider a check.", "Division by zero\nConsider a check.",
        """{"exceptionId":"VBR00011","description":"Division by zero","breakMode":"Always","details":{"message":"Division by zero\nConsider a check.","typeName":"Run-time error"}}""",
        "VBR00011: Division by zero\nConsider a check.")]
    [InlineData("ZeroDivisionError", "division by zero",
        """{"exceptionId":"ZeroDivisionError","breakMode":"always","description":"division by zero","details":{"message":"division by zero","typeName":"ZeroDivisionError"}}""",
        "ZeroDivisionError: division by zero")]
    [InlineData("Exception thrown: 'System.DivideByZeroException' in cs.dll", null,
        """{"exceptionId":"CLR/System.DivideByZeroException","breakMode":"always","description":"Exception thrown: 'System.DivideByZeroException' in cs.dll: 'Attempted to divide by zero.'","details":{"message":"Attempted to divide by zero."}}""",
        "CLR/System.DivideByZeroException: Attempted to divide by zero.")]
    public void Each_measured_debuggers_error_has_its_name_and_its_message(string text, string? description, string info, string shown)
        => Of(text, description, info).Should().Be(shown);

    [Theory]
    [InlineData("ZeroDivisionError", "division by zero", "ZeroDivisionError: division by zero")]
    [InlineData("Division by zero", "Division by zero", "Division by zero")]
    [InlineData("Overflow", "Paused on overflow in Main", "Paused on overflow in Main")]
    [InlineData("Overflow in Main", "Overflow", "Overflow in Main")]
    [InlineData("Overflow", null, "Overflow")]
    [InlineData(null, "Overflow", "Overflow")]
    [InlineData("  ", "\r\n", null)]
    [InlineData(null, null, null)]
    public void Without_more_from_the_debugger_the_stops_own_words_are_shown_once(string? text, string? description, string? shown)
        => Of(text, description).Should().Be(shown);

    [Theory]
    [InlineData("""{"exceptionId":"E6","description":"Overflow"}""", "E6: Overflow")]
    [InlineData("""{"exceptionId":"E6","description":"E6 Overflow"}""", "E6 Overflow")]
    [InlineData("""{"exceptionId":"E6"}""", "E6: from the stop")]
    [InlineData("""{"exceptionId":"","description":"Overflow"}""", "Overflow")]
    [InlineData("""{"exceptionId":6,"description":["Overflow"],"details":"none"}""", "from the stop")]
    [InlineData("""{"exceptionId":"E6","description":"Overflow","details":{"message":null}}""", "E6: Overflow")]
    [InlineData("[]", "from the stop")]
    public void What_is_missing_or_of_another_kind_is_passed_over(string info, string shown)
        => Of("from the stop", null, info).Should().Be(shown);

    [Fact]
    public void Text_from_outside_shows_as_plain_text()
        => Of("Over\u202eflow\u0007 now\r\n\r\n  second\tline ", null).Should().Be("Overflow now\nsecond line");

    [Fact]
    public void A_long_text_is_cut()
    {
        var shown = Of("Name", new string('x', 1_000_000));

        shown!.Length.Should().Be(DebuggerErrorText.Longest);
        shown.Should().StartWith("Name: xxx").And.EndWith("x…");
    }
}
