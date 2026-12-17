using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

// #7107, oracle PR #7328: Microsoft Print to PDF on A4 in the Printer's fifth sitting.
public class DrawingStateOwnerTests
{
    private readonly object owner = new();

    [Theory]
    [InlineData(1, 11906f, 16838f)]
    [InlineData(3, (float)(11906 / 2.4), (float)(16838 / 2.4))]
    [InlineData(6, (float)(11906 / (RuntimeScale.TwipsPerCentimetre / 10)),
        (float)(16838 / (RuntimeScale.TwipsPerCentimetre / 10)))]
    public void Scale_extents_use_the_owner_size(int mode, float width, float height)
    {
        CreateScale();
        if (mode != 1)
            RuntimeScale.TrySet(owner, "ScaleMode", mode).Should().BeTrue();

        RuntimeScale.TryGet(owner, "ScaleMode", out var scaleMode).Should().BeTrue();
        scaleMode.Type.Should().Be(Vb6Value.ValueType.Integer);
        scaleMode.Value.Should().Be(mode);
        RuntimeScale.TryGet(owner, "ScaleWidth", out var scaleWidth).Should().BeTrue();
        RuntimeScale.TryGet(owner, "ScaleHeight", out var scaleHeight).Should().BeTrue();
        AssertSingle(scaleWidth, width);
        AssertSingle(scaleHeight, height);
    }

    [Fact]
    public void User_scale_positions_are_stored_in_whole_twips()
    {
        CreateScale();
        RuntimeScale.Statement(owner, [0, 0, 100, 100]);
        var state = CreateState();

        state.TrySet("CurrentX", 90).Should().BeTrue();
        state.TrySet("CurrentY", 60).Should().BeTrue();
        state.CurrentX.Should().Be(10715);
        state.CurrentY.Should().Be(10103);
        state.TryGet("CurrentX", out var x).Should().BeTrue();
        state.TryGet("CurrentY", out var y).Should().BeTrue();
        AssertSingle(x, (float)(10715 / 119.06));
        AssertSingle(y, (float)(10103 / 168.38));
    }

    [Theory]
    [InlineData("DrawWidth", 0, 1)]
    [InlineData("DrawWidth", -1, 1)]
    [InlineData("DrawStyle", 7, 0)]
    [InlineData("DrawStyle", -1, 0)]
    [InlineData("DrawMode", 0, 13)]
    [InlineData("DrawMode", 17, 13)]
    [InlineData("FillStyle", 8, 1)]
    [InlineData("FillStyle", -1, 1)]
    public void Invalid_setting_raises_380_and_preserves_the_value(string member, int attempted, int previous)
    {
        var state = CreateState();

        var write = () => state.TrySet(member, attempted);
        write.Should().Throw<VBRunTimeException>().Which.Error.ErrNo.Should().Be(380);

        state.TryGet(member, out var value).Should().BeTrue();
        value.Value.Should().Be(previous);
    }

    [Fact]
    public void DrawWidth_accepts_32767()
    {
        var state = CreateState();

        state.TrySet("DrawWidth", 32767).Should().BeTrue();
        state.TryGet("DrawWidth", out var width).Should().BeTrue();
        width.Value.Should().Be(32767);
    }

    [Fact]
    public void Scale_and_drawing_state_are_registered_for_a_plain_object()
    {
        var scale = CreateScale();
        var state = CreateState();

        RuntimeScale.Of(owner).Should().BeSameAs(scale);
        DrawingState.Of(owner).Should().BeSameAs(state);
    }

    private RuntimeScale CreateScale() => RuntimeScale.Create(owner, vertical => vertical ? 16838 : 11906, 2.4);

    private DrawingState CreateState() => new(owner, 1, 0, 13, 1, VBColor.FromOle(0), true);

    private static void AssertSingle(Vb6Value value, float expected)
    {
        value.Type.Should().Be(Vb6Value.ValueType.Single);
        value.Value.Should().BeOfType<float>().Which.Should().Be(expected);
    }
}
