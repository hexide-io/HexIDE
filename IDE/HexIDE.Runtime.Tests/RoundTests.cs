using System.Globalization;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>Round, for every kind of value and number of digits VB6 SP6 was asked about (#8754), native and p-code alike:
/// docs/vb6-fidelity-oracle/round-by-the-kind-of-value-and-the-digits.md. Each row is an answer, an error's number or a type and a value,
/// and the digits that give it.</summary>
public class RoundTests : BaseVBTestFixture
{
    [Theory]
    [InlineData("2.567#",
        "Double 3 <- none 0 Empty",
        "5 <- -32768 -1 23 28 29 30 100 32767 32768",
        "Double 2.57 <- 2 \"2\" 1.5",
        "Double 2.567 <- 4 5 14 15 16 17 18 20 21 22",
        "94 <- Null",
        "13 <- \"x\"")]
    [InlineData("1.2345678901234567#",
        "Double 1 <- none 0 Empty",
        "5 <- -32768 -1 23 28 29 30 100 32767 32768",
        "Double 1.23 <- 2 \"2\" 1.5",
        "Double 1.2346 <- 4",
        "Double 1.23457 <- 5",
        "Double 1.23456789012346 <- 14 15 16 17 18 20 21 22",
        "94 <- Null",
        "13 <- \"x\"")]
    [InlineData("123456.789#",
        "Double 123457 <- none 0 Empty",
        "5 <- -32768 -1 23 28 29 30 100 32767 32768",
        "Double 123456.79 <- 2 \"2\" 1.5",
        "Double 123456.789 <- 4 5 14 15 16 17 18 20 21 22",
        "94 <- Null",
        "13 <- \"x\"")]
    [InlineData("1E+17",
        "Double 1E+17 <- none 0 2 4 5 14 15 16 17 18 20 21 22 \"2\" 1.5 Empty",
        "5 <- -32768 -1 23 28 29 30 100 32767 32768",
        "94 <- Null",
        "13 <- \"x\"")]
    [InlineData("1E+300",
        "Double 1E+300 <- none 0 2 4 5 14 15 16 17 18 20 21 22 \"2\" 1.5 Empty",
        "5 <- -32768 -1 23 28 29 30 100 32767 32768",
        "94 <- Null",
        "13 <- \"x\"")]
    [InlineData("0.1#",
        "Double 0 <- none 0 Empty",
        "5 <- -32768 -1 23 28 29 30 100 32767 32768",
        "Double 0.1 <- 2 4 5 14 15 16 17 18 20 21 22 \"2\" 1.5",
        "94 <- Null",
        "13 <- \"x\"")]
    [InlineData("2.567!",
        "Single 3 <- none 0 Empty",
        "5 <- -32768 -1 23 28 29 30 100 32767 32768",
        "Single 2.57 <- 2 \"2\" 1.5",
        "Single 2.567 <- 4 5 14 15 16 17 18 20 21 22",
        "94 <- Null",
        "13 <- \"x\"")]
    [InlineData("CCur(2.5671)",
        "Currency 3 <- none 0 Empty",
        "5 <- -32768 -1",
        "Currency 2.57 <- 2 \"2\" 1.5",
        "Currency 2.5671 <- 4 5 14 15 16 17 18 20 21 22 23 28 29 30 100 32767 32768",
        "94 <- Null",
        "13 <- \"x\"")]
    [InlineData("CDec(\"1.23456789012345678901234567\")",
        "Decimal 1 <- none 0 Empty",
        "5 <- -32768 -1",
        "Decimal 1.23 <- 2 \"2\" 1.5",
        "Decimal 1.2346 <- 4",
        "Decimal 1.23457 <- 5",
        "Decimal 1.23456789012346 <- 14",
        "Decimal 1.234567890123457 <- 15",
        "Decimal 1.2345678901234568 <- 16",
        "Decimal 1.23456789012345679 <- 17",
        "Decimal 1.234567890123456789 <- 18",
        "Decimal 1.23456789012345678901 <- 20",
        "Decimal 1.234567890123456789012 <- 21",
        "Decimal 1.2345678901234567890123 <- 22",
        "Decimal 1.23456789012345678901235 <- 23",
        "Decimal 1.23456789012345678901234567 <- 28 29 30 100 32767 32768",
        "94 <- Null",
        "13 <- \"x\"")]
    [InlineData("5",
        "Integer 5 <- none 0 2 4 5 14 15 16 17 18 20 21 22 23 28 29 30 100 32767 32768 \"2\" 1.5 Empty",
        "5 <- -32768 -1",
        "94 <- Null",
        "13 <- \"x\"")]
    [InlineData("5&",
        "Long 5 <- none 0 2 4 5 14 15 16 17 18 20 21 22 23 28 29 30 100 32767 32768 \"2\" 1.5 Empty",
        "5 <- -32768 -1",
        "94 <- Null",
        "13 <- \"x\"")]
    [InlineData("CByte(5)",
        "Byte 5 <- none 0 2 4 5 14 15 16 17 18 20 21 22 23 28 29 30 100 32767 32768 \"2\" 1.5 Empty",
        "5 <- -32768 -1",
        "94 <- Null",
        "13 <- \"x\"")]
    [InlineData("True",
        "Integer -1 <- none 0 2 4 5 14 15 16 17 18 20 21 22 23 28 29 30 100 32767 32768 \"2\" 1.5 Empty",
        "5 <- -32768 -1",
        "94 <- Null",
        "13 <- \"x\"")]
    [InlineData("#1/2/2000 3:04:05 AM#",
        "Date 02/01/2000 <- none 0 Empty",
        "5 <- -32768 -1 23 28 29 30 100 32767 32768",
        "Date 02/01/2000 03:07:12 <- 2 \"2\" 1.5",
        "Date 02/01/2000 03:04:02 <- 4",
        "Date 02/01/2000 03:04:05 <- 5 14 15 16 17 18 20 21 22",
        "94 <- Null",
        "13 <- \"x\"")]
    [InlineData("\"2.567\"",
        "Double 3 <- none 0 Empty",
        "5 <- -32768 -1 23 28 29 30 100 32767 32768",
        "Double 2.57 <- 2 \"2\" 1.5",
        "Double 2.567 <- 4 5 14 15 16 17 18 20 21 22",
        "94 <- Null",
        "13 <- \"x\"")]
    [InlineData("\"abc\"",
        "13 <- none 0 2 4 5 14 15 16 17 18 20 21 22 23 28 29 30 100 32767 32768 \"2\" \"x\" 1.5 Empty",
        "5 <- -32768 -1",
        "94 <- Null")]
    [InlineData("Empty",
        "Integer 0 <- none 0 2 4 5 14 15 16 17 18 20 21 22 23 28 29 30 100 32767 32768 \"2\" 1.5 Empty",
        "5 <- -32768 -1",
        "94 <- Null",
        "13 <- \"x\"")]
    [InlineData("Null",
        "Null <- none 0 2 4 5 14 15 16 17 18 20 21 22 23 28 29 30 100 32767 32768 \"2\" 1.5 Empty",
        "5 <- -32768 -1",
        "94 <- Null",
        "13 <- \"x\"")]
    [InlineData("CVErr(5)",
        "13 <- none 0 2 4 5 14 15 16 17 18 20 21 22 23 28 29 30 100 32767 32768 \"2\" \"x\" 1.5 Empty",
        "5 <- -32768 -1",
        "94 <- Null")]
    public async Task Round_gives_what_VB6_does(string value, params string[] answers)
    {
        var expected = new List<string>();
        var program = "";
        foreach (var answer in answers)
        {
            var parts = answer.Split(" <- ");
            foreach (var digits in parts[1].Split(' '))
            {
                program += $"Say \"{digits.Replace("\"", "\"\"")}\", {value}{(digits == "none" ? "" : ", " + digits)}\n";
                expected.Add($"{digits}: {parts[0]}");
            }
        }

        using (VbLocale.Use(CultureInfo.GetCultureInfo("en-GB")))
            await Run(program + """
                Sub Say(ByVal digits As String, ByVal v As Variant, Optional ByVal n As Variant)
                    Dim w As Variant
                    w = "w0"
                    On Error Resume Next
                    If IsMissing(n) Then w = Round(v) Else w = Round(v, n)
                    If Err.Number <> 0 Then
                        Debug.Print digits & ": " & Err.Number
                    ElseIf IsNull(w) Then
                        Debug.Print digits & ": Null"
                    Else
                        Debug.Print digits & ": " & TypeName(w) & " " & w
                    End If
                End Sub

                """);

        debug.Select(line => line.Value).Should().BeEquivalentTo(expected);
    }

    // The largest Currency has no room to be rounded up. Measured on SP6, native and p-code alike (#8138).
    [Theory]
    [InlineData("Round(x)")]
    [InlineData("Round(x, 0)")]
    [InlineData("Round(x, 1)")]
    public async Task The_largest_Currency_rounded_up_overflows(string expression)
    {
        await Run($"Dim x, y\nx = CCur(\"922337203685477.5807\")\nOn Error Resume Next\ny = {expression}\nDebug.Print Err.Number, IsEmpty(y)\n");

        AssertDebugLog([new Vb6Value(6L), new Vb6Value(true)]);
    }
}
