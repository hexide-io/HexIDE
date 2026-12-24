using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Integration.Tests;
using HexIDE.Integration.Tests.Views;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// A list rests on whole rows, or whole columns, whatever moves it (#8139). Each line below is what VB6 SP6 logged, native and
/// p-code alike, for a ListBox 2400 x 2205 twips with 60 items: the step, ListIndex and TopIndex after it, and the events with
/// the number each read. MultiSelect 1 and 2 logged what the plain list did.
/// </summary>
public class ListBoxWholeRowsTests : WindowTestFixture
{
    private const string Rows = """
        start | 0 0 |
        wheel down | 0 3 |
        wheel down again | 0 6 |
        wheel up | 0 3 |
        wheel down by a third | 0 4 |
        and the other two thirds | 0 6 |
        at the end | 59 49 |
        wheel up from the end | 59 46 |
        wheel down twice | 59 49 |
        ListIndex = 50 | 50 40 | Click50/40
        ListIndex = 5 | 5 5 | Click5/5
        ListIndex 10, TopIndex 0 | 10 0 |
        Down | 11 1 | Click11/1 Scroll1
        Down | 12 2 | Click12/2 Scroll2
        Page Down | 22 12 | Click22/12 Scroll12
        Page Down | 32 22 | Click32/22 Scroll22
        End | 59 49 | Click59/49 Scroll49
        Up | 58 49 | Click58/49
        Page Up | 48 48 | Click48/48 Scroll48
        Page Up | 38 38 | Click38/38 Scroll38
        Home | 0 0 | Click0/0 Scroll0
        start | 0 0 |
        the last arrow | 0 1 | Scroll1
        the track | 0 11 | Scroll11
        the first arrow | 0 10 | Scroll10
        the letter x | 40 30 | Click40/30 Scroll30
        the letter i | 41 31 | Click41/31 Scroll31
        Selected(30) = True | 30 20 | Click30/20
        """;

    private const string CheckboxRows = """
        start | 0 0 |
        wheel down | 0 3 |
        wheel down again | 0 6 |
        wheel up | 0 3 |
        wheel down by a third | 0 4 |
        and the other two thirds | 0 6 |
        at the end | 59 51 |
        wheel up from the end | 59 48 |
        wheel down twice | 59 51 |
        ListIndex = 50 | 50 42 | Click50/42
        ListIndex = 5 | 5 5 | Click5/5
        ListIndex 10, TopIndex 0 | 10 0 |
        Down | 11 3 | Click11/3 Scroll3
        Down | 12 4 | Click12/4 Scroll4
        Page Down | 20 12 | Click20/12 Scroll12
        Page Down | 28 20 | Click28/20 Scroll20
        End | 59 51 | Click59/51 Scroll51
        Up | 58 51 | Click58/51
        Page Up | 50 50 | Click50/50 Scroll50
        Page Up | 42 42 | Click42/42 Scroll42
        Home | 0 0 | Click0/0 Scroll0
        start | 0 0 |
        the last arrow | 0 1 | Scroll1
        the track | 0 9 | Scroll9
        the first arrow | 0 8 | Scroll8
        the letter x | 40 32 | Click40/32 Scroll32
        the letter i | 41 33 | Click41/33 Scroll33
        Selected(30) = True | 30 22 | Click30/22
        """;

    private const string ColumnRows = """
        start | 0 0 |
        wheel down | 0 27 |
        wheel down again | 0 45 |
        wheel up | 0 18 |
        wheel down by a third | 0 27 |
        and the other two thirds | 0 45 |
        at the end | 59 45 |
        wheel up from the end | 59 18 |
        wheel down twice | 59 45 |
        ListIndex = 50 | 50 36 | Click50/36
        ListIndex = 5 | 5 0 | Click5/0
        ListIndex 10, TopIndex 0 | 10 0 |
        Down | 11 0 | Click11/0
        Down | 12 0 | Click12/0
        Page Down | 29 18 | Click29/18 Scroll18
        Page Down | 46 36 | Click46/36 Scroll36
        End | 59 45 | Click59/45 Scroll45
        Up | 58 45 | Click58/45
        Page Up | 41 36 | Click41/36 Scroll36
        Page Up | 24 18 | Click24/18 Scroll18
        Home | 0 0 | Click0/0 Scroll0
        start | 0 0 |
        the last arrow | 0 9 | Scroll9
        the track | 0 27 | Scroll27
        the first arrow | 0 18 | Scroll18
        the letter x | 40 27 | Click40/27 Scroll27
        the letter i | 41 27 | Click41/27
        Selected(30) = True | 30 18 | Click30/18
        """;

