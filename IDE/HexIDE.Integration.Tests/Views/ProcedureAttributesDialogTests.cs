using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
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

    [AvaloniaTheory]
    [InlineData(ModuleKind.ClassModule, "Public Function Total() As Long", "Total", "Total = 1", "End Function")]
    [InlineData(ModuleKind.StandardModule, "Sub Main()", "Main", "Debug.Print 1", "End Sub")]
    public async Task Tools_dialog_writes_the_module_buffer_and_Undo_restores_it(
        ModuleKind kind, string signature, string name, string statement, string end)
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
        var module = new ModuleDefinition(new ProjectDefinition(VBProjectType.EXE, "P"), "Ledger", kind);
        module.UpdateCode($"{signature}\r\n    {statement}\r\n{end}\r\n");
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
            editor.TextArea.Caret.Offset = before.IndexOf(statement, StringComparison.Ordinal);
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
            var ok = content.FindControl<Button>("OkButton")!;
            var apply = content.FindControl<Button>("ApplyButton")!;
            var refusal = content.FindControl<TextBlock>("RefusalText")!;
            description.Focus().Should().BeTrue();
            dialog.KeyPress(Key.V, RawInputModifiers.Alt, PhysicalKey.V, "v");
            dialog.KeyRelease(Key.V, RawInputModifiers.Alt, PhysicalKey.V, "v");
            Pump();
            var uiDefaultCaption = localization.GetString("Str.Dialog.ProcedureAttributes.UiDefault");
            var uiDefault = content.GetVisualDescendants().OfType<CheckBox>().Single(box => Equals(box.Content, uiDefaultCaption));
            uiDefault.IsVisible.Should().BeTrue();
            uiDefault.IsEffectivelyEnabled.Should().BeFalse();
            content.FindControl<CheckBox>("HideMemberBox")!.IsEffectivelyEnabled.Should().BeTrue();
            var width = dialog.ClientSize.Width;
            // Enter presses OK rather than typing a line break, which an attribute line can't hold (#6077).
            description.Focus().Should().BeTrue();
            dialog.KeyTextInput("Café");
            Pump();
            ok.IsEnabled.Should().BeTrue();
            apply.IsEnabled.Should().BeTrue();
            refusal.Text.Should().BeEmpty();
            dialog.KeyTextInput(new string('a', 124));
            Pump();
            ok.IsEnabled.Should().BeFalse();
            apply.IsEnabled.Should().BeFalse();
            refusal.Text.Should().Be("Description: a description longer than 127 characters that holds characters outside ASCII isn't supported yet.");
            // The dialog sizes to its content: the refusal wraps under the fields rather than widening it.
            dialog.ClientSize.Width.Should().Be(width);
            refusal.Bounds.Width.Should().BeLessThanOrEqualTo(description.Bounds.Width);
            description.SelectAll();
            const string pasted = "Café\r\nC:\\new\tend";
            await dialog.Clipboard!.SetTextAsync(pasted);
            var paste = Application.Current!.PlatformSettings!.HotkeyConfiguration.Paste[0];
            dialog.KeyPress(paste.Key, (RawInputModifiers)paste.KeyModifiers, PhysicalKey.V, "v");
            dialog.KeyRelease(paste.Key, (RawInputModifiers)paste.KeyModifiers, PhysicalKey.V, "v");
            Pump();
            description.Text.Should().Be(pasted);
            refusal.Text.Should().BeEmpty();
            ok.IsEnabled.Should().BeTrue();
            apply.IsEnabled.Should().BeTrue();
            // No key release: OK closes the dialog on the press.
            dialog.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Pump();
            window.OwnedWindows.Should().BeEmpty();
            vm.Document.Text.Should().Be(before.Replace($"{signature}\r\n",
                $"{signature}\r\nAttribute {name}.VB_Description = \"Café\\r\\nC:\\\\new\tend\"\r\n"));
            editor.Undo();
            vm.Document.Text.Should().Be(before);
            vm.IsReadOnlyRegion(before.IndexOf(name, StringComparison.Ordinal), name.Length).Should().BeFalse();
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

    // A member whose flags can't be read opens the dialog with their explanation showing. The dialog sizes to its content,
    // so the explanation has to wrap under the fields: measured at full length, it widened the dialog to fit (#6085).
    [AvaloniaFact]
    public void A_refusal_shown_on_opening_wraps_rather_than_widening_the_dialog()
    {
        const string plain = "Public Sub Total()\nEnd Sub\n";
        const string opaque = "Public Sub Total()\nAttribute Total.VB_MemberFlags = \"unknown\"\nEnd Sub\n";
        OpenedWidth(opaque, out var refusal).Should().Be(OpenedWidth(plain, out _));
        refusal.Should().StartWith("Hide this member and User Interface Default:");
    }

    private static double OpenedWidth(string source, out string refusal)
    {
        Dictionary<string, string> english;
        using (var stream = Avalonia.Platform.AssetLoader.Open(new Uri("avares://HexIDE/Localization/Packs/en.json")))
            english = System.Text.Json.JsonSerializer.Deserialize(stream, LocalizationJsonContext.Default.LanguagePackRecord)!.Strings!;
        var localization = Substitute.For<ILocalizationService>();
        localization.GetString(Arg.Any<string>()).Returns(c => english.GetValueOrDefault(c.Arg<string>(), c.Arg<string>()));
        var vm = new ProcedureAttributesViewModel(source, 0, 0, (_, _) => true, localization);
        var window = new Window { Content = new ProcedureAttributesView { DataContext = vm }, SizeToContent = SizeToContent.WidthAndHeight };
        try
        {
            window.Show();
            Pump();
            refusal = vm.Refusal;
            return window.ClientSize.Width;
        }
        finally { window.Close(); }
    }

    private static void Pump()
    {
        var context = System.Threading.ExecutionContext.Capture();
        Dispatcher.UIThread.RunJobs();
        if (context is not null) System.Threading.ExecutionContext.Restore(context);
    }
}
