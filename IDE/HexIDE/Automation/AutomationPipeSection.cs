using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Threading;
using Classic.Avalonia.Theme;
using Classic.CommonControls;
using HexIDE.Automation.Pipe;
using Serilog;

namespace HexIDE.Automation;

/// <summary>
/// The status bar section that says this IDE can be driven through its automation pipe (#6844; design §3), in every build:
/// <c>Automation · session</c> while it listens, <c>Automation off</c> once stopped or when it didn't start, with the rest on
/// hover. Its context menu holds Stop, which ends automation for the rest of the launch whatever the add-in does.
/// </summary>
/// <remarks>
/// <para>
/// Not the Debug server's section (<see cref="AutomationStatusSection"/>), which reports the HTTP server on
/// <c>--server-port</c> and goes with it (tasks 4.3). This one is core: a distributed build that opted in must say so where
/// its user is looking, because anything running as the user can drive it.
/// </para>
/// <para>Hidden in a launch that didn't opt in, so a distributed build that wasn't asked for automation shows nothing.</para>
/// </remarks>
internal sealed class AutomationPipeSection : Decorator
{
    private readonly AutomationLaunch launch;
    private readonly TextBlock text;
    private readonly MenuItem stop;

    internal AutomationPipeSection(AutomationLaunch launch)
    {
        this.launch = launch;
        Margin = new Thickness(1, 0, 0, 0);
        IsVisible = false;
        AutomationProperties.SetAutomationId(this, "StatusBar.AutomationPipe");

        text = new TextBlock
        {
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0),
            FontSize = 11,
        };
        text.Bind(TextBlock.ForegroundProperty, text.GetResourceObservable(SystemColors.WindowTextBrushKey));

        stop = new MenuItem();
        AutomationProperties.SetAutomationId(stop, "StatusBar.AutomationPipe.Stop");
        stop.Click += (_, _) => Stop();
        // Above the section, not at the pointer: opened from the keyboard or by automation there is no pointer, and the menu
        // would otherwise open at the window's corner.
        ContextMenu = new ContextMenu { Placement = PlacementMode.TopEdgeAlignedLeft, Items = { stop } };

        Child = new ClassicBorderDecorator
        {
            BorderStyle = ClassicBorderStyle.Sunken,
            BorderThickness = new Thickness(1),
            Child = text,
        };
    }

    /// <summary>The context menu's Stop.</summary>
    internal MenuItem StopItem => stop;

    /// <summary>The text the section shows.</summary>
    internal string? Shown => text.Text;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        launch.Changed += OnChanged;
        // The strings are resources, so a language switch arrives as a resource change.
        ResourcesChanged += OnResourcesChanged;
        Refresh();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        launch.Changed -= OnChanged;
        ResourcesChanged -= OnResourcesChanged;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnChanged() => Dispatcher.UIThread.Post(Refresh);

    private void OnResourcesChanged(object? sender, ResourcesChangedEventArgs e) => Refresh();

    private void Refresh()
    {
        var state = launch.State;
        if (state == AutomationLaunchState.NotOptedIn)
        {
            IsVisible = false;
            return;
        }

        IsVisible = true;
        var session = launch.Session ?? "";
        var shown = state == AutomationLaunchState.Listening
            ? Format("Str.StatusBar.Automation.PipeText", session)
            : Text("Str.StatusBar.Automation.PipeOff");
        text.Text = shown;
        AutomationProperties.SetName(this, shown);

        var tip = Tip(state, session);
        ToolTip.SetTip(this, tip);
        AutomationProperties.SetHelpText(this, tip);

        stop.Header = Text("Str.StatusBar.Automation.Stop");
        stop.IsEnabled = state == AutomationLaunchState.Listening;
    }

    /// <summary>What hovering over the section says.</summary>
    internal string Tip() => Tip(launch.State, launch.Session ?? "");

    private string Tip(AutomationLaunchState state, string session)
    {
        var lines = new List<string>();
        switch (state)
        {
            case AutomationLaunchState.Listening:
                lines.Add(Format("Str.StatusBar.Automation.PipeTip.Listening", session));
                lines.Add(launch.IsServing
                    ? Format("Str.StatusBar.Automation.PipeTip.Serving", launch.ConnectionsServed)
                    : Text("Str.StatusBar.Automation.PipeTip.NotServing"));
                lines.Add(Text("Str.StatusBar.Automation.PipeTip.StopHint"));
                break;
            case AutomationLaunchState.Taken:
                lines.Add(Format("Str.StatusBar.Automation.PipeTip.Taken", session));
                break;
            case AutomationLaunchState.Stopped:
                lines.Add(Format("Str.StatusBar.Automation.PipeTip.Stopped", session));
                break;
            default:
                lines.Add(Format("Str.StatusBar.Automation.PipeTip.NotStarted", session));
                break;
        }

        // Which opt-in turned it on (#6844): the setting can be turned on by any program running as the user, so a person
        // who never passed --automation can tell from here why automation is on.
        var route = launch.Route switch
        {
            AutomationRoute.CommandLine => "Str.StatusBar.Automation.PipeTip.RouteFlag",
            AutomationRoute.Setting => "Str.StatusBar.Automation.PipeTip.RouteSetting",
            AutomationRoute.CommandLine | AutomationRoute.Setting => "Str.StatusBar.Automation.PipeTip.RouteBoth",
            _ => null,
        };
        if (route is not null)
            lines.Insert(1, Text(route));

        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>Stop, as the context menu's item does it.</summary>
    internal void Stop()
    {
        Log.Information("Automation for session '{Session}' stopped from the status bar.", launch.Session);
        _ = launch.StopAsync().AsTask().ContinueWith(
            task => Log.Error(task.Exception, "Automation's Stop failed"),
            CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
    }

    private string Text(string key) => this.TryFindResource(key, ActualThemeVariant, out var value) && value is string found
        ? found : key;

    private string Format(string key, params object[] args) =>
        string.Format(CultureInfo.CurrentCulture, Text(key), args);
}
