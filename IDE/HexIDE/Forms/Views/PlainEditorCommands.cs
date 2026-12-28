using System;
using Avalonia.Labs.Input;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;

namespace HexIDE.Forms.Views;

/// <summary>
/// The Edit menu's and toolbar's editing commands for a plain text editor: a carried file's, a project file's and an archive
/// entry's (#8306). The editor's own keys always worked. These bind the commands that the menu, the toolbar, a custom keymap
/// and the right-click menu send, each enabled when the editor can do it.
/// </summary>
/// <remarks>
/// Not for the code window, whose commands also guard the header and the Attribute lines and ask about resetting a run.
/// </remarks>
internal static class PlainEditorCommands
{
    public static void Bind(TextEditor editor)
    {
        var area = editor.TextArea;
        var bindings = CommandManager.GetCommandBindings(editor);
        void Add(Avalonia.Labs.Input.RoutedCommand command, Action run, Func<bool> can) =>
            bindings.Add(new CommandBinding { Command = command, ExecutingCommand = new DelegateCommand(run, can) });
        bool Writable() => !editor.IsReadOnly;

        Add(ApplicationCommands.UndoCommand, () => editor.Undo(), () => Writable() && editor.CanUndo);
        Add(ApplicationCommands.RedoCommand, () => editor.Redo(), () => Writable() && editor.CanRedo);
        // With nothing selected, Cut and Copy take the caret's line, as their keys do.
        Add(ApplicationCommands.CutCommand, editor.Cut, () => Writable() && editor.CanCut);
        Add(ApplicationCommands.CopyCommand, editor.Copy, () => editor.CanCopy);
        Add(ApplicationCommands.PasteCommand, editor.Paste, () => Writable() && editor.CanPaste);
        // The Delete key is this command's gesture, so with nothing selected it deletes the next character, as the key does.
        Add(ApplicationCommands.DeleteCommand, () =>
        {
            if (area.Selection.IsEmpty) EditingCommands.Delete.Execute(null, area);
            else editor.Delete();
        }, Writable);
        Add(ApplicationCommands.SelectAllCommand, editor.SelectAll, () => editor.CanSelectAll);
        Add(ApplicationCommands.IndentCommand, () => Indent(area, back: false), Writable);
        Add(ApplicationCommands.OutdentCommand, () =>
        {
            if (!CompletionSnippet.GoBackAField(area)) Indent(area, back: true);
        }, Writable);

        // The menu and the toolbar ask again on these alone: focus moving here is the command manager's own.
        editor.TextChanged += (_, _) => CommandManager.InvalidateRequerySuggested();
        area.SelectionChanged += (_, _) => CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>
    /// Makes Tab, Indent and Outdent follow the text (#8327): where it indents with spaces and holds no tab, that many
    /// spaces. Otherwise Tab writes a tab, as the editor does by default. The setting also turns a pasted tab into spaces,
    /// and in a file with tabs in it, or one that says nothing, a tab may be data.
    /// </summary>
    public static void IndentAsTheTextDoes(TextEditor editor, int tabWidth)
    {
        // A hand-edited settings file can hold any number, and the editor throws on none.
        if (tabWidth is < 1 or > 32) tabWidth = SettingsDefaults.TabWidth;
        var own = TextIndentation.Of(editor.Document, tabWidth);
        editor.Options.IndentationSize = own?.Size ?? tabWidth;
        editor.Options.ConvertTabsToSpaces = own is { Spaces: true } && !TextIndentation.HoldsTab(editor.Document);
    }

    // AvaloniaEdit indents where its text area takes the Tab key, and binds nothing to the commands it names for it. Raising
    // that key here would come back as Outdent's own gesture. So this does what the key does, line by line; Indent with
    // nothing selected indents at the caret, as Tab does there.
    private static void Indent(TextArea area, bool back)
    {
        var document = area.Document;
        if (!back && area.Selection.IsEmpty)
        {
            document.Insert(area.Caret.Offset, area.Options.GetIndentationString(area.Caret.Column));
            return;
        }
        var (from, to) = area.Selection.SurroundingSegment is { } selected
            ? (selected.Offset, selected.EndOffset) : (area.Caret.Offset, area.Caret.Offset);
        var line = document.GetLineByOffset(from);
        var last = document.GetLineByOffset(to);
        // A last line with nothing on it selected isn't one of them.
        if (line != last && last.Offset == to) last = last.PreviousLine;
        using (document.RunUpdate())
            for (; line is not null; line = line == last ? null : line.NextLine)
                if (!back)
                    document.Replace(line.Offset, 0, area.Options.IndentationString, OffsetChangeMappingType.KeepAnchorBeforeInsertion);
                else if (TextUtilities.GetSingleIndentationSegment(document, line.Offset, area.Options.IndentationSize) is { Length: > 0 } indent)
                    document.Remove(indent.Offset, indent.Length);
    }
}
