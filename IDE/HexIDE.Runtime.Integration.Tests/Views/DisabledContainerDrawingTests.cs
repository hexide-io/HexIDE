using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using AwesomeAssertions.Execution;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Integration.Tests;
using HexIDE.Integration.Tests.Views;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

public class DisabledContainerDrawingTests
{
    // Saved with its _version line, as VB6 saves one, it is kept as its file has it and made by another path than the one above.
    private const string CarriedFlatScrollBar = "MSComCtl2.FlatScrollBar, carried";

    // #7788, VB6 SP6 native and p-code (oracle PR #7812): disabling the container changes zero child pixels.
    // The input assertions record HexIDE's existing behavior through the window's pointer and key routes. The DTPicker's row says
    // little: HexIDE neither draws nor feeds one yet (#1094), so it guards only that disabling the Frame changes nothing.
    [AvaloniaTheory]
    [InlineData("VB.CommandButton")]
    [InlineData("VB.HScrollBar")]
    [InlineData("VB.VScrollBar")]
    [InlineData("MSComctlLib.Slider")]
    [InlineData("VB.TextBox")]
    [InlineData("VB.ComboBox")]
    [InlineData("VB.ListBox")]
    [InlineData("VB.DriveListBox")]
    [InlineData("VB.DirListBox")]
    [InlineData("VB.FileListBox")]
    [InlineData("VB.CheckBox")]
    [InlineData("VB.OptionButton")]
    [InlineData("VB.Label")]
    [InlineData("VB.Frame")]
    [InlineData("VB.PictureBox")]
    [InlineData("MSComctlLib.ProgressBar")]
    [InlineData("MSComctlLib.ListView")]
    [InlineData("MSComctlLib.TabStrip")]
    [InlineData("MSComctlLib.TreeView")]
    [InlineData("MSComCtl2.DTPicker")]
    [InlineData("MSComCtl2.UpDown")]
    [InlineData("MSComCtl2.FlatScrollBar")]
    [InlineData(CarriedFlatScrollBar)]
    [InlineData("VB.CommandButton", "PictureBox")]
    [InlineData("VB.TextBox", "PictureBox")]
    [InlineData("VB.ListBox", "PictureBox")]
    [InlineData("VB.CommandButton", "Frame", true)]
    public void Container_disable_blocks_input_and_keeps_child_pixels(
        string type, string container = "Frame", bool nested = false)
    {
        using var run = Start(type, container, nested);
        if (container == "PictureBox")
            run.Window.SetRenderScaling(1.5);
        var child = Named(run.Window, "Child1");
        var before = Named(run.Window, "Before1");
        var after = Named(run.Window, "After1");
        before.Focus().Should().BeTrue();
        var enabled = CaptureRepainted(run.Window, child);

        run.Call("DisableHolder");
        var disabled = CaptureRepainted(run.Window, child);
        using var assertions = new AssertionScope();
        AssertSamePixels(enabled, disabled, "disabling the container");
        child.IsEffectivelyEnabled.Should().BeFalse();
        if (type is not ("MSComctlLib.Slider" or "MSComctlLib.ListView" or "MSComctlLib.TabStrip" or "MSComctlLib.TreeView"))
            AssertEnabled(run, false);
        AssertNoInput(run, child, before, after, type);
        AssertSamePixels(disabled, Capture(run.Window, child), "blocked input", PartlyRepainted);

        run.Call("EnableHolder");
        before.Focus().Should().BeTrue();
        AssertSamePixels(enabled, Capture(run.Window, child), "re-enabling the container", PartlyRepainted);
        AssertSamePixels(enabled, CaptureRepainted(run.Window, child), "re-enabling the container and repainting it");
        if (type is not ("MSComctlLib.Slider" or "MSComctlLib.ListView" or "MSComctlLib.TabStrip" or "MSComctlLib.TreeView"))
            AssertEnabled(run, true);
    }

