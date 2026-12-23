using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Text.Json;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Data.Core;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Labs.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Forms.Views;
using HexIDE.Integration.Tests.Automation;
using HexIDE.Keymaps;
using Avalonia.LogicalTree;
using HexIDE.Addins;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Menus;
using HexIDE.Localization;
using HexIDE.Automation;
using HexIDE.Projects;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Utils;

namespace HexIDE.Integration.Tests.Views;

public class MenuRendererTests
{
    [AvaloniaTheory]
    [InlineData("run", "run.startwith", "OpenStartOnceWithCommand", Key.F5, RawInputModifiers.Alt, PhysicalKey.F5)]
    [InlineData("file", "file.makewith", "OpenMakeWithCommand", Key.F8, RawInputModifiers.Alt, PhysicalKey.F8)]
    public async Task Submenu_shortcut_opens_both_menus_and_focuses_the_first_item(
        string topId, string submenuId, string commandName, Key key, RawInputModifiers modifiers, PhysicalKey physicalKey)
    {
        await using var owned = new RealComposition();
        var setup = owned.Composition;
        var project = new ProjectDefinition(VBProjectType.EXE, "ShortcutProject");
        setup.ProjectManager.AddProject(project);
        var toolchain = Substitute.For<IProjectToolchain>();
        toolchain.Id.Returns("shortcut-test");
        toolchain.CaptionKey.Returns("Str.MakeProject.RunnerToolchainCaption");
        toolchain.Availability.Returns(ToolchainAvailability.Installed);
        toolchain.CanStartWhatItMade.Returns(true);
        var origin = HexIDE.Desktop.BasicProviderComposition.Origin;
        var toolchains = setup.ContributedProjects.Toolchains;
        using var registration = toolchains.Register(toolchain, Vb6ProjectType.Id, origin, origin.Id);
        var view = new MainView { DataContext = setup.Root, Focusable = true };
        var host = new Window { Content = view, Width = 1200, Height = 800 };
        var menu = view.GetLogicalDescendants().OfType<Menu>().Single();
        var declarations = MainMenuDeclaration.Load().ToList();
        var topIndex = declarations.FindIndex(item => item.Id == topId);
        var top = (MenuItem)menu.Items[topIndex]!;
        var submenu = (MenuItem)top.Items[declarations[topIndex].Children!.ToList().FindIndex(item => item.Id == submenuId)]!;
        var command = CommandKeyMapping.Table[commandName];
        var original = CommandKeyMapping.Table.Values.ToDictionary(
            routedCommand => routedCommand, routedCommand => routedCommand.Gestures.ToArray());
        var directory = Path.Combine(Path.GetTempPath(), "HexIDE-submenu-keymap-" + Guid.NewGuid());
        try
        {
            command.Gestures.Add(new KeyGesture(key, KeyModifiers.Alt));
            host.Show();
            view.Focus().Should().BeTrue();

            host.KeyPress(key, modifiers, physicalKey, null);
            host.KeyRelease(key, modifiers, physicalKey, null);
            Dispatcher.UIThread.RunJobs();

            top.IsSubMenuOpen.Should().BeTrue();
            submenu.IsSubMenuOpen.Should().BeTrue();
            submenu.ContainerFromIndex(0).Should().BeOfType<MenuItem>().Which.IsFocused.Should().BeTrue();

            menu.Close();
            registration.Dispose();
            view.Focus().Should().BeTrue();
            command.CanExecute(null, view).Should().BeFalse();
            submenu.IsVisible.Should().BeFalse();
            host.KeyPress(key, modifiers, physicalKey, null);
            host.KeyRelease(key, modifiers, physicalKey, null);
            Dispatcher.UIThread.RunJobs();
            top.IsSubMenuOpen.Should().BeFalse();
            submenu.IsSubMenuOpen.Should().BeFalse();
        }
        finally
        {
            foreach (var (routedCommand, gestures) in original)
            {
                routedCommand.Gestures.Clear();
                foreach (var gesture in gestures) routedCommand.Gestures.Add(gesture);
            }
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
            host.Close();
            view.DataContext = null;
        }
    }

