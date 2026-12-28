using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;

namespace HexIDE.Integration.Tests.Views;

public class ConflictGateTests
{
    [AvaloniaFact]
    public void BackgroundConflict_ShowsOnceAfterActivation()
    {
        var window = new Window { ShowActivated = false };
        var windows = Substitute.For<IWindowManager>();
        windows.ShowDialog(Arg.Any<IDialog>()).Returns(Task.FromResult(false));
        var gate = new ConflictGate(windows, _ => Task.CompletedTask, _ => Task.CompletedTask, () => window);
        try
        {
            window.Show();
            window.IsActive.Should().BeFalse();
            gate.Enqueue([new WatchedFileTarget("Module1.bas", null, null, null, null)]);
            windows.DidNotReceive().ShowDialog(Arg.Any<IDialog>());

            Activate(window);
            window.IsActive.Should().BeTrue();
            RunJobsKeepingContext();
            windows.Received(1).ShowDialog(Arg.Any<IDialog>());

            Activate(window);
            RunJobsKeepingContext();
            windows.Received(1).ShowDialog(Arg.Any<IDialog>());

            gate.Enqueue([new WatchedFileTarget("Module2.bas", null, null, null, null)]);
            windows.Received(2).ShowDialog(Arg.Any<IDialog>());
        }
        finally
        {
            RunJobsKeepingContext();
            window.Close();
        }
    }

    [AvaloniaFact]
    public void One_answered_elsewhere_while_it_waited_is_left_out()
    {
        var window = new Window { ShowActivated = false };
        var windows = Substitute.For<IWindowManager>();
        var asked = new List<string[]>();
        windows.ShowDialog(Arg.Any<IDialog>()).Returns(call =>
        {
            asked.Add([.. ((FileConflictViewModel)call.Arg<IDialog>()).Files.Select(file => file.Name)]);
            return Task.FromResult(false);
        });
        var answered = new HashSet<string>();
        var gate = new ConflictGate(windows, _ => Task.CompletedTask, _ => Task.CompletedTask, () => window)
        {
            IsAnswered = target => answered.Contains(target.SourcePath)
        };
        try
        {
            window.Show();
            gate.Enqueue([new WatchedFileTarget("Module1.bas", null, null, null, null), new WatchedFileTarget("Module2.bas", null, null, null, null)]);
            answered.Add("Module1.bas");
            Activate(window);
            RunJobsKeepingContext();
            asked.Should().ContainSingle().Which.Should().ContainSingle().Which.Should().Contain("Module2");

            // With nothing left to ask there's no dialog, and the gate still asks about the next one.
            gate.Enqueue([new WatchedFileTarget("Module1.bas", null, null, null, null)]);
            asked.Should().ContainSingle();
            gate.Enqueue([new WatchedFileTarget("Module3.bas", null, null, null, null)]);
            asked.Should().HaveCount(2);
        }
        finally
        {
            RunJobsKeepingContext();
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void One_closed_without_a_choice_is_neither_reloaded_nor_kept(bool chosen)
    {
        var windows = Substitute.For<IWindowManager>();
        windows.ShowDialog(Arg.Any<IDialog>()).Returns(Task.FromResult(chosen));
        var told = new List<string>();
        Func<IReadOnlyList<WatchedFileTarget>, Task> Tell(string what) => _ =>
        {
            told.Add(what);
            return Task.CompletedTask;
        };
        var gate = new ConflictGate(windows, Tell("reload"), Tell("keep"), () => null) { LeftUndecided = () => told.Add("undecided") };

        gate.Enqueue([new WatchedFileTarget("Module1.bas", null, null, null, null)]);
        RunJobsKeepingContext();

        told.Should().Equal(chosen ? "keep" : "undecided");
    }

    // What's said about files that were read again doesn't come up over another program, nor before a question whose answer can
    // change it (#8587).
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void What_is_to_be_said_waits_for_the_window_and_comes_after_the_questions(bool alsoAsks)
    {
        var window = new Window { ShowActivated = false };
        var windows = Substitute.For<IWindowManager>();
        var answer = new TaskCompletionSource<bool>();
        var seen = new List<string>();
        windows.ShowDialog(Arg.Any<IDialog>()).Returns(_ =>
        {
            seen.Add("question");
            return answer.Task;
        });
        var more = true;
        var gate = new ConflictGate(windows, _ => Task.CompletedTask, _ => Task.CompletedTask, () => window)
        {
            HasMoreToSay = () => more,
            SayIt = () =>
            {
                more = false;
                seen.Add("said");
                return Task.CompletedTask;
            }
        };
        try
        {
            window.Show();
            gate.Enqueue(alsoAsks ? [new WatchedFileTarget("Module1.bas", null, null, null, null)] : []);
            RunJobsKeepingContext();
            seen.Should().BeEmpty("another program is in front");

            Activate(window);
            RunJobsKeepingContext();
            seen.Should().Equal(alsoAsks ? "question" : "said");

            answer.SetResult(false);
            RunJobsKeepingContext();
            seen.Should().Equal(alsoAsks ? ["question", "said"] : ["said"]);
        }
        finally
        {
            RunJobsKeepingContext();
            window.Close();
        }
    }

    // Headless Window.Activate does not deliver a platform activation. Invoke Avalonia's handler so
    // the test exercises the real activation event and the gate's posted dispatcher job.
    private static void Activate(Window window) =>
        typeof(WindowBase).GetMethod("HandleActivated", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(window, null);

    private static void RunJobsKeepingContext()
    {
        var context = ExecutionContext.Capture();
        try { Dispatcher.UIThread.RunJobs(); }
        finally { if (context is not null) ExecutionContext.Restore(context); }
    }
}
