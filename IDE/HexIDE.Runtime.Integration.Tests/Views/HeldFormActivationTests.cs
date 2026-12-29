using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Platform;
using Avalonia.VisualTree;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>Where the keyboard is after a click on a form that a modal one holds, and after Tab in an MDI child. The expectations are VB6's, from real keys and clicks.</summary>
public class HeldFormActivationTests
{
    // Windows gives a window the keyboard at the end of its activation, so what brings the modal form forward has to come after it (#9138).
    [AvaloniaFact]
    public void The_modal_form_comes_forward_once_the_held_forms_activation_is_through()
    {
        var form = new VBFormRuntime();
        var modal = Substitute.For<IFormView>();
        form.HeldBy = modal;
        form.Show();
        OptionTabStopTests.Pump();
        modal.ClearReceivedCalls();

        // The reference assembly hides it.
        ((Action)typeof(IWindowBaseImpl).GetProperty("Activated")!.GetValue(form.PlatformImpl)!)();
        modal.DidNotReceive().ActivateForm();
        OptionTabStopTests.Pump();

        modal.Received(1).ActivateForm();
        form.HeldBy = null;
        form.Close();
    }

    [AvaloniaTheory]
    [InlineData("VB.TextBox", RawInputModifiers.None, "Text1 Text2 Text3 Text1 Text2")]
    [InlineData("VB.TextBox", RawInputModifiers.Shift, "Text1 Text3 Text2 Text1 Text3")]
    [InlineData("VB.ListBox", RawInputModifiers.None, "Text1 Text2 Text3 Text1 Text2")]
    [InlineData("VB.ComboBox", RawInputModifiers.Shift, "Text1 Text3 Text2 Text1 Text3")]
    public void Tab_goes_round_in_an_MDI_child(string last, RawInputModifiers modifiers, string expected)
    {
        var heard = new List<string>();
        var run = MDIChildRuntimeTests.Run("Other.Show\nDoEvents\nOne.Show\nDoEvents", mdiClientWidth: 9000, mdiClientHeight: 6000,
            extraForms: [Form("One", Block("VB.TextBox", "Text1", 0) + Block("VB.TextBox", "Text2", 1) + Block(last, "Text3", 2)), Form("Other", Block("VB.TextBox", "Text9", 0))],
            input: window => Tab(window, 4, modifiers, heard));

        run.Errors.Should().BeEmpty();
        string.Join(" ", heard).Should().Be(expected);
    }

    // It went to the other child's control, without that child's Activate.
    [AvaloniaFact]
    public void Tab_stays_in_an_MDI_child_with_one_control()
    {
        var heard = new List<string>();
        var run = MDIChildRuntimeTests.Run("Other.Show\nDoEvents\nOne.Show\nDoEvents", mdiClientWidth: 9000, mdiClientHeight: 6000,
            extraForms: [Form("One", Block("VB.TextBox", "Text1", 0)), Form("Other", Block("VB.TextBox", "Text9", 0))],
            input: window => Tab(window, 2, RawInputModifiers.None, heard));

        run.Errors.Should().BeEmpty();
        heard.Should().Equal("Text1", "Text1", "Text1");
    }

    private static string Form(string name, string blocks) =>
        $"VERSION 5.00\nBegin VB.Form {name}\nClientHeight = 3000\nClientWidth = 6000\nMDIChild = -1\n{blocks}End\nAttribute VB_Name = \"{name}\"\n";

    private static string Block(string type, string name, int tabIndex) =>
        $"Begin {type} {name}\nHeight = 400\nLeft = {120 + 2000 * tabIndex}\nTabIndex = {tabIndex}\nTop = 120\nWidth = 1800\nEnd\n";

    private static void Tab(Window window, int times, RawInputModifiers modifiers, List<string> heard)
    {
        for (var i = 0; ; i++)
        {
            var at = (window.FocusManager!.GetFocusedElement() as Control)?.GetSelfAndVisualAncestors().OfType<Control>().FirstOrDefault(c => !string.IsNullOrEmpty(VBProps.GetName(c)));
            heard.Add(at is null ? "-" : VBProps.GetName(at)!);
            if (i == times)
                return;
            window.KeyPress(Key.Tab, modifiers, PhysicalKey.None, null);
            window.KeyRelease(Key.Tab, modifiers, PhysicalKey.None, null);
            OptionTabStopTests.Pump();
        }
    }
}