    // Guard rows, run on main and on this change alike: with the submenus empty (no toolchain), and with a toolchain that
    // isn't installed, the key reaches the editor as it does on main (#7635). A retired binding is dropped, so Delete deletes.
    [AvaloniaTheory]
    [InlineData("SelectAllCommand", "Alt+F5", Key.F5, RawInputModifiers.Alt, PhysicalKey.F5, "some code", "some code", false)]
    [InlineData("RunWithVb6Command", "Delete", Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, "ome code", "", false)]
    [InlineData("MakeWithVb6Command", "Delete", Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, "ome code", "", false)]
    [InlineData("SelectAllCommand", "Alt+F5", Key.F5, RawInputModifiers.Alt, PhysicalKey.F5, "some code", "some code", true)]
    // Bound to the submenu itself, which main doesn't have: with no choice that can run it refuses the key, and Delete
    // deletes. Make With has no row with the toolchain, since it enables one that isn't installed (#7693).
    [InlineData("OpenMakeWithCommand", "Delete", Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, "ome code", "", false)]
    [InlineData("OpenStartOnceWithCommand", "Delete", Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, "ome code", "", true)]
    [InlineData("RunWithVb6Command", "Delete", Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, "ome code", "", true)]
    [InlineData("MakeWithVb6Command", "Delete", Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, "ome code", "", true)]
    public async Task Disabled_toolchain_shortcuts_leave_editor_keys_available(
        string commandName, string gesture, Key key, RawInputModifiers modifiers, PhysicalKey physicalKey,
        string expectedText, string expectedSelection, bool uninstalledToolchain)
    {
        await using var owned = new RealComposition();
        var setup = owned.Composition;
        var window = ToolbarAutomationNameTests.ShowMainView();
        var view = (MainView)window.Content!;
        view.DataTemplates.Add(new ViewLocator());
        view.DataContext = setup.Root;
        var project = new ProjectDefinition(VBProjectType.EXE, "ShortcutProject");
        var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
        project.AddModule(module);
        setup.ProjectManager.AddProject(project);
        IDisposable? registration = null;
        if (uninstalledToolchain)
        {
            // Listed under Make With and Start Once With, and disabled there: what it builds with isn't installed.
            var toolchain = Substitute.For<IProjectToolchain>();
            toolchain.Id.Returns("not-installed");
            toolchain.CaptionKey.Returns("Str.MakeProject.RunnerToolchainCaption");
            toolchain.Availability.Returns(ToolchainAvailability.NotInstalled);
            toolchain.CanStartWhatItMade.Returns(true);
            toolchain.BuildInput.Returns(ToolchainBuildInput.ProjectInPlace);
            var origin = HexIDE.Desktop.BasicProviderComposition.Origin;
            registration = setup.ContributedProjects.Toolchains.Register(toolchain, Vb6ProjectType.Id, origin, origin.Id);
        }
        var original = CommandKeyMapping.Table.Values.ToDictionary(
            routedCommand => routedCommand, routedCommand => routedCommand.Gestures.ToArray());
        var directory = Directory.CreateTempSubdirectory("HexIDE-submenu-keymap-");
        try
        {
            var keymaps = new KeymapService(directory.FullName);
            keymaps.SaveOverrides(new Dictionary<string, string> { [commandName] = gesture });
            keymaps.Apply("Default");
            setup.EditorService.EditCode(module);
            Dispatcher.UIThread.RunJobs();
            var editor = view.GetVisualDescendants().OfType<CodeEditorView>().Single()
                .FindControl<HexIDE.Controls.TextEditing.TextEditor>("TextEditor")!;
            editor.Text = "some code";
            editor.CaretOffset = 0;
            editor.TextArea.Focus().Should().BeTrue();

            window.KeyPress(key, modifiers, physicalKey, null);
            window.KeyRelease(key, modifiers, physicalKey, null);
            Dispatcher.UIThread.RunJobs();

            editor.Text.Should().Be(expectedText);
            editor.SelectedText.Should().Be(expectedSelection);
        }
        finally
        {
            foreach (var (command, gestures) in original)
            {
                command.Gestures.Clear();
                foreach (var saved in gestures) command.Gestures.Add(saved);
            }
            directory.Delete(recursive: true);
            registration?.Dispose();
            setup.ProjectManager.UnloadAllProjects();
            window.Close();
            view.DataContext = null;
        }
    }

