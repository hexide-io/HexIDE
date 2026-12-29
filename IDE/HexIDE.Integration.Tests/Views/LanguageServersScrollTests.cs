using System;
using System.Threading.Tasks;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Conversations;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Redaction;
using HexIDE.Tools.LanguageServers;

namespace HexIDE.Integration.Tests.Views;

public class LanguageServersScrollTests
{
    [AvaloniaTheory]
    [InlineData("en", 1.0)]
    [InlineData("en", 1.5)]
    [InlineData("bg", 1.0)]
    [InlineData("bg", 1.5)]
    public void LongProblemKeepsItsLastCharacterInsideTheTab(string language, double scaling)
    {
        var path = "/configuration/" + new string('x', 160) + "/lsp-servers.json";
        var problem = new LanguageServerConfigProblem(null, "Read failed", true)
            .WithDetails("ReadFailed", path, "Invalid JSON. Path: $.servers[0] | LineNumber: 123");
        var registry = Substitute.For<ILanguageConnectionRegistry>();
        registry.Connections.Returns([]);
        registry.ConfigurationProblems.Returns([problem]);
        var loc = new LocalizationService();
        loc.Apply(language);
        var capture = new ConversationLog();
        var vm = new LanguageServersToolViewModel(registry, loc, capture,
            Substitute.For<IEventBus>(), new Pseudonymiser());
        var view = new LanguageServersToolView { DataContext = vm };
        var window = new Window { Content = view, Width = 360, Height = 600 };
        window.SetRenderScaling(scaling);
        window.Show();
        try
        {
            window.UpdateLayout();
            var text = view.GetVisualDescendants().OfType<SelectableTextBlock>()
                .Single(t => t.Text == vm.Problems.Single().Message);
            text.Text.Should().Contain(path).And.EndWith("123");
            var last = text.TextLayout.HitTestTextPosition(text.Text!.Length - 1);
            var bottomRight = text.TranslatePoint(last.BottomRight, view)!.Value;
            bottomRight.X.Should().BeLessThanOrEqualTo(view.Bounds.Width);
            bottomRight.Y.Should().BeLessThanOrEqualTo(view.Bounds.Height);
            text.SelectionStart = 0;
            text.SelectionEnd = text.Text.Length;
            text.SelectedText.Should().Be(text.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(1.0)]
    [InlineData(1.5)]
    public void TheProblemsStandFirst_AndScrollingToTheEndShowsTheWholeLastCard(double scaling)
    {
        var registry = Substitute.For<ILanguageConnectionRegistry>();
        registry.Connections.Returns([new LanguageServerConnection(
            "rdcore", "RDCore", LanguageConnectionKind.LanguageServer, LanguageConnectionState.Running,
            [".bas"], "vb6", null, LanguageConnectionTransport.Stdio, null, 0, DateTimeOffset.UtcNow, null)]);
        registry.ConfigurationProblems.Returns([new LanguageServerConfigProblem(
            "hexide.vb6", "'hexide.vb6' is switched off (\"enabled\": false) and was not registered.", true)]);
        var localization = new LocalizationService();
        var view = new LanguageServersToolView
        {
            DataContext = new LanguageServersToolViewModel(registry, localization, new ConversationLog(),
                Substitute.For<IEventBus>(), new Pseudonymiser())
        };
        var window = new Window { Content = view, Width = 920, Height = 520 };
        // Window resources keep the test independent of the application's currently selected language.
        foreach (var key in new[]
                 {
                     "Advertised", "AdvertisedNothing", "ArmFuture", "ArmFutureExplained", "Capture", "CaptureExplained",
                     "Claims", "CopyReport", "Declined", "Documents", "HowFar", "Id",
                     "KeepBodies", "None", "Output", "Priority", "Problems", "ReportRedacted",
                     "ReportedBy", "RestartNote", "SendingNothing", "ShowAllMessages", "ShowMessages", "Status",
                     "Transport", "WasCancelled", "WorkspaceRoot"
                 })
            window.Resources["Str.Tool.LanguageServers." + key] = localization.GetString("Str.Tool.LanguageServers." + key);
        window.SetRenderScaling(scaling);
        window.Show();
        try
        {
            window.RenderScaling.Should().Be(scaling);
            window.UpdateLayout();
            var scroll = view.GetVisualDescendants().OfType<ScrollViewer>().First();
            var presenter = scroll.GetVisualDescendants().OfType<ScrollContentPresenter>()
                .First(p => ReferenceEquals(p.Content, scroll.Content));
            var note = view.GetVisualDescendants().OfType<TextBlock>()
                .Single(t => t.Text == localization.GetString("Str.Tool.LanguageServers.RestartNote"));
            note.Bounds.Height.Should().BeGreaterThan(0);
            var add = view.GetVisualDescendants().OfType<Button>().First();
            note.TranslatePoint(new Point(0, note.Bounds.Height), presenter)!.Value.Y.Should()
                .BeLessThan(add.TranslatePoint(default, presenter)!.Value.Y, "the problems come before everything else (#8539)");
            var card = view.GetVisualDescendants().OfType<Border>().First(b => b.DataContext is LanguageServerRowViewModel);
            scroll.Extent.Height.Should().BeGreaterThan(scroll.Viewport.Height);
            scroll.ScrollToEnd();
            window.UpdateLayout();
            var bottom = card.TranslatePoint(new Point(0, card.Bounds.Height), presenter)!.Value.Y;
            var measurement = $"scale={scaling}: extent={scroll.Extent.Height}, viewport={scroll.Viewport.Height}, "
                + $"offset={scroll.Offset.Y}, presenter={presenter.Bounds.Height}, cardBottom={bottom}";
            Console.WriteLine(measurement);
            scroll.Offset.Y.Should().BeApproximately(scroll.Extent.Height - scroll.Viewport.Height, 0.01);
            bottom.Should().BeLessThanOrEqualTo(presenter.Bounds.Height, measurement);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AServerAskedForStandsAtTheTop_WhetherTheWindowWasShowingOrNot(bool showing)
    {
        LanguageServerConnection Server(string id) => new(id, id, LanguageConnectionKind.LanguageServer, LanguageConnectionState.Failed,
            [".md"], "markdown", null, LanguageConnectionTransport.Stdio, null, 0, DateTimeOffset.UtcNow, null);
        var registry = Substitute.For<ILanguageConnectionRegistry>();
        registry.Connections.Returns([.. Enumerable.Range(1, 9).Select(n => Server("server" + n))]);
        registry.ConfigurationProblems.Returns([]);
        var vm = new LanguageServersToolViewModel(registry, new LocalizationService(), new ConversationLog(),
            Substitute.For<IEventBus>(), new Pseudonymiser());
        var view = new LanguageServersToolView();
        var window = new Window { Content = view, Width = 700, Height = 400 };
        try
        {
            if (showing) { view.DataContext = vm; window.Show(); window.UpdateLayout(); }
            vm.ShowServer("server5");
            if (!showing) { view.DataContext = vm; window.Show(); }
            for (var i = 0; i < 3; i++) await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            window.UpdateLayout();

            var scroll = view.GetVisualDescendants().OfType<ScrollViewer>().First();
            var card = view.GetVisualDescendants().OfType<Border>()
                .First(b => b.DataContext is LanguageServerRowViewModel { Id: "server5" });
            card.TranslatePoint(default, scroll)!.Value.Y.Should().BeApproximately(0, 1);
            vm.Wanted.Should().BeNull("a later look at the window starts where the person left it");
        }
        finally { window.Close(); }
    }
}
