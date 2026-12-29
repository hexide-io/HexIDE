using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using HexIDE.Runtime.BuiltinControls;
using static HexIDE.Runtime.Integration.Tests.Views.UserControlKeyTests;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// Tab and Shift+Tab go round a form's controls and never into its menu, whatever kind of control they start in (#9055, and #7948 for the way round).
/// </summary>
public class MenuAndTabTests
{
    private const string Menu = "Begin VB.Menu mnuFile\nCaption = \"&File\"\nBegin VB.Menu mnuGo\nCaption = \"&Go\"\nEnd\nEnd\n"
        + "Begin VB.Menu mnuHelp\nCaption = \"&Help\"\nEnd\n";

    private static string? Focused(Run run) => run.Window.GetVisualDescendants().OfType<Control>()
        .Where(c => c.IsKeyboardFocusWithin).Select(VBProps.GetName).LastOrDefault(name => !string.IsNullOrEmpty(name));

    [AvaloniaTheory]
    [InlineData("VB.ComboBox", "")]
    [InlineData("VB.ComboBox", "Style = 1")]
    [InlineData("VB.ComboBox", "Style = 2")]
    [InlineData("VB.ListBox", "")]
    [InlineData("VB.TextBox", "")]
    [InlineData("VB.CommandButton", "")]
    [InlineData("VB.CheckBox", "")]
    [InlineData("VB.OptionButton", "")]
    [InlineData("VB.HScrollBar", "")]
    [InlineData("VB.PictureBox", "")]
    public void Neither_goes_into_the_menu(string type, string extra)
    {
        // The bar in the window, on a Mac as well.
        var before = FormNativeMenu.UseSystemMenuBar;
        FormNativeMenu.UseSystemMenuBar = false;
        try
        {
            foreach (var menuFirst in new[] { false, true })
            {
                var blocks = Block(type, "C1", 0, extra: extra) + Block("VB.TextBox", "T2", 1) + Block("VB.CommandButton", "C3", 2);
                using var run = new Run("", blocks: menuFirst ? Menu + blocks : blocks + Menu);
                run.Named("C1").Focus();
                foreach (var expected in new[] { "C3", "T2", "C1", "C3" })
                {
                    run.Key(Key.Tab, KeyModifiers.Shift);
                    Focused(run).Should().Be(expected, "going back, the menu {0}", menuFirst ? "first" : "last");
                }
                foreach (var expected in new[] { "C1", "T2", "C3", "C1" })
                {
                    run.Key(Key.Tab);
                    Focused(run).Should().Be(expected, "going on, the menu {0}", menuFirst ? "first" : "last");
                }
            }
        }
        finally
        {
            FormNativeMenu.UseSystemMenuBar = before;
        }
    }
}
