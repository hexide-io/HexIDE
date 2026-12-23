using System;
using System.ComponentModel;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using HexIDE.Events;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.VisualDesigner;
using HexIDE.VisualDesigner.Views;

namespace HexIDE.Integration.Tests.Views;

/// <summary>
/// The Properties window keeps its selected property when another control is selected, and when the focus moves to it from the
/// designer. Refilling the list used to clear the selection, and the document service's every announcement refilled it.
/// </summary>
public sealed class PropertiesSelectionKeptTests : IDisposable
{
    private const string Source = "VERSION 5.00\r\nBegin VB.Form Form1\r\n   ClientHeight = 3300\r\n   ClientWidth = 4000\r\n"
        + "   Begin VB.CommandButton Command1\r\n      Caption = \"One\"\r\n      Height = 495\r\n      HelpContextID = 5\r\n      Left = 120\r\n      Top = 120\r\n      Width = 1215\r\n   End\r\n"
        + "   Begin VB.CommandButton Command2\r\n      Caption = \"Two\"\r\n      Height = 495\r\n      HelpContextID = 5\r\n      Left = 120\r\n      Top = 720\r\n      Width = 1215\r\n   End\r\n"
        + "   Begin VB.Label Label1\r\n      Caption = \"Three\"\r\n      Height = 495\r\n      Left = 120\r\n      Top = 1320\r\n      Width = 1215\r\n   End\r\n"
        + "End\r\nAttribute VB_Name = \"Form1\"\r\n";

    private readonly EventBus bus = new();
    private readonly IDocumentDockService dock = Substitute.For<IDocumentDockService>();
    private readonly FormEditViewModel designer;
    private readonly PropertiesToolViewModel grid;
    private readonly PropertiesToolView view;
    private readonly Window window;

    public PropertiesSelectionKeptTests()
    {
        var format = new Vb6ProjectFileFormat();
        var project = new ProjectDefinition(VBProjectType.EXE, "P") { Format = format };
        var form = format.ReadForm(project, Source, null, Substitute.For<IDeserializeErrorSink>())!;
        var localization = Substitute.For<ILocalizationService>();
        designer = new FormEditViewModel(null!, bus, Substitute.For<IProjectService>(), Substitute.For<IEditorService>(),
            Substitute.For<IWindowManager>(), Substitute.For<ISettingsService>(), localization).Initialize(form);
        Select("Command1");
        dock.ActiveDocument.Returns(designer);
        grid = new PropertiesToolViewModel(dock, bus, Substitute.For<IWindowManager>(), localization);
        view = new PropertiesToolView { DataContext = grid };
        window = new Window { Content = view, Width = 400, Height = 600 };
        window.Show();
    }

    public void Dispose()
    {
        window.Close();
        designer.Dispose();
    }

    private void Select(string control)
        => designer.SelectedComponent = designer.AllComponents.Single(component => component.Name == control);

    private ListBox Show(string tab, string list)
    {
        view.FindControl<TabItem>(tab)!.IsSelected = true;
        window.UpdateLayout();
        return view.FindControl<ListBox>(list)!;
    }

    [AvaloniaTheory]
    [InlineData("AlphabeticPropertiesTab", "AlphabeticProperties")]
    [InlineData("CategorizedPropertiesTab", "CategorizedProperties")]
    public void Selecting_another_control_keeps_the_property_selected(string tab, string listName)
    {
        var list = Show(tab, listName);
        list.SelectedItem = grid.Properties.Single(row => row.ModelledProperty == VBProperties.WidthProperty);

        Select("Command2");
        window.UpdateLayout();

        var width = grid.Properties.Single(row => row.ModelledProperty == VBProperties.WidthProperty);
        grid.SelectedProperty.Should().BeSameAs(width);
        list.SelectedItem.Should().BeSameAs(width);
    }

