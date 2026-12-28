using System;
using Avalonia.Controls;

namespace HexIDE.IDE;

public partial class DialogWindow : Window
{
    public DialogWindow()
    {
        InitializeComponent();
        IdeDialogChrome.Apply(this);
    }

    // Not as it loads, which comes later: what the dialog is about can be over by then, and nobody would hear it asking to close (#8922).
    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        if (DataContext is IDialog dialog)
        {
            dialog.CloseRequested += CloseRequested;
            Closing += OnClosing;
        }
    }

    private void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (DataContext is IDialog { RefusesPersonClose: true }
            && !e.IsProgrammatic && e.CloseReason == WindowCloseReason.WindowClosing)
            e.Cancel = true;
    }

    private void CloseRequested(bool dialogResult)
    {
        this.Close(dialogResult);
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        if (DataContext is IDialog dialog)
        {
            dialog.CloseRequested -= CloseRequested;
            Closing -= OnClosing;
        }
    }
}