using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.Headless;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Dock.Model.Core;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Controls;
using HexIDE.Tools;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Automation;
using System.Text.Json;

namespace HexIDE.Integration.Tests.Controls;

public class ToolFloatingTests : IDisposable
{
    private readonly DirectoryInfo layoutDirectory = Directory.CreateTempSubdirectory("hexide-floating-layout-");

    private MainViewViewModel Root(RealComposition owned) => LayoutSaveRedirect.ToDirectory(owned, layoutDirectory);

    public void Dispose() => layoutDirectory.Delete(recursive: true);

    [AvaloniaFact]
    public async Task Float_Immediate_shows_owned_host_and_can_dock_back()
    {
        await using var owned = new RealComposition();
        var vm = Root(owned);
        vm.ResetWindowLayout();
        var factory = (MainViewViewModel.DockFactory)typeof(MainViewViewModel)
            .GetField("dockFactory", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(vm)!;
        var locator = new Avalonia.Controls.Templates.FuncDataTemplate<ImmediateToolViewModel>((_, _) =>
            new ImmediateToolView());
        Application.Current!.DataTemplates.Add(locator);
        var window = new Window
        {
            Content = new DockControl { Layout = vm.Layout }, Width = 1000, Height = 700,
        };
        try
        {
            vm.OpenImmediateTool();
            window.Show();
            Dispatcher.UIThread.RunJobs();
            factory.FloatDockable(vm.Immediate);
            Dispatcher.UIThread.RunJobs();

            var floating = ((IRootDock)vm.Layout).Windows.Should().ContainSingle().Subject;
            var host = floating.Host.Should().BeAssignableTo<HostWindow>().Subject;
            host.IsVisible.Should().BeTrue();
            host.Owner.Should().BeSameAs(window);
            host.Title.Should().Be(vm.Immediate.Title);
            host.GetVisualDescendants().OfType<ImmediateToolView>().Should().ContainSingle();
            vm.GetToolWindows().Single(t => t.Name == "Immediate").Visible.Should().BeTrue();
            host.GetVisualDescendants().OfType<Button>()
                .Single(b => b.Name == "PART_MaximizeRestoreButton").IsVisible.Should().BeTrue();

            host.Close();
            Dispatcher.UIThread.RunJobs();
            factory.FindRoot(vm.Immediate).Should().BeSameAs(vm.Layout);
            window.GetVisualDescendants().OfType<ImmediateToolView>().Should().ContainSingle();
            vm.GetToolWindows().Single(t => t.Name == "Immediate").Visible.Should().BeTrue();
        }
        finally
        {
            foreach (var floating in ((IRootDock)vm.Layout).Windows?.ToArray() ?? [])
                (floating.Host as Window)?.Close();
            window.Close();
            Application.Current.DataTemplates.Remove(locator);
        }
    }
    [AvaloniaFact]
    public Task Floating_title_close_hides_tool_and_View_returns_it_docked() => WithWorkspace((vm, factory, window, _) =>
    {
        factory.FloatDockable(vm.Immediate);
        Dispatcher.UIThread.RunJobs();
        var host = FloatingHost(vm);
        var close = host.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "PART_CloseButton");
        Action click = () =>
        {
            ((IInvokeProvider)new ButtonAutomationPeer(close)).Invoke();
            Dispatcher.UIThread.RunJobs();
        };
        click.Should().NotThrow();
        Dispatcher.UIThread.RunJobs();
        vm.GetToolWindows().Single(t => t.Name == "Immediate").Visible.Should().BeFalse();
        window.GetVisualDescendants().OfType<ImmediateToolView>().Should().BeEmpty();
        vm.OpenImmediateTool();
        Dispatcher.UIThread.RunJobs();
        factory.FindRoot(vm.Immediate).Should().BeSameAs(vm.Layout);
        window.GetVisualDescendants().OfType<ImmediateToolView>().Should().ContainSingle();
    });

    [AvaloniaFact]
    public Task Float_return_cycles_preserve_docked_proportion() => WithWorkspace((vm, factory, _, _) =>
    {
        var before = factory.CaptureManifest(vm.Layout).Tools.Single(t => t.Key == "immediate").Proportion;
        for (var cycle = 0; cycle < 4; cycle++)
        {
            factory.FloatDockable(vm.Immediate);
            Dispatcher.UIThread.RunJobs();
            FloatingHost(vm).Close();
            Dispatcher.UIThread.RunJobs();
            factory.CaptureManifest(vm.Layout).Tools.Single(t => t.Key == "immediate").Proportion.Should().Be(before);
        }
    });