    // Falling back to Caption here would put the next key typed into a caption nobody chose. A form's BorderStyle and a label's
    // are two properties of one name, and HelpContextID is a line HexIDE only carries, with no property behind its row.
    [AvaloniaTheory]
    [InlineData("Form1", "BorderStyle", "Label1")]
    [InlineData("Label1", "BorderStyle", "Form1")]
    [InlineData("Command1", "HelpContextID", "Command2")]
    public void Selecting_another_control_keeps_the_property_of_that_name(string from, string name, string to)
    {
        Select(from);
        window.UpdateLayout();
        var list = Show("AlphabeticPropertiesTab", "AlphabeticProperties");
        list.SelectedItem = grid.Properties.Single(row => row.Name == name);

        Select(to);
        window.UpdateLayout();

        var same = grid.Properties.Single(row => row.Name == name);
        grid.SelectedProperty.Should().BeSameAs(same);
        list.SelectedItem.Should().BeSameAs(same);
    }

    // As VB6 does (docs/vb6-fidelity-oracle/which-property-is-selected-for-another-control.md).
    [AvaloniaFact]
    public void A_control_without_the_property_selects_its_caption_which_is_then_the_one_kept()
    {
        Select("Form1");
        window.UpdateLayout();
        grid.SelectedProperty = grid.Properties.Single(row => row.Name == "BorderStyle");

        var selected = new[] { "Command1", "Label1" }.Select(control =>
        {
            Select(control);
            window.UpdateLayout();
            return grid.SelectedProperty?.Name;
        }).ToArray();

        selected.Should().Equal("Caption", "Caption");
    }

    [AvaloniaFact]
    public void Announcing_the_same_module_again_keeps_its_row_and_shows_its_name_now()
    {
        var list = Show("AlphabeticPropertiesTab", "AlphabeticProperties");
        var module = new ModuleDefinition(designer.FormDefinition!.Owner, "Module1", ModuleKind.StandardModule);
        bus.Publish(new ModulePropertiesSelectedEvent(module));
        window.UpdateLayout();
        var row = grid.Properties.Should().ContainSingle().Subject;

        module.Name = "Renamed";
        bus.Publish(new ModulePropertiesSelectedEvent(module));
        window.UpdateLayout();

        grid.Properties.Should().ContainSingle().Which.Should().BeSameAs(row, "a click on it that moved the focus here is still on its way");
        ((PropertyViewModel)row).Value.Should().Be("Renamed");
        list.SelectedItem.Should().BeSameAs(row);
    }

    [AvaloniaTheory]
    [InlineData("AlphabeticPropertiesTab", "AlphabeticProperties")]
    [InlineData("CategorizedPropertiesTab", "CategorizedProperties")]
    public void Announcing_the_same_document_again_keeps_the_rows_and_the_selection(string tab, string listName)
    {
        var list = Show(tab, listName);
        var rows = grid.Properties.ToArray();
        var width = rows.Single(row => row.ModelledProperty == VBProperties.WidthProperty);
        list.SelectedItem = width;

        // As the document service does at each change of focus, a click in this window's among them.
        dock.PropertyChanged += Raise.Event<PropertyChangedEventHandler>(dock, new PropertyChangedEventArgs(nameof(IDocumentDockService.ActiveDocument)));
        window.UpdateLayout();

        grid.Properties.Should().Equal(rows);
        list.SelectedItem.Should().BeSameAs(width);
    }

    [AvaloniaFact]
    public void Filtering_keeps_a_selected_property_that_still_matches()
    {
        var list = Show("AlphabeticPropertiesTab", "AlphabeticProperties");
        var width = grid.Properties.Single(row => row.ModelledProperty == VBProperties.WidthProperty);
        list.SelectedItem = width;

        grid.FilterText = "Wid";
        window.UpdateLayout();
        list.SelectedItem.Should().BeSameAs(width);

        grid.FilterText = "Caption";
        window.UpdateLayout();
        grid.SelectedProperty.Should().BeNull();
    }
}
