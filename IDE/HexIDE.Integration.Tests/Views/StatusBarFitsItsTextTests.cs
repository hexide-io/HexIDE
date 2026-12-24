using System;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AwesomeAssertions.Execution;
using HexIDE.Automation;
using HexIDE.Integration.Tests.Automation;
using HexIDE.Keymaps;
using HexIDE.Addins;
using HexIDE.Automation.Pipe;
using HexIDE.Localization;

namespace HexIDE.Integration.Tests.Views;

/// <summary>
/// Guards hexide-io/HexIDE#960: the status bar's position and INS/OVR cells hold their whole text in any language.
/// </summary>
/// <remarks>
/// Both cells had fixed widths sized for English, so a longer translation was cut off at the cell's edge. The
/// longest shipped labels (Urdu's overtype, Indonesian's, Hindi's) were never seen on screen, and Pseudo's INS
/// showed the cut. The cells now grow to their text, and the message cell beside them gives way, as it trims.
/// The text is set directly because the view has no view model here; the layout is what is under test.
/// </remarks>
public class StatusBarFitsItsTextTests
{
    [AvaloniaFact]
    public void A_long_label_widens_its_cell_instead_of_being_cut_off()
    {
        var window = ToolbarAutomationNameTests.ShowMainView();
        try
        {
            var statusBar = window.GetVisualDescendants().OfType<Control>()
                .Single(c => Avalonia.Automation.AutomationProperties.GetAutomationId(c) == "StatusBar");
            // What shows: the automation server's section shows only while the server listens, which it does not here (#2451).
            var labels = statusBar.GetVisualDescendants().OfType<TextBlock>().Where(l => l.IsEffectivelyVisible).ToList();
            labels.Should().HaveCount(3, "the status bar holds the message, the caret's position and INS/OVR");

            // The message cell trims by design; the other two must show all of what they are given.
            foreach (var label in labels.Where(l => l.TextTrimming == TextTrimming.None))
                label.Text = "⟦Ŀóñĝ łábéł ŵíţħ ŕóóm ţó ŝpáŕé⟧";
            Dispatcher.UIThread.RunJobs();

            foreach (var label in labels.Where(l => l.TextTrimming == TextTrimming.None))
            {
                var probe = new TextBlock { Text = label.Text, FontSize = label.FontSize, FontFamily = label.FontFamily };
                probe.Measure(Size.Infinity);
                label.Bounds.Width.Should().BeGreaterThanOrEqualTo(probe.DesiredSize.Width - 0.5,
                    "a cell narrower than its text cuts the end off, which a translation longer than English hits");
            }
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
#if DEBUG
    [InlineData(true)]
#endif
    public void Retired_shortcut_notices_fit_at_800_dips_in_every_shipped_pack(bool showAutomation)
    {
        // Use the longest F-key gesture. A key name such as MediaPlayPause can extend beyond that budget.
        const string gesture = "Ctrl+Shift+Alt+F12";
        var window = new Window { Width = 800, Height = 600 };
        window.SetRenderScaling(1.5);
        ToolbarAutomationNameTests.ShowMainView(window);
        try
        {
            window.ClientSize.Width.Should().Be(800);
            window.RenderScaling.Should().Be(1.5);
            var statusBar = window.GetVisualDescendants().OfType<Control>()
                .Single(c => Avalonia.Automation.AutomationProperties.GetAutomationId(c) == "StatusBar");
            var labels = statusBar.GetVisualDescendants().OfType<TextBlock>().Where(l => l.IsEffectivelyVisible).ToList();
            var message = labels.Single(l => l.TextTrimming == TextTrimming.CharacterEllipsis);
#if DEBUG
            var automation = statusBar.GetVisualDescendants().OfType<AutomationStatusSection>().Single();
            if (showAutomation)
            {
                AutomationServerStatus.Current.Listening(5140, "keymap-review", "build");
                Dispatcher.UIThread.RunJobs();
            }
            automation.IsEffectivelyVisible.Should().Be(showAutomation);
#endif
            var localization = new LocalizationService();
            var regionalPacks = LanguageManifest.Regions.Values.SelectMany(regions => regions).Select(region => region.Id)
                .Where(id => AssetLoader.Exists(new Uri($"avares://HexIDE/Localization/Packs/{id}.json")));
            var packIds = LanguageManifest.Packs.Select(pack => pack.Id).Concat(regionalPacks);

            using var assertions = new AssertionScope();
            foreach (var id in packIds)
            {
                string Text(string key) => localization.GetStringFrom(id, key);
                statusBar.FlowDirection = LanguageManifest.Packs.Any(pack => pack.Id == id && pack.Direction == "rtl")
                    ? FlowDirection.RightToLeft
                    : FlowDirection.LeftToRight;
                labels[0].Text = Text("Str.StatusBar.Overtype");
                labels[1].Text = string.Format(Text("Str.StatusBar.LineColumn"), 999, 99);
                if (showAutomation)
                    window.Resources["Str.StatusBar.Automation.TextSession"] = Text("Str.StatusBar.Automation.TextSession");
                var format = CompositeFormat.Parse(Text("Str.StatusBar.KeyBindingRetired"));
                format.MinimumArgumentCount.Should().Be(2, "pack {0} formats the shortcut and where its action lives", id);
                if (format.MinimumArgumentCount != 2)
                    continue;

                // Measure both places in the message cell. The longer one depends on the pack and its glyphs.
                foreach (var command in new[]
                         {
                             nameof(ApplicationCommands.OpenMakeWithCommand),
                             nameof(ApplicationCommands.OpenStartOnceWithCommand),
                         })
                {
                    var where = CommandDisplayNames.MenuLocation(command, Text);
                    message.Text = string.Format(CultureInfo.InvariantCulture, format, gesture, where);
                    window.UpdateLayout();

                    message.Text.Should().Contain(gesture, "pack {0} names the shortcut", id)
                        .And.Contain(where, "pack {0} names where its action lives", id);
                    message.TextLayout.TextLines.Single().HasCollapsed.Should().BeFalse(
                        "pack {0} should show the whole notice at 800 DIPs (automation indicator visible: {1}): {2}",
                        id, showAutomation, message.Text);
                }
            }
        }
        finally
        {
#if DEBUG
            if (showAutomation) AutomationServerStatus.Current.Reset();
#endif
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(false, null)]
    [InlineData(true, null)]
    [InlineData(false, AutomationEndpoint.DefaultSession)]
    [InlineData(false, "run-notices")]
    public void Each_F5_notice_fits_at_800_DIPs_in_every_shipped_pack(bool debugIndicator, string? pipeSession)
    {
        var window = new Window { Width = 800, Height = 600 };
        window.SetRenderScaling(1.5);
        var automation = AutomationServerStatus.Current;
        try
        {
            ToolbarAutomationNameTests.ShowMainView(window);
            // Without the dock's view model, the main panel sizes to the toolbars. Give the status bar the full client width.
            ((Panel)((MainView)window.Content!).Content!).HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch;
            if (debugIndicator)
                automation.Listening(5140, "run-notices", "");

            var statusBar = window.GetVisualDescendants().OfType<Control>()
                .Single(c => Avalonia.Automation.AutomationProperties.GetAutomationId(c) == "StatusBar");
            var panel = (DockPanel)statusBar.GetVisualChildren().Single();
            var pipe = panel.Children.OfType<AutomationPipeSection>().Single();
            if (pipeSession is not null)
            {
                // Measure the real section with a listening launch's state, without claiming a shared pipe name.
                var launch = new AutomationLaunch(new AutomationGrants(RegistrationGrants.All, _ => { }));
                const BindingFlags properties = BindingFlags.Instance | BindingFlags.NonPublic;
                typeof(AutomationLaunch).GetProperty(nameof(AutomationLaunch.State), properties)!
                    .SetValue(launch, AutomationLaunchState.Listening);
                typeof(AutomationLaunch).GetProperty(nameof(AutomationLaunch.Session), properties)!
                    .SetValue(launch, pipeSession);
                var section = new AutomationPipeSection(launch);
                DockPanel.SetDock(section, DockPanel.GetDock(pipe));
                panel.Children[panel.Children.IndexOf(pipe)] = section;
                pipe = section;
            }
            Dispatcher.UIThread.RunJobs();

            window.ClientSize.Width.Should().Be(800);
            window.RenderScaling.Should().Be(1.5);
            statusBar.Bounds.Width.Should().BeApproximately(800, 1);
            statusBar.GetVisualDescendants().OfType<AutomationStatusSection>().Single()
                .IsEffectivelyVisible.Should().Be(debugIndicator);
            pipe.IsEffectivelyVisible.Should().Be(pipeSession is not null);
            var message = panel.Children[^1].GetVisualDescendants().OfType<TextBlock>().Single();
            var insert = panel.Children[0].GetVisualDescendants().OfType<TextBlock>().Single();
            var position = panel.Children[1].GetVisualDescendants().OfType<TextBlock>().Single();
            var localization = new LocalizationService();
            var clipped = new List<string>();
            var ids = LanguageManifest.Packs.Select(p => p.Id)
                .Concat(LanguageManifest.Regions.Values.SelectMany(regions => regions.Select(r => r.Id)));
            foreach (var id in ids)
            {
                localization.TryResolveMap(id, out var strings, out var direction).Should().BeTrue(id);
                window.FlowDirection = direction == "rtl" ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
                insert.Text = strings["Str.StatusBar.Insert"];
                position.Text = string.Format(strings["Str.StatusBar.LineColumn"], 999, 99);
                window.Resources["Str.StatusBar.Automation.TextSession"] = strings["Str.StatusBar.Automation.TextSession"];
                if (pipeSession is not null)
                {
                    var caption = strings["Str.StatusBar.Automation.PipeText"];
                    window.Resources["Str.StatusBar.Automation.PipeText"] = caption;
                    pipe.Shown.Should().Be(string.Format(caption, pipeSession), id);
                }
                foreach (var (key, argument) in new[] { ("ProfileRunnerUnavailable", "probe.missing/Gone"), ("Default", "Debug") })
                {
                    message.Text = string.Format(strings["Str.Debug.RunWith." + key], argument);
                    message.Text.Should().Contain(argument);
                    Dispatcher.UIThread.RunJobs();
                    var probe = new TextBlock
                    {
                        Text = message.Text, FontSize = message.FontSize, FontFamily = message.FontFamily,
                        FlowDirection = message.FlowDirection,
                    };
                    probe.Measure(Size.Infinity);
                    if (message.Bounds.Width < probe.DesiredSize.Width - 0.5)
                        clipped.Add($"{id} {key}: {probe.DesiredSize.Width:0.0} DIPs in {message.Bounds.Width:0.0} DIPs");
                }
            }

            string.Join(Environment.NewLine, clipped).Should().BeEmpty("each F5 notice must fit on its own (#7706)");
        }
        finally
        {
            window.Close();
            automation.Reset();
        }
    }
}
