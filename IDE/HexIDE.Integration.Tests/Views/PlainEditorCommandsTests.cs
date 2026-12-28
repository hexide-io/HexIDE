using System.Windows.Input;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit;
using HexIDE.Forms.Views;

namespace HexIDE.Integration.Tests.Views;

/// <summary>
/// The Edit menu's and toolbar's commands in a carried file, a project file and an archive entry (#8306). They were greyed
/// there, or all but Undo and Redo were, while the same keys worked.
/// </summary>
public sealed class PlainEditorCommandsTests : IDisposable
{
    private Window? window;

    public void Dispose() => window?.Close();

    public static TheoryData<string> Views => ["carried", "project", "archive"];

    private TextEditor Show(string kind)
    {
        Control view = kind switch
        {
            "carried" => new RelatedDocumentEditorView(),
            "project" => new ProjectFileDocumentView(),
            _ => new ArchiveDocumentView(),
        };
        window = new Window { Content = view, Width = 700, Height = 500 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var editor = view.GetVisualDescendants().OfType<TextEditor>().Single();
        // The views bind these to a document they have none of here.
        editor.Document = new AvaloniaEdit.Document.TextDocument("one\ntwo\n");
        editor.IsReadOnly = false;
        editor.TextArea.Focus().Should().BeTrue();
        Dispatcher.UIThread.RunJobs();
        return editor;
    }

    // As the menu and the toolbar ask and run them: on whatever has focus.
    private static bool Can(ICommand command) => command.CanExecute(null);

    private static void Run(ICommand command)
    {
        command.CanExecute(null).Should().BeTrue();
        command.Execute(null);
        Dispatcher.UIThread.RunJobs();
    }

    private async Task<string?> Clipboard()
    {
        for (var i = 0; i < 50; i++)
        {
            Dispatcher.UIThread.RunJobs();
            if (await window!.Clipboard!.TryGetTextAsync() is { Length: > 0 } text) return text;
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
        return null;
    }

    private static async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 100 && !done(); i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
        done().Should().BeTrue();
    }

    [AvaloniaTheory]
    [MemberData(nameof(Views))]
    public void Undo_and_Redo_follow_the_text(string kind)
    {
        var editor = Show(kind);
        Can(ApplicationCommands.UndoCommand).Should().BeFalse("nothing is typed yet");
        Can(ApplicationCommands.RedoCommand).Should().BeFalse();

        window!.KeyTextInput("x");
        editor.Text.Should().Be("xone\ntwo\n");
        Run(ApplicationCommands.UndoCommand);
        editor.Text.Should().Be("one\ntwo\n");
        Can(ApplicationCommands.UndoCommand).Should().BeFalse();
        Run(ApplicationCommands.RedoCommand);
        editor.Text.Should().Be("xone\ntwo\n");
    }

    [AvaloniaTheory]
    [MemberData(nameof(Views))]
    public async Task Cut_Copy_and_Paste_move_the_selection(string kind)
    {
        var editor = Show(kind);
        editor.Select(0, 3);
        Run(ApplicationCommands.CopyCommand);
        (await Clipboard()).Should().Be("one");
        editor.Text.Should().Be("one\ntwo\n");

        editor.Select(4, 3);
        Run(ApplicationCommands.CutCommand);
        editor.Text.Should().Be("one\n\n");
        (await Clipboard()).Should().Be("two");

        editor.CaretOffset = 0;
        Run(ApplicationCommands.PasteCommand);
        await Until(() => editor.Text == "twoone\n\n");
    }

    [AvaloniaTheory]
    [MemberData(nameof(Views))]
    public void Delete_Select_All_Indent_and_Outdent_work(string kind)
    {
        var editor = Show(kind);
        editor.Select(0, 2);
        Run(ApplicationCommands.DeleteCommand);
        editor.Text.Should().Be("e\ntwo\n");

        Run(ApplicationCommands.SelectAllCommand);
        editor.SelectedText.Should().Be("e\ntwo\n");
        var indent = editor.Options.IndentationString;
        Run(ApplicationCommands.IndentCommand);
        editor.Text.Should().Be($"{indent}e\n{indent}two\n", "a last line with nothing on it stays as it is");
        Run(ApplicationCommands.OutdentCommand);
        editor.Text.Should().Be("e\ntwo\n");
        Run(ApplicationCommands.OutdentCommand);
        editor.Text.Should().Be("e\ntwo\n", "there's no indent left to take");

        editor.Select(0, 1);
        Run(ApplicationCommands.IndentCommand);
        editor.Text.Should().Be($"{indent}e\ntwo\n", "a selection on one line indents the line, and keeps the text");
        editor.TextArea.ClearSelection();
        editor.CaretOffset = editor.Text.IndexOf("two", StringComparison.Ordinal);
        Run(ApplicationCommands.IndentCommand);
        editor.Text.Should().Be($"{indent}e\n{indent}two\n");
        window!.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.Shift);
        editor.Text.Should().Be($"{indent}e\ntwo\n", "Shift+Tab is Outdent's gesture");
        Run(ApplicationCommands.UndoCommand);
        editor.Text.Should().Be($"{indent}e\n{indent}two\n", "an outdent is one step to undo");
    }