    [AvaloniaTheory]
    [InlineData(1.0)]
    [InlineData(1.5)]
    public Task Float_opens_at_pane_size_with_usable_minimum_inside_owner_screen(double scaling) =>
        WithWorkspace((vm, factory, window, composition) =>
        {
            ((IDockable)vm.Immediate.Owner!).GetVisibleBounds(out _, out _, out var width, out var height);
            factory.FloatDockable(vm.Immediate);
            Dispatcher.UIThread.RunJobs();
            var host = FloatingHost(vm);
            host.Width.Should().BeGreaterThanOrEqualTo(Math.Max(320, width));
            host.Height.Should().BeGreaterThanOrEqualTo(Math.Max(200, height));
            var screen = window.Screens.ScreenFromWindow(window)!;
            screen.WorkingArea.Contains(new PixelRect(host.Position,
                PixelSize.FromSize(host.ClientSize, window.RenderScaling))).Should().BeTrue();
        }, scaling);

    [AvaloniaFact]
    public Task Debounced_save_keeps_floating_tool_out_of_shared_profile() => WithWorkspace((vm, factory, _, _) =>
    {
        factory.FloatDockable(vm.Immediate);
        vm.ScheduleLayoutSave();
        // Hold the dispatcher past the 400 ms debounce, as in the #6546 probe.
        Thread.Sleep(600);
        Dispatcher.UIThread.RunJobs();

        var path = Path.Combine(layoutDirectory.FullName, "dock-layout.json");
        LayoutManifest? savedLayout = null;
        SpinWait.SpinUntil(() =>
        {
            if (!File.Exists(path)) return false;
            // Setup may already have saved a docked layout. Allow the atomic replacement while reading it.
            using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            using var reader = new StreamReader(stream);
            savedLayout = LayoutManifestJson.Deserialize(reader.ReadToEnd());
            return savedLayout?.Floating.Count > 0;
        }, TimeSpan.FromSeconds(5)).Should().BeTrue("the debounced save should write the floating layout to the test's file");
        savedLayout!.Floating.Should().ContainSingle().Subject.Tools.Should().Equal("immediate");

        var sharedPath = UserDataPath.For("dock-layout.json");
        var sharedLayout = File.Exists(sharedPath) ? LayoutManifestJson.Deserialize(File.ReadAllText(sharedPath)) : null;
        (sharedLayout?.Floating ?? []).Should().BeEmpty();
    }, scaling: 1.5);

    [AvaloniaFact]
    public Task Floating_title_follows_language_switch() => WithWorkspace((vm, factory, _, composition) =>
    {
        var strings = composition.LocalizationService;
        var original = strings.ActiveLanguage;
        try
        {
            strings.Apply("en");
            factory.FloatDockable(vm.Immediate);
            Dispatcher.UIThread.RunJobs();
            var host = FloatingHost(vm);
            var english = host.Title;
            strings.Apply("fr");
            Dispatcher.UIThread.RunJobs();
            vm.Immediate.Title.Should().NotBe(english);
            host.Title.Should().Be(vm.Immediate.Title);
        }
        finally { strings.Apply(original); }
    });

    [AvaloniaFact]
    public Task Floating_title_follows_active_tab() => WithWorkspace((vm, factory, _, _) =>
    {
        vm.OpenLocalsTool();
        factory.MoveDockable((IDock)vm.Locals.Owner!, (IDock)vm.Immediate.Owner!, vm.Locals, vm.Immediate);
        factory.FloatAllDockables(vm.Immediate);
        Dispatcher.UIThread.RunJobs();
        var host = FloatingHost(vm);
        var dock = (IDock)vm.Immediate.Owner!;
        dock.ActiveDockable = vm.Immediate;
        Dispatcher.UIThread.RunJobs();
        host.Title.Should().Be(vm.Immediate.Title);
        dock.ActiveDockable = vm.Locals;
        Dispatcher.UIThread.RunJobs();
        host.Title.Should().Be(vm.Locals.Title);
    });

    [AvaloniaFact]
    public Task Floating_tab_group_returns_together_to_its_old_slot() => WithWorkspace((vm, factory, _, _) =>
    {
        vm.OpenLocalsTool();
        factory.MoveDockable((IDock)vm.Locals.Owner!, (IDock)vm.Immediate.Owner!, vm.Locals, vm.Immediate);
        var oldDock = (IDock)vm.Immediate.Owner!;
        var oldParent = (IDock)oldDock.Owner!;
        var oldIndex = oldParent.VisibleDockables!.IndexOf(oldDock);
        factory.FloatDockable(oldDock);
        Dispatcher.UIThread.RunJobs();
        FloatingHost(vm).Close();
        Dispatcher.UIThread.RunJobs();
        vm.Immediate.Owner.Should().BeSameAs(vm.Locals.Owner);
        oldParent.VisibleDockables![oldIndex].Should().BeSameAs(vm.Immediate.Owner);
        ((IDock)vm.Immediate.Owner!).VisibleDockables.Should().Equal(vm.Immediate, vm.Locals);
    });

    public static System.Collections.Generic.IEnumerable<object[]> ReturnCycles =>
        Enumerable.Range(0, 20).Select(index => new object[] { index });

    [AvaloniaTheory]
    [MemberData(nameof(ReturnCycles))]
    public Task Three_floating_tabs_return_in_saved_order(int cycle) =>
        CheckThreeTabReturn(cycle, restore: false);

