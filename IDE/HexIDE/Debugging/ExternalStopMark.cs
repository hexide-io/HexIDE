using System;
using Avalonia.Threading;
using AvaloniaEdit;

namespace HexIDE.Debugging;

/// <summary>
/// The current-statement bar in a plain text editor, for a debug adapter's session (#8331). It's on the line the program stopped
/// at while the editor's file is the one it stopped in, and gone when the program goes on or the session ends.
/// </summary>
internal sealed class ExternalStopMark : IDisposable
{
    private readonly TextEditor editor;
    private readonly ExternalDebugService debugger;
    private readonly Func<string?> file;
    private readonly string? projectFolder;
    private readonly Action<int> reveal;
    private readonly CurrentLineRenderer bar;
    private bool disposed;

    /// <param name="file">The editor's file, asked for at each stop, since a save can move it.</param>
    /// <param name="projectFolder">The folder of the project that carries it, which its links may stay inside.</param>
    /// <param name="reveal">Brings a 1-based line into view.</param>
    public ExternalStopMark(TextEditor editor, ExternalDebugService debugger, Func<string?> file, string? projectFolder,
        Action<int> reveal)
    {
        (this.editor, this.debugger, this.file, this.projectFolder, this.reveal) = (editor, debugger, file, projectFolder, reveal);
        bar = new CurrentLineRenderer(editor);
        editor.TextArea.TextView.BackgroundRenderers.Insert(0, bar);
        debugger.Changed += Follow;
        Follow();
    }

    private void Follow()
    {
        // A dock move detaches the view and attaches it again while this event is being raised.
        if (disposed) return;
        int? line = debugger.CurrentLocation is { } stop && SourcePaths.SameSourcePath(stop.Uri, file(), projectFolder)
            ? stop.Line : null;
        if (line == bar.Line) return;
        bar.SetLine(line);
        if (line is null) return;
        // Later, since an editor opened for this stop has neither its text nor a size yet.
        Dispatcher.UIThread.Post(() =>
        {
            if (!disposed && bar.Line == line && line <= editor.Document.LineCount) reveal(line.Value);
        }, DispatcherPriority.Loaded);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        debugger.Changed -= Follow;
        editor.TextArea.TextView.BackgroundRenderers.Remove(bar);
    }
}
