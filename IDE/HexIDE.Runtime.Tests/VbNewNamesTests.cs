using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

// Where VB6's completion list never opens by itself, as a name is being made up there:
// docs/vb6-fidelity-oracle/the-completion-list-when-it-opens-and-what-each-key-does.md (#8707). The word begins at the |.
public class VbNewNamesTests
{
    [Theory]
    [InlineData("Dim |qq")]
    [InlineData("    dim |qq")]
    [InlineData("Dim a As Integer, |b")]
    [InlineData("Dim a(1 To 3), |b")]
    [InlineData("Dim a, _\r\n    |b")]
    [InlineData("x = 1: Dim |qq")]
    [InlineData("If a Then Dim |qq")]
    [InlineData("Static |ze")]
    [InlineData("Const |ze")]
    [InlineData("#Const |ze")]
    [InlineData("Private Const a = 1, |b")]
    [InlineData("Global |ze")]
    [InlineData("Private |Neu")]
    [InlineData("Public WithEvents |form")]
    [InlineData("Private a As Long, |s")]
    [InlineData("Private Sub |Neues")]
    [InlineData("Sub |Neues")]
    [InlineData("Function |Neu")]
    [InlineData("Friend Property Get |Neu")]
    [InlineData("Property Let |Neu")]
    [InlineData("Property Set |Neu")]
    [InlineData("Private Type |Neu")]
    [InlineData("Enum |Neu")]
    [InlineData("Event |Neu")]
    [InlineData("Declare Function |Neu")]
    [InlineData("Sub A(|x")]
    [InlineData("Sub A(ByVal |x")]
    [InlineData("Sub A(ByRef x() As Long, |y")]
    [InlineData("Sub A(Optional |x")]
    [InlineData("Sub A(ParamArray |x")]
    [InlineData("Declare Sub A Lib \"a, b\" (ByVal |x")]
    [InlineData("Event A(|x")]
    [InlineData("Private Type T\r\n    |Obj")]
    [InlineData("Type T\r\n    a As Long\r\n\r\n    ' more\r\n    |Str")]
    [InlineData("Public Enum E\r\n    a = 1\r\n    |Cur")]
    public void A_name_being_made_up(string source) => IsNew(source).Should().BeTrue();

    [Theory]
    [InlineData("|x")]
    [InlineData("x = |y")]
    [InlineData("Call |A")]
    [InlineData("Dim a As |Lon")]
    [InlineData("Dim a As New |Col")]
    [InlineData("Dim a(1 To |n")]
    [InlineData("Dim a(3, |n")]
    [InlineData("ReDim |a")]
    [InlineData("Dim a: |x")]
    [InlineData("Dim a\r\n|x")]
    [InlineData("Dim a _\r\n\r\n|x")]
    [InlineData("Const a = |b")]
    [InlineData("Exit |Su")]
    [InlineData("End |Su")]
    [InlineData("Exit Sub: |x")]
    [InlineData("Private Type T\r\n    a As |Obj")]
    [InlineData("Private Type T\r\n    a As Long\r\n|End")]
    [InlineData("Private Type T\r\n    a As Long\r\nEnd Type\r\n|Str")]
    [InlineData("Enum E\r\n    a = |Cur")]
    [InlineData("Enum E\r\n    a = 1\r\nEnd Enum\r\nSub A()\r\n    |Cur")]
    [InlineData("Declare Sub A Lib \"b\" ()\r\n|Str")]
    [InlineData("a.Type = 1\r\n|Str")]
    [InlineData("Private |S")]
    [InlineData("Private |Fun")]
    [InlineData("Public |With")]
    [InlineData("Static |Func")]
    [InlineData("Sub A(|By")]
    [InlineData("Sub A(Optional |ByV")]
    [InlineData("Sub A(x As |Lon")]
    [InlineData("A(x, |y")]
    [InlineData("A x, |y")]
    [InlineData("a.Type = |x")]
    [InlineData("a.Type |x")]
    [InlineData("Let |x")]
    [InlineData("")]
    public void A_name_that_is_looked_for(string source) => IsNew(source).Should().BeFalse();

    private static bool IsNew(string source)
    {
        var offset = source.IndexOf('|', StringComparison.Ordinal);
        return offset < 0 ? new VbNewNames().IsNewName(source, 5) : new VbNewNames().IsNewName(source.Remove(offset, 1), offset);
    }
}
