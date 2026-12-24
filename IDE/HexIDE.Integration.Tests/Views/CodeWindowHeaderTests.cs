using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using AvaloniaEdit;
using HexIDE.Automation;
using HexIDE.Bookmarks;
using HexIDE.Debugging;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.Forms.Views;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Projects;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Integration.Tests.Views;

/// <summary>
/// Editing beside a module's protected header, in the real code window (#8301). The header never changes, whatever is
/// typed, pasted, deleted or cut over it, and through undo and redo of each. And where text may go in, it does.
/// </summary>
public class CodeWindowHeaderTests : IDisposable
{
    private const string Header = "Attribute VB_Name = \"DName\"\r\n";
    private const string Code = "Dim a\r\nDim b\r\n";

    private readonly List<Window> windows = [];
    private readonly List<CodeEditorViewModel> made = [];

    public void Dispose()
    {
        foreach (var window in windows) window.Close();
        foreach (var vm in made) vm.Dispose();
        GC.SuppressFinalize(this);
    }

    private (Window Window, CodeEditorView View, TextEditor Editor) Open(string code)
    {
        var settings = Substitute.For<ISettingsService>();
        settings.TabWidth.Returns(4);
        var localization = Substitute.For<ILocalizationService>();
        localization.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>());
        var vm = new CodeEditorViewModel(
            Substitute.For<IWindowManager>(), Substitute.For<IEditorService>(), Substitute.For<IProjectService>(),
            Substitute.For<IEventBus>(), Substitute.For<ILspClient>(), settings, Substitute.For<IStatusBarService>(),
            new BookmarkService(), new BreakpointService(), Substitute.For<IDebugController>(), new RunScope(),
            localization);
        made.Add(vm);
        var module = new ModuleDefinition(new ProjectDefinition(VBProjectType.EXE, "P"), "DName", ModuleKind.StandardModule);
        module.RecordOriginalHeader(Header);
        module.UpdateCode(code);
        vm.Initialize(module);
        var view = new CodeEditorView { DataContext = vm };
        var window = new Window { Width = 1200, Height = 800 };
        windows.Add(window);
        window.Show();
        window.Content = view;
        Dispatcher.UIThread.RunJobs();
        var editor = view.FindControl<TextEditor>("TextEditor")!;
        editor.Document.Text.Should().Be(Header + code);
        editor.TextArea.Focus().Should().BeTrue();
        return (window, view, editor);
    }

    private static async Task Act(string action, Window window, CodeEditorView view, TextEditor editor)
    {
        switch (action)
        {
            case "type":
                window.KeyTextInput("x");
                break;
            case "type a word":
                foreach (var letter in "xyz")
                    window.KeyTextInput(letter.ToString());
                break;
            case "paste":
                await window.Clipboard!.SetTextAsync("x");
                view.Paste.Execute(null);
                break;
            case "Cut":
                view.Cut.Execute(null);
                break;
            default:
                UiAutomationDriver.PressKey(editor, action, null);
                break;
        }
        for (var i = 0; i < 5; i++)
        {
            await Task.Delay(5, CancellationToken.None);
            Dispatcher.UIThread.RunJobs();
        }
    }

    // Offsets are from the end of the header, so -2 is the end of its last line and 0 the first place that takes text.
    [AvaloniaTheory]
    [InlineData("the first place that takes text", 0, 0, "type", "xDim a\r\nDim b\r\n")]
    [InlineData("the first place that takes text", 0, 0, "paste", "xDim a\r\nDim b\r\n")]
    [InlineData("the first place that takes text", 0, 0, "Delete", "im a\r\nDim b\r\n")]
    [InlineData("the first place that takes text", 0, 0, "Back", Code)]
    [InlineData("just above it", -2, 0, "type", Code)]
    [InlineData("just above it", -2, 0, "paste", Code)]
    [InlineData("just above it", -2, 0, "Delete", Code)]
    [InlineData("just above it", -2, 0, "Back", Code)]
    [InlineData("just above it", -2, 0, "Cut", Code)]
    [InlineData("from the header into the code", -10, 15, "type", "x\r\nDim b\r\n")]
    [InlineData("from the header into the code", -10, 15, "paste", "x\r\nDim b\r\n")]
    [InlineData("from the header into the code", -10, 15, "Delete", "\r\nDim b\r\n")]
    [InlineData("from the header into the code", -10, 15, "Back", "\r\nDim b\r\n")]
    [InlineData("from the header into the code", -10, 15, "Cut", "\r\nDim b\r\n")]
    [InlineData("everything", -29, 43, "type", "x")]
    [InlineData("everything", -29, 43, "paste", "x")]
    [InlineData("everything", -29, 43, "Delete", "")]
    [InlineData("everything", -29, 43, "Back", "")]
    [InlineData("everything", -29, 43, "Cut", "")]
    [InlineData("the header alone", -29, 29, "type", "xDim a\r\nDim b\r\n")]
    [InlineData("the header alone", -29, 29, "paste", "xDim a\r\nDim b\r\n")]
    [InlineData("the header alone", -29, 29, "Delete", Code)]
    [InlineData("the header alone", -29, 29, "Back", Code)]
    [InlineData("the header alone", -29, 29, "Cut", Code)]
    [InlineData("part of the header", -20, 10, "type", Code)]
    [InlineData("part of the header", -20, 10, "paste", Code)]
    [InlineData("part of the header", -20, 10, "Delete", Code)]
    [InlineData("part of the header", -20, 10, "Cut", Code)]
    public async Task The_header_never_changes_and_text_goes_in_where_it_may(string place, int from, int length, string action, string expected)
    {
        Header.Length.Should().Be(29, "the offsets are measured from its end");
        var (window, view, editor) = Open(Code);
        if (length == 0)
            editor.CaretOffset = Header.Length + from;
        else
            editor.Select(Header.Length + from, length);

        await Act(action, window, view, editor);
        editor.Document.Text.Should().Be(Header + expected, "{0} at {1}", action, place);

        editor.Undo();
        editor.Document.Text.Should().Be(Header + Code, "undo of {0} at {1}", action, place);
        editor.Redo();
        editor.Document.Text.Should().Be(Header + expected, "redo of {0} at {1}", action, place);
        editor.Undo();
        editor.Document.Text.Should().Be(Header + Code);
    }

    /// <summary>
    /// What a redo leaves is a selection with nothing in it, and the editor asks the guard about that. Selected with the
    /// keyboard, as a person does: the editor keeps the columns a key moved through, and it's those that leave a selection
    /// rather than none.
    /// </summary>
    [AvaloniaTheory]
    [InlineData("Delete", "type a word", "Dim a\r\nxyz\r\n", 10)]
    [InlineData("Delete", "paste", "Dim a\r\nx\r\n", 8)]
    [InlineData("Delete", "Delete", "Dim a\r\n", 7)]
    [InlineData("Delete", "Back", "Dim a\r\n", 5)]
    [InlineData("Cut", "type a word", "Dim a\r\nxyz\r\n", 10)]
    [InlineData("Cut", "paste", "Dim a\r\nx\r\n", 8)]
    public async Task After_redoing_a_deletion_the_next_key_works_where_the_caret_is(string deletion, string then, string expected, int caret)
    {
        var (window, view, editor) = Open(Code);
        editor.CaretOffset = Header.Length + 12;
        UiAutomationDriver.PressKey(editor, "Home", "shift").Success.Should().BeTrue();
        editor.SelectedText.Should().Be("Dim b");
        await Act(deletion, window, view, editor);
        editor.Undo();
        editor.Redo();
        editor.Document.Text.Should().Be(Header + "Dim a\r\n\r\n");

        await Act(then, window, view, editor);

        editor.Document.Text.Should().Be(Header + expected);
        editor.CaretOffset.Should().Be(Header.Length + caret);
    }

    [AvaloniaTheory]
    [InlineData(false, "type a word", "xyz")]
    [InlineData(false, "paste", "x")]
    [InlineData(false, "Enter", "\r\n")]
    [InlineData(true, "type a word", "xyz")]
    [InlineData(true, "paste", "x")]
    [InlineData(true, "Enter", "\r\n")]
    public async Task In_a_module_with_no_code_text_goes_in_over_a_selection_of_everything(bool backwards, string action, string expected)
    {
        var (window, view, editor) = Open("");
        if (backwards)
        {
            // Ctrl+Shift+Home from the end, which leaves the caret at the top, inside the header.
            editor.TextArea.Selection = AvaloniaEdit.Editing.Selection.Create(editor.TextArea, Header.Length, 0);
            editor.CaretOffset = 0;
            editor.SelectedText.Should().Be(Header);
        }
        else
            editor.SelectAll();

        await Act(action, window, view, editor);

        editor.Document.Text.Should().Be(Header + expected);
        editor.CaretOffset.Should().Be(editor.Document.TextLength);
        while (editor.CanUndo)
            editor.Undo();
        editor.Document.Text.Should().Be(Header);
    }
}
