using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.VisualDesigner;

namespace HexIDE.Tests.ViewModels;

public class MenuPropertyNamesTests
{
    [Fact]
    public void Registered_classes_lookup_exactly_their_declared_properties()
    {
        var registry = InBoxRegistry.Create();
        foreach (var component in registry.Components.Concat(registry.LibraryControls.Select(c => c.Class))
                     .Concat([LineComponentClass.Instance, MenuComponentClass.Instance]))
            component.PropertiesByName.Keys.Should().BeEquivalentTo(component.Properties.Select(p => p.Name), component.VBTypeName);
    }

    [Theory]
    [InlineData(MenuPropertyNames.SubItems, typeof(List<ComponentInstance>))]
    [InlineData(MenuPropertyNames.Shortcut, typeof(string))]
    [InlineData(MenuPropertyNames.NegotiatePosition, typeof(int))]
    public void Each_name_resolves_on_the_provider_menu(string name, Type type)
    {
        var menuClass = MenuComponentClass.Instance;
        PropertyClass property = name switch
        {
            MenuPropertyNames.SubItems => MenuPropertyNames.SubItemsProperty,
            MenuPropertyNames.Shortcut => MenuPropertyNames.ShortcutProperty(menuClass),
            MenuPropertyNames.NegotiatePosition => MenuPropertyNames.NegotiatePositionProperty(menuClass),
            _ => throw new InvalidOperationException(name)
        };
        property.PropertyType.Should().Be(type);
        property.Should().BeSameAs(name == MenuPropertyNames.SubItems
            ? MenuComponentClass.SubItemsProperty : menuClass.PropertiesByName[name]);
    }

    [AvaloniaFact]
    public void A_menus_items_are_the_designers_own_view_models()
    {
        var child = new ComponentInstance(MenuComponentClass.Instance, "Item1");
        var children = new List<ComponentInstance> { child };
        var menu = new ComponentInstance(MenuComponentClass.Instance, "Menu1")
            .SetProperty(MenuComponentClass.SubItemsProperty, children);
        var form = new FormDefinition(TestHelpers.CreateProject(), FormComponentClass.Instance, "Form1");
        using var designer = new FormEditViewModel(null!, Substitute.For<IEventBus>(), Substitute.For<IProjectService>(),
            null!, null!, Substitute.For<ISettingsService>(), Substitute.For<ILocalizationService>()).Initialize(form);
        var item = new ComponentInstanceViewModel(designer, child);
        designer.AllComponents.Add(item);
        new ComponentInstanceViewModel(designer, menu).MenuItems.Should().Equal(item);
        item.MenuItems.Should().BeEmpty();
    }
}
