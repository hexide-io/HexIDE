using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using HexIDE.Integration.Tests;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// Selecting in a RichTextBox with the mouse (#9047). Each row of mouse.txt is one gesture on VB6 SP6's own control, with the events it raised and the selection in each and
/// afterwards, native and p-code alike (2026-12-26): in-box-controls-the-richtextbox.md.
/// </summary>
public class RichTextBoxMouseTests
{
    private const string First = "Hello, big  wide world\r\nit's 3.14 (foo-bar) a_b end\r\n\r\nlast";
    private const string Second = "eins zwei drüben äh, o'clock e-mail x_1 a.b";

    private sealed class Recorder : Decorator, IModuleExecutionRoot
    {
        public List<string> Calls { get; } = [];

        public void ExecuteSub(string name, IReadOnlyList<Vb6Value>? args = null)
        {
            var box = (VBRichTextBox)Child!;
            var at = $"({box.Start},{box.Length})";
            switch (name[2..])
            {
                case "MouseDown" or "MouseUp": Calls.Add($"{name[2..]}{args![0].Value}{args[1].Value}{at}"); break;
                case "SelChange": Calls.Add("SelChange" + at); break;
                case "Click" or "DblClick": Calls.Add(name[2..]); break;
            }
        }
    }

    private static string Rows() =>
        File.ReadAllText(Path.Combine(RepoTree.Root(), "IDE", "HexIDE.Runtime.Integration.Tests", "TestData", "RichTextBox", "mouse.txt")).ReplaceLineEndings("\n").TrimEnd('\n');

    [AvaloniaTheory]
    [InlineData("drag", 115)]
    [InlineData("clicks", 199)]
    [InlineData("words", 9)]
    [InlineData("paragraphs", 9)]
    [InlineData("press", 3)]
    [InlineData("shift-press", 3)]
    [InlineData("right", 2)]
    public void Selects_as_in_VB6(string gesture, int count)
    {
        var rows = Rows().Split('\n').Where(row => row.Split(' ')[1] == gesture).ToArray();
        rows.Should().HaveCount(count);
        var wrong = new List<string>();
        foreach (var row in rows)
        {
            var split = Regex.Match(row, @"^(.) \S+ (.*?) ?> (.*) \| (\d+,\d+)(?: then (\S+) (\d+,\d+))?$");
            var numbers = Regex.Matches(split.Groups[2].Value, @"-?\d+").Select(n => int.Parse(n.Value)).ToArray();
            if (Unlike(gesture, split.Groups[1].Value, numbers)) continue;
            var is1 = Run(gesture, split.Groups[1].Value switch { "u" => Second, "e" => "", _ => First }, split.Groups[2].Value, numbers, split.Groups[5].Value);
            var vb6 = $"{split.Groups[3].Value} | {split.Groups[4].Value} {split.Groups[6].Value}".TrimEnd();
            if (!Fixed.Value) (is1, vb6) = (WithoutTheWay(is1), WithoutTheWay(vb6));
            if (is1 != vb6) wrong.Add($"{row[..row.IndexOf('>')]}\n  VB6 {vb6}\n  is  {is1}");
        }
        string.Join("\n", wrong).Should().BeEmpty();
    }

    // Two things are measured and left: VB6 counts the first letter behind a space to the word before it where that's an umlaut, so a double click on "drüben" takes "drüben ä". And
    // within a letter or two of where a drag began, the pointer is a few pixels further than the letter that's taken.
    private static bool Unlike(string gesture, string text, int[] n) =>
        gesture == "clicks" && text == "u" && n[3] is >= 10 and <= 16
        || gesture == "drag" && n[2] == 57 && n[5] == 59 && n[6] < 0
        // Without Courier New the letters have other widths. Then a few pixels are another part of a letter, and a place in the first line is another letter in the last.
        || !Fixed.Value && (gesture == "drag" && (Math.Abs(n[2] - n[5]) <= 3 || n[6] < 0) || gesture is "press" or "shift-press" && n[1] > 40);

    // Whether the machine has a font with VB6's widths for this. Linux has none by itself.
    private static readonly Lazy<bool> Fixed = new(() =>
    {
        double Wide(string text)
        {
            using var layout = new TextLayout(text, new Typeface("Courier New"), 10 * 96 / 72.0, Brushes.Black);
            return layout.WidthIncludingTrailingWhitespace;
        }
        return Math.Abs(Wide("iiii") - Wide("WWWW")) < 0.01;
    });

    // A drag with Shift says what's selected at every step, and which letters the steps are at depends on the widths. What it ends with doesn't.
    private static string WithoutTheWay(string seen) => Regex.Replace(seen, @"(SelChange\(\d+,\d+\) )+(?=MouseUp)", "SelChanges ");

