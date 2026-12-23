using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using HexIDE.Runtime.BuiltinControls;

namespace HexIDE.Runtime.Integration.Tests.Views;

// Enter and Escape in an open menu, on a form with a Default and a Cancel button (#8065). VB6 SP6, native and p-code, with real keys:
// docs/vb6-fidelity-oracle/a-menu-and-the-default-button.md.
public sealed class MenuDefaultButtonTests : IDisposable
{
    // The menu rows drive the in-window menu bar, which isn't the live one on macOS (as RuntimeMenuFocusTests has it, #7460).
    private readonly bool systemMenuBar = FormNativeMenu.UseSystemMenuBar;

    public MenuDefaultButtonTests() => FormNativeMenu.UseSystemMenuBar = false;

    public void Dispose() => FormNativeMenu.UseSystemMenuBar = systemMenuBar;

    private const string Form = """
        VERSION 5.00
        Begin VB.Form Form1
           ClientHeight = 3000
           ClientWidth = 6000
           ScaleHeight = 3000
           ScaleWidth = 6000
           Begin VB.TextBox Text1
              Height = 420
              Left = 120
              TabIndex = 0
              Top = 1000
              Width = 1200
           End
           Begin VB.CommandButton CmdOK
              Default = -1  'True
              Height = 420
              Left = 1440
              TabIndex = 1
              Top = 1000
              Width = 1200
           End
           Begin VB.CommandButton CmdCancel
              Cancel = -1  'True
              Height = 420
              Left = 2760
              TabIndex = 2
              Top = 1000
              Width = 1200
           End
           Begin VB.Menu mnuTop
              Caption = "&Menu"
              Begin VB.Menu mnuDo
                 Caption = "&Do it"
              End
              Begin VB.Menu mnuSub
                 Caption = "&Sub"
                 Begin VB.Menu mnuEach
                    Caption = "&Each"
                 End
              End
           End
        End
        Attribute VB_Name = "Form1"
        Private Sub mnuDo_Click()
            Debug.Print "mnuDo"
        End Sub
        Private Sub mnuEach_Click()
            Debug.Print "mnuEach"
        End Sub
        Private Sub CmdOK_Click()
            Debug.Print "OK"
        End Sub
        Private Sub CmdCancel_Click()
            Debug.Print "Cancel"
        End Sub

        """;

    [AvaloniaTheory]
    [InlineData("mnuDo", PhysicalKey.Enter)]
    [InlineData("mnuEach", PhysicalKey.ArrowDown, PhysicalKey.Enter, PhysicalKey.Enter)]
    [InlineData("", PhysicalKey.Escape, PhysicalKey.Escape)]
    [InlineData("OK", PhysicalKey.Escape, PhysicalKey.Escape, PhysicalKey.Enter)]
    [InlineData("Cancel", PhysicalKey.Escape, PhysicalKey.Escape, PhysicalKey.Escape)]
    public void A_menu_opened_by_its_letter_has_Enter_and_Escape(string clicked, params PhysicalKey[] keys)
    {
        using var run = OptionTabStopTests.Start(Form);
        run.Window.KeyPressQwerty(PhysicalKey.M, RawInputModifiers.Alt);
        OptionTabStopTests.Pump();
        foreach (var key in keys)
            run.Press(key);
        run.Printed.Should().Equal(clicked.Length == 0 ? [] : [clicked]);
        run.Window.GetVisualDescendants().OfType<Menu>().Single().IsOpen.Should().BeFalse();
        run.Errors.Should().BeEmpty();
    }

    // The first Escape closes the popup and leaves the bar with the keys, so Enter opens it again.
    [AvaloniaTheory]
    [InlineData("mnuDo", PhysicalKey.ArrowDown, PhysicalKey.Enter)]
    [InlineData("", PhysicalKey.Escape, PhysicalKey.Escape)]
    [InlineData("", PhysicalKey.Escape, PhysicalKey.Enter, PhysicalKey.Escape, PhysicalKey.Escape)]
    [InlineData("OK", PhysicalKey.Escape, PhysicalKey.Escape, PhysicalKey.Enter)]
    [InlineData("Cancel", PhysicalKey.Escape, PhysicalKey.Escape, PhysicalKey.Escape)]
    public void A_menu_opened_by_mouse_has_them_too(string clicked, params PhysicalKey[] keys)
    {
        using var run = OptionTabStopTests.Start(Form);
        run.Window.UpdateLayout();
        var top = run.Window.GetVisualDescendants().OfType<VBMenu>().First();
        var point = top.TranslatePoint(new Point(8, 8), run.Window)!.Value;
        run.Window.MouseDown(point, MouseButton.Left);
        OptionTabStopTests.Pump();
        run.Window.MouseUp(point, MouseButton.Left);
        OptionTabStopTests.Pump();
        foreach (var key in keys)
            run.Press(key);
        run.Printed.Should().Equal(clicked.Length == 0 ? [] : [clicked]);
        run.Window.GetVisualDescendants().OfType<Menu>().Single().IsOpen.Should().BeFalse();
        run.Errors.Should().BeEmpty();
    }
}
