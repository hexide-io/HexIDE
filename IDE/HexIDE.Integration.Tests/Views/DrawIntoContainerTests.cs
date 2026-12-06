using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using HexIDE.Events;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.VisualDesigner;

namespace HexIDE.Integration.Tests.Views;

/// <summary>
/// A control drawn with a tool: which container it goes into, and where and how big it is. Every expectation is vb6.exe's,
/// drawn with the mouse in its designer on the oracle VM's console, in the same form: Frame1 at 600, 600, 3600 × 2400,
/// holding Picture1 at 1800, 600, 1500 × 1200 with a 2-pixel border, and Command0 on the form. The grid is VB6's default,
/// 120 twips, which is 8 pixels, unless a case turns it off.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>It goes into the innermost container under the press, and the drag is held to that container (#2039).</item>
/// <item>Its corners go to the nearest line of that container's grid, and it ends one pixel past its far corner, grid or no
/// grid (#2058).</item>
/// </list>
/// </remarks>
public class DrawIntoContainerTests
{
    private sealed class NullSink : IDeserializeErrorSink { public void LogError(string _) { } }

    private sealed class CountingPictureBox : PictureBoxComponentClass
    {
        public int InsetReads { get; set; }

        public override DesignerInset ClientInset(ComponentInstance instance)
        {
            InsetReads++;
            return base.ClientInset(instance);
        }
    }

    private const string Probe = """
        VERSION 5.00
        Begin VB.Form Form1
           Caption         =   "Form1"
           ClientHeight    =   4500
           ClientWidth     =   6000
           ScaleHeight     =   4500
           ScaleWidth      =   6000
           Begin VB.CommandButton Command0
              Caption         =   "Command0"
              Height          =   495
              Left            =   4320
              TabIndex        =   2
              Top             =   3600
              Width           =   1215
           End
           Begin VB.Frame Frame1
              Caption         =   "Frame1"
              Height          =   2400
              Left            =   600
              TabIndex        =   0
              Top             =   600
              Width           =   3600
              Begin VB.PictureBox Picture1
                 Height          =   1200
                 Left            =   1800
                 ScaleHeight     =   1140
                 ScaleWidth      =   1440
                 TabIndex        =   1
                 Top             =   600
                 Width           =   1500
              End
           End
        End
        Attribute VB_Name = "Form1"
        """;

    // Frame1's top-left on the canvas, in pixels, and Picture1's client origin inside its 2-pixel border.
    private static readonly Point Frame = new(40, 40);
    private static readonly Point PictureClient = new(40 + 120 + 2, 40 + 40 + 2);