    private static string Run(string gesture, string text, string what, int[] n, string then)
    {
        var box = new VBRichTextBox();
        VBProps.SetName(box, "r");
        var recorder = new Recorder { Child = box };
        var window = new Window { Content = recorder, Width = 373, Height = 173 };
        window.Show();
        try
        {
            box.SetText(text);
            box.Select(0, text.Length);
            box.FormatSelection(format => format with { FontName = "Courier New", PointSize = 10, HalfPoints = 20 });
            window.UpdateLayout();
            box.Focus();
            using var layout = new TextLayout(text, new Typeface("Courier New"), 10 * 96 / 72.0, Brushes.Black, textWrapping: TextWrapping.Wrap, maxWidth: box.Bounds.Width - 4);
            Point At(int letter, double x, double y)
            {
                var place = layout.HitTestTextPosition(letter);
                var wide = letter < text.Length && text[letter] is not ('\r' or '\n') ? layout.HitTestTextRange(letter, 1).First().Width / 8 : 1;
                return new Point(2 + place.X + x * wide, 2 + place.Y + y);
            }

            void Down(Point at, MouseButton button = MouseButton.Left, RawInputModifiers keys = default) => window.MouseDown(at, button, keys);
            void Up(Point at, MouseButton button = MouseButton.Left, RawInputModifiers keys = default) => window.MouseUp(at, button, keys);
            void Move(Point at, RawInputModifiers keys = default) => window.MouseMove(at, keys | RawInputModifiers.LeftMouseButton);
            RawInputModifiers Held(int key) => key switch { 16 => RawInputModifiers.Shift, 17 => RawInputModifiers.Control, 18 => RawInputModifiers.Alt, _ => default };

            // Another button somewhere else, so that what comes next is a first click.
            Down(new Point(300, 150), MouseButton.Right);
            Up(new Point(300, 150), MouseButton.Right);
            box.Select(gesture is "words" or "paragraphs" ? 0 : gesture is "press" or "shift-press" || what.Length == 0 ? 12 : gesture == "right" ? 5 : gesture == "drag" ? n[0] : n[1],
                gesture == "right" && what.Length > 0 ? 4 : gesture == "drag" ? n[1] : gesture == "clicks" ? n[2] : 0);
            recorder.Calls.Clear();
            switch (gesture)
            {
                case "drag":
                    var (from, to, keys) = (At(n[2], n[3], n[4]), At(n[5], n[6], n[7]), Held(n[8]));
                    Down(from, keys: keys);
                    for (var step = 1; step <= 5; step++) Move(new Point(Math.Round(from.X + (to.X - from.X) * step / 5), Math.Round(from.Y + (to.Y - from.Y) * step / 5)), keys);
                    Up(to, keys: keys);
                    break;
                case "clicks":
                    for (var click = 0; click < n[0]; click++)
                    {
                        Down(At(n[3], n[4], 8), keys: Held(n[5]));
                        Up(At(n[3], n[4], 8), keys: Held(n[5]));
                    }
                    break;
                case "words" or "paragraphs":
                    for (var click = 1; click < (gesture == "words" ? 2 : 3); click++)
                    {
                        Down(At(n[0], 3, 8));
                        Up(At(n[0], 3, 8));
                    }
                    Down(At(n[0], 3, 8));
                    var last = At(n[0], 3, 8);
                    for (var step = 1; step <= 5; step++) Move(last = At((int)Math.Round(n[0] + (n[1] - n[0]) * step / 5.0), 3, 8));
                    Up(last);
                    break;
                case "right":
                    Down(At(what.Length == 0 ? 3 : 7, 1, 8), MouseButton.Right);
                    Up(At(what.Length == 0 ? 3 : 7, 1, 8), MouseButton.Right);
                    break;
                default:
                    Down(At(n[0], 1, n[1]), keys: gesture == "press" ? default : RawInputModifiers.Shift);
                    Up(At(n[0], 1, n[1]), keys: gesture == "press" ? default : RawInputModifiers.Shift);
                    break;
            }
            // Dragging words raises one for each time the pointer moves, which is as often as Windows says.
            var calls = recorder.Calls.Where((call, i) => i == 0 || !call.StartsWith("SelChange", StringComparison.Ordinal) || call != recorder.Calls[i - 1]);
            var seen = $"{string.Join(" ", calls)} | {box.Start},{box.Length}";
            if (then.Length == 0) return seen;
            if (then == "x") window.KeyTextInput("x");
            else window.KeyPress(then.Contains("LEFT") ? Key.Left : Key.Right, then[0] == '+' ? RawInputModifiers.Shift : default, PhysicalKey.None, null);
            return $"{seen} {box.Start},{box.Length}";
        }
        finally { window.Close(); }
    }
}