    [AvaloniaTheory]
    [InlineData("VB.CommandButton")]
    [InlineData("VB.HScrollBar")]
    [InlineData("VB.VScrollBar")]
    [InlineData("MSComctlLib.Slider")]
    [InlineData("VB.TextBox")]
    [InlineData("VB.ComboBox")]
    [InlineData("VB.ListBox")]
    [InlineData("VB.DriveListBox")]
    [InlineData("VB.DirListBox")]
    [InlineData("VB.FileListBox")]
    [InlineData("MSComCtl2.UpDown")]
    [InlineData("MSComCtl2.FlatScrollBar")]
    [InlineData(CarriedFlatScrollBar)]
    public void Own_disabled_drawing_follows_assignments_while_container_stays_disabled(string type)
    {
        using var run = Start(type);
        var child = Named(run.Window, "Child1");
        Named(run.Window, "Before1").Focus().Should().BeTrue();
        var enabled = CaptureRepainted(run.Window, child);
        run.Call("DisableChild");
        var ownDisabled = Capture(run.Window, child);
        ownDisabled.Zip(enabled).Count(pair => pair.First != pair.Second).Should().BeGreaterThan(5 * PartlyRepainted, "these controls have their own disabled appearance in HexIDE");
        run.Call("EnableChild");
        run.Call("DisableHolder");
        Capture(run.Window, child);

        using var assertions = new AssertionScope();
        run.Call("DisableChild");
        AssertSamePixels(ownDisabled, Capture(run.Window, child), "the child's own disabled drawing", PartlyRepainted);
        run.Call("EnableChild");
        AssertSamePixels(enabled, Capture(run.Window, child), "re-enabling only the child", PartlyRepainted);
        child.IsEffectivelyEnabled.Should().BeFalse();
        run.Errors.Should().BeEmpty();
    }

    // Disabling a one-column list narrowed its columns and left the pixel offset alone, so another item was at the top. The top
    // item isn't measured in VB6 here; that it doesn't move is what main has while only the container is disabled.
    [AvaloniaTheory]
    [InlineData(900, false)]
    [InlineData(2100, false)]
    [InlineData(900, true)]
    [InlineData(2100, true)]
    public void Disabling_a_list_with_columns_keeps_its_top_item(int width, bool containerFirst)
    {
        using var run = OptionTabStopTests.Start(FormSource("VB.ListBox")
            .Replace("Width = 2100", $"Width = {width}\n    Columns = 1").Replace("For i = 1 To 12", "For i = 1 To 116"));
        run.Window.UpdateLayout();
        run.Call("ScrollChild");
        run.Printed.Clear();
        if (containerFirst)
            run.Call("DisableHolder");
        run.Call("ReadTop");
        run.Call("DisableChild");
        run.Call("ReadTop");
        run.Call("EnableChild");
        run.Call("ReadTop");
        run.Printed.Should().HaveCount(3).And.OnlyContain(top => top == run.Printed[0]);
        run.Printed[0].Should().NotBe("0");
        run.Errors.Should().BeEmpty();
    }

    [AvaloniaFact]
    public void An_array_element_loaded_in_a_disabled_frame_draws_enabled()
    {
        using var run = Start("VB.CommandButton", array: true);
        Named(run.Window, "Before1").Focus().Should().BeTrue();
        run.Call("DisableHolder");
        run.Call("LoadChild");
        var loaded = run.Window.GetVisualDescendants().OfType<VBCommandButton>()
            .Single(button => VBProps.GetIndex(button) == 1);
        loaded.Content.Should().Be("Loaded");
        loaded.IsEffectivelyVisible.Should().BeTrue();
        // Main copies the template's Enabled read at Load. Set the element's own state under the disabled frame.
        loaded.IsEnabled.Should().BeFalse();
        run.Call("EnableChild");
        loaded.IsEnabled.Should().BeTrue();
        var disabled = Capture(run.Window, loaded);
        loaded.IsEffectivelyEnabled.Should().BeFalse();
        run.Call("EnableHolder");
        AssertSamePixels(Capture(run.Window, loaded), disabled, "loading into a disabled frame");
        run.Errors.Should().BeEmpty();
    }

