using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Dialogs;
using HexIDE.Integration.Tests.Automation;

namespace HexIDE.Integration.Tests.Views;

public class TaskModalMessageBoxTests
{
    // #8255: disabling the window under the box took the keyboard from the code window, and nothing gave it back.
    [AvaloniaTheory]
    [InlineData("nothing", false, true)]
    [InlineData("nothing", true, true)]
    [InlineData("another took it", true, false)]
    [InlineData("it was hidden", false, false)]
    public async Task The_control_that_had_the_keyboard_has_it_again_after_the_box(string meanwhile, bool awayAsItCloses, bool given)
    {
        var typing = new TextBox();
        var other = new TextBox();
        var backing = new Window();
        Window? ide = null;
        // Windows activates the window under the box at once, as the box closes, while it's still disabled and can't take the
        // keyboard. A headless window is activated later, when Avalonia gives it back by itself. With another program in front,
        // Windows doesn't activate it at all.
        ide = new Window(PopupBoundsTests.ForwardingPlatform<IWindowImpl>.Wrap((method, args) =>
        {
            if (method.Name != "Activate") return method.Invoke(backing.PlatformImpl, args);
            if (!awayAsItCloses) WindowActivationTests.Active(ide!, true);
            return null;
        })) { Content = new StackPanel { Children = { typing, other } } };
        var windows = new List<Window> { ide };
        var desktop = Substitute.For<IClassicDesktopStyleApplicationLifetime>();
        desktop.Windows.Returns(windows);
        desktop.MainWindow.Returns(ide);
        try
        {
            ide.Show();
            typing.Focus().Should().BeTrue();
            var pending = new WindowManager(Substitute.For<ILocalizationService>())
                .TaskModalMessageBox(desktop, "Reset?", null, MessageBoxButtons.Ok, MessageBoxIcon.Warning, ide);
            Dispatcher.UIThread.RunJobs();
            var prompt = ide.OwnedWindows.Single();
            typing.IsFocused.Should().BeFalse("the premise: the box takes the keyboard from the window under it");
            if (meanwhile == "it was hidden") typing.IsVisible = false;
            if (awayAsItCloses) WindowActivationTests.Active(ide, false);
            if (meanwhile == "another took it")
                ide.Activated += (_, _) => other.Focus();

            prompt.GetVisualDescendants().OfType<Button>().Single(b => b.IsVisible && b.Content is not null)
                .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            await pending;
            if (awayAsItCloses) WindowActivationTests.Active(ide, true);
            Dispatcher.UIThread.RunJobs();

            typing.IsFocused.Should().Be(given);
        }
        finally
        {
            foreach (var window in windows.ToArray()) window.Close();
        }
    }

    // #8414: typed at 100 ms a key, the space after the first letter pressed the question's OK, and the run ended.
    [AvaloniaTheory]
    [InlineData(PhysicalKey.Space, 100, MessageBoxResult.Ok)]
    [InlineData(PhysicalKey.Space, 900, MessageBoxResult.Ok)]
    [InlineData(PhysicalKey.Enter, 100, MessageBoxResult.Ok)]
    [InlineData(PhysicalKey.Enter, 900, MessageBoxResult.Ok)]
    [InlineData(PhysicalKey.Escape, 100, MessageBoxResult.Cancel)]
    public void Keys_typed_on_into_the_box_dont_answer_it_and_one_after_a_second_does(PhysicalKey key, int gap, MessageBoxResult expected)
        => Typing((box, answer, wait) =>
        {
            for (var i = 0; i < 20; i++)
            {
                wait(gap);
                Press(box, i % 3 == 0 ? PhysicalKey.X : key);
                answer.IsCompleted.Should().BeFalse();
            }

            wait(1000);
            Press(box, key);
            Dispatcher.UIThread.RunJobs();
            answer.IsCompleted.Should().BeTrue("it was pressed a second after the last");
            answer.Result.Should().Be(expected);
        });

