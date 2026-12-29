using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Addins;
using HexIDE.Automation;
using HexIDE.Forms.ViewModels;
using HexIDE.Forms.Views;
using HexIDE.IDE;
using HexIDE.Localization;

namespace HexIDE.Integration.Tests.Views;

/// <summary>The message after the start about add-ins that weren't loaded, as it's drawn (#8628). It opens by itself.</summary>
public class AddinNotLoadedNoticeViewTests
{
    [AvaloniaTheory]
    [InlineData("Enter")]
    [InlineData("Space")]
    [InlineData("Escape")]
    public void A_key_pressed_as_it_opens_does_nothing_and_later_it_closes_it(string key) => WithNotice(1, (window, notice) =>
    {
        var answers = new List<bool>();
        notice.CloseRequested += answers.Add;
        var view = window.GetVisualDescendants().OfType<AddinNotLoadedNotice>().Single();

        view.TimeToRead = TimeSpan.FromMinutes(1);
        UiAutomationDriver.PressKey(window, key, null);
        Dispatcher.UIThread.RunJobs();
        answers.Should().BeEmpty("the key was meant for another window, and nobody has read this yet");

        view.TimeToRead = TimeSpan.Zero;
        UiAutomationDriver.PressKey(window, key, null).Success.Should().BeTrue();
        Dispatcher.UIThread.RunJobs();
        answers.Should().Equal([false], "Close is the default and the cancel, and Open Options is neither");
    });

    // It can wait behind another question of the start. The time counts from when that one is gone.
    [AvaloniaFact]
    public void Coming_to_the_front_starts_the_time_again() => WithNotice(1, (window, notice) =>
    {
        var answers = new List<bool>();
        notice.CloseRequested += answers.Add;
        var view = window.GetVisualDescendants().OfType<AddinNotLoadedNotice>().Single();
        view.TimeToRead = TimeSpan.FromSeconds(1);
        var other = new Window { Width = 100, Height = 100 };
        other.Show();
        Dispatcher.UIThread.RunJobs();
        Thread.Sleep(1100);
        other.Close();
        window.Activate();
        Dispatcher.UIThread.RunJobs();

        UiAutomationDriver.PressKey(window, "Enter", null);
        Dispatcher.UIThread.RunJobs();

        answers.Should().BeEmpty();
    });

    [AvaloniaFact]
    public void With_many_add_ins_the_list_scrolls_and_the_buttons_stay_in_the_window() => WithNotice(30, (window, _) =>
    {
        window.GetVisualDescendants().OfType<TextBlock>().Count(text => text.Text?.StartsWith("Probe ", StringComparison.Ordinal) == true)
            .Should().Be(30);
        window.Bounds.Height.Should().BeLessThan(600);
        var buttons = window.GetVisualDescendants().OfType<Button>().Where(button => button.Command is not null && button.Content is string).ToList();
        buttons.Should().HaveCount(2);
        foreach (var button in buttons)
            button.TranslatePoint(new Point(0, button.Bounds.Height), window)!.Value.Y.Should().BeLessThanOrEqualTo(window.ClientSize.Height);
    });

    private static void WithNotice(int count, Action<Window, AddinNotLoadedNoticeViewModel> check)
    {
        var notice = new AddinNotLoadedNoticeViewModel([.. Enumerable.Range(1, count).Select(number =>
            (new AddinInfo("probe" + number, "Probe " + number, "", "1", ""), AddinStatus.Untrusted))], new LocalizationService());
        var window = new WindowManager(Substitute.For<ILocalizationService>()).MakeDialogWindow("Add-ins", new AddinNotLoadedNotice { DataContext = notice });
        ContainerRuntimeHarness.MergeAppResources(window);
        using (var strings = AssetLoader.Open(new Uri("avares://HexIDE/Localization/Packs/en.json")))
            foreach (var (name, value) in JsonSerializer.Deserialize(strings, LocalizationJsonContext.Default.LanguagePackRecord)!.Strings!)
                window.Resources[name] = value;
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            check(window, notice);
        }
        finally { window.Close(); }
    }
}
