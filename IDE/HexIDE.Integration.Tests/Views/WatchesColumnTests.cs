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
/// value can be read (#8397). It was 90 wide in a window of any width, and said "&lt;Expression ...".
/// </summary>
public class WatchesColumnTests
{
    private const string Sentence = "<Expression not defined in context>";

    [AvaloniaTheory]
    [InlineData(1, 650, true)]
    [InlineData(1.5, 650, true)]
    [InlineData(1, 300, false)]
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
            header.Bounds.Width.Should().BeApproximately((width - 180) / 2, 1);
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
        }
        finally { window.Close(); }
    }
}
