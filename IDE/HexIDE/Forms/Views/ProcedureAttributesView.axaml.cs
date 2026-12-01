using Avalonia.Controls;
using HexIDE.Forms.ViewModels;

namespace HexIDE.Forms.Views;

internal partial class ProcedureAttributesView : UserControl
{
    public ProcedureAttributesView() => InitializeComponent();

    private void MemberNameChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is ComboBox combo && DataContext is ProcedureAttributesViewModel vm && combo.SelectedItem is string name)
        {
            vm.SelectedName = name;
            combo.SetCurrentValue(ComboBox.SelectedItemProperty, vm.SelectedName);
        }
    }
}
