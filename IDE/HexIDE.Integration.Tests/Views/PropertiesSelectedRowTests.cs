using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.VisualTree;
using Classic.CommonControls;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Runtime.Components;
using HexIDE.VisualDesigner;
using HexIDE.VisualDesigner.Views;

namespace HexIDE.Integration.Tests.Views;

/// <summary>
/// The Properties window draws the selected property's name in the highlight. Each row paints its own cells over its list
/// item, so nothing showed which one was selected.
/// </summary>
public class PropertiesSelectedRowTests
{
    [AvaloniaTheory]
    [InlineData("AlphabeticPropertiesTab", "AlphabeticProperties")]
    [InlineData("CategorizedPropertiesTab", "CategorizedProperties")]
    public void Only_the_selected_propertys_name_is_drawn_in_the_highlight(string tab, string listName)
    {
        var vm = new PropertiesToolViewModel(Substitute.For<IDocumentDockService>(), Substitute.For<IEventBus>(),
            Substitute.For<IWindowManager>(), Substitute.For<ILocalizationService>());
        var back = new PropertyViewModel(vm, VBProperties.BackColorProperty, null);
        var caption = new PropertyViewModel(vm, VBProperties.CaptionProperty, null);
        foreach (var property in new[] { back, caption })
        {
            vm.Properties.Add(property);
            vm.CategorizedProperties.Add(property);
        }
        var view = new PropertiesToolView { DataContext = vm };
        var window = new Window { Content = view, Width = 400, Height = 300 };
        window.Resources[SystemColors.ControlBrushKey] = Brushes.Silver;
        window.Resources[SystemColors.HighlightBrushKey] = Brushes.Navy;
        window.Resources[SystemColors.HighlightTextBrushKey] = Brushes.Yellow;
        try
        {
            window.Show();
            view.FindControl<TabItem>(tab)!.IsSelected = true;
            window.UpdateLayout();
            var list = view.FindControl<ListBox>(listName)!;

            foreach (var (selected, other) in new[] { (back, caption), (caption, back) })
            {
                list.SelectedItem = selected;
                window.UpdateLayout();

                Cell(list, selected).Background.Should().BeSameAs(Brushes.Navy);
                Name(list, selected).Foreground.Should().BeSameAs(Brushes.Yellow);
                Cell(list, other).Background.Should().BeSameAs(Brushes.Silver);
                Name(list, other).Foreground.Should().NotBeSameAs(Brushes.Yellow);
            }
        }
        finally { window.Close(); }
    }

    private static TextBlock Name(ListBox list, PropertyViewModel property)
        => list.ContainerFromItem(property)!.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == property.Name);

    private static Border Cell(ListBox list, PropertyViewModel property)
        => (Border)Name(list, property).GetVisualParent()!;
}
