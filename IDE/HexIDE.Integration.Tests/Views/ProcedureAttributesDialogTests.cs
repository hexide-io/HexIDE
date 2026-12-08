using System.Reflection;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Labs.Input;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit;
using AvaloniaEdit.Document;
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
using HexIDE.Tests.Infrastructure;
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
    // Measured in oracle PR #6375: a variable's page in a .pag is written as in every other module kind.
    public async Task A_variable_page_in_a_PropertyPage_module_is_written_under_its_declaration()
    {
        IDialog? opened = null;
        var windows = Substitute.For<IWindowManager>();
        windows.ShowDialog(Arg.Do<IDialog>(dialog => opened = dialog)).Returns(Task.FromResult(false));
        var settings = Substitute.For<ISettingsService>();
        settings.TabWidth.Returns(4);
        var localization = Substitute.For<ILocalizationService>();
        localization.GetString(Arg.Any<string>()).Returns(c => c.Arg<string>());
        using var editor = new CodeEditorViewModel(windows, Substitute.For<IEditorService>(),
            Substitute.For<IProjectService>(), Substitute.For<IEventBus>(), Substitute.For<ILspClient>(), settings,
            Substitute.For<IStatusBarService>(), new BookmarkService(), new BreakpointService(),
            Substitute.For<IDebugController>(), new RunScope(), localization);
        var project = new ProjectDefinition(VBProjectType.Control, "P");
        var module = ModuleDefinition.NewDesigner(project, "Page1", ModuleKind.PropertyPage,
            HexIDE.Runtime.Components.PropertyPageRootClass.Instance);
        module.UpdateCode(module.Code + "Public V As Long\r\n");
        editor.Initialize(module);
        var before = editor.Document.Text;

        var command = editor.ProcedureAttributesDialogCommand;
        command.CanExecute(null).Should().BeTrue();
        command.Execute(null);
        await command.ExecutionTask!;

        var dialog = opened.Should().BeOfType<ProcedureAttributesViewModel>().Subject;
        dialog.PropertyPage = "StandardColor";
        dialog.CanApply.Should().BeTrue();
        dialog.Refusal.Should().BeEmpty();
        await dialog.ApplyChanges();
        editor.Document.Text.Should().Be(before.Replace("Public V As Long\r\n",
            "Public V As Long\r\nAttribute V.VB_VarProcData = \"StandardColor\"\r\n"));
    }

    [AvaloniaTheory]
    [InlineData(ModuleKind.ClassModule, "Public Function Total() As Long", "Total", "Total = 1", "End Function", null)]
    [InlineData(ModuleKind.StandardModule, "Sub Main()", "Main", "Debug.Print 1", "End Sub", null)]
    [InlineData(ModuleKind.ClassModule, "Public Property Get Total() As Long", "Total", "Total = 1", "End Property", "ZPage")]
    public async Task Tools_dialog_writes_the_module_buffer_and_Undo_restores_it(
        ModuleKind kind, string signature, string name, string statement, string end, string? pageName)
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
        var module = new ModuleDefinition(new ProjectDefinition(VBProjectType.EXE, "P"), "Ledger", kind)
            { TextEncoding = new Vb6TextEncoding(936) };
        if (pageName is not null)
        {
            module.Owner.AddModule(new ModuleDefinition(module.Owner, pageName, ModuleKind.PropertyPage));
            module.Owner.AddModule(new ModuleDefinition(module.Owner, "NotAPage", ModuleKind.ClassModule));
        }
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
            if (pageName is not null)
            {
                var page = content.FindControl<ComboBox>("PropertyPageBox").Should().BeOfType<ComboBox>().Which;
                var id = content.FindControl<ComboBox>("ProcedureIdBox")!;
                var category = content.FindControl<ComboBox>("PropertyCategoryBox").Should().BeOfType<ComboBox>().Which;
                page.Items.Should().Contain(pageName).And.NotContain("NotAPage");
                page.IsEditable.Should().BeFalse();
                page.SelectedItem = pageName;
                TypeIntoComboBox(dialog, id, "caption");
                TypeIntoComboBox(dialog, category, "Appearance");
                ((IInvokeProvider)ControlAutomationPeer.CreatePeerForElement(ok)!).Invoke();
                Pump();
                window.OwnedWindows.Should().BeEmpty();
                vm.Document.Text.Should().Be(before.Replace($"{signature}\r\n",
                    $"{signature}\r\nAttribute {name}.VB_ProcData.VB_Invoke_Property = \"{pageName};Appearance\"\r\n"
                    + $"Attribute {name}.VB_UserMemId = -518\r\n"));
                editor.Undo();
                vm.Document.Text.Should().Be(before);
                return;
            }
            var uiDefaultCaption = localization.GetString("Str.Dialog.ProcedureAttributes.UiDefault");
            var uiDefault = content.GetVisualDescendants().OfType<CheckBox>().Single(box => Equals(box.Content, uiDefaultCaption));
            uiDefault.IsVisible.Should().BeTrue();
            uiDefault.IsEffectivelyEnabled.Should().BeFalse();
            content.FindControl<CheckBox>("HideMemberBox")!.IsEffectivelyEnabled.Should().BeTrue();
            var width = dialog.ClientSize.Width;
            // Enter presses OK. Ctrl+Enter (Cmd+Enter on macOS) types a line break (#6197),
            // which the attribute writer escapes to keep it on one line (#6077).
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

    private static void TypeIntoComboBox(Window dialog, ComboBox combo, string value)
    {
        combo.IsEditable.Should().BeTrue();
        var input = combo.GetVisualDescendants().OfType<TextBox>().Single();
        input.Focus().Should().BeTrue();
        input.SelectAll();
        dialog.KeyTextInput(value);
        Pump();
    }

    // The move and cancelled retry were measured in oracle PRs #6274 and #6344.
    [AvaloniaFact]
    public async Task Duplicate_Procedure_ID_confirmation_holds_the_dialog_and_one_Undo_restores_both_members()
    {
        await using var owned = new RealComposition();
        var localization = owned.Composition.LocalizationService;
        localization.Apply("en");
        var window = new Window();
        var desktop = Substitute.For<IClassicDesktopStyleApplicationLifetime>();
        desktop.MainWindow.Returns(window);
        desktop.Windows.Returns(_ => new[] { window }.Concat(window.OwnedWindows).ToArray());
        var manager = new WindowManager(localization);
        var settings = Substitute.For<ISettingsService>();
        settings.TabWidth.Returns(4);
        using var vm = new CodeEditorViewModel(manager, Substitute.For<IEditorService>(),
            Substitute.For<IProjectService>(), Substitute.For<IEventBus>(), Substitute.For<ILspClient>(), settings,
            Substitute.For<IStatusBarService>(), new BookmarkService(), new BreakpointService(),
            Substitute.For<IDebugController>(), new RunScope(), localization);
        var module = new ModuleDefinition(new ProjectDefinition(VBProjectType.EXE, "P"), "Ledger", ModuleKind.ClassModule);
        module.UpdateCode("Public V01 As String\r\nPublic Property Get A09() As String\r\nAttribute A09.VB_UserMemId = -518\r\nEnd Property\r\n");
        vm.Initialize(module);
        var before = vm.Document.Text;
        vm.CaretOffset = before.IndexOf("V01", StringComparison.Ordinal);
        var app = Application.Current!;
        var previousLifetime = app.ApplicationLifetime;
        var lifetimeField = typeof(Application).GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
            .Single(field => field.FieldType == typeof(IApplicationLifetime));
        var locator = new ViewLocator();
        app.DataTemplates.Add(locator);
        lifetimeField.SetValue(app, desktop);
        try
        {
            window.Show();
            vm.ProcedureAttributesDialogCommand.Execute(null);
            Pump();
            var dialog = window.OwnedWindows.Should().ContainSingle().Which;
            var view = dialog.GetVisualDescendants().OfType<ProcedureAttributesView>().Single();
            view.FindControl<ComboBox>("MemberName")!.SelectedItem.Should().Be("V01");
            dialog.KeyPress(Key.V, RawInputModifiers.Alt, PhysicalKey.V, "v");
            dialog.KeyRelease(Key.V, RawInputModifiers.Alt, PhysicalKey.V, "v");
            Pump();
            var procedureId = view.FindControl<ComboBox>("ProcedureIdBox")!;
            TypeIntoComboBox(dialog, procedureId, "Caption");

            PressButton(dialog, view.FindControl<Button>("ApplyButton")!);
            var prompt = dialog.OwnedWindows.Should().ContainSingle().Which;
            prompt.Owner.Should().BeSameAs(dialog);
            prompt.IsDialog.Should().BeTrue();
            vm.Document.Text.Should().Be(before);
            var box = prompt.Content.Should().BeOfType<HexIDE.Dialogs.MessageBox>().Which;
            box.Buttons.Should().Be(MessageBoxButtons.OkCancel);
            box.Icon.Should().Be(MessageBoxIcon.Warning);
            PressButton(prompt, box.GetVisualDescendants().OfType<Button>().Single(button => !button.IsDefault));

            dialog.IsVisible.Should().BeTrue();
            dialog.OwnedWindows.Should().BeEmpty();
            procedureId.Text.Should().Be("Caption");
            vm.Document.Text.Should().Be(before);
            view.FindControl<TextBox>("DescriptionBox")!.Focus().Should().BeTrue();
            dialog.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            dialog.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Pump();
            prompt = dialog.OwnedWindows.Should().ContainSingle().Which;
            PressButton(prompt, prompt.GetVisualDescendants().OfType<Button>().Single(button => button.IsDefault));

            window.OwnedWindows.Should().BeEmpty();
            vm.Document.Text.ReplaceLineEndings("\n").Should().EndWith(
                "Public V01 As String\nAttribute V01.VB_VarUserMemId = -518\nPublic Property Get A09() As String\nEnd Property\n");
            vm.Document.UndoStack.Undo();
            vm.Document.Text.Should().Be(before);
        }
        finally
        {
            foreach (var dialog in window.OwnedWindows.ToArray()) dialog.Close();
            window.Close();
            lifetimeField.SetValue(app, previousLifetime);
            app.DataTemplates.Remove(locator);
        }
    }

    [AvaloniaFact]
    public async Task Procedure_Attributes_uses_the_modules_code_page_for_the_description_cut()
    {
        await using var owned = new RealComposition();
        var localization = owned.Composition.LocalizationService;
        localization.Apply("en");
        var window = new Window();
        var desktop = Substitute.For<IClassicDesktopStyleApplicationLifetime>();
        desktop.MainWindow.Returns(window);
        desktop.Windows.Returns(_ => new[] { window }.Concat(window.OwnedWindows).ToArray());
        var manager = new WindowManager(localization);
        var settings = Substitute.For<ISettingsService>();
        settings.TabWidth.Returns(4);
        using var vm = new CodeEditorViewModel(manager, Substitute.For<IEditorService>(),
            Substitute.For<IProjectService>(), Substitute.For<IEventBus>(), Substitute.For<ILspClient>(), settings,
            Substitute.For<IStatusBarService>(), new BookmarkService(), new BreakpointService(),
            Substitute.For<IDebugController>(), new RunScope(), localization);
        var module = new ModuleDefinition(new ProjectDefinition(VBProjectType.EXE, "P"), "Ledger", ModuleKind.ClassModule)
            { TextEncoding = new Vb6TextEncoding(932) };
        module.UpdateCode("Public Sub Total()\r\nEnd Sub\r\n");
        vm.Initialize(module);
        vm.CaretOffset = vm.Document.Text.IndexOf("Total", StringComparison.Ordinal);
        var app = Application.Current!;
        var previousLifetime = app.ApplicationLifetime;
        var lifetimeField = typeof(Application).GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
            .Single(field => field.FieldType == typeof(IApplicationLifetime));
        var locator = new ViewLocator();
        app.DataTemplates.Add(locator);
        lifetimeField.SetValue(app, desktop);
        try
        {
            window.Show();
            vm.ProcedureAttributesDialogCommand.Execute(null);
            Pump();
            var dialog = window.OwnedWindows.Should().ContainSingle().Which;
            var view = dialog.GetVisualDescendants().OfType<ProcedureAttributesView>().Single();
            view.FindControl<TextBox>("DescriptionBox")!.Focus().Should().BeTrue();
            var sequence = ProcedureDescriptionOracle.CodePage932Characters;
            dialog.KeyTextInput("x" + sequence[..299]);
            Pump();
            PressButton(dialog, view.FindControl<Button>("ApplyButton")!);
            vm.Document.Text.ReplaceLineEndings("\n").Should().EndWith(
                $"Public Sub Total()\nAttribute Total.VB_Description = \"x{sequence[..126]}\u30fb\"\nEnd Sub\n");
        }
        finally
        {
            foreach (var dialog in window.OwnedWindows.ToArray()) dialog.Close();
            window.Close();
            lifetimeField.SetValue(app, previousLifetime);
            app.DataTemplates.Remove(locator);
        }
    }

    // The prompt and both answers were measured in oracle PRs #6274 and #6346.
    [AvaloniaTheory]
    [InlineData(true, "24", "4")]
    [InlineData(false, "4", "24")]
    public void Ticking_DataField_asks_before_Apply_and_the_answer_updates_the_checkbox(bool accept, string flags, string ownerFlags)
    {
        const string owner = "Public Property Get B2() As Long\nAttribute B2.VB_MemberFlags = \"24\"\nEnd Property\n";
        const string source = owner + "Public Property Get B7() As Long\nEnd Property\n";
        var localization = Substitute.For<ILocalizationService>();
        localization.GetString(Arg.Any<string>()).Returns(c => c.Arg<string>());
        var answer = new TaskCompletionSource<bool>();
        var questions = 0;
        var document = new TextDocument(source);
        var vm = new ProcedureAttributesViewModel(source, 0, owner.Length, (_, edits) =>
        {
            foreach (var edit in edits.OrderByDescending(e => e.Offset))
                document.Replace(edit.Offset, edit.Length, edit.Text);
            return true;
        }, localization, [], _ =>
        {
            questions++;
            return answer.Task;
        }) { Advanced = true };
        var view = new ProcedureAttributesView { DataContext = vm };
        var dialog = new Window { Content = view, SizeToContent = SizeToContent.WidthAndHeight };
        try
        {
            dialog.Show();
            Pump();
            var bound = view.FindControl<CheckBox>("DataBoundBox")!;
            var field = view.FindControl<CheckBox>("DataFieldBox")!;
            PressButton(dialog, bound);
            questions.Should().Be(0);
            PressButton(dialog, field);
            questions.Should().Be(1);
            document.Text.Should().Be(source);

            answer.SetResult(accept);
            Pump();
            bound.IsChecked.Should().BeTrue();
            field.IsChecked.Should().Be(accept);
            PressButton(dialog, view.FindControl<Button>("ApplyButton")!);

            questions.Should().Be(1);
            document.Text.ReplaceLineEndings("\n").Should().Be(
                $"Public Property Get B2() As Long\nAttribute B2.VB_MemberFlags = \"{ownerFlags}\"\nEnd Property\n"
                + $"Public Property Get B7() As Long\nAttribute B7.VB_MemberFlags = \"{flags}\"\nEnd Property\n");
        }
        finally { dialog.Close(); }
    }

    private static void PressButton(Window window, Button button)
    {
        button.Focus().Should().BeTrue();
        window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, null);
        window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, null);
        Pump();
    }

    // VB6 6.00.9782: ab, Ctrl+Enter, cd saves a description with CR LF (#6195).
    [AvaloniaFact]
    public void Command_Enter_types_a_line_break_and_keeps_the_dialog_open()
    {
        WithDescriptionDialog((dialog, description, _) =>
        {
            TypeTwoDescriptionLines(dialog);

            dialog.IsVisible.Should().BeTrue();
            description.Text.Should().Be("ab\r\ncd");
        });
    }

    [AvaloniaFact]
    public void Enter_confirms_and_writes_the_typed_line_break_as_escaped_CR_LF()
    {
        WithDescriptionDialog((dialog, _, document) =>
        {
            TypeTwoDescriptionLines(dialog);
            if (dialog.IsVisible)
            {
                dialog.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                Pump();
            }

            document.Text.ReplaceLineEndings("\n").Should().Be("Public Sub Total()\n"
                + "Attribute Total.VB_Description = \"ab\\r\\ncd\"\nEnd Sub\n");
            dialog.IsVisible.Should().BeFalse();
        });
    }

    [AvaloniaFact]
    public void Command_Enter_replaces_the_selection_with_a_line_break()
    {
        WithDescriptionDialog((dialog, description, _) =>
        {
            dialog.KeyTextInput("abcd");
            description.SelectionStart = 1;
            description.SelectionEnd = 3;
            PressCommandEnter(dialog);

            description.Text.Should().Be("a\r\nd");
        });
    }

    private static void WithDescriptionDialog(Action<Window, TextBox, TextDocument> check)
    {
        const string source = "Public Sub Total()\nEnd Sub\n";
        var document = new TextDocument(source);
        var localization = Substitute.For<ILocalizationService>();
        localization.GetString(Arg.Any<string>()).Returns(c => c.Arg<string>());
        var vm = new ProcedureAttributesViewModel(source, 0, 0, (_, edits) =>
        {
            foreach (var edit in edits.OrderByDescending(e => e.Offset))
                document.Replace(edit.Offset, edit.Length, edit.Text);
            return true;
        }, localization, [], _ => Task.FromResult(false));
        var view = new ProcedureAttributesView { DataContext = vm };
        var dialog = new Window { Content = view };
        vm.CloseRequested += _ => dialog.Close();
        try
        {
            dialog.Show();
            Pump();
            var description = view.FindControl<TextBox>("DescriptionBox")!;
            description.Focus().Should().BeTrue();
            check(dialog, description, document);
        }
        finally { dialog.Close(); }
    }

    private static void TypeTwoDescriptionLines(Window dialog)
    {
        dialog.KeyTextInput("ab");
        PressCommandEnter(dialog);
        if (dialog.IsVisible)
        {
            dialog.KeyTextInput("cd");
            Pump();
        }
    }

    private static void PressCommandEnter(Window dialog)
    {
        var command = Application.Current!.PlatformSettings!.HotkeyConfiguration.CommandModifiers;
        dialog.KeyPress(Key.Enter, (RawInputModifiers)command, PhysicalKey.Enter, null);
        if (dialog.IsVisible)
            dialog.KeyRelease(Key.Enter, (RawInputModifiers)command, PhysicalKey.Enter, null);
        Pump();
    }

    // The advanced section and a long member name each widen the field column past 319 units, where a box held at a fixed
    // MaxWidth was drawn centred (#6293).
    [AvaloniaTheory]
    [InlineData("", false, false)]
    [InlineData("ab", false, false)]
    [InlineData("", true, false)]
    [InlineData("ab", true, false)]
    [InlineData("", false, true)]
    public void Description_spans_the_same_column_as_Name(string text, bool advanced, bool longName)
    {
        var source = longName
            ? "Public Sub AnUnusuallyLongProcedureNameThatKeepsGoingWellPastTheNameBoxWidth()\nEnd Sub\n"
            : "Public Sub Total()\nEnd Sub\n";
        var dialog = CreateSizedDialog(source, out var vm);
        vm.Advanced = advanced;
        dialog.SetRenderScaling(1.5);
        var view = (ProcedureAttributesView)dialog.Content!;
        try
        {
            dialog.Show();
            Pump();
            var description = view.FindControl<TextBox>("DescriptionBox")!;
            var name = view.FindControl<ComboBox>("MemberName")!;
            if (text.Length != 0)
            {
                description.Focus().Should().BeTrue();
                dialog.KeyTextInput(text);
                Pump();
            }

            description.Text.Should().Be(text);
            description.Bounds.Width.Should().Be(name.Bounds.Width);
            description.Bounds.X.Should().Be(name.Bounds.X);
        }
        finally { dialog.Close(); }
    }

    [AvaloniaFact]
    public void A_long_description_wraps_rather_than_widening_the_dialog()
    {
        const string source = "Public Sub Total()\nEnd Sub\n";
        var dialog = CreateSizedDialog(source, out _);
        dialog.SetRenderScaling(1.5);
        var view = (ProcedureAttributesView)dialog.Content!;
        try
        {
            dialog.Show();
            Pump();
            var description = view.FindControl<TextBox>("DescriptionBox")!;
            var width = dialog.ClientSize.Width;
            var height = description.Bounds.Height;
            var text = string.Join(" ", Enumerable.Repeat("word", 51));
            description.Focus().Should().BeTrue();
            dialog.KeyTextInput(text);
            Pump();

            description.Text.Should().Be(text);
            dialog.ClientSize.Width.Should().Be(width);
            description.Bounds.Height.Should().BeGreaterThan(height);
        }
        finally { dialog.Close(); }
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

    [AvaloniaFact]
    public void Advanced_with_a_Data_Binding_refusal_fits_the_working_area_in_every_shipped_pack()
    {
        const string source = "Public Property Get Total() As Long\nAttribute Total.VB_MemberFlags = \"20\"\n    Total = 1\nEnd Property\n";
        const string refusalKey = "Str.Dialog.ProcedureAttributes.Refused.DataBindingFlags";
        using var scope = new AwesomeAssertions.Execution.AssertionScope();
        var packs = AssetLoader.GetAssets(new Uri("avares://HexIDE/Localization/Packs/"), null).ToArray();
        packs.Should().NotBeEmpty();
        var shipped = new LocalizationService();
        foreach (var pack in packs)
        {
            var id = System.IO.Path.GetFileNameWithoutExtension(pack.AbsolutePath);
            shipped.TryResolveMap(id, out var strings, out var direction).Should().BeTrue(id);
            var localization = Substitute.For<ILocalizationService>();
            localization.GetString(Arg.Any<string>()).Returns(call => strings[call.Arg<string>()]);
            var vm = new ProcedureAttributesViewModel(source, 0, 0, (_, _) => true, localization, [], _ => Task.FromResult(false))
                { Advanced = true };
            var view = new ProcedureAttributesView { DataContext = vm };
            var window = new DialogWindow
            {
                Content = view,
                DataContext = vm,
                SizeToContent = SizeToContent.WidthAndHeight,
                FlowDirection = direction == "rtl" ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
            };
            foreach (var (key, value) in strings.Where(pair => pair.Key.StartsWith("Str.Dialog.ProcedureAttributes.", StringComparison.Ordinal)))
                window.Resources[key] = value;
            window.SetRenderScaling(1.5);
            try
            {
                window.Show();
                Pump();
                view.GetVisualDescendants().OfType<Expander>().Single().IsExpanded.Should().BeTrue(id);
                vm.DataBound = true;
                Pump();
                var refusal = view.FindControl<TextBlock>("RefusalText")!;
                refusal.Text.Should().Be(strings[refusalKey], id);
                if (id == "en")
                    refusal.TextLayout.TextLines.Should().HaveCount(2);

                // Measure without a height cap so a clipped refusal cannot make the dialog appear to fit (#6310).
                var width = window.ClientSize.Width;
                width.Should().BeLessThanOrEqualTo(900, id);
                view.Measure(new Size(width, double.PositiveInfinity));
                // The budget is a reference screen's working area less the dialog's title bar, and the text is measured
                // with the platform's own fonts.
                // - Windows and Linux: 630, a 1920×1080 screen at 150% on Windows (672 units) less the frame (#6310).
                // - macOS: 675. HexIDE needs macOS 13 (scripts/macos-bundle.sh), which runs on the 12-inch MacBook, the
                //   smallest built-in screen, 1280×800 points by default. Measured on Khitomer (macOS 15.7.8), the menu
                //   bar takes 25 points, the default Dock 72 and a title bar 28: 800 - 25 - 72 - 28 = 675. macOS 27.2.1
                //   on Kronos takes 30, 90 and 32, but no Mac that runs it has a built-in screen that small: reasoned,
                //   not measured.
                // macOS's CJK fallback fonts set taller lines: on Kronos, zh-Hans measured 656.67, ja 644 and zh-Hant
                // 625.33, where Windows gave 594.67, 592 and 592.67 (#6352).
                view.DesiredSize.Height.Should().BeLessThanOrEqualTo(OperatingSystem.IsMacOS() ? 675 : 630, id);
            }
            finally { window.Close(); }
        }
    }

    private static double OpenedWidth(string source, out string refusal)
    {
        var window = CreateSizedDialog(source, out var vm);
        try
        {
            window.Show();
            Pump();
            refusal = vm.Refusal;
            return window.ClientSize.Width;
        }
        finally { window.Close(); }
    }

    private static Window CreateSizedDialog(string source, out ProcedureAttributesViewModel vm)
    {
        Dictionary<string, string> english;
        using (var stream = Avalonia.Platform.AssetLoader.Open(new Uri("avares://HexIDE/Localization/Packs/en.json")))
            english = System.Text.Json.JsonSerializer.Deserialize(stream, LocalizationJsonContext.Default.LanguagePackRecord)!.Strings!;
        var localization = Substitute.For<ILocalizationService>();
        localization.GetString(Arg.Any<string>()).Returns(c => english.GetValueOrDefault(c.Arg<string>(), c.Arg<string>()));
        vm = new ProcedureAttributesViewModel(source, 0, 0, (_, _) => true, localization, [], _ => Task.FromResult(false));
        var window = new Window { Content = new ProcedureAttributesView { DataContext = vm }, SizeToContent = SizeToContent.WidthAndHeight };
        foreach (var (key, value) in english)
            window.Resources[key] = value;
        return window;
    }

    private static void Pump()
    {
        var context = System.Threading.ExecutionContext.Capture();
        Dispatcher.UIThread.RunJobs();
        if (context is not null) System.Threading.ExecutionContext.Restore(context);
    }
}