    // Opening the submenu by its shortcut focuses the first choice that can run, past one that can't (#7635).
    [AvaloniaFact]
    public async Task Submenu_shortcut_focuses_the_first_enabled_item_past_a_disabled_one()
    {
        await using var owned = new RealComposition();
        var setup = owned.Composition;
        setup.ProjectManager.AddProject(new ProjectDefinition(VBProjectType.EXE, "ShortcutProject"));
        IProjectToolchain Toolchain(string id, ToolchainAvailability availability)
        {
            var toolchain = Substitute.For<IProjectToolchain>();
            toolchain.Id.Returns(id);
            toolchain.CaptionKey.Returns("Str.MakeProject.RunnerToolchainCaption");
            toolchain.Availability.Returns(availability);
            toolchain.CanStartWhatItMade.Returns(true);
            return toolchain;
        }
        var origin = HexIDE.Desktop.BasicProviderComposition.Origin;
        var toolchains = setup.ContributedProjects.Toolchains;
        using var missing = toolchains.Register(Toolchain("missing", ToolchainAvailability.NotInstalled),
            Vb6ProjectType.Id, origin, origin.Id);
        using var installed = toolchains.Register(Toolchain("installed", ToolchainAvailability.Installed),
            Vb6ProjectType.Id, origin, origin.Id);
        var view = new MainView { DataContext = setup.Root, Focusable = true };
        var host = new Window { Content = view, Width = 1200, Height = 800 };
        var command = ApplicationCommands.OpenStartOnceWithCommand;
        var original = command.Gestures.ToArray();
        try
        {
            command.Gestures.Clear();
            command.Gestures.Add(new KeyGesture(Key.F5, KeyModifiers.Alt));
            host.Show();
            view.Focus().Should().BeTrue();

            host.KeyPress(Key.F5, RawInputModifiers.Alt, PhysicalKey.F5, null);
            host.KeyRelease(Key.F5, RawInputModifiers.Alt, PhysicalKey.F5, null);
            Dispatcher.UIThread.RunJobs();

            var submenu = view.GetLogicalDescendants().OfType<MenuItem>().Single(item => item.Name == "StartOnceWithMenuItem");
            submenu.IsSubMenuOpen.Should().BeTrue();
            var choices = submenu.GetRealizedContainers().OfType<MenuItem>()
                .OrderBy(item => submenu.IndexFromContainer(item)).ToArray();
            choices[0].IsEffectivelyEnabled.Should().BeFalse("the first toolchain isn't installed");
            var focused = choices.Single(item => item.IsFocused);
            focused.IsEffectivelyEnabled.Should().BeTrue();
            focused.Should().BeSameAs(choices.First(item => item.IsEffectivelyEnabled));
        }
        finally
        {
            command.Gestures.Clear();
            foreach (var gesture in original) command.Gestures.Add(gesture);
            host.Close();
            setup.ProjectManager.UnloadAllProjects();
            view.DataContext = null;
        }
    }

    // Guard row, with main's column measured: this pack gives Alt+F5 to Select All, and Start Once With holds a choice that
    // can run. Main selects all. A pack that keeps the factory gestures must not find Alt+F5 among them (#7635).
    [AvaloniaFact]
    public async Task A_custom_pack_that_gave_AltF5_to_another_command_keeps_it_there()
    {
        await using var owned = new RealComposition();
        var setup = owned.Composition;
        var window = ToolbarAutomationNameTests.ShowMainView();
        var view = (MainView)window.Content!;
        view.DataTemplates.Add(new ViewLocator());
        view.DataContext = setup.Root;
        var project = new ProjectDefinition(VBProjectType.EXE, "ShortcutProject");
        var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
        project.AddModule(module);
        setup.ProjectManager.AddProject(project);
        var toolchain = Substitute.For<IProjectToolchain>();
        toolchain.Id.Returns("installed");
        toolchain.CaptionKey.Returns("Str.MakeProject.RunnerToolchainCaption");
        toolchain.Availability.Returns(ToolchainAvailability.Installed);
        toolchain.CanStartWhatItMade.Returns(true);
        var origin = HexIDE.Desktop.BasicProviderComposition.Origin;
        using var registration = setup.ContributedProjects.Toolchains.Register(toolchain, Vb6ProjectType.Id, origin, origin.Id);
        var original = CommandKeyMapping.Table.Values.ToDictionary(
            routedCommand => routedCommand, routedCommand => routedCommand.Gestures.ToArray());
        var directory = Directory.CreateTempSubdirectory("HexIDE-submenu-keymap-");
        try
        {
            File.WriteAllText(Path.Combine(directory.FullName, "Custom.json"),
                """{"name":"Custom","bindings":{"RunWithVb6Command":"","SelectAllCommand":"Alt+F5"}}""");
            new KeymapService(directory.FullName).Apply("Custom");
            setup.EditorService.EditCode(module);
            Dispatcher.UIThread.RunJobs();
            var editor = view.GetVisualDescendants().OfType<CodeEditorView>().Single()
                .FindControl<HexIDE.Controls.TextEditing.TextEditor>("TextEditor")!;
            editor.Text = "some code";
            editor.TextArea.Focus().Should().BeTrue();

            window.KeyPress(Key.F5, RawInputModifiers.Alt, PhysicalKey.F5, null);
            window.KeyRelease(Key.F5, RawInputModifiers.Alt, PhysicalKey.F5, null);
            Dispatcher.UIThread.RunJobs();

            editor.SelectedText.Should().Be("some code");
        }
        finally
        {
            foreach (var (command, gestures) in original)
            {
                command.Gestures.Clear();
                foreach (var saved in gestures) command.Gestures.Add(saved);
            }
            directory.Delete(recursive: true);
            setup.ProjectManager.UnloadAllProjects();
            window.Close();
            view.DataContext = null;
        }
    }

