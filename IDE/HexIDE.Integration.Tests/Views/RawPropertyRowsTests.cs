using System;
using System.Linq;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Classic.CommonControls;
using HexIDE.Controls;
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

public class RawPropertyRowsTests
{
    private sealed class Sink : IDeserializeErrorSink
    {
        public void LogError(string message) => throw new InvalidOperationException(message);
    }

    [AvaloniaTheory]
    [InlineData("AlphabeticPropertiesTab", "AlphabeticProperties")]
    [InlineData("CategorizedPropertiesTab", "CategorizedProperties")]
    public void Unreadable_caption_uses_grey_text_and_does_not_accept_typing(string tab, string listName)
    {
        // #6731's carried Caption has a malformed dollar-prefixed companion record.
        const string source = "VERSION 5.00\r\nBegin VB.Form Form1\r\n   ClientHeight = 3300\r\n   ClientWidth = 4000\r\n"
            + "   Begin VB.Label Label1\r\n      Caption = $\"Form1.frx\":0000\r\n   End\r\nEnd\r\nAttribute VB_Name = \"Form1\"\r\n";
        var format = new Vb6ProjectFileFormat();
        var project = new ProjectDefinition(VBProjectType.EXE, "P") { Format = format };
        var form = format.ReadForm(project, source, Convert.FromHexString("02000000E9"), Substitute.For<IDeserializeErrorSink>())!;
        var instance = form.Components[1];
        var bus = new EventBus();
        var loc = Substitute.For<ILocalizationService>();
        loc.GetString("Str.Tool.Properties.Binary").Returns("(binary)");
        using var designer = new FormEditViewModel(null!, bus, Substitute.For<IProjectService>(),
            Substitute.For<IEditorService>(), Substitute.For<IWindowManager>(), Substitute.For<ISettingsService>(), loc)
            .Initialize(form);
        designer.SelectedComponent = designer.AllComponents.Single(c => c.Instance == instance);
        var dock = Substitute.For<IDocumentDockService>();
        dock.ActiveDocument.Returns(designer);
        var grid = new PropertiesToolViewModel(dock, bus, Substitute.For<IWindowManager>(), loc) { FilterText = "Caption" };
        var view = new PropertiesToolView { DataContext = grid };
        var window = new Window { Content = view, Width = 400, Height = 400 };
        try
        {
            window.Show();
            view.FindControl<TabItem>(tab)!.IsSelected = true;
            window.UpdateLayout();
            var list = view.FindControl<ListBox>(listName)!;
            var row = grid.Properties.Should().ContainSingle().Which;
            list.SelectedItem.Should().BeSameAs(row);
            var item = list.ContainerFromIndex(list.SelectedIndex)!;
            item.GetVisualDescendants().Should().NotContain(c => c is PropertyBox || c is TextBox || c is ComboBox || c is Button);
            var texts = item.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).ToArray();
            texts.Select(t => t.Text).Should().Equal("Caption", "(binary)");
            view.TryFindResource(SystemColors.GrayTextBrushKey, out var grey).Should().BeTrue();
            // The row is selected, so its name is drawn in the highlight. The value stays grey, as both are in any other row.
            view.TryFindResource(SystemColors.HighlightTextBrushKey, out var highlightText).Should().BeTrue();
            texts.Select(t => (object?)t.Foreground).Should().Equal(highlightText, grey);
            list.SelectedItem = null;
            window.UpdateLayout();
            texts.Should().OnlyContain(t => Equals(t.Foreground, grey));
            list.SelectedItem = row;

            item.Focus().Should().BeTrue();
            window.KeyTextInput("replacement");
            bus.Publish(new TextInputForPropertyEvent("replacement"));

            instance.TryGetBoxedProperty(VBProperties.CaptionProperty, out _).Should().BeFalse();
            instance.UnknownRawProperties.Should().ContainSingle(r => r.Name == "Caption").Which.Records![0]
                .Should().Equal(Convert.FromHexString("02000000E9"));
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData("AlphabeticPropertiesTab")]
    [InlineData("CategorizedPropertiesTab")]
    public void Raw_rows_use_grey_text_without_editors(string tab)
    {
        const string source = "VERSION 5.00\r\nBegin VB.Form Form1 \r\n   CarriedBinary = \"Form1.frx\":0000\r\n   CarriedValue = 5\r\n"
            + "   ClientHeight    =   3015\r\n   ClientWidth     =   4560\r\n"
            + "   ScaleHeight     =   3015\r\n   ScaleWidth      =   4560\r\nEnd\r\nAttribute VB_Name = \"Form1\"\r\n";
        byte[] companion = [1, 2, 3, 4];
        var form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"),
            source, new Sink(), FrxDeserializer.Read(companion, source))!;
        var bus = new EventBus();
        var loc = Substitute.For<ILocalizationService>();
        loc.GetString("Str.Tool.Properties.Binary").Returns("(binary)");
        using var designer = new FormEditViewModel(null!, bus, Substitute.For<IProjectService>(),
            Substitute.For<IEditorService>(), Substitute.For<IWindowManager>(), Substitute.For<ISettingsService>(), loc)
            .Initialize(form);
        var dock = Substitute.For<IDocumentDockService>();
        dock.ActiveDocument.Returns(designer);
        var grid = new PropertiesToolViewModel(dock, bus, Substitute.For<IWindowManager>(), loc);
        var view = new PropertiesToolView { DataContext = grid };
        var window = new Window { Content = view, Width = 400, Height = 400 };
        try
        {
            window.Show();
            view.FindControl<TabItem>(tab)!.IsSelected = true;
            grid.FilterText = "Carried";
            window.UpdateLayout();
            grid.CategorizedProperties.Should().HaveCount(2);
            var row = grid.CategorizedProperties.Single(p => p.AccessibleName == "CarriedValue");
            grid.GetType().GetProperty("SelectedProperty")!.SetValue(grid, row);
            window.UpdateLayout();
            var list = view.FindControl<ListBox>(tab == "AlphabeticPropertiesTab" ? "AlphabeticProperties" : "CategorizedProperties")!;
            var texts = list.GetVisualDescendants().OfType<TextBlock>()
                .Where(t => t.IsEffectivelyVisible && ReferenceEquals(t.DataContext, row)).ToArray();
            texts.Select(t => t.Text).Should().BeEquivalentTo(["CarriedValue", "5"]);
            view.TryFindResource(SystemColors.GrayTextBrushKey, out var grey).Should().BeTrue();
            // The selected row's name is drawn in the highlight.
            view.TryFindResource(SystemColors.HighlightTextBrushKey, out var highlightText).Should().BeTrue();
            texts.Single(t => t.Text == "CarriedValue").Foreground.Should().Be(highlightText);
            texts.Single(t => t.Text == "5").Foreground.Should().Be(grey);
            list.GetVisualDescendants().Where(c => grid.CategorizedProperties.Any(r => ReferenceEquals(c.DataContext, r)))
                .Should().NotContain(c => c is TextBox || c is ComboBox || c is Button);
            list.SelectedItem.Should().BeSameAs(row);
            list.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible)
                .Select(t => t.Text).Should().Contain("(binary)");
            designer.CommitLayout();
            var saved = new FormSerializer().Serialize(form, "Form1.frm");
            Encoding.UTF8.GetBytes(saved.frmText).Should().Equal(Encoding.UTF8.GetBytes(source));
            saved.frxContent.Should().Equal(companion);
        }
        finally { window.Close(); }
    }
}
