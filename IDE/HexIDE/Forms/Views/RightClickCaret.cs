using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using AvaloniaEdit;

namespace HexIDE.Forms.Views;

/// <summary>
/// A right-click in a text editor moves the caret to what was clicked, as the menu it opens works at the caret. Inside the
/// selection it leaves both alone, so Cut and Copy have something to act on. The menu key opens the menu where the caret is
/// (#8521).
/// </summary>
internal static class RightClickCaret
{
    // Ahead of the menu, which opens as the event comes back up.
    internal static void Attach(TextEditor editor) => editor.AddHandler(Control.ContextRequestedEvent,
        (_, args) =>
        {
            if (args.TryGetPosition(editor.TextArea.TextView, out var point))
                MoveTo(editor, point);
        }, RoutingStrategies.Tunnel);

    private static void MoveTo(TextEditor editor, Point point)
    {
        var area = editor.TextArea;
        var view = area.TextView;
        if (editor.Document is not { } document || point.Y < 0 || point.Y > view.Bounds.Height)
            return;
        // A margin is left of the text, and counts as the start of its line. Below the last line is the end of the text.
        var at = view.GetPosition(new Point(Math.Max(0, point.X), point.Y) + view.ScrollOffset);
        var offset = at is { } position ? document.GetOffset(position.Location) : document.TextLength;
        if (area.Selection.Contains(offset))
            return;
        area.ClearSelection();
        if (at is { } clicked)
            area.Caret.Position = clicked;
        else
            area.Caret.Offset = offset;
    }
}
