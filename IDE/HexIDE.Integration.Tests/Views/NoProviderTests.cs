using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Forms.ViewModels;
using HexIDE.Forms.Views;
using HexIDE.IDE;
using HexIDE.Infrastructure;
using HexIDE.Tools;
using HexIDE.Tools.ObjectBrowser;
using HexIDE.VisualDesigner.Views;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace HexIDE.Integration.Tests.Views;

public class NoProviderTests
{
    [AvaloniaTheory]
    [InlineData("Toolbox")]
    [InlineData("Properties")]
    [InlineData("Project Explorer")]
    [InlineData("Object Browser")]
    [InlineData("Immediate")]
    public Task The_shell_opens_each_tool_with_localized_text(string tool) => WithShell((_, window) =>
    {
        var (command, view) = tool switch
        {
            "Toolbox" => (ApplicationCommands.OpenToolBoxCommand, typeof(ToolBoxToolView)),
            "Properties" => (ApplicationCommands.OpenPropertiesCommand, typeof(PropertiesToolView)),
            "Project Explorer" => (ApplicationCommands.OpenProjectExplorerCommand, typeof(ProjectToolView)),
            "Object Browser" => (ApplicationCommands.OpenObjectBrowserCommand, typeof(ObjectBrowserToolView)),
            _ => (ApplicationCommands.OpenImmediateCommand, typeof(ImmediateToolView)),
        };
        command.CanExecute(null, window.MainView).Should().BeTrue();
        command.Execute(null, window.MainView);
        Layout(window);

        window.IsVisible.Should().BeTrue();
        window.GetVisualDescendants().Should().Contain(v => v.GetType() == view && v.IsEffectivelyVisible);
        var visibleText = VisibleText(window).ToArray();
        visibleText.Should().Contain(text => text.Contains(tool, StringComparison.Ordinal));
        visibleText.Should().NotContain(text => text.StartsWith("Str.", StringComparison.Ordinal));
        return Task.CompletedTask;
    });

    [AvaloniaFact]
    public Task The_toolbox_offers_only_the_cursor() => WithShell((setup, window) =>
    {
        ApplicationCommands.OpenToolBoxCommand.Execute(null, window.MainView);
        Layout(window);
        var toolbox = window.GetVisualDescendants().OfType<ToolBoxToolView>().Single(v => v.IsEffectivelyVisible);
        toolbox.GetVisualDescendants().OfType<Button>().Should().ContainSingle(b => b.IsEffectivelyVisible);
        setup.ToolBoxViewModel.Components.Should().ContainSingle().Which.Should().BeSameAs(setup.ToolBoxViewModel.Arrow);
        return Task.CompletedTask;
    });