    // Guard row: a retired binding on F9 is dropped, so F9 toggles a breakpoint in the code window (#7635).
    [AvaloniaFact]
    public async Task A_retired_binding_on_F9_leaves_F9_toggling_a_breakpoint()
    {
        await using var owned = new RealComposition();
        var setup = owned.Composition;
        var window = ToolbarAutomationNameTests.ShowMainView();
        var view = (MainView)window.Content!;
        view.DataTemplates.Add(new ViewLocator());
        view.DataContext = setup.Root;
        var project = new ProjectDefinition(VBProjectType.EXE, "ShortcutProject");
        var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
        module.UpdateCode("Sub Main()\r\n    Debug.Print 1\r\nEnd Sub\r\n");
        project.AddModule(module);
        setup.ProjectManager.AddProject(project);
        var original = CommandKeyMapping.Table.Values.ToDictionary(
            routedCommand => routedCommand, routedCommand => routedCommand.Gestures.ToArray());
        var directory = Directory.CreateTempSubdirectory("HexIDE-submenu-keymap-");
        try
        {
            var keymaps = new KeymapService(directory.FullName);
            keymaps.SaveOverrides(new Dictionary<string, string> { ["RunWithVb6Command"] = "F9" });
            keymaps.Apply("Default");
            setup.EditorService.EditCode(module);
            Dispatcher.UIThread.RunJobs();
            var vm = setup.DocumentDockService.OpenDocuments.OfType<CodeEditorViewModel>().Single();
            var editor = view.GetVisualDescendants().OfType<CodeEditorView>().Single()
                .FindControl<HexIDE.Controls.TextEditing.TextEditor>("TextEditor")!;
            var offset = vm.Document.Text.IndexOf("Debug.Print 1", StringComparison.Ordinal);
            var line = vm.Document.GetLineByOffset(offset).LineNumber;
            editor.TextArea.Focus().Should().BeTrue();
            editor.CaretOffset = offset;

            window.KeyPress(Key.F9, RawInputModifiers.None, PhysicalKey.F9, null);
            window.KeyRelease(Key.F9, RawInputModifiers.None, PhysicalKey.F9, null);
            Dispatcher.UIThread.RunJobs();

            vm.HasBreakpoint(line).Should().BeTrue("F9 is Toggle Breakpoint's");
        }
        finally
        {
            foreach (var (command, gestures) in original)
            {
                command.Gestures.Clear();
                foreach (var saved in gestures) command.Gestures.Add(saved);
            }
            directory.Delete(recursive: true);
            setup.ProjectManager.UnloadAllProjects();
            window.Close();
            view.DataContext = null;
        }
    }

    [AvaloniaFact]
    public async Task Installed_menu_follows_the_declaration_in_every_shipped_language()
    {
        await using var owned = new RealComposition();
        var vm = owned.Composition.Root;
        var localization = owned.Composition.LocalizationService;
        var view = new MainView { DataContext = vm };
        var menu = view.GetLogicalDescendants().OfType<Menu>().Single();
        var host = new Window { Content = view };
        try
        {
            host.Show();
            foreach (var language in LanguageManifest.Packs)
            {
                localization.Apply(language.Id);
                CheckDeclaration(menu, MainMenuDeclaration.Load(), vm, localization);
                menu.FlowDirection.Should().Be(localization.FlowDirection);
            }
            vm.RecentProjects.Add(new RecentProjectItemViewModel("Recent _project", new DelegateCommand(() => { })));
            vm.ClosedDocumentMenuItems.Add(new RecentProjectItemViewModel("Closed", new DelegateCommand(() => { })));
            ((MenuItem)((MenuItem)menu.Items[0]!).Items[^3]!).ItemsSource.Should().BeSameAs(vm.RecentProjects);
            ((MenuItem)((MenuItem)menu.Items[9]!).Items[1]!).ItemsSource.Should().BeSameAs(vm.ClosedDocumentMenuItems);
        }
        finally { host.Close(); localization.Apply("en"); view.DataContext = null; }
    }

