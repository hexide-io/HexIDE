using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// An Enum, a Const or a bound that names a member of an Enum whose own value names a Const (#8398). Each row is a program of its own, run on
/// VB6 SP6 on 2026-12-24 with <c>/make</c>, native and p-code alike, and its last argument is what that printed or how it was refused.
/// </summary>
public class EnumAfterEnumTests : BaseVBTestFixture
{
    private async Task RunProject(string module1, string module2, string class1)
    {
        var vb = new BasicInterpreter(new MockStdLib(debug), context, rootEnv, "Option Explicit\n" + module1, "Module1",
            [("Module2", "Option Explicit\n" + module2)], [("Class1", "Option Explicit\n" + class1)]);
        await vb.Execute();
    }

    [Theory]
    [InlineData("Private Const Base As Long = 1024\nPublic Enum A\n    First = Base + 1\n    Second\nEnd Enum\nPublic Enum B\n    X = A.Second\n    Y\nEnd Enum\nDebug.Print TypeName(X) & \" \" & X\nDebug.Print TypeName(Y) & \" \" & Y\n", "", "", "Long 1026 | Long 1027")]
    [InlineData("Private Const Base As Long = 1024\nPublic Enum A\n    First = Base + 1\n    Second\nEnd Enum\nPublic Enum B\n    X = Second Or 1\n    Y\nEnd Enum\nDebug.Print TypeName(X) & \" \" & X\nDebug.Print TypeName(Y) & \" \" & Y\n", "", "", "Long 1027 | Long 1028")]
    [InlineData("Public Enum B\n    X = Second\n    Y = A.First\nEnd Enum\nDebug.Print TypeName(X) & \" \" & X\nDebug.Print TypeName(Y) & \" \" & Y\n", "Public Const Base As Long = 1024\nPublic Enum A\n    First = Base + 1\n    Second\nEnd Enum\n", "", "Long 1026 | Long 1025")]
    [InlineData("Private Const Base As Long = 1024\nPublic Enum A\n    First = Base + 1\n    Second\nEnd Enum\nPublic Enum B\n    X = Second\nEnd Enum\nPublic Enum C\n    Z = X + 1\nEnd Enum\nDebug.Print TypeName(Z) & \" \" & Z\n", "", "", "Long 1027")]
    [InlineData("Private Const Base As Long = 1024\nPublic Enum A\n    First = Base + 1\n    Second\nEnd Enum\nPrivate Const K = Second + 1\nPublic Enum B\n    X = K\nEnd Enum\nDebug.Print TypeName(K) & \" \" & K\nDebug.Print TypeName(X) & \" \" & X\n", "", "", "Long 1027 | Long 1027")]
    [InlineData("Private Const Base As Long = 1024\nPublic Enum A\n    First = Base + 1\n    Second\nEnd Enum\nPrivate Const K As Long = A.Second\nDebug.Print TypeName(K) & \" \" & K\n", "", "", "Long 1026")]
    [InlineData("Private Const Base As Long = 1024\nPublic Enum A\n    First = Base + 1\n    Second\nEnd Enum\nPrivate Type T\n    N(First To Second) As Long\nEnd Type\nPrivate G(Second) As Byte\nDim t1 As T\nDebug.Print LBound(t1.N) & \" \" & UBound(t1.N) & \" \" & UBound(G)\n", "", "", "1025 1026 1026")]
    [InlineData("Private Const Base As Long = 1024\nPublic Enum B\n    X = Base\n    Y = X + 1\n    Z = B.Y Or 2\nEnd Enum\nDebug.Print TypeName(Y) & \" \" & Y\nDebug.Print TypeName(Z) & \" \" & Z\n", "", "", "Long 1025 | Long 1027")]
    [InlineData("Private Const Base As Long = 1024\nPrivate Enum A\n    First = Base\nEnd Enum\nPublic Enum B\n    X = First\nEnd Enum\nDebug.Print TypeName(X) & \" \" & X\n", "", "", "Long 1024")]
    [InlineData("Public Enum A\n    First = Base + 1\n    Second\nEnd Enum\nPublic Enum B\n    X = Second\nEnd Enum\nDebug.Print TypeName(X) & \" \" & X\nDebug.Print TypeName(First) & \" \" & First\n", "Public Const Base As Long = 1024\n", "", "Long 1026 | Long 1025")]
    [InlineData("Public Enum A\n    First = Base + 1\n    Second\nEnd Enum\nPublic Enum B\n    X = Second + Extra\nEnd Enum\nDebug.Print TypeName(X) & \" \" & X\n", "Public Const Base As Long = 1024\nPublic Const Extra = 10\n", "", "Long 1036")]
    [InlineData("Private Const Base As Long = 1024\nPublic Enum A\n    First = Base + 1\n    Second\nEnd Enum\nPublic Enum B\n    X = Second\nEnd Enum\nDebug.Print TypeName(X) & \" \" & X\nDebug.Print TypeName(Second) & \" \" & Second\n", "Public Enum Z\n    Second = 50\nEnd Enum\n", "", "Long 1026 | Long 1026")]
    [InlineData("Private Const Base As Long = 1024\nPublic Enum A\n    First = Base + 1\n    Second\nEnd Enum\nPublic Enum B\n    X = Second\nEnd Enum\nDebug.Print TypeName(X) & \" \" & X\n", "Private Const Other As Long = 70\nPublic Enum Z\n    Second = Other\nEnd Enum\n", "", "Long 1026")]
    [InlineData("Private Const Base As Long = 1024\nPrivate Enum A\n    First = Base + 1\n    Second\nEnd Enum\nPublic Enum B\n    X = Second\nEnd Enum\nDebug.Print TypeName(X) & \" \" & X\n", "Private Const Other As Long = 70\nPrivate Enum Z\n    Second = Other\nEnd Enum\n", "", "Long 1026")]
    [InlineData("Private Const Base As Long = 1024\nPublic Enum A\n    First = Base + 1\n    Second\nEnd Enum\nPublic Enum A2\n    Second = Base\nEnd Enum\nPublic Enum B\n    X = A2.Second\nEnd Enum\nPublic Enum D\n    Y = A.Second\nEnd Enum\nDebug.Print TypeName(X) & \" \" & X\nDebug.Print TypeName(Y) & \" \" & Y\n", "", "", "Long 1024 | Long 1026")]
    [InlineData("Private Const Base As Long = 1024\nPublic Enum A\n    First = Base + 1\n    Second\nEnd Enum\nPrivate Const Third = 7\nPublic Enum B\n    X = Second + Third\nEnd Enum\nDebug.Print TypeName(X) & \" \" & X\n", "", "", "Long 1033")]
    [InlineData("Dim c As New Class1\nDebug.Print c.Show()\n", "", "Private Const Base As Long = 1024\nPublic Enum A\n    First = Base + 1\n    Second\nEnd Enum\nPublic Enum B\n    X = Second\nEnd Enum\nPublic Function Show() As String\n    Show = TypeName(X) & \" \" & X & \" \" & Second\nEnd Function\n", "Long 1026 1026")]
    [InlineData("Public Enum B\n    X = Second\nEnd Enum\nDebug.Print TypeName(X) & \" \" & X\n", "", "Private Const Base As Long = 1024\nPublic Enum A\n    First = Base + 1\n    Second\nEnd Enum\nPublic Sub Nop()\nEnd Sub\n", "Long 1026")]
    [InlineData("Private Const Base As Long = 1024\nPublic Enum A\n    [First] = Base + 1\n    [Second one]\nEnd Enum\nPublic Enum B\n    X = [Second one]\nEnd Enum\nPublic Enum D\n    Y = First\nEnd Enum\nDebug.Print TypeName(X) & \" \" & X\nDebug.Print TypeName(Y) & \" \" & Y\n", "", "", "Long 1026 | Long 1025")]
    [InlineData("Private Const Base As Long = 1024\nPublic Enum A\n    First = Base + 1\n    Second\nEnd Enum\nPublic Enum B\n    X = -Second\nEnd Enum\nPublic Enum D\n    Y = &H10 Or (Second And &HFF)\nEnd Enum\nDebug.Print TypeName(X) & \" \" & X\nDebug.Print TypeName(Y) & \" \" & Y\n", "", "", "Long -1026 | Long 18")]
    public async Task A_member_has_the_value_VB6_gives_it(string module1, string module2, string class1, string printed)
    {
        await RunProject(module1, module2, class1);

        AssertDebugLog([.. printed.Split(" | ").Select(line => new Vb6Value(line))]);
    }

