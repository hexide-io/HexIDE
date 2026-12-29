using System;
using System.Collections.Generic;
using System.Threading;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// Shift+Delete, Shift+Insert and the clipboard in a running program (#9064). The rows are VB6's, from real keys: the oracle page is
/// key-events-keydown-keypress-and-keyup.md.
/// </summary>
public class ShiftDeleteTests
{
    private sealed class NullSink : IDeserializeErrorSink
    {
        public void LogError(string _) { }
    }

    public static TheoryData<string, int, int, Key, string, int, string> Rows()
    {
        var rows = new TheoryData<string, int, int, Key, string, int, string>();
        foreach (var control in new[] { "TextBox", "TextBox MultiLine", "ComboBox" })
        {
            rows.Add(control, 1, 2, Key.Delete, "adef", 1, "bc");
            rows.Add(control, 3, 0, Key.Delete, "abdef", 2, "clp");
            rows.Add(control, 6, 0, Key.Delete, "abcde", 5, "clp");
            rows.Add(control, 0, 0, Key.Delete, "abcdef", 0, "clp");
            rows.Add(control, 1, 2, Key.Insert, "aclpdef", 4, "clp");
            rows.Add(control, 2, 0, Key.Insert, "abclpcdef", 5, "clp");
        }
        return rows;
    }

    [AvaloniaTheory]
    [MemberData(nameof(Rows))]
    public void Shift_with_Delete_or_Insert_does_what_it_does_in_VB6(string control, int start, int length, Key key, string text, int caret, string clipboard)
    {
        using var run = new Run(control, "abcdef", start, length);

        run.Press(key, RawInputModifiers.Shift);

        run.State().Should().Be((text, caret, 0, clipboard));
        run.Changes.Should().Be(text == "abcdef" ? 0 : 1);
    }

    [AvaloniaTheory]
    [InlineData("TextBox")]
    [InlineData("TextBox MultiLine")]
    [InlineData("ComboBox")]
    public void What_Shift_Delete_takes_Shift_Insert_brings_back(string control)
    {
        using var run = new Run(control, "abcdef", 1, 2);

        run.Press(Key.Delete, RawInputModifiers.Shift);
        run.Press(Key.End);
        run.Press(Key.Insert, RawInputModifiers.Shift);

        run.State().Should().Be(("adefbc", 6, 0, "bc"));
    }

    [AvaloniaTheory]
    [InlineData(1, 2)]
    [InlineData(3, 0)]
    public void A_locked_box_keeps_its_text_and_the_clipboard(int start, int length)
    {
        using var run = new Run("TextBox", "abcdef", start, length, "Locked = -1");

        run.Press(Key.Delete, RawInputModifiers.Shift);

        run.State().Should().Be(("abcdef", start, length, "clp"));
        run.Changes.Should().Be(0);
    }

    [AvaloniaTheory]
    [InlineData(1, 2, Key.Delete, RawInputModifiers.Shift, "abcdef", 1, 2)]
    [InlineData(3, 0, Key.Delete, RawInputModifiers.Shift, "abdef", 2, 0)]
    [InlineData(0, 0, Key.Delete, RawInputModifiers.Shift, "abcdef", 0, 0)]
    [InlineData(6, 0, Key.Delete, RawInputModifiers.Shift, "abcde", 5, 0)]
    [InlineData(1, 2, Key.Insert, RawInputModifiers.Control, "abcdef", 1, 2)]
    [InlineData(1, 2, Key.C, RawInputModifiers.Control, "abcdef", 1, 2)]
    [InlineData(1, 2, Key.X, RawInputModifiers.Control, "abcdef", 1, 2)]
    [InlineData(1, 2, Key.Delete, RawInputModifiers.None, "adef", 1, 0)]
    public void A_password_never_goes_to_the_clipboard(int start, int length, Key key, RawInputModifiers modifiers, string text, int caret, int selected)
    {
        using var run = new Run("TextBox", "abcdef", start, length, "PasswordChar = \"*\"");

        run.Press(key, modifiers);

        run.State().Should().Be((text, caret, selected, "clp"));
    }