    [AvaloniaFact]
    public async Task Installed_menu_keeps_named_and_automation_routes_and_releases_the_previous_context()
    {
        await using var owned = new RealComposition();
        var vm = owned.Composition.Root;
        owned.Composition.LocalizationService.Apply("en");
        var view = new MainView { DataContext = vm };
        var menu = view.GetLogicalDescendants().OfType<Menu>().Single();
        var host = new Window { Content = view };
        try
        {
            host.Show();
            var named = new Dictionary<string, string>
            {
                ["RemoveProjectMemberMenuItem"] = "Project/Remove",
                ["LanguageServersMenuItem"] = "Tools/Language Servers",
                ["ProtocolInspectorMenuItem"] = "Tools/Protocol Inspector",
                ["AddInManagerMenuItem"] = "Add-Ins/Add-In Manager",
                ["PanelLayoutsMenuItem"] = "Window/Panel Layouts",
                ["ToolsMenuItem"] = "Tools",
                ["AddInsMenuItem"] = "Add-Ins"
            };
            foreach (var (name, path) in named)
            {
                var result = MenuPath.Resolve(menu.Items, path);
                result.Error.Should().BeNull(path);
                result.Item.Should().BeSameAs(view.FindControl<MenuItem>(name), name);
            }
            var contribution = new AddinMenuItemViewModel("Contribution", () => { }, null);
            vm.AddinMenuService.ToolsItems.Add(contribution);
            var tools = view.FindControl<MenuItem>("ToolsMenuItem")!;
            var count = tools.Items.Count;
            MenuPath.Resolve(menu.Items, "Tools/Contribution").Command.Should().BeSameAs(contribution.Command);
            view.DataContext = null;
            vm.AddinMenuService.ToolsItems.Clear();
            tools.Items.Count.Should().Be(count, "the discarded renderer unsubscribed");
            view.FindControl<MenuItem>("ToolsMenuItem").Should().BeNull();
            view.DataContext = vm;
            view.FindControl<MenuItem>("ToolsMenuItem").Should().NotBeSameAs(tools);
            view.FindControl<Button>("AddProjectButton").Should().NotBeNull("markup names remain available");
        }
        finally { host.Close(); view.DataContext = null; }
    }

    [AvaloniaFact]
    public async Task Installed_menu_preserves_profile_targets_and_the_first_shortcut()
    {
        await using var owned = new RealComposition();
        var vm = owned.Composition.Root;
        var view = new MainView { DataContext = vm };
        var menu = view.GetLogicalDescendants().OfType<Menu>().Single();
        ((MenuItem)((MenuItem)menu.Items[0]!).Items[0]!).InputGesture.Should()
            .Be(ApplicationCommands.NewProjectCommand.Gestures.FirstOrDefault());
        foreach (var (parent, index, path, expected) in new[]
        {
            (3, 10, "Profile.IsProjectReferencesVisible", vm.Profile.IsProjectReferencesVisible),
            (7, 5, "Profile.IsToolsReferencesVisible", vm.Profile.IsToolsReferencesVisible)
        })
        {
            var item = (MenuItem)((MenuItem)menu.Items[parent]!).Items[index]!;
            BindingPath(BindingOperations.GetBindingExpressionBase(item, Visual.IsVisibleProperty)
                as UntypedBindingExpressionBase).Should().Be(path);
            item.IsVisible.Should().Be(expected);
        }
        view.DataContext = null;
    }

    [AvaloniaTheory]
    [InlineData("BrandHomeMenuHeader", "Str.Menu.Help.BrandHome")]
    [InlineData("BrandSupportMenuHeader", "Str.Menu.Help.BrandSupport")]
    public async Task Declared_label_binding_follows_language_changes(string binding, string key)
    {
        await using var owned = new RealComposition();
        var vm = owned.Composition.Root;
        var localization = owned.Composition.LocalizationService;
        try
        {
            using var renderer = new MenuRenderer(vm, [new MenuDeclaration
            {
                Kind = MenuItemKind.Placeholder, Id = "test.label", LabelKey = key, LabelBinding = binding
            }]);
            var item = (MenuItem)renderer.Menu.Items[0]!;
            foreach (var language in new[] { "en", "ar", "en" })
            {
                localization.Apply(language);
                item.Header.Should().Be(vm.GetType().GetProperty(binding)!.GetValue(vm));
                BindingPath(BindingOperations.GetBindingExpressionBase(item, MenuItem.HeaderProperty)
                    as UntypedBindingExpressionBase).Should().Be(binding);
            }
        }
        finally { localization.Apply("en"); }
    }

    [AvaloniaTheory]
    [InlineData("HasBrandHome")]
    [InlineData("HasBrandSupport")]
    public async Task Declared_visibility_binding_reads_the_view_model(string binding)
    {
        await using var owned = new RealComposition();
        var vm = owned.Composition.Root;
        using var renderer = new MenuRenderer(vm, [new MenuDeclaration
        {
            Kind = MenuItemKind.Separator, Id = "test.visibility", VisibilityBinding = binding
        }]);
        var item = (Control)renderer.Menu.Items[0]!;
        item.IsVisible.Should().Be((bool)vm.GetType().GetProperty(binding)!.GetValue(vm)!);
        BindingPath(BindingOperations.GetBindingExpressionBase(item, Visual.IsVisibleProperty)
            as UntypedBindingExpressionBase).Should().Be(binding);
    }