    [AvaloniaFact]
    public void Designer_preview_still_draws_the_inherited_disabled_caption()
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var form = new FormDeserializer().Deserialize(project, FormSource("VB.CommandButton").ReplaceLineEndings("\r\n"),
            new UserControlKeyTests.Sink())!;
        var window = new Window { Content = VBLoader.SpawnComponentsForDesigner(form), Width = 400, Height = 300 };
        ContainerRuntimeHarness.MergeAppResources(window);
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var child = Named(window, "Child1");
            var enabled = Capture(window, child);
            Named(window, "Holder1").IsEnabled = false;
            Capture(window, child).Should().NotEqual(enabled);
        }
        finally { window.Close(); }
    }

    private static void AssertNoInput(OptionTabStopTests.Run run, Control child, Control before, Control after, string type)
    {
        var routed = 0;
        void Received(object? sender, RoutedEventArgs e) => routed++;
        child.AddHandler(InputElement.PointerPressedEvent, Received, handledEventsToo: true);
        child.AddHandler(InputElement.PointerReleasedEvent, Received, handledEventsToo: true);
        child.AddHandler(InputElement.KeyDownEvent, Received, handledEventsToo: true);
        child.AddHandler(InputElement.TextInputEvent, Received, handledEventsToo: true);
        child.AddHandler(InputElement.GotFocusEvent, Received, handledEventsToo: true);
        child.AddHandler(Button.ClickEvent, Received, handledEventsToo: true);

        var point = child.TranslatePoint(new Point(child.Bounds.Width / 2, child.Bounds.Height / 2), run.Window)!.Value;
        run.Window.MouseDown(point, MouseButton.Left);
        run.Window.MouseUp(point, MouseButton.Left);
        run.Window.MouseMove(new Point(1, 1));
        Dispatcher.UIThread.RunJobs();
        before.IsFocused.Should().BeTrue();
        run.Press(PhysicalKey.X);
        run.Window.KeyTextInput("x");
        run.Window.KeyPressQwerty(PhysicalKey.X, RawInputModifiers.Alt);
        run.Tab();
        after.IsFocused.Should().BeTrue();

        if (type is not ("VB.Label" or "VB.Frame" or "MSComctlLib.ProgressBar"))
        {
            run.Printed.Clear();
            run.Call("TrySetFocus");
            if (type == "MSComCtl2.DTPicker")
            {
                run.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>();
                run.Errors.Clear();
            }
            else
                run.Printed.Should().Equal(type is "MSComCtl2.FlatScrollBar" or CarriedFlatScrollBar ? "438" : "5");
            after.IsFocused.Should().BeTrue();
        }
        routed.Should().Be(0);
        run.Errors.Should().BeEmpty();
    }

    private static void AssertEnabled(OptionTabStopTests.Run run, bool enabled)
    {
        run.Printed.Clear();
        run.Call("ReadChildEnabled");
        run.Printed.Should().Equal(enabled.ToString());
    }

    private static Control Named(Window window, string name) =>
        window.GetVisualDescendants().OfType<Control>().Single(control => VBProps.GetName(control) == name);

    private static OptionTabStopTests.Run Start(string type, string container = "Frame", bool nested = false, bool array = false)
    {
        var run = OptionTabStopTests.Start(FormSource(type, container, nested, array));
        run.Window.UpdateLayout();
        return run;
    }

    private static string FormSource(string type, string container = "Frame", bool nested = false, bool array = false)
    {
        var properties = type switch
        {
            "VB.TextBox" or "VB.ComboBox" => "Text = \"Sample\"",
            "VB.CommandButton" or "VB.CheckBox" or "VB.OptionButton" or "VB.Label" or "VB.Frame" => "Caption = \"&X Sample\"",
            _ => "",
        };
        var carried = type == CarriedFlatScrollBar;
        if (carried)
            (type, properties) = ("MSComCtl2.FlatScrollBar", "_version = 393216");
        var child = $"""
            Begin {type} Child1
                Left = 450
                Top = 450
                Width = {(type is "VB.VScrollBar" or "MSComCtl2.UpDown" ? 300 : 2100)}
                Height = {(type is "VB.HScrollBar" or "VB.DriveListBox" or "VB.TextBox" or "VB.ComboBox" or "MSComCtl2.DTPicker" ? 420 : 990)}
                TabIndex = 2
                {properties}
                {(array ? "Index = 0" : "")}
            End
            """;
        if (nested)
            child = $"""
                Begin VB.Frame Inner1
                    Left = 150
                    Top = 300
                    Width = 3600
                    Height = 1900
                {child}
                End
                """;
        var setup = type switch
        {
            "VB.ListBox" or "VB.ComboBox" => """
                Dim i As Integer
                For i = 1 To 12
                    Child1.AddItem "Row " & CStr(i)
                Next
                Child1.ListIndex = 0
                """,
            "VB.DirListBox" or "VB.FileListBox" =>
                $"Child1.Path = \"{Path.Combine(RepoTree.Root(), "scripts").Replace("\"", "\"\"", StringComparison.Ordinal)}\"",
            _ => "",
        };
        var childName = array ? "Child1(1)" : "Child1";
        var load = array ? """
            Public Sub LoadChild()
                Load Child1(1)
                Child1(0).Visible = False
                Child1(1).Caption = "Loaded"
                Child1(1).Visible = True
            End Sub
            """ : "";
        return $"""
            VERSION 5.00
            Begin VB.Form Form1
                ClientWidth = 6000
                ClientHeight = 4500
            {UserControlKeyTests.Block("VB.CommandButton", "Before1", 0)}
            Begin VB.{container} Holder1
                Top = 600
                Width = 4200
                Height = 2500
                TabIndex = 1
            {child}
            End
            {UserControlKeyTests.Block("VB.CommandButton", "After1", 6)}
            End
            Attribute VB_Name = "Form1"
            Private Sub Form_Load()
                {setup}
            End Sub
            Public Sub DisableHolder()
                Holder1.Enabled = False
            End Sub
            Public Sub EnableHolder()
                Holder1.Enabled = True
            End Sub
            Public Sub DisableChild()
                {childName}.Enabled = False
            End Sub
            Public Sub EnableChild()
                {childName}.Enabled = True
            End Sub
            Public Sub ReadChildEnabled()
                Debug.Print {childName}.Enabled
            End Sub
            Public Sub TrySetFocus()
                On Error Resume Next
                {childName}.SetFocus
                Debug.Print CStr(Err.Number)
            End Sub
            Public Sub ScrollChild()
                {(type == "VB.ListBox" ? "Child1.TopIndex = 78" : "")}
            End Sub
            Public Sub ReadTop()
                {(type == "VB.ListBox" ? "Debug.Print CStr(Child1.TopIndex)" : "")}
            End Sub
            {load}
            """;
    }

    // Some of these controls draw themselves, and disabling a container doesn't make them draw again. Anything else may, so each
    // picture is of a repaint.
    private static int[] CaptureRepainted(Window window, Control child)
    {
        Capture(window, child);
        foreach (var part in child.GetVisualDescendants().Prepend(child))
            part.InvalidateVisual();
        return Capture(window, child);
    }

    private static int[] Capture(Window window, Control control)
    {
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        using var frame = window.CaptureRenderedFrame();
        frame.Should().NotBeNull();
        var origin = control.TranslatePoint(default, window)!.Value;
        var scale = window.RenderScaling;
        var left = (int)Math.Ceiling(origin.X * scale);
        var top = (int)Math.Ceiling(origin.Y * scale);
        var right = (int)Math.Floor((origin.X + control.Bounds.Width) * scale);
        var bottom = (int)Math.Floor((origin.Y + control.Bounds.Height) * scale);
        var rect = new PixelRect(left, top, right - left, bottom - top);
        rect.Width.Should().BePositive();
        rect.Height.Should().BePositive();
        var pixels = new int[rect.Width * rect.Height];
        var pinned = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try
        {
            frame!.CopyPixels(rect, pinned.AddrOfPinnedObject(), pixels.Length * 4, rect.Width * 4);
        }
        finally { pinned.Free(); }
        return pixels;
    }

    // How many pixels may differ between a full repaint and a picture of only what drew itself again. CI's Linux run once had one pixel of
    // a DirListBox differ here, and eleven runs of this class under WSL had none (2026-12-23). The cause isn't known, so this is a
    // mitigation. A control drawn grey differs in more than
    // five times as many, which the test of its own disabled drawing holds, and the repainted pictures have to match exactly.
    private const int PartlyRepainted = 4;

    private static void AssertSamePixels(int[] expected, int[] actual, string reason, int allowed = 0)
    {
        actual.Length.Should().Be(expected.Length);
        var differ = Enumerable.Range(0, expected.Length).Where(i => expected[i] != actual[i]).ToList();
        differ.Count.Should().BeLessThanOrEqualTo(allowed, "the child pixels should stay the same after {0}. The first that differ are {1}", reason,
            string.Join(", ", differ.Take(5).Select(i => $"{i}: {expected[i]:X8} and {actual[i]:X8}")));
    }
}
