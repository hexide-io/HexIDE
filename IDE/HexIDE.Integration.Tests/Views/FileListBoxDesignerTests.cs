using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Automation;
using HexIDE.Controls;
using HexIDE.Events;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.VisualDesigner;
using HexIDE.VisualDesigner.Views;

namespace HexIDE.Integration.Tests.Views;

public class FileListBoxDesignerTests
{
    private sealed class Sink : IDeserializeErrorSink
    {
        public void LogError(string message) { }
    }

    private static FormEditViewModel Designer(string? listName, out ToolBoxToolViewModel toolbox, out IDocumentDockService dock)
    {
        const string header = "VERSION 5.00\r\nBegin VB.Form Form1 \r\n"
            + "   ClientWidth     =   6000\r\n   ClientHeight    =   4500\r\n";
        var height = listName == "File" ? 480 : 315;
        var list = listName is null ? "" : $"   Begin VB.{listName}ListBox {listName}1 \r\n"
            + $"      Height          =   {height}\r\n      Left            =   2400\r\n      TabIndex        =   0\r\n"
            + "      Top             =   2010\r\n      Width           =   1215\r\n   End\r\n";
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var form = new FormDeserializer().Deserialize(project,
            header + list + "End\r\nAttribute VB_Name = \"Form1\"\r\n", new Sink())!;
        project.AddForm(form);

        dock = Substitute.For<IDocumentDockService>();
        var localization = Substitute.For<ILocalizationService>();
        toolbox = new ToolBoxToolViewModel(dock, InBoxRegistry.Create(), localization);
        var settings = Substitute.For<ISettingsService>();
        settings.AlignToGrid.Returns(true);
        settings.GridWidth.Returns(8);
        settings.GridHeight.Returns(8);
        var designer = new FormEditViewModel(toolbox, new EventBus(), Substitute.For<IProjectService>(),
            null!, null!, settings, localization).Initialize(form);
        dock.ActiveDocument.Returns(designer);
        toolbox.ShowProject(project);
        return designer;
    }

    private static string Save(FormEditViewModel designer)
    {
        designer.CommitLayout();
        return new FormSerializer().Serialize(designer.FormDefinition!, "Form1.frm").frmText;
    }

