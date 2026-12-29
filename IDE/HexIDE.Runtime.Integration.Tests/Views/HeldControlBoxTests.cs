using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using MessageBox = HexIDE.Runtime.Dialogs.MessageBox;

namespace HexIDE.Runtime.Integration.Tests.Views;

// VB6 SP6, native and p-code, with a real press (#8932): the oracle's "A box ends the hold". The times here are real, as the fault was a
// control's clock that nobody stopped.
public class HeldControlBoxTests
{
    private sealed class Run : IDisposable
    {
        private readonly IDisposable watch;
        private readonly List<string> errors = [];
        private readonly CancellationTokenSource cancel = new();
        internal readonly List<string> Printed = [];
        internal readonly List<Window> Opened = [];
        internal readonly Window Window;
        internal readonly Control Held;

        internal Run(string kind, string raises, string opens, string also = "")
        {
            var upright = kind is "VB.VScrollBar" or "MSComCtl2.UpDown";
            var project = new ProjectDefinition(VBProjectType.EXE, "P");
            foreach (var name in new[] { "Form1", "Form2" })
                project.AddForm(new FormDeserializer().Deserialize(project, $"""
                    VERSION 5.00
                    Begin VB.Form {name}
                       ClientWidth = 6000
                       ClientHeight = 4000
                    {(name == "Form2" ? "" : $"""
                       Begin {kind} Held1
                          Left = 300
                          Top = 300
                          Width = {(upright ? 255 : 3000)}
                          Height = {(upright ? 3000 : kind.EndsWith("Slider", StringComparison.Ordinal) ? 600 : 255)}
                       End
                    """)}
                    End
                    Attribute VB_Name = "{name}"
                    {(name == "Form2" ? "" : $"""
                    Private Ready As Boolean
                    Private Sub Form_Load()
                       Held1.Max = 100
                       Held1.Value = 50
                       Ready = True
                    End Sub
                    Private Sub Held1_{raises}()
                       If Not Ready Then Exit Sub
                       Debug.Print Held1.Value
                       {opens}
                    End Sub
                    {also}
                    """)}
                    """.ReplaceLineEndings("\r\n"), new UserControlKeyTests.Sink())!);
            watch = Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) =>
            {
                if (window.Content is MessageBox or HexIDE.Runtime.Dialogs.InputBox || Window is { } own && window != own) Opened.Add(window);
            });
            VBDebugConsole.Output += Printed.Add;
            VBWindowContext.Faulted += Faulted;
            VBWindowContext.RunTimeError += Failed;
            VBLoader.RunForm(project.Forms[0], cancel.Token, out var window, null);
            Window = window!;
            Window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            Held = Window.GetVisualDescendants().OfType<Control>().Single(control => control is VBScrollBar or VBFlatScrollBar or VBSlider or VBUpDown);
            Printed.Clear();
        }

        private void Faulted(VBWindowContext _, Exception error) => errors.Add(error.ToString());
        private void Failed(VBWindowContext _, VBRunTimeException error) => errors.Add(error.Message);

        // The far arrow of a bar, the channel of a Slider behind its thumb, and the upper half of an UpDown.
        internal Point Part => Held.TranslatePoint(Held switch
        {
            VBUpDown => new Point(Held.Bounds.Width / 2, Held.Bounds.Height / 4),
            VBSlider => new Point(Held.Bounds.Width - 14, Held.Bounds.Height / 2),
            _ when Held.Bounds.Height > Held.Bounds.Width => new Point(Held.Bounds.Width / 2, Held.Bounds.Height - 6),
            _ => new Point(Held.Bounds.Width - 6, Held.Bounds.Height / 2),
        }, Window)!.Value;

        // The middle, where each thumb is with Value 50 of 100.
        internal Point Thumb => Held.TranslatePoint(new Point(Held.Bounds.Width / 2, Held.Bounds.Height / 2), Window)!.Value;

        internal void Press() { Window.MouseMove(Part); Window.MouseDown(Part, MouseButton.Left); }

        internal static Task Wait(int milliseconds) => Task.Delay(milliseconds, TestContext.Current.CancellationToken);

        internal void Answer()
        {
            var last = Opened[^1];
            if (last.Content is Control box and (MessageBox or HexIDE.Runtime.Dialogs.InputBox))
                box.GetVisualDescendants().OfType<Button>().First().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            else
                ((IFormView)last).Context.UnloadFromCloseBox();
        }

        internal void NothingWrong() => errors.Should().BeEmpty();

        public void Dispose()
        {
            foreach (var window in Opened.ToArray()) window.Close();
            Window.Close();
            cancel.Cancel();
            watch.Dispose();
            VBDebugConsole.Output -= Printed.Add;
            VBWindowContext.Faulted -= Faulted;
            VBWindowContext.RunTimeError -= Failed;
        }
    }

    // Let go over the box, let go over the form, and not let go at all until long after the answer.
    [AvaloniaTheory]
    [InlineData("VB.HScrollBar", "Change", "MsgBox \"box\"", "box")]
    [InlineData("VB.HScrollBar", "Change", "MsgBox \"box\"", "form")]
    [InlineData("VB.HScrollBar", "Change", "MsgBox \"box\"", "never")]
    [InlineData("VB.VScrollBar", "Change", "MsgBox \"box\"", "box")]
    [InlineData("VB.HScrollBar", "Change", "Form2.Show vbModal", "never")]
    [InlineData("MSComCtl2.FlatScrollBar", "Change", "MsgBox \"box\"", "box")]
    [InlineData("MSComCtl2.FlatScrollBar", "Change", "MsgBox \"box\"", "never")]
    [InlineData("MSComctlLib.Slider", "Scroll", "MsgBox \"box\"", "box")]
    [InlineData("MSComctlLib.Slider", "Scroll", "MsgBox \"box\"", "never")]
    [InlineData("MSComCtl2.UpDown", "Change", "MsgBox \"box\"", "box")]
    [InlineData("MSComCtl2.UpDown", "Change", "MsgBox \"box\"", "never")]
    // Reasoned, not measured: Windows gives an InputBox and a common dialog the input the same way.
    [InlineData("VB.HScrollBar", "Change", "Dim s: s = InputBox(\"box\")", "box")]
    [InlineData("MSComCtl2.FlatScrollBar", "Change", "Dim s: s = InputBox(\"box\")", "never")]
    public async Task A_box_that_a_press_opens_is_the_only_one(string kind, string raises, string opens, string letGo)
    {
        using var run = new Run(kind, raises, opens);

        run.Press();
        await Run.Wait(80);
        run.Opened.Should().ContainSingle();
        if (letGo == "box") run.Opened[0].MouseUp(new Point(5, 5), MouseButton.Left);
        else if (letGo == "form") run.Window.MouseUp(run.Part, MouseButton.Left);
        await Run.Wait(700);
        run.Printed.Should().ContainSingle("the hold ends as the box opens");

        run.Answer();
        await Run.Wait(700);
        run.Printed.Should().ContainSingle();
        run.Opened.Should().ContainSingle();

        // It isn't stuck: the next press steps, and opens the next box.
        if (letGo == "never") run.Window.MouseUp(run.Part, MouseButton.Left);
        run.Press();
        await Run.Wait(80);
        run.Printed.Should().HaveCount(2);
        run.Opened.Should().HaveCount(2);
        run.NothingWrong();
    }

    // Dragged, the thumb stays where it is when the box opens, however the pointer goes on and wherever the button is let go. A Slider's
    // and a FlatScrollBar's Change comes as the box opens; the other scroll bars have none.
    [AvaloniaTheory]
    [InlineData("VB.HScrollBar", false)]
    [InlineData("VB.HScrollBar", true)]
    [InlineData("MSComCtl2.FlatScrollBar", false)]
    [InlineData("MSComCtl2.FlatScrollBar", true)]
    [InlineData("MSComctlLib.Slider", false)]
    [InlineData("MSComctlLib.Slider", true)]
    public async Task A_box_that_a_drag_opens_ends_the_drag(string kind, bool overTheBox)
    {
        using var run = new Run(kind, "Scroll", "MsgBox \"box\"", "Private Sub Held1_Change()\nIf Ready Then Debug.Print \"Change\"\nEnd Sub");
        var at = run.Thumb;

        run.Window.MouseMove(at);
        run.Window.MouseDown(at, MouseButton.Left);
        run.Window.MouseMove(at + new Vector(30, 0), RawInputModifiers.LeftMouseButton);
        await Run.Wait(80);
        run.Opened.Should().ContainSingle();
        if (overTheBox) run.Opened[0].MouseUp(new Point(5, 5), MouseButton.Left);
        else run.Window.MouseMove(at + new Vector(50, 0), RawInputModifiers.LeftMouseButton);
        var printed = run.Printed.ToArray();
        printed.Should().HaveCount(kind == "VB.HScrollBar" ? 1 : 2);
        printed.Skip(1).Should().AllBe("Change");

        run.Answer();
        await Run.Wait(80);
        run.Window.MouseMove(at + new Vector(70, 0), overTheBox ? RawInputModifiers.None : RawInputModifiers.LeftMouseButton);
        run.Window.MouseMove(at + new Vector(40, 0), overTheBox ? RawInputModifiers.None : RawInputModifiers.LeftMouseButton);
        if (!overTheBox) run.Window.MouseUp(at + new Vector(40, 0), MouseButton.Left);
        await Run.Wait(80);
        run.Printed.Should().Equal(printed);
        run.Opened.Should().ContainSingle();
        run.NothingWrong();
    }

    // The same with a box that only the second Scroll opens. A Slider's thumb steps through every value to the pointer, and stops at this one.
    [AvaloniaTheory]
    [InlineData("VB.HScrollBar")]
    [InlineData("MSComCtl2.FlatScrollBar")]
    [InlineData("MSComctlLib.Slider")]
    public async Task The_value_a_box_stops_a_drag_at_is_the_last_one_its_Scroll_saw(string kind)
    {
        using var run = new Run(kind, "Scroll", "Static n As Integer: n = n + 1: If n = 2 Then MsgBox \"box\"");
        var at = run.Thumb;

        run.Window.MouseMove(at);
        run.Window.MouseDown(at, MouseButton.Left);
        foreach (var x in new[] { 30, 50, 70 })
            run.Window.MouseMove(at + new Vector(x, 0), RawInputModifiers.LeftMouseButton);
        await Run.Wait(80);

        run.Opened.Should().ContainSingle();
        run.Printed.Should().HaveCount(2);
        var value = run.Held switch { VBScrollBar bar => bar.VbValue, VBFlatScrollBar flat => flat.Value, var slider => (int)((VBSlider)slider).Value };
        run.Printed[^1].Trim().Should().Be(value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        value.Should().BeGreaterThan(50);
        run.NothingWrong();
    }

    // Let go over the UpDown after the answer, its UpClick still comes. Let go while the box is there, there's none.
    [AvaloniaTheory]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    public async Task An_UpDowns_UpClick_comes_with_a_release_after_the_answer(bool overTheBox, int clicks)
    {
        using var run = new Run("MSComCtl2.UpDown", "Change", "MsgBox \"box\"", "Private Sub Held1_UpClick()\nDebug.Print \"UpClick\"\nEnd Sub");

        run.Press();
        await Run.Wait(80);
        if (overTheBox) run.Opened[0].MouseUp(new Point(5, 5), MouseButton.Left);
        run.Answer();
        await Run.Wait(80);
        if (!overTheBox) run.Window.MouseUp(run.Part, MouseButton.Left);
        await Run.Wait(80);

        run.Printed.Count(line => line == "UpClick").Should().Be(clicks);
        run.NothingWrong();
    }

    // The box can come with a later step as well.
    [AvaloniaTheory]
    [InlineData("VB.HScrollBar", "Change")]
    [InlineData("MSComCtl2.FlatScrollBar", "Change")]
    [InlineData("MSComctlLib.Slider", "Scroll")]
    [InlineData("MSComCtl2.UpDown", "Change")]
    public async Task A_box_that_a_repeated_step_opens_ends_the_hold_too(string kind, string raises)
    {
        using var run = new Run(kind, raises, "Static n As Integer: n = n + 1: If n = 2 Then MsgBox \"box\"");

        run.Press();
        await Run.Wait(1300);

        run.Printed.Should().HaveCount(2);
        run.Opened.Should().ContainSingle();
        run.Answer();
        await Run.Wait(700);
        run.Printed.Should().HaveCount(2);
        run.NothingWrong();
    }
}
