using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.Dialogs;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// In a made program a box belongs to the active form's window, whoever shows it. Windows gives the keyboard back to the owner as the box closes. A child's box, and
/// any box of a program that starts with Sub Main, belonged to a window that's never shown, and the box over a second form to the first one. No key arrived in the form
/// then until the next click (#9122, measured beside VB6 with real keys, docs/vb6-fidelity-oracle/rgb-qbcolor-and-msgboxs-style.md).
/// </summary>
public class BoxOwnerTests
{
    private sealed class Sink : IDeserializeErrorSink
    {
        public void LogError(string error) => throw new InvalidOperationException(error);
    }

    [AvaloniaTheory]
    [InlineData("a form", "MsgBox \"x\"")]
    [InlineData("an MDI child", "MsgBox \"x\"")]
    [InlineData("an MDI child", "s = InputBox(\"x\")")]
    [InlineData("an MDI child", "Ask")]
    [InlineData("Sub Main", "MsgBox \"x\"")]
    [InlineData("Sub Main", "s = InputBox(\"x\")")]
    [InlineData("Sub Main", "Ask")]
    [InlineData("a second form", "MsgBox \"x\"")]
    [InlineData("a second form", "s = InputBox(\"x\")")]
    [InlineData("a second form", "Ask")]
    public void A_box_belongs_to_the_active_forms_window(string start, string statement)
    {
        List<Window> opened = [];
        using var watch = Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) => opened.Add(window));
        using var cancel = new CancellationTokenSource();
        var run = VBLoader.RunMadeProgram(Program(start, statement), cancel.Token, out _, new DebugController());
        try
        {
            OptionTabStopTests.Pump();
            var box = opened.SelectMany(window => window.GetVisualDescendants().OfType<VBTextBox>()).Single();
            box.Focus();
            OptionTabStopTests.Pump();

            box.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.F9, Source = box });
            OptionTabStopTests.Pump();

            var asked = opened.Single(window => window.Content is MessageBox or InputBox);
            asked.Owner.Should().BeSameAs(TopLevel.GetTopLevel(box));
            asked.Close();
            OptionTabStopTests.Pump();
        }
        finally
        {
            cancel.Cancel();
            OptionTabStopTests.Pump();
        }
        run.IsCompleted.Should().BeTrue();
    }

    // The active form goes just before its box: the box is the other form's then, which is the active one from now on (measured).
    [AvaloniaTheory]
    [InlineData("Me.Hide: MsgBox \"x\"")]
    [InlineData("Unload Me: MsgBox \"x\"")]
    public void A_box_belongs_to_the_form_thats_left(string statement)
    {
        List<Window> opened = [];
        using var watch = Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) => opened.Add(window));
        using var cancel = new CancellationTokenSource();
        var run = VBLoader.RunMadeProgram(Program("a second form", statement), cancel.Token, out var first, new DebugController());
        try
        {
            OptionTabStopTests.Pump();
            var box = opened.SelectMany(window => window.GetVisualDescendants().OfType<VBTextBox>()).Single();

            box.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.F9, Source = box });
            OptionTabStopTests.Pump();

            var asked = opened.Single(window => window.Content is MessageBox);
            asked.Owner.Should().BeSameAs(first);
            asked.Close();
            OptionTabStopTests.Pump();
        }
        finally
        {
            cancel.Cancel();
            OptionTabStopTests.Pump();
        }
        run.IsCompleted.Should().BeTrue();
    }

    private static ProjectDefinition Program(string start, string statement)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var asks = $"Private Sub Text1_KeyDown(KeyCode As Integer, Shift As Integer)\nDim s As String\n{statement}\nEnd Sub\n";
        const string text = "Begin VB.TextBox Text1\nHeight = 315\nLeft = 120\nTop = 120\nWidth = 1500\nEnd\n";
        if (start == "a second form")
        {
            Form("Form1", "VB.Form", "", "Private Sub Form_Load()\nMe.Show\nForm2.Show\nEnd Sub\n");
            Form("Form2", "VB.Form", text, asks);
        }
        else
            Form("Form1", "VB.Form", (start == "an MDI child" ? "MDIChild = -1\n" : "") + text, asks);
        if (start == "an MDI child")
            Form("MDIForm1", "VB.MDIForm", "", "");
        var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
        module.UpdateCode("Public Sub Ask()\r\nMsgBox \"m\"\r\nEnd Sub\r\nPublic Sub Main()\r\nForm1.Show\r\nEnd Sub\r\n");
        project.AddModule(module);
        if (start == "Sub Main")
            project.StartsAtSubMain = true;
        else
            project.StartupForm = project.Forms[0];
        return project;

        void Form(string name, string type, string body, string code) => project.AddForm(new FormDeserializer().Deserialize(project,
            $"VERSION 5.00\nBegin {type} {name}\nClientHeight = 3000\nClientWidth = 4500\n{body}End\nAttribute VB_Name = \"{name}\"\n{code}".ReplaceLineEndings("\r\n"), new Sink())!);
    }
}