    [Theory]
    [InlineData("Private Const Base As Long = 1024\nPublic Enum A\n    First = Base + 1\n    Second\nEnd Enum\nPublic Enum B\n    X = Module1.A.Second\nEnd Enum\nDebug.Print TypeName(X) & \" \" & X\n", "", "", "Circular dependencies between modules")]
    [InlineData("Private Const Base As Long = 1024\nPublic Enum A\n    First = Base + 1\n    Second\nEnd Enum\nPublic Enum B\n    X = Module1.Second\nEnd Enum\nDebug.Print TypeName(X) & \" \" & X\n", "", "", "Circular dependencies between modules")]
    [InlineData("Private Const Base As Long = 1024\nPublic Enum B\n    X = Second\nEnd Enum\nPublic Enum A\n    First = Base + 1\n    Second\nEnd Enum\nDebug.Print TypeName(X) & \" \" & X\n", "", "", "Constant expression required")]
    [InlineData("Public Enum B\n    X = Second\nEnd Enum\nPublic Enum A\n    First = 1\n    Second\nEnd Enum\nDebug.Print TypeName(X) & \" \" & X\n", "", "", "Constant expression required")]
    [InlineData("Public Enum B\n    X = Y\nEnd Enum\nPublic Enum D\n    Y = X\nEnd Enum\nDebug.Print TypeName(X) & \" \" & X\n", "", "", "Constant expression required")]
    [InlineData("Private Const Base As Long = 1024\nPublic Enum A\n    First = Base + 1\n    Second = Y\nEnd Enum\nPublic Enum D\n    Y = Second\nEnd Enum\nDebug.Print TypeName(Y) & \" \" & Y\n", "", "", "Constant expression required")]
    [InlineData("Private Const K = X\nPublic Enum B\n    X = K\nEnd Enum\nDebug.Print TypeName(X) & \" \" & X\n", "", "", "Constant expression required")]
    [InlineData("Private Const Base As Long = 1024\nPublic Enum A\n    First = Base + Second\n    Second\nEnd Enum\nDebug.Print TypeName(Second) & \" \" & Second\n", "", "", "Constant expression required")]
    [InlineData("Public Enum B\n    X = Q\nEnd Enum\nDebug.Print TypeName(X) & \" \" & X\n", "Public Enum D\n    Q = X\nEnd Enum\n", "", "Circular dependencies between modules")]
    [InlineData("Public Const Base = 1024\nPublic Enum B\n    X = Q + Base\nEnd Enum\nDebug.Print TypeName(X) & \" \" & X\n", "Public Const Base2 = 5\nPublic Enum D\n    Q = X + Base2\nEnd Enum\n", "", "Circular dependencies between modules")]
    [InlineData("Public Enum A\n    First = Base + 1\n    Second\nEnd Enum\nPublic Enum B\n    X = Second\nEnd Enum\nPrivate Const Base As Long = 1024\nDebug.Print TypeName(X) & \" \" & X\n", "", "", "Constant expression required")]
    [InlineData("Private Const Base As Long = 1024\nPublic Enum A\n    First = Base + 1\n    Second\nEnd Enum\nPublic Enum A2\n    Second = Base\nEnd Enum\nPublic Enum B\n    X = Second\nEnd Enum\nDebug.Print TypeName(X) & \" \" & X\n", "", "", "Ambiguous name detected: Second")]
    public async Task A_circle_or_a_name_that_comes_later_is_refused_as_VB6_does(string module1, string module2, string class1, string message)
    {
        var run = () => RunProject(module1, module2, class1);

        (await run.Should().ThrowAsync<VBCompileErrorException>()).Which.Message.Should().Contain(message);
        debug.Should().BeEmpty();
    }
}
