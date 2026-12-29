using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Integration.Tests;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.BuiltinTypes;

namespace HexIDE.Runtime.Integration.Tests.Controls;

// The dotted line of the control with the focus (#9009), beside what VB6 SP6 drew on three forms that gave each control the focus in turn.
public partial class CaptionAndFrameLookTests
{
    [AvaloniaFact]
    public void The_dotted_line_is_where_VB6_draws_it()
    {
        var wrong = new List<string>();
        foreach (var row in File.ReadAllLines(Path.Join(RepoTree.Root(), "IDE", "HexIDE.Runtime.Integration.Tests", "TestData", "FocusLine", "rows.txt"))
            .Where(line => line[0] != '#').Select(line => line.Split('\t')))
        {
            var (kind, width, height, properties, font, line) = (row[0], int.Parse(row[1]), int.Parse(row[2]), row[3], row[4], row[7]);
            // Off Windows a font that isn't listed is measured as it's drawn.
            if (font != "MS Sans Serif" && (!OperatingSystem.IsWindows() || !VBFontExtensions.IsInstalled(font)))
                continue;
            var margin = kind == "CommandButton" || properties.Contains("Style") ? 4 : 0;
            var expected = new HashSet<(int, int)>();
            if (line != "none")
            {
                var (box, sides) = (line.Split(' ')[0].Split(',').Select(int.Parse).ToArray(), line.Split(' ')[1]);
                for (var x = box[0]; x <= box[2]; x++)
                    for (var y = box[1]; y <= box[3]; y++)
                        if ((x + y) % 2 != 0 && (x == box[0] && sides.Contains('L') || y == box[1] && sides.Contains('T') || x == box[2] && sides.Contains('R') || y == box[3] && sides.Contains('B')))
                            expected.Add((x, y));
            }
            Show(kind, width, height, (properties == "-" ? "" : properties + ": ") + (kind == "OptionButton" ? "Value = -1: " : "") + $"Caption = \"{row[8]}\"", look =>
            {
                var focused = look.Focused();
                // A letter can cover a dot.
                expected.RemoveWhere(dot => look.At(dot.Item1, dot.Item2) == Black);
                var changed = Changed(look, focused, width, height, margin);
                // Drawing the circle again can make its own edge darker.
                if (kind == "OptionButton")
                    changed.RemoveWhere(dot => dot.Item1 is > 0 and < 15 && !expected.Contains(dot) && !properties.Contains("Alignment") || properties.Contains("Alignment") && dot.Item1 > width - 14);
                if (!changed.SetEquals(expected))
                    wrong.Add($"{string.Join(", ", row)}: {Outline(expected)} in VB6, {Outline(changed)} here");
            }, inner: FontBlock(font, double.Parse(row[5], CultureInfo.InvariantCulture), int.Parse(row[6])));
        }
        string.Join("\n", wrong).Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData("Style = 0")]
    [InlineData("Style = 1")]
    public void Nothing_stands_behind_the_words_of_a_pressed_button(string style) =>
        Show("CommandButton", 80, 40, style + ": Caption = \"i    i\"", look =>
        {
            var at = Button(look).TranslatePoint(new(40, 20), look.Window)!.Value;
            look.Window.MouseDown(at, MouseButton.Left);
            var held = look.Picture();
            look.Window.MouseUp(at, MouseButton.Left);
            (from y in Enumerable.Range(6, 28) select held.At(40, y)).Should().OnlyContain(pixel => pixel == Face, "between the letters");
        });

    private static string Outline(HashSet<(int X, int Y)> dots) => dots.Count == 0 ? "none"
        : $"{dots.Count} from {dots.Min(dot => dot.X)}, {dots.Min(dot => dot.Y)} to {dots.Max(dot => dot.X)}, {dots.Max(dot => dot.Y)}";

    private static HashSet<(int, int)> Changed(Look before, Look after, int width, int height, int margin) =>
        [.. from x in Enumerable.Range(margin, width - 2 * margin) from y in Enumerable.Range(margin, height - 2 * margin) where before.At(x, y) != after.At(x, y) select (x, y)];

    private const uint Face = 0xF0F0F0;

    [AvaloniaTheory]
    // Black on any ground, and nothing between the dots.
    [InlineData("BackColor = &H000000FF&", 0xFF0000u, 0xFF0000u)]
    // White between them on a black ground, where the dots don't show.
    [InlineData("BackColor = &H00000000&: ForeColor = &H00FFFFFF&", 0u, 0xFFFFFFu)]
    [InlineData("ForeColor = &H000000FF&", 0xF0F0F0u, 0x0FF0F0u)]
    public void Between_the_dots_the_ForeColor_shows(string properties, uint ground, uint between) =>
        Show("CheckBox", 80, 25, properties + ": Caption = \"OK\"", look =>
        {
            look.At(18, 4).Should().Be(ground);
            look = look.Focused();
            // The line goes from 17, 4 to 33, 19.
            (look.At(17, 4), look.At(18, 4), look.At(19, 4), look.At(33, 5)).Should().Be((Black, between, Black, between));
        });

    [AvaloniaFact]
    public void On_the_white_dots_of_a_button_thats_on_the_line_is_solid() =>
        Show("CheckBox", 80, 40, "Style = 1: Value = 1: Caption = \"OK\"", look =>
        {
            look = look.Focused();
            Enumerable.Range(4, 72).Select(x => look.At(x, 4)).Should().OnlyContain(pixel => pixel == Black);
            Enumerable.Range(4, 32).Select(y => look.At(75, y)).Should().OnlyContain(pixel => pixel == Black);
        });

    [AvaloniaTheory]
    [InlineData("CommandButton", "Style = 0")]
    [InlineData("CommandButton", "Style = 1")]
    [InlineData("CheckBox", "Style = 1")]
    public void It_stays_where_it_is_while_the_button_is_held_down(string kind, string properties) =>
        Show(kind, 80, 40, properties + ": Caption = \"\"", look =>
        {
            Button(look).Content = " ";
            look = look.Focused();
            var at = Button(look).TranslatePoint(new(40, 20), look.Window)!.Value;
            look.Window.MouseDown(at, MouseButton.Left);
            var held = look.Picture();
            look.Window.MouseUp(at, MouseButton.Left);
            Changed(look, held, 80, 40, 4).Should().BeEmpty();
            (held.At(5, 4), held.At(6, 4)).Should().Be((Black, Face));
        });

    [AvaloniaTheory]
    [InlineData("CommandButton")]
    [InlineData("CheckBox")]
    [InlineData("OptionButton")]
    public void It_goes_with_the_focus_and_the_keyboard_adds_no_other(string kind) =>
        Show(kind, 80, 25, (kind == "OptionButton" ? "Value = -1: " : "") + "Caption = \"OK\"", look =>
        {
            var focused = look.Focused();
            var other = look.Window.GetVisualDescendants().OfType<VBTextBox>().Single();
            other.Focus();
            Changed(look, look.Picture(), 80, 25, 4).Should().BeEmpty();
            look.Window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            Button(look).IsFocused.Should().BeTrue();
            var tabbed = look.Picture();
            for (var x = -8; x < 88; x++)
                for (var y = -8; y < 33; y++)
                    tabbed.At(x, y).Should().Be(focused.At(x, y), "nothing else is drawn at {0}, {1}", x, y);
        });
}