    private static void CheckDeclaration(ItemsControl parent, MenuDeclaration[] declarations,
        MainViewViewModel vm, ILocalizationService localization)
    {
        parent.Items.Count.Should().Be(declarations.Length);
        foreach (var (declaration, index) in declarations.Select((item, index) => (item, index)))
        {
            var control = (Control)parent.Items[index]!;
            var visibility = declaration.VisibilityBinding ?? (declaration.Visibility is { } value
                && value.StartsWith("{CompiledBinding ") ? value[17..].TrimEnd('}').Split(',')[0] : null);
            BindingPath(BindingOperations.GetBindingExpressionBase(control, Visual.IsVisibleProperty)
                as UntypedBindingExpressionBase).Should().Be(visibility, declaration.Id);
            if (declaration.Kind == MenuItemKind.Separator)
            {
                control.Should().BeOfType<Separator>(declaration.Id);
                continue;
            }
            var item = control.Should().BeOfType<MenuItem>().Subject;
            item.Header.Should().Be(declaration.LabelBinding is { } label
                ? vm.GetType().GetProperty(label)!.GetValue(vm) : localization.GetString(declaration.LabelKey!), declaration.Id);
            if (declaration.Command is { } command)
            {
                var registered = MenuHostRegistry.Commands[command];
                if (registered.RoutedCommand is { } commandInstance)
                {
                    item.Command.Should().BeSameAs(commandInstance, declaration.Id);
                    item.InputGesture.Should().Be(commandInstance is Avalonia.Labs.Input.RoutedCommand routed
                        ? routed.Gestures.FirstOrDefault() : null, declaration.Id);
                }
                else
                {
                    item.Command.Should().NotBeNull(declaration.Id);
                    BindingPath(BindingOperations.GetBindingExpressionBase(item, MenuItem.CommandProperty)
                        as UntypedBindingExpressionBase).Should().Be(registered.ShellMember + (typeof(MainViewViewModel).GetMember(registered.ShellMember!).Single() is MethodInfo ? "()" : ""), declaration.Id);
                }
            }
            if (declaration.LabelBinding is { } binding)
                BindingPath(BindingOperations.GetBindingExpressionBase(item, MenuItem.HeaderProperty)
                    as UntypedBindingExpressionBase).Should().Be(binding, declaration.Id);
            item.CommandParameter.Should().BeEquivalentTo(MenuRenderer.Arguments(declaration.Arguments));
            if (declaration.IconKey is not null) item.Icon.Should().NotBeNull(declaration.Id);
            if (declaration.Provider is { } provider && MenuHostRegistry.Providers[provider].StartsWith("{CompiledBinding "))
                BindingPath(BindingOperations.GetBindingExpressionBase(item, ItemsControl.ItemsSourceProperty)
                    as UntypedBindingExpressionBase).Should().Be(MenuHostRegistry.Providers[provider][17..^1], declaration.Id);
            if (declaration.Kind == MenuItemKind.Placeholder) item.IsEnabled.Should().BeFalse(declaration.Id);
            if (declaration.Kind == MenuItemKind.Toggle)
            {
                item.ToggleType.Should().Be(MenuItemToggleType.CheckBox);
                item.IsChecked.Should().Be((bool)vm.Settings.GetType().GetProperty(MenuHostRegistry.States[declaration.State!].SettingsProperty)!.GetValue(vm.Settings)!);
            }
            if (declaration.Provider is null || declaration.Provider == "add-ins")
                CheckDeclaration(item, declaration.Children ?? [], vm, localization);
        }
    }

    [AvaloniaFact]
    public async Task Toggle_bindings_write_settings_and_follow_settings_changes()
    {
        await using var owned = new RealComposition();
        var vm = owned.Composition.Root;
        var declarations = Walk(MainMenuDeclaration.Load()).Where(i => i.Kind == MenuItemKind.Toggle).ToArray();
        using var renderer = new MenuRenderer(vm, declarations);
        foreach (var (declaration, index) in declarations.Select((item, index) => (item, index)))
        {
            var item = (MenuItem)renderer.Menu.Items[index]!;
            var property = vm.Settings.GetType().GetProperty(MenuHostRegistry.States[declaration.State!].SettingsProperty)!;
            var previous = (bool)property.GetValue(vm.Settings)!;
            try
            {
                item.SetCurrentValue(MenuItem.IsCheckedProperty, !previous);
                property.GetValue(vm.Settings).Should().Be(!previous, declaration.Id);
                property.SetValue(vm.Settings, previous);
                item.IsChecked.Should().Be(previous, declaration.Id);
            }
            finally { property.SetValue(vm.Settings, previous); }
        }
    }

