using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.Dialogs;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// A Validate that takes its time: at a MsgBox, at a breakpoint, or for good. In VB6 the press waits inside the handler. Here the
/// window goes on taking input meanwhile, so the press has to be kept, and nothing may be left holding the pointer (#7947).
/// </summary>
public class LeavingAControlThatWaitsTests
{
    private const string Asked = "Text1 Validate (active Text1)";

    // VB6 SP6 with real input, native and p-code alike: the button goes down on the control and is let go once the box is up, over
    // it. Once the box is answered the control has its MouseDown and the focus, and never a Click. VB6 then leaves the pointer
    // with four of these six until the next click, which goes to them wherever it is made. HexIDE doesn't: that is no behaviour to
    // copy.
    [AvaloniaTheory]
    [InlineData("TextV", "TextV MouseDown (active TextV); Text1 LostFocus (active TextV); TextV GotFocus (active TextV)")]
    [InlineData("CmdV", "CmdV MouseDown (active CmdV); Text1 LostFocus (active CmdV); CmdV GotFocus (active CmdV)")]
    [InlineData("Check1", "Check1 MouseDown (active Check1); Text1 LostFocus (active Check1); Check1 GotFocus (active Check1)")]
    [InlineData("List1", "List1 MouseDown (active List1); Text1 LostFocus (active List1); List1 GotFocus (active List1)")]
    [InlineData("Picture1", "Picture1 MouseDown (active Picture1); Text1 LostFocus (active Picture1); Picture1 GotFocus (active Picture1)")]
    [InlineData("LabelP", "LabelP MouseDown (active Text1)")]
    public void A_button_let_go_over_the_handlers_box_ends_without_a_Click(string target, string allowed)
    {
        foreach (var cancels in new[] { false, true })
        {
            using var run = new LeavingAControlTests.Form(cancels);
            using var boxes = new Boxes();
            run.Do("call Do_box");
            Down(run, target);
            Log(run).Should().Be(Asked);
            boxes.Open.Should().ContainSingle();
            // A click made while the box is up does nothing, then or later.
            run.Do("click Check1").Should().BeEmpty();

            boxes.Answer();
            Log(run).Should().Be("box done, err 0 (active Text1)" + (cancels ? "" : "; " + allowed));
            AssertTheNextClicksWork(run);
        }
    }

    [AvaloniaTheory]
    [InlineData("tab", "Text1 LostFocus (active TextV); TextV GotFocus (active TextV)")]
    [InlineData("alt V", "CmdV Click; Text1 LostFocus (active CmdV); CmdV GotFocus (active CmdV)")]
    public void A_key_goes_through_once_the_handlers_box_is_answered(string action, string allowed)
    {
        foreach (var cancels in new[] { false, true })
        {
            using var run = new LeavingAControlTests.Form(cancels);
            using var boxes = new Boxes();
            run.Do("call Do_box");
            run.Do(action).Should().Be(Asked);
            run.Printed.Clear();
            boxes.Answer();
            Log(run).Should().Be("box done, err 0 (active Text1)" + (cancels ? "" : "; " + allowed));
            AssertTheNextClicksWork(run);
        }
    }

    // The box is answered from the keyboard with the button still down, and the handler cancels. The release belongs to the press that
    // was refused, wherever it is made.
    [AvaloniaTheory]
    [InlineData("CmdV")]
    [InlineData("TextV")]
    [InlineData("LabelP")]
    public void A_button_held_past_the_box_does_nothing_when_the_move_was_refused(string releasedOver)
    {
        using var run = new LeavingAControlTests.Form(cancels: true);
        using var boxes = new Boxes();
        run.Do("call Do_box");
        Down(run, "TextV");
        boxes.Answer();
        Log(run).Should().Be(Asked + "; box done, err 0 (active Text1)");
        Up(run, releasedOver);
        Log(run).Should().BeEmpty();
        AssertTheNextClicksWork(run);
    }

    // The button is still down on a control the move was refused to, and Tab asks again. The release is still the refused press's.
    [AvaloniaTheory]
    [InlineData("TextV")]
    [InlineData("LabelP")]
    [InlineData("form")]
    public void A_refused_press_stays_refused_though_a_key_asks_before_its_release(string releasedOver)
    {
        using var run = new LeavingAControlTests.Form(cancels: true);
        Down(run, "TextV");
        run.Do("tab").Should().Be(Asked);
        run.Printed.Clear();
        Up(run, releasedOver);
        Log(run).Should().BeEmpty();
        AssertTheNextClicksWork(run);
    }

    // The click has gone through whole once the program goes on, so the next one goes where it's made.
    [AvaloniaTheory]
    [InlineData("TextV")]
    [InlineData("List1")]
    [InlineData("LabelP")]
    public void A_click_that_broke_in_Validate_leaves_nothing_holding_the_pointer(string target)
    {
        var debugger = new DebugController();
        debugger.Reset();
        using var run = new LeavingAControlTests.Form(false, debugger);
        run.Do("call Do_stop");
        Down(run, target);
        Up(run, target);
        debugger.State.Should().Be(DebugState.Paused);
        debugger.Continue();
        OptionTabStopTests.Pump();
        Log(run).Should().Contain($"{target} MouseUp");
        run.Do("click CmdV").Should().Contain("CmdV MouseDown").And.EndWith("CmdV Click; CmdV MouseUp");
        run.Errors.Should().BeEmpty();
    }

