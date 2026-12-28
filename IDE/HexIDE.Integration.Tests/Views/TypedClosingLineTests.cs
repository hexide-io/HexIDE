using System;
using System.Collections.Generic;
using System.Threading;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using AvaloniaEdit;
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

namespace HexIDE.Integration.Tests.Views;

/// <summary>
/// HexIDE closes a block as it's opened, and VB6 closes only procedures. So somebody who knows VB6 types the closing line as well,
/// and that one takes the place of the one HexIDE added (#8408).
/// </summary>
public class TypedClosingLineTests : IDisposable
{
    private readonly List<Window> windows = [];
    private readonly IWindowManager windowManager = Substitute.For<IWindowManager>();
    private readonly List<CodeEditorViewModel> made = [];

    public void Dispose()
    {
        foreach (var w in windows) w.Close();
        foreach (var vm in made) vm.Dispose();
        GC.SuppressFinalize(this);
    }

    private CodeEditorViewModel Open(string code, int tabWidth = 4)
    {
        var eventBus = Substitute.For<IEventBus>();
        eventBus.Subscribe<CreateOrNavigateToSubEvent>(Arg.Any<Action<CreateOrNavigateToSubEvent>>()).Returns(Substitute.For<IDisposable>());
        eventBus.Subscribe<ApplyAllUnsavedChangesEvent>(Arg.Any<Action<ApplyAllUnsavedChangesEvent>>()).Returns(Substitute.For<IDisposable>());
        eventBus.Subscribe<FormUnloadedEvent>(Arg.Any<Action<FormUnloadedEvent>>()).Returns(Substitute.For<IDisposable>());
        eventBus.Subscribe<DocumentSavedEvent>(Arg.Any<Action<DocumentSavedEvent>>()).Returns(Substitute.For<IDisposable>());
        var settings = Substitute.For<ISettingsService>();
        settings.TabWidth.Returns(tabWidth);
        var lsp = Substitute.For<ILspClient>();
        lsp.IsRunning.Returns(false);
        lsp.RequestDocumentSymbolsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Array.Empty<DocumentSymbol>());

