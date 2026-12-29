using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Classic.Avalonia.Theme;
using HexIDE.Integration.Tests;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>A TextBox's Alignment and BorderStyle (#8901), as VB6 SP6 has them, native and p-code alike (docs/vb6-fidelity-oracle/a-textboxs-passwordchar-alignment-and-borderstyle.md).</summary>
public class TextBoxAlignmentTests
{
    // Each line of the file is a statement that ran with the second and third characters selected, and what VB6 gave: the error, Alignment, BorderStyle,
    // the selection, and how many Change events there were. The statements of one box follow each other.
    [AvaloniaTheory]
    [InlineData("Sng", "")]
    [InlineData("Mul", "MultiLine = -1 'True")]
    [InlineData("Non", "BorderStyle = 0 'None")]
    [InlineData("Flt", "Appearance = 0 'Flat")]
    [InlineData("Non2", "BorderStyle = 0 'None")]
    [InlineData("FlN2", "Appearance = 0 'Flat\nBorderStyle = 0 'None")]
    public void Code_sets_them_as_in_VB6(string box, string saved)
    {
        var rows = File.ReadAllLines(Path.Combine(RepoTree.Root(), "IDE", "HexIDE.Runtime.Integration.Tests", "TestData", "TextBox", "alignment-and-borderstyle.txt"))
            .Select(line => line.Split('\t')).Where(row => row[0] == box).ToArray();
        rows.Should().NotBeEmpty();
        using var run = new Run("On Error Resume Next\n" + string.Concat(rows.Select(row => $"""
            Text1.SelStart = 1: Text1.SelLength = 2: changes = 0: Err.Clear
            Text1.{row[1]}
            Debug.Print CStr(Err.Number) & " " & Text1.Alignment & " " & Text1.BorderStyle & " " & Text1.SelStart & "+" & Text1.SelLength & " " & changes & " " & TypeName(Text1.Alignment) & TypeName(Text1.BorderStyle) & " " & Text1.Text

            """)), saved);

        run.Printed.Zip(rows).Where(pair => pair.First != string.Join(" ", pair.Second[2..]) + " IntegerInteger iiiii")
            .Select(pair => $"{pair.Second[1]}: {string.Join(" ", pair.Second[2..])} in VB6, {pair.First} here").Should().BeEmpty();
        run.Printed.Should().HaveCount(rows.Length);
    }

    // How many pixels are free beside the text, on the side it's aligned to.
    [AvaloniaTheory]
    [InlineData("", "", 3)]
    [InlineData("MultiLine = -1 'True", "", 3)]
    [InlineData("Appearance = 0 'Flat", "", 2)]
    [InlineData("BorderStyle = 0 'None", "", 0)]
    [InlineData("MultiLine = -1 'True\nBorderStyle = 0 'None", "", 0)]
    [InlineData("Alignment = 1 'Right Justify", "", 3)]
    [InlineData("Alignment = 1 'Right Justify\nMultiLine = -1 'True", "", 3)]
    [InlineData("BorderStyle = 0 'None", "Text1.Alignment = 1", 0)]
    [InlineData("", "Text1.Alignment = 1", 3)]
    [InlineData("", "Text1.BorderStyle = 0", 1)]
    [InlineData("", "Text1.BorderStyle = 0: Text1.BorderStyle = 1", 3)]
    [InlineData("MultiLine = -1 'True", "Text1.BorderStyle = 0", 1)]
    [InlineData("Appearance = 0 'Flat", "Text1.BorderStyle = 0", 2)]
    [InlineData("Appearance = 0 'Flat", "Text1.BorderStyle = 0: Text1.BorderStyle = 1", 3)]
    [InlineData("BorderStyle = 0 'None", "Text1.BorderStyle = 1", 2)]
    [InlineData("BorderStyle = 0 'None", "Text1.BorderStyle = 1: Text1.Alignment = 1", 3)]
    [InlineData("Appearance = 0 'Flat\nBorderStyle = 0 'None", "Text1.BorderStyle = 1", 1)]
    public void The_text_keeps_VB6s_distance_from_the_edge(string saved, string code, int free)
    {
        using var run = new Run(code, saved);
        var (left, right) = run.Free();
        (run.Box.VbAlignment == 1 ? right : left).Should().BeApproximately(free, 0.6);
        (run.Box.VbAlignment == 1 ? left : right).Should().BeGreaterThan(50, "the text is short");
    }

    [AvaloniaTheory]
    [InlineData("Alignment = 2 'Center", "")]
    [InlineData("Alignment = 2 'Center\nMultiLine = -1 'True", "")]
    [InlineData("BorderStyle = 0 'None", "Text1.Alignment = 2")]
    public void Centred_text_has_the_same_room_on_both_sides(string saved, string code)
    {
        using var run = new Run(code, saved);
        var (left, right) = run.Free();
        left.Should().BeApproximately(right, 1.1).And.BeGreaterThan(20);
    }