    [AvaloniaTheory]
    [MemberData(nameof(ReturnCycles))]
    public Task Three_restored_floating_tabs_return_in_saved_order(int cycle) =>
        CheckThreeTabReturn(cycle, restore: true);

    private async Task CheckThreeTabReturn(int cycle, bool restore)
    {
        await using var restoredOwned = new RealComposition();
        await WithWorkspace((vm, factory, window, _) =>
        {
            vm.OpenLocalsTool();
            vm.OpenWatchesTool();
            var home = (IDock)vm.Immediate.Owner!;
            factory.MoveDockable((IDock)vm.Locals.Owner!, home, vm.Locals, vm.Immediate);
            factory.MoveDockable((IDock)vm.Watches.Owner!, home, vm.Watches, vm.Immediate);
            // Reverse registration order so returning by the tool registry cannot pass by chance.
            home.VisibleDockables!.Remove(vm.Immediate);
            home.VisibleDockables.Remove(vm.Locals);
            home.VisibleDockables.Add(vm.Locals);
            home.VisibleDockables.Add(vm.Immediate);
            home.VisibleDockables.Should().Equal(vm.Watches, vm.Locals, vm.Immediate);
            home.ActiveDockable = home.VisibleDockables[cycle % 3];
            factory.FloatAllDockables(vm.Immediate);
            Dispatcher.UIThread.RunJobs();
            var layout = (IRootDock)vm.Layout;
            if (restore)
            {
                var manifest = LayoutManifestJson.Deserialize(LayoutManifestJson.Serialize(factory.CaptureManifest(layout)))!;
                FloatingHost(vm).Close();
                vm = Root(restoredOwned);
                factory = GetFactory(vm);
                layout = factory.ApplyLayout(manifest);
                factory.InitLayout(layout);
                ((DockControl)window.Content!).Layout = layout;
                Dispatcher.UIThread.RunJobs();
                layout.ShowWindows.Execute(null);
                Dispatcher.UIThread.RunJobs();
            }
            try
            {
                ((IDock)vm.Immediate.Owner!).VisibleDockables.Should().Equal(vm.Watches, vm.Locals, vm.Immediate);
                ((Window)layout.Windows!.Single().Host!).Close();
                Dispatcher.UIThread.RunJobs();
                factory.FindRoot(vm.Immediate).Should().BeSameAs(layout);
                vm.Locals.Owner.Should().BeSameAs(vm.Immediate.Owner);
                vm.Watches.Owner.Should().BeSameAs(vm.Immediate.Owner);
                ((IDock)vm.Immediate.Owner!).VisibleDockables.Should().Equal(vm.Watches, vm.Locals, vm.Immediate);
            }
            finally
            {
                foreach (var floating in layout.Windows?.ToArray() ?? []) (floating.Host as Window)?.Close();
            }
        });
    }

    [AvaloniaTheory]
    [InlineData(WindowState.Normal, 1.0)]
    [InlineData(WindowState.Normal, 1.5)]
    [InlineData(WindowState.Maximized, 1.0)]
    public async Task Floating_manifest_restores_tabs_active_bounds_and_home(WindowState state, double scaling)
    {
        await using var restoredOwned = new RealComposition();
        await WithWorkspace((vm, factory, window, _) =>
        {
            vm.OpenLocalsTool();
            factory.MoveDockable((IDock)vm.Locals.Owner!, (IDock)vm.Immediate.Owner!, vm.Locals, vm.Immediate);
            factory.FloatAllDockables(vm.Immediate);
            Dispatcher.UIThread.RunJobs();
            var host = FloatingHost(vm);
            host.SetRenderScaling(scaling);
            host.Position = new PixelPoint((int)(100 * scaling), (int)(120 * scaling));
            host.Width = 700;
            host.Height = 220;
            ((IDock)vm.Immediate.Owner!).ActiveDockable = vm.Locals;
            Dispatcher.UIThread.RunJobs();
            host.WindowState = state;
            Dispatcher.UIThread.RunJobs();
            var json = LayoutManifestJson.Serialize(factory.CaptureManifest(vm.Layout));
            using var document = JsonDocument.Parse(json);
            document.RootElement.GetProperty("floating").GetArrayLength().Should().Be(1);
            host.Close();
            var restoredVm = Root(restoredOwned);
            var restoredFactory = GetFactory(restoredVm);
            var restored = restoredFactory.ApplyLayout(LayoutManifestJson.Deserialize(json)!);
            restoredFactory.InitLayout(restored);
            ((DockControl)window.Content!).Layout = restored;
            Dispatcher.UIThread.RunJobs();
            restored.ShowWindows.Execute(null);
            Dispatcher.UIThread.RunJobs();
            try
            {
                var floating = restored.Windows.Should().ContainSingle().Subject;
                var restoredHost = (HostWindow)floating.Host!;
                restoredHost.Owner.Should().BeSameAs(window);
                ((IDock)restoredVm.Immediate.Owner!).VisibleDockables.Should().Equal(restoredVm.Immediate, restoredVm.Locals);
                ((IDock)restoredVm.Immediate.Owner!).ActiveDockable.Should().BeSameAs(restoredVm.Locals);
                restoredHost.WindowState.Should().Be(state);
                restoredHost.WindowState = WindowState.Normal;
                Dispatcher.UIThread.RunJobs();
                restoredHost.Position.Should().Be(new PixelPoint(100, 120));
                restoredHost.Width.Should().Be(700);
                restoredHost.Height.Should().Be(220);
                restoredHost.WindowState.Should().Be(WindowState.Normal);
                restoredHost.Close();
                restoredFactory.FindRoot(restoredVm.Immediate).Should().BeSameAs(restored);
                restoredVm.Immediate.Owner.Should().BeSameAs(restoredVm.Locals.Owner);
                restoredFactory.CaptureManifest(restored).Tools.Single(t => t.Key == "immediate").Region.Should().Be(DockRegion.Bottom);
            }
            finally
            {
                foreach (var floating in restored.Windows?.ToArray() ?? []) (floating.Host as Window)?.Close();
            }
        });
    }

