using System.Globalization;
using System.Text;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// The built-in functions and operators given Null and Empty, as a program that reads a database gives them (#8022): 331 expressions, each with what
/// vb6.exe gave for it.
/// </summary>
public class NullAndEmptyTests : BaseVBTestFixture
{
    private static readonly Lazy<string[][]> Rows = new(() => File
        .ReadAllLines(Path.Join(RepoTree.Root(), "IDE", "HexIDE.Runtime.Tests", "TestData", "NullAndEmpty", "rows.txt"))
        .Where(line => line.Length > 0 && line[0] != '#').Select(line => line.Split('\t')).ToArray());

    [Fact]
    public async Task Each_function_gives_what_VB6_gave_for_Null_and_Empty()
    {
        var program = new StringBuilder("""
            Private nul As Variant, emp As Variant
            Private Sub T(ByVal row As Long, ByVal n As Long, r As Variant)
                Dim a As String
                If n <> 0 Then
                    a = "Err " & n
                ElseIf IsNull(r) Then
                    a = "Null"
                ElseIf IsError(r) Then
                    a = "Error value"
                Else
                    a = TypeName(r) & " [" & Replace(CStr(r), Chr$(0), "<Chr(0)>") & "]"
                End If
                Debug.Print row & "|" & a
            End Sub

            """);
        for (var n = 0; n < Rows.Value.Length; n++)
            program.Append($"Private Sub F{n}()\n    Dim r As Variant\n    On Error Resume Next\n    r = {Rows.Value[n][0]}\n    T {n}, Err.Number, r\nEnd Sub\n");
        program.Append("nul = Null\n");
        for (var n = 0; n < Rows.Value.Length; n++)
            program.Append($"F{n}\n");

        var culture = CultureInfo.GetCultureInfo("en-GB");
        var saved = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = culture;
        try
        {
            using (VbLocale.Use(culture))
                await Run(program.ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }

        var got = written.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => line.TrimEnd('\r').Split('|', 2)[1]).ToArray();
        got.Should().HaveCount(331);
        string.Join("\n", Rows.Value.Zip(got).Where(pair => !IsWhatVb6Gave(pair.First[1], pair.Second))
            .Select(pair => $"{pair.First[0]} is {pair.First[1]} in VB6, and {pair.Second} here")).Should().BeEmpty();
    }

    // The clock's own answers are checked for their shape.
    private static bool IsWhatVb6Gave(string expected, string got) => expected switch
    {
        "String [the time]" => TimeOnly.TryParseExact(got, "'String ['HH:mm:ss']'", CultureInfo.InvariantCulture, DateTimeStyles.None, out _),
        "Date [the time]" => TimeOnly.TryParseExact(got, "'Date ['HH:mm:ss']'", CultureInfo.InvariantCulture, DateTimeStyles.None, out _),
        "String [the date as mm-dd-yyyy]" => DateOnly.TryParseExact(got, "'String ['MM-dd-yyyy']'", CultureInfo.InvariantCulture, DateTimeStyles.None, out _),
        _ => expected == got,
    };
}
