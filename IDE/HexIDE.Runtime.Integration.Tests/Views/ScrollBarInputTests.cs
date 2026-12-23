using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

// #8082 and the HScrollBar column of the FlatScrollBar oracle, "Events, with real input".
// The vertical bar uses the same rule by decision in #8082. The thumb geometry is Avalonia's.
public class ScrollBarInputTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Component_offers_Scroll_and_keeps_Change_as_its_first_event(bool vertical)
    {
        var component = vertical ? VScrollBarComponentClass.Instance : HScrollBarComponentClass.Instance;
        component.Events.First().Name.Should().Be("Change");
        component.Events.Select(e => e.Name).Should().ContainSingle(name => name == "Scroll");
        component.Events.Single(e => e.Name == "Scroll").Arguments.Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Thumb_raises_Scroll_at_each_new_value_then_one_Change_on_release(bool vertical)
    {
        using var run = new Run(vertical);
        var start = run.ThumbPoint;
        run.Press(start);
        run.Log.Should().BeEmpty();

        var previous = run.Bar.VbValue;
        var expected = new List<string>();
        for (var i = 1; i <= 4; i++)
        {
            run.Move(start + (vertical ? new Vector(0, -10 * i) : new Vector(10 * i, 0)));
            var current = run.Bar.VbValue;
            current.Should().NotBe(previous);
            expected.Add($"Scroll {current}");
            run.Log.Should().Equal(expected);
            previous = current;
        }

        run.Release(start + (vertical ? new Vector(0, -40) : new Vector(40, 0)));
        expected.Add($"Change {previous}");
        run.Log.Should().Equal(expected);
    }

    [AvaloniaFact]
    public void Pressing_and_releasing_the_thumb_without_moving_is_silent()
    {
        using var run = new Run();
        var point = run.ThumbPoint;
        run.Press(point);
        run.Release(point);
        run.Log.Should().BeEmpty();
    }

    [AvaloniaFact]
    public void A_fractional_thumb_move_within_the_same_Integer_does_not_repeat_Scroll()
    {
        using var run = new Run();
        var start = run.ThumbPoint;
        run.Press(start);
        var expected = new List<string>();
        var sawFractionalMove = false;
        var previous = run.Bar.VbValue;
        for (var i = 1; i <= 20; i++)
        {
            var raw = run.Bar.Value;
            run.Move(start + new Vector(i, 0));
            if (run.Bar.VbValue != previous)
            {
                previous = run.Bar.VbValue;
                expected.Add($"Scroll {previous}");
            }
            else if (run.Bar.Value != raw)
                sawFractionalMove = true;
        }

        sawFractionalMove.Should().BeTrue();
        expected.Should().NotBeEmpty();
        run.Log.Should().Equal(expected);
        run.Release(start + new Vector(20, 0));
        run.Log.Should().Equal(expected.Append($"Change {previous}"));
    }

    [AvaloniaFact]
    public void Arrows_track_and_keyboard_raise_only_Change()
    {
        using var run = new Run();
        run.Click("PART_LineDownButton");
        run.Click("PART_LineUpButton");
        run.Click("PART_PageDownButton");
        run.Log.Should().Equal("Change 51", "Change 50", "Change 60");
        run.Bar.VbValue = 50;
        run.Log.Clear();
        run.Click("PART_PageUpButton");
        run.Bar.Focus().Should().BeTrue();
        run.Window.KeyPress(Key.PageDown, RawInputModifiers.None, PhysicalKey.None, null);
        run.Window.KeyRelease(Key.PageDown, RawInputModifiers.None, PhysicalKey.None, null);
        run.Pump();
        run.Log.Should().Equal("Change 40", "Change 50");
    }

    [AvaloniaTheory]
    [InlineData("capture")]
    [InlineData("disable")]
    [InlineData("hide")]
    [InlineData("remove")]
    public void An_interrupted_drag_finishes_and_the_next_arrow_only_raises_Change(string interruption)
    {
        using var run = new Run();
        var start = run.ThumbPoint;
        var moved = start + new Vector(20, 0);
        run.Press(start);
        run.Move(moved);
        var value = run.Bar.VbValue;
        value.Should().BeGreaterThan(50);

        switch (interruption)
        {
            case "capture":
                run.Pointer!.Capture(null);
                break;
            case "disable":
                run.Bar.IsEnabled = false;
                run.Bar.IsEnabled = true;
                break;
            case "hide":
                run.Bar.IsVisible = false;
                run.Bar.IsVisible = true;
                break;
            case "remove":
                var panel = (Panel)run.Bar.Parent!;
                panel.Children.Remove(run.Bar);
                panel.Children.Add(run.Bar);
                break;
        }

        run.Pump();
        run.Log.Should().Equal($"Scroll {value}", $"Change {value}");
        run.Log.Clear();
        run.Move(start + new Vector(40, 0));
        run.Release(start + new Vector(40, 0));
        run.Log.Should().BeEmpty();
        run.Click("PART_LineDownButton");
        run.Log.Should().Equal($"Change {value + 1}");
    }

    // The drag ends between two whole numbers, and Avalonia keeps the fraction.
    [AvaloniaFact]
    public void Assigning_the_value_a_drag_ended_at_raises_no_second_Change()
    {
        using var run = new Run(onChange: "Scroll1.Value = Scroll1.Value");
        var start = run.ThumbPoint;
        run.Press(start);
        run.Move(start + new Vector(10, 0));
        var value = run.Bar.VbValue;
        run.Bar.Value.Should().NotBe(value);
        run.Release(start + new Vector(10, 0));
        run.Log.Should().Equal($"Scroll {value}", $"Change {value}");
    }

    [AvaloniaFact]
    public void A_control_array_element_passes_its_Index_to_Scroll()
    {
        using var run = new Run(index: 3);
        var start = run.ThumbPoint;
        run.Press(start);
        run.Move(start + new Vector(20, 0));
        var value = run.Bar.VbValue;
        value.Should().BeGreaterThan(50);
        run.Log.Should().Equal($"Scroll 3 {value}");
        run.Release(start + new Vector(20, 0));
        run.Log.Should().Equal($"Scroll 3 {value}", $"Change 3 {value}");
    }

    private sealed class Run : IDisposable
    {
        private readonly List<Exception> faults = [];
        public readonly List<string> Log = [];
        public readonly VBFormRuntime Window;
        public readonly VBScrollBar Bar;
        public IPointer? Pointer { get; private set; }
        public Point ThumbPoint => Center(Bar.GetVisualDescendants().OfType<Thumb>().Single());

        public Run(bool vertical = false, int? index = null, string onChange = "")
        {
            var kind = vertical ? "VScrollBar" : "HScrollBar";
            var subArguments = index is null ? "" : "Index As Integer";
            var printedIndex = index is null ? "" : " & Index & \" \"";
            var receiver = index is null ? "Scroll1" : "Scroll1(Index)";
            var arrayIndex = index is null ? "" : $"Index = {index}";
            var project = new ProjectDefinition(VBProjectType.EXE, "P");
            var source = $"""
                VERSION 5.00
                Begin VB.Form Form1
                   ClientWidth = 6000
                   ClientHeight = 4000
                   Begin VB.{kind} Scroll1
                      Left = 300
                      Top = 300
                      Width = {(vertical ? 255 : 3000)}
                      Height = {(vertical ? 3000 : 255)}
                      Min = 0
                      Max = 100
                      Value = 50
                      SmallChange = 1
                      LargeChange = 10
                      {arrayIndex}
                   End
                End
                Attribute VB_Name = "Form1"
                Private Sub Scroll1_Scroll({subArguments})
                   Debug.Print "Scroll "{printedIndex} & {receiver}.Value
                End Sub
                Private Sub Scroll1_Change({subArguments})
                   Debug.Print "Change "{printedIndex} & {receiver}.Value
                   {onChange}
                End Sub
                """;
            var form = new FormDeserializer().Deserialize(project, source.ReplaceLineEndings("\r\n"),
                new UserControlKeyTests.Sink())!;
            project.AddForm(form);
            VBDebugConsole.Output += Log.Add;
            VBWindowContext.Faulted += Faulted;
            VBLoader.RunForm(form, CancellationToken.None, out var window, null);
            Window = window!;
            Bar = Window.GetVisualDescendants().OfType<VBScrollBar>().Single();
            Window.AddHandler(InputElement.PointerPressedEvent, (_, e) => Pointer = e.Pointer, RoutingStrategies.Tunnel);
            Pump();
            Log.Clear();
        }

        private Point Center(Control element) => element.TranslatePoint(new Rect(element.Bounds.Size).Center, Window)!.Value;

        public void Press(Point point) { Window.MouseDown(point, MouseButton.Left); Pump(); }
        public void Move(Point point) { Window.MouseMove(point, RawInputModifiers.LeftMouseButton); Pump(); }
        public void Release(Point point) { Window.MouseUp(point, MouseButton.Left); Pump(); }

        public void Click(string part)
        {
            var point = Center(Bar.GetVisualDescendants().OfType<Button>().Single(button => button.Name == part));
            Press(point);
            Release(point);
        }

        public void Pump()
        {
            Window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            faults.Should().BeEmpty();
        }

        private void Faulted(VBWindowContext _, Exception error) => faults.Add(error);

        public void Dispose()
        {
            Window.Close();
            VBWindowContext.Faulted -= Faulted;
            VBDebugConsole.Output -= Log.Add;
        }
    }
}
