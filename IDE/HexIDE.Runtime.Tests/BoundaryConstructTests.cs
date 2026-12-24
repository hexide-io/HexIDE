using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

public class BoundaryConstructTests : BaseVBTestFixture
{
    [Theory]
    [InlineData("a(0)!key")]
    public async Task A_bang_on_something_that_holds_no_items_is_refused_by_name(string target)
    {
        var act = async () => await Run($"Dim o As Object\nDim a(0)\n{target} = 1\n");
        (await act.Should().ThrowAsync<NotImplementedException>()).Which.Message
            .Should().Be("`!key` is supported only on a Collection and a form's Controls");
    }
}
