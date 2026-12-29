using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>PasswordChar (#8898), as VB6 SP6 has it, native and p-code alike (docs/vb6-fidelity-oracle/a-textboxs-passwordchar-alignment-and-borderstyle.md).</summary>
public class TextBoxPasswordCharTests
{
    [AvaloniaTheory]
    [InlineData("\"*\"", 0, "42")]
    [InlineData("\"\"", 0, "none")]
    [InlineData("\"ab\"", 380, "35")]
    [InlineData("Chr(233)", 0, "233")]
    [InlineData("ChrW(8226)", 0, "8226")]
    [InlineData("ChrW(1078)", 0, "63")]
    [InlineData("\" \"", 0, "32")]
    [InlineData("Chr(0)", 0, "none")]
    [InlineData("Chr(13)", 0, "13")]
    [InlineData("5", 0, "53")]
    [InlineData("12", 380, "35")]
    [InlineData("True", 380, "35")]
    [InlineData("Empty", 0, "none")]
    [InlineData("Null", 94, "35")]
    [InlineData("#1/2/2000#", 380, "35")]
    [InlineData("Array(1)", 13, "35")]
    [InlineData("Nothing", 91, "35")]
    public void Takes_one_character_and_refuses_what_VB6_refuses(string value, int error, string code)
    {
        foreach (var multiLine in new[] { false, true })
        {
            using var run = new Run($"""
                Dim v As Variant
                Text1.PasswordChar = "#"
                On Error Resume Next
                {(value == "Nothing" ? "Set v = Nothing" : "v = " + value)}
                Text1.PasswordChar = v
                Debug.Print CStr(Err.Number) & " " & IIf(Len(Text1.PasswordChar) = 0, "none", AscW(Text1.PasswordChar & "x")) & " " & TypeName(Text1.PasswordChar)
                Debug.Print Text1.Text & " " & Len(Text1.Text)
                """, "Text = \"secret\"" + (multiLine ? "\nMultiLine = -1 'True" : ""));
            run.Printed.Should().Equal($"{error} {code} String", "secret 6");
        }
    }

    [AvaloniaTheory]
    [InlineData("*", false, '*')]
    [InlineData("*", true, '*')]
    [InlineData("\u00E9", false, '\u00E9')]
    [InlineData("\"\"", false, '"')]
    public void A_saved_one_hides_the_text_and_leaves_Text_and_SelText_alone(string saved, bool multiLine, char drawn)
    {
        using var run = new Run("""
            Text1.SelStart = 1: Text1.SelLength = 3
            Debug.Print Text1.Text & " " & Text1.SelText
            Text1.SelText = "XY"
            Debug.Print Text1.Text & " " & Text1.SelStart
            """, $"PasswordChar = \"{saved}\"\nText = \"secret\"" + (multiLine ? "\nMultiLine = -1 'True" : ""));
        run.Printed.Should().Equal("secret ecr", "sXYet 3");
        run.Presenter.PasswordChar.Should().Be(drawn);
        run.Presenter.RevealPassword.Should().BeFalse();
        ((Avalonia.Automation.Provider.IValueProvider)Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(run.Box)).Value
            .Should().Be(new string(drawn, 5), "a screen reader reads it aloud");
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Copy_and_Cut_do_nothing_and_Paste_does(bool multiLine)
    {
        using var run = new Run("Text1.SelStart = 1: Text1.SelLength = 3", "PasswordChar = \"*\"\nText = \"secret\"" + (multiLine ? "\nMultiLine = -1 'True" : ""));
        var keys = Avalonia.Application.Current!.PlatformSettings!.HotkeyConfiguration;
        var board = run.Window.Clipboard!;
        await board.SetTextAsync("before");
        try
        {
            foreach (var gesture in keys.Copy.Concat(keys.Cut).Where(gesture => gesture.Key is Key.C or Key.X))
            {
                run.Press(gesture);
                (await board.TryGetTextAsync()).Should().Be("before");
                run.Box.Text.Should().Be("secret");
            }
            await board.SetTextAsync("pq");
            run.Press(keys.Paste[0]);
            run.Box.Text.Should().Be("spqet");
        }
        finally
        {
            await board.ClearAsync();
        }
    }

    [AvaloniaFact]
    public void A_loaded_element_hides_its_text_as_the_first_does()
    {
        using var run = new Run("Load Text1(1): Debug.Print Text1(1).PasswordChar", "Index = 0\nPasswordChar = \"*\"");
        run.Printed.Should().Equal("*");
    }

    private sealed class Run : IDisposable
    {
        private readonly CancellationTokenSource cancel = new();
        private readonly List<Exception> faults = [];
        public List<string> Printed { get; } = [];
        public VBFormRuntime Window { get; }
        public VBTextBox Box { get; }
        public TextPresenter Presenter => Box.GetVisualDescendants().OfType<TextPresenter>().Single();

        public Run(string code, string saved)
        {
            var project = new ProjectDefinition(VBProjectType.EXE, "P");
            var form = new FormDeserializer().Deserialize(project, $"""
                VERSION 5.00
                Begin VB.Form Form1
                   ClientHeight = 1500
                   ClientWidth = 3000
                   Begin VB.TextBox Text1
                      Height = 315
                      Width = 1800
                {saved}
                   End
                End
                Attribute VB_Name = "Form1"
                Private Sub Form_Load()
                {code}
                End Sub

                """.ReplaceLineEndings("\r\n"), new UserControlKeyTests.Sink())!;
            project.AddForm(form);
            VBDebugConsole.Output += Printed.Add;
            VBWindowContext.Faulted += Faulted;
            VBWindowContext.RunTimeError += Faulted;
            VBWindowContext.CompileError += Faulted;
            _ = VBLoader.RunForm(form, cancel.Token, out var window);
            Window = window;
            Dispatcher.UIThread.RunJobs();
            faults.Should().BeEmpty();
            Box = Window.GetVisualDescendants().OfType<VBTextBox>().First();
            Box.Focus();
            Window.UpdateLayout();
        }

        public void Press(KeyGesture gesture)
        {
            var modifiers = (RawInputModifiers)gesture.KeyModifiers;
            Window.KeyPress(gesture.Key, modifiers, PhysicalKey.None, null);
            Window.KeyRelease(gesture.Key, modifiers, PhysicalKey.None, null);
            Dispatcher.UIThread.RunJobs();
            faults.Should().BeEmpty();
        }

        private void Faulted(VBWindowContext _, Exception error) => faults.Add(error);

        public void Dispose()
        {
            cancel.Cancel();
            Dispatcher.UIThread.RunJobs();
            VBDebugConsole.Output -= Printed.Add;
            VBWindowContext.Faulted -= Faulted;
            VBWindowContext.RunTimeError -= Faulted;
            VBWindowContext.CompileError -= Faulted;
        }
    }
}
