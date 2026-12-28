using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

public class BoundaryConstructTests : BaseVBTestFixture
{
    [Theory]
    [InlineData("a(0)!key")]
    public async Task A_bang_on_an_element_that_holds_no_object_is_error_424(string target)
    {
        // As on a Variant that holds none (measured, #8730). It was refused by name, which On Error can't trap.
        var act = async () => await Run($"Dim o As Object\nDim a(0)\n{target} = 1\n");
        (await act.Should().ThrowAsync<VBRunTimeException>()).Which.Error.ErrNo.Should().Be(424);
    }
}
