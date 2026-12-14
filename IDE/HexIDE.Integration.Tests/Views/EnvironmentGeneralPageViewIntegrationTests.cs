using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using HexIDE.Forms.ViewModels.Options;
using HexIDE.Forms.Views.Options;
using HexIDE.IDE;
using NSubstitute;

namespace HexIDE.Integration.Tests.Views;

public class EnvironmentGeneralPageViewIntegrationTests
{
    [AvaloniaFact]
    public void Page_RendersBothGroups_AndLoadsReloadSetting()
    {
        var settings = Substitute.For<ISettingsService>();
        settings.ReloadFilesChangedOutsideIde.Returns(true);

        var vm = new EnvironmentGeneralPageViewModel(settings);
        var view = new EnvironmentGeneralPageView { DataContext = vm };

        view.Measure(new Size(420, 300));
        view.Arrange(new Rect(0, 0, 420, 300));

        view.Should().BeAssignableTo<UserControl>();
        view.IsMeasureValid.Should().BeTrue();
        view.IsArrangeValid.Should().BeTrue();
        vm.ReloadFilesChangedOutsideIde.Should().BeTrue(); // loaded from settings
    }

    [AvaloniaFact]
    public void SaveToSettings_PersistsReloadToggle()
    {
        var settings = Substitute.For<ISettingsService>();
        settings.ReloadFilesChangedOutsideIde.Returns(false);
        var vm = new EnvironmentGeneralPageViewModel(settings);

        vm.ReloadFilesChangedOutsideIde = true;
        vm.SaveToSettings();

        settings.Received().ReloadFilesChangedOutsideIde = true;
    }

    // #6844: the setting loads, saves and restores to off, and the page says what it risks beside it.
    [AvaloniaFact]
    public void Start_automation_loads_saves_restores_to_off_and_states_its_risk()
    {
        var localization = new HexIDE.Localization.LocalizationService();
        localization.Apply("en");
        var settings = Substitute.For<ISettingsService>();
        settings.StartAutomation.Returns(true);
        var vm = new EnvironmentGeneralPageViewModel(settings);
        var view = new EnvironmentGeneralPageView { DataContext = vm };
        var window = new Window { Content = view };
        window.Show();
        try
        {
            vm.StartAutomation.Should().BeTrue("it loads from the settings");
            var box = view.FindControl<CheckBox>("StartAutomation")!;
            box.IsChecked.Should().BeTrue();
            box.Content.Should().Be("Start automation, so agents can drive the IDE");
            view.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text)
                .Should().Contain("Takes effect at the next start. Any program running as you can turn this on for the next launch.");

            vm.StartAutomation = false;
            vm.SaveToSettings();
            settings.Received().StartAutomation = false;

            vm.StartAutomation = true;
            vm.RestoreDefaults();
            vm.StartAutomation.Should().BeFalse("its default is off");
        }
        finally { window.Close(); }
    }
}
