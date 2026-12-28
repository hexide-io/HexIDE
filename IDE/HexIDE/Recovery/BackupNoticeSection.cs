using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using Classic.CommonControls;
using HexIDE.Chrome;

namespace HexIDE.Recovery;

/// <summary>
/// The status bar section that says unsaved work isn't being backed up, with the reason on hover (hexide-io/HexIDE#8591). It's
/// there until a backup succeeds again. A section and not a message, since the next message would replace it, and not a box,
/// since it comes while somebody is typing.
/// </summary>
internal sealed class BackupNoticeSection : Decorator
{
    private readonly BackupHealth health;
    private readonly TextBlock text;

    internal BackupNoticeSection(BackupHealth health)
    {
        this.health = health;
        Margin = new Thickness(1, 0, 0, 0);
        IsVisible = false;
        AutomationProperties.SetAutomationId(this, "StatusBar.Backup");
        // Read out as it appears: nobody looks for it.
        AutomationProperties.SetLiveSetting(this, AutomationLiveSetting.Polite);

        text = new TextBlock
        {
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0),
            FontSize = 11,
        };
        text.Bind(TextBlock.ForegroundProperty, text.GetResourceObservable(SystemColors.WindowTextBrushKey));
        Child = new Bevel { Shape = BevelShape.ThinSunken, BorderThickness = new Thickness(1), Child = text };
    }

    /// <summary>The text the section shows.</summary>
    internal string? Shown => text.Text;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        health.Changed += OnChanged;
        // The strings are resources, so a language switch arrives as a resource change.
        ResourcesChanged += OnResourcesChanged;
        Refresh();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        health.Changed -= OnChanged;
        ResourcesChanged -= OnResourcesChanged;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnChanged() => Dispatcher.UIThread.Post(Refresh);

    private void OnResourcesChanged(object? sender, ResourcesChangedEventArgs e) => Refresh();

    private void Refresh()
    {
        if (health.Problem is not { } problem)
        {
            IsVisible = false;
            return;
        }
        text.Text = Text("Str.StatusBar.Backup.Failed");
        AutomationProperties.SetName(this, text.Text);
        var tip = string.Format(CultureInfo.CurrentCulture, Text("Str.StatusBar.Backup.Tip"), problem);
        ToolTip.SetTip(this, tip);
        AutomationProperties.SetHelpText(this, tip);
        IsVisible = true;
    }

    private string Text(string key) => this.TryFindResource(key, ActualThemeVariant, out var value) && value is string found
        ? found : key;
}