    [AvaloniaTheory]
    [InlineData(PhysicalKey.Space, 1)]
    [InlineData(PhysicalKey.Space, 5)]
    [InlineData(PhysicalKey.Enter, 1)]
    [InlineData(PhysicalKey.Enter, 5)]
    [InlineData(PhysicalKey.Escape, 1)]
    public void A_key_held_down_doesnt_answer_the_box_however_slowly_it_repeats(PhysicalKey key, int repeats) => Typing((box, answer, wait) =>
    {
        wait(100);
        for (var i = 0; i < repeats; i++)
        {
            box.KeyPressQwerty(key, RawInputModifiers.None);
            wait(2000);
        }
        box.KeyReleaseQwerty(key, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        answer.IsCompleted.Should().BeFalse();

        wait(1000);
        Press(box, key);
        Dispatcher.UIThread.RunJobs();
        answer.IsCompleted.Should().BeTrue("it was let go of and pressed again");
    });

    // Somebody who stops to think and types on: the letter is no answer, and nor is what comes right after it.
    [AvaloniaTheory]
    [InlineData(PhysicalKey.X, RawInputModifiers.None)]
    [InlineData(PhysicalKey.X, RawInputModifiers.Shift)]
    [InlineData(PhysicalKey.X, RawInputModifiers.Alt)]
    [InlineData(PhysicalKey.Digit1, RawInputModifiers.None)]
    [InlineData(PhysicalKey.Backspace, RawInputModifiers.None)]
    [InlineData(PhysicalKey.F5, RawInputModifiers.None)]
    public void A_key_that_does_nothing_in_the_box_starts_the_second_anew(PhysicalKey key, RawInputModifiers held) => Typing((box, answer, wait) =>
    {
        wait(3000);
        if (held is RawInputModifiers.Shift)
            box.KeyPressQwerty(PhysicalKey.ShiftLeft, held);
        Press(box, key, held);
        wait(150);
        Press(box, PhysicalKey.Space);
        Dispatcher.UIThread.RunJobs();
        answer.IsCompleted.Should().BeFalse();

        wait(1000);
        Press(box, PhysicalKey.Space);
        Dispatcher.UIThread.RunJobs();
        answer.IsCompleted.Should().BeTrue("it was pressed a second after the last");
    });

    [AvaloniaTheory]
    [InlineData(PhysicalKey.Tab, RawInputModifiers.None)]
    [InlineData(PhysicalKey.Tab, RawInputModifiers.Shift)]
    [InlineData(PhysicalKey.ArrowRight, RawInputModifiers.None)]
    public void After_a_second_moving_to_a_button_and_pressing_it_is_an_answer_at_once(PhysicalKey key, RawInputModifiers held) => Typing((box, answer, wait) =>
    {
        wait(1000);
        if (held is RawInputModifiers.Shift)
            box.KeyPressQwerty(PhysicalKey.ShiftLeft, held);
        Press(box, key, held);
        wait(50);
        Press(box, PhysicalKey.Space);
        Dispatcher.UIThread.RunJobs();
        answer.IsCompleted.Should().BeTrue();
        answer.Result.Should().Be(key == PhysicalKey.Tab ? MessageBoxResult.Cancel : MessageBoxResult.Ok);
    });

    [AvaloniaTheory]
    [InlineData(300, false)]
    [InlineData(1000, true)]
    public void A_button_s_letter_with_Alt_answers_after_a_second(int since, bool answers)
    {
        const string caption = "Str.Dialog.MessageBox.Button.Cancel";
        var resources = Application.Current!.Resources;
        var had = resources.TryGetValue(caption, out var before);
        resources[caption] = "_Quit";
        try
        {
            Typing((box, answer, wait) =>
            {
                wait(since);
                box.KeyPressQwerty(PhysicalKey.AltLeft, RawInputModifiers.Alt);
                // It answers as it goes down, and then there's no box to let go of it in.
                box.KeyPressQwerty(PhysicalKey.Q, RawInputModifiers.Alt);
                Dispatcher.UIThread.RunJobs();
                answer.IsCompleted.Should().Be(answers);
                if (answers)
                    answer.Result.Should().Be(MessageBoxResult.Cancel);
            });
        }
        finally
        {
            if (had) resources[caption] = before;
            else resources.Remove(caption);
        }
    }

    [AvaloniaFact]
    public void The_mouse_answers_the_box_at_once() => Typing((box, answer, _) =>
    {
        var ok = box.GetVisualDescendants().OfType<Button>().First(b => b is { IsVisible: true, Content: not null });
        var at = ok.TranslatePoint(new Point(ok.Bounds.Width / 2, ok.Bounds.Height / 2), box)!.Value;
        box.MouseDown(at, MouseButton.Left);
        box.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        answer.IsCompleted.Should().BeTrue();
        answer.Result.Should().Be(MessageBoxResult.Ok);
    });

    private static void Press(Window box, PhysicalKey key, RawInputModifiers held = RawInputModifiers.None)
    {
        box.KeyPressQwerty(key, held);
        box.KeyReleaseQwerty(key, held);
    }

    // Opens the box the reset question is asked in, and gives the test its answer and a clock to move on.
    private static void Typing(Action<Window, Task<MessageBoxResult>, Action<int>> test)
    {
        long now = 5000;
        var ide = new Window();
        var desktop = Substitute.For<IClassicDesktopStyleApplicationLifetime>();
        desktop.Windows.Returns(new List<Window> { ide });
        desktop.MainWindow.Returns(ide);
        try
        {
            ide.Show();
            var answer = new WindowManager(Substitute.For<ILocalizationService>()) { Milliseconds = () => now }
                .TaskModalMessageBox(desktop, "Reset?", null, MessageBoxButtons.OkCancel, MessageBoxIcon.Warning, ide);
            Dispatcher.UIThread.RunJobs();
            test(ide.OwnedWindows.Single(), answer, ms => now += ms);
        }
        finally
        {
            foreach (var box in ide.OwnedWindows.ToArray()) box.Close();
            ide.Close();
        }
    }

    // #8308: headless windows have no native window, so this pins the question asked there, and a person's keyboard the answer.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_dialog_that_has_just_closed_does_not_hold_its_owner(bool anotherIsOpen)
    {
        var owner = new Window();
        var dialog = new Window();
        var other = new Window();
        try
        {
            owner.Show();
            if (anotherIsOpen) _ = other.ShowDialog(owner);
            _ = dialog.ShowDialog(owner);
            WindowManager.IsUnderADialog(owner).Should().BeTrue();
            bool? stillOwned = null, held = null;
            dialog.Closed += (_, _) => (stillOwned, held) = (owner.OwnedWindows.Contains(dialog), WindowManager.IsUnderADialog(owner));

            dialog.Close();
            Dispatcher.UIThread.RunJobs();

            stillOwned.Should().BeTrue("the premise: it's still listed when what waited for it goes on");
            held.Should().Be(anotherIsOpen);
        }
        finally
        {
            other.Close();
            owner.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(false, MessageBoxResult.Yes)]
    [InlineData(false, MessageBoxResult.No)]
    [InlineData(true, MessageBoxResult.Yes)]
    [InlineData(true, MessageBoxResult.No)]
    public async Task HoldsEveryWindowAndRestoresItsState(bool minimized, MessageBoxResult answer)
    {
        var ide = new Window();
        var form = new Window();
        var disabled = new Window { IsEnabled = false };
        var hidden = new Window();
        var windows = new List<Window> { ide, form, disabled, hidden };
        var desktop = Substitute.For<IClassicDesktopStyleApplicationLifetime>();
        desktop.Windows.Returns(windows);
        desktop.MainWindow.Returns(ide);
        try
        {
            ide.Show();
            form.Show();
            disabled.Show();
            if (minimized) ide.WindowState = WindowState.Minimized;
            var owner = minimized ? form : ide;
            var other = minimized ? ide : form;
            var manager = new WindowManager(Substitute.For<ILocalizationService>());
            var pending = manager.TaskModalMessageBox(desktop, "Reset?", null, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, owner);
            Dispatcher.UIThread.RunJobs();
            var prompt = owner.OwnedWindows.Single();
            windows.Add(prompt);

            pending.IsCompleted.Should().BeFalse();
            other.IsEnabled.Should().BeFalse("the prompt must hold both the IDE and the running program");
            hidden.IsEnabled.Should().BeFalse("hidden windows must stay held if shown under the question");
            disabled.IsEnabled.Should().BeFalse();
            prompt.IsEnabled.Should().BeTrue();
            prompt.Content!.GetType().FullName.Should().Be("HexIDE.Dialogs.MessageBox");
            var box = (MessageBox)prompt.Content!;
            var button = box.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, answer.ToString()));
            button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();

            (await pending).Should().Be(answer);
            other.IsEnabled.Should().BeTrue();
            hidden.IsEnabled.Should().BeTrue();
            disabled.IsEnabled.Should().BeFalse("a pre-existing disabled state must survive the prompt");
        }
        finally
        {
            foreach (var window in windows.ToArray()) window.Close();
        }
    }
}
