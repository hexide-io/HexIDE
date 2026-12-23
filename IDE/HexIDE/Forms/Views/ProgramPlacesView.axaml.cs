using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace HexIDE.Forms.Views;

internal partial class ProgramPlacesView : UserControl
{
    public ProgramPlacesView() => InitializeComponent();

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        NoButton.Focus(NavigationMethod.Tab);
    }
}
