using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.IDE;
using HexIDE.Imaging;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Runtime;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Running;
using HexIDE.Runtime.Serialization;
using HexIDE.VisualDesigner;

namespace HexIDE.Integration.Tests.Views;

public class FormPreviewTests
{
    private sealed class Sink : IDeserializeErrorSink { public void LogError(string message) { } }

    // The designer previews through the run engine it's given (#5633): the provider's interpreter, registered as the IDE
    // registers it, where a test previews.
    private static (FormEditViewModel Vm, FormDefinition Form) Designer(IWindowManager? windows = null, RunEngineForwarder? engine = null)
    {
        var form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), """
            VERSION 5.00
            Begin VB.Form Form1
               Caption = "Layout"
               ClientWidth = 4800
               ClientHeight = 3600
               Begin VB.CommandButton Command1
                  Caption = "Original"
                  Left = 300
                  Top = 450
                  Width = 1500
                  Height = 450
                  TabIndex = 1
               End
               Begin VB.TextBox Text1
                  Text = "Design text"
                  TabIndex = 0
                  TabStop = 0
               End
               Begin VB.Menu Menu1
                  Caption = "Menu"
               End
            End
            Private Sub Form_Load()
                Command1.Caption = "Load ran"
            End Sub
            Private Sub Command1_Click()
                Command1.Caption = "Click ran"
            End Sub
            Private Sub Form_Resize()
                Command1.Caption = "Resize ran"
            End Sub
            Private Sub Form_QueryUnload(Cancel As Integer, UnloadMode As Integer)
                Cancel = True
            End Sub
            """, new Sink())!;
        var vm = new FormEditViewModel(null!, Substitute.For<IEventBus>(), Substitute.For<IProjectService>(),
            null!, windows ?? Substitute.For<IWindowManager>(), Substitute.For<ISettingsService>(), Substitute.For<ILocalizationService>())
        {
            RunEngine = engine,
        }.Initialize(form);
        return (vm, form);
    }

    private static async Task<VBFormRuntime> Preview(FormEditViewModel vm)
    {
        VBFormRuntime? window = null;
        using var opened = Window.WindowOpenedEvent.AddClassHandler<VBFormRuntime>((w, _) => window = w);
        await vm.PreviewForm();
        window.Should().NotBeNull("the designer command must open a live preview window");
        return window!;
    }

    [AvaloniaFact]
    public async Task Unsupported_runtime_content_is_reported_without_opening_a_preview()
    {
        var windows = Substitute.For<IWindowManager>();
        using var engine = new DesignerRunEngine();
        var (vm, _) = Designer(windows, engine.Forwarder);
        vm.Form.Instance.UnknownRawProperties.Add(new("DataSource", ["DataSource = \"Data1\""]));
        VBFormRuntime? preview = null;
        using var opened = Window.WindowOpenedEvent.AddClassHandler<VBFormRuntime>((w, _) => preview = w);
        await vm.PreviewForm();
        preview.Should().BeNull();
        await windows.Received().MessageBox(Arg.Is<string>(s => s.Contains("data binding")), Arg.Any<string>(),
            MessageBoxButtons.Ok, MessageBoxIcon.Error);
    }

    private static FormEditViewModel DesignerWithTabPictures(IWindowManager windows, RunEngineForwarder engine,
        byte[] bitmap, int pictures)
    {
        var header = Convert.FromHexString("0452E30B918FCE119DE300AA004BB8516C740000");
        byte[] record = [.. BitConverter.GetBytes(24 + bitmap.Length), .. header,
            .. BitConverter.GetBytes(bitmap.Length), .. bitmap];
        var lines = Enumerable.Range(0, pictures).Select(i => $"TabPicture({i}) = \"Form1.frx\":{i * record.Length:X4}");
        var source = $$"""
            VERSION 5.00
            Begin VB.Form Form1
               ClientWidth = 6000
               ClientHeight = 4000
               Begin TabDlg.SSTab SSTab1
                  Width = 4995
                  Height = 3195
                  TabHeight = 1000
                  {{string.Join("\n", lines)}}
               End
            End
            Attribute VB_Name = "Form1"
            """;
        var form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), source, new Sink(),
            FrxDeserializer.Read(Enumerable.Range(0, pictures).SelectMany(_ => record).ToArray(), source))!;
        return new FormEditViewModel(null!, Substitute.For<IEventBus>(), Substitute.For<IProjectService>(),
            null!, windows, Substitute.For<ISettingsService>(), Substitute.For<ILocalizationService>())
        {
            RunEngine = engine,
        }.Initialize(form);
    }

    [AvaloniaFact]
    public async Task Preview_Form_draws_a_saved_tab_bitmap_with_the_preview_limit()
    {
        using var engine = new DesignerRunEngine();
        var bitmap = File.ReadAllBytes(Path.Combine(RepoTree.Root(), "corpus", "inbox-controls", "input",
            "imagelist", "pictures", "r16.bmp"));
        using var vm = DesignerWithTabPictures(Substitute.For<IWindowManager>(), engine.Forwarder, bitmap, 1);
        var preview = await Preview(vm);
        try
        {
            using var frame = preview.CaptureRenderedFrame();
            frame.Should().NotBeNull();
            var picture = preview.GetVisualDescendants().OfType<VBSSTab>().Single().TabPicture(0);
            picture.Limit.Should().Be(PictureLimits.Preview);
            picture.Bitmap!.PixelSize.Width.Should().Be(16);
        }
        finally { preview.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Preview_Form_reports_each_undecodable_tab_picture_once(int pictures)
    {
        var windows = Substitute.For<IWindowManager>();
        var localization = Substitute.For<ILocalizationService>();
        localization.GetString("Str.Designer.PreviewForm").Returns("Preview Form");
        var firstDialog = new TaskCompletionSource<MessageBoxResult>();
        windows.MessageBox(Arg.Any<string>(), "Preview Form", MessageBoxButtons.Ok, MessageBoxIcon.Error)
            .Returns(firstDialog.Task, Task.FromResult(MessageBoxResult.Ok));
        var host = new ProgramHost(windows, localization);
        using var engine = new DesignerRunEngine(engine: services =>
            new InterpreterRunEngine(TestRunners.Services(host, windows: services.Dialogs)));
        using var vm = DesignerWithTabPictures(windows, engine.Forwarder, "BM"u8.ToArray(), pictures);
        var preview = await Preview(vm);
        try
        {
            _ = windows.DidNotReceive().MessageBox(Arg.Any<string>(), Arg.Any<string>(),
                MessageBoxButtons.Ok, MessageBoxIcon.Error);
            using var firstFrame = preview.CaptureRenderedFrame();
            firstFrame.Should().NotBeNull();
            Dispatcher.UIThread.RunJobs();
            _ = windows.Received(1).MessageBox(Arg.Any<string>(), "Preview Form", MessageBoxButtons.Ok, MessageBoxIcon.Error);
            firstDialog.SetResult(MessageBoxResult.Ok);
            Dispatcher.UIThread.RunJobs();
            await windows.Received(pictures).MessageBox(Arg.Is<string>(s => s.EndsWith("(#4882)", StringComparison.Ordinal)),
                "Preview Form", MessageBoxButtons.Ok, MessageBoxIcon.Error);

            var tab = preview.GetVisualDescendants().OfType<VBSSTab>().Single();
            tab.Caption(0, "Updated");
            using var secondFrame = preview.CaptureRenderedFrame();
            secondFrame.Should().NotBeNull();
            Dispatcher.UIThread.RunJobs();
            await windows.Received(pictures).MessageBox(Arg.Any<string>(), Arg.Any<string>(),
                MessageBoxButtons.Ok, MessageBoxIcon.Error);
        }
        finally
        {
            preview.Close();
            firstDialog.TrySetResult(MessageBoxResult.Ok);
        }
    }

    [AvaloniaTheory]
    [InlineData("VB.Form", true)]
    [InlineData("VB.UserControl", false)]
    [InlineData("VB.PropertyPage", false)]
    public void Preview_command_is_available_only_for_forms(string rootType, bool visible)
    {
        var (vm, form) = Designer();
        form.UpdateRootTypeName(rootType);
        var view = new FormEditView { DataContext = vm };
        var button = view.FindControl<Button>("PreviewFormButton");
        button.Should().NotBeNull();
        button!.IsVisible.Should().Be(visible);
        button.Command.Should().NotBeNull();
    }

    [AvaloniaFact]
    public async Task Preview_uses_live_controls_with_runtime_layout_menus_and_tab_settings()
    {
        using var engine = new DesignerRunEngine();
        var (vm, form) = Designer(engine: engine.Forwarder);
        vm.Form.Instance.SetProperty(VBProperties.CaptionProperty, "Unsaved title");
        var preview = await Preview(vm);
        try
        {
            var button = preview.GetVisualDescendants().OfType<Button>().Single(b => VBProps.GetName(b) == "Command1");
            button.Content.Should().Be("Original");
            Canvas.GetLeft(button).Should().Be(20);
            Canvas.GetTop(button).Should().Be(30);
            button.Width.Should().Be(100);
            button.Height.Should().Be(30);
            KeyboardNavigation.GetTabIndex(button).Should().Be(1);
            var text = preview.GetVisualDescendants().OfType<TextBox>().Single();
            KeyboardNavigation.GetTabIndex(text).Should().Be(0);
            KeyboardNavigation.GetIsTabStop(text).Should().BeFalse();
            preview.GetVisualDescendants().OfType<MenuItem>().Should().Contain(m => m.Header!.ToString() == "Menu");
            preview.Height.Should().Be(240 + VBLoader.MenuBarHeight);
            preview.Title.Should().Be("Unsaved title");
            preview.Context.Interpreter.Should().BeNull();
            preview.Context.Program.Should().BeNull();
        }
        finally { preview.Close(); }
    }

    [AvaloniaFact]
    public async Task Interaction_resize_and_close_run_no_code_and_leave_designer_unchanged()
    {
        using var engine = new DesignerRunEngine();
        var (vm, form) = Designer(engine: engine.Forwarder);
        vm.ToggleLockControls();
        var undo = vm.UndoStack.UndoDescription;
        var components = form.Components.ToArray();
        var selected = vm.SelectedComponent;
        var modified = vm.IsModified;
        var code = form.Code;
        var preview = await Preview(vm);
        try
        {
            var button = preview.GetVisualDescendants().OfType<Button>().Single(b => VBProps.GetName(b) == "Command1");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            button.Content.Should().Be("Original", "neither Load nor Click may run");
            var text = preview.GetVisualDescendants().OfType<TextBox>().Single();
            text.Text = "Preview edit";
            preview.Width += 80;
            preview.Height += 40;
            button.Content.Should().Be("Original", "Resize may not run");
        }
        finally { preview.Close(); }
        preview.IsVisible.Should().BeFalse("QueryUnload must not run and cancel closing");
        form.Components.Should().Equal(components);
        form.Components.Single(c => c.GetPropertyOrDefault(VBProperties.NameProperty) == "Text1")
            .GetPropertyOrDefault(VBProperties.TextProperty).Should().Be("Design text");
        vm.Form.Width.Should().Be(320);
        vm.Form.Height.Should().Be(240);
        vm.SelectedComponent.Should().BeSameAs(selected);
        vm.IsModified.Should().Be(modified);
        form.Code.Should().Be(code);
        vm.UndoStack.CanUndo.Should().BeTrue();
        vm.UndoStack.UndoDescription.Should().Be(undo);
        vm.UndoStack.CanRedo.Should().BeFalse();
        form.LockControls.Should().BeTrue();
    }
}
