using System;
using System.Linq;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.VisualDesigner;
using HexIDE.VisualDesigner.Views;

namespace HexIDE.Integration.Tests.Views;

public class DesignerKeyboardNavigationTests
{
    private const string Frm = """
        VERSION 5.00
        Begin VB.Form Form1
           Caption         =   "Form1"
           ClientHeight    =   7200
           ClientLeft      =   60
           ClientTop       =   450
           ClientWidth     =   9600
           Begin VB.CommandButton Command1
              TabIndex = 2
           End
           Begin VB.TextBox Text1
              TabIndex = 0
           End
           Begin VB.CheckBox Check1
              TabIndex = 1
           End
        End
        Attribute VB_Name = "Form1"
        """;

    // vb6.exe SP6's second form: https://github.com/hexide-io/HexIDE/issues/4211
    private const string MixedFrm = """
        VERSION 5.00
        Begin VB.Form Form1
           ClientHeight = 7200
           ClientWidth = 9600
           Begin VB.CommandButton Command1
              TabIndex = 0
           End
           Begin VB.TextBox Text1
              TabIndex = 2
              TabStop = 0
           End
           Begin VB.Frame Frame1
              TabIndex = 3
              Begin VB.TextBox Text2
                 TabIndex = 1
              End
              Begin VB.CommandButton Command2
                 TabIndex = 5
              End
           End
           Begin VB.CommandButton Command3
              TabIndex = 4
           End
           Begin VB.Label Label1
              TabIndex = 6
           End
           Begin VB.CheckBox Check1
              TabIndex = 7
              Visible = 0
           End
           Begin VB.OptionButton Option1
              TabIndex = 8
              Enabled = 0
           End
        End
        Attribute VB_Name = "Form1"
        """;

    private static string NudgeFrm(bool offGrid) => $$"""
        VERSION 5.00
        Begin VB.Form Form1
           ClientWidth = 4800
           ClientHeight = 3600
           Begin VB.CommandButton Command1
              Left = {{(offGrid ? 255 : 240)}}
              Top = {{(offGrid ? 255 : 240)}}
              Width = {{(offGrid ? 1230 : 1215)}}
              Height = {{(offGrid ? 510 : 495)}}
           End
           Begin VB.CommandButton Command2
              Left = 1680
              Top = 240
              Width = 1215
              Height = 495
           End
           Begin VB.CommandButton Command3
              Left = 0
              Top = 1200
              Width = 1215
              Height = 495
           End
           Begin VB.Label Label1
              Left = 240
              Top = 1920
              Width = 30
              Height = 30
           End
           Begin VB.Frame Frame1
              Left = 1200
              Top = 1200
              Width = 1320
              Height = 1200
              Begin VB.CheckBox Check1
                 Left = 240
                 Top = 480
                 Width = 735
                 Height = 270
              End
           End
           Begin VB.PictureBox Picture1
              Left = 3000
              Top = 1200
              Width = 1200
              Height = 840
              Begin VB.CommandButton PictureButton
                 Left = 120
                 Top = 120
                 Width = 600
                 Height = 315
              End
           End
           Begin TabDlg.SSTab SSTab1
              Left = 3000
              Top = 2160
              Width = 1500
              Height = 1200
              _ExtentX = 2646
              _ExtentY = 2117
              Tab = 0
              Tab(0).Control(0) = "TabButton"
              Tab(0).ControlCount = 1
              Begin VB.CommandButton TabButton
                 Left = 120
                 Top = 600
                 Width = 600
                 Height = 315
              End
           End
           Begin VB.Line Line1
              X1 = 300
              X2 = 1500
              Y1 = 3450
              Y2 = 3450
           End
        End
        Attribute VB_Name = "Form1"
        """;

    private static string FractionalNudgeFrm(int left = 4100, int width = 1210) => $$"""
        VERSION 5.00
        Begin VB.Form Form1
           ClientWidth = 9600
           ClientHeight = 7200
           Begin VB.CommandButton Command1
              Left = {{left}}
              Top = 4100
              Width = {{width}}
              Height = 515
           End
           Begin VB.Frame Frame1
              Left = 1510
              Top = 1200
              Width = 5205
              Height = 1200
              Begin VB.CommandButton Command2
                 Left = 4100
                 Top = 350
                 Width = 600
                 Height = 300
              End
           End
        End
        Attribute VB_Name = "Form1"
        """;

    private sealed class NullSink : IDeserializeErrorSink { public void LogError(string _) { } }