    // The Delete key is the command's gesture, so the command takes it before the editor does.
    [AvaloniaTheory]
    [MemberData(nameof(Views))]
    public void The_keys_still_do_what_they_did(string kind)
    {
        var editor = Show(kind);
        window!.KeyPressQwerty(PhysicalKey.Delete, RawInputModifiers.None);
        editor.Text.Should().Be("ne\ntwo\n", "with nothing selected Delete takes the next character");
        window!.KeyPressQwerty(PhysicalKey.Backspace, RawInputModifiers.None);
        editor.Text.Should().Be("ne\ntwo\n");
        window!.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
        editor.Text.Should().MatchRegex("^\\s+ne\n");
        editor.TextArea.IsKeyboardFocusWithin.Should().BeTrue("Tab stays in the text");
    }

    [AvaloniaTheory]
    [MemberData(nameof(Views))]
    public void A_read_only_text_offers_only_Copy_and_Select_All(string kind)
    {
        var editor = Show(kind);
        window!.KeyTextInput("x");
        editor.IsReadOnly = true;
        editor.Select(0, 3);

        ICommand[] changes = [ApplicationCommands.UndoCommand, ApplicationCommands.RedoCommand, ApplicationCommands.CutCommand,
            ApplicationCommands.PasteCommand, ApplicationCommands.DeleteCommand, ApplicationCommands.IndentCommand,
            ApplicationCommands.OutdentCommand];
        changes.Should().OnlyContain(command => !command.CanExecute(null));
        Can(ApplicationCommands.CopyCommand).Should().BeTrue();
        Can(ApplicationCommands.SelectAllCommand).Should().BeTrue();
    }

    [AvaloniaTheory]
    [MemberData(nameof(Views))]
    public void The_right_click_menu_offers_Cut_Copy_and_Paste_first(string kind)
    {
        var editor = Show(kind);
        var menu = editor.ContextFlyout.Should().BeOfType<MenuFlyout>().Subject;

        menu.Items.OfType<MenuItem>().Take(3).Select(item => item.Command).Should().Equal(
            ApplicationCommands.CutCommand, ApplicationCommands.CopyCommand, ApplicationCommands.PasteCommand);
    }

    [AvaloniaTheory]
    [MemberData(nameof(Views))]
    public void Shift_Tab_goes_back_a_field_in_a_snippet(string kind)
    {
        var editor = Show(kind);
        var snippet = CompletionSnippet.Parse("${1:one} ${2:two}")!;
        editor.Document.Text = "    " + snippet.Text;
        snippet.Activate(editor.TextArea, 4);
        window!.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
        editor.SelectedText.Should().Be("two");

        window!.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.Shift);

        editor.SelectedText.Should().Be("one");
        editor.Text.Should().Be("    one two", "the line isn't outdented");
    }
}
