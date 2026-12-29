using HexIDE.Runtime.Serialization;
using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Globalization;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Nerdbank.Streams;
using StreamJsonRpc;
using System.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit;
using AvaloniaEdit.CodeCompletion;
using HexIDE.Automation;
using HexIDE.Bookmarks;
using HexIDE.Debugging;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.Forms.Views;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Lsp.Messages;
using HexIDE.Projects;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Integration.Tests.Automation;

/// <summary>
/// The code window's completion list and parameter info reach dump_visual_tree, find and interact (#942). Both are
/// popups parented only logically, to the window, so the tree answered the same whether a list was open or not, and a
/// run concluded that none opened when one had.
/// </summary>
public class CodeEditorPopupTests : IDisposable
{
    private readonly List<Window> windows = [];
    private readonly List<CodeEditorViewModel> made = [];
    private readonly ILspClient lsp = Substitute.For<ILspClient>();

    public CodeEditorPopupTests()
    {
        lsp.IsRunning.Returns(true);
        lsp.RequestDocumentSymbolsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Array.Empty<DocumentSymbol>());
        lsp.RequestFoldingRangesAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Array.Empty<FoldingRange>());
        lsp.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>()).Returns(
        [
            new CompletionItem("MsgBox", CompletionItemKind.Function),
            new CompletionItem("Mid", CompletionItemKind.Function, "Returns part of a string."),
        ]);
        lsp.RequestSignatureHelpAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>(), Arg.Any<string?>()).Returns(
            new SignatureHelp([new SignatureInformation("MsgBox(Prompt, [Buttons], [Title])", null,
                [new ParameterInformation("Prompt"), new ParameterInformation("[Buttons]"), new ParameterInformation("[Title]")])],
                0, 0));
    }

    public void Dispose()
    {
        foreach (var w in windows) w.Close();
        foreach (var vm in made) vm.Dispose();
        GC.SuppressFinalize(this);
    }

    private (Window Window, CodeEditorView View, TextEditor Editor) Show(ILspClient? client = null, bool lettersOpenCompletion = true,
        HexIDE.Language.ILanguageEditing? languageEditing = null)
    {
        var eventBus = Substitute.For<IEventBus>();
        eventBus.Subscribe<CreateOrNavigateToSubEvent>(Arg.Any<Action<CreateOrNavigateToSubEvent>>()).Returns(Substitute.For<IDisposable>());
        eventBus.Subscribe<ApplyAllUnsavedChangesEvent>(Arg.Any<Action<ApplyAllUnsavedChangesEvent>>()).Returns(Substitute.For<IDisposable>());
        eventBus.Subscribe<FormUnloadedEvent>(Arg.Any<Action<FormUnloadedEvent>>()).Returns(Substitute.For<IDisposable>());
        eventBus.Subscribe<DocumentSavedEvent>(Arg.Any<Action<DocumentSavedEvent>>()).Returns(Substitute.For<IDisposable>());
        var settings = Substitute.For<ISettingsService>();
        settings.TabWidth.Returns(4);
        settings.AutoListMembers.Returns(true);
        settings.ListMembersAsYouType.Returns(lettersOpenCompletion);

        var vm = new CodeEditorViewModel(
            Substitute.For<IWindowManager>(), Substitute.For<IEditorService>(), Substitute.For<IProjectService>(),
            eventBus, client ?? lsp, settings, Substitute.For<IStatusBarService>(), new BookmarkService(), new BreakpointService(),
            Substitute.For<IDebugController>(), new RunScope(), Substitute.For<ILocalizationService>(), languageEditing: languageEditing);
        made.Add(vm);
        var module = new ModuleDefinition(new ProjectDefinition(VBProjectType.EXE, "P"), "Module1", ModuleKind.StandardModule);
        module.UpdateCode("Option Explicit\r\n\r\nPrivate Sub Foo()\r\n    M\r\nEnd Sub\r\n");
        vm.Initialize(module);

        var window = new Window { Width = 1200, Height = 800 };
        windows.Add(window);
        window.Show();
        var view = new CodeEditorView { DataContext = vm };
        window.Content = view;
        Dispatcher.UIThread.RunJobs();
        var editor = view.FindControl<TextEditor>("TextEditor")!;
        editor.TextArea.Caret.Offset = editor.Document.Text.IndexOf("    M", StringComparison.Ordinal) + 5;
        editor.TextArea.Focus();
        return (window, view, editor);
    }

    // #8290, with the list open on a bare word: the caret moves as if there were no list, and Enter leaves the word alone.
    // Measured in VB6's own list, after a dot and after Ctrl+Space.
    [AvaloniaTheory]
    [InlineData(Key.End, RawInputModifiers.None, "    x = Abs(M)Q")]
    [InlineData(Key.Home, RawInputModifiers.None, "    Qx = Abs(M)")]
    [InlineData(Key.End, RawInputModifiers.Shift, "    x = Abs(MQ")]
    [InlineData(Key.Home, RawInputModifiers.Shift, "    Q)")]
    public void Home_and_End_close_the_list_and_move_the_caret(Key key, RawInputModifiers modifiers, string expected)
    {
        var (window, _, editor) = ShowWord("M");

        Press(window, key, modifiers);
        Lists(editor).Should().BeEmpty();
        window.KeyTextInput("Q");
        Pump();

        LineOf(editor, "Q").Should().Be(expected);
    }

    [AvaloniaTheory]
    [InlineData(Key.End)]
    [InlineData(Key.Home)]
    public void Ctrl_with_Home_or_End_closes_the_list_and_leaves_the_line(Key key)
    {
        var (window, _, editor) = ShowWord("M");

        Press(window, key, RawInputModifiers.Control);

        Lists(editor).Should().BeEmpty();
        editor.CaretOffset.Should().Be(key == Key.End ? editor.Document.TextLength : 0);
        editor.Text.Should().Contain("    x = Abs(M)\r\n");
    }

    [AvaloniaFact]
    public void End_and_Enter_finish_the_line_and_keep_the_word()
    {
        var (window, _, editor) = ShowWord("M");

        Press(window, Key.End);
        Press(window, Key.Return);

        editor.Text.Should().Contain("    x = Abs(M)\r\n    \r\nEnd Sub");
    }

    // A word the list doesn't know, such as a name about to be declared, was replaced by the first item in the list.
    [AvaloniaTheory]
    [InlineData(Key.Tab, "    x = Abs(zz  )")]
    [InlineData(Key.Space, "    x = Abs(zz )")]
    [InlineData(Key.Return, "    x = Abs(zz")]
    public void A_word_the_list_does_not_know_stays_as_typed(Key key, string expected)
    {
        var (window, _, editor) = ShowWord("zz", listed: false);

        Press(window, key);
        if (key == Key.Space) window.KeyTextInput(" ");
        Pump();

        LineOf(editor, "zz").Should().Be(expected);
        Lists(editor).Should().BeEmpty();
    }

    // A whole word is never changed for another, whichever way the line goes on.
    [AvaloniaTheory]
    [InlineData("(")]
    [InlineData(".")]
    [InlineData(",")]
    [InlineData(" ")]
    [InlineData(")")]
    public void A_whole_word_stays_as_typed(string next)
    {
        foreach (var word in new[] { "Mid", "zz" })
        {
            var (window, _, editor) = ShowWord(word, listed: false);
            if (next == " ") Press(window, Key.Space);
            window.KeyTextInput(next);
            Pump();
            LineOf(editor, word).Should().StartWith($"    x = Abs({word}{next}");
        }
    }

    // VB6 has no list open beside a bare word, so Down after Exit Sub is the caret's (#8317). Here Down and Enter made it Exit Then.
    [AvaloniaTheory]
    [InlineData("Mid", Key.Down)]
    [InlineData("mid", Key.Down)]
    [InlineData("Text1", Key.Down)]
    [InlineData("Mid", Key.Up)]
    public void A_finished_word_has_no_list_and_an_arrow_is_the_carets(string word, Key arrow)
    {
        Offer("MsgBox", "Mid", "Text1");
        var (window, _, editor) = ShowWord(word, listed: false);
        var line = editor.TextArea.Caret.Line;

        Press(window, arrow);
        editor.TextArea.Caret.Line.Should().Be(arrow == Key.Down ? line + 1 : line - 1);
        Press(window, Key.Return);

        LineOf(editor, word).Should().Be($"    x = Abs({word})");
    }

    [AvaloniaFact]
    public void The_list_comes_back_when_the_word_goes_on_and_goes_when_Backspace_finishes_it()
    {
        Offer("Mid", "MidLeft");
        var (window, _, editor) = ShowWord("Mid", listed: false);

        window.KeyTextInput("L");
        Pump();
        Lists(editor).Should().ContainSingle();
        Press(window, Key.Back);

        LineOf(editor, "Mid").Should().Be("    x = Abs(Mid)");
        Lists(editor).Should().BeEmpty();
    }

    // A list with nothing in it for the word only covered the lines below (#8707). Complete Word still opens the whole of it, as in VB6.
    [AvaloniaFact]
    public void A_letter_opens_no_list_that_has_nothing_for_the_word()
    {
        var (window, _, editor) = ShowWord("M");
        window.KeyTextInput("x");
        Pump();
        Lists(editor).Should().BeEmpty();
        Press(window, Key.Back);
        Lists(editor).Should().BeEmpty("nobody typed a letter");
        window.KeyTextInput("s");
        Pump();
        Lists(editor).Should().ContainSingle("MsgBox begins with it");
        window.KeyTextInput("_");
        Pump();
        Lists(editor).Should().BeEmpty("nothing begins with Ms_");

        var gesture = ApplicationCommands.CompleteWordCommand.Gestures.Single();
        UiAutomationDriver.PressKey(editor, gesture.Key.ToString(), gesture.KeyModifiers.ToString()).Success.Should().BeTrue();
        Pump();
        Lists(editor).Should().ContainSingle();
    }

    // docs/vb6-fidelity-oracle/complete-word-a-bare-word-and-the-selected-item.md: alphabetical, whatever the case (#9087).
    [AvaloniaTheory]
    [InlineData(false, "MidB,min,MsgBox,mx,Xor")]
    [InlineData(true, "MsgBox,MidB,min,mx,Xor")]
    public void The_list_is_in_alphabetical_order_unless_the_server_sorts_it(bool sorted, string expected)
    {
        lsp.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>()).Returns(
            new[] { "Xor", "mx", "MsgBox", "min", "MidB" }.Select(label => new CompletionItem(label, CompletionItemKind.Function, SortText: sorted ? label == "MsgBox" ? "0" : "1" + label.ToLowerInvariant() : null)).ToArray());
        var (_, _, editor) = ShowWord("m");

        string.Join(",", Lists(editor).Single().CompletionList.CompletionData.Select(item => item.Text)).Should().Be(expected);
    }

    // The same page: as a dictionary has them, an underscore before a digit before a letter, and an accent beside its letter.
    [AvaloniaTheory]
    [InlineData("zq_a zq1 zqa zqa_ zqa_b zqa1 zqa10 zqa2 zqAa zqaB zqaz zqB_ zqb1 zqC zqZ")]
    [InlineData("zqa zq\u00E4 zqab zq\u00E4b zqaz zqb zqe zq\u00E9 zqea zq\u00C9a zqf zqo zq\u00F6 zqp zqs zq\u00DF zqt zqu zq\u00FC zqv zqz")]
    public void Names_stand_as_in_a_dictionary(string expected)
    {
        Offer(expected.Split(' ').OrderBy(name => string.GetHashCode(name, StringComparison.Ordinal)).ToArray());
        var (_, _, editor) = ShowWord("z");

        string.Join(" ", Lists(editor).Single().CompletionList.CompletionData.Select(item => item.Text)).Should().Be(expected);
    }

    // VB6 draws a dotted line around the item that Tab and the first Down take, while none is selected (measured, #9086).
    [AvaloniaFact]
    public void The_item_that_Tab_takes_is_outlined_until_one_is_selected()
    {
        Offer("Left", "Len", "Let");
        var (window, _, editor) = ShowWord("L");
        Outlined().Should().Equal("Left");
        window.KeyTextInput("e");
        Pump();
        Outlined().Should().Equal("Left");
        window.KeyTextInput("t");
        Pump();
        Lists(editor).Should().BeEmpty("Let is whole");
        Press(window, Key.Back);
        window.KeyTextInput("n");
        Pump();
        Press(window, Key.Back);
        window.KeyTextInput("f");
        Pump();
        Outlined().Should().Equal("Left");

        Press(window, Key.Down);

        Outlined().Should().BeEmpty();
        Lists(editor).Single().CompletionList.SelectedItem!.Text.Should().Be("Left");

        IEnumerable<string> Outlined()
        {
            var list = Lists(editor).Single().CompletionList.ListBox!;
            return list.GetRealizedContainers().Where(item => Avalonia.Controls.Primitives.AdornerLayer.GetAdorner(item) is not null).Select(item => ((VbCompletionData)list.ItemFromContainer(item)!).Text);
        }
    }

    // The language's own helper says where a name is being made up (#8707). A letter opens no list there, and Complete Word does, as in VB6.
    [AvaloniaFact]
    public async Task A_letter_opens_no_list_beside_a_name_being_made_up()
    {
        var editing = Substitute.For<HexIDE.Language.ILanguageEditing>();
        editing.NewNamesFor(DocumentLanguage.Vb6).IsNewName(Arg.Any<string>(), Arg.Any<int>())
            .Returns(call => call.Arg<string>()[..call.Arg<int>()].EndsWith("Dim ", StringComparison.Ordinal));
        var (window, _, editor) = Show(languageEditing: editing);
        var line = editor.Document.GetLineByOffset(editor.CaretOffset);
        editor.Document.Replace(line.Offset, line.Length, "    Dim ");
        editor.CaretOffset = line.EndOffset;
        lsp.ClearReceivedCalls();

        window.KeyTextInput("M");
        Pump();
        Lists(editor).Should().BeEmpty();
        await lsp.DidNotReceive().RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>());

        var gesture = ApplicationCommands.CompleteWordCommand.Gestures.Single();
        UiAutomationDriver.PressKey(editor, gesture.Key.ToString(), gesture.KeyModifiers.ToString()).Success.Should().BeTrue();
        Pump();
        Lists(editor).Should().ContainSingle();
        window.KeyTextInput("i");
        Pump();
        Lists(editor).Should().ContainSingle("Complete Word opened it").Which.CompletionList.SelectedItem!.Text.Should().Be("Mid");
    }

    // The list was still on its way, and opened after all, on whatever line the caret had got to (#8317).
    [AvaloniaTheory]
    [InlineData(Key.Escape, false)]
    [InlineData(Key.Escape, true)]
    [InlineData(Key.Down, false)]
    [InlineData(Key.Up, false)]
    public async Task A_list_on_its_way_stays_shut_after_Esc_or_an_arrow(Key key, bool overAnOpenList)
    {
        var (window, _, editor) = ShowWord(overAnOpenList ? "M" : "", listed: overAnOpenList);
        var answer = new TaskCompletionSource<CompletionItem[]>();
        lsp.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>()).Returns(answer.Task);
        window.KeyTextInput(overAnOpenList ? "i" : "M");
        Pump();
        var pending = CodeEditorView.PendingKeyRequestsOf(editor)!;

        Press(window, key);
        answer.SetResult([new CompletionItem("MsgBox", CompletionItemKind.Function), new CompletionItem("Mid", CompletionItemKind.Function)]);
        await pending.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Pump();

        Lists(editor).Should().BeEmpty();
    }

    // The list asked for with the dot was still on its way, and the I took over its kind: Enter made it If (#9095).
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_list_on_its_way_hands_nothing_to_the_next_word(bool byDot)
    {
        Offer("If", "Integer");
        var never = new TaskCompletionSource<CompletionItem[]>();
        lsp.CompletionTriggerCharacters(Arg.Any<string>()).Returns(new[] { "." });
        lsp.RequestCompletionForTriggerAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(never.Task);
        var (window, _, editor) = Show();
        var line = editor.Document.GetLineByOffset(editor.CaretOffset);
        editor.Document.Replace(line.Offset, line.Length, byDot ? "Te" : "");
        editor.CaretOffset = line.EndOffset;
        if (byDot)
        {
            window.KeyTextInput(".");
            Pump();
            Press(window, Key.Back);
        }
        else
        {
            lsp.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>()).Returns(never.Task);
            var gesture = ApplicationCommands.CompleteWordCommand.Gestures.Single();
            UiAutomationDriver.PressKey(editor, gesture.Key.ToString(), gesture.KeyModifiers.ToString()).Success.Should().BeTrue();
            Pump();
            Offer("If", "Integer");
        }
        Press(window, Key.Enter);

        window.KeyTextInput("I");
        Pump();
        Lists(editor).Should().ContainSingle().Which.CompletionList.SelectedItem.Should().BeNull("a letter opened it");
        Press(window, Key.Enter);

        editor.Text.Should().NotContain("If");
        never.SetResult([]);
    }

    // After a dot VB6's list stays beside a finished word, and Down and Enter take the next item (docs/vb6-fidelity-oracle, #8317).
    [AvaloniaTheory]
    [InlineData(false, "    thing.Text")]
    [InlineData(true, "    thing.ToolTipText")]
    public void After_a_dot_Down_is_a_choice_in_the_list(bool down, string expected)
    {
        lsp.CompletionTriggerCharacters(Arg.Any<string>()).Returns(new[] { "." });
        CompletionItem[] items = [new("Tag", CompletionItemKind.Property), new("Text", CompletionItemKind.Property), new("ToolTipText", CompletionItemKind.Property)];
        lsp.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>()).Returns(items);
        lsp.RequestCompletionForTriggerAsync(Arg.Any<string>(), Arg.Any<Position>(), ".", Arg.Any<CancellationToken>()).Returns(items);
        var (window, _, editor) = Show();
        var line = editor.Document.GetLineByOffset(editor.CaretOffset);
        editor.Document.Replace(line.Offset, line.Length, "    thing");
        editor.CaretOffset = line.EndOffset;
        foreach (var letter in ".Text")
        {
            window.KeyTextInput(letter.ToString());
            Pump();
        }
        Lists(editor).Should().ContainSingle();

        if (down) Press(window, Key.Down);
        Press(window, Key.Return);

        LineOf(editor, "thing").Should().Be(expected);
    }

    // Choosing with the arrows still puts the item in.
    [AvaloniaFact]
    public void An_item_chosen_with_the_arrows_is_put_in()
    {
        var (window, _, editor) = ShowWord("M");

        Press(window, Key.Down);
        Press(window, Key.Down);
        Press(window, Key.Tab);

        LineOf(editor, "Abs").Should().Be("    x = Abs(MsgBox)");
    }

    private (Window Window, CodeEditorView View, TextEditor Editor) ShowAfterDot(string typed, params string[] members)
    {
        lsp.CompletionTriggerCharacters(Arg.Any<string>()).Returns(new[] { "." });
        var items = members.Select(label => new CompletionItem(label, CompletionItemKind.Property)).ToArray();
        lsp.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>()).Returns(items);
        lsp.RequestCompletionForTriggerAsync(Arg.Any<string>(), Arg.Any<Position>(), ".", Arg.Any<CancellationToken>()).Returns(items);
        var shown = Show();
        var line = shown.Editor.Document.GetLineByOffset(shown.Editor.CaretOffset);
        shown.Editor.Document.Replace(line.Offset, line.Length, "    thing");
        shown.Editor.CaretOffset = line.EndOffset;
        foreach (var letter in "." + typed)
        {
            shown.Window.KeyTextInput(letter.ToString());
            Pump();
        }
        Lists(shown.Editor).Should().ContainSingle();
        return shown;
    }

    private static void CompleteWord(TextEditor editor)
    {
        var gesture = ApplicationCommands.CompleteWordCommand.Gestures.Single();
        UiAutomationDriver.PressKey(editor, gesture.Key.ToString(), gesture.KeyModifiers.ToString()).Success.Should().BeTrue();
        Pump();
    }

    // The list stretched itself over all of the pasted text, whose last word was a member too, and Enter put that one in place of the whole.
    [AvaloniaTheory]
    [InlineData("Label1.Caption", Key.Return)]
    [InlineData("Label1.Caption", Key.Tab)]
    [InlineData("Caption", Key.Space)]
    [InlineData("Cap", Key.Return)]
    public void A_paste_beside_an_open_list_shuts_it(string pasted, Key key)
    {
        var (window, _, editor) = ShowAfterDot("", "Caption", "Name");

        editor.TextArea.Selection.ReplaceSelectionWithText(pasted);
        Pump();
        Lists(editor).Should().BeEmpty();
        Press(window, key);

        LineOf(editor, "thing").Should().StartWith("    thing." + pasted);
    }

    // What an input method or a dead key makes comes as typed text, several characters at once at times, and is no paste.
    [AvaloniaTheory]
    [InlineData("\u00E9", "\u00E9lan")]
    [InlineData("\u4E2D\u6587", "\u4E2D\u6587\u540D")]
    public void Text_from_an_input_method_goes_on_with_the_list(string typed, string item)
    {
        var (window, _, editor) = ShowAfterDot("", "Tag", item);

        window.KeyTextInput(typed);
        Pump();

        Lists(editor).Should().ContainSingle().Which.CompletionList.SelectedItem!.Text.Should().Be(item);
        Press(window, Key.Tab);
        LineOf(editor, "thing").Should().Be("    thing." + item);
    }

    // The word before had shut its list inside the caret's own move, and what it outlined stood on for the next one: Down and Tab did nothing there.
    [AvaloniaTheory]
    [InlineData(Key.Down)]
    [InlineData(Key.Tab)]
    public void The_list_after_a_finished_word_answers_to_Down_and_Tab(Key key)
    {
        var (window, _, editor) = ShowWord("Mid", listed: false);
        window.KeyTextInput("(");
        Offer("Left", "Right");
        CompleteWord(editor);
        var list = Lists(editor).Single().CompletionList;
        list.SelectedItem.Should().BeNull();

        Press(window, key);

        if (key == Key.Down)
            list.SelectedItem.Should().BeSameAs(list.CompletionData[0]);
        else
            LineOf(editor, "Mid").Should().Be("    x = Abs(Mid(Left)");
    }

    // One Esc for the list, and one more for the parameter info under it.
    [AvaloniaFact]
    public void Esc_shuts_the_list_and_leaves_the_parameter_info()
    {
        var (window, _, editor) = ShowWord("Mid", listed: false);
        window.KeyTextInput("(");
        Pump();
        Info().Should().ContainSingle();
        window.KeyTextInput("M");
        Pump();
        Lists(editor).Should().ContainSingle();
        Info().Should().ContainSingle();

        Press(window, Key.Escape);
        Lists(editor).Should().BeEmpty();
        Info().Should().ContainSingle();
        Press(window, Key.Escape);
        Info().Should().BeEmpty();

        IEnumerable<OverloadInsightWindow> Info() => CodeEditorView.OpenPopupsOf(editor).OfType<OverloadInsightWindow>().Where(info => info.IsOpen);
    }

    // As in VB6, Shift+Enter does what Enter does (measured, docs/vb6-fidelity-oracle/the-completion-list-when-it-opens-and-what-each-key-does.md).
    [AvaloniaTheory]
    [InlineData("Te", "    thing.Text")]
    [InlineData("Zz", "    thing.Zz")]
    public void Shift_and_Enter_take_the_item_and_go_on_to_a_new_line(string typed, string expected)
    {
        var (window, _, editor) = ShowAfterDot(typed, "Tag", "Text");
        var lines = editor.Document.LineCount;

        Press(window, Key.Return, RawInputModifiers.Shift);

        LineOf(editor, "thing").Should().Be(expected);
        editor.Document.LineCount.Should().Be(lines + 1);
    }

    [AvaloniaFact]
    public void Shift_and_Enter_beside_a_bare_word_are_a_new_line()
    {
        var (window, _, editor) = ShowWord("Mi");

        Press(window, Key.Return, RawInputModifiers.Shift);

        editor.Text.ReplaceLineEndings("\n").Should().Contain("    x = Abs(Mi\n");
    }

    // A finger selects as it's lifted, so a press alone took the item that was selected before.
    [AvaloniaFact]
    public void A_tap_on_an_item_takes_that_one()
    {
        var (_, _, editor) = ShowAfterDot("M", [.. Enumerable.Range(10, 9).Select(i => "Member" + i)]);
        var item = Lists(editor).Single().CompletionList.ListBox!.ContainerFromIndex(2)!;
        var top = TopLevel.GetTopLevel(item)!;
        var at = item.TranslatePoint(new Point(3, 3), top)!.Value;

        item.RaiseEvent(new PointerPressedEventArgs(item, new Pointer(7, PointerType.Touch, true), top, at, 0,
            new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed), KeyModifiers.None));
        LineOf(editor, "thing").Should().Be("    thing.M");
        item.RaiseEvent(new PointerReleasedEventArgs(item, new Pointer(7, PointerType.Touch, true), top, at, 1,
            new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased), KeyModifiers.None, MouseButton.Left));
        Pump();

        LineOf(editor, "thing").Should().Be("    thing.Member12");
        Lists(editor).Should().BeEmpty();
    }

    // Any press in the list took the selected item, the scroll bar's too.
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void Only_a_click_on_an_item_takes_it(bool scrollBar)
    {
        var (_, _, editor) = ShowAfterDot("M", [.. Enumerable.Range(10, 60).Select(i => "Member" + i)]);
        var list = Lists(editor).Single().CompletionList;
        list.SelectedItem.Should().NotBeNull();
        var box = list.ListBox!;
        box.UpdateLayout();
        Control on = scrollBar
            ? box.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ScrollBar>().Single(bar => bar.Orientation == Avalonia.Layout.Orientation.Vertical)
            : box.ContainerFromIndex(2)!;
        var top = TopLevel.GetTopLevel(on)!;
        var at = on.TranslatePoint(new Avalonia.Point(3, 3), top)!.Value;

        top.MouseDown(at, MouseButton.Left);
        top.MouseUp(at, MouseButton.Left);
        Pump();

        Lists(editor).Count().Should().Be(scrollBar ? 1 : 0);
        LineOf(editor, "thing").Should().Be(scrollBar ? "    thing.M" : "    thing.Member12");
    }

    // `Private c` can still become Const, but the item that Tab would take there is Call.
    [AvaloniaTheory]
    [InlineData("c", 0)]
    [InlineData("con", 1)]
    public void Behind_Private_a_list_opens_only_for_a_word_that_may_stand_there(string typed, int lists)
    {
        Offer("Call", "Case", "Const");
        var editing = Substitute.For<HexIDE.Language.ILanguageEditing>();
        editing.NewNamesFor(DocumentLanguage.Vb6).IsNewName(Arg.Any<string>(), Arg.Any<int>()).Returns(call =>
        {
            var word = new string(call.Arg<string>()[call.Arg<int>()..].TakeWhile(char.IsLetterOrDigit).ToArray());
            return !"Const".StartsWith(word, StringComparison.OrdinalIgnoreCase);
        });
        var (window, _, editor) = Show(languageEditing: editing);
        var line = editor.Document.GetLineByOffset(editor.CaretOffset);
        editor.Document.Replace(line.Offset, line.Length, "Private ");
        editor.CaretOffset = line.EndOffset;

        foreach (var letter in typed)
        {
            window.KeyTextInput(letter.ToString());
            Pump();
        }

        Lists(editor).Should().HaveCount(lists);
    }

    private void Offer(params string[] labels) =>
        lsp.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns(labels.Select(label => new CompletionItem(label, CompletionItemKind.Function)).ToArray());

    /// <summary>A line <c>x = Abs()</c> with <paramref name="word"/> just typed between the brackets, and the list open on it unless it's said not to be.</summary>
    private (Window Window, CodeEditorView View, TextEditor Editor) ShowWord(string word, bool listed = true)
    {
        var shown = Show();
        var editor = shown.Editor;
        var line = editor.Document.GetLineByOffset(editor.CaretOffset);
        editor.Document.Replace(line.Offset, line.Length, "    x = Abs()");
        editor.CaretOffset = line.EndOffset - 1;
        foreach (var letter in word)
        {
            shown.Window.KeyTextInput(letter.ToString());
            Pump();
        }
        Lists(editor).Should().HaveCount(listed ? 1 : 0);
        return shown;
    }

    private static IEnumerable<CompletionWindow> Lists(TextEditor editor) =>
        CodeEditorView.OpenPopupsOf(editor).OfType<CompletionWindow>().Where(list => list.IsOpen);

    private static string LineOf(TextEditor editor, string text) =>
        editor.Document.GetText(editor.Document.GetLineByOffset(editor.Text.IndexOf(text, StringComparison.Ordinal)));

    private static void Press(Window window, Key key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPress(key, modifiers, PhysicalKey.None, null);
        window.KeyRelease(key, modifiers, PhysicalKey.None, null);
        Pump();
    }

    private static void Pump()
    {
        for (var i = 0; i < 10; i++)
            Dispatcher.UIThread.RunJobs();
    }

    // Off-state reference: docs/vb6-fidelity-oracle/complete-word-a-bare-word-and-the-selected-item.md.
    [AvaloniaFact]
    public async Task ListMembersAsYouTypeOffMakesNoCompletionRequest()
    {
        var (window, _, editor) = Show(lettersOpenCompletion: false);
        editor.Text = "";
        editor.CaretOffset = 0;
        lsp.ClearReceivedCalls();
        foreach (var ch in "tot")
        {
            window.KeyTextInput(ch.ToString());
            Pump();
        }
        CodeEditorView.OpenPopupsOf(editor).OfType<CompletionWindow>().Should().BeEmpty();
        await lsp.DidNotReceive().RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>());
        await lsp.DidNotReceive().RequestCompletionForTriggerAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        editor.Text.Should().Be("tot");
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ListMembersAsYouTypeOffRefreshesTriggeredList(bool pending)
    {
        lsp.CompletionTriggerCharacters(Arg.Any<string>()).Returns(new[] { "." });
        var answer = new TaskCompletionSource<CompletionItem[]>();
        CompletionItem[] items = [new CompletionItem("member", CompletionItemKind.Field), new CompletionItem("method", CompletionItemKind.Method)];
        lsp.RequestCompletionForTriggerAsync(Arg.Any<string>(), Arg.Any<Position>(), ".", Arg.Any<CancellationToken>())
            .Returns(pending ? answer.Task : Task.FromResult(items));
        lsp.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>()).Returns(items);
        var (window, _, editor) = Show(lettersOpenCompletion: false);
        editor.Text = "";
        editor.CaretOffset = 0;
        editor.Text = "object";
        editor.CaretOffset = editor.Text.Length;
        lsp.ClearReceivedCalls();
        window.KeyTextInput(".");
        Pump();
        var request = CodeEditorView.PendingKeyRequestsOf(editor);
        if (!pending) CodeEditorView.OpenPopupsOf(editor).OfType<CompletionWindow>().Should().ContainSingle();
        window.KeyTextInput("m");
        Pump();
        if (pending)
        {
            answer.SetResult(items);
            await request!.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            Pump();
        }
        await lsp.Received(1).RequestCompletionForTriggerAsync(Arg.Any<string>(), Arg.Any<Position>(), ".", Arg.Any<CancellationToken>());
        await lsp.Received(1).RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>());
        CodeEditorView.OpenPopupsOf(editor).OfType<CompletionWindow>().Should().ContainSingle().Which.CompletionList.SelectedItem
            .Should().BeOfType<VbCompletionData>().Which.Text.Should().Be("member");
        editor.Text.Should().Be("object.m");
    }

    [AvaloniaFact]
    public async Task ListMembersAsYouTypeOffAllowsCompleteWordAndRefresh()
    {
        lsp.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>()).Returns(
            [new CompletionItem("total", CompletionItemKind.Variable), new CompletionItem("totalCount", CompletionItemKind.Variable)]);
        var (window, _, editor) = Show(lettersOpenCompletion: false);
        editor.Text = "";
        editor.CaretOffset = 0;
        editor.Text = "tot";
        editor.CaretOffset = 3;
        lsp.ClearReceivedCalls();
        var gesture = HexIDE.ApplicationCommands.CompleteWordCommand.Gestures.Single();
        HexIDE.Automation.UiAutomationDriver.PressKey(editor, gesture.Key.ToString(), gesture.KeyModifiers.ToString()).Success.Should().BeTrue();
        Pump();
        CodeEditorView.OpenPopupsOf(editor).OfType<CompletionWindow>().Should().ContainSingle();
        window.KeyTextInput("a");
        Pump();
        await lsp.Received(2).RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>());
        CodeEditorView.OpenPopupsOf(editor).OfType<CompletionWindow>().Should().ContainSingle().Which.CompletionList.SelectedItem
            .Should().BeOfType<VbCompletionData>().Which.Text.Should().Be("total");
        editor.Text.Should().Be("tota");
    }

    [AvaloniaFact]
    public async Task Mac_factory_complete_word_gesture_reaches_the_code_editor()
    {
        var gestures = ApplicationCommands.CompleteWordCommand.Gestures;
        var original = gestures.ToArray();
        gestures.Clear();
        gestures.Add(ApplicationCommands.GetCompleteWordKeyGesture(isMacOS: true));
        try
        {
            var (_, _, editor) = Show(lettersOpenCompletion: false);
            lsp.ClearReceivedCalls();

            // The non-macOS factory chord is Control+Space, also expected on macOS.
            var controlSpace = ApplicationCommands.GetCompleteWordKeyGesture(isMacOS: false);
            UiAutomationDriver.PressKey(editor, controlSpace.Key.ToString(), controlSpace.KeyModifiers.ToString())
                .Success.Should().BeTrue();
            Pump();

            await lsp.Received(1).RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>());
            CodeEditorView.OpenPopupsOf(editor).OfType<CompletionWindow>().Should().ContainSingle();
        }
        finally
        {
            gestures.Clear();
            foreach (var gesture in original)
                gestures.Add(gesture);
        }
    }

    [AvaloniaTheory]
    [InlineData("Ms", 2, 0)]
    [InlineData("Ms", 1, 0)]
    [InlineData("Ms", 0, 0)]
    [InlineData("c.Ms", 4, 2)]
    [InlineData("c.", 2, 2)]
    [InlineData("UBound(Ms", 9, 7)]
    [InlineData("UBound(", 7, 7)]
    public async Task Completion_requests_the_start_of_the_word(string source, int caret, int start)
    {
        var (_, view, editor) = Show();
        editor.Text = "Option Explicit\n" + source;
        editor.CaretOffset = editor.Document.GetOffset(2, caret + 1);
        lsp.ClearReceivedCalls();

        view.TriggerCompletion();
        Pump();

        await lsp.Received(1).RequestCompletionAsync(Arg.Any<string>(), new Position(1, start),
            Arg.Any<CancellationToken>());
    }

    [AvaloniaFact]
    public void An_open_completion_list_is_in_the_tree_under_its_editor_and_its_items_can_be_found_and_selected()
    {
        var (window, view, editor) = Show();
        UiAutomationDriver.Find(UiAutomationDriver.Dump(window, "Window", 60, interactiveOnly: false), "MsgBox", 50)
            .Total.Should().Be(0, "the premise: no list is open yet");

        view.TriggerCompletion();
        Pump();

        var tree = UiAutomationDriver.Dump(window, "Window", 60, interactiveOnly: false);
        var editorPath = UiAutomationDriver.Find(tree, "TextEditor", 50).Matches.Single().Path;
        // Headless hosts a popup in the window's overlay layer, where the walk also meets it; on the desktop the list is
        // a window of its own, which the walk reaches only from its editor, so that copy is the one asserted.
        // The item is named by its text, so its path says which it is (#942 review), rather than ListItem[#0].
        var itemPath = UiAutomationDriver.Find(tree, "MsgBox", 50).Matches
            .Should().ContainSingle(n => n.Path.StartsWith(editorPath + "/", StringComparison.Ordinal) && n.Path.EndsWith("/ListItem[MsgBox]", StringComparison.Ordinal),
                "the list is the editor's, where it opens on screen").Subject.Path;

        var (control, error) = UiAutomationDriver.Resolve(window, itemPath);
        control.Should().NotBeNull(error);
        var selected = UiAutomationDriver.Interact(control!, "select", null);
        selected.Success.Should().BeTrue(selected.Error);
        var list = CodeEditorView.OpenPopupsOf(editor).OfType<CompletionWindow>().Single().CompletionList;
        list.SelectedItem.Should().BeOfType<VbCompletionData>().Which.Text.Should().Be("MsgBox");
    }

    [AvaloniaFact]
    public void Completion_description_is_readable_under_the_list_after_selecting_an_item()
    {
        var (window, view, editor) = Show();
        view.TriggerCompletion();
        Pump();
        var tree = UiAutomationDriver.Dump(window, "Window", 60, interactiveOnly: false);
        var editorPath = UiAutomationDriver.Find(tree, "TextEditor", 50).Matches.Single().Path;
        var itemPath = UiAutomationDriver.Find(tree, "Mid", 50).Matches.Single(n =>
            n.Path.StartsWith(editorPath + "/", StringComparison.Ordinal) &&
            n.Path.EndsWith("/ListItem[Mid]", StringComparison.Ordinal)).Path;
        var (item, error) = UiAutomationDriver.Resolve(window, itemPath);
        item.Should().NotBeNull(error);
        UiAutomationDriver.Interact(item!, "select", null).Success.Should().BeTrue();
        Pump();

        var list = CodeEditorView.OpenPopupsOf(editor).OfType<CompletionWindow>().Single().CompletionList;
        var listPath = UiAutomationDriver.Find(tree, "PART_ListBox", 50).Matches
            .Single(n => n.Path.StartsWith(editorPath + "/", StringComparison.Ordinal)).Path;
        var description = UiAutomationDriver.Find(
            UiAutomationDriver.Dump(window, "Window", 60, interactiveOnly: false),
            "Returns part of a string.", 50).Matches.Should().ContainSingle(n =>
                n.Path.StartsWith(listPath + "/", StringComparison.Ordinal)).Subject;
        var (text, resolveError) = UiAutomationDriver.Resolve(window, description.Path);
        text.Should().NotBeNull(resolveError);
        text.Should().BeOfType<TextBlock>().Which.Text.Should().Be("Returns part of a string.");

        list.SelectedItem = list.CompletionData.Single(i => i.Text == "MsgBox");
        Pump();
        UiAutomationDriver.Find(UiAutomationDriver.Dump(window, "Window", 60, interactiveOnly: false),
            "Returns part of a string.", 50).Total.Should().Be(0, "an item without a description closes the tooltip");
    }

    [AvaloniaFact]
    public void Double_click_commits_the_completion_item_into_the_document()
    {
        var (window, view, editor) = Show();
        view.TriggerCompletion();
        Pump();
        var tree = UiAutomationDriver.Dump(window, "Window", 60, interactiveOnly: false);
        var editorPath = UiAutomationDriver.Find(tree, "TextEditor", 50).Matches.Single().Path;
        var itemPath = UiAutomationDriver.Find(tree, "Mid", 50).Matches.Single(n =>
            n.Path.StartsWith(editorPath + "/", StringComparison.Ordinal) &&
            n.Path.EndsWith("/ListItem[Mid]", StringComparison.Ordinal)).Path;
        var (item, error) = UiAutomationDriver.Resolve(window, itemPath);
        item.Should().NotBeNull(error);

        var outcome = UiAutomationDriver.Interact(item!, "double_click", null);
        outcome.Success.Should().BeTrue(outcome.Error);
        Pump();

        // The item is committed. Whether it replaces the typed M or appends to it, as the list does today, is #941's,
        // so this accepts either rather than pinning that defect.
        editor.Document.Text.ReplaceLineEndings("\n").Should().MatchRegex(@"\n    M?Mid\n");
        CodeEditorView.OpenPopupsOf(editor).Should().BeEmpty();
    }

    [AvaloniaFact]
    public void Collapse_on_the_editor_does_not_call_an_open_completion_list_nothing_to_close()
    {
        // The editor owns a context flyout, so collapse on it answered "the flyout was not open; there is nothing to
        // close" while the dump showed the list open under it (#949 review).
        var (_, view, editor) = Show();
        view.TriggerCompletion();
        Pump();

        var outcome = UiAutomationDriver.Interact(editor, "collapse", null);

        outcome.Success.Should().BeFalse();
        outcome.Error.Should().EndWith("has a popup open that collapse does not close, such as the completion list; press_key Escape closes it");
        CodeEditorView.OpenPopupsOf(editor).Should().NotBeEmpty();
    }

    [AvaloniaFact]
    public void Open_parameter_info_is_in_the_tree_under_its_editor()
    {
        var (window, _, editor) = Show();
        editor.TextArea.Caret.Offset = editor.Document.Text.IndexOf("    M", StringComparison.Ordinal) + 5;
        editor.Document.Insert(editor.TextArea.Caret.Offset, "sgBox");

        editor.TextArea.RaiseEvent(new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = "(" });
        Pump();

        var tree = UiAutomationDriver.Dump(window, "Window", 60, interactiveOnly: false);
        var editorPath = UiAutomationDriver.Find(tree, "TextEditor", 50).Matches.Single().Path;
        UiAutomationDriver.Find(tree, "Prompt", 50).Matches.Should().Contain(
            n => n.Path.StartsWith(editorPath + "/", StringComparison.Ordinal), "the signature's text is under its editor");
    }

    [AvaloniaFact]
    public void A_closed_list_leaves_the_tree()
    {
        var (window, view, editor) = Show();
        view.TriggerCompletion();
        Pump();
        UiAutomationDriver.Find(UiAutomationDriver.Dump(window, "Window", 60, interactiveOnly: false), "MsgBox", 50)
            .Total.Should().BeGreaterThan(0, "the premise: the list is open");

        editor.TextArea.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape });
        Pump();

        UiAutomationDriver.Find(UiAutomationDriver.Dump(window, "Window", 60, interactiveOnly: false), "MsgBox", 50)
            .Total.Should().Be(0);
    }

    [AvaloniaFact]
    public void Parameter_info_and_the_list_typing_an_argument_opens_are_both_in_the_tree()
    {
        // MsgBox(M: the ( opens the call's parameter info, the M a list, and the parameter info stays while the caret
        // is in the call. Reporting the list alone left the signature unseen (#942 review).
        var (window, _, editor) = Show();
        editor.Document.Insert(editor.TextArea.Caret.Offset, "sgBox");
        editor.TextArea.RaiseEvent(new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = "(" });
        Pump();
        editor.TextArea.RaiseEvent(new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = "M" });
        Pump();

        CodeEditorView.OpenPopupsOf(editor).Should().HaveCount(2, "the premise: both are open");
        var tree = UiAutomationDriver.Dump(window, "Window", 60, interactiveOnly: false);
        var editorPath = UiAutomationDriver.Find(tree, "TextEditor", 50).Matches.Single().Path;
        bool UnderEditor(string text) => UiAutomationDriver.Find(tree, text, 50).Matches
            .Any(n => n.Path.StartsWith(editorPath + "/", StringComparison.Ordinal));
        UnderEditor("Prompt").Should().BeTrue("the signature is still on screen");
        UnderEditor("MsgBox").Should().BeTrue("and so is the list");
    }

    [AvaloniaFact]
    public void An_item_is_selected_by_its_text()
    {
        var (window, view, editor) = Show();
        view.TriggerCompletion();
        Pump();

        var tree = UiAutomationDriver.Dump(window, "Window", 60, interactiveOnly: false);
        var editorPath = UiAutomationDriver.Find(tree, "TextEditor", 50).Matches.Single().Path;
        var itemPath = UiAutomationDriver.Find(tree, "Mid", 50).Matches
            .Single(n => n.Path.StartsWith(editorPath + "/", StringComparison.Ordinal) && n.Path.EndsWith("/ListItem[Mid]", StringComparison.Ordinal)).Path;
        var listPath = itemPath[..itemPath.IndexOf("/ListItem[", StringComparison.Ordinal)];
        var (list, error) = UiAutomationDriver.Resolve(window, listPath);
        list.Should().NotBeNull(error);

        var selected = UiAutomationDriver.Interact(list!, "select", "Mid");

        selected.Success.Should().BeTrue(selected.Error);
        CodeEditorView.OpenPopupsOf(editor).OfType<CompletionWindow>().Single().CompletionList.SelectedItem
            .Should().BeOfType<VbCompletionData>().Which.Text.Should().Be("Mid");
    }

    [AvaloniaTheory]
    [InlineData("' Typed on Wayland: Hello_1 (ok)! [a+b]")]
    [InlineData("Rem Typed on Wayland")]
    [InlineData("Rem: Typed on Wayland")]
    [InlineData("x = \"Typed on Wayland\"")]
    [InlineData("x = \"a \"\" on Wayland\"")]
    public void Typing_free_text_does_not_accept_completions(string typed)
    {
        lsp.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>()).Returns(
            [new CompletionItem("On Error", CompletionItemKind.Keyword)]);
        lsp.RequestSignatureHelpAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>(), Arg.Any<string?>())
            .Returns(Task.FromResult<SignatureHelp?>(null));
        var (window, view, editor) = Show();
        var vm = (CodeEditorViewModel)view.DataContext!;
        vm.ReplaceBody("");
        editor.CaretOffset = editor.Document.TextLength;
        foreach (var ch in typed)
        {
            if (ch == ' ') window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, null);
            window.KeyTextInput(ch.ToString());
            if (ch == ' ') window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, null);
            Pump();
        }
        vm.BufferBody.Should().Be(typed);
        CodeEditorView.OpenPopupsOf(editor).Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData("Rem", false)]
    [InlineData("Rem ", true)]
    [InlineData("x.Rem ", false)]
    public void Typing_Rem_only_suppresses_completion_after_a_comment_delimiter(string typed, bool freeText)
    {
        lsp.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>()).Returns(
            [new CompletionItem("Remove", CompletionItemKind.Method)]);
        var (window, view, editor) = Show();
        editor.Text = "";
        foreach (var ch in typed)
        {
            window.KeyTextInput(ch.ToString());
            Pump();
        }
        view.TriggerCompletion();
        Pump();
        CodeEditorView.OpenPopupsOf(editor).Any().Should().Be(!freeText);
        editor.Text.Should().Be(typed);
    }

    // VB6 SP6 opens no list for a bare word. HexIDE shows one, without selecting a match, until the word is whole, so Space preserves x.
    // Measured: docs/vb6-fidelity-oracle/complete-word-a-bare-word-and-the-selected-item.md (#3613).
    [AvaloniaFact]
    public void Space_after_a_whole_word_match_keeps_the_typed_word()
    {
        lsp.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>()).Returns(
            [new CompletionItem("Xor", CompletionItemKind.Keyword), new CompletionItem("x", CompletionItemKind.Variable)]);
        var (window, view, editor) = Show();
        var vm = (CodeEditorViewModel)view.DataContext!;
        const string body = "Private Sub Foo()\r\n    Dim x As Object\r\n    \r\nEnd Sub";
        vm.ReplaceBody(body);
        editor.CaretOffset = editor.Document.TextLength - "\r\nEnd Sub".Length;
        window.KeyTextInput("x");
        Pump();
        CodeEditorView.OpenPopupsOf(editor).Should().BeEmpty("x is whole (#8317)");
        window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, null);
        window.KeyTextInput(" ");
        window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, null);
        Pump();
        vm.BufferBody.ReplaceLineEndings("\n").Should().Be("Private Sub Foo()\n    Dim x As Object\n    x \nEnd Sub");
    }

    [AvaloniaTheory]
    [InlineData(Key.Space, "tot ")]
    [InlineData(Key.Tab, "total")]
    [InlineData(Key.Return, "tot\n")]
    public void Letter_opened_completion_leaves_the_matching_item_unselected(Key key, string expected)
    {
        lsp.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>()).Returns(
            [new CompletionItem("Trim", CompletionItemKind.Function), new CompletionItem("total", CompletionItemKind.Variable)]);
        var (window, _, editor) = Show();
        editor.Text = "";
        editor.CaretOffset = 0;
        foreach (var ch in "tot")
        {
            window.KeyTextInput(ch.ToString());
            Pump();
        }

        var list = CodeEditorView.OpenPopupsOf(editor).OfType<CompletionWindow>().Single().CompletionList;
        list.SelectedItem.Should().BeNull();
        // The caret can move within the same word without selecting it or losing the Tab target.
        window.KeyPress(Key.Left, RawInputModifiers.None, PhysicalKey.ArrowLeft, null);
        window.KeyRelease(Key.Left, RawInputModifiers.None, PhysicalKey.ArrowLeft, null);
        window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
        window.KeyRelease(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
        list.SelectedItem.Should().BeNull();

        window.KeyPress(key, RawInputModifiers.None, PhysicalKey.None, null);
        if (key == Key.Space) window.KeyTextInput(" ");
        window.KeyRelease(key, RawInputModifiers.None, PhysicalKey.None, null);
        Pump();

        editor.Text.ReplaceLineEndings("\n").Should().Be(expected);
        CodeEditorView.OpenPopupsOf(editor).Should().BeEmpty();
    }

    // VB6 SP6, measured for #3056: in a list with an item outlined and nothing selected, the first Down selects the
    // outlined item rather than the one below it, or the top of the list.
    [AvaloniaTheory]
    [InlineData(Key.Down)]
    [InlineData(Key.Up)]
    public void The_first_arrow_in_a_letter_opened_list_selects_the_outlined_item(Key key)
    {
        lsp.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>()).Returns(
            [new CompletionItem("Abs", CompletionItemKind.Function), new CompletionItem("Trim", CompletionItemKind.Function),
                new CompletionItem("total", CompletionItemKind.Variable), new CompletionItem("zebra", CompletionItemKind.Variable)]);
        var (window, _, editor) = Show();
        editor.Text = "";
        editor.CaretOffset = 0;
        foreach (var ch in "tot")
        {
            window.KeyTextInput(ch.ToString());
            Pump();
        }

        var list = CodeEditorView.OpenPopupsOf(editor).OfType<CompletionWindow>().Single().CompletionList;
        list.SelectedItem.Should().BeNull();
        window.KeyPress(key, RawInputModifiers.None, PhysicalKey.None, null);
        window.KeyRelease(key, RawInputModifiers.None, PhysicalKey.None, null);
        Pump();
        list.SelectedItem.Should().BeOfType<VbCompletionData>().Which.Text.Should().Be("total");
        editor.Text.Should().Be("tot");
    }

    [AvaloniaFact]
    public void Complete_word_selects_a_prefix_after_letter_opened_completion()
    {
        lsp.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>()).Returns(
            [new CompletionItem("zeta1", CompletionItemKind.Variable), new CompletionItem("zeta2", CompletionItemKind.Variable),
                new CompletionItem("zebra", CompletionItemKind.Variable)]);
        var (window, _, editor) = Show();
        editor.Text = "";
        editor.CaretOffset = 0;
        foreach (var ch in "ze")
        {
            window.KeyTextInput(ch.ToString());
            Pump();
        }

        var gesture = ApplicationCommands.CompleteWordCommand.Gestures.Single();
        UiAutomationDriver.PressKey(editor, gesture.Key.ToString(), gesture.KeyModifiers.ToString()).Success.Should().BeTrue();
        Pump();
        CodeEditorView.OpenPopupsOf(editor).OfType<CompletionWindow>().Single().CompletionList.SelectedItem
            .Should().BeOfType<VbCompletionData>().Which.Text.Should().Be("zebra");

        window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, null);
        window.KeyTextInput(" ");
        window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, null);
        Pump();
        editor.Text.Should().Be("zebra ");
    }

    // Measured: docs/vb6-fidelity-oracle/a-lone-cr-or-lf-in-vb6-source.md and
    // docs/vb6-fidelity-oracle/line-continuations-and-statement-separators.md.
    [AvaloniaTheory]
    [InlineData("' note _\n")]
    [InlineData("' note _\r")]
    [InlineData("' note _\r\n")]
    [InlineData("Rem note _\n")]
    [InlineData("Rem note _\r")]
    [InlineData("Rem note _\r\n")]
    [InlineData("Debug.Print \"note _\n")]
    [InlineData("Debug.Print \"note _\r")]
    [InlineData("Debug.Print \"note _\r\n")]
    public void Typing_in_continued_free_text_preserves_words(string prefix)
    {
        lsp.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>()).Returns(
            [new CompletionItem("On Error", CompletionItemKind.Keyword)]);
        var (window, view, editor) = Show();
        var vm = (CodeEditorViewModel)view.DataContext!;
        vm.ReplaceBody(prefix);
        editor.CaretOffset = editor.Document.TextLength;
        foreach (var ch in "on Wayland")
        {
            if (ch == ' ') window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, null);
            window.KeyTextInput(ch.ToString());
            if (ch == ' ') window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, null);
            Pump();
        }
        vm.BufferBody.ReplaceLineEndings("\n").Should().Be(prefix.ReplaceLineEndings("\n") + "on Wayland");
    }

    [AvaloniaTheory]
    [InlineData("' on")]
    [InlineData("x = \"on")]
    public async Task Late_completion_reply_does_not_open_in_free_text(string freeText)
    {
        var reply = new TaskCompletionSource<CompletionItem[]>();
        lsp.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns(reply.Task);
        var (window, view, editor) = Show();
        var vm = (CodeEditorViewModel)view.DataContext!;
        vm.ReplaceBody(freeText + "\non");
        editor.CaretOffset = editor.Text.Length;
        window.KeyTextInput("e");
        Pump();
        var pending = CodeEditorView.PendingKeyRequestsOf(editor);
        pending.Should().NotBeNull();
        editor.CaretOffset = vm.BufferPrefixLength + freeText.Length;
        reply.SetResult([new CompletionItem("On Error", CompletionItemKind.Keyword)]);
        await pending!;
        Pump();
        CodeEditorView.OpenPopupsOf(editor).Should().BeEmpty();
    }

    // VB6 SP6 key measurements: #3056, issuecomment-6633933454.
    [AvaloniaTheory]
    [InlineData("Debug.Pr", 8, Key.Return, "Debug.Print\n")]
    [InlineData("Debug.Print", 11, Key.Return, "Debug.Print\n")]
    [InlineData("Debug.Pr", 8, Key.Tab, "Debug.Print")]
    [InlineData("Debug.Pr", 8, Key.Space, "Debug.Print ")]
    [InlineData("Debug.Pr", 8, Key.Escape, "Debug.Pr")]
    [InlineData("Debug.", 6, Key.Return, "Debug.\n")]
    [InlineData("Debug.", 6, Key.Space, "Debug. ")]
    [InlineData("Debug.", 6, Key.Tab, "Debug.Assert")]
    [InlineData("Debug.Przz", 8, Key.Return, "Debug.Pr\nzz")]
    [InlineData("Debug.Przz", 8, Key.Space, "Debug.Pr zz")]
    [InlineData("Debug.Przz", 8, Key.Tab, "Debug.Assert")]
    [InlineData("zet", 3, Key.Return, "zeta1\n")]
    [InlineData("zet", 3, Key.Tab, "zeta1")]
    [InlineData("zet", 3, Key.Space, "zeta1 ")]
    [InlineData("zetzz", 3, Key.Return, "zet\nzz")]
    public void Completion_keys_follow_the_measured_selection(string source, int caret, Key key, string expected)
    {
        lsp.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>()).Returns(
            source.StartsWith("Debug.", StringComparison.Ordinal)
                ? [new CompletionItem("Assert", CompletionItemKind.Method), new CompletionItem("Print", CompletionItemKind.Method)]
                : [new CompletionItem("zeta1", CompletionItemKind.Variable), new CompletionItem("zeta2", CompletionItemKind.Variable),
                    new CompletionItem("zebra", CompletionItemKind.Variable)]);
        var (window, view, editor) = Show();
        editor.Text = source;
        editor.CaretOffset = caret;
        if (source.StartsWith("zet", StringComparison.Ordinal))
        {
            var gesture = ApplicationCommands.CompleteWordCommand.Gestures.Single();
            UiAutomationDriver.PressKey(editor, gesture.Key.ToString(), gesture.KeyModifiers.ToString()).Success.Should().BeTrue();
        }
        else
            view.TriggerCompletion();
        Pump();
        CodeEditorView.OpenPopupsOf(editor).Should().ContainSingle();

        window.KeyPress(key, RawInputModifiers.None, PhysicalKey.None, null);
        if (key == Key.Space) window.KeyTextInput(" ");
        window.KeyRelease(key, RawInputModifiers.None, PhysicalKey.None, null);
        Pump();

        editor.Text.ReplaceLineEndings("\n").Should().Be(expected);
        CodeEditorView.OpenPopupsOf(editor).Should().BeEmpty();
    }

    // #4189: RDCore's item exactly as captured from RDCore 3cab50ab, with its ranges made for the position HexIDE asked at, the
    // word start. The insert range stops there, ahead of what was typed, and applied as sent the item went in front of it:
    // `x x` and `totaltot`. The last row's insert range already reaches the caret, so nothing about it changes.
    private const string RdcoreItem = """
        [{"label":"LABEL","kind":6,"detail":"DETAIL","sortText":"000LABEL","textEdit":{"newText":"LABEL","insert":{"start":{"line":LINE,"character":ASKED},"end":{"line":LINE,"character":INSERT_END}},"replace":{"start":{"line":LINE,"character":ASKED},"end":{"line":LINE,"character":REPLACE_END}}},"data":{"$$__handler_id__$$":"a2702fea-0de4-4e02-8cfe-f47ee0c71978"}}]
        """;

    [AvaloniaTheory]
    [InlineData("x", "x", "x As Object", Key.Space, false, "x ")]
    [InlineData("tot", "total", "total As Long", Key.Tab, false, "total")]
    [InlineData("tot", "total", "total As Long", Key.Tab, true, "total")]
    public void An_insert_range_that_stops_where_HexIDE_asked_still_replaces_the_typed_word(
        string typed, string label, string detail, Key key, bool insertReachesCaret, string expected)
    {
        Position? asked = null;
        lsp.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var at = asked = call.Arg<Position>();
            var json = RdcoreItem.Replace("LABEL", label).Replace("DETAIL", detail)
                .Replace("LINE", at.Line.ToString(CultureInfo.InvariantCulture))
                .Replace("ASKED", at.Character.ToString(CultureInfo.InvariantCulture))
                .Replace("INSERT_END", (at.Character + (insertReachesCaret ? typed.Length : 0)).ToString(CultureInfo.InvariantCulture))
                .Replace("REPLACE_END", (at.Character + typed.Length).ToString(CultureInfo.InvariantCulture));
            return Task.FromResult(JsonSerializer.Deserialize(json, LspJsonContext.Default.CompletionItemArray)!);
        });
        var (window, view, editor) = Show();
        editor.Text = typed;
        editor.CaretOffset = typed.Length;
        view.TriggerCompletion();
        Pump();
        asked.Should().Be(new Position(0, 0), "the code window asks at the word start (#3340)");
        CodeEditorView.OpenPopupsOf(editor).OfType<CompletionWindow>().Single().CompletionList.SelectedItem
            .Should().BeOfType<VbCompletionData>().Which.Text.Should().Be(label);

        window.KeyPress(key, RawInputModifiers.None, PhysicalKey.None, null);
        if (key == Key.Space) window.KeyTextInput(" ");
        window.KeyRelease(key, RawInputModifiers.None, PhysicalKey.None, null);
        Pump();

        editor.Text.Should().Be(expected);
        editor.CaretOffset.Should().Be(expected.Length);
    }

    [AvaloniaFact]
    public async Task Typing_after_a_bare_dot_selects_the_matching_item()
    {
        CompletionItem[] members = [new("Assert", CompletionItemKind.Method), new("Print", CompletionItemKind.Method)];
        lsp.CompletionTriggerCharacters(Arg.Any<string>()).Returns(new[] { "." });
        lsp.RequestCompletionForTriggerAsync(Arg.Any<string>(), Arg.Any<Position>(), ".", Arg.Any<CancellationToken>())
            .Returns(members);
        lsp.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>()).Returns(members);
        var (window, _, editor) = Show();
        editor.Text = "";
        editor.CaretOffset = 0;
        foreach (var ch in "Debug.Pr")
        {
            window.KeyTextInput(ch.ToString());
            Pump();
        }

        await lsp.Received(1).RequestCompletionForTriggerAsync(Arg.Any<string>(), new Position(0, 6), ".", Arg.Any<CancellationToken>());
        CodeEditorView.OpenPopupsOf(editor).OfType<CompletionWindow>().Single().CompletionList.SelectedItem
            .Should().BeOfType<VbCompletionData>().Which.Text.Should().Be("Print");
        window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, null);
        window.KeyTextInput(" ");
        window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, null);
        Pump();
        editor.Text.Should().Be("Debug.Print ");
        CodeEditorView.OpenPopupsOf(editor).Should().BeEmpty();
    }

    [AvaloniaFact]
    public void First_down_highlights_the_outlined_item()
    {
        lsp.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>()).Returns(
            [new CompletionItem("Assert", CompletionItemKind.Method), new CompletionItem("Print", CompletionItemKind.Method)]);
        var (window, view, editor) = Show();
        editor.Text = "Debug.";
        editor.CaretOffset = editor.Text.Length;
        view.TriggerCompletion();
        Pump();
        var list = CodeEditorView.OpenPopupsOf(editor).OfType<CompletionWindow>().Single().CompletionList;
        list.SelectedItem.Should().BeNull();
        window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
        window.KeyRelease(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
        list.SelectedItem.Should().Be(list.CompletionData[0]);
        window.KeyPress(Key.Return, RawInputModifiers.None, PhysicalKey.Enter, null);
        window.KeyRelease(Key.Return, RawInputModifiers.None, PhysicalKey.Enter, null);
        Pump();
        editor.Text.ReplaceLineEndings("\n").Should().Be("Debug.Assert\n");
    }

    [AvaloniaFact]
    public void Complete_word_with_a_unique_prefix_inserts_without_a_list()
    {
        var (_, _, editor) = Show();
        editor.Text = "Msg";
        editor.CaretOffset = 3;
        var gesture = ApplicationCommands.CompleteWordCommand.Gestures.Single();
        UiAutomationDriver.PressKey(editor, gesture.Key.ToString(), gesture.KeyModifiers.ToString()).Success.Should().BeTrue();
        Pump();
        editor.Text.Should().Be("MsgBox");
        editor.CaretOffset.Should().Be(6);
        CodeEditorView.OpenPopupsOf(editor).Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData(Key.Return)]
    [InlineData(Key.Tab)]
    public void Acceptance_keys_accept_a_snippet_choice_without_a_line_break(Key key)
    {
        var (window, editor) = AcceptSnippet("${1|one,two|} $1$0");
        var picker = CodeEditorView.OpenPopupsOf(editor).OfType<CompletionWindow>().Single();
        picker.CompletionList.SelectedItem = picker.CompletionList.CompletionData[1];
        window.KeyPress(key, RawInputModifiers.None, PhysicalKey.None, null);
        window.KeyRelease(key, RawInputModifiers.None, PhysicalKey.None, null);
        Pump();
        editor.Text.ReplaceLineEndings("\n").Should().Contain("    two two\n");
        CodeEditorView.OpenPopupsOf(editor).Should().BeEmpty();
        editor.TextArea.StackedInputHandlers.Should().NotBeEmpty();
    }

    private (Window Window, TextEditor Editor) AcceptSnippet(string snippet)
    {
        lsp.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>()).Returns(
            [new CompletionItem("zsnip", CompletionItemKind.Text, InsertTextFormat: 2,
                TextEdit: new TextEdit(new HexIDE.Lsp.Messages.Range(new Position(4, 4), new Position(4, 5)), snippet))]);
        var (window, view, editor) = Show();
        view.TriggerCompletion();
        Pump();
        var completion = CodeEditorView.OpenPopupsOf(editor).OfType<CompletionWindow>().Single();
        completion.CompletionList.SelectedItem = completion.CompletionList.CompletionData[0];
        window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
        window.KeyRelease(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
        Pump();
        return (window, editor);
    }

    [AvaloniaFact]
    public void Snippet_choice_picker_opens_under_its_editor_and_choosing_updates_linked_occurrences()
    {
        var (window, editor) = AcceptSnippet("${1|one,two|} $1$0");
        var picker = CodeEditorView.OpenPopupsOf(editor).Should().ContainSingle().Subject
            .Should().BeOfType<CompletionWindow>().Subject;
        picker.CompletionList.CompletionData.Select(item => item.Text).Should().Equal("one", "two");
        var tree = UiAutomationDriver.Dump(window, "Window", 60, interactiveOnly: false);
        var editorPath = UiAutomationDriver.Find(tree, "TextEditor", 50).Matches.Single().Path;
        var two = UiAutomationDriver.Find(tree, "two", 50).Matches.Should().ContainSingle(n =>
            n.Path.StartsWith(editorPath + "/", StringComparison.Ordinal) && n.Path.EndsWith("/ListItem[two]", StringComparison.Ordinal)).Subject;
        var (item, error) = UiAutomationDriver.Resolve(window, two.Path);
        item.Should().NotBeNull(error);
        UiAutomationDriver.Interact(item!, "double_click", null).Success.Should().BeTrue();
        editor.Document.Text.ReplaceLineEndings("\n").Should().Contain("    two two\n");
        CodeEditorView.OpenPopupsOf(editor).Should().BeEmpty();
        window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
        window.KeyRelease(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
        editor.CaretOffset.Should().Be(editor.Document.Text.IndexOf("two two", StringComparison.Ordinal) + 7);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Tab_after_typing_advances_a_snippet_once_the_completion_list_is_closed(bool closeList)
    {
        var (window, editor) = AcceptSnippet("${1:one} $1$0");
        lsp.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>()).Returns(
            [new CompletionItem("twoaccepted", CompletionItemKind.Text)]);
        window.KeyTextInput("two");
        Pump();
        editor.Document.Text.ReplaceLineEndings("\n").Should().Contain("    two two\n");
        var list = CodeEditorView.OpenPopupsOf(editor).OfType<CompletionWindow>().Should().ContainSingle().Subject;
        list.CompletionList.SelectedItem = list.CompletionList.CompletionData[0];
        if (closeList) list.Close();
        window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
        window.KeyRelease(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
        Pump();
        if (closeList)
        {
            editor.CaretOffset.Should().Be(editor.Document.Text.IndexOf("two two", StringComparison.Ordinal) + 7);
            editor.TextArea.StackedInputHandlers.Should().BeEmpty();
        }
        else
        {
            editor.Document.Text.Should().Contain("accepted", "Tab accepts the selected completion while its list is open");
            editor.TextArea.StackedInputHandlers.Should().NotBeEmpty();
        }
    }

    [AvaloniaTheory]
    [InlineData(".", "textDocument/completion")]
    [InlineData("x", "textDocument/completion")]
    [InlineData("(", "textDocument/signatureHelp")]
    public async Task Typed_request_follows_the_change_on_the_wire(string typed, string request)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var ct = timeout.Token;
        var (clientSide, serverSide) = FullDuplexStream.CreatePair();
        await using var serverStream = serverSide;
        var frames = new List<JsonElement>();
        var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var loop = Task.Run(async () =>
        {
            while (await ReadFrameAsync(serverSide, ct) is { } json)
            {
                var frame = JsonDocument.Parse(json).RootElement.Clone();
                lock (frames) frames.Add(frame);
                var method = frame.GetProperty("method").GetString();
                if (method == "textDocument/didOpen") opened.TrySetResult();
                if (method == request) completed.TrySetResult();
                if (method == "exit") return;
                if (!frame.TryGetProperty("id", out var id)) continue;
                var result = method == "initialize"
                    ? """{"capabilities":{"textDocumentSync":{"openClose":true,"change":1},"completionProvider":{"triggerCharacters":["."]},"signatureHelpProvider":{"triggerCharacters":["("]}}}"""
                    : method is "shutdown" or "textDocument/signatureHelp" ? "null" : "[]";
                await WriteFrameAsync(serverSide,
                    "{\"jsonrpc\":\"2.0\",\"id\":" + id.GetRawText() + ",\"result\":" + result + "}", ct);
            }
        }, ct);
        var transport = Substitute.For<ILspTransport>();
        transport.IsAlive.Returns(true);
        transport.ConnectAsync(Arg.Any<IJsonRpcMessageFormatter>(), Arg.Any<CancellationToken>())
            .Returns(ci => Task.FromResult<IJsonRpcMessageHandler?>(
                new LspMessageHandler(clientSide, clientSide, ci.Arg<IJsonRpcMessageFormatter>())));
        await using var client = new VBLspClient(transport, Substitute.For<ILogger<VBLspClient>>(), "vb6");
        var registry = new LspClientRegistry(
            [new LanguageServerRegistration("test", "test", DocumentLanguage.Vb6Extensions, DocumentLanguage.Vb6, () => client)],
            Substitute.For<ILogger<LspClientRegistry>>());
        var (_, _, editor) = Show(registry);
        await opened.Task.WaitAsync(ct);
        editor.TextArea.RaiseEvent(new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = typed });
        var expected = editor.Document.Text;
        expected.Should().Contain("    M" + typed);
        await completed.Task.WaitAsync(ct);
        lock (frames)
        {
            var completion = frames.FindIndex(f => f.GetProperty("method").GetString() == request);
            frames.Take(completion).Should().Contain(f =>
                f.GetProperty("method").GetString() == "textDocument/didChange"
                && f.GetProperty("params").GetProperty("contentChanges")[0].GetProperty("text").GetString() == expected,
                "the server must receive the typed character before answering the typing-triggered request");
        }
        await client.StopAsync();
        await loop.WaitAsync(ct);
    }

    private static async Task<string?> ReadFrameAsync(Stream stream, CancellationToken ct)
    {
        var header = new List<byte>(64);
        var one = new byte[1];

        while (true)
        {
            if (await stream.ReadAsync(one.AsMemory(0, 1), ct) == 0) return null;
            header.Add(one[0]);
            if (header.Count >= 4
                && header[^4] == (byte)'\r' && header[^3] == (byte)'\n'
                && header[^2] == (byte)'\r' && header[^1] == (byte)'\n')
            {
                break;
            }
        }

        var length = 0;
        foreach (var line in Encoding.ASCII.GetString([.. header]).Split("\r\n", StringSplitOptions.RemoveEmptyEntries))
        {
            if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
            {
                length = int.Parse(line["Content-Length:".Length..].Trim(), CultureInfo.InvariantCulture);
            }
        }

        if (length <= 0) return null;

        var body = new byte[length];
        var read = 0;
        while (read < length)
        {
            var n = await stream.ReadAsync(body.AsMemory(read, length - read), ct);
            if (n == 0) return null;
            read += n;
        }

        return Encoding.UTF8.GetString(body);
    }

    private static async Task WriteFrameAsync(Stream stream, string json, CancellationToken ct)
    {
        // Collapse the interpolated literals' incidental newlines; the header must state the real length.
        var compact = JsonSerializer.Serialize(JsonDocument.Parse(json).RootElement);
        var body = Encoding.UTF8.GetBytes(compact);
        await stream.WriteAsync(Encoding.ASCII.GetBytes($"Content-Length: {body.Length}\r\n\r\n"), ct);
        await stream.WriteAsync(body, ct);
        await stream.FlushAsync(ct);
    }
}
