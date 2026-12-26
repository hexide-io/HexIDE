using System.Linq;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Controls;
using HexIDE.Events;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.VisualDesigner;
using HexIDE.VisualDesigner.Views;

namespace HexIDE.Integration.Tests.Views;

public class ShapeDesignerTests
{
    // The absent BackColor row in docs/vb6-fidelity-oracle/a-rounded-shapes-corners.md (#8006).
    [AvaloniaFact]
    public void Properties_shows_Window_BackColor_for_a_Shape_with_no_saved_colour()
    {
        const string source = """
            VERSION 5.00
            Begin VB.Form Form1
               Begin VB.Shape Shape1
                  Left = 120
                  Top = 120
                  Width = 600
                  Height = 600
               End
            End
            Attribute VB_Name = "Form1"
            """;
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var form = new FormDeserializer().Deserialize(project, source, Substitute.For<IDeserializeErrorSink>())!;
        var bus = new EventBus();
        var loc = Substitute.For<ILocalizationService>();
        using var designer = new FormEditViewModel(null!, bus, Substitute.For<IProjectService>(),
            Substitute.For<IEditorService>(), Substitute.For<IWindowManager>(), Substitute.For<ISettingsService>(), loc)
            .Initialize(form);
        designer.SelectedComponent = designer.AllComponents.Single(c => c.Instance.BaseClass is ShapeComponentClass);
        var dock = Substitute.For<IDocumentDockService>();
        dock.ActiveDocument.Returns(designer);
        var grid = new PropertiesToolViewModel(dock, bus, Substitute.For<IWindowManager>(), loc) { FilterText = "BackColor" };
        var view = new PropertiesToolView { DataContext = grid };
        var window = new Window { Content = view, Width = 400, Height = 400 };
        try
        {
            window.Show();
            view.FindControl<TabItem>("AlphabeticPropertiesTab")!.IsSelected = true;
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            var row = view.GetVisualDescendants().OfType<PropertyBox>()
                .Should().ContainSingle(box => box.IsEffectivelyVisible && box.PropertyClass == VBProperties.BackColorProperty)
                .Which;
            row.Object.Should().Be(VBColor.FromSystemColor(VbSystemColor.Window));
        }
        finally { window.Close(); }
    }
}