    private sealed class Recorder : Decorator, IModuleExecutionRoot
    {
        public VBListBox? List { get; set; }
        public string Events { get; set; } = "";
        public void ExecuteSub(string name, IReadOnlyList<Vb6Value>? args = null)
        {
            if (name == "List1_Click")
                Events += $" Click{List!.ListIndex}/{List.TopIndex}";
            else if (name == "List1_Scroll")
                Events += $" Scroll{List!.TopIndex}";
            else if (name is "List1_MouseDown" or "List1_MouseUp")
                Events += " " + name;
        }
    }

    [AvaloniaTheory]
    [InlineData("MultiSelect = 0", Rows, 1.0)]
    [InlineData("MultiSelect = 0", Rows, 1.5)]
    [InlineData("MultiSelect = 1", Rows, 1.0)]
    [InlineData("MultiSelect = 1", Rows, 1.5)]
    [InlineData("MultiSelect = 2", Rows, 1.0)]
    [InlineData("MultiSelect = 2", Rows, 1.5)]
    [InlineData("Style = 1", CheckboxRows, 1.0)]
    [InlineData("Style = 1", CheckboxRows, 1.5)]
    [InlineData("Columns = 2", ColumnRows, 1.0)]
    [InlineData("Columns = 2", ColumnRows, 1.5)]
    public async Task Every_step_gives_what_VB6_logged(string property, string expected, double scaling)
    {
        var (root, canvas, ctx, env) = ContainerRuntimeHarness.Spawn($"""
            VERSION 5.00
            Begin VB.Form Form1
               BeginProperty Font
                  Name            =   "MS Sans Serif"
                  Size            =   8.25
                  Charset         =   0
                  Weight          =   400
                  Underline       =   0
                  Italic          =   0
                  Strikethrough   =   0
               EndProperty
               Begin VB.ListBox List1
                  {property}
                  Left            =   120
                  Top             =   120
                  Width           =   2400
                  Height          =   2205
               End
            End
            Attribute VB_Name = "Form1"
            """);
        var list = (VBListBox)ContainerRuntimeHarness.Child(canvas, "List1");
        var recorder = new Recorder { Child = root, List = list };
        var window = new Window { Content = recorder, Width = 400, Height = 300 };
        ContainerRuntimeHarness.MergeAppResources(window);
        window.SetRenderScaling(scaling);
        window.Show();

        async Task Code(string code)
        {
            await ContainerRuntimeHarness.Run(ctx, env, code);
            Dispatcher.UIThread.RunJobs();
        }
        async Task Reset(int index, int top)
        {
            list.Focus();
            await Code($"List1.ListIndex = {index}\r\nList1.TopIndex = {top}\r\n");
            recorder.Events = "";
        }
        void Wheel(double notches) => window.MouseWheel(list.TranslatePoint(new Point(20, 20), window)!.Value, new Vector(0, notches));
        void Key(Key key) => window.KeyPress(key, RawInputModifiers.None, PhysicalKey.None, null);
        void Letter(Key key, string text)
        {
            window.KeyPress(key, RawInputModifiers.None, PhysicalKey.None, text);
            window.KeyTextInput(text);
        }
        void Bar(double fromEnd, bool first = false)
        {
            var bar = list.GetVisualDescendants().OfType<ScrollBar>().Single(b => b.IsEffectivelyVisible && b.Bounds.Width > 0
                && b.Orientation == (property == "Columns = 2" ? Avalonia.Layout.Orientation.Horizontal : Avalonia.Layout.Orientation.Vertical));
            var across = bar.Orientation == Avalonia.Layout.Orientation.Horizontal;
            var length = across ? bar.Bounds.Width : bar.Bounds.Height;
            var along = first ? fromEnd : length - fromEnd;
            var at = bar.TranslatePoint(across ? new Point(along, bar.Bounds.Height / 2) : new Point(bar.Bounds.Width / 2, along), window)!.Value;
            window.MouseDown(at, MouseButton.Left);
            window.MouseUp(at, MouseButton.Left);
        }

        await Code("For i = 0 To 59\r\nList1.AddItem IIf(i = 40, \"x\", \"item \") & Format$(i, \"00\")\r\nNext\r\n");
        var logged = new List<string>();
        foreach (var line in expected.Split('\n', StringSplitOptions.TrimEntries))
        {
            var step = line.Split(" | ")[0];
            switch (step)
            {
                case "start": await Reset(0, 0); break;
                case "at the end": await Reset(59, 59); break;
                case "ListIndex 10, TopIndex 0": await Reset(10, 0); break;
                case "ListIndex = 50": await Reset(0, 0); await Code("List1.ListIndex = 50\r\n"); break;
                case "ListIndex = 5": await Code("List1.ListIndex = 5\r\n"); break;
                case "Selected(30) = True": await Reset(0, 0); await Code("List1.Selected(30) = True\r\n"); break;
                case "wheel down" or "wheel down again": Wheel(-1); break;
                case "wheel up" or "wheel up from the end": Wheel(1); break;
                case "wheel down by a third": Wheel(-40.0 / 120); break;
                case "and the other two thirds": Wheel(-80.0 / 120); break;
                case "wheel down twice": Wheel(-1); Wheel(-1); break;
                case "Down": Key(Avalonia.Input.Key.Down); break;
                case "Up": Key(Avalonia.Input.Key.Up); break;
                case "Page Down": Key(Avalonia.Input.Key.PageDown); break;
                case "Page Up": Key(Avalonia.Input.Key.PageUp); break;
                case "Home": Key(Avalonia.Input.Key.Home); break;
                case "End": Key(Avalonia.Input.Key.End); break;
                case "the letter x": await Reset(0, 0); Letter(Avalonia.Input.Key.X, "x"); break;
                case "the letter i": Letter(Avalonia.Input.Key.I, "i"); break;
                case "the last arrow": Bar(6); break;
                case "the first arrow": Bar(6, first: true); break;
                case "the track": Bar(30); break;
                default: throw new InvalidOperationException(step);
            }
            Dispatcher.UIThread.RunJobs();
            logged.Add($"{step} | {list.ListIndex} {list.TopIndex} |{recorder.Events}");
            recorder.Events = "";
        }
        string.Join("\n", logged).Should().Be(string.Join("\n", expected.Split('\n', StringSplitOptions.TrimEntries)));
    }

