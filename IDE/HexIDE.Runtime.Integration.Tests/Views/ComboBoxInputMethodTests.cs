using System.Linq;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using Avalonia.VisualTree;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.BuiltinTypes;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// What an input method types into in a ComboBox (#9219). Avalonia asks the control that it was giving the focus to, and that's the combo itself, though its text has the focus by then.
/// That Korean arrives takes a real input method (docs/vb6-fidelity-oracle/key-events-keydown-keypress-and-keyup.md, sw96).
/// </summary>
public class ComboBoxInputMethodTests
{
    private static TextInputMethodClient? Asked(InputElement element)
    {
        var asked = new TextInputMethodClientRequestedEventArgs { RoutedEvent = InputElement.TextInputMethodClientRequestedEvent };
        element.RaiseEvent(asked);
        return asked.Client;
    }

    [AvaloniaTheory]
    [InlineData(VBComboStyle.DropdownCombo)]
    [InlineData(VBComboStyle.SimpleCombo)]
    public void A_combo_box_with_a_text_answers_for_it(VBComboStyle style)
    {
        var combo = new VBComboBox(style) { Width = 120, Height = 60 };
        var window = new Window { Content = new Canvas { Children = { combo } } };
        window.Show();
        combo.Focus();
        var text = combo.GetVisualDescendants().OfType<TextBox>().Single();
        text.IsFocused.Should().BeTrue();

        Asked(text).Should().NotBeNull();
        Asked(combo).Should().BeSameAs(Asked(text));
        window.Close();
    }

    [AvaloniaFact]
    public void A_list_without_a_text_has_nothing_to_type_into()
    {
        var combo = new VBComboBox(VBComboStyle.DropdownList) { Width = 120, Height = 24 };
        var window = new Window { Content = new Canvas { Children = { combo } } };
        window.Show();
        combo.Focus();
        Asked(combo).Should().BeNull();
        window.Close();
    }
}
