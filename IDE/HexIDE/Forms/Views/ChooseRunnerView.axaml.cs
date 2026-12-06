using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace HexIDE.Forms.Views;

internal partial class ChooseRunnerView : UserControl
{
    public ChooseRunnerView() => InitializeComponent();

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        RunnerList.Focus(NavigationMethod.Tab);
    }
}
