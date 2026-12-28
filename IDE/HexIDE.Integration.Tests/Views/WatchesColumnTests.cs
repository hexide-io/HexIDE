using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Debugging;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Runtime.Debugging;
using HexIDE.Tools;

namespace HexIDE.Integration.Tests.Views;

/// <summary>
/// The Watches window's Value column shares the width with Expression, as VB6's does, so the sentence a watch shows without a
/// value can be read (#8397). It was 90 wide in a window of any width, and said "&lt;Expression ...". Locals has the same columns but
/// Context. At fixed widths they left the names no room in a window a quarter as wide as the code, beside the others (#8495).
/// </summary>
public class WatchesColumnTests
{
    private const string Sentence = "<Expression not defined in context>";

    [AvaloniaTheory]
    [InlineData(1, 650, true)]
    [InlineData(1.5, 650, true)]
    [InlineData(1, 300, false)]
    [InlineData(1.5, 222, false)]
    public void The_value_column_takes_half_of_what_type_and_context_leave(double scaling, double width, bool readable)
    {
        var debug = Substitute.For<IDebugController>();
        debug.EvaluateScopedWatchAsync(Arg.Any<string>(), Arg.Any<string>()).Returns(
            new DebugEvalResult(false, Sentence, "Empty", false,
                new DebugNode("total", Sentence, "Empty", () => [new DebugNode("field", Sentence, "Empty")])));
        var service = new WatchService();
        service.Add(new WatchExpression("total", WatchType.Expression, "Module1"));
        var vm = new WatchesToolViewModel(Substitute.For<ILocalizationService>(), service, debug, Substitute.For<IWindowManager>());
        debug.Stopped += Raise.Event<Action<StoppedInfo>>(new StoppedInfo(StopReason.Breakpoint, "Module1", 7));
        var view = new WatchesToolView { DataContext = vm };
        var window = new Window { Content = view, Width = width, Height = 300 };
        window.Show();
        try
        {
            window.SetRenderScaling(scaling);
            vm.Rows.Single().IsExpanded = true;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            var header = view.FindControl<TextBlock>("ValueHeader")!;
            header.Bounds.Width.Should().BeApproximately((width - 2 * Math.Min(90, width / 5)) / 2, 1);
            var values = view.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Text == Sentence).ToArray();
            values.Should().HaveCount(2, "the watch and its field");
            foreach (var value in values)
            {
                value.TextLayout.TextLines.Single().HasCollapsed.Should().Be(!readable);
                // A tree's row ends 7 before the header does, at any depth.
                if (readable)
                    value.TranslatePoint(default, view)!.Value.X.Should().BeApproximately(header.TranslatePoint(default, view)!.Value.X - 7, 1);
            }
            view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "total").Bounds.Width.Should().BeGreaterThan(20,
                "the expression stays, in a narrow window too");
            FitsAcross(view);
        }
        finally { window.Close(); }
    }

    private static void FitsAcross(Control view)
    {
        var scroller = view.GetVisualDescendants().OfType<TreeView>().Single().GetVisualDescendants().OfType<ScrollViewer>().First();
        scroller.Extent.Width.Should().BeLessThanOrEqualTo(scroller.Viewport.Width, "the names give way before the rows need scrolling");
    }

    [AvaloniaTheory]
    [InlineData(1, 910, 400, 110)]
    [InlineData(1.5, 910, 400, 110)]
    [InlineData(1, 222, 83.25, 55.5)]
    [InlineData(1.5, 222, 83.25, 55.5)]
    public void Locals_names_have_room_in_a_narrow_window_and_stand_near_their_values_in_a_wide_one(double scaling, double width, double shared, double type)
    {
        var debug = Substitute.For<IDebugController>();
        debug.GetLocals().Returns(new DebugScope("Module1.Go", [new DebugNode("obj", "12", "Thing", () => [new DebugNode("field", "34", "Integer")])]));
        var vm = new LocalsToolViewModel(Substitute.For<ILocalizationService>(), debug);
        debug.Stopped += Raise.Event<Action<StoppedInfo>>(new StoppedInfo(StopReason.Breakpoint, "Module1", 7));
        var view = new LocalsToolView { DataContext = vm };
        var window = new Window { Content = view, Width = width, Height = 300 };
        window.Show();
        try
        {
            window.SetRenderScaling(scaling);
            vm.Roots.Single().IsExpanded = true;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            var (value, kind) = (view.FindControl<TextBlock>("ValueHeader")!, view.FindControl<TextBlock>("TypeHeader")!);
            value.Bounds.Width.Should().BeApproximately(shared, 1);
            kind.Bounds.Width.Should().BeApproximately(type, 1);
            TextBlock Cell(string text) => view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == text);
            double Left(Control control) => control.TranslatePoint(default, view)!.Value.X;
            foreach (var name in new[] { "obj", "field" })
                Cell(name).TextLayout.TextLines.Single().HasCollapsed.Should().BeFalse($"{name} can be read");
            foreach (var (cell, header) in new[] { ("12", value), ("34", value), ("Thing", kind), ("Integer", kind) })
                Left(Cell(cell)).Should().BeApproximately(Left(header) - 7, 1.5, "a tree's row ends 7 before the header does, at any depth");
            FitsAcross(view);
        }
        finally { window.Close(); }
    }
}
