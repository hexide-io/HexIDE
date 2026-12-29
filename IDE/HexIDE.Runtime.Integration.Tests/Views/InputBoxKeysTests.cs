using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>Enter answers a running program's InputBox with OK and Esc with Cancel, as in VB6. Enter did nothing, so whoever typed an answer needed the mouse (#9123).</summary>
public class InputBoxKeysTests
{
    [AvaloniaTheory]
    [InlineData(Key.Enter, false, "abc")]
    [InlineData(Key.Escape, false, null)]
    [InlineData(Key.Enter, true, null)]
    public async Task Enter_is_OK_and_Esc_is_Cancel(Key key, bool onCancel, string? answer)
    {
        var owner = new Window();
        owner.Show();
        try
        {
            var asked = new StandaloneStandardLib(owner, "").InputBox("prompt", "title", "abc");
            OptionTabStopTests.Pump();
            var window = owner.OwnedWindows.Single();
            if (onCancel)
                window.GetVisualDescendants().OfType<Button>().Single(button => button.IsCancel).Focus();
            var physical = key == Key.Enter ? PhysicalKey.Enter : PhysicalKey.Escape;

            window.KeyPress(key, RawInputModifiers.None, physical, null);
            OptionTabStopTests.Pump();
            // As in a MsgBox, the key counts as it's let go: one that is still down from before must not answer the box.
            asked.IsCompleted.Should().BeFalse();
            window.KeyRelease(key, RawInputModifiers.None, physical, null);
            OptionTabStopTests.Pump();

            asked.IsCompleted.Should().BeTrue();
            (await asked).Should().Be(answer);
        }
        finally
        {
            foreach (var window in owner.OwnedWindows.ToArray())
                window.Close();
            owner.Close();
        }
    }
}
