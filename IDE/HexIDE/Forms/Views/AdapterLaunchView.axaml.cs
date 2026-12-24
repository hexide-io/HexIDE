using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace HexIDE.Forms.Views;

internal partial class AdapterLaunchView : UserControl
{
    public AdapterLaunchView() => InitializeComponent();

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        NoButton.Focus(NavigationMethod.Tab);
    }
}
