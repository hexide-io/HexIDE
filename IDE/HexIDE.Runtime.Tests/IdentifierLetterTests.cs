using System.Text;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

// VB6 SP6, native and p-code, on ANSI code page 1252. See the measurements in
// https://github.com/hexide-io/HexIDE/pull/6612 and the Mañana repro in #6599.
public class IdentifierLetterTests : BaseVBTestFixture
{
    public static TheoryData<char, int> Windows1252Letters
    {
        get
        {
            var encoding = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;
            var rows = new TheoryData<char, int>();
            for (int value = 0x80; value <= 0xFF; value++)
            {
                var letter = encoding.GetString([(byte)value])[0];
                if (char.IsLetter(letter))
                    rows.Add(letter, value);
            }

            return rows;
        }
    }

    public static TheoryData<char, char> Windows1252CasePairs
    {
        get
        {
            const string lower = "šœžàáâãäåæçèéêëìíîïðñòóôõöøùúûüýþÿ";
            const string upper = "ŠŒŽÀÁÂÃÄÅÆÇÈÉÊËÌÍÎÏÐÑÒÓÔÕÖØÙÚÛÜÝÞŸ";
            var rows = new TheoryData<char, char>();
            for (int i = 0; i < lower.Length; i++)
                rows.Add(lower[i], upper[i]);
            return rows;
        }
    }

    [Fact]
    public async Task ASubNamedMañanaCanBeCalled()
    {
        await Run("Sub Mañana()\n    Debug.Print 5\nEnd Sub\nMañana\n");
        AssertDebugLog([new Vb6Value(5)]);
    }

    [Theory]
    [MemberData(nameof(Windows1252Letters))]
    public async Task AWindows1252LetterMayStartAName(char letter, int value)
    {
        var name = $"{letter}a{value:X2}";
        await RunInProcedure($"Dim {name} As Long\n{name} = {value}\nDebug.Print {name}");
        AssertDebugLog([new Vb6Value((long)value)]);
    }

    [Theory]
    [MemberData(nameof(Windows1252Letters))]
    public async Task AWindows1252LetterMayFollowAnotherLetter(char letter, int value)
    {
        var name = $"a{letter}{value:X2}";
        await RunInProcedure($"Dim {name} As Long\n{name} = {value + 1000}\nDebug.Print {name}");
        AssertDebugLog([new Vb6Value(value + 1000L)]);
    }

    [Theory]
    [MemberData(nameof(Windows1252Letters))]
    public async Task RemFollowedByAWindows1252LetterIsAnIdentifier(char letter, int value)
    {
        var name = $"Rem{letter}x{value:X2}";
        await RunInProcedure($"Dim {name} As Long\n{name} = 5\nDebug.Print {name}");
        AssertDebugLog([new Vb6Value(5L)]);
    }

    [Theory]
    [MemberData(nameof(Windows1252CasePairs))]
    public async Task BothCasesReferToTheSameImplicitVariable(char lower, char upper)
    {
        await RunInProcedure($"{lower}q = 1: {upper}Q = 3\nDebug.Print {lower}q", optionExplicit: false);
        AssertDebugLog([new Vb6Value(3)]);
    }

    [Theory]
    [InlineData("Rem ñ")]
    [InlineData("Rem a remark: Debug.Print 2")]
    public async Task RemFollowedBySpaceStillStartsAComment(string comment)
    {
        await RunInProcedure($"Debug.Print 1\n{comment}\nDebug.Print 3");
        AssertDebugLog([new Vb6Value(1), new Vb6Value(3)]);
    }

    private Task RunInProcedure(string body, bool optionExplicit = true) =>
        Run($"{(optionExplicit ? "Option Explicit\n" : "")}Sub Probe()\n{body}\nEnd Sub\nProbe\n");
}
