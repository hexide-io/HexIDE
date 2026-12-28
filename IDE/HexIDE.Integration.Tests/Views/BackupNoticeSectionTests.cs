using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Integration.Tests.Automation;
using HexIDE.Localization;
using HexIDE.Recovery;

namespace HexIDE.Integration.Tests.Views;

/// <summary>The status bar section that says unsaved work isn't being backed up (hexide-io/HexIDE#8591).</summary>
public sealed class BackupNoticeSectionTests : IDisposable
{
    // The section reads its strings from the application's resources, where the active pack puts them.
    private readonly LocalizationService localization = new();
    private readonly BackupHealth health = new();
    private readonly Window window;
    private readonly BackupNoticeSection section;

    public BackupNoticeSectionTests()
    {
        localization.Apply("en");
        section = new BackupNoticeSection(health);
        window = new Window { Content = section };
        window.Show();
        Dispatcher.UIThread.RunJobs();
    }

    public void Dispose()
    {
        window.Close();
        localization.Apply("en");
    }

    [AvaloniaFact]
    public async Task It_shows_the_reason_until_a_backup_succeeds_again()
    {
        section.IsVisible.Should().BeFalse();

        // The writer finds out on its own thread.
        await Task.Run(() => health.Report(new System.IO.IOException("There is not enough space on the disk.")));
        Dispatcher.UIThread.RunJobs();

        section.IsVisible.Should().BeTrue();
        section.Shown.Should().Be("Unsaved work isn't backed up");
        AutomationProperties.GetName(section).Should().Be(section.Shown);
        ToolTip.GetTip(section).Should().BeOfType<string>().Which.Should().Contain("Save often").And.EndWith("There is not enough space on the disk.");
        AutomationProperties.GetHelpText(section).Should().Be((string?)ToolTip.GetTip(section));

        await Task.Run(() => health.Report(null));
        Dispatcher.UIThread.RunJobs();
        section.IsVisible.Should().BeFalse();
    }

    [AvaloniaFact]
    public void It_follows_the_language()
    {
        health.Report(new System.IO.IOException("full"));
        localization.Apply("de");
        Dispatcher.UIThread.RunJobs();

        section.Shown.Should().Be("Nicht gespeicherte Arbeit wird nicht gesichert");
        ToolTip.GetTip(section).Should().BeOfType<string>().Which.Should().StartWith("HexIDE kann die Sicherung").And.EndWith("full");
    }

    [AvaloniaFact]
    public void The_ide_s_status_bar_has_it_and_hides_it_while_all_is_well()
    {
        var main = ToolbarAutomationNameTests.ShowMainView();
        try
        {
            var found = main.GetVisualDescendants().OfType<BackupNoticeSection>().Should().ContainSingle().Which;
            found.IsVisible.Should().BeFalse();
        }
        finally
        {
            main.Close();
        }
    }
}
