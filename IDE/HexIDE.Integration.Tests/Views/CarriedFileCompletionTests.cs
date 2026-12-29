using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.CodeCompletion;
using HexIDE.Forms.ViewModels;
using HexIDE.Forms.Views;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Lsp.Messages;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Integration.Tests.Views;

public class CarriedFileCompletionTests : IDisposable
{
    private readonly ILspClient client = Substitute.For<ILspClient>();
    private readonly ISettingsService settings = Substitute.For<ISettingsService>();
    private readonly string directory = Path.Combine(Path.GetTempPath(), "hexide-completion-" + Guid.NewGuid().ToString("N"));
    private readonly List<Window> windows = [];
    private readonly List<RelatedDocumentEditorViewModel> models = [];

    public CarriedFileCompletionTests()
    {
        Directory.CreateDirectory(directory);
        client.IsRunning.Returns(true);
        client.SupportsCapability(Arg.Any<string>(), "completionProvider").Returns(true);
        client.SupportsCapability(Arg.Any<string>(), "signatureHelpProvider").Returns(true);
        client.SignatureHelpTriggerCharacters(Arg.Any<string>()).Returns(new[] { ":" });
        client.CompletionTriggerCharacters(Arg.Any<string>()).Returns(new[] { "." });
        client.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns(new[] { new CompletionItem("chosen", CompletionItemKind.Text) });
        client.RequestSignatureHelpAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>(), Arg.Any<string?>())
            .Returns(new SignatureHelp([new SignatureInformation("call: argument")], 0, 0));
        settings.AutoListMembers.Returns(true);
        settings.ListMembersAsYouType.Returns(true);
    }

    public void Dispose()
    {
        foreach (var window in windows) window.Close();
        foreach (var model in models) model.Dispose();
        Directory.Delete(directory, true);
        GC.SuppressFinalize(this);
    }

    private (Window Window, RelatedDocumentEditorView View, TextEditor Editor) Show(string text = "")
    {
        var path = Path.Combine(directory, "carried.cpp");
        File.WriteAllText(path, text);
        var model = new RelatedDocumentEditorViewModel(client, Substitute.For<IWindowManager>(),
            Substitute.For<ILocalizationService>(), settings, editors: null).Initialize(new RelatedDocumentDefinition(
                new ProjectDefinition(VBProjectType.EXE, "P"), "carried.cpp", path));
        models.Add(model);
        var view = new RelatedDocumentEditorView { DataContext = model };
        var window = new Window { Content = view, Width = 900, Height = 600 };
        windows.Add(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var editor = view.FindControl<TextEditor>("TextEditor")!;
        editor.CaretOffset = text.Length;
        editor.TextArea.Focus();
        client.ClearReceivedCalls();
        return (window, view, editor);
    }

    private static CompletionWindow? List(TextEditor editor) =>
        CodeEditorView.OpenPopupsOf(editor).OfType<CompletionWindow>().FirstOrDefault(w => w.IsOpen);

    private static void Press(Window window, Key key)
    {
        window.KeyPress(key, RawInputModifiers.None, PhysicalKey.None, null);
        window.KeyRelease(key, RawInputModifiers.None, PhysicalKey.None, null);
    }

    private static void Pump()
    {
        for (var i = 0; i < 10; i++) Dispatcher.UIThread.RunJobs();
    }

    // Off-state reference: docs/vb6-fidelity-oracle/complete-word-a-bare-word-and-the-selected-item.md.
    [AvaloniaFact]
    public async Task ListMembersAsYouTypeOffMakesNoCompletionRequest()
    {
        settings.ListMembersAsYouType.Returns(false);
        var (window, _, editor) = Show();
        client.ClearReceivedCalls();
        foreach (var ch in "tot")
        {
            window.KeyTextInput(ch.ToString());
            Pump();
        }
        CodeEditorView.OpenPopupsOf(editor).OfType<CompletionWindow>().Should().BeEmpty();
        await client.DidNotReceive().RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>());
        await client.DidNotReceive().RequestCompletionForTriggerAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        editor.Text.Should().Be("tot");
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ListMembersAsYouTypeOffRefreshesTriggeredList(bool pending)
    {
        settings.ListMembersAsYouType.Returns(false);
        client.CompletionTriggerCharacters(Arg.Any<string>()).Returns(new[] { "." });
        var answer = new TaskCompletionSource<CompletionItem[]>();
        CompletionItem[] items = [new CompletionItem("member", CompletionItemKind.Field), new CompletionItem("method", CompletionItemKind.Method)];
        client.RequestCompletionForTriggerAsync(Arg.Any<string>(), Arg.Any<Position>(), ".", Arg.Any<CancellationToken>())
            .Returns(pending ? answer.Task : Task.FromResult(items));
        client.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>()).Returns(items);
        var (window, _, editor) = Show();
        editor.Text = "object";
        editor.CaretOffset = editor.Text.Length;
        client.ClearReceivedCalls();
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
        await client.Received(1).RequestCompletionForTriggerAsync(Arg.Any<string>(), Arg.Any<Position>(), ".", Arg.Any<CancellationToken>());
        await client.Received(1).RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>());
        CodeEditorView.OpenPopupsOf(editor).OfType<CompletionWindow>().Should().ContainSingle().Which.CompletionList.SelectedItem
            .Should().BeOfType<VbCompletionData>().Which.Text.Should().Be("member");
        editor.Text.Should().Be("object.m");
    }

    [AvaloniaFact]
    public async Task ListMembersAsYouTypeOffAllowsCompleteWordAndRefresh()
    {
        settings.ListMembersAsYouType.Returns(false);
        client.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>()).Returns(
            [new CompletionItem("total", CompletionItemKind.Variable), new CompletionItem("totalCount", CompletionItemKind.Variable)]);
        var (window, _, editor) = Show();
        editor.Text = "tot";
        editor.CaretOffset = 3;
        client.ClearReceivedCalls();
        var gesture = HexIDE.ApplicationCommands.CompleteWordCommand.Gestures.Single();
        HexIDE.Automation.UiAutomationDriver.PressKey(editor, gesture.Key.ToString(), gesture.KeyModifiers.ToString()).Success.Should().BeTrue();
        Pump();
        CodeEditorView.OpenPopupsOf(editor).OfType<CompletionWindow>().Should().ContainSingle();
        window.KeyTextInput("a");
        Pump();
        await client.Received(2).RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>());
        CodeEditorView.OpenPopupsOf(editor).OfType<CompletionWindow>().Should().ContainSingle().Which.CompletionList.SelectedItem
            .Should().BeOfType<VbCompletionData>().Which.Text.Should().Be("total");
        editor.Text.Should().Be("tota");
    }

    [AvaloniaFact]
    public async Task TypedLetterOpensCompletionAtCaretAndEnterCommits()
    {
        var (window, _, editor) = Show("ch");
        window.KeyTextInput("o");
        Pump();
        List(editor).Should().NotBeNull();
        await client.Received(1).RequestCompletionAsync(Arg.Any<string>(), new Position(0, 3), Arg.Any<CancellationToken>());
        Press(window, Key.Return);
        editor.Text.Should().Be("chosen");
        List(editor).Should().BeNull();
    }

    // Enter was taken by the list, which had nothing to change (#8317). A snippet still has.
    [AvaloniaTheory]
    [InlineData("chosen", "chosen\n")]
    [InlineData("chose", "chosen")]
    [InlineData("String", "String\n")]
    [InlineData("string", "string\n")]
    public void Enter_on_a_finished_word_is_a_new_line(string typed, string expected)
    {
        client.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>()).Returns(
            new[] { "String", "chosen", "string" }.Select(label => new CompletionItem(label, CompletionItemKind.Text)).ToArray());
        var (window, _, editor) = Show("");
        foreach (var letter in typed)
        {
            window.KeyTextInput(letter.ToString());
            Pump();
        }

        Press(window, Key.Return);

        editor.Text.ReplaceLineEndings("\n").Should().Be(expected);
        List(editor).Should().BeNull();
    }

    // The JSON server marks every item a snippet, plain ones too. Down went on from true to false, and Enter took it.
    [AvaloniaTheory]
    [InlineData(Key.Return, "true\n")]
    [InlineData(Key.Down, "true")]
    public void A_snippet_without_fields_that_is_the_word_makes_it_a_finished_one(Key key, string expected)
    {
        client.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>()).Returns(
            new[] { "true", "false" }.Select(label => new CompletionItem(label, CompletionItemKind.Value, InsertText: label, InsertTextFormat: 2)).ToArray());
        var (window, _, editor) = Show("");
        foreach (var letter in "true")
        {
            window.KeyTextInput(letter.ToString());
            Pump();
        }
        List(editor).Should().BeNull();

        Press(window, key);
        if (key == Key.Down) Press(window, Key.Tab);

        editor.Text.ReplaceLineEndings("\n").TrimEnd('\t', ' ').Should().Be(expected);
    }

    // Tab took the first item of the list, whatever had been typed.
    [AvaloniaTheory]
    [InlineData("vl", "value")]
    [InlineData("a", "append")]
    public void Tab_takes_the_item_that_the_word_fits(string typed, string expected)
    {
        client.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns(new[] { new CompletionItem("append", CompletionItemKind.Text), new CompletionItem("value", CompletionItemKind.Text) });
        var (window, _, editor) = Show("");
        foreach (var letter in typed)
        {
            window.KeyTextInput(letter.ToString());
            Pump();
        }

        Press(window, Key.Tab);

        editor.Text.Should().Be(expected);
    }

    // The CSS server's names have a hyphen, and its ranges cover all of the name. Only what stood behind the hyphen was looked for, and Enter made it color.
    [AvaloniaTheory]
    [InlineData("background-", "c", "background-color", "color", "background-color")]
    [InlineData("flex-", "s", "flex-start", "stretch", "flex-start")]
    [InlineData("\"", "ver", "\"version\"", "\"name\"", "\"version\"")]
    public void An_item_is_looked_for_by_all_that_its_range_covers(string before, string typed, string right, string wrong, string expected)
    {
        client.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var range = new HexIDE.Lsp.Messages.Range(new Position(0, 0), call.Arg<Position>());
            return new[] { wrong, right }.Select(label => new CompletionItem(label, CompletionItemKind.Property, TextEdit: new CompletionTextEdit(label, range))).ToArray();
        });
        var (window, _, editor) = Show(before);
        foreach (var letter in typed)
        {
            window.KeyTextInput(letter.ToString());
            Pump();
        }

        List(editor)!.CompletionList.SelectedItem!.Text.Should().Be(right);
        Press(window, Key.Return);

        editor.Text.Should().Be(expected);
    }

    // The list takes an Esc for itself. The snippet round it had it too, and the next Tab went into the text.
    [AvaloniaFact]
    public void Esc_on_a_list_inside_a_snippet_leaves_the_snippet()
    {
        client.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns(new[] { new CompletionItem("foo", CompletionItemKind.Function, InsertText: "foo(${1:int a}, ${2:int b})", InsertTextFormat: 2) });
        var (window, _, editor) = Show();
        window.KeyTextInput("f");
        Pump();
        Press(window, Key.Tab);
        editor.SelectedText.Should().Be("int a");
        client.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns(new[] { new CompletionItem("xyz", CompletionItemKind.Text) });
        window.KeyTextInput("x");
        Pump();
        List(editor).Should().NotBeNull();

        Press(window, Key.Escape);
        List(editor).Should().BeNull();
        Press(window, Key.Tab);

        editor.SelectedText.Should().Be("int b");
        editor.Text.Should().Be("foo(x, int b)");
    }

    // An item may be found by some of its letters. One that has none of them only covers the text (#8707).
    [AvaloniaTheory]
    [InlineData("vl", true)]
    [InlineData("VU", true)]
    [InlineData("lv", false)]
    [InlineData("vx", false)]
    public void A_letter_opens_a_list_only_where_an_item_has_the_words_letters(string typed, bool opens)
    {
        client.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns(new[] { new CompletionItem("value", CompletionItemKind.Text) });
        var (window, _, editor) = Show("");
        foreach (var letter in typed)
        {
            window.KeyTextInput(letter.ToString());
            Pump();
        }

        (List(editor) is not null).Should().Be(opens);
    }

    // Opened by a dot the list stays beside a finished word, where Down is a choice, but Enter alone is still a new line (#8317).
    [AvaloniaFact]
    public void Enter_on_a_finished_word_after_a_dot_is_a_new_line()
    {
        var items = new[] { new CompletionItem("member", CompletionItemKind.Field), new CompletionItem("method", CompletionItemKind.Method) };
        client.RequestCompletionForTriggerAsync(Arg.Any<string>(), Arg.Any<Position>(), ".", Arg.Any<CancellationToken>()).Returns(items);
        client.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>()).Returns(items);
        var (window, _, editor) = Show("object");
        foreach (var letter in ".member")
        {
            window.KeyTextInput(letter.ToString());
            Pump();
        }
        List(editor).Should().NotBeNull();

        Press(window, Key.Return);

        editor.Text.ReplaceLineEndings("\n").Should().Be("object.member\n");
        List(editor).Should().BeNull();
    }

    [AvaloniaFact]
    public void EnterWithNoSelectedCompletionClosesListAndStartsNewLine()
    {
        client.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns(new[] { new CompletionItem("value", CompletionItemKind.Text) });
        var (window, _, editor) = Show("v");
        window.KeyTextInput("l");
        Pump();
        List(editor).Should().NotBeNull();
        List(editor)!.CompletionList.CompletionData.Should().NotBeEmpty();
        List(editor)!.CompletionList.SelectedItem.Should().BeNull();
        Press(window, Key.Return);
        editor.Text.ReplaceLineEndings("\n").Should().Be("vl\n");
        List(editor).Should().BeNull();
    }

    [AvaloniaFact]
    public void SnippetSelectsStopAndTabLeavesIt()
    {
        client.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns(new[] { new CompletionItem("chosen", CompletionItemKind.Snippet, InsertText: "${1:chosen}$0", InsertTextFormat: 2) });
        var (window, _, editor) = Show();
        window.KeyTextInput("c");
        Pump();
        List(editor).Should().NotBeNull();
        Press(window, Key.Tab);
        editor.Text.Should().Be("chosen");
        editor.SelectedText.Should().Be("chosen");
        Press(window, Key.Tab);
        editor.SelectionLength.Should().Be(0);
        editor.CaretOffset.Should().Be(6);
    }

    [AvaloniaFact]
    public void EnterOnSnippetSelectsFirstStopWithoutLineBreak()
    {
        client.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns(new[] { new CompletionItem("chosen", CompletionItemKind.Snippet, InsertText: "${1:chosen}$0", InsertTextFormat: 2) });
        var (window, _, editor) = Show();
        window.KeyTextInput("c");
        Pump();
        List(editor).Should().NotBeNull();
        Press(window, Key.Return);
        editor.Text.Should().Be("chosen");
        editor.SelectedText.Should().Be("chosen");
        List(editor).Should().BeNull();
        Press(window, Key.Tab);
        editor.SelectionLength.Should().Be(0);
        editor.CaretOffset.Should().Be(6);
    }

    [AvaloniaFact]
    public async Task ServerSignatureTriggerOpensInsight()
    {
        var (window, _, editor) = Show("call");
        window.KeyTextInput(":");
        Pump();
        CodeEditorView.OpenPopupsOf(editor).OfType<OverloadInsightWindow>()
            .Should().ContainSingle(w => w.IsOpen);
        await client.Received(1).RequestSignatureHelpAsync(Arg.Any<string>(), new Position(0, 5), Arg.Any<CancellationToken>(), ":");
    }

    [AvaloniaFact]
    public async Task NoAdvertisedCompletionMakesNoRequest()
    {
        client.SupportsCapability(Arg.Any<string>(), "completionProvider").Returns(false);
        var (window, _, editor) = Show();
        window.KeyTextInput("c");
        Pump();
        List(editor).Should().BeNull();
        await client.DidNotReceive().RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>());
    }

    [AvaloniaFact]
    public async Task AdvertisedCompletionTriggerUsesTriggerRequestAtCaret()
    {
        client.RequestCompletionForTriggerAsync(Arg.Any<string>(), Arg.Any<Position>(), ".", Arg.Any<CancellationToken>())
            .Returns(new[] { new CompletionItem("member", CompletionItemKind.Field) });
        var (window, _, editor) = Show("object");
        window.KeyTextInput(".");
        Pump();
        List(editor).Should().NotBeNull();
        await client.Received(1).RequestCompletionForTriggerAsync(Arg.Any<string>(), new Position(0, 7), ".", Arg.Any<CancellationToken>());
        await client.DidNotReceive().RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>());
    }

    [AvaloniaFact]
    public async Task NoAdvertisedSignatureMakesNoRequest()
    {
        client.SupportsCapability(Arg.Any<string>(), "signatureHelpProvider").Returns(false);
        var (window, _, editor) = Show("call");
        window.KeyTextInput(":");
        Pump();
        CodeEditorView.OpenPopupsOf(editor).OfType<OverloadInsightWindow>().Should().BeEmpty();
        await client.DidNotReceive().RequestSignatureHelpAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>(), Arg.Any<string?>());
    }

    [AvaloniaFact]
    public async Task AutoListMembersOffMakesNoCompletionRequest()
    {
        settings.AutoListMembers.Returns(false);
        var (window, _, editor) = Show();
        window.KeyTextInput("c");
        Pump();
        List(editor).Should().BeNull();
        await client.DidNotReceive().RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>());
    }

    [AvaloniaFact]
    public void SpaceClosesWithoutCommitting()
    {
        var (window, _, editor) = Show();
        window.KeyTextInput("c");
        Pump();
        List(editor).Should().NotBeNull();
        window.KeyTextInput(" ");
        editor.Text.Should().Be("c ");
        List(editor).Should().BeNull();
    }

    [AvaloniaFact]
    public async Task ReattachDoesNotStackCompletionHandlers()
    {
        var (window, view, editor) = Show();
        window.Content = null;
        window.Content = view;
        Pump();
        editor.TextArea.Focus();
        window.KeyTextInput("c");
        Pump();
        List(editor).Should().NotBeNull();
        await client.Received(1).RequestCompletionAsync(Arg.Any<string>(), new Position(0, 1), Arg.Any<CancellationToken>());
    }

    [AvaloniaFact]
    public void DetachClosesPopupsAndEndsSnippetNavigation()
    {
        client.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns(new[] { new CompletionItem("chosen", CompletionItemKind.Snippet, InsertText: "${1:chosen}$0", InsertTextFormat: 2) });
        var (window, view, editor) = Show();
        window.KeyTextInput("c");
        Pump();
        List(editor).Should().NotBeNull();
        Press(window, Key.Tab);
        editor.TextArea.StackedInputHandlers.Should().NotBeEmpty();
        window.Content = null;
        editor.TextArea.StackedInputHandlers.Should().BeEmpty();
        window.Content = view;
        Pump();
        CodeEditorView.OpenPopupsOf(editor).Should().BeEmpty();
    }

    [AvaloniaFact]
    public async Task DetachedCompletionAnswerCannotOpenAPopupAfterReattach()
    {
        var answer = new TaskCompletionSource<CompletionItem[]>();
        client.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns(_ => answer.Task);
        var (window, view, editor) = Show();
        window.KeyTextInput("c");
        Pump();
        var pending = CodeEditorView.PendingKeyRequestsOf(editor);
        pending.Should().NotBeNull();
        window.Content = null;
        window.Content = view;
        answer.SetResult([new CompletionItem("chosen", CompletionItemKind.Text)]);
        await pending!.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Pump();
        List(editor).Should().BeNull();
    }

    [AvaloniaFact]
    public async Task CompletionCommandReachesCarriedView()
    {
        var (window, _, editor) = Show("ch");
        var gesture = HexIDE.ApplicationCommands.CompleteWordCommand.Gestures.Single();
        editor.TextArea.RaiseEvent(new KeyEventArgs
        { RoutedEvent = Avalonia.Input.InputElement.KeyDownEvent, Key = gesture.Key, KeyModifiers = gesture.KeyModifiers });
        Pump();
        List(editor).Should().NotBeNull();
        await client.Received(1).RequestCompletionAsync(Arg.Any<string>(), new Position(0, 2), Arg.Any<CancellationToken>());
    }
}