    private static (FormEditViewModel vm, FormEditView view, Window window) Designed(
        string frm = Frm, bool alignToGrid = false, int gridWidth = 8, int gridHeight = 8,
        ToolBoxToolViewModel? toolbox = null)
    {
        var form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), frm, new NullSink())!;
        var settings = Substitute.For<ISettingsService>();
        settings.AlignToGrid.Returns(alignToGrid);
        settings.GridWidth.Returns(gridWidth);
        settings.GridHeight.Returns(gridHeight);
        var vm = new FormEditViewModel(toolbox!, Substitute.For<IEventBus>(), Substitute.For<HexIDE.Projects.IProjectService>(),
            null!, null!, settings, Substitute.For<ILocalizationService>()).Initialize(form);
        var view = new FormEditView { DataContext = vm };
        var window = new Window { Width = 1000, Height = 800, Content = view };
        var app = new App();
        app.LoadMarkup();
        var resources = app.Resources;
        app.Resources = new ResourceDictionary();
        window.Resources.MergedDictionaries.Add(resources);
        window.Show();
        var caption = view.GetVisualDescendants().OfType<HexIDE.Controls.MDICaptionButtons>().Single();
        window.TryFindResource(typeof(HexIDE.Controls.MDICaptionButtons), out var captionTheme).Should().BeTrue();
        caption.Theme = (Avalonia.Styling.ControlTheme)captionTheme!;
        caption.Theme.Should().NotBeNull();
        caption.ApplyStyling();
        caption.ApplyTemplate();
        caption.Template.Should().NotBeNull();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        return (vm, view, window);
    }

    // vb6.exe SP6 measurements: https://github.com/hexide-io/HexIDE/issues/3399
    [AvaloniaTheory]
    [InlineData(null, Key.Tab, KeyModifiers.None, "Text1")]
    [InlineData("Text1", Key.Tab, KeyModifiers.None, "Check1")]
    [InlineData("Check1", Key.Tab, KeyModifiers.None, "Command1")]
    [InlineData("Command1", Key.Tab, KeyModifiers.None, "Text1")]
    [InlineData("Text1", Key.Tab, KeyModifiers.Shift, "Command1")]
    [InlineData("Command1", Key.Tab, KeyModifiers.Shift, "Check1")]
    [InlineData("Check1", Key.Tab, KeyModifiers.Shift, "Text1")]
    [InlineData("Text1", Key.Escape, KeyModifiers.None, null)]
    [InlineData(null, Key.Tab, KeyModifiers.Shift, "Command1")]
    public void Designer_keys_follow_the_measured_selection_table(string? from, Key key, KeyModifiers modifiers, string? expected)
    {
        var (vm, view, window) = Designed();
        try
        {
            vm.SelectedComponent = from is null ? vm.Form : vm.Components.Single(c => c.Name == from);
            var form = view.FindControl<Control>("FormContainer")!;
            if (from is null)
                form.Focus();
            else
                view.FindControl<HexIDE.Controls.ControlsContainer>("ControlsContainer")!
                    .ContainerFromIndex(vm.Components.IndexOf(vm.SelectedComponent!))!.Focus();
            var physicalKey = key == Key.Tab ? PhysicalKey.Tab : PhysicalKey.Escape;
            var rawModifiers = modifiers == KeyModifiers.Shift ? RawInputModifiers.Shift : RawInputModifiers.None;
            window.KeyPressQwerty(physicalKey, rawModifiers);
            window.KeyReleaseQwerty(physicalKey, rawModifiers);
            Dispatcher.UIThread.RunJobs();
            vm.SelectedComponent.Should().Be(expected is null ? vm.Form : vm.Components.Single(c => c.Name == expected));
            window.FocusManager!.GetFocusedElement().Should().BeSameAs(form);
            vm.IsModified.Should().BeFalse();
        }
        finally { window.Close(); }
    }

    // Each restriction also stands alone, so a combined fixture cannot hide one left behind.
    [AvaloniaTheory]
    [InlineData("TabStop")]
    [InlineData("Visible")]
    [InlineData("Enabled")]
    public void Tab_ignores_runtime_properties(string property)
    {
        var (vm, view, window) = Designed(Frm.Replace("TabIndex = 1", $"TabIndex = 1\n      {property} = 0"));
        try
        {
            vm.SelectedComponent = vm.Components.Single(c => c.Name == "Text1");
            view.FindControl<Control>("FormContainer")!.Focus();
            window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            vm.SelectedComponent!.Name.Should().Be("Check1");
            vm.IsModified.Should().BeFalse();
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Tab_visits_every_control_in_global_index_order(bool backwards)
    {
        var (vm, view, window) = Designed(MixedFrm);
        try
        {
            vm.Components.Single(c => c.Name == "Text2").Instance.Container.Should()
                .BeSameAs(vm.Components.Single(c => c.Name == "Frame1").Instance);
            vm.Components.Single(c => c.Name == "Text1").Instance.GetPropertyOrDefault(VBProperties.TabStopProperty).Should().BeFalse();
            vm.Components.Single(c => c.Name == "Check1").IsRuntimeVisible.Should().BeFalse();
            vm.Components.Single(c => c.Name == "Option1").Instance.GetPropertyOrDefault(VBProperties.EnabledProperty).Should().BeFalse();
            var names = new[] { "Command1", "Text2", "Text1", "Frame1", "Command3", "Command2", "Label1", "Check1", "Option1" };
            if (backwards)
                names = names.Reverse().ToArray();
            vm.SelectedComponent = vm.Form;
            var form = view.FindControl<Control>("FormContainer")!;
            form.Focus();
            foreach (var name in names.Append(names[0]))
            {
                var modifiers = backwards ? RawInputModifiers.Shift : RawInputModifiers.None;
                window.KeyPressQwerty(PhysicalKey.Tab, modifiers);
                window.KeyReleaseQwerty(PhysicalKey.Tab, modifiers);
                Dispatcher.UIThread.RunJobs();
                vm.SelectedComponent.Should().BeSameAs(vm.Components.Single(c => c.Name == name));
                vm.SelectedComponents.Should().ContainSingle().Which.Should().BeSameAs(vm.SelectedComponent);
                window.FocusManager!.GetFocusedElement().Should().BeSameAs(form);
            }
            vm.IsModified.Should().BeFalse();
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData("Command3", "Command1")]
    [InlineData("Text1", "Check1")]
    public void Tab_replaces_multiple_selection_with_the_primarys_successor(string primary, string expected)
    {
        // The first measured form has Command3 at 8, Text1 at 1 and Check1 at 2.
        int[] firstFormIndexes = [0, 5, 1, 4, 8, 6, 7, 2, 3];
        var frm = System.Text.RegularExpressions.Regex.Replace(MixedFrm, @"TabIndex = (\d)",
            m => $"TabIndex = {firstFormIndexes[int.Parse(m.Groups[1].Value)]}");
        var (vm, view, window) = Designed(frm);
        try
        {
            var controls = view.FindControl<HexIDE.Controls.ControlsContainer>("ControlsContainer")!;
            var first = primary == "Command3" ? "Command1" : "Command3";
            controls.Selection.Select(vm.Components.IndexOf(vm.Components.Single(c => c.Name == first)));
            controls.Selection.Select(vm.Components.IndexOf(vm.Components.Single(c => c.Name == primary)));
            vm.SelectedComponents.Should().HaveCount(2);
            vm.SelectedComponent!.Name.Should().Be(primary);
            view.FindControl<Control>("FormContainer")!.Focus();
            window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            vm.SelectedComponent!.Name.Should().Be(expected);
            vm.SelectedComponents.Should().ContainSingle().Which.Name.Should().Be(expected);
            vm.IsModified.Should().BeFalse();
        }
        finally { window.Close(); }
    }

    // Escape selects the form regardless of TabStop.
    [AvaloniaFact]
    public void Escape_selects_the_form_with_TabStop_false()
    {
        var (vm, view, window) = Designed(Frm.Replace("TabIndex = 1", "TabIndex = 1\n      TabStop = 0   'False"));
        try
        {
            vm.Components.Single(c => c.Name == "Check1").Instance.GetPropertyOrDefault(VBProperties.TabStopProperty)
                .Should().BeFalse("the fixture must have TabStop False");
            vm.SelectedComponent = vm.Components.Single(c => c.Name == "Text1");
            view.FindControl<HexIDE.Controls.ControlsContainer>("ControlsContainer")!
                .ContainerFromIndex(vm.Components.IndexOf(vm.SelectedComponent!))!.Focus();
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            vm.SelectedComponent.Should().Be(vm.Form);
        }
        finally { window.Close(); }
    }

    // A control drawn in the designer has no container, where one loaded from a file has the form. Both are top-level.
    [AvaloniaFact]
    public void Tab_reaches_a_control_drawn_in_the_designer()
    {
        var (vm, view, window) = Designed();
        try
        {
            vm.Components.Single(c => c.Name == "Text1").Instance.SetContainer(null);
            vm.SelectedComponent = vm.Form;
            view.FindControl<Control>("FormContainer")!.Focus();
            window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            vm.SelectedComponent.Should().Be(vm.Components.Single(c => c.Name == "Text1"));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Designer_caption_buttons_are_not_tab_stops()
    {
        var (_, view, window) = Designed();
        try
        {
            var buttons = view.GetVisualDescendants().OfType<HexIDE.Controls.MDICaptionButtons>().Single().GetVisualDescendants()
                .OfType<Button>().ToArray();
            buttons.Should().HaveCount(3);
            buttons.Should().OnlyContain(b => !b.Focusable);
        }
        finally { window.Close(); }
    }

    // VB6 SP6 measurements for #6, with Align Controls to Grid off and on, the PictureBox and SSTab rows included,
    // are in oracle PR #6058.
    [AvaloniaTheory]
    [InlineData(false, 8, 8, false, "Command1", "Ctrl+Right Ctrl+Right Ctrl+Down Ctrl+Left", 17, 17, 81, 33)]
    [InlineData(false, 8, 8, false, "Command1", "Shift+Right Shift+Down", 16, 16, 82, 34)]
    [InlineData(false, 8, 8, false, "Check1", "Ctrl+Right Ctrl+Down", 17, 33, 49, 18)]
    [InlineData(false, 8, 8, false, "PictureButton", "Ctrl+Right Shift+Right", 9, 8, 41, 21)]
    [InlineData(false, 8, 8, false, "Command3", "Ctrl+Left Ctrl+Left", -2, 80, 81, 33)]
    [InlineData(false, 8, 8, false, "Label1", "Shift+Left Shift+Left Shift+Left Shift+Up Shift+Up Shift+Up", 16, 128, 1, 1)]
    [InlineData(true, 8, 8, false, "Command1", "Ctrl+Right Shift+Right", 24, 16, 89, 33)]
    [InlineData(true, 8, 8, true, "Command1", "Ctrl+Right Ctrl+Down", 25, 25, 82, 34)]
    [InlineData(true, 8, 8, true, "Command1", "Ctrl+Left Ctrl+Up", 9, 9, 82, 34)]
    [InlineData(true, 8, 8, true, "Command1", "Shift+Right Shift+Down", 17, 17, 90, 42)]
    [InlineData(true, 8, 8, true, "Command1", "Shift+Left Shift+Up", 17, 17, 74, 26)]
    [InlineData(true, 8, 8, false, "Check1", "Ctrl+Right Ctrl+Down", 24, 40, 49, 18)]
    [InlineData(true, 8, 8, false, "PictureButton", "Ctrl+Right Ctrl+Down", 16, 16, 40, 21)]
    [InlineData(true, 8, 8, false, "TabButton", "Ctrl+Right Ctrl+Down", 16, 48, 40, 21)]
    [InlineData(true, 8, 8, false, "Label1", "Shift+Left Shift+Up Shift+Right", 16, 128, 10, 2)]
    [InlineData(true, 8, 8, false, "Command3", "Ctrl+Left", -8, 80, 81, 33)]
    [InlineData(true, 4, 4, false, "Command1", "Ctrl+Right Ctrl+Down Shift+Right", 20, 20, 85, 33)]
    [InlineData(true, 4, 8, false, "Command1", "Ctrl+Right Ctrl+Down", 20, 24, 81, 33)]
    public void Arrow_shortcuts_follow_the_measured_geometry_table(bool grid, int gridWidth, int gridHeight,
        bool offGrid, string name, string keys, int left, int top, int width, int height)
    {
        var (vm, view, window) = Designed(NudgeFrm(offGrid), grid, gridWidth, gridHeight);
        try
        {
            var control = vm.Components.Single(c => c.Name == name);
            SelectForKeys(vm, view, control);

            PressArrows(window, keys);

            (control.RelativeLeft, control.RelativeTop, control.Width, control.Height)
                .Should().Be(((double)left, (double)top, (double)width, (double)height));
            vm.SelectedComponents.Should().ContainSingle().Which.Should().BeSameAs(control);
            vm.CanUndo.Should().BeTrue();
        }
        finally { window.Close(); }
    }

    // VB6 SP6's fractional Left and Width rows for #6080 are in https://github.com/hexide-io/HexIDE/pull/6079.
    [AvaloniaTheory]
    [InlineData(4090, "Ctrl+Right", false, 4110, 4100, 1210, 515)]
    [InlineData(4100, "Ctrl+Right", false, 4110, 4100, 1210, 515)]
    [InlineData(4090, "Ctrl+Left", false, 4080, 4100, 1210, 515)]
    [InlineData(4100, "Shift+Right", false, 4100, 4100, 1230, 515)]
    [InlineData(4100, "Ctrl+Right", true, 4215, 4100, 1210, 515)]
    [InlineData(3400, "Ctrl+Right", false, 3420, 4100, 1210, 515)]
    // Reasoned for #6080: Top and Height use the same rule as Left and Width.
    [InlineData(4100, "Ctrl+Down", false, 4100, 4110, 1210, 515)]
    [InlineData(4100, "Shift+Down", false, 4100, 4100, 1210, 525)]
    public void Arrow_shortcut_steps_from_the_nearest_pixel(int left, string key, bool grid,
        int expectedLeft, int expectedTop, int expectedWidth, int expectedHeight)
    {
        var (vm, view, window) = Designed(FractionalNudgeFrm(left), grid);
        try
        {
            var control = vm.Components.Single(c => c.Name == "Command1");
            SelectForKeys(vm, view, control);

            PressArrows(window, key);

            var expected = ((double)expectedLeft, (double)expectedTop, (double)expectedWidth, (double)expectedHeight);
            GeometryInTwips(control).Should().Be(expected);
            vm.UndoStack.Undo();
            GeometryInTwips(control).Should().Be(((double)left, 4100.0, 1210.0, 515.0));
            vm.CanUndo.Should().BeFalse();
            vm.UndoStack.Redo();
            GeometryInTwips(control).Should().Be(expected);
        }
        finally { window.Close(); }
    }

    // Reasoned for #6080: round the child's position in the Frame, whose own origin is fractional.
    [AvaloniaFact]
    public void Arrow_move_rounds_the_childs_position_in_its_container()
    {
        var (vm, view, window) = Designed(FractionalNudgeFrm());
        try
        {
            var child = vm.Components.Single(c => c.Name == "Command2");
            SelectForKeys(vm, view, child);
            Twips(child.Left).Should().Be(5610); // The two fractions add up to a whole canvas pixel.

            PressArrows(window, "Ctrl+Right");

            GeometryInTwips(child).Should().Be((4110.0, 350.0, 600.0, 300.0));
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(20, 20)]
    [InlineData(29, 15)]
    public void Arrow_shrink_checks_the_rounded_size(int width, int expectedWidth)
    {
        var (vm, view, window) = Designed(FractionalNudgeFrm(width: width));
        try
        {
            var control = vm.Components.Single(c => c.Name == "Command1");
            SelectForKeys(vm, view, control);

            PressArrows(window, "Shift+Left");

            GeometryInTwips(control).Should().Be((4100.0, 4100.0, (double)expectedWidth, 515.0));
            vm.CanUndo.Should().Be(expectedWidth != width);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false, "Ctrl+Right Shift+Right", 17, 113, 82, 82)]
    [InlineData(true, "Ctrl+Right", 25, 120, 82, 81)]
    public void Arrow_shortcuts_edit_both_selected_controls(bool grid, string keys,
        int left1, int left2, int width1, int width2)
    {
        var (vm, view, window) = Designed(NudgeFrm(offGrid: grid), grid);
        try
        {
            var first = vm.Components.Single(c => c.Name == "Command1");
            var second = vm.Components.Single(c => c.Name == "Command2");
            SelectForKeys(vm, view, first, second);
            vm.SelectedComponents.Should().BeEquivalentTo(new[] { first, second });

            PressArrows(window, keys);

            (first.RelativeLeft, second.RelativeLeft, first.Width, second.Width)
                .Should().Be(((double)left1, (double)left2, (double)width1, (double)width2));
            (first.RelativeTop, second.RelativeTop, first.Height, second.Height)
                .Should().Be((grid ? 17.0 : 16.0, 16.0, grid ? 34.0 : 33.0, 33.0));
            vm.SelectedComponents.Should().BeEquivalentTo(new[] { first, second });
            vm.UndoStack.Undo();
            if (grid)
                (first.RelativeLeft, second.RelativeLeft).Should().Be((17.0, 112.0));
            else
                (first.Width, second.Width).Should().Be((81.0, 81.0));
            vm.UndoStack.Redo();
            (first.RelativeLeft, second.RelativeLeft, first.Width, second.Width)
                .Should().Be(((double)left1, (double)left2, (double)width1, (double)width2));
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false, 315, 1515, 3465)]
    [InlineData(true, 420, 1620, 3570)]
    public void Arrow_move_translates_both_line_endpoints(bool grid, int x1, int x2, int y)
    {
        var (vm, view, window) = Designed(NudgeFrm(offGrid: false), grid);
        try
        {
            var line = vm.Components.Single(c => c.Name == "Line1");
            SelectForKeys(vm, view, line);

            PressArrows(window, "Ctrl+Right Ctrl+Down");

            Endpoints(line).Should().Be(((double)x1, (double)x2, (double)y, (double)y));
            vm.UndoStack.Undo();
            Endpoints(line).Should().Be(((double)x1, (double)x2, 3450.0, 3450.0));
            vm.UndoStack.Redo();
            Endpoints(line).Should().Be(((double)x1, (double)x2, (double)y, (double)y));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Arrow_resize_leaves_line_endpoints_unchanged()
    {
        var (vm, view, window) = Designed(NudgeFrm(offGrid: false));
        try
        {
            var line = vm.Components.Single(c => c.Name == "Line1");
            SelectForKeys(vm, view, line);
            PressArrows(window, "Shift+Right Shift+Down");
            Endpoints(line).Should().Be((300.0, 1500.0, 3450.0, 3450.0));
            vm.CanUndo.Should().BeFalse();
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Arrow_shortcuts_leave_the_selected_form_unchanged()
    {
        var (vm, view, window) = Designed(NudgeFrm(offGrid: false));
        try
        {
            vm.SelectedComponent = vm.Form;
            view.FindControl<Control>("FormContainer")!.Focus().Should().BeTrue();
            var before = (vm.Form.Left, vm.Form.Top, vm.Form.Width, vm.Form.Height);

            PressArrows(window, "Ctrl+Right Shift+Right Shift+Down");

            (vm.Form.Left, vm.Form.Top, vm.Form.Width, vm.Form.Height).Should().Be(before);
            vm.SelectedComponent.Should().BeSameAs(vm.Form);
            vm.CanUndo.Should().BeFalse();
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Each_arrow_move_has_its_own_undo_step()
    {
        var (vm, view, window) = Designed(NudgeFrm(offGrid: false));
        try
        {
            var control = vm.Components.Single(c => c.Name == "Command1");
            SelectForKeys(vm, view, control);
            PressArrows(window, "Ctrl+Right Ctrl+Right Ctrl+Right");
            control.RelativeLeft.Should().Be(19);

            vm.UndoStack.Undo();
            control.RelativeLeft.Should().Be(18);
            vm.CanUndo.Should().BeTrue();
            vm.UndoStack.Redo();
            control.RelativeLeft.Should().Be(19);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void A_refused_arrow_shrink_is_handled_without_changing_the_undo_stack()
    {
        var (vm, view, window) = Designed(NudgeFrm(offGrid: false));
        try
        {
            var label = vm.Components.Single(c => c.Name == "Label1");
            SelectForKeys(vm, view, label);
            PressArrows(window, "Shift+Left");
            label.Width.Should().Be(1);

            var handled = false;
            window.AddHandler(InputElement.KeyDownEvent, (_, e) => handled = e.Handled,
                RoutingStrategies.Bubble, handledEventsToo: true);
            PressArrows(window, "Shift+Left");

            handled.Should().BeTrue();
            label.Width.Should().Be(1);
            vm.SelectedComponents.Should().ContainSingle().Which.Should().BeSameAs(label);
            vm.UndoStack.Undo();
            label.Width.Should().Be(2);
            vm.CanUndo.Should().BeFalse();
            vm.UndoStack.Redo();
            label.Width.Should().Be(1);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData("Ctrl+Right", 81, 88, 49)]
    [InlineData("Shift+Right", 80, 89, 50)]
    public void Arrow_shortcuts_undo_a_selected_container_and_child_together(string key,
        int frameLeft, int frameWidth, int childWidth)
    {
        var (vm, view, window) = Designed(NudgeFrm(offGrid: false));
        try
        {
            var frame = vm.Components.Single(c => c.Name == "Frame1");
            var child = vm.Components.Single(c => c.Name == "Check1");
            SelectForKeys(vm, view, frame, child);
            child.Instance.Container.Should().BeSameAs(frame.Instance);
            var before = (frame.Left, child.Left, frame.Width, child.Width);

            PressArrows(window, key);

            // The child moves with the frame but keeps its own relative position.
            (frame.Left, child.RelativeLeft, frame.Width, child.Width)
                .Should().Be(((double)frameLeft, 16.0, (double)frameWidth, (double)childWidth));
            child.Left.Should().Be(key == "Ctrl+Right" ? before.Item2 + 1 : before.Item2);
            vm.UndoStack.Undo();
            (frame.Left, child.Left, frame.Width, child.Width).Should().Be(before);
            vm.CanUndo.Should().BeFalse();
            vm.UndoStack.Redo();
            (frame.Left, child.RelativeLeft, frame.Width, child.Width)
                .Should().Be(((double)frameLeft, 16.0, (double)frameWidth, (double)childWidth));
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(true, "Ctrl+Right Shift+Right")]
    [InlineData(false, "Right")]
    public void Locked_controls_and_plain_arrows_leave_geometry_unchanged(bool locked, string keys)
    {
        var (vm, view, window) = Designed(NudgeFrm(offGrid: false), alignToGrid: true);
        try
        {
            vm.FormDefinition!.LockControls = locked;
            var control = vm.Components.Single(c => c.Name == "Command1");
            SelectForKeys(vm, view, control);

            PressArrows(window, keys);

            (control.RelativeLeft, control.RelativeTop, control.Width, control.Height)
                .Should().Be((16.0, 16.0, 81.0, 33.0));
            vm.CanUndo.Should().BeFalse();
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void An_arrow_shrink_that_only_some_selected_controls_can_fit_changes_none()
    {
        var (vm, view, window) = Designed(NudgeFrm(offGrid: false), alignToGrid: true);
        try
        {
            var command = vm.Components.Single(c => c.Name == "Command1");
            var label = vm.Components.Single(c => c.Name == "Label1");
            SelectForKeys(vm, view, command, label);

            PressArrows(window, "Shift+Left");

            (command.Width, label.Width).Should().Be((81.0, 2.0));
            vm.CanUndo.Should().BeFalse();
        }
        finally { window.Close(); }
    }

    // VB6 SP6, 96 dpi, Align Controls to Grid off. All 26 rows are in https://github.com/hexide-io/HexIDE/pull/6079.
    [AvaloniaTheory]
    [InlineData("a1", "Right", "A2")]
    [InlineData("a2", "Right", "B1")]
    [InlineData("a3", "Right", "C1")]
    [InlineData("a4", "Right", "D2")]
    [InlineData("a5", "Right", "F1")]
    [InlineData("b5", "Right", "H1")]
    [InlineData("b6a", "Right", "J1")]
    [InlineData("b6b", "Right", "J1")]
    [InlineData("m1", "Right", "K2")]
    [InlineData("m2", "Right", "K3")]
    [InlineData("a6", "Right", "G2")]
    [InlineData("b1", "Right", "G2")]
    [InlineData("b2", "Right", "G2")]
    [InlineData("c1", "Right", "T0")]
    [InlineData("a9", "Right", "Label1")]
    [InlineData("a10", "Right", "Line1")]
    [InlineData("t1", "Right", "U")]
    [InlineData("t2", "Right", "D")]
    [InlineData("a1", "Left", "S")]
    [InlineData("a1", "Up", "A3")]
    [InlineData("a1", "Down", "A2")]
    [InlineData("a1", "Right", "Form1", "Form1")]
    [InlineData("a7", "Right", "S")]
    [InlineData("b3", "Right", "I2")]
    [InlineData("a11", "Right", "Q", "S T")]
    [InlineData("b4", "Right", "P", "T S")]
    public void Plain_arrows_follow_the_measured_selection_table(string row, string key, string expected, string from = "S")
    {
        AssertPlainArrow(ArrowFrm(row), key, expected, from);
    }

    [AvaloniaFact]
    public void A_plain_arrow_keeps_the_selection_during_an_active_drag()
    {
        var toolbox = new ToolBoxToolViewModel(Substitute.For<IDocumentDockService>(),
            InBoxRegistry.Create(), Substitute.For<ILocalizationService>());
        var (vm, view, window) = Designed(ArrowFrm("a1"), toolbox: toolbox);
        try
        {
            var start = vm.Components.Single(c => c.Name == "S");
            SelectForKeys(vm, view, start);
            var controls = view.FindControl<HexIDE.Controls.ControlsContainer>("ControlsContainer")!;
            var item = controls.ContainerFromIndex(vm.Components.IndexOf(start))!;
            var point = item.TranslatePoint(new Point(item.Bounds.Width / 2, item.Bounds.Height / 2), window)!.Value;
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            window.MouseDown(point, MouseButton.Left);
            vm.IsDragging.Should().BeTrue();
            var end = point + new Vector(3, 0);
            window.MouseMove(end, RawInputModifiers.LeftMouseButton);
            var before = (start.Left, start.Top);
            var handled = false;
            window.AddHandler(InputElement.KeyDownEvent, (_, e) => handled = e.Handled,
                RoutingStrategies.Bubble, handledEventsToo: true);

            PressArrows(window, "Right");
            window.MouseUp(end, MouseButton.Left);

            vm.SelectedComponents.Should().ContainSingle().Which.Should().BeSameAs(start);
            (start.Left, start.Top).Should().Be(before);
            vm.IsDragging.Should().BeFalse();
            handled.Should().BeTrue();
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_plain_arrow_cannot_reach_a_control_on_another_designer_page(bool nested)
    {
        var start = ArrowControl("S", 2100, 2250);
        var shown = nested ? "Visible" : "S";
        var hidden = nested ? "Frame1" : "Hidden";
        var controls = nested ? $$"""
            {{ArrowControl(shown, 2100, 2250)}}
            Begin VB.Frame Frame1
               Left = -75000
               Width = 6000
               Height = 4500
               {{start}}
               {{ArrowControl("Hidden", 1200, 2250)}}
            End
            """ : $$"""
            {{start}}
            {{ArrowControl(hidden, -72900, 2250)}}
            """;
        var frm = ArrowForm($$"""
            Begin TabDlg.SSTab SSTab1
               Width = 6000
               Height = 4500
               _ExtentX = 10583
               _ExtentY = 7938
               Tab = 0
               Tab(0).Control(0) = "{{shown}}"
               Tab(0).ControlCount = 1
               Tab(1).Control(0) = "{{hidden}}"
               Tab(1).ControlCount = 1
               {{controls}}
            End
            """);
        AssertPlainArrow(frm, "Left", "S", "S");
    }

    // #6402's review: a page list names an array element with its index, so the hidden-page check must too.
    [AvaloniaFact]
    public void A_plain_arrow_cannot_reach_an_array_element_on_another_designer_page()
    {
        var frm = ArrowForm("""
            Begin TabDlg.SSTab SSTab1
               Width = 6000
               Height = 4500
               _ExtentX = 10583
               _ExtentY = 7938
               Tab = 0
               Tab(0).Control(0) = "Cmd(0)"
               Tab(0).ControlCount = 1
               Tab(1).Control(0) = "Cmd(1)"
               Tab(1).ControlCount = 1
               Begin VB.CommandButton Cmd
                  Height = 300
                  Index = 0
                  Left = 2100
                  TabIndex = 0
                  Top = 2250
                  Width = 600
               End
               Begin VB.CommandButton Cmd
                  Height = 300
                  Index = 1
                  Left = -72900
                  TabIndex = 1
                  Top = 2250
                  Width = 600
               End
            End
            """);
        var (vm, view, window) = Designed(frm);
        try
        {
            var start = vm.Components.Single(c => c.Name == "Cmd" && PropertyText.ArrayIndexOf(c.Instance) == 0);
            SelectForKeys(vm, view, start);
            PressArrows(window, "Left");

            vm.SelectedComponents.Should().ContainSingle().Which.Should().BeSameAs(start);
        }
        finally { window.Close(); }
    }

    private static void AssertPlainArrow(string frm, string key, string expected, string from)
    {
        var (vm, view, window) = Designed(frm);
        try
        {
            if (from == "Form1")
            {
                vm.SelectedComponent = vm.Form;
                view.FindControl<Control>("FormContainer")!.Focus().Should().BeTrue();
            }
            else
            {
                var selection = from.Split(' ').Select(name => vm.Components.Single(c => c.Name == name)).ToArray();
                SelectForKeys(vm, view, selection);
                vm.SelectedComponents.Should().BeEquivalentTo(selection);
                vm.SelectedComponent.Should().BeSameAs(selection[^1]);
            }

            var before = vm.AllComponents.Select(Geometry).ToArray();
            var handled = false;
            window.AddHandler(InputElement.KeyDownEvent, (_, e) => handled = e.Handled,
                RoutingStrategies.Bubble, handledEventsToo: true);

            PressArrows(window, key);

            vm.AllComponents.Select(Geometry).Should().Equal(before);
            vm.CanUndo.Should().BeFalse();
            vm.IsModified.Should().BeFalse();
            vm.SelectedComponent!.Name.Should().Be(expected);
            if (vm.SelectedComponent == vm.Form)
                vm.SelectedComponents.Should().BeEmpty();
            else
                vm.SelectedComponents.Should().ContainSingle().Which.Should().BeSameAs(vm.SelectedComponent);
            handled.Should().BeTrue();
        }
        finally { window.Close(); }

        static object Geometry(ComponentInstanceViewModel c) => c.IsLine
            ? Endpoints(c) : (c.RelativeLeft, c.RelativeTop, c.Width, c.Height);
    }

    private static string ArrowFrm(string row)
    {
        const int startRight = 2700;
        const int startTop = 2250;
        const int startBottom = 2550;
        var start = ArrowControl("S", 2100, startTop, tabIndex: row is "t1" or "t2" ? 2 : 0);

        // Signed cross gaps distinguish controls above and below S. Zero puts them in line.
        string Right(string name, int across, int cross, int width = 600, int height = 300,
            int tabIndex = 0, string type = "CommandButton") => ArrowControl(name, startRight + across,
                cross < 0 ? startTop + cross - height : cross > 0 ? startBottom + cross : startTop,
                width, height, tabIndex, type);

        if (row is "a7" or "b3")
        {
            var inside = row == "a7" ? Right("I", 900, 1300) : Right("I2", 300, 0);
            return ArrowForm($$"""
                Begin VB.Frame Frame1
                   Left = 0
                   Top = 0
                   Width = 4800
                   Height = 4500
                   {{start}}
                   {{inside}}
                End
                {{Right("O", 2100, 0)}}
                """);
        }

        string[] controls = row switch
        {
            "a1" => [Right("A1", 1800, 0), Right("A2", 600, 600), Right("A3", 300, -1500)],
            "a2" => [Right("B1", 900, 0), Right("B2", 300, 800)],
            "a3" => [Right("C1", 900, 0), Right("C2", 600, 700)],
            "a4" => [Right("D1", 900, -300), Right("D2", 600, 300, width: 2400)],
            "a5" => [Right("F1", 1500, 0), Right("F2", 300, 900)],
            "b5" => [Right("H1", 300, 300, height: 1500), Right("H2", 1200, 0)],
            "b6a" => [Right("J1", 1200, 0), Right("J2", 300, 500)],
            "b6b" => [Right("J1", 1400, 0), Right("J2", 300, 500)],
            "m1" => [Right("K1", 1000, 0), Right("K2", 700, 600)],
            "m2" => [Right("K1", 1000, 0), Right("K3", 900, 500)],
            "a6" => [Right("G1", -300, 300), Right("G2", 2400, 0)],
            "b1" => [Right("G1", -150, 300), Right("G2", 2400, 0)],
            "b2" => [Right("G1", 0, 300), Right("G2", 2400, 0)],
            "c1" => [Right("T0", 0, 0), Right("P", 1800, 0)],
            "a9" => [Right("Label1", 300, 0, type: "Label"), Right("P", 1500, 0)],
            "a10" => ["""
                Begin VB.Line Line1
                   X1 = 3000
                   X2 = 3600
                   Y1 = 2400
                   Y2 = 2400
                End
                """, Right("P", 1500, 0)],
            "t1" => [Right("U", 600, -300, tabIndex: 1), Right("D", 600, 300)],
            "t2" => [Right("D", 600, 300), Right("U", 600, -300, tabIndex: 1)],
            "a11" or "b4" => [ArrowControl("T", 2100, 4500), Right("P", 1500, 0), ArrowControl("Q", 3300, 4500)],
            _ => throw new ArgumentOutOfRangeException(nameof(row)),
        };
        return ArrowForm(string.Join(Environment.NewLine, controls.Prepend(start)));
    }

    private static string ArrowForm(string controls) => $$"""
        VERSION 5.00
        Begin VB.Form Form1
           ClientWidth = 9600
           ClientHeight = 7200
           {{controls}}
        End
        Attribute VB_Name = "Form1"
        """;

    private static string ArrowControl(string name, int left, int top, int width = 600, int height = 300,
        int tabIndex = 0, string type = "CommandButton") => $$"""
        Begin VB.{{type}} {{name}}
           Left = {{left}}
           Top = {{top}}
           Width = {{width}}
           Height = {{height}}
           TabIndex = {{tabIndex}}
        End
        """;

    // #8284: the control that goes takes the focus with it, and with nothing focused Ctrl+Z, Ctrl+V and the arrows do nothing.
    [AvaloniaTheory]
    [InlineData("Delete", "Command1")]
    [InlineData("Cut", "Command1")]
    [InlineData("Undo of a paste", "Command1")]
    [InlineData("Redo of a delete", "Command1")]
    [InlineData("Delete", "Command1", "Command3", "Check1")]
    [InlineData("Cut", "Command3", "Command1")]
    [InlineData("Delete", "Frame1")]
    [InlineData("Cut", "Frame1")]
    public void When_the_focused_control_goes_the_form_takes_the_focus(string how, params string[] names)
    {
        var (vm, view, window) = Designed(MixedFrm);
        try
        {
            var form = view.FindControl<Control>("FormContainer")!;
            var chosen = names.Select(name => vm.Components.Single(c => c.Name == name)).ToArray();
            if (how == "Undo of a paste")
            {
                SelectForKeys(vm, view, chosen);
                vm.CopySelectedControls();
                vm.PasteControls();
                Dispatcher.UIThread.RunJobs();
                chosen = [vm.SelectedComponent!];
            }
            else if (how == "Redo of a delete")
            {
                SelectForKeys(vm, view, chosen);
                vm.DeleteSelected();
                vm.UndoStack.Undo();
                Dispatcher.UIThread.RunJobs();
            }
            SelectForKeys(vm, view, chosen);
            window.FocusManager!.GetFocusedElement().Should().NotBeSameAs(form, "the control itself has the focus");

            switch (how)
            {
                case "Delete": vm.DeleteSelected(); break;
                case "Cut": vm.CutSelectedControls(); break;
                case "Undo of a paste": vm.UndoStack.Undo(); break;
                default: vm.UndoStack.Redo(); break;
            }
            Dispatcher.UIThread.RunJobs();

            vm.Components.Should().NotContain(chosen);
            window.FocusManager!.GetFocusedElement().Should().BeSameAs(form);
            window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            vm.SelectedComponent.Should().NotBe(vm.Form, "the designer answers the next key");
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Removing_a_control_that_lacks_the_focus_leaves_the_focus_where_it_is(bool anotherControl)
    {
        var (vm, view, window) = Designed(MixedFrm);
        try
        {
            window.Content = null;
            var elsewhere = new TextBox();
            window.Content = new DockPanel { Children = { elsewhere, view } };
            window.UpdateLayout();
            var removed = vm.Components.Single(c => c.Name == "Command1");
            var kept = vm.Components.Single(c => c.Name == "Command3");
            var focused = anotherControl
                ? view.FindControl<HexIDE.Controls.ControlsContainer>("ControlsContainer")!.ContainerFromIndex(vm.Components.IndexOf(kept))!
                : elsewhere;
            SelectForKeys(vm, view, removed);
            focused.Focus().Should().BeTrue();

            vm.DeleteSelected();
            Dispatcher.UIThread.RunJobs();

            vm.Components.Should().NotContain(removed);
            window.FocusManager!.GetFocusedElement().Should().BeSameAs(focused);
        }
        finally { window.Close(); }
    }

    // The menu has the focus while its command runs, and on closing gives it back to a control that has gone.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Removing_the_control_from_its_own_menu_gives_the_form_the_focus(bool cut)
    {
        var (vm, view, window) = Designed(MixedFrm);
        try
        {
            var control = vm.Components.Single(c => c.Name == "Command1");
            SelectForKeys(vm, view, control);
            var container = view.FindControl<HexIDE.Controls.ControlsContainer>("ControlsContainer")!
                .ContainerFromIndex(vm.Components.IndexOf(control))!;
            var flyout = (Avalonia.Controls.Primitives.PopupFlyoutBase)container.ContextFlyout!;
            flyout.ShowAt(container);
            Dispatcher.UIThread.RunJobs();
            var item = ((Control)flyout.Popup.Child!).GetVisualDescendants().OfType<MenuItem>().First();
            item.Focus().Should().BeTrue();

            if (cut)
                vm.CutSelectedControls();
            else
                vm.DeleteSelected();
            flyout.Hide();
            Dispatcher.UIThread.RunJobs();

            window.FocusManager!.GetFocusedElement().Should().BeSameAs(view.FindControl<Control>("FormContainer"));
        }
        finally { window.Close(); }
    }

    private static void SelectForKeys(FormEditViewModel vm, FormEditView view, params ComponentInstanceViewModel[] selection)
    {
        var controls = view.FindControl<HexIDE.Controls.ControlsContainer>("ControlsContainer")!;
        controls.SetSingleSelection(selection[0]);
        foreach (var control in selection.Skip(1))
            controls.Selection.Select(vm.Components.IndexOf(control));
        controls.ContainerFromIndex(vm.Components.IndexOf(selection[^1]))!.Focus().Should().BeTrue();
    }

    private static void PressArrows(Window window, string keys)
    {
        var command = (RawInputModifiers)Application.Current!.PlatformSettings!.HotkeyConfiguration.CommandModifiers;
        foreach (var shortcut in keys.Split(' '))
        {
            var parts = shortcut.Split('+');
            var modifiers = parts[0] switch
            {
                "Ctrl" => command,
                "Shift" => RawInputModifiers.Shift,
                _ => RawInputModifiers.None,
            };
            var key = Enum.Parse<PhysicalKey>("Arrow" + parts[^1]);
            window.KeyPressQwerty(key, modifiers);
            window.KeyReleaseQwerty(key, modifiers);
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static (double X1, double X2, double Y1, double Y2) Endpoints(ComponentInstanceViewModel line) =>
        (line.Instance[VBProperties.X1Property], line.Instance[VBProperties.X2Property],
            line.Instance[VBProperties.Y1Property], line.Instance[VBProperties.Y2Property]);

    private static (double Left, double Top, double Width, double Height) GeometryInTwips(ComponentInstanceViewModel control) =>
        (Twips(control.RelativeLeft), Twips(control.RelativeTop), Twips(control.Width), Twips(control.Height));

    private static double Twips(double pixels) => Math.Round(pixels * VBScaleModeExtensions.PixelToTwips, 6);
}