    [AvaloniaFact]
    public Task Start_and_Make_are_disabled_and_F5_does_not_start_a_project() => WithShell((setup, window) =>
    {
        var main = window.MainView;
        var menu = main.GetVisualDescendants().OfType<Menu>().Single();
        var file = menu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, "_File"));
        file.IsSubMenuOpen = true;
        Layout(window);
        file.Items.OfType<MenuItem>().Single(item => item.Command == ApplicationCommands.MakeProjectCommand)
            .IsEffectivelyEnabled.Should().BeFalse();
        file.IsSubMenuOpen = false;
        var run = menu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, "_Run"));
        run.IsSubMenuOpen = true;
        Layout(window);
        run.Items.OfType<MenuItem>().Single(item => item.Command == ApplicationCommands.StartDefaultProjectCommand)
            .IsEffectivelyEnabled.Should().BeFalse();
        run.IsSubMenuOpen = false;

        main.Focusable = true;
        main.Focus().Should().BeTrue();
        window.KeyPress(Key.F5, RawInputModifiers.None, PhysicalKey.F5, null);
        Layout(window);
        setup.ProjectRunnerService.RunningProject.Should().BeNull();
        window.OwnedWindows.Should().BeEmpty();
        return Task.CompletedTask;
    });

    [AvaloniaFact]
    public Task Opening_a_vbp_names_its_missing_provider() => WithShell(async (setup, window) =>
    {
        var path = Path.Combine(Path.GetTempPath(), $"hexide-6063-{Guid.NewGuid():N}.vbp");
        File.WriteAllText(path, "Type=Exe\r\n");
        try
        {
            var open = setup.ProjectService.OpenProject(path);
            Layout(window);
            var dialog = window.OwnedWindows.Single();
            VisibleText(dialog).Should().Contain(text => text.Contains(Path.GetFileName(path), StringComparison.Ordinal)
                && text.Contains("Visual Basic 6.0", StringComparison.Ordinal));
            dialog.Close();
            await open;
            setup.ProjectManager.LoadedProjects.Should().BeEmpty();
        }
        finally { File.Delete(path); }
    });

    [AvaloniaFact]
    public Task The_New_tab_explains_why_there_are_no_templates() => WithShell(async (setup, window) =>
    {
        var create = setup.ProjectService.CreateNewProject();
        Layout(window);
        var dialog = window.OwnedWindows.Single();
        var view = dialog.GetVisualDescendants().OfType<NewProjectView>().Single();
        var model = (NewProjectViewModel)view.DataContext!;
        model.Templates.Should().BeEmpty();
        var message = view.FindControl<TextBlock>("NoProjectTemplates")!;
        message.IsEffectivelyVisible.Should().BeTrue();
        message.Text.Should().Be("No project type that's installed makes new projects. Open an existing project instead.");
        dialog.Close();
        await create;
        setup.ProjectManager.LoadedProjects.Should().BeEmpty();
    });

    private static string[] VisibleText(Window window) => window.GetVisualDescendants()
        .OfType<Control>().Where(control => control.IsEffectivelyVisible)
        .SelectMany(control => new object?[]
        {
            (control as TextBlock)?.Text,
            (control as AccessText)?.Text,
            (control as TextBox)?.PlaceholderText,
            (control as HeaderedContentControl)?.Header,
            (control as HeaderedSelectingItemsControl)?.Header,
            (control as ContentControl)?.Content,
            ToolTip.GetTip(control),
        }).OfType<string>().ToArray();

    private static void Layout(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static async Task WithShell(Func<DISetup, MainWindow, Task> check)
    {
        using var log = new CapturedErrors();
        var main = Static.MainView;
        var startup = Static.StartupProjectHook;
        var singleView = Static.SingleView;
        var recovery = Static.IsRecoveryMode;
        var app = Application.Current!;
        using var provider = ((TestApp)app).SuspendProvider();
        var locator = new ViewLocator();
        var lifetimeField = typeof(Application).GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
            .Single(field => field.FieldType == typeof(IApplicationLifetime));
        var previousLifetime = app.ApplicationLifetime;
        app.DataTemplates.Add(locator);
        try
        {
            Static.StartupProjectHook = null;
            Static.SingleView = false;
            // A normal session: recovery mode would leave out the settings and layout a no-provider session still reads.
            Static.IsRecoveryMode = false;
            await using var owned = new NoProviderComposition();
            app.Resources.MergedDictionaries.OfType<ResourceInclude>()
                .Should().NotContain(include => include.Source!.Host == "hexide.runtime");
            var setup = owned.Composition;
            setup.SettingsService.PromptForProjectOnStartup = false;
            setup.LocalizationService.Apply("en");
            var window = new MainWindow { Width = 1400, Height = 900, DataContext = setup.Root };
            Static.MainView = window.MainView;
            var desktop = Substitute.For<IClassicDesktopStyleApplicationLifetime>();
            desktop.MainWindow.Returns(window);
            desktop.Windows.Returns(_ => new[] { window }.Concat(window.OwnedWindows).ToArray());
            lifetimeField.SetValue(app, desktop);
            try
            {
                window.Show();
                Layout(window);
                await check(setup, window);
            }
            finally
            {
                foreach (var dialog in window.OwnedWindows.ToArray()) dialog.Close();
                window.Close();
                window.DataContext = null;
                Dispatcher.UIThread.RunJobs();
            }
        }
        finally
        {
            lifetimeField.SetValue(app, previousLifetime);
            app.DataTemplates.Remove(locator);
            Static.MainView = main;
            Static.StartupProjectHook = startup;
            Static.SingleView = singleView;
            Static.IsRecoveryMode = recovery;
        }
        log.Errors.Should().BeEmpty();
    }

    private sealed class CapturedErrors : IDisposable
    {
        private readonly ILogger previous = Log.Logger;
        private readonly Logger logger;
        public ConcurrentQueue<string> Errors { get; } = new();

        public CapturedErrors() => Log.Logger = logger = new LoggerConfiguration().WriteTo.Sink(new ErrorSink(Errors)).CreateLogger();

        private sealed class ErrorSink(ConcurrentQueue<string> errors) : ILogEventSink
        {
            public void Emit(LogEvent entry)
            {
                // Another test's leaked task, whenever a GC collects it (#8135).
                if (entry.MessageTemplate.Text == LoggingSetup.UnobservedTaskMessage) return;
                if (entry.Level >= LogEventLevel.Error) errors.Enqueue(entry.RenderMessage());
            }
        }

        public void Dispose()
        {
            Log.Logger = previous;
            logger.Dispose();
        }
    }
}
