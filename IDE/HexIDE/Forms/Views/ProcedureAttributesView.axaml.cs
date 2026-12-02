using Avalonia.Controls;
using Avalonia.Input;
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

internal sealed class ProcedureDescriptionBox : TextBox
{
    protected override Type StyleKeyOverride => typeof(TextBox);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        // AcceptsReturn keeps all clipboard lines. Leave Enter to the dialog's default button.
        if (e.Key != Key.Enter)
            base.OnKeyDown(e);
    }
}
