using System.Linq;
using HexIDE.Localization;
using HexIDE.Runtime.Debugging;
using HexIDE.Tools;

namespace HexIDE.Tests.ViewModels;

public class LocalsToolViewModelTests
{
    private readonly ILocalizationService _localization = Substitute.For<ILocalizationService>();
    private readonly IDebugController _debugController = Substitute.For<IDebugController>();

    public LocalsToolViewModelTests()
    {
        _localization.GetString("Str.Tool.Locals.ContextReady").Returns("<Ready>");
    }

    private LocalsToolViewModel CreateSut() => new(_localization, _debugController);

    [AvaloniaFact]
    public void Stopped_PopulatesRootsAndContextFromGetLocals()
    {
        _debugController.GetLocals().Returns(new DebugScope("Module1.Go", new[]
        {
            new DebugNode("i", "3", "Integer"),
            new DebugNode("s", "\"Ada\"", "String"),
        }));
        var sut = CreateSut();

        _debugController.Stopped += Raise.Event<Action<StoppedInfo>>(new StoppedInfo(StopReason.Breakpoint, "Module1", 7));

        sut.ContextLabel.Should().Be("Module1.Go");
        sut.Roots.Select(r => r.Expression).Should().Equal("i", "s");
    }

    [AvaloniaFact]
    public void Stopped_PreservesExpandedNodes_AcrossRebuild()
    {
        // A fresh scope each break (as the interpreter produces), with one expandable node.
        _debugController.GetLocals().Returns(_ => new DebugScope("Module1.Go", new[]
        {
            new DebugNode("obj", string.Empty, "Thing", () => new[] { new DebugNode("field", "1", "Integer") }),
            new DebugNode("i", "3", "Integer"),
        }));
        var sut = CreateSut();

        _debugController.Stopped += Raise.Event<Action<StoppedInfo>>(new StoppedInfo(StopReason.Step, "Module1", 7));
        var objNode = sut.Roots.First(r => r.Expression == "obj");
        objNode.IsExpanded.Should().BeFalse();
        _ = objNode.Children;            // realize children, as the TreeView does on expand
        objNode.IsExpanded = true;       // the user expands it

        // Second break (same shape) → rebuild; the expansion must be preserved (D10).
        _debugController.Stopped += Raise.Event<Action<StoppedInfo>>(new StoppedInfo(StopReason.Step, "Module1", 8));

        sut.Roots.First(r => r.Expression == "obj").IsExpanded.Should().BeTrue();    // still expanded
        sut.Roots.First(r => r.Expression == "i").IsExpanded.Should().BeFalse();     // a collapsed node stays collapsed
    }

    // #8475, docs/vb6-fidelity-oracle/the-vb6-ide-while-a-program-is-stopped.md, "Locals: rows over F5".
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void Opened_rows_stay_open_over_F5_and_not_over_End(bool sameRun)
    {
        _debugController.GetLocals().Returns(_ => new DebugScope("Module1.Go", new[]
        {
            new DebugNode("p", string.Empty, "TPoint(1 to 2)", () => new[]
            {
                new DebugNode("p(1)", string.Empty, "TPoint", () => new[] { new DebugNode("X", "1", "Long") }),
                new DebugNode("p(2)", string.Empty, "TPoint", () => new[] { new DebugNode("X", "2", "Long") }),
            }),
        }));
        var sut = CreateSut();
        Stop();
        sut.Roots[0].IsExpanded = true;
        sut.Roots[0].Children[0].IsExpanded = true;

        // End raises Continued twice when the program was paused and went on first; neither may bring the rows back.
        _debugController.IsSessionActive.Returns(true);
        _debugController.Continued += Raise.Event<Action>();
        sut.Roots.Should().BeEmpty();
        if (!sameRun)
        {
            _debugController.IsSessionActive.Returns(false);
            _debugController.Continued += Raise.Event<Action>();
        }
        Stop();

        sut.Roots[0].IsExpanded.Should().Be(sameRun);
        if (sameRun)
            sut.Roots[0].Children.Select(row => row.IsExpanded).Should().Equal(true, false);

        // A row closed since stays closed.
        sut.Roots[0].IsExpanded = false;
        _debugController.IsSessionActive.Returns(true);
        _debugController.Continued += Raise.Event<Action>();
        Stop();
        sut.Roots[0].IsExpanded.Should().BeFalse();

        void Stop() => _debugController.Stopped += Raise.Event<Action<StoppedInfo>>(new StoppedInfo(StopReason.Breakpoint, "Module1", 7));
    }

    // #8478: VB6 gives every value one row, whatever is in it.
    [AvaloniaTheory]
    [InlineData("\"first\r\nsecond\tthird\"", "\"first  second third\"")]
    [InlineData("\"short\"", "\"short\"")]
    [InlineData("", "")]
    public void A_value_takes_one_line(string value, string shown)
        => new LocalsVariableNode(new DebugNode("s", value, "String"), _localization).Value.Should().Be(shown);

    [AvaloniaFact]
    public void A_very_long_value_is_cut()
    {
        var node = new LocalsVariableNode(new DebugNode("s", new string('y', 3_000_000), "String"), _localization);
        node.Value.Should().Be(new string('y', 250) + "…");
        // Never half of a character that takes two.
        new LocalsVariableNode(new DebugNode("s", new string('y', 249) + "😀 and more", "String"), _localization)
            .Value.Should().Be(new string('y', 249) + "…");
    }

    [AvaloniaFact]
    public void Continued_ClearsRootsAndResetsContext()
    {
        _debugController.GetLocals().Returns(new DebugScope("Module1.Go", new[] { new DebugNode("i", "3", "Integer") }));
        var sut = CreateSut();
        _debugController.Stopped += Raise.Event<Action<StoppedInfo>>(new StoppedInfo(StopReason.Breakpoint, "Module1", 7));
        sut.Roots.Should().NotBeEmpty();

        _debugController.Continued += Raise.Event<Action>();

        sut.ContextLabel.Should().Be("<Ready>");
        sut.Roots.Should().BeEmpty();
    }
}