    [AvaloniaFact]
    public Task Offscreen_floating_manifest_uses_owner_screen_and_skips_unknown_tools() => WithWorkspace((vm, factory, window, _) =>
    {
        var manifest = LayoutManifestJson.Deserialize("""
            {"version":2,"leftProportion":0.06,"rightProportion":0.2,
             "tools":[{"key":"immediate","open":true,"region":"bottom","order":0}],
             "floating":[{"tools":["gone","immediate"],"activeTool":"gone","x":90000,"y":90000,
                           "width":700,"height":220,"state":"normal"},
                          {"tools":["gone"],"x":0,"y":0,"width":700,"height":220,"state":"normal"}]}
            """)!;
        var restored = factory.ApplyLayout(manifest);
        factory.InitLayout(restored);
        ((DockControl)window.Content!).Layout = restored;
        Dispatcher.UIThread.RunJobs();
        restored.ShowWindows.Execute(null);
        Dispatcher.UIThread.RunJobs();
        try
        {
            var host = (HostWindow)restored.Windows.Should().ContainSingle().Subject.Host!;
            host.Owner.Should().BeSameAs(window);
            var screen = window.Screens.ScreenFromWindow(window)!;
            screen.WorkingArea.Contains(new PixelRect(host.Position,
                PixelSize.FromSize(host.FrameSize ?? host.ClientSize, host.RenderScaling))).Should().BeTrue($"position {host.Position}, frame {host.FrameSize}, client {host.ClientSize}, area {screen.WorkingArea}");
            ((IDock)vm.Immediate.Owner!).ActiveDockable.Should().BeSameAs(vm.Immediate);
        }
        finally
        {
            foreach (var floating in restored.Windows?.ToArray() ?? []) (floating.Host as Window)?.Close();
        }
    });

    [AvaloniaFact]
    public Task Legacy_manifest_without_floating_keeps_tools_docked() => WithWorkspace((vm, factory, window, _) =>
    {
        var json = LayoutManifestJson.Serialize(factory.CaptureManifest(vm.Layout));
        var node = System.Text.Json.Nodes.JsonNode.Parse(json)!;
        node.AsObject().Remove("floating");
        var restored = factory.ApplyLayout(LayoutManifestJson.Deserialize(node.ToJsonString())!);
        factory.InitLayout(restored);
        ((DockControl)window.Content!).Layout = restored;
        restored.Windows.Should().BeNullOrEmpty();
        factory.FindRoot(vm.Immediate).Should().BeSameAs(restored);
        factory.CaptureManifest(restored).Tools.Single(t => t.Key == "immediate").Open.Should().BeTrue();
    });

    [AvaloniaTheory]
    [InlineData(1.0)]
    [InlineData(1.5)]
    public Task Floating_placement_clamps_the_frame_at_right_edge(double scaling) => WithWorkspace((vm, factory, window, _) =>
    {
        factory.FloatDockable(vm.Immediate);
        Dispatcher.UIThread.RunJobs();
        var host = FloatingHost(vm);
        host.SetRenderScaling(scaling);
        var area = window.Screens.ScreenFromWindow(window)!.WorkingArea;
        host.Width = 700;
        host.Height = 220;
        host.Position = new PixelPoint(area.Right - (int)(700 * host.RenderScaling), area.Y);
        // Headless has no native frame. Supply the border reported by a decorated platform window.
        var clamp = host.GetType().GetMethod("ClampToScreen", BindingFlags.Instance | BindingFlags.NonPublic);
        clamp.Should().NotBeNull();
        clamp!.Invoke(host, [window, (Size?)new Size(host.ClientSize.Width + 14, host.ClientSize.Height + 30)]);
        (host.Position.X + (int)Math.Ceiling((host.Width + 14) * host.RenderScaling)).Should().BeLessThanOrEqualTo(area.Right);
    }, scaling);

