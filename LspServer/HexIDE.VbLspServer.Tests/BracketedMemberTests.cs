using HexIDE.VbLspServer;

namespace HexIDE.VbLspServer.Tests;

public class BracketedMemberTests
{
    [Theory]
    [InlineData("x = SSTab1.[_Tab]")]
    [InlineData("SSTab1.[_Tab] = 1")]
    [InlineData("With SSTab1\nx = .[_Tab]\nEnd With")]
    [InlineData("x = record![_Field]")]
    [InlineData("Set x = items.[_NewEnum]")]
    public void BracketedMemberHasNoDiagnostics(string statement)
    {
        VbDiagnosticsProvider.GetDiagnostics($"Sub Main()\n{statement}\nEnd Sub\n").Should().BeEmpty();
    }

    [Theory]
    [InlineData("Foo")]
    [InlineData("[_Sentinel]")]
    [InlineData("E1.[_Sentinel]")]
    public void BracketedEnumMemberHasNoDiagnostics(string read)
    {
        // Declaration and rows B1/B3 in https://github.com/hexide-io/HexIDE/issues/5831.
        VbDiagnosticsProvider.GetDiagnostics($"""
            Attribute VB_Name = "Module1"
            Option Explicit

            Public Enum E1
                Foo = 1
                [_Sentinel] = 2
            End Enum

            Sub Main()
                Dim v As E1
                v = {read}
            End Sub
            """).Should().BeEmpty();
    }

    [Fact]
    public void BracketedEnumMembersAsForBoundsHaveNoDiagnostics()
    {
        // #5831, row B2.
        VbDiagnosticsProvider.GetDiagnostics("""
            Option Explicit

            Public Enum E1
                [_First] = 0
                [_Last] = 2
            End Enum

            Sub Main()
                Dim i As Long
                For i = [_First] To [_Last]
                Next
            End Sub
            """).Should().BeEmpty();
    }

    [Theory]
    [InlineData("Dim [_x] As Long")]
    [InlineData("Dim x As Project.[_x]")]
    // #5831, rows D1–D5.
    [InlineData("Sub Main()\n    Dim [_x] As Long\nEnd Sub")]
    [InlineData("Private [_x] As Long")]
    [InlineData("Private Const [_C] As Long = 1")]
    [InlineData("Private Sub [_S]()\nEnd Sub")]
    [InlineData("Private Type T\n    [_f] As Long\nEnd Type")]
    public void UnderscoreLedBracketedDeclarationStillHasDiagnostics(string declaration)
    {
        VbDiagnosticsProvider.GetDiagnostics(declaration + "\n").Should().NotBeEmpty();
    }
}
