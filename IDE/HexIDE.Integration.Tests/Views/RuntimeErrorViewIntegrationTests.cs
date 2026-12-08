using System.Linq;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using HexIDE.Automation;
using HexIDE.IDE;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using HexIDE.Forms.ViewModels;
using HexIDE.Forms.Views;

namespace HexIDE.Integration.Tests.Views;

/// <summary>
/// The runtime-error dialog offers only the choices its view model allows (hexide-io/HexIDE#594).
///
/// <para>
/// Each button's command is a view-model method, and Avalonia consults <c>Can{Name}</c> only when it takes one
/// <c>object?</c> parameter. The four took none, so every button was enabled although only End is meant to be.
/// The assertion has to be on the rendered buttons: the view model always answered correctly, and nothing
/// was asking it.
/// </para>
/// </summary>
public class RuntimeErrorViewIntegrationTests
{
    [AvaloniaFact]
    public void Only_End_is_enabled()
    {
        var view = new RuntimeErrorView { DataContext = new RuntimeErrorViewModel("Run-time error '5'") };
        var window = new Window { Content = view };
        window.Show();

        // In the order the view lays them out: Continue, End, Debug, Help.
        var enabled = view.GetLogicalDescendants().OfType<Button>().Select(b => b.IsEffectivelyEnabled).ToList();

        enabled.Should().Equal(false, true, false, false);
        window.Close();
    }

    // Measured in docs/vb6-fidelity-oracle/closing-the-run-time-error-dialog.md (#607).
    private static DialogWindow ShowError(Window owner, string errorText = "Run-time error '5'",
        SizeToContent sizeToContent = SizeToContent.Manual)
    {
        var vm = new RuntimeErrorViewModel(errorText, canDebug: true);
        var dialog = new DialogWindow { DataContext = vm, Content = vm, SizeToContent = sizeToContent };
        dialog.DataTemplates.Add(new ViewLocator());
        _ = dialog.ShowDialog<bool>(owner);
        Dispatcher.UIThread.RunJobs();
        return dialog;
    }

    [AvaloniaFact]
    public void A_short_message_keeps_the_original_size()
    {
        var owner = new Window();
        owner.Show();
        var dialog = ShowError(owner, "Run-time error '5':\n\nInvalid procedure call or argument",
            SizeToContent.WidthAndHeight);
        try
        {
            var view = dialog.GetVisualDescendants().OfType<RuntimeErrorView>().Single();

            view.Bounds.Size.Should().Be(new Size(365, 176));
        }
        finally { dialog.Close(); owner.Close(); }
    }

    [AvaloniaFact]
    public void A_long_message_grows_the_dialog_to_fit_the_text()
    {
        var message = LongMessage(10);
        var owner = new Window();
        owner.Show();
        var dialog = ShowError(owner, message, SizeToContent.WidthAndHeight);
        try
        {
            var view = dialog.GetVisualDescendants().OfType<RuntimeErrorView>().Single();
            var text = view.GetVisualDescendants().OfType<TextBlock>().Single(block => block.Text == message);
            var unboundedText = new TextBlock
            {
                Text = text.Text,
                FontFamily = text.FontFamily,
                FontSize = text.FontSize,
                TextWrapping = text.TextWrapping,
            };
            unboundedText.Measure(new Size(text.Bounds.Width, double.PositiveInfinity));

            text.Bounds.Height.Should().BeGreaterThanOrEqualTo(unboundedText.DesiredSize.Height);
            view.Bounds.Height.Should().BeGreaterThan(176).And.BeLessThanOrEqualTo(480);
        }
        finally { dialog.Close(); owner.Close(); }
    }

    [AvaloniaFact]
    public void A_message_exceeding_the_height_limit_scrolls_to_the_end()
    {
        var owner = new Window();
        owner.Show();
        var dialog = ShowError(owner, LongMessage(60), SizeToContent.WidthAndHeight);
        try
        {
            var view = dialog.GetVisualDescendants().OfType<RuntimeErrorView>().Single();

            view.Bounds.Height.Should().Be(480);
            var scroll = view.GetVisualDescendants().OfType<ScrollViewer>().Single();
            scroll.Extent.Height.Should().BeGreaterThan(scroll.Viewport.Height);

            scroll.ScrollToEnd();
            dialog.UpdateLayout();

            (scroll.Offset.Y + scroll.Viewport.Height).Should().Be(scroll.Extent.Height);
        }
        finally { dialog.Close(); owner.Close(); }
    }

    private static string LongMessage(int sentenceCount) => "Run-time error '5':\n\n" + string.Join("\n",
        Enumerable.Range(1, sentenceCount).Select(i => $"Sentence {i} of a long message that a person needs to read."));

    [AvaloniaFact]
    public void A_person_s_close_is_refused()
    {
        var owner = new Window();
        owner.Show();
        var dialog = ShowError(owner);
        try
        {
            var outcome = UiAutomationDriver.Interact(dialog, "close", null);
            Dispatcher.UIThread.RunJobs();
            outcome = UiAutomationDriver.AfterClose(dialog, outcome);

            outcome.Success.Should().BeTrue(outcome.Error);
            outcome.Detail.Should().EndWith("; it is still open: the window, or the program behind it, refused, as it may a person's close");
            dialog.IsVisible.Should().BeTrue();
        }
        finally { dialog.Close(); owner.Close(); }
    }

    [AvaloniaFact]
    public void Escape_leaves_the_dialog_open()
    {
        var owner = new Window();
        owner.Show();
        var dialog = ShowError(owner);
        try
        {
            dialog.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            dialog.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Dispatcher.UIThread.RunJobs();

            dialog.IsVisible.Should().BeTrue();
        }
        finally { dialog.Close(); owner.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async System.Threading.Tasks.Task End_and_Debug_answer_and_close(bool end)
    {
        var owner = new Window();
        owner.Show();
        var vm = new RuntimeErrorViewModel("Run-time error '5'", canDebug: true);
        var dialog = new DialogWindow { DataContext = vm, Content = vm };
        dialog.DataTemplates.Add(new ViewLocator());
        var answer = dialog.ShowDialog<bool>(owner);
        Dispatcher.UIThread.RunJobs();
        try
        {
            var buttons = dialog.GetLogicalDescendants().OfType<Button>().ToArray();
            var outcome = UiAutomationDriver.Interact(buttons[end ? 1 : 2], "invoke", null);
            Dispatcher.UIThread.RunJobs();

            outcome.Success.Should().BeTrue(outcome.Error);
            dialog.IsVisible.Should().BeFalse();
            answer.IsCompleted.Should().BeTrue();
            (await answer).Should().Be(end);
        }
        finally { dialog.Close(); owner.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Code_and_owner_can_still_close_the_dialog(bool closeOwner)
    {
        var owner = new Window();
        owner.Show();
        var dialog = ShowError(owner);
        try
        {
            if (closeOwner) owner.Close();
            else dialog.Close();
            Dispatcher.UIThread.RunJobs();

            dialog.IsVisible.Should().BeFalse();
        }
        finally { dialog.Close(); owner.Close(); }
    }

    [AvaloniaFact]
    public void A_refusal_over_the_owner_names_the_run_time_error_dialog()
    {
        var owner = new Window();
        owner.Show();
        var dialog = ShowError(owner);
        try
        {
            var outcome = UiAutomationDriver.Interact(owner, "close", null);

            outcome.Success.Should().BeFalse();
            outcome.Error.Should().Contain("the run-time error dialog").And.Contain("Answer the dialog first");
        }
        finally { dialog.Close(); owner.Close(); }
    }
}
