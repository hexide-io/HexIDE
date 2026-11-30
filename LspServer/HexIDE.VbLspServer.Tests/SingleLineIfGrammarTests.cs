using HexIDE.VbLspServer;

namespace HexIDE.VbLspServer.Tests;

public class SingleLineIfGrammarTests
{
    // Measured legal with vb6.exe SP6: https://github.com/hexide-io/HexIDE/issues/5872
    [Theory]
    [InlineData("If x Then Else")]
    [InlineData("If x Then: Else")]
    [InlineData("If x Then Else L \"e\"")]
    [InlineData("If x Then\nL \"t\"\nElseIf y Then L \"ei\"\nEnd If")]
    [InlineData("If x Then 100 Else 200\n100 L \"a\"\n200 L \"b\"")]
    [InlineData("If x Then 100\nL \"f\"\n100 L \"a\"")]
    [InlineData("If x Then L \"t\" Else 200\nL \"n\"\nExit Sub\n200 L \"b\"")]
    [InlineData("If x Then Else: L \"e\"\nL \"n\"")]
    [InlineData("If x Then L \"t\" Else: L \"e\"\nL \"n\"")]
    [InlineData("If x Then 100 Else: L \"e\"\nL \"n\"\nExit Sub\n100 L \"a\"")]
    [InlineData("If x Then: Else L \"e\"\nL \"n\"")]
    [InlineData("If x Then: Else: L \"e\"\nL \"n\"")]
    [InlineData("If x Then L \"t1\": L \"t2\" Else: L \"e1\": L \"e2\"\nL \"n\"")]
    [InlineData("If x Then L \"t\" Else")]
    [InlineData("If x Then x = 1 Else Rem nothing")]
    public void MeasuredFormsParse(string body)
    {
        VbDiagnosticsProvider.GetDiagnostics($"Sub S(ByVal x As Boolean, ByVal y As Boolean)\n{body}\nEnd Sub\n")
            .Should().BeEmpty();
    }

    [Fact]
    public void AnEmptyThenWithoutAColonOrElseIsStillRefused()
    {
        VbDiagnosticsProvider.GetDiagnostics("Sub S(ByVal c As Boolean)\nIf c Then Rem nothing\nEnd Sub\n")
            .Should().NotBeEmpty();
    }
}
