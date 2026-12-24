using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless.XUnit;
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
