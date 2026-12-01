using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Labs.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit;
using HexIDE.Bookmarks;
using HexIDE.Debugging;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.Forms.Views;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Menus;
using HexIDE.Projects;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.ProjectElements;
using RoutedCommand = Avalonia.Labs.Input.RoutedCommand;

namespace HexIDE.Integration.Tests.Views;

public class ProcedureAttributesDialogTests
{
    [AvaloniaTheory]
    [InlineData(ModuleKind.StandardModule)]
    [InlineData(ModuleKind.ClassModule)]
    [InlineData(ModuleKind.UserControl)]
    [InlineData(null)]
    public void Command_is_available_in_every_VB6_code_window_but_refuses_a_read_only_file(ModuleKind? kind)
    {
        var localization = Substitute.For<ILocalizationService>();
        localization.GetString(Arg.Any<string>()).Returns(c => c.Arg<string>());
        var settings = Substitute.For<ISettingsService>();
        settings.TabWidth.Returns(4);
        using var vm = new CodeEditorViewModel(Substitute.For<IWindowManager>(), Substitute.For<IEditorService>(),
            Substitute.For<IProjectService>(), Substitute.For<IEventBus>(), Substitute.For<ILspClient>(), settings,
            Substitute.For<IStatusBarService>(), new BookmarkService(), new BreakpointService(),
            Substitute.For<IDebugController>(), new RunScope(), localization);
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        ModuleDefinition? module = null;
        FormDefinition? form = null;
        if (kind is { } moduleKind)
        {
            module = new ModuleDefinition(project, "Module1", moduleKind);
            vm.Initialize(module);
        }
        else
        {
            form = new FormDefinition(project, HexIDE.Runtime.Components.FormComponentClass.Instance, "Form1");
            vm.Initialize(form);
        }
        var view = new CodeEditorView { DataContext = vm };
        var window = new Window { Content = view };
        var declaration = MainMenuDeclaration.Load().Single(d => d.Id == "tools").Children!
            .Single(d => d.Id == "tools.procedureattributes");
        var command = MenuHostRegistry.Commands[declaration.Command!].RoutedCommand.Should().BeOfType<RoutedCommand>().Subject;
        try
        {
            window.Show();
            Pump();
            var editor = view.FindControl<TextEditor>("TextEditor")!;
            command.CanExecute(null, editor).Should().BeTrue();
            if (module is not null) module.MarkUnfaithfulToSave(UnfaithfulSaveCause.RefusedByFormat, "Probe");
            else form!.MarkUnfaithfulToSave(UnfaithfulSaveCause.RefusedByFormat, "Probe");
            command.CanExecute(null, editor).Should().BeFalse();
            command.CanExecute(null, window).Should().BeFalse();
        }
        finally { window.Close(); view.DataContext = null; }
    }

    [AvaloniaFact]
    public async Task Tools_dialog_writes_the_class_buffer_and_Undo_restores_it()
    {
        await using var owned = new RealComposition();
        var localization = owned.Composition.LocalizationService;
        localization.Apply("en");
        using var renderer = new MenuRenderer(owned.Composition.Root,
            MainMenuDeclaration.Load().Where(d => d.Id == "tools").ToArray());
        var tools = (MenuItem)renderer.Menu.Items[0]!;
        var declaration = MainMenuDeclaration.Load().Single(d => d.Id == "tools").Children!
            .Single(d => d.Id == "tools.procedureattributes");
        var item = tools.Items.OfType<MenuItem>().Single(i => i.Command == MenuHostRegistry.Commands[declaration.Command!].RoutedCommand);
        item.Command.Should().NotBeSameAs(ApplicationCommands.DisabledCommand);

        var window = new Window { Width = 850, Height = 500 };
        var desktop = Substitute.For<IClassicDesktopStyleApplicationLifetime>();
        desktop.MainWindow.Returns(window);
        desktop.Windows.Returns(new[] { window });
        var manager = new WindowManager(localization);
        var windows = Substitute.For<IWindowManager>();
        windows.ShowDialog(Arg.Any<IDialog>()).Returns(c => manager.ShowDialog(desktop, c.Arg<IDialog>()));
        var settings = Substitute.For<ISettingsService>();
        settings.TabWidth.Returns(4);
        using var vm = new CodeEditorViewModel(windows, Substitute.For<IEditorService>(),
            Substitute.For<IProjectService>(), Substitute.For<IEventBus>(), Substitute.For<ILspClient>(), settings,
            Substitute.For<IStatusBarService>(), new BookmarkService(), new BreakpointService(),
            Substitute.For<IDebugController>(), new RunScope(), localization);
        var module = new ModuleDefinition(new ProjectDefinition(VBProjectType.EXE, "P"), "Ledger", ModuleKind.ClassModule);
        module.UpdateCode("Public Function Total() As Long\r\n    Total = 1\r\nEnd Function\r\n");
        vm.Initialize(module);
        var before = vm.Document.Text;
        var view = new CodeEditorView { DataContext = vm };
        var panel = new DockPanel();
        DockPanel.SetDock(renderer.Menu, Avalonia.Controls.Dock.Top);
        panel.Children.Add(renderer.Menu);
        panel.Children.Add(view);
        window.Content = panel;
        var locator = new ViewLocator();
        Application.Current!.DataTemplates.Add(locator);
        try
        {
            window.Show();
            Pump();
            var editor = view.FindControl<TextEditor>("TextEditor")!;
            editor.TextArea.Caret.Offset = before.IndexOf("Total =", StringComparison.Ordinal);
            editor.TextArea.Focus().Should().BeTrue();
            Pump();
            tools.IsSubMenuOpen = true;
            Pump();
            item.IsEffectivelyEnabled.Should().BeTrue();
            ((IInvokeProvider)ControlAutomationPeer.CreatePeerForElement(item)!).Invoke();
            Pump();
            var dialog = window.OwnedWindows.Single();
            var content = dialog.GetVisualDescendants().OfType<UserControl>()
                .Single(c => c.GetType().Name == "ProcedureAttributesView");
            var description = content.FindControl<TextBox>("DescriptionBox")!;
            // Enter presses OK rather than typing a line break, which an attribute line can't hold (#6077).
            description.Focus().Should().BeTrue();
            dialog.KeyTextInput("Running total.");
            Pump();
            // No key release: OK closes the dialog on the press.
            dialog.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Pump();
            window.OwnedWindows.Should().BeEmpty();
            vm.Document.Text.Should().Be(before.Replace("Public Function Total() As Long\r\n",
                "Public Function Total() As Long\r\nAttribute Total.VB_Description = \"Running total.\"\r\n"));
            editor.Undo();
            vm.Document.Text.Should().Be(before);
            vm.IsReadOnlyRegion(before.IndexOf("Total", StringComparison.Ordinal), 5).Should().BeFalse();
        }
        finally
        {
            foreach (var dialog in window.OwnedWindows.ToArray()) dialog.Close();
            tools.IsSubMenuOpen = false;
            window.Close();
            view.DataContext = null;
            Application.Current.DataTemplates.Remove(locator);
        }
    }

    private static void Pump()
    {
        var context = System.Threading.ExecutionContext.Capture();
        Dispatcher.UIThread.RunJobs();
        if (context is not null) System.Threading.ExecutionContext.Restore(context);
    }
}
