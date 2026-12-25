using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Classic.CommonControls;

namespace HexIDE.Basic.Look;

/// <summary>
/// Draws all that a part holds in the colour of its text, for as long as it's set: its icons, and what its view draws in grey. Their
/// own colours are made for the core look's pale rows, and can't be read on a solid highlight. And a disabled button's text is grey
/// here, where nothing would show that a button holding only an icon is disabled.
/// </summary>
/// <remarks>A template sets it. A look's setters may name only what draws the control itself.</remarks>
internal sealed class Ink
{
    // What views name for an icon (Themes/IconGeometry.axaml), and for greyed text.
    private static readonly object[] Keys = ["IconInk", "IconRun", "IconStop", "IconBreak", SystemColors.GrayTextBrushKey];

    public static readonly AttachedProperty<bool> IsOfTextProperty = AvaloniaProperty.RegisterAttached<Ink, ContentPresenter, bool>("IsOfText");

    static Ink() => IsOfTextProperty.Changed.AddClassHandler<ContentPresenter>((part, change) =>
    {
        part.PropertyChanged -= Follow;
        if (change.GetNewValue<bool>())
            part.PropertyChanged += Follow;
        Draw(part);
    });

    public static bool GetIsOfText(ContentPresenter part) => part.GetValue(IsOfTextProperty);

    public static void SetIsOfText(ContentPresenter part, bool value) => part.SetValue(IsOfTextProperty, value);

    private static void Follow(object? sender, AvaloniaPropertyChangedEventArgs change)
    {
        if (change.Property == ContentPresenter.ForegroundProperty || change.Property == ContentPresenter.ChildProperty)
            Draw((ContentPresenter)sender!);
    }

    private static void Draw(ContentPresenter part)
    {
        var colours = new ResourceDictionary();
        if (GetIsOfText(part))
        {
            foreach (var key in Keys)
                colours[key] = part.Foreground;
        }
        part.Resources = colours;
        // A new colour is announced to a control's logical children, and what a presenter shows is its control's, not its own.
        (part.Child as IResourceHost)?.NotifyHostedResourcesChanged(ResourcesChangedEventArgs.Create());
    }
}