    // The keys typed one after another, ListIndex before them, ListIndex after them, and each Click's ListIndex.
    private const string Letters = """
        a from 0 | 1 | Click1
        aa from 0 | 3 | Click1 Click3
        aaa from 0 | 7 | Click1 Click3 Click7
        aaaa from 0 | 10 | Click1 Click3 Click7 Click10
        ap from 0 | 1 | Click1
        apr from 0 | 1 | Click1
        apt from 0 | 1 | Click1
        av from 0 | 1 | Click1
        ba from 0 | 3 | Click2 Click3
        bl from 0 | 2 | Click2
        blu from 0 | 2 | Click2
        xa from 0 | 7 | Click5 Click7
        xx from 0 | 9 | Click5 Click9
        x4 from 0 | 8 | Click5 Click8
        x41 from 0 | 8 | Click5 Click8
        z from 0 | 0 |
        za from 0 | 1 | Click1
        az from 0 | 1 | Click1
        azb from 0 | 2 | Click1 Click2
        4 from 0 | 8 | Click8
        42 from 0 | 8 | Click8
        a from 3 | 7 | Click7
        aa from 3 | 10 | Click7 Click10
        aaa from 3 | 0 | Click7 Click10 Click0
        aaaa from 3 | 1 | Click7 Click10 Click0 Click1
        ap from 3 | 7 | Click7
        apr from 3 | 7 | Click7
        apt from 3 | 7 | Click7
        av from 3 | 7 | Click7
        ba from 3 | 7 | Click4 Click7
        bl from 3 | 4 | Click4
        blu from 3 | 4 | Click4
        xa from 3 | 7 | Click5 Click7
        """;