    private static MainViewViewModel.DockFactory GetFactory(MainViewViewModel vm) =>
        (MainViewViewModel.DockFactory)typeof(MainViewViewModel)
            .GetField("dockFactory", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(vm)!;

    [AvaloniaTheory]
    [InlineData("DockControl", "Host", "Dock host", "Dock-Host")]
    [InlineData("RootDockControl", "Root", "Root dock", "Stammdock")]
    [InlineData("PinnedDockControl", "PinnedHost", "Pinned dock host", "Host für angeheftete Fenster")]
    [InlineData("ToolPinnedControl", "PinnedToolTabs", "Pinned tool tabs", "Angeheftete Werkzeugregisterkarten")]
    [InlineData("DockCommandBarHost", "CommandBars", "Dock command bars", "Dock-Befehlsleisten")]
    [InlineData("DockSelectorOverlay", "DocumentsSelector", "Documents selector", "Dokumentauswahl")]
    public Task Dock_parts_have_localized_names_in_main_and_floating_windows(
        string className, string key, string english, string german) => WithWorkspace((vm, factory, window, _) =>
    {
        var localization = Substitute.For<ILocalizationService>();
        var resourceKey = "Str.Dock." + key;
        var resources = Application.Current!.Resources;
        var hadResource = resources.TryGetValue(resourceKey, out var original);
        try
        {
            factory.FloatDockable(vm.Immediate);
            Dispatcher.UIThread.RunJobs();
            foreach (var expected in new[] { german, english })
            {
                localization.GetString(resourceKey).Returns(expected);
                resources[resourceKey] = localization.GetString(resourceKey);
                Dispatcher.UIThread.RunJobs();
                foreach (var host in new Window[] { FloatingHost(vm), window })
                {
                    var parts = host.GetVisualDescendants().OfType<Control>()
                        .Where(c => c.GetType().Name == className).ToArray();
                    parts.Should().HaveCount(className == "ToolPinnedControl" ? 4 : 1);
                    foreach (var part in parts)
                        ControlAutomationPeer.CreatePeerForElement(part)!.GetName().Should().Be(expected);

                    var nodes = Flatten(UiAutomationDriver.Dump(host, "Window", 40, false))
                        .Where(n => n.ClassName == className).ToArray();
                    nodes.Should().HaveCount(parts.Length);
                    foreach (var node in nodes)
                    {
                        (node.Label ?? node.Name).Should().Be(expected);
                        var segment = className switch
                        {
                            "DockCommandBarHost" => "ToolBar[PART_CommandBarHost]",
                            "DockSelectorOverlay" => "List[PART_SelectorOverlay]",
                            "ToolPinnedControl" => $"Tab[#{Array.IndexOf(nodes, node)}]",
                            "DockControl" when host == window => "Pane[DockControl]",
                            _ => $"Pane[{english}]",
                        };
                        node.Path.Should().EndWith("/" + segment);
                        UiAutomationDriver.Resolve(host, node.Path).control.Should().NotBeNull();
                    }
                }
            }
        }
        finally
        {
            if (hadResource) resources[resourceKey] = original;
            else resources.Remove(resourceKey);
        }
    }, mainView: true);

    [AvaloniaFact]
    public Task Main_view_dock_host_follows_the_active_language() => WithWorkspace((_, _, window, _) =>
    {
        var dock = window.GetVisualDescendants().OfType<DockControl>().Single();
        window.Resources["Str.Dock.Host"] = "Dock-Host";
        Dispatcher.UIThread.RunJobs();
        ControlAutomationPeer.CreatePeerForElement(dock)!.GetName().Should().Be("Dock-Host");
        window.Resources["Str.Dock.Host"] = "Dock host";
        Dispatcher.UIThread.RunJobs();
        ControlAutomationPeer.CreatePeerForElement(dock)!.GetName().Should().Be("Dock host");
    }, mainView: true);

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public Task German_dock_paths_keep_the_English_segments(bool floating) => WithWorkspace((vm, factory, window, _) =>
    {
        window.Resources["Str.Dock.Root"] = "Stammdock";
        window.Resources["Str.Dock.PinnedHost"] = "Host für angeheftete Fenster";
        Window host = window;
        if (floating)
        {
            factory.FloatDockable(vm.Immediate);
            Dispatcher.UIThread.RunJobs();
            host = FloatingHost(vm);
        }
        host.Resources["Str.Dock.Host"] = "Dock-Host";
        host.Resources["Str.Dock.Root"] = "Stammdock";
        host.Resources["Str.Dock.PinnedHost"] = "Host für angeheftete Fenster";
        Dispatcher.UIThread.RunJobs();
        var dock = host.GetVisualDescendants().OfType<DockControl>().Single();
        var root = dock.GetVisualDescendants().OfType<RootDockControl>().Single();
        var pinned = root.GetVisualDescendants().OfType<PinnedDockControl>().Single();
        var dockPath = UiAutomationDriver.PathWithin(host, "Window", dock)!;
        dockPath.Should().EndWith(floating ? "/Pane[Dock host]" : "/Pane[DockControl]");
        var rootPath = dockPath + "/Pane[Root dock]";
        var resolved = UiAutomationDriver.Resolve(host, rootPath);
        resolved.error.Should().BeNull();
        resolved.control.Should().BeSameAs(root);
        var pinnedPath = rootPath + "/Pane[Pinned dock host]";
        UiAutomationDriver.Resolve(host, pinnedPath).control.Should().BeSameAs(pinned);
        ControlAutomationPeer.CreatePeerForElement(root)!.GetName().Should().Be("Stammdock");
        ControlAutomationPeer.CreatePeerForElement(pinned)!.GetName().Should().Be("Host für angeheftete Fenster");
    }, mainView: true);

    private static System.Collections.Generic.IEnumerable<UiNode> Flatten(UiNode node) =>
        node.Children.SelectMany(Flatten).Prepend(node);

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Auto_ignores_floating_tools(bool runningForm) => WithWorkspace((vm, factory, window, _) =>
    {
        var form = new Window { Title = "Form1" };
        try
        {
            if (runningForm) form.Show();
            factory.FloatDockable(vm.Immediate);
            Dispatcher.UIThread.RunJobs();
            var host = FloatingHost(vm);
            HexIDE.IDE.ForegroundWindow.Pick("auto", window, [window, form, host]).Window.Should()
                .BeSameAs(runningForm ? form : window);
        }
        finally { form.Close(); }
    });

    [AvaloniaFact]
    public Task Floating_tool_is_named_and_listed_and_real_dialog_still_wins() => WithWorkspace((vm, factory, window, composition) =>
    {
        factory.FloatDockable(vm.Immediate);
        Dispatcher.UIThread.RunJobs();
        var host = FloatingHost(vm);
        HexIDE.IDE.ForegroundWindow.Pick(host.Title, window, [window, host]).Window.Should().BeSameAs(host);
        HexIDE.IDE.ForegroundWindow.Pick("Nope", window, [window, host]).Error.Should().Contain($"\"{host.Title}\"");
        var dialog = new Window { Title = host.Title };
        try
        {
            _ = dialog.ShowDialog(window);
            HexIDE.IDE.ForegroundWindow.Pick("auto", window, [window, dialog, host]).Window.Should().BeSameAs(dialog);
        }
        finally { dialog.Close(); }
    });

    [AvaloniaFact]
    public Task Forced_shutdown_preserves_floating_tool_and_closes_dialog() => WithWorkspace((vm, factory, window, _) =>
    {
        factory.FloatDockable(vm.Immediate);
        Dispatcher.UIThread.RunJobs();
        var host = FloatingHost(vm);
        var dialog = new Window { Title = "Find" };
        dialog.Show(window);
        var app = Application.Current!;
        var field = typeof(Application).GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
            .Single(f => f.FieldType == typeof(Avalonia.Controls.ApplicationLifetimes.IApplicationLifetime));
        var previous = field.GetValue(app);
        var force = Static.ForceCloseWithoutPrompt;
        var lifetime = Substitute.For<Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime>();
        lifetime.MainWindow.Returns(window);
        lifetime.Windows.Returns(new[] { window, host, dialog });
        var runner = Substitute.For<HexIDE.IDE.IProjectRunnerService>();
        using var context = new HexIDE.Desktop.Server.IdeContext(null!, null!, Substitute.For<HexIDE.Lsp.ILspClient>(),
            null!, runner, null!, null!, null!, null!, null!, vm, null!, null!, null!, null!, null!, null!, null!, null!);
        try
        {
            field.SetValue(app, lifetime);
            var result = HexIDE.Desktop.Server.IdeShutdown.Prepare(context, force: true);
            host.IsVisible.Should().BeTrue();
            factory.FindRoot(vm.Immediate).Should().NotBeSameAs(vm.Layout);
            dialog.IsVisible.Should().BeFalse();
            result.DialogsClosed.Should().Be(1);
        }
        finally
        {
            field.SetValue(app, previous);
            Static.ForceCloseWithoutPrompt = force;
            dialog.Close();
        }
    });

    [AvaloniaFact]
    public Task Stale_ide_path_names_the_floating_window_to_dump() => WithWorkspace((vm, factory, window, _) =>
    {
        static System.Collections.Generic.IEnumerable<HexIDE.Automation.UiNode> Flatten(HexIDE.Automation.UiNode node) =>
            node.Children.SelectMany(Flatten).Prepend(node);
        var path = Flatten(HexIDE.Automation.UiAutomationDriver.Dump(window, "Window", 30, interactiveOnly: false))
            .First(n => n.DataContextType == nameof(ImmediateToolViewModel)).Path;
        HexIDE.IDE.ForegroundWindow.Resolve(path, "ide", window, window, window.Title!).Control.Should().NotBeNull();
        factory.FloatDockable(vm.Immediate);
        Dispatcher.UIThread.RunJobs();
        var host = FloatingHost(vm);
        var app = Application.Current!;
        var field = typeof(Application).GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
            .Single(f => f.FieldType == typeof(Avalonia.Controls.ApplicationLifetimes.IApplicationLifetime));
        var previous = field.GetValue(app);
        var lifetime = Substitute.For<Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime>();
        lifetime.MainWindow.Returns(window);
        lifetime.Windows.Returns(new[] { window, host });
        try
        {
            field.SetValue(app, lifetime);
            var result = HexIDE.IDE.ForegroundWindow.Resolve(path, "ide", window, window, window.Title!);
            result.Control.Should().BeNull();
            result.Error.Should().Contain("floating").And.Contain($"window: \"{host.Title}\"").And.Contain("dump_visual_tree");
            var fresh = Flatten(HexIDE.Automation.UiAutomationDriver.Dump(host, "Window", 30, interactiveOnly: false))
                .First(n => n.DataContextType == nameof(ImmediateToolViewModel)).Path;
            HexIDE.IDE.ForegroundWindow.Resolve(fresh, host.Title, host, window, host.Title!).Control.Should().NotBeNull();
            HexIDE.IDE.ForegroundWindow.Resolve("", "ide", window, window, window.Title!).Error.Should().NotContain("floating");
            HexIDE.IDE.ForegroundWindow.Resolve("Immediate/x", "ide", window, window, window.Title!).Error.Should().NotContain("floating");
        }
        finally { field.SetValue(app, previous); }
    });

    [AvaloniaFact]
    public Task Floating_tool_key_survives_German_and_lists_its_title() => WithWorkspace((vm, factory, window, composition) =>
    {
        var strings = composition.LocalizationService;
        var original = strings.ActiveLanguage;
        try
        {
            strings.Apply("de");
            factory.FloatDockable(vm.Immediate);
            Dispatcher.UIThread.RunJobs();
            var host = FloatingHost(vm);
            HexIDE.IDE.ForegroundWindow.Pick("immediate", window, [window, host]).Window.Should().BeSameAs(host);
            HexIDE.IDE.ForegroundWindow.Pick("Nope", window, [window, host]).Error.Should()
                .Contain("tool keys: immediate").And.Contain(host.Title!);
        }
        finally { strings.Apply(original); }
    });

    [AvaloniaFact]
    public Task Unrelated_floating_tool_is_not_blamed_for_a_German_path_failure() => WithWorkspace((vm, factory, window, composition) =>
    {
        factory.FloatDockable(vm.Immediate);
        Dispatcher.UIThread.RunJobs();
        var host = FloatingHost(vm);
        var app = Application.Current!;
        var field = typeof(Application).GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
            .Single(f => f.FieldType == typeof(Avalonia.Controls.ApplicationLifetimes.IApplicationLifetime));
        var previous = field.GetValue(app);
        var language = composition.LocalizationService.ActiveLanguage;
        var lifetime = Substitute.For<Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime>();
        lifetime.MainWindow.Returns(window);
        lifetime.Windows.Returns(new[] { window, host });
        try
        {
            composition.LocalizationService.Apply("de");
            field.SetValue(app, lifetime);
            var result = HexIDE.IDE.ForegroundWindow.Resolve("Window/TitleBar[Locals]", "ide", window, window, window.Title!);
            result.Error.Should().NotContain("Tools are floating").And.Contain("Names follow the IDE language (de)")
                .And.Contain("Tool.locals").And.Contain("Tool.properties").And.Contain("Tool.project");
        }
        finally { field.SetValue(app, previous); composition.LocalizationService.Apply(language); }
    });

    [AvaloniaFact]
    public Task Floating_menu_Dock_returns_to_original_tab_and_proportion() => WithWorkspace((vm, factory, _, _) =>
    {
        var home = (IDock)vm.Immediate.Owner!;
        var index = home.VisibleDockables!.IndexOf(vm.Immediate);
        var proportion = home.Proportion;
        factory.FloatDockable(vm.Immediate);
        Dispatcher.UIThread.RunJobs();
        var host = FloatingHost(vm);
        var chrome = host.GetVisualDescendants().OfType<ToolChromeControl>().Single();
        chrome.ToolFlyout!.ShowAt(chrome);
        Dispatcher.UIThread.RunJobs();
        var dock = ((MenuFlyout)chrome.ToolFlyout).Items.OfType<MenuItem>()
            .Single(m => Equals(m.Header, Application.Current!.FindResource("ToolChromeControlDockString")));
        dock.IsVisible.Should().BeTrue();
        dock.IsEnabled.Should().BeTrue();
        dock.Command!.Execute(dock.CommandParameter);
        Dispatcher.UIThread.RunJobs();
        vm.Immediate.Owner.Should().BeSameAs(home);
        home.VisibleDockables.IndexOf(vm.Immediate).Should().Be(index);
        home.Proportion.Should().BeApproximately(proportion, 0.001);
        host.IsVisible.Should().BeFalse();
    });

    [AvaloniaFact]
    public Task Floating_menu_has_no_enabled_Float() => WithWorkspace((vm, factory, _, _) =>
    {
        factory.FloatDockable(vm.Immediate);
        Dispatcher.UIThread.RunJobs();
        var chrome = FloatingHost(vm).GetVisualDescendants().OfType<ToolChromeControl>().Single();
        chrome.ToolFlyout!.ShowAt(chrome);
        Dispatcher.UIThread.RunJobs();
        ((MenuFlyout)chrome.ToolFlyout).Items.OfType<MenuItem>().Should().NotContain(m =>
            Equals(m.Header, Application.Current!.FindResource("ToolChromeControlFloatString")) && m.IsVisible && m.IsEnabled);
        chrome.ToolFlyout.Hide();
    });

    [AvaloniaFact]
    public Task Floating_title_double_click_docks_through_pointer_route_at_150_percent() => WithWorkspace((vm, factory, _, _) =>
    {
        var home = vm.Immediate.Owner;
        factory.FloatDockable(vm.Immediate);
        Dispatcher.UIThread.RunJobs();
        var host = FloatingHost(vm);
        host.SetRenderScaling(1.5);
        var title = host.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "PART_Title");
        var point = title.TranslatePoint(new Point(3, title.Bounds.Height / 2), host)!.Value;
        host.MouseDown(point, Avalonia.Input.MouseButton.Left);
        host.MouseUp(point, Avalonia.Input.MouseButton.Left);
        host.MouseDown(point, Avalonia.Input.MouseButton.Left);
        // Headless pumps the posted docking action before returning from the second press.
        if (host.IsVisible) host.MouseUp(point, Avalonia.Input.MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        vm.Immediate.Owner.Should().BeSameAs(home);
        host.IsVisible.Should().BeFalse();
    }, scaling: 1.5);

    [AvaloniaFact]
    public Task Floating_title_background_tracks_active_and_inactive_theme_resources() => WithWorkspace((vm, factory, window, _) =>
    {
        factory.FloatDockable(vm.Immediate);
        Dispatcher.UIThread.RunJobs();
        var host = FloatingHost(vm);
        var grip = host.GetVisualDescendants().OfType<Grid>().Single(b => b.Name == "PART_Grip");
        // The caption glyphs follow the bar, as the title does, whatever Dock thinks is active.
        var title = host.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "PART_Title");
        var close = host.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Single(p => p.Name == "PART_ClosePath");
        var active = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Colors.Red);
        var inactive = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Colors.Green);
        host.Resources["ActiveTitleBarBrush"] = active;
        host.Resources["DockTitleBarBrush"] = inactive;
        host.Activate();
        Dispatcher.UIThread.RunJobs();
        host.IsActive.Should().BeTrue();
        grip.Background.Should().BeSameAs(active);
        close.Fill.Should().BeSameAs(title.Foreground, "the active caption's glyphs");
        window.Activate();
        // Headless windows do not deactivate peers; deliver the platform's deactivation callback.
        typeof(WindowBase).GetMethod("HandleDeactivated", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(host, null);
        Dispatcher.UIThread.RunJobs();
        host.IsActive.Should().BeFalse();
        grip.Background.Should().BeSameAs(inactive);
        close.Fill.Should().BeSameAs(title.Foreground, "the inactive caption's glyphs");
    });

    private static HostWindow FloatingHost(MainViewViewModel vm) =>
        (HostWindow)((IRootDock)vm.Layout).Windows!.Single().Host!;

    private async Task WithWorkspace(Action<MainViewViewModel, MainViewViewModel.DockFactory, Window, DISetup> check,
        double scaling = 1, bool mainView = false)
    {
        await using var owned = new RealComposition();
        var vm = Root(owned);
        vm.ResetWindowLayout();
        var factory = (MainViewViewModel.DockFactory)typeof(MainViewViewModel)
            .GetField("dockFactory", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(vm)!;
        var locator = new Avalonia.Controls.Templates.FuncDataTemplate<ImmediateToolViewModel>((_, _) => new ImmediateToolView());
        Application.Current!.DataTemplates.Add(locator);
        var window = new Window
        {
            Content = mainView ? new MainView { DataContext = vm } : new DockControl { Name = "DockControl", Layout = vm.Layout },
            Width = 1000, Height = 700,
        };
        window.SetRenderScaling(scaling);
        try
        {
            vm.OpenImmediateTool();
            window.Show();
            Dispatcher.UIThread.RunJobs();
            check(vm, factory, window, owned.Composition);
        }
        finally
        {
            foreach (var floating in ((IRootDock)vm.Layout).Windows?.ToArray() ?? [])
                (floating.Host as Window)?.Close();
            window.Close();
            Application.Current.DataTemplates.Remove(locator);
        }
    }

}
