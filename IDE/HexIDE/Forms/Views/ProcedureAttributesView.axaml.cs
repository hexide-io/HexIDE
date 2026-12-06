using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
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
        if (e.Key == Key.Enter
            && e.KeyModifiers == (Application.Current?.PlatformSettings?.HotkeyConfiguration.CommandModifiers ?? KeyModifiers.Control))
        {
            base.OnTextInput(new TextInputEventArgs { Text = "\r\n" });
            e.Handled = true;
            return;
        }

        // AcceptsReturn keeps all clipboard lines. Leave Enter to the dialog's default button.
        if (e.Key != Key.Enter)
            base.OnKeyDown(e);
    }
}

internal sealed class ProcedureAttributesCheckBox : CheckBox
{
    protected override Type StyleKeyOverride => typeof(CheckBox);

    protected override void OnAccessKey(RoutedEventArgs e)
    {
        Focus(NavigationMethod.Tab);
        base.OnAccessKey(e);
    }
}