    // A click made while a key's Validate is stopped at a breakpoint does nothing, then or once the program goes on.
    [AvaloniaTheory]
    [InlineData(false, false, "CmdV")]
    [InlineData(false, true, "CmdV")]
    [InlineData(true, false, "CmdV")]
    [InlineData(true, true, "CmdV")]
    [InlineData(false, false, "form")]
    [InlineData(true, false, "form")]
    [InlineData(true, true, "form")]
    public void A_click_made_while_a_keys_Validate_waits_does_nothing(bool cancels, bool heldPastIt, string on)
    {
        var debugger = new DebugController();
        debugger.Reset();
        using var run = new LeavingAControlTests.Form(cancels, debugger);
        run.Do("call Do_stop");
        run.Do("tab").Should().Be(Asked);
        debugger.State.Should().Be(DebugState.Paused);
        run.Printed.Clear();
        Down(run, on);
        if (!heldPastIt)
            Up(run, on);
        debugger.Continue();
        OptionTabStopTests.Pump();
        Log(run).Should().Be("stop done, err 0 (active Text1)" + (cancels ? "" : "; Text1 LostFocus (active TextV); TextV GotFocus (active TextV)"));
        if (heldPastIt)
        {
            Up(run, on);
            Log(run).Should().BeEmpty();
        }
        // Two presses in one place are a double click, so another comes between them.
        run.Do("call HoldOff");
        run.Do("click LabelP").Should().EndWith("LabelP MouseUp; LabelP Click");
        AssertTheNextClicksWork(run);
    }

    // At a breakpoint the form still takes input, unlike under a box. What VB6's own IDE makes of a click that broke in Validate
    // isn't measured. Here it goes through once the program goes on.
    [AvaloniaTheory]
    [InlineData(false, true, false)]
    [InlineData(false, true, true)]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)]
    [InlineData(true, true, true)]
    public void A_click_that_breaks_in_Validate_goes_through_when_the_program_does(bool cancels, bool released, bool step)
    {
        var debugger = new DebugController();
        debugger.Reset();
        using var run = new LeavingAControlTests.Form(cancels, debugger);
        run.Do("call Do_stop");
        Down(run, "CmdV");
        if (released)
            Up(run, "CmdV");
        debugger.State.Should().Be(DebugState.Paused);
        Log(run).Should().Be(Asked);
        if (released)
            run.Do("click LabelP").Should().BeEmpty("the program is stopped inside the handler");

        for (var i = 0; step && i < 4 && debugger.State == DebugState.Paused; i++)
        {
            debugger.StepOver();
            OptionTabStopTests.Pump();
        }
        if (debugger.State == DebugState.Paused)
            debugger.Continue();
        OptionTabStopTests.Pump();
        if (!released)
        {
            run.Printed.Should().NotContain("CmdV Click", "the button is still down");
            Up(run, "CmdV");
        }
        Log(run).Should().Be("stop done, err 0 (active Text1)" + (cancels ? ""
            : "; CmdV MouseDown (active CmdV); Text1 LostFocus (active CmdV); CmdV GotFocus (active CmdV); CmdV Click; CmdV MouseUp"));
        AssertTheNextClicksWork(run);
    }

    [AvaloniaTheory]
    [InlineData("end")]
    [InlineData("error")]
    [InlineData("stop")]
    public void A_program_that_ends_inside_Validate_does_nothing_more(string how)
    {
        var debugger = new DebugController();
        debugger.Reset();
        using var run = new LeavingAControlTests.Form(false, debugger);
        run.Do($"call Do_{how}");
        Down(run, "CmdV");
        Up(run, "CmdV");
        if (debugger.State == DebugState.Paused)
            debugger.Stop();
        OptionTabStopTests.Pump();
        Log(run).Should().Be(Asked);
        run.Errors.Where(e => e is not VBRunTimeException).Should().BeEmpty();
    }

    private static void AssertTheNextClicksWork(LeavingAControlTests.Form run)
    {
        run.Do("call HoldOff");
        run.Do("click form").Should().Be("Form MouseDown; Form Click");
        run.Do("click LabelP").Should().EndWith("LabelP MouseUp; LabelP Click");
        run.Do("click CmdV").Should().EndWith("CmdV Click; CmdV MouseUp");
        run.Do("tab").Should().NotBeEmpty();
        run.Errors.Should().BeEmpty();
    }

    private static void Down(LeavingAControlTests.Form run, string target)
    {
        run.Printed.Clear();
        run.Window.MouseDown(run.At(target), MouseButton.Left);
        OptionTabStopTests.Pump();
    }

    private static void Up(LeavingAControlTests.Form run, string target)
    {
        run.Window.MouseUp(run.At(target), MouseButton.Left);
        OptionTabStopTests.Pump();
    }

    private static string Log(LeavingAControlTests.Form run)
    {
        var log = string.Join("; ", run.Printed);
        run.Printed.Clear();
        return log;
    }

    private sealed class Boxes : IDisposable
    {
        private readonly IDisposable watch;
        internal List<Window> Open { get; } = [];

        internal Boxes() => watch = Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) =>
        {
            if (window.Content is MessageBox)
                Open.Add(window);
        });

        internal void Answer()
        {
            ((MessageBox)Open[^1].Content!).GetVisualDescendants().OfType<Button>().Single().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            OptionTabStopTests.Pump();
        }

        public void Dispose()
        {
            foreach (var box in Open)
                box.Close();
            OptionTabStopTests.Pump();
            watch.Dispose();
        }
    }
}