    [AvaloniaFact]
    public async Task Providers_refresh_layouts_and_addins_and_unsubscribe_when_disposed()
    {
        await using var owned = new RealComposition();
        var vm = owned.Composition.Root;
        vm.RecentProjects.Add(new RecentProjectItemViewModel("Recent", new DelegateCommand(() => { })));
        vm.ClosedDocumentMenuItems.Add(new RecentProjectItemViewModel("Closed", new DelegateCommand(() => { })));
        vm.RunWith!.Starts.Add(new RunMenuItemViewModel("Launch", new DelegateCommand(() => { })));
        vm.RunWith.Choices.Add(new RunMenuItemViewModel("Choice", new DelegateCommand(() => { }), true));
        using var renderer = new MenuRenderer(vm);
        owned.Composition.LocalizationService.Apply("en");
        var host = new Window { Content = renderer.Menu };
        try
        {
            host.Show();
            var menus = renderer.Menu.Items.Cast<MenuItem>().ToArray();
            foreach (var (parent, index, radio, header) in new[] { (0, menus[0].Items.Count - 3, false, "Recent"), (9, 1, false, "Closed"), (6, 3, false, "Launch"), (6, 4, true, "Choice") })
            {
                var provider = (MenuItem)menus[parent].Items[index]!;
                var data = provider.ItemsSource!.Cast<object>().Single(item =>
                    Equals(item.GetType().GetProperty("Header")!.GetValue(item), header));
                var child = new MenuItem { DataContext = data, Theme = provider.ItemContainerTheme };
                var popup = new Window { Content = child };
                try
                {
                    popup.Show();
                    child.Header.Should().Be(data.GetType().GetProperty("Header")!.GetValue(data));
                    child.Command.Should().BeSameAs(data.GetType().GetProperty("Command")!.GetValue(data));
                    child.Command.Should().NotBeNull();
                    if (radio)
                    {
                        child.ToggleType.Should().Be(MenuItemToggleType.Radio);
                        child.IsChecked.Should().BeTrue();
                    }
                }
                finally { popup.Close(); }
            }
            var refreshes = 0;
            vm.RunWith!.PropertyChanged += (_, _) => refreshes++;
            ((MenuItem)menus[6].Items[3]!).RaiseEvent(new RoutedEventArgs(MenuItem.SubmenuOpenedEvent));
            refreshes.Should().Be(0);
            menus[6].RaiseEvent(new RoutedEventArgs(MenuItem.SubmenuOpenedEvent, menus[6]));
            refreshes.Should().BeGreaterThan(0);
            var window = menus[9];
            var layouts = (MenuItem)window.Items[4]!;
            layouts.RaiseEvent(new RoutedEventArgs(MenuItem.SubmenuOpenedEvent, layouts));
            ((MenuItem)layouts.Items[0]!).Header.Should().Be(owned.Composition.LocalizationService.GetString("Str.Layout.Save"));
            ((MenuItem)layouts.Items[1]!).Command.Should().NotBeNull();
            layouts.Items.Count.Should().BeGreaterThanOrEqualTo(2);

            var contribution = new AddinMenuItemViewModel("Contribution", () => { }, null);
            vm.AddinMenuService.AddInsItems.Add(contribution);
            vm.AddinMenuService.ToolsItems.Add(contribution);
            var addins = menus[8];
            addins.Items.Count.Should().Be(3);
            ((MenuItem)addins.Items[2]!).Header.Should().Be("Contribution");
            var tools = menus[7];
            ((MenuItem)tools.Items[^1]!).Header.Should().Be("Contribution");
            renderer.Dispose();
            vm.AddinMenuService.AddInsItems.Clear();
            vm.AddinMenuService.ToolsItems.Clear();
            addins.Items.Count.Should().Be(3);
        }
        finally { host.Close(); }

    }

    [AvaloniaFact]
    public async Task Gestures_follow_keymap_changes_and_placeholders_stay_disabled()
    {
        await using var owned = new RealComposition();
        var declarations = Walk(MainMenuDeclaration.Load()).Where(i => i.Kind is MenuItemKind.Placeholder
            || i.Command == "application.StepOverCommand").ToArray();
        using var renderer = new MenuRenderer(owned.Composition.Root, declarations);
        var service = new HexIDE.Keymaps.KeymapService();
        try
        {
            foreach (var pack in new[] { "VB6", "Default" })
            {
                service.Apply(pack);
                foreach (var (declaration, index) in declarations.Select((item, index) => (item, index)))
                {
                    var item = (MenuItem)renderer.Menu.Items[index]!;
                    if (declaration.Kind == MenuItemKind.Placeholder)
                    {
                        item.IsEnabled.Should().BeFalse();
                        item.Command.Should().BeNull();
                        item.Items.Should().BeEmpty();
                    }
                    else item.InputGesture.Should().Be(ApplicationCommands.StepOverCommand.Gestures.FirstOrDefault());
                }
            }
        }
        finally { service.Apply("Default"); }
    }