    [AvaloniaTheory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void A_text_wider_than_the_box_shows_its_beginning(int alignment)
    {
        using var run = new Run($"Text1.Text = \"one two three four five six seven eight nine ten eleven twelve\": Text1.Alignment = {alignment}", "");
        // The text's width is rounded up to a whole pixel, and text aligned to the right ends there.
        run.Free().Left.Should().BeApproximately(3, alignment == 1 ? 1 : 0.6);
    }

    // VB6 leaves the horizontal bar out and wraps, as long as the text isn't aligned to the left.
    [AvaloniaTheory]
    [InlineData(1, "Alignment = 1 'Right Justify", "", true)]
    [InlineData(3, "Alignment = 2 'Center", "", true)]
    [InlineData(3, "", "Text1.Alignment = 1", true)]
    [InlineData(1, "", "Text1.Alignment = 1: Text1.Alignment = 0", false)]
    [InlineData(3, "Alignment = 1 'Right Justify", "Text1.Alignment = 0", false)]
    public void Several_lines_that_are_not_on_the_left_always_wrap(int bars, string saved, string code, bool wraps)
    {
        using var run = new Run(code, $"{saved}\nMultiLine = -1 'True\nScrollBars = {bars}");
        run.Box.TextWrapping.Should().Be(wraps ? TextWrapping.Wrap : TextWrapping.NoWrap);
        (ScrollViewer.GetHorizontalScrollBarVisibility(run.Box) == ScrollBarVisibility.Visible).Should().Be(!wraps);
        (ScrollViewer.GetVerticalScrollBarVisibility(run.Box) == ScrollBarVisibility.Visible).Should().Be(bars == 3);
    }

    // With MultiLine, VB6 raises Change for a new Alignment when the text isn't the one the form was saved with.
    [AvaloniaTheory]
    [InlineData("MultiLine = -1 'True", "iiiii", 0)]
    [InlineData("MultiLine = -1 'True", "other", 1)]
    [InlineData("", "iiiii", 1)]
    public void A_new_Alignment_raises_Change(string saved, string text, int times)
    {
        using var run = new Run($"""
            Text1.Text = "{text}"
            changes = 0
            Text1.Alignment = 1
            Debug.Print changes & " " & seen
            """, saved);
        run.Printed.Should().Equal($"{times} " + (times == 0 && text == "iiiii" ? "" : $"1 0+0 {text}"));
    }

    [AvaloniaFact]
    public void A_loaded_element_has_them_from_the_first()
    {
        using var run = new Run("""
            Text1(0).Alignment = 1: Text1(0).BorderStyle = 0
            Load Text1(1)
            Text1(0).Alignment = 0
            Debug.Print Text1(1).Alignment & " " & Text1(1).BorderStyle
            """, "Index = 0");
        run.Printed.Should().Equal("1 0");
    }

    [AvaloniaTheory]
    [InlineData("")]
    [InlineData("BorderStyle = 0 'None")]
    public void A_disabled_box_keeps_its_face_and_greys_its_text(string saved)
    {
        using var run = new Run("Text1.Enabled = False", saved);
        run.Box.GetVisualDescendants().OfType<ClassicBorderDecorator>().First().Opacity.Should().Be(1);
        var grey = (ISolidColorBrush)Application.Current!.FindResource("VBSystemColor.Graytext")!;
        TextElement.GetForeground(run.Presenter).Should().BeAssignableTo<ISolidColorBrush>().Which.Color.Should().Be(grey.Color);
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
            var index = saved.Contains("Index", StringComparison.Ordinal);
            var form = new FormDeserializer().Deserialize(project, $"""
                VERSION 5.00
                Begin VB.Form Form1
                   ClientHeight = 1500
                   ClientWidth = 3000
                   Begin VB.TextBox Text1
                      Height = 600
                      Width = 1500
                      Text = "iiiii"
                {saved}
                   End
                End
                Attribute VB_Name = "Form1"
                Private changes As Integer, seen As String
                Private Sub Form_Load()
                {code}
                End Sub
                {(index ? "" : """
                Private Sub Text1_Change()
                changes = changes + 1
                seen = Text1.Alignment & " " & Text1.SelStart & "+" & Text1.SelLength & " " & Text1.Text
                End Sub
                """)}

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
            Window.UpdateLayout();
        }

        /// <summary>The pixels between the box's own edge and its first line of text, on the left and on the right.</summary>
        public (double Left, double Right) Free()
        {
            var at = Presenter.TranslatePoint(default, Box)!.Value.X;
            var line = Presenter.TextLayout.TextLines[0];
            return (at + line.Start, Box.Bounds.Width - at - line.Start - line.Width);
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
