using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Labs.Input;
using Serilog;

namespace HexIDE;

public partial class MainWindow : Window
{
    private bool once;
    private readonly TaskCompletionSource<bool> placed = new();

    /// <summary>
    /// What gives the window its saved place, size and state once it's open. The start waits for it, because it can ask something
    /// at once: Windows lets go of a window that a question holds when its state changes, and makes it the active one, so what was
    /// typed next went in behind the question (#8514, measured).
    /// </summary>
    internal Func<Task>? Place { get; set; }

    /// <summary>
    /// Done once the window is where it belongs, or where it stays if <see cref="Place"/> failed, and the start has begun. False
    /// when it was closed meanwhile, and nothing is to be asked over it.
    /// </summary>
    internal Task<bool> Placed => placed.Task;

    public MainWindow()
    {
        InitializeComponent();

        HexIDE.IDE.BrandAssets.ApplyWindowIcon(this);

        // this is required to make commands work without focusing the MainView first
        CommandManager.SetCommandBindings(this, CommandManager.GetCommandBindings(MainView));
        CommandManager.InvalidateRequerySuggested();

        Opened += OnOpened;
        Activated += OnActivated;
    }

    private void OnActivated(object? sender, EventArgs e)
    {
        CommandManager.InvalidateRequerySuggested();
    }

    private async void OnOpened(object? sender, EventArgs e)
    {
        if (once)
            return;
        once = true;
        var closed = false;
        Closed += (_, _) => closed = true;
        try
        {
            if (Place is { } place)
                await place();
        }
        catch (Exception ex)
        {
            // A window in the wrong place is still one to work in.
            Log.Error(ex, "The window's saved place and state couldn't be applied");
        }
        try
        {
            if (!closed)
                MainView.WindowInitialized();
        }
        finally
        {
            // After the start, which opens New Project: what waits here can ask about an add-in at once, and the later one is in front.
            placed.SetResult(!closed);
        }
    }
}