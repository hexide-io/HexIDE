using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.Tools;
using HexIDE.VisualDesigner;
using HexIDE.VisualDesigner.Commands;
using HexIDE.VisualDesigner.Views;
using NSubstitute;

namespace HexIDE.Integration.Tests.Views;

/// <summary>
/// Exercises the designer side of the file-watcher reload: <see cref="FormEditViewModel.ReloadFromModel"/>
/// rebuilds the canvas from the (externally-reloaded) model and clears the undo stack. This is the
/// deterministic, headless counterpart to the MCP live verification of the file watcher.
/// </summary>
public class FileWatcherReloadTests
{
    private static readonly ProjectDefinition Project = new(VBProjectType.EXE, "P");

    private sealed class NullSink : IDeserializeErrorSink
    {
        public static readonly NullSink Instance = new();
        public void LogError(string _) { }
    }

    private static FormDefinition Deserialize(string source) =>
        new FormDeserializer().Deserialize(Project, source, NullSink.Instance)!;

    // The full ctor is used (not the previewer ctor) so ComputeTitle's localization isn't null; only the
    // deps Initialize/ReloadFromModel actually touch need to be real (event bus + localization).
    private static FormEditViewModel NewDesignerVm() => new(
        null!, Substitute.For<IEventBus>(), null!, null!, null!, null!, Substitute.For<ILocalizationService>());

    private const string OneLabel = """
        VERSION 5.00
        Begin VB.Form Form1
           Begin VB.Label Label1
              Caption         =   "Hi"
              Left            =   120
              Top             =   120
              Width           =   1000
              Height          =   240
           End
        End
        Attribute VB_Name = "Form1"
        """;

    private const string TwoControls = """
        VERSION 5.00
        Begin VB.Form Form1
           Begin VB.Label Label1
              Caption         =   "Hi"
              Left            =   120
              Top             =   120
              Width           =   1000
              Height          =   240
           End
           Begin VB.CommandButton Command1
              Caption         =   "OK"
              Left            =   120
              Top             =   480
              Width           =   1000
              Height          =   360
           End
        End
        Attribute VB_Name = "Form1"
        """;

    [AvaloniaFact]
    public void ReloadFromModel_RebuildsCanvas_AndClearsUndo()
    {
        var vm = NewDesignerVm();
        var form = Deserialize(OneLabel);
        vm.Initialize(form);
        vm.Components.Should().HaveCount(1); // Label1 (the form root is held in Form, not Components)

        // Dirty the designer so we can prove the reload clears the undo history.
        vm.UndoStack.Push(new LockControlsCommand(false, true));
        vm.CanUndo.Should().BeTrue();

        // Simulate the file watcher updating the model in place from a changed .frm on disk.
        var fresh = Deserialize(TwoControls);
        form.UpdateComponents(fresh.Components);
        form.UpdateCode(fresh.Code);

        vm.ReloadFromModel();

        vm.Components.Should().HaveCount(2);  // canvas rebuilt from the new model
        vm.CanUndo.Should().BeFalse();        // stale undo history discarded
    }

    private static string Sized(string caption, int width, int height, string colour) => $"""
        VERSION 5.00
        Begin VB.Form Form1
           BackColor       =   {colour}
           Caption         =   "{caption}"
           ClientHeight    =   {height}
           ClientLeft      =   60
           ClientTop       =   345
           ClientWidth     =   {width}
           LinkTopic       =   "Form1"
           ScaleHeight     =   {height}
           ScaleWidth      =   {width}
        End
        Attribute VB_Name = "Form1"
        """;

    // The form's own view model is a new one after a reload, and what the view binds to it has to follow (#8636).
    [AvaloniaFact]
    public void A_reloaded_form_is_drawn_with_its_new_caption_size_and_colour()
    {
        var form = Deserialize(Sized("Before", 4500, 3000, "&H000000FF&"));
        var settings = Substitute.For<ISettingsService>();
        settings.GridWidth.Returns(SettingsDefaults.GridWidth);
        var vm = new FormEditViewModel(null!, Substitute.For<IEventBus>(), Substitute.For<HexIDE.Projects.IProjectService>(),
            null!, null!, settings, Substitute.For<ILocalizationService>()).Initialize(form);
        var view = new FormEditView { DataContext = vm };
        var window = new Window { Width = 1000, Height = 800, Content = view };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            Drawn().Should().Be(("Before", new Size(300, 200), Colors.Red));

            form.UpdateComponents(Deserialize(Sized("After", 6000, 4500, "&H0000FF00&")).Components);
            vm.ReloadFromModel();
            Dispatcher.UIThread.RunJobs();
            Drawn().Should().Be(("After", new Size(400, 300), Colors.Lime));

            // As the Properties window sets them.
            vm.Form.Instance.SetProperty(VBProperties.CaptionProperty, "Later");
            vm.Form.Width = 500;
            Dispatcher.UIThread.RunJobs();
            Drawn().Should().Be(("Later", new Size(500, 300), Colors.Lime));
        }
        finally { window.Close(); }

        (string? Caption, Size Client, Color Colour) Drawn()
        {
            var client = view.FindControl<DockPanel>("FormClient")!;
            var caption = view.GetVisualDescendants().OfType<TextBlock>()
                .Single(text => text.Text is "Before" or "After" or "Later");
            return (caption.Text, client.Bounds.Size, ((ISolidColorBrush)client.Background!).Color);
        }
    }

    [AvaloniaFact]
    public void The_form_layout_window_follows_a_reloaded_form()
    {
        var form = Deserialize(Sized("Before", 4500, 3000, "&H000000FF&"));
        var tool = new FormLayoutToolViewModel(Substitute.For<IDocumentDockService>(), Substitute.For<IEventBus>(),
            Substitute.For<ILocalizationService>());
        tool.SetScreenBounds(1000, 1000);
        tool.SetCanvasSize(100, 100);
        tool.UpdateFromForm(form);
        (tool.ThumbWidth, tool.ThumbHeight).Should().Be((30d, 20d));

        form.UpdateComponents(Deserialize(Sized("After", 6000, 4500, "&H0000FF00&")).Components);
        (tool.ThumbWidth, tool.ThumbHeight).Should().Be((40d, 30d));

        form.Components[0].SetProperty(VBProperties.WidthProperty, 500);
        tool.ThumbWidth.Should().Be(50, "a change to the reloaded form counts as well");
    }
}
