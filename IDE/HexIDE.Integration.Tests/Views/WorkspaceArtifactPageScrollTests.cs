using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.VisualTree;
using HexIDE.Addins;
using HexIDE.Forms.ViewModels.Options;
using HexIDE.Forms.Views.Options;

namespace HexIDE.Integration.Tests.Views;

public class WorkspaceArtifactPageScrollTests
{
    [AvaloniaTheory]
    [InlineData(1.0)]
    [InlineData(1.5)]
    public void ScrollingToEndShowsTheLastGrantResetButton(double scaling)
    {
        var directory = Directory.CreateTempSubdirectory("hexide-workspace-grants-");
        var window = new Window { Width = 480, Height = 520 };
        try
        {
            var store = new ConsentStore(Path.Combine(directory.FullName, "consent.json"));
            var workspaceParent = Path.Combine(directory.FullName, new string('w', 120));
            for (var i = 0; i < 12; i++)
                store.RecordWorkspace("server", Path.Combine(workspaceParent, $"workspace-{i}"),
                    $"grant-{i}", "local.json", "probe");

            var page = new WorkspaceArtifactPageViewModel(store);
            var view = new WorkspaceArtifactPageView { DataContext = page };
            view.Resources["Str.LspArtifact.Grants"] = "Workspace file grants";
            view.Resources["Str.LspArtifact.Reset"] = "Reset";
            window.Content = view;
            window.SetRenderScaling(scaling);
            window.Show();
            window.RenderScaling.Should().Be(scaling);
            window.UpdateLayout();

            var scroll = view.GetVisualDescendants().OfType<ScrollViewer>().Should().ContainSingle().Subject;
            var presenter = scroll.GetVisualDescendants().OfType<ScrollContentPresenter>()
                .Single(p => ReferenceEquals(p.Content, scroll.Content));
            scroll.Extent.Height.Should().BeGreaterThan(scroll.Viewport.Height);
            scroll.Extent.Width.Should().BeLessThanOrEqualTo(scroll.Viewport.Width);

            var buttons = view.GetVisualDescendants().OfType<Button>().ToArray();
            var firstReset = buttons.Single(button => ReferenceEquals(button.DataContext, page.Grants[0]));
            var lastReset = buttons.Single(button => ReferenceEquals(button.DataContext, page.Grants[^1]));
            lastReset.TranslatePoint(default, presenter)!.Value.Y.Should().BeGreaterThan(presenter.Bounds.Height);

            var wheelPoint = firstReset.TranslatePoint(new Rect(firstReset.Bounds.Size).Center, window)!.Value;
            var offsetBeforeWheel = scroll.Offset.Y;
            window.MouseWheel(wheelPoint, new Vector(0, -1));
            window.UpdateLayout();
            scroll.Offset.Y.Should().BeGreaterThan(offsetBeforeWheel);

            scroll.ScrollToEnd();
            window.UpdateLayout();
            lastReset.Bounds.Height.Should().BeGreaterThan(0);
            var top = lastReset.TranslatePoint(default, presenter)!.Value.Y;
            top.Should().BeGreaterThanOrEqualTo(0);
            (top + lastReset.Bounds.Height).Should().BeLessThanOrEqualTo(presenter.Bounds.Height);
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }
}