    [AvaloniaFact]
    public async Task Submenu_gesture_columns_follow_the_live_keymap()
    {
        await using var owned = new RealComposition();
        var directory = Directory.CreateTempSubdirectory("HexIDE-submenu-keymap-");
        var service = new KeymapService(directory.FullName);
        service.Apply("Default");
        using var renderer = new MenuRenderer(owned.Composition.Root);
        var start = renderer.NamedItems["StartOnceWithMenuItem"];
        var make = renderer.NamedItems["MakeWithMenuItem"];
        try
        {
            start.InputGesture.Should().Be(KeyGesture.Parse("Alt+F5"));
            make.InputGesture.Should().BeNull();

            service.SaveOverrides(new Dictionary<string, string>
            {
                [nameof(ApplicationCommands.OpenStartOnceWithCommand)] = "",
                [nameof(ApplicationCommands.OpenMakeWithCommand)] = "Shift+F12"
            });
            service.RefreshOverrides();

            start.InputGesture.Should().BeNull();
            make.InputGesture.Should().Be(KeyGesture.Parse("Shift+F12"));
        }
        finally
        {
            directory.Delete(recursive: true);
            service.Apply("Default");
        }
    }

    [AvaloniaFact]
    public void Keymap_change_discards_items_kept_only_for_finalization()
    {
        RuntimeHelpers.RunClassConstructor(typeof(MenuUtils).TypeHandle);
        var command = new RoutedCommand("FinalizingMenuTest");
        command.Gestures.Add(new KeyGesture(Key.F8));
        using var release = new ManualResetEventSlim();
        var (shortReference, longReference) = CreateFinalizingItem(command, release);
        try
        {
            var context = ExecutionContext.Capture();
            Dispatcher.UIThread.RunJobs();
            if (context is not null) ExecutionContext.Restore(context);
            GC.Collect();
            GC.Collect();
            shortReference.IsAlive.Should().BeFalse("the template binding targets must have lost their short references");
            ItemIsTracked(longReference).Should().BeTrue("the dependent handle still returns the finalization survivor");
            command.Gestures.Clear();
            command.Gestures.Add(new KeyGesture(Key.F9));
            Action apply = () => new KeymapService().Apply("Default");
            apply.Should().NotThrow();
            ItemIsTracked(longReference).Should().BeFalse("the broken item is removed after refreshing");
            apply.Should().NotThrow("later keymap changes must not revisit it");
        }
        finally
        {
            release.Set();
            GC.WaitForPendingFinalizers();
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference Short, WeakReference Long) CreateFinalizingItem(
        RoutedCommand command, ManualResetEventSlim release)
    {
        var item = new MenuItem { Header = "Finalizing", Command = command };
        var host = new Window { Content = item };
        host.Show();
        item.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "PART_InputGestureText")
            .Text.Should().NotBeNullOrEmpty();
        host.Close();
        host.Content = null;
        var holder = new FinalizingMenuHolder(item, release);
        GC.KeepAlive(holder);
        return (new WeakReference(item), new WeakReference(item, trackResurrection: true));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool ItemIsTracked(WeakReference reference)
    {
        reference.Target.Should().BeOfType<MenuItem>();
        var table = (ConditionalWeakTable<MenuItem, object>)typeof(MenuUtils)
            .GetField("CommandItems", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        return table.TryGetValue((MenuItem)reference.Target!, out _);
    }

    private sealed class FinalizingMenuHolder(MenuItem item, ManualResetEventSlim release)
    {
        ~FinalizingMenuHolder()
        {
            release.Wait();
            GC.KeepAlive(item);
        }
    }

    [Theory]
    [InlineData((int)MenuArgumentKind.String, "\"text\"", "text")]
    [InlineData((int)MenuArgumentKind.Boolean, "true", true)]
    [InlineData((int)MenuArgumentKind.Integer, "42", 42)]
    public void Arguments_retain_the_declared_clr_type(int kind, string json, object expected)
    {
        using var value = JsonDocument.Parse(json);
        var arguments = new Dictionary<string, MenuArgument> { ["value"] = new((MenuArgumentKind)kind, value.RootElement.Clone()) };
        var result = MenuRenderer.Arguments(arguments).Should().BeOfType<Dictionary<string, object>>().Subject;
        result["value"].Should().Be(expected);
        result["value"].GetType().Should().Be(expected.GetType());
    }

    // Avalonia exposes the applied expression publicly, but its diagnostic path is protected.
    private static string? BindingPath(UntypedBindingExpressionBase? expression) => expression is null ? null
        : (string?)typeof(UntypedBindingExpressionBase).GetProperty("Description",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!.GetValue(expression);

    private static IEnumerable<MenuDeclaration> Walk(IEnumerable<MenuDeclaration> items) =>
        items.SelectMany(i => new[] { i }.Concat(Walk(i.Children ?? [])));
}