    [AvaloniaTheory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task Each_letter_or_digit_finds_the_next_item_that_starts_with_it(int multiSelect)
    {
        var (root, canvas, ctx, env) = ContainerRuntimeHarness.Spawn($"""
            VERSION 5.00
            Begin VB.Form Form1
               Begin VB.ListBox List1
                  MultiSelect     =   {multiSelect}
                  Left            =   120
                  Top             =   120
                  Width           =   2400
                  Height          =   2205
               End
            End
            Attribute VB_Name = "Form1"
            """);
        var list = (VBListBox)ContainerRuntimeHarness.Child(canvas, "List1");
        var recorder = new Recorder { Child = root, List = list };
        var window = new Window { Content = recorder, Width = 400, Height = 300 };
        ContainerRuntimeHarness.MergeAppResources(window);
        window.Show();
        await ContainerRuntimeHarness.Run(ctx, env, string.Concat("apple,apricot,banana,avocado,blue,x40,cherry,apt,42,x41,Apex"
            .Split(',').Select(item => $"List1.AddItem \"{item}\"\r\n")));
        var logged = new List<string>();
        foreach (var line in Letters.Split('\n', StringSplitOptions.TrimEntries))
        {
            var step = line.Split(" | ")[0].Split(" from ");
            list.Focus();
            await ContainerRuntimeHarness.Run(ctx, env, $"List1.ListIndex = {step[1]}\r\n");
            Dispatcher.UIThread.RunJobs();
            recorder.Events = "";
            foreach (var typed in step[0])
                window.KeyTextInput(typed.ToString());
            Dispatcher.UIThread.RunJobs();
            logged.Add($"{step[0]} from {step[1]} | {list.ListIndex} |{recorder.Events.Replace("/0", "")}");
        }
        string.Join("\n", logged).Should().Be(string.Join("\n", Letters.Split('\n', StringSplitOptions.TrimEntries)));
    }

    // The same in a sorted list, where letters typed within two seconds of each other make one prefix.
    private const string SortedLetters = """
        a from 0 | 1 | Click1
        aa from 0 | 2 | Click1 Click2
        aaa from 0 | 3 | Click1 Click2 Click3
        aaaa from 0 | 4 | Click1 Click2 Click3 Click4
        ap from 0 | 1 | Click1 Click1
        apr from 0 | 3 | Click1 Click1 Click3
        apt from 0 | 4 | Click1 Click1 Click4
        av from 0 | 5 | Click1 Click5
        ba from 0 | 6 | Click6 Click6
        bl from 0 | 7 | Click6 Click7
        blu from 0 | 7 | Click6 Click7 Click7
        xa from 0 | 9 | Click9
        xx from 0 | 10 | Click9 Click10
        x4 from 0 | 9 | Click9 Click9
        x41 from 0 | 10 | Click9 Click9 Click10
        z from 0 | 0 |
        za from 0 | 1 | Click1
        az from 0 | 1 | Click1
        azb from 0 | 1 | Click1
        4 from 0 | 0 | Click0
        42 from 0 | 0 | Click0 Click0
        a from 3 | 1 | Click1
        aa from 3 | 2 | Click1 Click2
        aaa from 3 | 3 | Click1 Click2 Click3
        ap from 3 | 1 | Click1 Click1
        av from 3 | 5 | Click1 Click5
        bl from 3 | 7 | Click6 Click7
        a, 500 ms, v | 5 | Click1 Click5
        a, 1000 ms, v | 5 | Click1 Click5
        a, 1500 ms, v | 5 | Click1 Click5
        a, 2000 ms, v | 5 | Click1 Click5
        a, 2500 ms, v | 1 | Click1
        a, 3000 ms, v | 1 | Click1
        a, 4000 ms, v | 1 | Click1
        a, 5000 ms, v | 1 | Click1
        """;

    [AvaloniaFact]
    public async Task A_sorted_list_finds_the_first_item_with_the_letters_typed_together()
    {
        var (root, canvas, ctx, env) = ContainerRuntimeHarness.Spawn("""
            VERSION 5.00
            Begin VB.Form Form1
               Begin VB.ListBox List1
                  Sorted          =   -1  'True
                  Left            =   120
                  Top             =   120
                  Width           =   2400
                  Height          =   2205
               End
            End
            Attribute VB_Name = "Form1"
            """);
        var list = (VBListBox)ContainerRuntimeHarness.Child(canvas, "List1");
        var recorder = new Recorder { Child = root, List = list };
        var window = new Window { Content = recorder, Width = 400, Height = 300 };
        ContainerRuntimeHarness.MergeAppResources(window);
        window.Show();
        var now = 100_000L;
        list.Clock = () => now;
        await ContainerRuntimeHarness.Run(ctx, env, string.Concat("apple,apricot,banana,avocado,blue,x40,cherry,apt,42,x41,Apex"
            .Split(',').Select(item => $"List1.AddItem \"{item}\"\r\n")));
        var logged = new List<string>();
        foreach (var line in SortedLetters.Split('\n', StringSplitOptions.TrimEntries))
        {
            var step = line.Split(" | ")[0];
            var timed = step.Split(", ");
            var (typed, from, wait) = timed.Length == 3 ? ("av", "0", long.Parse(timed[1].Split(' ')[0]))
                : (step.Split(" from ")[0], step.Split(" from ")[1], 1L);
            list.Focus();
            await ContainerRuntimeHarness.Run(ctx, env, $"List1.ListIndex = {from}\r\n");
            Dispatcher.UIThread.RunJobs();
            now += 6000;
            recorder.Events = "";
            foreach (var letter in typed)
            {
                window.KeyTextInput(letter.ToString());
                now += wait;
            }
            Dispatcher.UIThread.RunJobs();
            logged.Add($"{step} | {list.ListIndex} |{recorder.Events.Replace("/0", "")}");
        }
        string.Join("\n", logged).Should().Be(string.Join("\n", SortedLetters.Split('\n', StringSplitOptions.TrimEntries)));
    }
}
