using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Automation;
using HexIDE.Controls;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.VisualDesigner;

namespace HexIDE.Integration.Tests.Automation;

/// <summary>
/// <c>interact</c>'s <c>click</c> (#1033): the one verb that presses and releases a pointer, so a control's own press and
/// release handlers run as they do for a person. <c>invoke</c> clicks through a peer and raises no pointer event.
/// </summary>
public class InteractClickTests
{
    private sealed record Scene(Window Window, Button Button, Border Pad, Border Cover, Border Under);

    // A Button, a Border that records its pointer events, and a Border lying under another one.
    private static Scene Build(bool namedPads = false, string? buttonName = null)
    {
        var button = new Button { Name = buttonName, Content = "go", Width = 80, Height = 30 };
        var pad = new Border { Name = namedPads ? "Press pad" : null, Background = Brushes.White, Width = 100, Height = 60 };
        var under = new Border { Background = Brushes.White, Width = 60, Height = 40 };
        var cover = new Border { Name = namedPads ? "Release pad" : null, Background = Brushes.Gray, Width = 60, Height = 40 };
        var canvas = new Canvas { Width = 400, Height = 300 };
        foreach (var (control, left, top) in new (Control, double, double)[] { (button, 10, 10), (pad, 10, 60), (under, 200, 60), (cover, 200, 60) })
        {
            Canvas.SetLeft(control, left);
            Canvas.SetTop(control, top);
            canvas.Children.Add(control);
        }
        var window = new Window { Content = canvas, Width = 400, Height = 300 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        // click hit-tests as a real press does, against what has been rendered, so a frame must exist first. Interact, which
        // these call, takes the window as it is; the tool goes through InteractAsync, which waits for the frame (#1065).
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
        return new Scene(window, button, pad, cover, under);
    }

    [AvaloniaTheory]
    [InlineData(false, 1)]
    [InlineData(false, 1.5)]
    [InlineData(true, 1)]
    [InlineData(true, 1.5)]
    public async Task Right_click_places_a_context_popup_at_the_click(bool flyout, double scaling)
    {
        var scene = Build();
        var menu = new ContextMenu { ItemsSource = new[] { new MenuItem { Header = "Action" } } };
        var flyoutItem = new MenuItem { Header = "Action" };
        var contextFlyout = new MenuFlyout { ItemsSource = new[] { flyoutItem } };
        try
        {
            scene.Window.SetRenderScaling(scaling);
            scene.Window.Position = new PixelPoint(100, 100);
            if (flyout) scene.Pad.ContextFlyout = contextFlyout;
            else scene.Pad.ContextMenu = menu;
            scene.Window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();

            var outcome = await UiAutomationDriver.FinishAsync(UiAutomationDriver.Interact(scene.Pad, "click", "30,20 right"));
            outcome.Success.Should().BeTrue(outcome.Error);
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();

            Control content = flyout ? flyoutItem : menu;
            var popup = content.FindAncestorOfType<OverlayPopupHost>();
            popup.Should().NotBeNull();
            var expected = scene.Pad.PointToScreen(new Point(30, 20));
            var actual = popup!.PointToScreen(default);
            Math.Abs(actual.X - expected.X).Should().BeLessThanOrEqualTo(3);
            Math.Abs(actual.Y - expected.Y).Should().BeLessThanOrEqualTo(3);
        }
        finally
        {
            menu.Close();
            contextFlyout.Hide();
            scene.Window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(null, "Button[Standard.OpenProject]")]
    [InlineData("Open", "Button[Open]")]
    public async Task Click_names_an_automation_id_and_preserves_an_Avalonia_name(string? name, string described)
    {
        var scene = Build(buttonName: name);
        try
        {
            Avalonia.Automation.AutomationProperties.SetAutomationId(scene.Button, "Standard.OpenProject");
            var outcome = await UiAutomationDriver.FinishAsync(UiAutomationDriver.Interact(scene.Button, "click", null));
            outcome.Success.Should().BeTrue(outcome.Error);
            outcome.Detail.Should().Contain($"on '{described}'");
        }
        finally { scene.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task A_click_cancels_the_tooltip_started_by_its_arrival()
    {
        var scene = Build();
        try
        {
            ToolTip.SetTip(scene.Button, "Project Explorer");
            ToolTip.SetShowDelay(scene.Button, 100);
            var outcome = await UiAutomationDriver.FinishAsync(UiAutomationDriver.Interact(scene.Button, "click", null));
            outcome.Success.Should().BeTrue(outcome.Error);

            var until = Environment.TickCount64 + 400;
            while (Environment.TickCount64 < until)
            {
                await Task.Delay(20);
                Dispatcher.UIThread.RunJobs();
                ToolTip.GetIsOpen(scene.Button).Should().BeFalse("a press cancels the arrival's tooltip timer");
            }
        }
        finally
        {
            UiAutomationDriver.EndHover(scene.Button);
            scene.Window.Close();
        }
    }

    [AvaloniaFact]
    public async Task A_click_presses_and_releases_so_a_Button_raises_Click_from_its_release()
    {
        var scene = Build();
        try
        {
            var seen = new List<string>();
            scene.Button.AddHandler(InputElement.PointerPressedEvent, (_, _) => seen.Add("pressed"), RoutingStrategies.Bubble, handledEventsToo: true);
            scene.Button.Click += (_, _) => seen.Add("click");
            scene.Button.AddHandler(InputElement.PointerReleasedEvent, (_, _) => seen.Add("released"), RoutingStrategies.Bubble, handledEventsToo: true);

            var outcome = await UiAutomationDriver.FinishAsync(UiAutomationDriver.Interact(scene.Button, "click", null));

            outcome.Success.Should().BeTrue(outcome.Error);
            outcome.Mechanism.Should().Be("pointer");
            // The Button raises Click inside its own release handler, which runs before an instance handler.
            seen.Should().Equal("pressed", "click", "released");
            outcome.Detail.Should().Contain("clicked the left button at (40, 15) on '").And.Contain("in the window");
        }
        finally { scene.Window.Close(); }
    }

    // A person's pointer arrives before it presses, so a running form's MouseMove comes before MouseDown; a click raised
    // none (#2407). A still pointer sends no move, so a second click where the first left it moves nothing first, and a
    // hover's end, which takes the pointer out of the window, makes the next click arrive again.
    [AvaloniaFact]
    public async Task A_click_moves_the_pointer_there_first_unless_it_is_already_there()
    {
        var scene = Build();
        try
        {
            var seen = new List<string>();
            scene.Pad.AddHandler(InputElement.PointerMovedEvent, (_, e) =>
                seen.Add($"moved {e.GetPosition(scene.Pad).X},{e.GetPosition(scene.Pad).Y} "
                         + (e.GetCurrentPoint(scene.Pad).Properties.IsLeftButtonPressed ? "held" : "free")),
                RoutingStrategies.Bubble, handledEventsToo: true);
            scene.Pad.AddHandler(InputElement.PointerPressedEvent, (_, _) => seen.Add("pressed"), RoutingStrategies.Bubble, handledEventsToo: true);
            scene.Pad.AddHandler(InputElement.PointerReleasedEvent, (_, _) => seen.Add("released"), RoutingStrategies.Bubble, handledEventsToo: true);

            var first = await UiAutomationDriver.FinishAsync(UiAutomationDriver.Interact(scene.Pad, "click", "10,5"));
            first.Success.Should().BeTrue(first.Error);
            first.Detail.Should().EndWith("; the pointer moved there first, as a person's does");
            seen.Should().Equal("moved 10,5 free", "pressed", "released");

            seen.Clear();
            var again = await UiAutomationDriver.FinishAsync(UiAutomationDriver.Interact(scene.Pad, "click", "10,5"));
            again.Success.Should().BeTrue(again.Error);
            again.Detail.Should().EndWith("; the pointer was already there from the last click, so it did not move first");
            seen.Should().Equal("pressed", "released");

            seen.Clear();
            (await UiAutomationDriver.FinishAsync(UiAutomationDriver.Interact(scene.Pad, "click", "30,20"))).Success.Should().BeTrue();
            seen.Should().Equal("moved 30,20 free", "pressed", "released");

            seen.Clear();
            UiAutomationDriver.EndHover(scene.Pad);
            (await UiAutomationDriver.FinishAsync(UiAutomationDriver.Interact(scene.Pad, "click", "30,20"))).Success.Should().BeTrue();
            seen.Should().Equal("moved 30,20 free", "pressed", "released");
        }
        finally { scene.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task A_click_carries_the_point_the_button_and_the_keys_held()
    {
        var scene = Build();
        try
        {
            Point? at = null;
            PointerUpdateKind? pressKind = null, releaseKind = null;
            KeyModifiers? keys = null;
            MouseButton? released = null;
            scene.Pad.PointerPressed += (_, e) =>
            {
                at = e.GetPosition(scene.Pad);
                pressKind = e.GetCurrentPoint(scene.Pad).Properties.PointerUpdateKind;
                keys = e.KeyModifiers;
            };
            scene.Pad.PointerReleased += (_, e) =>
            {
                releaseKind = e.GetCurrentPoint(scene.Pad).Properties.PointerUpdateKind;
                released = e.InitialPressMouseButton;
            };

            var outcome = await UiAutomationDriver.FinishAsync(UiAutomationDriver.Interact(scene.Pad, "click", "10,5.5 right shift ctrl"));

            outcome.Success.Should().BeTrue(outcome.Error);
            at.Should().Be(new Point(10, 5.5));
            pressKind.Should().Be(PointerUpdateKind.RightButtonPressed);
            releaseKind.Should().Be(PointerUpdateKind.RightButtonReleased);
            released.Should().Be(MouseButton.Right);
            keys.Should().Be(KeyModifiers.Shift | KeyModifiers.Control);
            outcome.Detail.Should().Contain("clicked the right button holding shift and ctrl at (10, 5.5) on '")
                .And.Contain("which is (20, 65.5) in the window");
        }
        finally { scene.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task A_click_reply_uses_invariant_coordinates_under_a_comma_culture()
    {
        var scene = Build();
        try
        {
            scene.Pad.Width = 180;
            scene.Window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();

            var expectedCulture = CultureInfo.CurrentCulture.Name;
            InteractOutcome pressed;
            DispatcherOperation<string> queuedCulture;
            // DoClick parses the point and formats the entire reply synchronously, including the text its release
            // reuses. Do not pump jobs or await under de-DE: Avalonia restores a queued operation's ExecutionContext
            // without reverting it afterwards. Suppress capture too, so work posted by the press cannot retain de-DE.
            using (ExecutionContext.SuppressFlow())
            {
                var originalCulture = CultureInfo.CurrentCulture;
                try
                {
                    CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
                    pressed = UiAutomationDriver.Interact(scene.Pad, "click", "150.5,20");
                    // Exercise deferred work too, without relying on a particular hit target or dispatcher timing.
                    queuedCulture = Dispatcher.UIThread.InvokeAsync(() => CultureInfo.CurrentCulture.Name);
                }
                finally { CultureInfo.CurrentCulture = originalCulture; }
            }
            var outcome = await UiAutomationDriver.FinishAsync(pressed);

            outcome.Success.Should().BeTrue(outcome.Error);
            outcome.Detail.Should().Contain("(150.5, 20)").And.Contain("(160.5, 80)")
                .And.NotContain("150,5");
            (await queuedCulture).Should().Be(expectedCulture, "work queued under de-DE must not retain it");
            CultureInfo.CurrentCulture.Name.Should().Be(expectedCulture);
        }
        finally
        {
            scene.Window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(true, 1, null, false)]
    [InlineData(false, 1, null, false)]
    [InlineData(true, 1.5, null, false)]
    [InlineData(false, 1.5, null, false)]
    [InlineData(true, 1, "double", false)]
    [InlineData(true, 1.5, "double", false)]
    [InlineData(true, 1, "10,10 to 20,10", false)]
    [InlineData(true, 1.5, "10,10 to 20,10", false)]
    [InlineData(true, 1, "10,10 to 20,10 hold", false)]
    [InlineData(true, 1.5, "10,10 to 20,10 hold", false)]
    [InlineData(true, 1, "no-frame", false)]
    [InlineData(true, 1.5, "no-frame", false)]
    [InlineData(false, 1, "10,25", true)]
    [InlineData(false, 1.5, "10,25", true)]
    public async Task A_clipped_click_scrolls_before_pressing(bool covered, double scaling, string? value, bool partial)
    {
        var target = new Border { Background = Brushes.White, Width = 80, Height = 30 };
        var content = new Canvas { Width = 200, Height = 500 };
        Canvas.SetTop(target, partial ? 80 : 300);
        content.Children.Add(target);
        var scroll = new ScrollViewer { Name = "Viewport", Content = content, Width = 200, Height = 100 };
        var canvas = new Canvas();
        canvas.Children.Add(scroll);
        var cover = new Border { Background = Brushes.Gray, Width = 200, Height = 100, IsHitTestVisible = covered };
        Canvas.SetTop(cover, 280);
        canvas.Children.Add(cover);
        var window = new Window { Content = canvas, Width = 400, Height = covered ? 450 : 200 };
        window.Show();
        try
        {
            window.SetRenderScaling(scaling);
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            var presses = 0;
            var covers = 0;
            target.PointerPressed += (_, _) => presses++;
            cover.PointerPressed += (_, _) => covers++;

            var outcome = await UiAutomationDriver.FinishAsync(await UiAutomationDriver.InteractAsync(target, "click",
                value == "no-frame" ? null : value, value == "no-frame" ? TimeSpan.Zero : null));
            if (value == "no-frame")
            {
                outcome.Success.Should().BeFalse();
                outcome.Error.Should().Contain("drew no frame after scrolling").And.Contain("nothing was pressed");
                presses.Should().Be(0);
                covers.Should().Be(0);
                return;
            }

            outcome.Success.Should().BeTrue(outcome.Error);
            presses.Should().Be(value == "double" ? 2 : 1);
            covers.Should().Be(0);
            scroll.Offset.Y.Should().BeGreaterThan(0);
            outcome.Detail.Should().Contain("scrolled into view first").And.Contain("ScrollViewer[Viewport]");
        }
        finally
        {
            await UiAutomationDriver.FinishAsync(UiAutomationDriver.Interact(target, "release", null));
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(1.5)]
    public async Task A_non_scrolling_clip_refuses_without_pressing(double scaling)
    {
        var target = new Border { Background = Brushes.White, Width = 80, Height = 30 };
        Canvas.SetTop(target, 150);
        var panel = new Canvas { Name = "Clip", Width = 200, Height = 100, ClipToBounds = true };
        panel.Children.Add(target);
        var window = new Window { Content = panel, Width = 400, Height = 400 };
        window.Show();
        try
        {
            window.SetRenderScaling(scaling);
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            var presses = 0;
            window.AddHandler(InputElement.PointerPressedEvent, (_, _) => presses++, RoutingStrategies.Tunnel, true);
            var outcome = await UiAutomationDriver.FinishAsync(await UiAutomationDriver.InteractAsync(target, "click", null));
            outcome.Success.Should().BeFalse();
            outcome.Error.Should().Contain("couldn't be brought into view").And.Contain("Canvas[Clip]");
            presses.Should().Be(0);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task A_click_on_a_covered_target_reaches_what_covers_it_and_says_so()
    {
        // As a real click does: the press goes to the topmost element at the point, and the reply names it.
        var scene = Build();
        try
        {
            var underPressed = 0;
            var coverPressed = 0;
            scene.Under.PointerPressed += (_, _) => underPressed++;
            scene.Cover.PointerPressed += (_, _) => coverPressed++;

            var outcome = await UiAutomationDriver.FinishAsync(UiAutomationDriver.Interact(scene.Under, "click", null));

            outcome.Success.Should().BeTrue(outcome.Error);
            (underPressed, coverPressed).Should().Be((0, 1));
            outcome.Detail.Should().Contain("the press landed on '").And.Contain("which covers the target there");
        }
        finally { scene.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task A_click_outside_the_target_reaches_another_control_and_says_it_is_outside()
    {
        var scene = Build();
        try
        {
            var padPressed = 0;
            var coverPressed = 0;
            scene.Pad.PointerPressed += (_, _) => padPressed++;
            scene.Cover.PointerPressed += (_, _) => coverPressed++;

            var outcome = await UiAutomationDriver.FinishAsync(UiAutomationDriver.Interact(scene.Pad, "click", "220,20"));

            outcome.Success.Should().BeTrue(outcome.Error);
            outcome.Mechanism.Should().Be("pointer");
            (padPressed, coverPressed).Should().Be((0, 1));
            outcome.Detail.Should().Be("clicked the left button at (220, 20) on 'Border', which is (230, 80) in the window; "
                + "(220, 20) is outside 'Border', which is 100 × 60, and the press landed on 'Border'; the pointer moved there "
                + "first, as a person's does");
        }
        finally { scene.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task What_the_press_set_off_runs_before_the_release()
    {
        // A person's release comes after the press has had its effect. Raised in the same dispatcher job, a running form's
        // MouseUp came before its MouseDown, whose handler had yielded its time slice and queued the rest of itself (#766).
        var scene = Build();
        try
        {
            var seen = new List<string>();
            scene.Pad.PointerPressed += (_, _) =>
            {
                seen.Add("pressed");
                Dispatcher.UIThread.Post(() => seen.Add("queued by the press"));
            };
            scene.Pad.PointerReleased += (_, _) => seen.Add("released");

            var pressed = UiAutomationDriver.Interact(scene.Pad, "click", null);

            seen.Should().Equal("pressed");
            pressed.Release.Should().NotBeNull();
            pressed.Detail.Should().StartWith("pressed the left button at (50, 30) on '").And.EndWith("the release is still to come");

            var outcome = await UiAutomationDriver.FinishAsync(pressed);

            outcome.Success.Should().BeTrue(outcome.Error);
            outcome.Release.Should().BeNull("the reply is the finished click");
            outcome.Detail.Should().StartWith("clicked the left button at (50, 30) on '");
            seen.Should().Equal("pressed", "queued by the press", "released");
        }
        finally { scene.Window.Close(); }
    }

    // A window shown and laid out a moment ago, which has drawn no frame yet: no dispatcher job has run since it was shown,
    // so the render timer has had no chance to tick (#1065).
    private static (Window Window, Button Button) ShownButNotDrawn()
    {
        var button = new Button { Content = "go", Width = 80, Height = 30 };
        var window = new Window { Content = button, Width = 200, Height = 100 };
        window.Show();
        window.UpdateLayout();
        return (window, button);
    }

    [AvaloniaFact]
    public async Task A_click_on_a_window_shown_a_moment_ago_waits_for_its_first_frame()
    {
        var (window, button) = ShownButNotDrawn();
        try
        {
            var clicks = 0;
            button.Click += (_, _) => clicks++;

            // What #1065 saw: laid out, so the point is inside the button, and refused, because nothing has been drawn.
            var undrawn = UiAutomationDriver.Interact(button, "click", null);
            undrawn.Success.Should().BeFalse("the window has drawn nothing for the press to be hit-tested against");
            undrawn.Error.Should().StartWith("nothing takes the pointer at (40, 15) on '");

            var outcome = await UiAutomationDriver.FinishAsync(await UiAutomationDriver.InteractAsync(button, "click", null));

            outcome.Success.Should().BeTrue(outcome.Error);
            outcome.Detail.Should().StartWith("clicked the left button at (40, 15) on '");
            clicks.Should().Be(1);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task A_click_on_a_window_that_draws_nothing_in_time_is_refused_and_says_why()
    {
        var (window, button) = ShownButNotDrawn();
        try
        {
            var pressed = 0;
            button.AddHandler(InputElement.PointerPressedEvent, (_, _) => pressed++, RoutingStrategies.Tunnel, handledEventsToo: true);

            var outcome = await UiAutomationDriver.InteractAsync(button, "click", null, frameWait: TimeSpan.Zero);

            outcome.Success.Should().BeFalse();
            outcome.Error.Should().StartWith("nothing takes the pointer at (40, 15) on '")
                .And.Contain("or its window, which drew no frame in the 0 ms the click waited, has nothing drawn there yet")
                .And.EndWith("try again once it shows");
            pressed.Should().Be(0);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task Waiting_for_a_frame_leaves_every_other_action_as_it_was()
    {
        var (window, button) = ShownButNotDrawn();
        try
        {
            var clicks = 0;
            button.Click += (_, _) => clicks++;

            // invoke goes through the peer, which needs nothing drawn, and does not wait: a zero wait would refuse a click.
            var outcome = await UiAutomationDriver.InteractAsync(button, "invoke", null, frameWait: TimeSpan.Zero);

            outcome.Success.Should().BeTrue(outcome.Error);
            clicks.Should().Be(1);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void A_click_where_nothing_takes_the_pointer_is_refused()
    {
        var scene = Build();
        try
        {
            var pressed = 0;
            scene.Pad.PointerPressed += (_, _) => pressed++;

            var outcome = UiAutomationDriver.Interact(scene.Pad, "click", "-900,-900");

            outcome.Success.Should().BeFalse();
            outcome.Mechanism.Should().Be("pointer");
            outcome.Error.Should().Contain("nothing takes the pointer at (-900, -900) on '").And.Contain("nothing was pressed");
            pressed.Should().Be(0);
        }
        finally { scene.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task A_drag_draws_a_toolbox_control_from_the_press_to_the_release()
    {
        var toolbox = new ToolBoxToolViewModel(
            Substitute.For<IDocumentDockService>(), InBoxRegistry.Create(),
            Substitute.For<ILocalizationService>());
        toolbox.SelectedComponent = System.Linq.Enumerable.First(toolbox.Components,
            c => c.BaseClass == CommandButtonComponentClass.Instance);
        using var vm = new FormEditViewModel(toolbox, Substitute.For<IEventBus>(),
            Substitute.For<IProjectService>(), null!, null!, Substitute.For<ISettingsService>(),
            Substitute.For<ILocalizationService>())
            .Initialize(new FormDefinition(
                new ProjectDefinition(VBProjectType.EXE, "P"),
                FormComponentClass.Instance, "Form1"));
        var view = new FormEditView { DataContext = vm };
        var window = new Window { Width = 800, Height = 600, Content = view };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            var canvas = view.FindControl<Canvas>("NewControlSpawner")!;

            var outcome = await UiAutomationDriver.FinishAsync(
                UiAutomationDriver.Interact(canvas, "click", "20,20 to 100,60"));

            outcome.Success.Should().BeTrue(outcome.Error);
            vm.Components.Should().ContainSingle();
            var drawn = vm.Components[0];
            // One pixel past the release, as vb6.exe's designer draws it (#2058).
            new Rect(drawn.Left, drawn.Top, drawn.Width, drawn.Height).Should().Be(new Rect(20, 20, 81, 41));
            outcome.Detail.Should().Contain("dragged").And.Contain("Canvas[NewControlSpawner]")
                .And.Contain("(20, 20)").And.Contain("(100, 60)").And.Contain("pointer capturer");
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public Task A_line_drag_releases_to_its_adorner_and_records_one_undo_step(bool hold) =>
        DragLine(hold, alreadySelected: true);

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public Task A_drag_on_an_unselected_line_releases_to_its_adorner_and_records_one_undo_step(bool hold) =>
        DragLine(hold, alreadySelected: false);

    private static async Task DragLine(bool hold, bool alreadySelected)
    {
        var form = new FormDefinition(new ProjectDefinition(VBProjectType.EXE, "P"), FormComponentClass.Instance, "Form1")
        {
            Scale = new RootScale((int)VBScaleMode.Pixel, null, null),
        };
        var line = new ComponentInstance(LineComponentClass.Instance, "Line2")
            .SetProperty(VBProperties.X1Property, 40.0)
            .SetProperty(VBProperties.Y1Property, 60.0)
            .SetProperty(VBProperties.X2Property, 200.0)
            .SetProperty(VBProperties.Y2Property, 60.0);
        form.UpdateComponents([.. form.Components, line]);
        (double X1, double Y1, double X2, double Y2) Endpoints() => (
            line.GetPropertyOrDefault(VBProperties.X1Property), line.GetPropertyOrDefault(VBProperties.Y1Property),
            line.GetPropertyOrDefault(VBProperties.X2Property), line.GetPropertyOrDefault(VBProperties.Y2Property));
        var before = Endpoints();
        var toolbox = new ToolBoxToolViewModel(
            Substitute.For<IDocumentDockService>(), InBoxRegistry.Create(),
            Substitute.For<ILocalizationService>());
        var settings = Substitute.For<ISettingsService>();
        settings.AlignToGrid.Returns(SettingsDefaults.AlignToGrid);
        settings.GridWidth.Returns(SettingsDefaults.GridWidth);
        using var vm = new FormEditViewModel(toolbox, Substitute.For<IEventBus>(),
            Substitute.For<IProjectService>(), null!, null!, settings,
            Substitute.For<ILocalizationService>()).Initialize(form);
        var view = new FormEditView { DataContext = vm };
        var window = new Window { Width = 800, Height = 600, Content = view };
        window.Show();
        try
        {
            if (alreadySelected)
                vm.SelectedComponent = vm.Components.Single();
            DesignerOverlayTreeTests.Settle(window);
            var item = view.GetVisualDescendants().OfType<ControlItem>().Single();
            // The Line's picture is drawn in a Loaded-priority job after layout (ControlRenderer.DrawContent), as a new Image
            // each time the item's bounds change, and a press hits only what has been rendered: Avalonia hit-tests the
            // composition visuals (CompositingRenderer.HitTest), which a render tick updates. Before #5603 gave the item a
            // transparent background, a press before the picture rendered fell through to the grid. #5796's Windows CI runs
            // pressed 'Border[GridPatternBorder]' three times, once with the picture laid out but not yet rendered. The item
            // now takes clicks from its first frame; this loop waits for the picture only, since the test presses its middle.
            // Settle until the same picture outlasts a whole pass, render tick included, rather than pressing a fixed point.
            Image? Picture() => item.GetVisualDescendants().OfType<Image>()
                .FirstOrDefault(i => i.Source is not null && i.Bounds.Width >= 1 && i.Bounds.Height >= 1);
            Image? picture = null;
            for (var pass = 0; pass < 20; pass++)
            {
                var drawn = Picture();
                DesignerOverlayTreeTests.Settle(window);
                picture = Picture();
                if (picture is not null && ReferenceEquals(drawn, picture))
                    break;
                picture = null;
            }
            picture.Should().NotBeNull("the Line's picture must be drawn and rendered before it's pressed; its images: "
                + string.Join("; ", item.GetVisualDescendants().OfType<Image>().Select(i => $"source {i.Source is not null}, {i.Bounds}")));
            var middle = picture!.TranslatePoint(new Point(picture.Bounds.Width / 2, picture.Bounds.Height / 2), item)!.Value;
            string At(double x, double y) => $"{x.ToString(CultureInfo.InvariantCulture)},{y.ToString(CultureInfo.InvariantCulture)}";
            var drag = $"{At(middle.X, middle.Y)} to {At(middle.X + 29.5, middle.Y + 24)}";

            var outcome = await UiAutomationDriver.FinishAsync(UiAutomationDriver.Interact(item, "click",
                hold ? drag + " hold" : drag));
            if (hold)
            {
                outcome.Success.Should().BeTrue(outcome.Error);
                // Each assertion carries the reply, which names where the press landed: a run that never starts the
                // drag must say why (#5796's first CI run failed here with nothing to go on).
                vm.IsDragging.Should().BeTrue(outcome.Detail);
                vm.UndoStack.CanUndo.Should().BeFalse(outcome.Detail);
                outcome = await UiAutomationDriver.FinishAsync(UiAutomationDriver.Interact(view, "release", null));
            }

            outcome.Success.Should().BeTrue(outcome.Error);
            var after = Endpoints();
            after.X1.Should().BeGreaterThan(before.X1, outcome.Detail);
            after.Y1.Should().BeGreaterThan(before.Y1, outcome.Detail);
            after.X2.Should().BeGreaterThan(before.X2, outcome.Detail);
            after.Y2.Should().BeGreaterThan(before.Y2, outcome.Detail);
            vm.UndoStack.UndoDescription.Should().Be("Move: Line2", outcome.Detail);
            vm.IsDragging.Should().BeFalse(outcome.Detail);
            if (alreadySelected)
            {
                // The Line's Image goes away after this press, but the ResizeAdorner keeps the capture (#5789).
                outcome.Detail.Should().Contain("the target 'Image' was removed after the first press");
            }
            outcome.Detail.Should().Contain("release received by 'ResizeAdorner[ResizeAdorner]'").And.Contain("(pointer capturer)");

            vm.UndoStack.Undo();
            Endpoints().Should().Be(before);
            vm.UndoStack.CanUndo.Should().BeFalse();
        }
        finally
        {
            window.Close();
            HeldButton.TakeNote();
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_drag_routes_held_moves_and_release_to_capture_or_the_control_under_the_point(bool capture)
    {
        var scene = Build(namedPads: true);
        try
        {
            Avalonia.Automation.AutomationProperties.SetAutomationId(scene.Cover, "Release pad");
            var seen = new List<string>();
            var moves = new List<Point>();
            var arrivals = 0;
            scene.Pad.PointerPressed += (_, e) =>
            {
                e.Pointer.Capture(capture ? scene.Pad : null);
                Dispatcher.UIThread.Post(() => seen.Add("press work"));
            };
            scene.Pad.PointerMoved += (_, e) =>
            {
                // The pointer arrives first, with no button held, as a person's does (#2407); every later move is held.
                if (!e.GetCurrentPoint(scene.Pad).Properties.IsRightButtonPressed)
                {
                    seen.Should().BeEmpty("the pointer arrives before it presses");
                    arrivals++;
                    return;
                }
                seen.Should().Contain("press work");
                e.GetCurrentPoint(scene.Pad).Properties.IsRightButtonPressed.Should().BeTrue();
                e.KeyModifiers.Should().Be(KeyModifiers.Shift);
                moves.Add(e.GetPosition(scene.Window));
            };
            Control? recipient = null;
            scene.Pad.PointerReleased += (_, _) => recipient = scene.Pad;
            scene.Cover.PointerReleased += (_, _) => recipient = scene.Cover;
            // A complete discovery path, including spaces, can be pasted before the colon.
            static UiNode? Find(UiNode node) => node.AutomationId == "Release pad" ? node
                : System.Linq.Enumerable.FirstOrDefault(System.Linq.Enumerable.Select(node.Children, Find), n => n is not null);
            var path = Find(UiAutomationDriver.Dump(scene.Window, "Window", 10, false))!.Path;
            var outcome = await UiAutomationDriver.FinishAsync(UiAutomationDriver.Interact(scene.Pad, "click",
                $"10,5 right shift to {path}:20,10"));
            outcome.Success.Should().BeTrue(outcome.Error);
            arrivals.Should().Be(1);
            recipient.Should().Be(capture ? scene.Pad : scene.Cover);
            if (capture)
            {
                moves.Count.Should().BeGreaterThan(1, "a drag sends several held moves");
                moves.Should().EndWith(new Point(220, 70));
            }
            outcome.Detail.Should().Contain("(10, 5)").And.Contain("(20, 10)")
                .And.Contain(capture ? "Border[Press pad]" : "Border[Release pad]")
                .And.Contain(capture ? "pointer capturer" : "under the release point, no capture");
        }
        finally { scene.Window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData("double to 20,10")]
    [InlineData("10,5 to 20,10 double")]
    public void Double_and_to_are_refused_before_pressing(string value)
    {
        var scene = Build();
        try
        {
            var pressed = false;
            scene.Pad.PointerPressed += (_, _) => pressed = true;
            var outcome = UiAutomationDriver.Interact(scene.Pad, "click", value);
            outcome.Success.Should().BeFalse();
            outcome.Error.Should().Contain("double cannot be combined with to").And.Contain("a double click repeats at one point");
            pressed.Should().BeFalse();
        }
        finally { scene.Window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData("10", "'10' is not a point, a button, a key, double or hold")]
    [InlineData("1,2,3", "'1,2,3' is not a point")]
    [InlineData("1,2 3,4", "'3,4' is not a point")]
    [InlineData("left right", "names two")]
    [InlineData("wiggle", "'wiggle' is not a point, a button, a key, double or hold")]
    public void A_value_click_cannot_read_is_refused_with_what_it_takes(string value, string why)
    {
        var scene = Build();
        try
        {
            var outcome = UiAutomationDriver.Interact(scene.Pad, "click", value);

            outcome.Success.Should().BeFalse();
            outcome.Error.Should().Contain(why).And.Contain(UiAutomationDriver.ClickValue);
        }
        finally { scene.Window.Close(); }
    }
}
