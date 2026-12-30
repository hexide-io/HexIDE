using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace HexIDE.Tools;

public partial class ImmediateToolView : UserControl
{
    private bool evaluating;

    // Whether the window stands at its end, and whether there's something there that hasn't come into view yet.
    private bool follows = true, printed;

    // How far down its text went when it was last laid out. What's printed after that isn't on the screen yet.
    private double end;

    public ImmediateToolView()
    {
        InitializeComponent();
        // Tunnel so we own Enter before AvaloniaEdit inserts its newline: on a non-blank line, Enter EVALUATES
        // the line and prints the result below (VB6's Immediate window), rather than just breaking the line.
        Editor.AddHandler(KeyDownEvent, OnEditorKeyDown, RoutingStrategies.Tunnel);
        // A new view's caret is in front of what was printed before it was made. VB6's stays after the output (#8443).
        Editor.DocumentChanged += (_, _) => Editor.CaretOffset = Editor.Document?.TextLength ?? 0;
        Loaded += ShowCaret;
        // What's printed comes into view, as long as the window stands at its end (#9266). Whoever has scrolled up to read something stays there.
        var view = Editor.TextArea.TextView;
        view.ScrollOffsetChanged += (_, _) => follows = StandsAtItsEnd();
        Editor.TextChanged += (_, _) => printed = true;
        // Only then does the editor know how long its text is.
        Editor.LayoutUpdated += (_, _) =>
        {
            end = LastLinesEnd();
            // The end comes into view without any scrolling too, where the window is made higher or its text is deleted.
            follows |= StandsAtItsEnd();
            // Up and down alone: a long line isn't followed to its end.
            if (printed && follows)
                view.MakeVisible(new Rect(view.ScrollOffset.X, end - view.DefaultLineHeight, 0, view.DefaultLineHeight));
            printed = false;
        };

        bool StandsAtItsEnd() => end <= view.ScrollOffset.Y + view.Bounds.Height + 1;

        double LastLinesEnd() => Editor.Document is { } document ? view.GetVisualTopByDocumentLine(document.LineCount) + view.DefaultLineHeight : 0;

        // Once: coming back to the window's tab later leaves it scrolled as it was.
        void ShowCaret(object? sender, RoutedEventArgs e)
        {
            Loaded -= ShowCaret;
            Editor.TextArea.Caret.BringCaretToView();
        }
    }

    private async void OnEditorKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Return))
            return;
        if (e.KeyModifiers != KeyModifiers.None)   // Shift+Enter etc. — let the editor insert a plain newline
            return;
        if (DataContext is not ImmediateToolViewModel vm)
            return;

        var doc = Editor.Document;
        var caretLine = doc.GetLineByNumber(Editor.TextArea.Caret.Line);
        string lineText = doc.GetText(caretLine.Offset, caretLine.Length).Trim();
        if (lineText.Length == 0)
            return;   // blank line — a normal newline

        e.Handled = true;   // we take over Enter on a non-blank line
        if (evaluating) return;
        evaluating = true;

        try
        {
            // Output events and edits may arrive during the request. Do not retain a DocumentLine
            // across await: it may have been deleted, and its old offset can split newer output.
            doc.Insert(doc.TextLength, "\n");
            Editor.CaretOffset = doc.TextLength;
            string output = vm.IsPaused
                ? (await vm.EvaluateAsync(lineText) ?? vm.BreakModeOnlyNote)
                : vm.BreakModeOnlyNote;
            if (output.Length > 0)
                doc.Insert(doc.TextLength, (doc.TextLength > 0 && doc.GetCharAt(doc.TextLength - 1) != '\n' ? "\n" : "") + output + "\n");
            Editor.CaretOffset = doc.TextLength;
            Editor.TextArea.Caret.BringCaretToView();
        }
        finally { evaluating = false; }
    }
}