    [AvaloniaTheory]
    [InlineData("Drive", 315)]
    [InlineData("Dir", 315)]
    [InlineData("File", 480)]
    public async Task Double_clicking_a_filesystem_tool_places_its_control_and_saves_five_lines(string name, int height)
    {
        using var designer = Designer(null, out var toolbox, out _);
        var tools = toolbox.Components.ToList();
        var timer = tools.FindIndex(tool => tool.VBTypeName == "VB.Timer");
        tools.Skip(timer).Take(5).Select(tool => tool.VBTypeName)
            .Should().Equal("VB.Timer", "VB.DriveListBox", "VB.DirListBox", "VB.FileListBox", "VB.Shape");
        var tool = tools.Single(tool => tool.VBTypeName == $"VB.{name}ListBox");

        var window = new Window { Width = 350, Height = 220, Content = new ToolBoxToolView { DataContext = toolbox } };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var button = window.GetVisualDescendants().OfType<ToggleButton>()
                .Single(control => ReferenceEquals(control.DataContext, tool));
            // Hit testing uses the rendered frame. Give the headless window its first frame before clicking.
            using var frame = window.CaptureRenderedFrame();
            frame.Should().NotBeNull();
            var click = await UiAutomationDriver.FinishAsync(await UiAutomationDriver.InteractAsync(button, "click", "double"));
            click.Success.Should().BeTrue(click.Error);
            designer.Components.Should().ContainSingle(control => control.Name == name + "1");

            // The VB6 SP6 oracle's five fields and measured size (#164); position comes from designer placement.
            Save(designer).Should().MatchRegex(
                $@"   Begin VB\.{name}ListBox {name}1 \r\n"
                + $@"      Height          =   {height}\r\n      Left            =   \d+\r\n      TabIndex        =   0\r\n"
                + @"      Top             =   \d+\r\n      Width           =   1215\r\n   End\r\n");
        }
        finally { window.Close(); }
    }

    private static PropertiesToolViewModel Properties(FormEditViewModel designer, IDocumentDockService dock, string control = "File1")
    {
        var grid = new PropertiesToolViewModel(dock, new EventBus(), Substitute.For<IWindowManager>(),
            Substitute.For<ILocalizationService>());
        designer.SelectedComponent = designer.AllComponents.Single(c => c.Name == control);
        return grid;
    }

    [AvaloniaTheory]
    [InlineData("Drive")]
    [InlineData("Dir")]
    public void The_Properties_window_lists_the_filesystem_control_defaults(string name)
    {
        using var designer = Designer(name, out _, out var dock);
        var rows = Properties(designer, dock, name + "1").Properties
            .OfType<PropertyViewModel>().ToDictionary(row => row.Name, row => row.Value);
        rows.Should().Contain("Appearance", VBAppearance._3D)
            .And.Contain("BackColor", VBColor.FromSystemColor(VbSystemColor.Window))
            .And.Contain("ForeColor", VBColor.FromSystemColor(VbSystemColor.Windowtext))
            .And.Contain("Enabled", true).And.Contain("TabStop", true)
            .And.Contain("MousePointer", VBCursorType.Default);
    }

    [AvaloniaFact]
    public void The_Properties_window_lists_the_seven_measured_defaults()
    {
        using var designer = Designer("File", out _, out var dock);
        var rows = Properties(designer, dock).Properties.OfType<PropertyViewModel>().ToDictionary(row => row.Name, row => row.Value);
        rows.Should().Contain("Archive", true).And.Contain("Hidden", false).And.Contain("MultiSelect", VBMultiSelect.None)
            .And.Contain("Normal", true).And.Contain("Pattern", "*.*").And.Contain("ReadOnly", true).And.Contain("System", false);
    }

    [AvaloniaFact]
    public void Typing_the_Pattern_in_its_row_preserves_both_patterns_on_save()
    {
        using var designer = Designer("File", out _, out var dock);
        var grid = Properties(designer, dock);
        grid.FilterText = "Pattern";
        var row = grid.Properties.OfType<PropertyViewModel>().Single(p => p.Name == "Pattern");
        var view = new PropertiesToolView { DataContext = grid };
        var window = new Window { Content = view, Width = 400, Height = 400 };
        try
        {
            window.Show();
            view.FindControl<TabItem>("AlphabeticPropertiesTab")!.IsSelected = true;
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            var box = view.GetVisualDescendants().OfType<PropertyBox>()
                .Single(b => b.IsEffectivelyVisible && b.PropertyClass == row.PropertyClass);
            // Keep the real row binding and Enter handler, as RefusedPropertyRowsTests does.
            box.GenericTemplate = new FuncDataTemplate<object?>((_, _) =>
            {
                var text = new TextBox();
                text.Bind(TextBox.TextProperty, new Binding(nameof(PropertyBox.Object))
                {
                    RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor) { AncestorType = typeof(PropertyBox) },
                    Mode = BindingMode.TwoWay,
                    UpdateSourceTrigger = UpdateSourceTrigger.LostFocus,
                });
                return text;
            });
            box.Template = new FuncControlTemplate<PropertyBox>((_, scope) =>
                new Panel { Name = "PART_Panel" }.RegisterInNameScope(scope));
            window.UpdateLayout();
            var editor = box.GetVisualDescendants().OfType<TextBox>().Single();
            editor.Text.Should().Be("*.*");
            editor.Text = "*.txt;*.frm";
            UiAutomationDriver.PressKey(editor, "Enter", null).Success.Should().BeTrue();
            Save(designer).Should().Contain("      Pattern         =   \"*.txt;*.frm\"");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Setting_Archive_to_False_in_its_row_saves_the_VB6_Boolean()
    {
        using var designer = Designer("File", out _, out var dock);
        var row = Properties(designer, dock).Properties.OfType<PropertyViewModel>().Single(p => p.Name == "Archive");
        row.Value = false;
        Save(designer).Should().Contain("      Archive         =   0   'False");
    }
}