        var vm = new CodeEditorViewModel(
            windowManager, Substitute.For<IEditorService>(), Substitute.For<IProjectService>(),
            eventBus, lsp, settings, Substitute.For<IStatusBarService>(), new BookmarkService(), new BreakpointService(),
            Substitute.For<IDebugController>(), new RunScope(), new LocalizationService());
        made.Add(vm);
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
        module.UpdateCode(code);
        return vm.Initialize(module);
    }

    private TextEditor Show(CodeEditorViewModel vm)
    {
        var window = new Window { Width = 1200, Height = 800 };
        windows.Add(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var view = new CodeEditorView { DataContext = vm };
        window.Content = view;
        Dispatcher.UIThread.RunJobs();
        var editor = view.FindControl<TextEditor>("TextEditor")!;
        editor.TextArea.Focus();
        Dispatcher.UIThread.RunJobs();
        return editor;
    }

    // Each line is typed as a person types it, with Enter after it.
    private static void Type(TextEditor editor, params string[] lines)
    {
        foreach (var line in lines)
        {
            foreach (var letter in line)
                editor.TextArea.RaiseEvent(new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = letter.ToString() });
            Press(editor, Key.Enter);
        }
    }

    private static void Press(TextEditor editor, Key key)
    {
        editor.TextArea.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key });
        Dispatcher.UIThread.RunJobs();
    }

    private static string Text(TextEditor editor) => editor.Document.Text.ReplaceLineEndings("\n");

    private TextEditor Empty(string code = "")
    {
        var editor = Show(Open(code));
        editor.CaretOffset = editor.Document.TextLength;
        return editor;
    }

    [AvaloniaFact]
    public void A_procedure_typed_as_in_VB6_comes_out_right()
    {
        var editor = Empty();

        Type(editor, "Sub Go()", "Dim i As Long, total As Long", "For i = 1 To 3", "If i > 1 Then", "total = total + i", "End If", "Next i",
            "Debug.Print total", "End Sub");

        Text(editor).TrimEnd('\n').Should().EndWith("""
            Sub Go()
                Dim i As Long, total As Long
                For i = 1 To 3
                    If i > 1 Then
                        total = total + i
                    End If
                Next i
                Debug.Print total
            End Sub
            """.ReplaceLineEndings("\n"));
    }

    [AvaloniaFact]
    public void Blocks_inside_blocks_of_their_kind_come_out_right()
    {
        var editor = Empty();

        Type(editor, "Sub Go()", "For i = 1 To 3", "If i > 1 Then", "If i > 2 Then", "n = 2", "End If", "n = 1", "End If", "For j = 1 To 3",
            "For k = 1 To 3", "n = 3", "Next k", "Next j", "Next i", "End Sub");

        Text(editor).TrimEnd('\n').Should().EndWith("""
            Sub Go()
                For i = 1 To 3
                    If i > 1 Then
                        If i > 2 Then
                            n = 2
                        End If
                        n = 1
                    End If
                    For j = 1 To 3
                        For k = 1 To 3
                            n = 3
                        Next k
                    Next j
                Next i
            End Sub
            """.ReplaceLineEndings("\n"));
    }

    [AvaloniaTheory]
    [InlineData("If a Then", "End If")]
    [InlineData("If a Then", "end  if")]
    [InlineData("If a Then ' why", "End If ' done")]
    [InlineData("For i = 1 To 3", "Next")]
    [InlineData("For i = 1 To 3", "Next i")]
    [InlineData("For Each v In c", "Next v")]
    [InlineData("Do", "Loop")]
    [InlineData("Do While a", "Loop")]
    [InlineData("Do", "Loop Until a > 3")]
    [InlineData("While a", "Wend")]
    [InlineData("With a", "End With")]
    [InlineData("Select Case a", "End Select")]
    public void One_closing_line_is_left(string opening, string closing)
    {
        var editor = Empty("Sub Go()\r\n    \r\nEnd Sub\r\n");
        editor.CaretOffset = editor.Document.Text.IndexOf("\r\nEnd Sub", StringComparison.Ordinal);

        Type(editor, opening, "b = 1", closing, "c = 2");

        var lines = Text(editor)[Text(editor).IndexOf("Sub Go()", StringComparison.Ordinal)..].Split('\n');
        lines.Should().HaveCount(8);
        lines[2].Should().Be("        b = 1");
        lines[3].Should().BeEquivalentTo("    " + closing, "it's where HexIDE's own was");
        lines[4].Should().Be("    c = 2");
        lines[5].Trim().Should().BeEmpty();
        lines[6].Should().Be("End Sub");
    }

    [AvaloniaFact]
    public void Next_with_two_variables_takes_the_place_of_both()
    {
        var editor = Empty();

        Type(editor, "Sub Go()", "For i = 1 To 3", "For j = 1 To 3", "n = n + 1", "Next j, i");

        Text(editor).TrimEnd('\n').Should().EndWith("""
            Sub Go()
                For i = 1 To 3
                    For j = 1 To 3
                        n = n + 1
                Next j, i
            """.ReplaceLineEndings("\n") + "\n    \nEnd Sub");
    }

    // The outer block's closing line is below it, and isn't its own.
    [AvaloniaTheory]
    [InlineData("If", "End If")]
    [InlineData("For", "Next")]
    [InlineData("Do", "Loop")]
    public void A_block_inside_one_of_its_kind_is_closed_too(string kind, string closing)
    {
        var editor = Empty();
        string Open(string name) => kind switch { "If" => $"If {name} Then", "For" => $"For {name} = 1 To 3", _ => $"Do While {name}" };

        Type(editor, "Sub Go()", Open("a"), Open("b"), "c = 1");

        Text(editor).TrimEnd('\n').Should().EndWith(string.Join('\n', "Sub Go()", "    " + Open("a"), "        " + Open("b"),
            "            c = 1", "            ", "        " + closing, "    " + closing, "End Sub"));
    }

    // Enter after an opener that has its closing line already, however it's indented.
    [AvaloniaTheory]
    [InlineData("        If b Then\r\n            c = 1\r\n        End If\r\n    End If\r\n")]
    [InlineData("        If b Then\r\n            c = 1\r\n    End If\r\n    End If\r\n")]
    [InlineData("        If b Then\r\n            If d Then\r\n            End If\r\n        End If\r\n    End If\r\n")]
    public void A_block_that_is_closed_gets_no_second_closing_line(string inside)
    {
        var editor = Empty("Sub Go()\r\n    If a Then\r\n" + inside + "End Sub\r\n");
        var closers = Text(editor).Split("End If").Length;
        editor.CaretOffset = editor.Document.Text.IndexOf("If b Then", StringComparison.Ordinal) + "If b Then".Length;

        Press(editor, Key.Enter);

        Text(editor).Split("End If").Should().HaveCount(closers);
    }

    // The one below is another block's, was there before, or isn't what HexIDE wrote any more.
    [AvaloniaTheory]
    [InlineData("another block's")]
    [InlineData("the developer's own")]
    [InlineData("changed")]
    [InlineData("further down")]
    public void Any_other_closing_line_stays(string below)
    {
        var editor = Empty("Sub Go()\r\n    \r\nEnd Sub\r\n");
        editor.CaretOffset = editor.Document.Text.IndexOf("\r\nEnd Sub", StringComparison.Ordinal);
        if (below == "the developer's own")
        {
            editor.Document.Insert(editor.CaretOffset, "If a Then\r\n        \r\n    End If");
            editor.CaretOffset = Text(editor).Replace("\n", "\r\n").IndexOf("\r\n    End If", StringComparison.Ordinal);
        }
        else
            Type(editor, "If a Then");
        switch (below)
        {
            case "another block's":
                // Pasted, so HexIDE added nothing for it.
                editor.Document.Insert(editor.CaretOffset, "If b Then\r\n            c = 1\r\n        ");
                editor.CaretOffset = editor.Document.GetLineByOffset(editor.Document.Text.IndexOf("c = 1", StringComparison.Ordinal)).NextLine!.EndOffset;
                break;
            case "changed":
                editor.Document.Insert(editor.Document.Text.IndexOf("End If", StringComparison.Ordinal) + "End If".Length, " ' mine");
                break;
            case "further down":
                Type(editor, "b = 1");
                var caret = editor.CaretOffset;
                editor.Document.Insert(caret, "\r\n        c = 1");
                editor.CaretOffset = caret;
                break;
        }

        Type(editor, "End If");

        Text(editor).Split("End If").Should().HaveCount(3, "both are there");
    }

    [AvaloniaFact]
    public void One_undo_brings_HexIDEs_line_back()
    {
        var editor = Empty();
        Type(editor, "Sub Go()", "If a Then", "b = 1");
        foreach (var letter in "End If")
            editor.TextArea.RaiseEvent(new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = letter.ToString() });
        var before = editor.Document.Text;

        Press(editor, Key.Enter);
        editor.Document.Text.Should().NotBe(before);
        editor.Undo();

        editor.Document.Text.Should().Be(before);
    }

    // Down and Enter on the line HexIDE added took the outer block's closing line, and what was typed next ran outside it.
    [AvaloniaTheory]
    [InlineData("If a Then", "If b Then", "End If")]
    [InlineData("For i = 1 To 3", "For j = 1 To 3", "Next j")]
    public void Enter_on_HexIDEs_own_closing_line_stays_in_the_outer_block(string outer, string inner, string closing)
    {
        var editor = Empty();
        Type(editor, "Sub Go()", outer, inner, "c = 1");
        foreach (var letter in closing)
            editor.TextArea.RaiseEvent(new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = letter.ToString() });
        editor.CaretOffset = editor.Document.GetLineByOffset(editor.CaretOffset).NextLine!.EndOffset;   // Down
        Press(editor, Key.Enter);
        Type(editor, "d = 2");

        Text(editor).Split('\n').Should().Contain("        d = 2", "it's still inside the outer block");
    }

    // The number of Nexts there ought to be. A loop after a colon, a label or a line number has none added for it, so nothing goes for it
    // either, and a loop that's whole on its line counts for nothing.
    [AvaloniaTheory]
    [InlineData("For i = 1 To 3|n = 0: For j = 1 To 3|c = 1|Next j", 2)]
    [InlineData("For i = 1 To 3|Skip: For j = 1 To 3|c = 1|Next j", 2)]
    [InlineData("For i = 1 To 3|10 For j = 1 To 3|c = 1|Next j", 2)]
    [InlineData("For i = 1 To 3|For j = 1 To 3: c = c + 1: Next|Next i", 2)]
    [InlineData("For i = 1 To 3|If a Then For j = 1 To 3: c = c + 1: Next|Next i", 2)]
    [InlineData("For i = 1 To 3|s = \"a: For j = 1 To 3\"|Next i", 1)]
    [InlineData("For i = 1 To 3|For j = 1 To 3|c = 1|Next j, i", 1)]
    [InlineData("For i% = 1 To 3|c = 1|Next i%", 1)]
    [InlineData("For i& = 1 To 3|For j! = 1 To 3|c = 1|Next j!, i&", 1)]
    public void A_typed_Next_takes_only_the_place_of_its_own_loops(string typed, int nexts)
    {
        var editor = Empty();

        Type(editor, ["Sub Go()", .. typed.Split('|')]);

        Text(editor).Split('\n').Sum(line => line.Contains("Next") ? 1 : 0).Should().Be(nexts, "\n{0}", Text(editor));
    }

    [AvaloniaFact]
    public void A_block_opened_on_two_lines_is_closed_by_hand_too()
    {
        var editor = Empty();

        Type(editor, "Sub Go()", "If a Then", "If b And _", "c Then", "d = 1", "End If", "e = 2");

        Text(editor).Split("End If").Should().HaveCount(3);
        Text(editor).Split('\n').Should().Contain("        e = 2");
    }
}
