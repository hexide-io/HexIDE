using System.Text.Json;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Automation;
using HexIDE.Dap;
using HexIDE.Debugging;
using HexIDE.Forms.ViewModels;
using HexIDE.Forms.Views;
using HexIDE.IDE;
using HexIDE.Localization;

namespace HexIDE.Integration.Tests.Views;

/// <summary>The question before a launch file starts a program, as its dialog shows it (#1209).</summary>
public class AdapterLaunchViewTests
{
    private const string Secret = "hunter2-value";

    private static AdapterLaunchViewModel Question(int arguments, CodeTrustQuestion? code = null)
    {
        var localization = new LocalizationService();
        localization.Apply("en");
        var folder = Path.GetTempPath();
        var launch = new DapLaunchConfiguration
        {
            Executable = Path.Combine(folder, "adapter.exe"),
            Arguments = [.. Enumerable.Range(1, arguments).Select(i => $"--option-with-a-fairly-long-name-{i}=C:\\Somewhere else\\with a long folder name")],
            WorkingDirectory = folder,
            Environment = new() { ["API_TOKEN"] = Secret, ["GONE"] = null },
            AdapterId = "fixture",
            Launch = JsonSerializer.SerializeToElement(new { }),
        };
        return new AdapterLaunchViewModel(AdapterCommand.Of(Path.Combine(folder, "launch.json"), launch), changed: false, code, localization);
    }

    private static List<string> Texts(Visual view) => view.GetVisualDescendants().OfType<TextBlock>()
        .Where(block => block.IsEffectivelyVisible).Select(block => block.Text ?? "").ToList();

    // A command can be any length. It scrolls, and what is asked and its buttons are in view whatever its length.
    [AvaloniaTheory]
    [InlineData(1, true)]
    [InlineData(60, false)]
    public void The_question_and_its_buttons_stay_in_view_whatever_the_length_of_the_command(int arguments, bool withCode)
    {
        var view = new AdapterLaunchView { DataContext = Question(arguments, withCode ? new CodeTrustQuestion("  • Module1.bas, marked as downloaded", true) : null) };
        var window = new Window { Content = view, SizeToContent = SizeToContent.WidthAndHeight };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            var scroll = view.FindControl<ScrollViewer>("CommandScroll")!;

            if (arguments > 1)
                scroll.Extent.Height.Should().BeGreaterThan(scroll.Viewport.Height + 1);
            window.Bounds.Height.Should().BeLessThan(660, "it fits a 1080-line screen at 150%");
            foreach (var name in new[] { "PromptText", "QuestionText", "YesButton", "NoButton" })
            {
                var control = view.FindControl<Control>(name)!;
                var top = control.TranslatePoint(new Point(0, 0), window)!.Value.Y;
                top.Should().BeGreaterThanOrEqualTo(0);
                (top + control.Bounds.Height).Should().BeLessThanOrEqualTo(window.ClientSize.Height, "{0} is in view", name);
            }
            // The list scrolls, so a count is what says there is more below.
            view.FindControl<TextBlock>("ArgumentsHeading")!.Text.Should().Be($"Arguments, in order ({arguments}):");
            view.FindControl<TextBlock>("EnvironmentHeading")!.Text.Should().Be("Environment variables it is given (2):");
            view.FindControl<TextBlock>("CodeText")!.IsEffectivelyVisible.Should().Be(withCode);
            view.FindControl<TextBlock>("RemovesMarkText")!.IsEffectivelyVisible.Should().Be(withCode);
        }
        finally { window.Close(); }
    }

    // From No, the default, Tab reaches the list and then Yes, however many arguments there are, and Page Down scrolls the list.
    [AvaloniaFact]
    public void The_keyboard_reaches_the_list_and_Yes_without_a_stop_at_each_argument()
    {
        var vm = Question(60);
        var view = new AdapterLaunchView { DataContext = vm };
        var dialog = new DialogWindow { DataContext = vm, Content = view };
        dialog.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            var scroll = view.FindControl<ScrollViewer>("CommandScroll")!;
            view.FindControl<Button>("NoButton")!.IsFocused.Should().BeTrue();

            Press(Key.Tab, PhysicalKey.Tab);
            scroll.IsFocused.Should().BeTrue();
            Press(Key.PageDown, PhysicalKey.PageDown);
            scroll.Offset.Y.Should().BeGreaterThan(100);

            Press(Key.Tab, PhysicalKey.Tab);
            view.FindControl<Button>("YesButton")!.IsFocused.Should().BeTrue();
        }
        finally { dialog.Close(); }

        void Press(Key key, PhysicalKey physical)
        {
            dialog.KeyPress(key, RawInputModifiers.None, physical, null);
            dialog.KeyRelease(key, RawInputModifiers.None, physical, null);
            Dispatcher.UIThread.RunJobs();
        }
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
        var view = new AdapterLaunchView { DataContext = vm };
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

            await result.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            vm.Agreed.Should().Be(expected);
        }
        finally { dialog.Close(); owner.Close(); }
    }

    // The person is shown the command in full. A tool's reply can end up in a transcript, so it gets the variables' names, and
    // neither their values nor the arguments: either can be a password.
    [AvaloniaFact]
    public void The_person_sees_the_values_and_the_arguments_and_a_tool_is_given_neither()
    {
        var view = new AdapterLaunchView { DataContext = Question(1) };
        var window = new Window { Content = view, SizeToContent = SizeToContent.WidthAndHeight };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            const string argument = "--option-with-a-fairly-long-name-1";
            Texts(view).Should().Contain(text => text.Contains(argument));
            Texts(view).Should().Contain(["API_TOKEN", $"\"{Secret}\"", "GONE", "(removed)"]);

            var tree = JsonSerializer.Serialize(UiAutomationDriver.Dump(window, "Window", 60, interactiveOnly: false));
            tree.Should().Contain("API_TOKEN").And.Contain("GONE").And.NotContain(Secret).And.NotContain(argument);

            foreach (var control in window.GetVisualDescendants().OfType<Control>())
                JsonSerializer.Serialize(UiAutomationDriver.Inspect(control, "Window", window)).Should().NotContain(Secret).And.NotContain(argument);
            var value = view.GetVisualDescendants().OfType<TextBlock>().Single(block => block.Text == $"\"{Secret}\"");
            UiAutomationDriver.Inspect(value, "Window", window).DataContextNote.Should().Contain("may be a secret");
        }
        finally { window.Close(); }
    }
}
