using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Forms.ViewModels;
using HexIDE.Forms.Views;
using HexIDE.IDE;
using HexIDE.Localization;

namespace HexIDE.Integration.Tests.Views;

/// <summary>The question about where programs would be made, as its dialog shows it.</summary>
public class ProgramPlacesViewTests
{
    private static ProgramPlacesViewModel Question(int programs)
    {
        var localization = new LocalizationService();
        localization.Apply("en");
        var paths = Enumerable.Range(1, programs).Select(i => $@"D:\Somewhere else\with a fairly long folder name\Program{i}.exe").ToList();
        return new ProgramPlacesViewModel(paths, [paths[0]], security: true, localization);
    }

    // A group can list many programs. The list scrolls, and the question and its buttons are in view whatever its length.
    [AvaloniaTheory]
    [InlineData(1, false)]
    [InlineData(40, true)]
    public void The_question_and_its_buttons_stay_in_view_whatever_the_number_of_programs(int programs, bool scrolls)
    {
        var view = new ProgramPlacesView { DataContext = Question(programs) };
        var window = new Window { Content = view, SizeToContent = SizeToContent.WidthAndHeight };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            var scroll = view.FindControl<ScrollViewer>("PlacesScroll")!;

            (scroll.Extent.Height > scroll.Viewport.Height + 1).Should().Be(scrolls);
            window.Bounds.Height.Should().BeLessThan(520, "it fits a 1080-line screen at 150%");
            foreach (var name in new[] { "QuestionText", "YesButton", "NoButton" })
            {
                var control = view.FindControl<Control>(name)!;
                var top = control.TranslatePoint(new Point(0, 0), window)!.Value.Y;
                top.Should().BeGreaterThanOrEqualTo(0);
                (top + control.Bounds.Height).Should().BeLessThanOrEqualTo(window.ClientSize.Height, "{0} is in view", name);
            }
        }
        finally { window.Close(); }
    }

    // A line of switches with nowhere to break still wraps: nothing is out of sight to the side, where no bar would say so.
    [AvaloniaTheory]
    [InlineData("/OPT:REF ")]
    [InlineData("x")]
    public void A_long_line_wraps_and_its_count_is_in_view(string repeated)
    {
        var localization = new LocalizationService();
        localization.Apply("en");
        var line = "LinkSwitches=" + string.Concat(Enumerable.Repeat(repeated, 1800 / repeated.Length)) + "/OUT:there.exe";
        var view = new ProgramPlacesView { DataContext = ProgramPlacesViewModel.ForSwitches("Sample", [line], localization) };
        var window = new Window { Content = view, SizeToContent = SizeToContent.WidthAndHeight };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            var scroll = view.FindControl<ScrollViewer>("PlacesScroll")!;
            var texts = scroll.GetVisualDescendants().OfType<TextBlock>().Where(text => text.Text is { Length: > 0 }).ToList();
            var heading = texts.Single(text => text.Text!.StartsWith("Compiler and linker switches", StringComparison.Ordinal));
            var shown = texts.Single(text => text.Text == line);

            scroll.Extent.Width.Should().BeLessThanOrEqualTo(scroll.Viewport.Width);
            shown.TextLayout.TextLines.Should().HaveCountGreaterThan(10);
            shown.TextLayout.TextLines.Max(part => part.Width).Should().BeLessThanOrEqualTo(shown.Bounds.Width + 1);
            heading.TranslatePoint(new Point(0, heading.Bounds.Height), scroll)!.Value.Y.Should().BeLessThan(scroll.Viewport.Height / 2);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData("escape", false)]
    [InlineData("enter", false)]
    [InlineData("close", false)]
    [InlineData("NoButton", false)]
    [InlineData("YesButton", true)]
    public async Task Only_Yes_agrees(string action, bool expected)
    {
        var vm = Question(1);
        var view = new ProgramPlacesView { DataContext = vm };
        var owner = new Window();
        owner.Show();
        var dialog = new DialogWindow { DataContext = vm, Content = view };
        var result = dialog.ShowDialog<bool>(owner);
        try
        {
            Dispatcher.UIThread.RunJobs();
            view.FindControl<Button>("NoButton")!.IsFocused.Should().BeTrue("No is the default");
            if (action == "close")
                dialog.Close();
            else if (action is "escape" or "enter")
            {
                var (key, physical) = action == "escape" ? (Key.Escape, PhysicalKey.Escape) : (Key.Enter, PhysicalKey.Enter);
                dialog.KeyPress(key, RawInputModifiers.None, physical, null);
                // The press closes the dialog; the owner receives the release.
                owner.KeyRelease(key, RawInputModifiers.None, physical, null);
            }
            else
                ((IInvokeProvider)ControlAutomationPeer.CreatePeerForElement(view.FindControl<Button>(action)!)!).Invoke();
            Dispatcher.UIThread.RunJobs();

            (await result.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken)).Should().Be(expected);
        }
        finally { dialog.Close(); owner.Close(); }
    }
}