    private static (FormEditViewModel vm, FormDefinition form) Designer(bool alignToGrid = true)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var form = new FormDeserializer().Deserialize(project, Probe, new NullSink())!;
        project.AddForm(form);
        return (Designer(form, alignToGrid), form);
    }

    private static FormEditViewModel Designer(FormDefinition form, bool alignToGrid, IEventBus? events = null)
    {
        var settings = Substitute.For<ISettingsService>();
        settings.AlignToGrid.Returns(alignToGrid);
        settings.GridWidth.Returns(8);
        settings.GridHeight.Returns(8);
        var toolbox = new ToolBoxToolViewModel(Substitute.For<IDocumentDockService>(),
            InBoxRegistry.Create(), Substitute.For<ILocalizationService>());
        toolbox.SelectedComponent = toolbox.Components.Single(c => c.BaseClass is CommandButtonComponentClass);
        var localization = new LocalizationService();
        var german = Substitute.For<ILocalizationService>();
        german.GetString(Arg.Any<string>()).Returns(call => localization.GetStringFrom("de", call.Arg<string>()));
        return new FormEditViewModel(toolbox, events ?? Substitute.For<IEventBus>(), Substitute.For<IProjectService>(),
            null!, null!, settings, german).Initialize(form);
    }

    private static Point At(Point origin, double x, double y) => new(origin.X + x, origin.Y + y);

    private static (string? Container, int Left, int Top, int Width, int Height) Saved(FormEditViewModel vm)
    {
        vm.CommitLayout();
        var placed = vm.SelectedComponent!.Instance;
        return (placed.Container?.GetPropertyOrDefault(VBProperties.NameProperty),
            Twips(placed.GetPropertyOrDefault(VBProperties.LeftProperty)), Twips(placed.GetPropertyOrDefault(VBProperties.TopProperty)),
            Twips(placed.GetPropertyOrDefault(VBProperties.WidthProperty)), Twips(placed.GetPropertyOrDefault(VBProperties.HeightProperty)));

        static int Twips(double pixels) => (int)System.Math.Round(pixels * 15);
    }

    private static (string? Container, int Left, int Top, int Width, int Height) Drawn(FormEditViewModel vm, Point pressed, Point released)
    {
        vm.SpawnControlDrawn(pressed, released);
        return Saved(vm);
    }

    // a: vb6.exe saved Frame1's Command1 at 240, 1200, 1215 × 735.
    [AvaloniaFact]
    public void A_control_drawn_inside_a_Frame_goes_into_it()
    {
        var (vm, _) = Designer();

        Drawn(vm, At(Frame, 16, 80), At(Frame, 96, 128)).Should().Be(("Frame1", 240, 1200, 1215, 735));
    }

    // b: pressed inside Frame1 and released on the form beyond it. vb6.exe saved 480, 1920, 3135 × 495: the far corner
    // stopped at the Frame's 240 × 160 pixels, and the control ends one pixel past it.
    [AvaloniaFact]
    public void A_drag_begun_in_a_Frame_is_held_to_it()
    {
        var (vm, _) = Designer();

        Drawn(vm, At(Frame, 32, 128), At(Frame, 432, 192)).Should().Be(("Frame1", 480, 1920, 3135, 495));
    }

    // c: pressed on the form above Frame1 and released inside it. vb6.exe saved it on the form, 240, 240, 1455 × 1455.
    [AvaloniaFact]
    public void A_drag_begun_on_the_form_stays_on_the_form_wherever_it_ends()
    {
        var (vm, _) = Designer();

        Drawn(vm, new Point(16, 16), new Point(112, 112)).Should().Be((null, 240, 240, 1455, 1455));
    }

    // d: inside Picture1, inside Frame1. vb6.exe saved Picture1's Command4 at 240, 240, 855 × 615.
    [AvaloniaFact]
    public void A_control_drawn_inside_a_nested_PictureBox_goes_into_the_innermost_container()
    {
        var (vm, _) = Designer();

        Drawn(vm, At(PictureClient, 16, 16), At(PictureClient, 72, 56)).Should().Be(("Picture1", 240, 240, 855, 615));
    }

    // i: pressed inside Picture1 and released far outside Frame1. vb6.exe saved 240, 240, 1215 × 975: from its client
    // origin the drag stopped at Picture1's outer 100 × 80 pixels snapped down to the grid, 96 × 80, past its 96 × 76
    // client area.
    [AvaloniaFact]
    public void A_drag_begun_in_a_PictureBox_stops_at_its_outer_size_snapped_down()
    {
        var (vm, _) = Designer();

        Drawn(vm, At(PictureClient, 16, 16), At(PictureClient, 416, 316)).Should().Be(("Picture1", 240, 240, 1215, 975));
    }

    // k: pressed inside Picture1 and dragged up and left out of it, over Frame1. vb6.exe saved it in Picture1 at 0, 0,
    // 1095 × 855: held at Picture1's client origin, from its pressed corner at 72, 56.
    [AvaloniaFact]
    public void A_drag_out_of_a_container_up_and_left_stops_at_its_client_origin()
    {
        var (vm, _) = Designer();

        Drawn(vm, At(PictureClient, 72, 56), At(PictureClient, -40, -30)).Should().Be(("Picture1", 0, 0, 1095, 855));
    }

    // n1: on the form, pressed 5, 14 px in and released at 50, 30. vb6.exe saved 120, 240, 615 × 255: each corner went to
    // the nearest grid line, 8, 16 and 48, 32, where snapping down would give 0, 8 (#2058).
    [AvaloniaFact]
    public void A_drawn_corner_goes_to_the_nearest_grid_line()
    {
        var (vm, _) = Designer();

        Drawn(vm, new Point(5, 14), new Point(50, 30)).Should().Be((null, 120, 240, 615, 255));
    }

    // n2 and n3, the grid off: vb6.exe saved 75, 210, 690 × 270 and 4710, 240, 330 × 570. Unsnapped, and still one pixel
    // past the far corner: 45 × 17 apart is 46 × 18, and 21 × 37 is 22 × 38 (#2058).
    [AvaloniaTheory]
    [InlineData(5, 14, 50, 31, 75, 210, 690, 270)]
    [InlineData(314, 16, 335, 53, 4710, 240, 330, 570)]
    public void With_the_grid_off_a_drawn_control_still_ends_a_pixel_past_its_far_corner(
        double x1, double y1, double x2, double y2, int left, int top, int width, int height)
    {
        var (vm, _) = Designer(alignToGrid: false);

        Drawn(vm, new Point(x1, y1), new Point(x2, y2)).Should().Be((null, left, top, width, height));
    }

    // add_control keeps the size it's given: the extra pixel is a drag's.
    [AvaloniaFact]
    public void A_control_placed_with_a_size_keeps_it()
    {
        var (vm, _) = Designer();
        var rect = new Rect(16, 16, 80, 32);

        vm.SpawnControlAt(CommandButtonComponentClass.Instance, rect, rect.TopLeft);

        Saved(vm).Should().Be((null, 240, 240, 1200, 480));
    }

    // k again, drawn through the designer itself: the view hands over where the drag began, not its rectangle's top-left,
    // which here lies in Frame1.
    [AvaloniaFact]
    public void A_drag_drawn_in_the_designer_goes_into_the_container_it_began_in()
    {
        var (vm, _) = Designer();
        DrawWithPointer(vm, At(PictureClient, 72, 56), At(Frame, 60, 30), At(Frame, 16, 16));

        Saved(vm).Should().Be(("Picture1", 0, 0, 1095, 855));
    }

    // The boundary draw was measured on VB6 SP6 in #5948, comment 7276132018.
    [AvaloniaTheory]
    [InlineData(23)]
    [InlineData(24)]
    public void The_designer_draws_through_level_24(int containerLevel)
    {
        var (form, container) = NestedPictureBoxes(containerLevel);
        var events = new EventBus();
        var refusals = new List<string>();
        using var subscription = events.Subscribe<DesignerPlacementRefusedEvent>(e => refusals.Add(e.Message));
        using var vm = Designer(form, alignToGrid: false, events);
        var origin = vm.AllComponents.Single(c => c.Instance == container).ClientOrigin;
        var before = vm.AllComponents.ToArray();
        var selection = vm.SelectedComponent;

        DrawWithPointer(vm, At(origin, 8, 8), At(origin, 9, 9), At(origin, 74, 74));

        if (containerLevel == 23)
        {
            vm.AllComponents.Except(before).Should().ContainSingle().Which.Instance.Container.Should().BeSameAs(container);
            refusals.Should().BeEmpty();
        }
        else
        {
            vm.AllComponents.Should().Equal(before);
            vm.SelectedComponent.Should().BeSameAs(selection);
            vm.CanUndo.Should().BeFalse();
            refusals.Should().Equal("CommandButton kann hier nicht platziert werden: VB6 erlaubt höchstens 24 Steuerelementebenen unterhalb des Formulars.");
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_paste_that_would_put_a_descendant_at_level_25_refuses_the_whole_selection(bool carriedChild)
    {
        var (form, picture) = NestedPictureBoxes(24);
        var lone = new ComponentInstance(CommandButtonComponentClass.Instance, "Lone");
        lone.SetContainer(picture.Container);
        if (carriedChild)
        {
            picture.AddPreservedChildSubtree(0, 0, """
                Begin CustomLib.CustomButton CarriedButton1
                End
                """);
            form.UpdateComponents([.. form.Components, lone]);
        }
        else
        {
            var child = new ComponentInstance(CommandButtonComponentClass.Instance, "Child");
            child.SetContainer(picture);
            form.UpdateComponents([.. form.Components, lone, child]);
        }

        var events = Substitute.For<IEventBus>();
        using var vm = Designer(form, alignToGrid: true, events);
        var before = vm.AllComponents.ToArray();
        vm.SetSelectedComponents([before.Single(c => c.Instance == lone), before.Single(c => c.Instance == picture)]);
        var selection = before.Single(c => c.Instance == lone);
        try
        {
            vm.CopySelectedControls();
            vm.SelectedComponent = selection;
            vm.SetSelectedComponents([selection]);
            vm.PasteControls();

            vm.AllComponents.Should().Equal(before);
            vm.SelectedComponent.Should().BeSameAs(selection);
            vm.CanUndo.Should().BeFalse();
            events.Received(1).Publish(new DesignerPlacementRefusedEvent(
                "PictureBox kann hier nicht platziert werden: VB6 erlaubt höchstens 24 Steuerelementebenen unterhalb des Formulars."));
        }
        finally { DesignerClipboard.Clear(); }
    }

    [AvaloniaFact]
    public void Pasting_a_lone_control_into_its_source_container_at_level_23_is_allowed()
    {
        var (form, container) = NestedPictureBoxes(23);
        var lone = new ComponentInstance(CommandButtonComponentClass.Instance, "Lone");
        lone.SetContainer(container);
        form.UpdateComponents([.. form.Components, lone]);
        using var vm = Designer(form, alignToGrid: true);
        vm.SelectedComponent = vm.AllComponents.Single(c => c.Instance == lone);
        var before = vm.AllComponents.ToArray();
        try
        {
            vm.CopySelectedControls();
            vm.PasteControls();

            vm.AllComponents.Except(before).Should().ContainSingle().Which.Instance.Container.Should().BeSameAs(container);
        }
        finally { DesignerClipboard.Clear(); }
    }

    [AvaloniaFact]
    public void Finding_container_bounds_reads_each_ancestor_inset_once()
    {
        var pictureBox = new CountingPictureBox();
        var (form, container) = NestedPictureBoxes(4, pictureBox);
        using var vm = Designer(form, alignToGrid: false);
        var innermost = vm.AllComponents.Single(c => c.Instance == container);
        pictureBox.InsetReads = 0;

        innermost.ContainerBounds.Should().Be(new Rect(12, 12, 384, 384));
        pictureBox.InsetReads.Should().Be(3);
    }

    private static (FormDefinition Form, ComponentInstance Innermost) NestedPictureBoxes(int depth,
        IComponentClass? pictureBox = null)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var root = new ComponentInstance(FormComponentClass.Instance, "Form1")
            .SetProperty(VBProperties.WidthProperty, 420).SetProperty(VBProperties.HeightProperty, 420);
        var components = new List<ComponentInstance> { root };
        for (var level = 1; level <= depth; level++)
        {
            var picture = new ComponentInstance(pictureBox ?? PictureBoxComponentClass.Instance, $"PictureBox{level}")
                .SetProperty(VBProperties.LeftProperty, 4).SetProperty(VBProperties.TopProperty, 4)
                .SetProperty(VBProperties.WidthProperty, 420 - 12 * level)
                .SetProperty(VBProperties.HeightProperty, 420 - 12 * level);
            picture.SetContainer(components[^1]);
            components.Add(picture);
        }
        var form = new FormDefinition(project, components, "");
        project.AddForm(form);
        return (form, components[^1]);
    }

    private static void DrawWithPointer(FormEditViewModel vm, Point start, Point middle, Point end)
    {
        var view = new FormEditView { DataContext = vm };
        var window = new Window { Width = 800, Height = 600, Content = view };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            var spawner = view.FindControl<Canvas>("NewControlSpawner")!;
            Point OnWindow(Point canvas) => spawner.TranslatePoint(canvas, window)!.Value;

            window.MouseDown(OnWindow(start), MouseButton.Left);
            window.MouseMove(OnWindow(middle));
            window.MouseMove(OnWindow(end));
            window.MouseUp(OnWindow(end), MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(true, 5, 14, 50, 30, 8, 16, 41, 17)]
    [InlineData(true, 178, 98, 234, 138, 178, 98, 57, 41)]
    [InlineData(true, 178, 98, 578, 398, 178, 98, 81, 65)]
    [InlineData(true, 234, 138, 56, 56, 162, 82, 73, 57)]
    [InlineData(true, 72, 168, 472, 232, 72, 168, 209, 33)]
    [InlineData(false, 5, 14, 50, 31, 5, 14, 46, 18)]
    public void The_drag_preview_matches_the_control_placed_on_release(bool grid,
        double x1, double y1, double x2, double y2, double left, double top, double width, double height)
    {
        var (vm, _) = Designer(grid);
        var view = new FormEditView { DataContext = vm };
        var window = new Window { Width = 800, Height = 600, Content = view };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            var spawner = view.FindControl<Canvas>("NewControlSpawner")!;
            var phantom = view.FindControl<Border>("NewControlSpawnerPhantom")!;
            Point OnWindow(Point canvas) => spawner.TranslatePoint(canvas, window)!.Value;
            var start = new Point(x1, y1);
            var end = new Point(x2, y2);

            window.MouseDown(OnWindow(start), MouseButton.Left);
            window.MouseMove(OnWindow(start + new Vector(1, 1)));
            window.MouseMove(OnWindow(end));

            phantom.IsVisible.Should().BeTrue();
            var preview = new Rect(Canvas.GetLeft(phantom), Canvas.GetTop(phantom), phantom.Width, phantom.Height);
            preview.Should().Be(new Rect(left, top, width, height));

            window.MouseUp(OnWindow(end), MouseButton.Left);
            var placed = vm.SelectedComponent!;
            new Rect(placed.Left, placed.Top, placed.Width, placed.Height).Should().Be(preview);
            phantom.IsVisible.Should().BeFalse();
        }
        finally
        {
            window.Close();
        }
    }

    // e and g: a double-click on the toolbox places on the form, whatever container is selected (measured).
    [AvaloniaFact]
    public void A_control_placed_by_double_click_goes_on_the_form()
    {
        var (vm, _) = Designer();
        vm.SelectedComponent = vm.AllComponents.Single(c => c.Name == "Frame1");

        vm.SpawnControlCenter(CommandButtonComponentClass.Instance);

        (vm.SelectedComponent!.Instance.Container is null or { BaseClass: FormComponentClass }).Should().BeTrue("it is on the form");
    }

    // A drawn control is its container's first Begin block, as on the form (#1481), and undoing it leaves Frame1 as it was.
    [AvaloniaFact]
    public void A_drawn_control_is_its_containers_first_block_and_undo_takes_it_out()
    {
        var (vm, form) = Designer();
        Drawn(vm, At(Frame, 16, 80), At(Frame, 96, 128));

        var (frm, _) = new FormSerializer().Serialize(form, "Form1.frm");
        frm.Should().MatchRegex(@"Begin VB\.Frame Frame1\s*\r\n(?:[^\r\n]*=[^\r\n]*\r\n)*\s*Begin VB\.CommandButton Command1");
        // On top within Frame1, and still under Command0, the form's top control, whose block comes before Frame1's: a
        // container's contents are drawn with it, so nothing in Frame1 rises over a control on top of Frame1.
        var order = vm.Components.Select(c => c.Name).ToList();
        order.IndexOf("Command1").Should().BeGreaterThan(order.IndexOf("Picture1"))
            .And.BeLessThan(order.IndexOf("Command0"));

        vm.UndoStack.Undo();
        vm.CommitLayout();
        form.Components.Should().NotContain(c => c.GetPropertyOrDefault(VBProperties.NameProperty) == "Command1");
    }
}
