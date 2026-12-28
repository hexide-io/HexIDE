using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using HexIDE.Forms.ViewModels;
using HexIDE.Forms.Views;
using HexIDE.IDE;

namespace HexIDE.Integration.Tests.Views;

/// <summary>
/// A dialog that's told to close before it has loaded. The error a debugger stopped on can be over by then (#8922), and a window
/// that didn't hear it stayed up with nothing behind it.
/// </summary>
public class DialogClosedAsItOpensTests
{
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void It_closes_whether_it_has_loaded_or_not(bool loaded)
    {
        var error = new RuntimeErrorViewModel("division by zero", canDebug: true, canContinue: true);
        var window = new DialogWindow { DataContext = error, Content = new RuntimeErrorView { DataContext = error } };
        var closed = 0;
        window.Closed += (_, _) => closed++;
        window.Show();
        try
        {
            if (loaded) Dispatcher.UIThread.RunJobs();
            window.IsLoaded.Should().Be(loaded);

            error.Pass();
            Dispatcher.UIThread.RunJobs();

            closed.Should().Be(1);
        }
        finally { if (closed == 0) window.Close(); }
    }
}