    [AvaloniaFact]
    public void Nor_does_one_whose_PasswordChar_is_set_after_the_selection()
    {
        using var run = new Run("TextBox", "abcdef", 1, 2, load: "Box1.PasswordChar = \"*\"");

        run.Press(Key.Delete, RawInputModifiers.Shift);

        run.State().Should().Be(("abcdef", 1, 2, "clp"));
    }

    [AvaloniaFact]
    public void At_the_start_of_a_line_it_takes_the_whole_line_break()
    {
        using var run = new Run("TextBox MultiLine", "ab\r\ncd", 4, 0);

        run.Press(Key.Delete, RawInputModifiers.Shift);

        run.State().Should().Be(("abcd", 2, 0, "clp"));
    }

    private sealed class Run : IDisposable
    {
        private readonly VBFormRuntime window;
        private readonly TextBox box;
        private readonly List<Exception> errors = [];
        private readonly Action<string> print;

        public int Changes { get; private set; }

        public Run(string control, string text, int start, int length, string more = "", string load = "")
        {
            var type = control.Split(' ')[0];
            var source = $"""
                VERSION 5.00
                Begin VB.Form Form1
                   ClientHeight = 3000
                   ClientWidth = 4000
                   Begin VB.{type} Box1
                      Height = {(control.EndsWith("MultiLine", StringComparison.Ordinal) ? 900 : 315)}
                      Left = 120
                      {(control.EndsWith("MultiLine", StringComparison.Ordinal) ? "MultiLine = -1" : "")}
                      {more}
                      Top = 120
                      Width = 2000
                   End
                End
                Attribute VB_Name = "Form1"
                Private Sub Form_Load()
                Me.Show
                Box1.Text = Replace("{text.Replace("\r\n", "/", StringComparison.Ordinal)}", "/", vbCrLf)
                Box1.SelStart = {start}
                Box1.SelLength = {length}
                {load}
                Debug.Print "ready"
                End Sub
                Private Sub Box1_Change()
                Debug.Print "Change"
                End Sub
                """;
            var project = new ProjectDefinition(VBProjectType.EXE, "P");
            var form = new FormDeserializer().Deserialize(project, source.ReplaceLineEndings("\r\n"), new NullSink())!;
            project.AddForm(form);
            // What Form_Load writes into the box isn't counted.
            print = line => Changes = line == "ready" ? 0 : Changes + 1;
            VBDebugConsole.Output += print;
            VBWindowContext.Faulted += Failed;
            VBLoader.RunForm(form, CancellationToken.None, out window, null);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            box = (TextBox)window.FocusManager!.GetFocusedElement()!;
            window.Clipboard!.SetTextAsync("clp");
            Dispatcher.UIThread.RunJobs();
        }

        private void Failed(VBWindowContext context, Exception error) => errors.Add(error);

        public void Press(Key key, RawInputModifiers modifiers = RawInputModifiers.None)
        {
            window.KeyPress(key, modifiers, PhysicalKey.None, null);
            window.KeyRelease(key, modifiers, PhysicalKey.None, null);
            Dispatcher.UIThread.RunJobs();
        }

        public (string Text, int Start, int Length, string Clipboard) State()
        {
            var clipboard = "";
            Dispatcher.UIThread.InvokeAsync(async () => clipboard = await window.Clipboard!.TryGetTextAsync() ?? "");
            Dispatcher.UIThread.RunJobs();
            errors.Should().BeEmpty();
            return (box.Text ?? "", Math.Min(box.SelectionStart, box.SelectionEnd), Math.Abs(box.SelectionEnd - box.SelectionStart), clipboard);
        }

        public void Dispose()
        {
            VBDebugConsole.Output -= print;
            VBWindowContext.Faulted -= Failed;
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }
}
