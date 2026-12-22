using HexIDE.IDE;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

// VB6 SP6 native and p-code measurements: https://github.com/hexide-io/HexIDE/pull/7716
[Collection<AnsiCodePageCollection>]
public class SourceTabTests : BaseVBTestFixture
{
    [Theory]
    [InlineData(7, 2)]
    [InlineData(8, 1)]
    [InlineData(9, 8)]
    [InlineData(10, 7)]
    [InlineData(11, 6)]
    [InlineData(12, 5)]
    [InlineData(13, 4)]
    [InlineData(14, 3)]
    [InlineData(15, 2)]
    public Task String_literal_tab_stops(int column, int spaces) =>
        CheckString(new string(' ', column - 7) + "s = \"a\tb\"", "a" + new string(' ', spaces) + "b");

    [Theory]
    [InlineData("\ts = \"a\tb\"", "a  b")]
    [InlineData("s = \"\t\"", "   ")]
    [InlineData("s = \"a\t\tb\"", "a          b")]
    public Task String_literal_tabs_use_the_expanded_column(string assignment, string expected) =>
        CheckString(assignment, expected);

    private async Task CheckString(string assignment, string expected)
    {
        await Run($"Dim s As String\n{assignment}\nDebug.Print s\nDebug.Print Len(s)\nDebug.Print InStr(s, vbTab)");

        AssertDebugLog([expected, new Vb6Value((long)expected.Length), new Vb6Value(0L)]);
    }

    [Theory]
    [InlineData(9, 8)]
    [InlineData(10, 7)]
    [InlineData(11, 6)]
    [InlineData(12, 5)]
    [InlineData(13, 4)]
    [InlineData(14, 3)]
    [InlineData(15, 2)]
    [InlineData(16, 1)]
    [InlineData(17, 8)]
    public async Task Bang_key_tab_stops(int column, int spaces)
    {
        await Run($$"""
            Dim c As New Collection, v As Variant
            c.Add "tab", "a" & vbTab & "b"
            c.Add "spaces", "a{{new string(' ', spaces)}}b"
            On Error Resume Next
            {{new string(' ', column - 9)}}v = c![a{{"\t"}}b]
            Debug.Print v
            Debug.Print Err.Number
            """);

        AssertDebugLog(["spaces", new Vb6Value(0L)]);
    }

    // b8: https://github.com/hexide-io/HexIDE/pull/7682
    [Fact]
    public async Task A_source_tab_does_not_find_a_key_containing_vbTab()
    {
        await Run("""
            Dim c As New Collection, v As Variant
            c.Add "tab", "a" & vbTab & "b"
            On Error Resume Next
            """ + "\n    v = c![a\tb]\nDebug.Print Err.Number");

        AssertDebugLog([new Vb6Value(5L)]);
    }

#if DEBUG
    // b8e: https://github.com/hexide-io/HexIDE/pull/7682
    [Fact]
    public async Task A_Windows_1252_bang_key_finds_its_item()
    {
        Vb6TextEncoding.SimulateHostCodePage(1252);
        try
        {
            await Run("""
                Dim c As New Collection
                c.Add "found", Chr$(233)
                Debug.Print c![é]
                """);

            AssertDebugLog(["found"]);
        }
        finally { Vb6TextEncoding.ResetHostCodePage(); }
    }

    [Theory]
    [InlineData("Debug.Print \"漢\tb\"")]
    [InlineData("Debug.Print \"漢\" & \"a\tb\"")]
    public async Task A_tab_after_a_double_byte_character_is_refused(string statement)
    {
        Vb6TextEncoding.SimulateHostCodePage(932);
        try
        {
            var run = () => Run(statement);
            await run.Should().ThrowAsync<NotImplementedException>().WithMessage("*#7687*");
        }
        finally { Vb6TextEncoding.ResetHostCodePage(); }
    }
#endif

    [Fact]
    public async Task Run_time_tab_values_are_preserved()
    {
        await Run("""
            Debug.Print vbTab
            Debug.Print Chr$(9)
            """);

        AssertDebugLog(["\t", "\t"]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("\r")]
    public async Task A_Const_literal_uses_the_directive_column(string prefix)
    {
        await Run(prefix + "#Const K = \"a\tb\"\n#If K = \"a   b\" Then\nDebug.Print \"matched\"\n#End If");

        AssertDebugLog(["matched"]);
    }

    [Theory]
    [InlineData("#If Len(\"a\tb\") = 8 Then")]
    [InlineData("#If _\r\n    Len(\"a\tb\") = 8 Then")]
    public async Task An_If_literal_uses_the_physical_directive_column(string directive)
    {
        await Run(directive + "\nDebug.Print \"matched\"\n#End If");

        AssertDebugLog(["matched"]);
    }

    [Theory]
    [InlineData(false, "a        b")]
    [InlineData(true, "x     y")]
    public void A_Declare_string_uses_its_source_column(bool alias, string expected)
    {
        var vb = new BasicInterpreter(new MockStdLib(debug), context, rootEnv,
            "Private Declare Sub Probe Lib \"a\tb\" Alias \"x\ty\" ()");
        var declaration = vb.PrimaryModule.PrePass.Declares["Probe"];

        (alias ? declaration.DeclareAlias : declaration.DeclareLibrary).Should().Be(expected);
    }
}
