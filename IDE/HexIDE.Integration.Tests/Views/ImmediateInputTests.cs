using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using AvaloniaEdit;
using HexIDE.Localization;
using HexIDE.Runtime.Debugging;
using HexIDE.Tools;

namespace HexIDE.Integration.Tests.Views;

public class ImmediateInputTests
{
    // The rows VB6 gives: what's typed after a run goes on the empty line below what it printed (#8443).
    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(60)]
    public void What_is_typed_lands_after_what_was_printed_before_the_window_was_opened(int lines)
    {
        var vm = new ImmediateToolViewModel(Substitute.For<ILocalizationService>(), Substitute.For<IDebugController>());
        var printed = string.Concat(Enumerable.Range(1, lines).Select(line => $" {line} \n"));
        vm.Document.Text = printed;
        var view = new ImmediateToolView { DataContext = vm };
        var window = new Window { Content = view, Width = 500, Height = 250 };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            var editor = view.FindControl<TextEditor>("Editor")!;
            editor.TextArea.Focus();
            var text = editor.TextArea.TextView;
            text.EnsureVisualLines();
            text.VisualLines[^1].LastDocumentLine.LineNumber.Should().Be(lines + 1, "the empty line is in view");

            window.KeyTextInput("x");
            vm.Document.Text.Should().Be(printed + "x");

            // As it does once the window is open.
            vm.Document.Insert(vm.Document.TextLength, "\n 7 \n");
            window.KeyTextInput("y");
            vm.Document.Text.Should().Be(printed + "x\n 7 \ny");

            // Scrolled up, left for another tab, and come back to.
            editor.ScrollToHome();
            Dispatcher.UIThread.RunJobs();
            window.Content = null;
            Dispatcher.UIThread.RunJobs();
            window.Content = view;
            Dispatcher.UIThread.RunJobs();
            editor.VerticalOffset.Should().Be(0);
        }
        finally { window.Close(); }
    }

    // For i = 1 To 40: Debug.Print "line"; i: Next (#9266).
    [AvaloniaFact]
    public void What_is_printed_comes_into_view_unless_somebody_has_scrolled_up()
    {
        var vm = new ImmediateToolViewModel(Substitute.For<ILocalizationService>(), Substitute.For<IDebugController>());
        var view = new ImmediateToolView { DataContext = vm };
        var window = new Window { Content = view, Width = 500, Height = 250 };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            var editor = view.FindControl<TextEditor>("Editor")!;
            var text = editor.TextArea.TextView;
            Print(1, 5);
            editor.VerticalOffset.Should().Be(0, "all of it is in view");

            Print(6, 40);
            InView().Should().EndWith(41).And.NotContain(1, "the window has far fewer lines than that");
            var last = text.GetVisualTopByDocumentLine(41) + text.DefaultLineHeight;
            (last - editor.VerticalOffset).Should().BeApproximately(text.Bounds.Height, 1, "it's the window's last line");
            Print(41, 60);
            InView().Should().EndWith(61);

            Wheel(2);
            var read = InView();
            read[^1].Should().BeInRange(50, 60, "the wheel goes up from there by a few lines");
            Print(61, 90);
            InView().Should().Equal(read, "somebody is reading there");

            Wheel(-100);
            Print(91, 100);
            InView().Should().EndWith(101);

            // The window is made much higher, and lower again.
            window.Height = 700;
            Dispatcher.UIThread.RunJobs();
            Print(101, 160);
            InView().Should().EndWith(161);
            window.Height = 250;
            Dispatcher.UIThread.RunJobs();
            Print(161, 170);
            InView().Should().EndWith(171);

            // Back to the end while the program goes on printing: what isn't on the screen yet doesn't count.
            Wheel(100);
            Print(171, 180);
            InView().Should().StartWith(1);
            vm.Document.Insert(vm.Document.TextLength, "line 181 \n");
            ((IScrollable)text).Offset = new Vector(0, text.GetVisualTopByDocumentLine(181) + text.DefaultLineHeight - text.Bounds.Height);
            Dispatcher.UIThread.RunJobs();
            InView().Should().EndWith(182);

            // Everything is deleted by somebody who stands at the top.
            Wheel(100);
            vm.Document.Remove(0, vm.Document.TextLength);
            Dispatcher.UIThread.RunJobs();
            Print(1, 40);
            InView().Should().EndWith(41);

            // One long line is followed down and not along.
            vm.Document.Insert(vm.Document.TextLength, new string('x', 5000));
            Dispatcher.UIThread.RunJobs();
            editor.HorizontalOffset.Should().Be(0);

            void Print(int from, int to)
            {
                for (var i = from; i <= to; i++)
                    vm.Document.Insert(vm.Document.TextLength, $"line {i} \n");
                Dispatcher.UIThread.RunJobs();
            }

            void Wheel(int up)
            {
                window.MouseWheel(new Point(100, 100), new Vector(0, up));
                Dispatcher.UIThread.RunJobs();
            }

            int[] InView()
            {
                text.EnsureVisualLines();
                return [.. text.VisualLines.Select(line => line.FirstDocumentLine.LineNumber)];
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task Pending_enter_is_not_resubmitted_and_reply_survives_replaced_document_lines()
    {
        var interpreter = Substitute.For<IDebugController>();
        interpreter.State.Returns(DebugState.Paused);
        var reply = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        interpreter.EvaluateAsync("? answer").Returns(reply.Task);
        var vm = new ImmediateToolViewModel(Substitute.For<ILocalizationService>(), interpreter);
        var view = new ImmediateToolView { DataContext = vm };
        var window = new Window { Content = view, Width = 500, Height = 250 };
        window.Show();
        try
        {
            var editor = view.FindControl<TextEditor>("Editor")!;
            vm.Document.Text = "? answer";
            editor.CaretOffset = vm.Document.TextLength;
            void Enter() => editor.RaiseEvent(new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter,
                KeyModifiers = KeyModifiers.None,
            });
            Enter();
            await interpreter.Received(1).EvaluateAsync("? answer");
            // Simulate clearing/editing the console while adapter output arrives. The original
            // DocumentLine no longer exists, so completion must not use its EndOffset.
            vm.Document.Text = "adapter output\nsecond command";
            editor.CaretOffset = vm.Document.TextLength;
            Enter();
            await interpreter.DidNotReceive().EvaluateAsync("second command");
            var printed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            vm.Document.Changed += (_, _) =>
            {
                if (vm.Document.Text.EndsWith("42\n", StringComparison.Ordinal)) printed.TrySetResult();
            };
            reply.SetResult("42");
            await printed.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            vm.Document.Text.Should().Be("adapter output\nsecond command\n42\n");
        }
        finally { window.Close(); }
    }
}
