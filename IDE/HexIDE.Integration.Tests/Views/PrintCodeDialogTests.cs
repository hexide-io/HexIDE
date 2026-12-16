using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit;
using AvaloniaEdit.Editing;
using HexIDE.Bookmarks;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.Forms.Views;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Printing;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Integration.Tests.Views;

public class PrintCodeDialogTests
{
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Scope_dialog_uses_the_editor_selection_before_focus_moves(bool rectangular)
    {
        var folder = Directory.CreateTempSubdirectory();
        var pdf = Path.Combine(folder.FullName, "Module.pdf");
        var project = new ProjectDefinition(VBProjectType.EXE, "Project");
        var module = new ModuleDefinition(project, "Module", ModuleKind.StandardModule);
        module.RecordOriginalHeader("");
        var original = "' unsaved selection" + Environment.NewLine + string.Join(Environment.NewLine, Enumerable.Repeat("' remainder", 100));
        project.AddModule(module);
        var strings = new LocalizationService();
        strings.Apply("en");
        var settings = Substitute.For<ISettingsService>();
        settings.TabWidth.Returns(4);
        settings.EditorFontSize.Returns(16);
        settings.EditorFontFamily.Returns(OperatingSystem.IsWindows() ? "Consolas"
            : OperatingSystem.IsMacOS() ? "Menlo" : "DejaVu Sans Mono");
        var windows = Substitute.For<IWindowManager>();
        var editors = Substitute.For<IEditorService>();
        var projects = Substitute.For<IProjectService>();
        using var editor = new CodeEditorViewModel(windows, editors, projects, new EventBus(),
            Substitute.For<ILspClient>(), settings, Substitute.For<IStatusBarService>(), Substitute.For<IBookmarkService>(),
            Substitute.For<HexIDE.Debugging.IBreakpointService>(), Substitute.For<HexIDE.Runtime.Debugging.IDebugController>(),
            Substitute.For<HexIDE.Debugging.IRunScope>(), strings).Initialize(module);
        editor.ReplaceBody(original);
        editors.FindOpenCode(editor.Identity).Returns(editor);
        var view = new CodeEditorView { DataContext = editor };
        var focusTarget = new Button();
        var owner = new Window { Content = new DockPanel { Children = { focusTarget, view } }, Width = 800, Height = 500 };
        DockPanel.SetDock(focusTarget, Avalonia.Controls.Dock.Bottom);
        var desktop = Substitute.For<IClassicDesktopStyleApplicationLifetime>();
        desktop.MainWindow.Returns(owner);
        desktop.Windows.Returns(_ => new[] { owner }.Concat(owner.OwnedWindows).ToArray());
        var actualWindows = new WindowManager(strings);
        var locator = new ViewLocator();
        Application.Current!.DataTemplates.Add(locator);

        try
        {
            owner.Show();
            Dispatcher.UIThread.RunJobs();
            var control = view.FindControl<TextEditor>("TextEditor")!;
            var area = control.TextArea;
            area.Focus().Should().BeTrue();
            if (rectangular)
                area.Selection = new RectangleSelection(area, new TextViewPosition(1, 2), new TextViewPosition(2, 7));
            else
                control.Select(0, editor.Document.GetLineByNumber(1).Length);
            editor.SelectionLength.Should().BePositive();
            var wasModified = editor.IsModified;
            wasModified.Should().BeTrue();
            var focusMoved = false;
            area.LostFocus += (_, _) =>
            {
                focusMoved = true;
                area.ClearSelection();
            };
            windows.ShowDialog(Arg.Any<PrintScopeViewModel>()).Returns(async call =>
            {
                await Dispatcher.UIThread.InvokeAsync(() => focusTarget.Focus(NavigationMethod.Tab), DispatcherPriority.Input);
                return await actualWindows.ShowDialog(desktop, call.Arg<PrintScopeViewModel>());
            });
            windows.SaveFilePickerAsync(Arg.Is<FilePickerSaveOptions>(options => options.SuggestedFileName == "Module.pdf"))
                .Returns(pdf);
            var printing = new PrintCodeService(windows, editors, settings, strings, CultureInfo.GetCultureInfo("en-US"));
            var command = printing.CreatePrintCommand(() => new PrintContext(editor.Identity, project, editor));
            command.Execute(null);
            Dispatcher.UIThread.RunJobs();

            var dialog = owner.OwnedWindows.Should().ContainSingle().Subject;
            var scope = dialog.GetVisualDescendants().OfType<PrintScopeView>().Should().ContainSingle().Subject;
            focusMoved.Should().BeTrue();
            editor.SelectionLength.Should().Be(0);
            scope.FindControl<RadioButton>("SelectionRange")!.IsEnabled.Should().Be(!rectangular);
            scope.FindControl<RadioButton>("SelectionRange")!.IsChecked.Should().Be(!rectangular);
            scope.FindControl<RadioButton>("ModuleRange")!.IsChecked.Should().Be(rectangular);
            scope.FindControl<RadioButton>("CodeContent")!.IsChecked.Should().BeTrue();
            scope.FindControl<RadioButton>("FormImageContent")!.IsEnabled.Should().BeFalse();
            scope.FindControl<RadioButton>("FormTextContent")!.IsEnabled.Should().BeFalse();
            scope.GetVisualDescendants().OfType<TextBlock>().Should().Contain(text => text.Text == "PDF");
            Press(dialog, owner, rectangular ? Key.Escape : Key.Enter);
            await command.ExecutionTask!.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

            editor.IsModified.Should().Be(wasModified);
            editor.BufferBody.ReplaceLineEndings().Should().Be(original.ReplaceLineEndings());
            module.Code.Should().BeEmpty();
            if (rectangular)
                folder.EnumerateFileSystemInfos().Should().BeEmpty();
            else
            {
                File.Exists(pdf).Should().BeTrue("the stream selection was captured before the dialog took focus");
                var contents = Encoding.Latin1.GetString(File.ReadAllBytes(pdf));
                Regex.Matches(contents, @"/Type /Page\b").Should().ContainSingle();
                contents.Should().Contain("/MediaBox [0 0 612 792]");
            }
        }
        finally
        {
            foreach (var dialog in owner.OwnedWindows.ToArray())
                dialog.Close();
            owner.Close();
            Application.Current.DataTemplates.Remove(locator);
            folder.Delete(recursive: true);
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Setup_renders_and_routes_Escape_and_Enter_to_the_dialog(bool accept)
    {
        var strings = new LocalizationService();
        strings.Apply("en");
        var initial = PrintPageSetup.Defaults(CultureInfo.GetCultureInfo("en-GB"), "Monospace", 16);
        var model = new PrintSetupViewModel(initial, CultureInfo.InvariantCulture, strings, _ => true);
        var view = new ViewLocator().Build(model).Should().BeOfType<PrintSetupView>().Subject;
        view.DataContext = model;
        var owner = new Window();
        owner.Show();
        var dialog = new DialogWindow { Content = view, DataContext = model, SizeToContent = SizeToContent.WidthAndHeight };
        var pending = dialog.ShowDialog<bool>(owner);
        try
        {
            Dispatcher.UIThread.RunJobs();
            view.FindControl<ComboBox>("Paper")!.SelectedIndex.Should().Be((int)PrintPaper.A4);
            view.FindControl<ComboBox>("Orientation")!.SelectedIndex.Should().Be(0);
            view.GetLogicalDescendants().OfType<TextBox>().Select(box => box.Text)
                .Should().BeEquivalentTo("12.7", "12.7", "12.7", "12.7", "Monospace", "12");
            var size = view.FindControl<TextBox>("FontSizeInput")!;
            size.IsVisible.Should().BeTrue();
            size.Focus().Should().BeTrue();
            size.Text = "17";
            Press(dialog, owner, accept ? Key.Enter : Key.Escape);
            (await pending.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken)).Should().Be(accept);
            (model.Accepted?.FontSize).Should().Be(accept ? 17d : null);
        }
        finally
        {
            dialog.Close();
            owner.Close();
        }
    }

    private static void Press(Window dialog, Window owner, Key key)
    {
        var physical = key == Key.Enter ? PhysicalKey.Enter : PhysicalKey.Escape;
        dialog.KeyPress(key, RawInputModifiers.None, physical, null);
        owner.KeyRelease(key, RawInputModifiers.None, physical, null);
        Dispatcher.UIThread.RunJobs();
    }
}
