using Avalonia.Headless.XUnit;
using HexIDE.Events;
using HexIDE.Localization;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Serialization;
using HexIDE.VisualDesigner;

namespace HexIDE.Tests.ViewModels;

public class UnreadablePropertyRowsTests
{
    // The malformed record in #6731 declares two bytes of text and holds one.
    private const string UnreadableRecord = "02000000E9";
    private const string ReadableRecord = "0100000041";

    [Theory]
    [InlineData("Label", "Caption", UnreadableRecord, true)]
    [InlineData("CommandButton", "ToolTipText", UnreadableRecord, true)]
    [InlineData("Label", "Caption", ReadableRecord, false)]
    public void The_VB6_format_reports_only_unreadable_names(string control, string property, string record, bool unreadable)
    {
        var format = new Vb6ProjectFileFormat();
        var form = Load(control, property, record, format);

        var names = format.Should().BeAssignableTo<IUnreadableDesignerProperties>().Which.UnreadableProperties(form.Components[1]);

        names.Should().Equal(unreadable ? [property] : Array.Empty<string>());
    }

    [AvaloniaTheory]
    [InlineData("Label", "Caption", true)]
    [InlineData("CommandButton", "ToolTipText", false)]
    public void An_unreadable_property_has_one_read_only_row_in_its_usual_place(string control, string property, bool carried)
    {
        var form = Load(control, property, UnreadableRecord, new Vb6ProjectFileFormat());
        var instance = form.Components[1];
        var rawBefore = instance.UnknownRawProperties.ToArray();
        rawBefore.Any(r => r.Name == property).Should().Be(carried);
        var loc = Strings();
        loc.GetPropertyDescription(property).Returns("Property description");
        using var designer = NewDesigner(form, loc, out var grid);
        var order = PropertyText.InWindowOrder(instance.BaseClass).ToArray();
        var row = grid.Properties.Should().ContainSingle(r => r.Name == property).Which;

        grid.Properties.IndexOf(row).Should().Be(Array.FindIndex(order, p => p.Name == property));
        var category = order.Single(p => p.Name == property).Category;
        var header = grid.CategorizedProperties.OfType<PropertyCategoryViewModel>().Single(r => r.Category == category);
        grid.CategorizedProperties.Should().ContainSingle(r => r.Name == property).Which.Should().BeSameAs(row);
        grid.CategorizedProperties.IndexOf(row).Should().Be(grid.CategorizedProperties.IndexOf(header) + 1 +
            order.Count(p => p.Category == category && string.Compare(p.Name, property, StringComparison.CurrentCulture) < 0));
        row.AccessibleName.Should().Be(property);
        row.Description.Should().Be("Property description");
        row.GetType().GetProperty("Value")!.GetValue(row).Should().Be("(binary)");
        if (carried)
            grid.SelectedProperty.Should().BeSameAs(row);

        grid.FilterText = property;
        grid.CategorizedProperties.Should().Equal(header, row);
        header.IsExpanded = false;
        row.IsVisible.Should().BeFalse();
        header.IsExpanded = true;
        row.IsVisible.Should().BeTrue();
        instance.UnknownRawProperties.Should().Equal(rawBefore);
        grid.FilterText = "BackColor";
        grid.Properties.OfType<RawPropertyViewModel>().Should().ContainSingle().Which.Value.Should().Be("&H80000019&");
    }

    [AvaloniaFact]
    public void Setting_the_unreadable_caption_row_leaves_the_model_unset()
    {
        var form = Load("Label", "Caption", UnreadableRecord, new Vb6ProjectFileFormat());
        using var designer = NewDesigner(form, Strings(), out var grid);
        var row = grid.SelectedProperty!;
        var value = row.GetType().GetProperty("Value")!;
        value.SetMethod?.Invoke(row, ["replacement"]);

        form.Components[1].TryGetBoxedProperty(VBProperties.CaptionProperty, out _).Should().BeFalse();
        value.CanWrite.Should().BeFalse();
    }

    [AvaloniaFact]
    public void Changing_language_refreshes_the_unreadable_caption_value_and_description()
    {
        var form = Load("Label", "Caption", UnreadableRecord, new Vb6ProjectFileFormat());
        var loc = Strings();
        using var designer = NewDesigner(form, loc, out var grid);
        var row = grid.SelectedProperty!;
        var notifications = new List<string?>();
        row.PropertyChanged += (_, e) => notifications.Add(e.PropertyName);

        loc.GetString("Str.Tool.Properties.Binary").Returns("(binaire)");
        loc.GetPropertyDescription("Caption").Returns("Description en français");
        loc.LanguageChanged += Raise.Event<Action>();

        row.GetType().GetProperty("Value")!.GetValue(row).Should().Be("(binaire)");
        row.Description.Should().Be("Description en français");
        notifications.Should().Contain(["Value", "Description"]);
    }

    [AvaloniaFact]
    public void A_readable_caption_is_editable()
    {
        var form = Load("Label", "Caption", ReadableRecord, new Vb6ProjectFileFormat());
        using var designer = NewDesigner(form, Strings(), out var grid);

        var row = grid.Properties.Should().ContainSingle(r => r.Name == "Caption").Which.Should().BeOfType<PropertyViewModel>().Which;
        row.Value.Should().Be("A");
        row.Value = "replacement";
        form.Components[1].GetPropertyOrDefault(VBProperties.CaptionProperty).Should().Be("replacement");
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_form_format_with_no_unreadable_names_preserves_the_editable_and_raw_rows(bool implementsCapability)
    {
        var formFormat = implementsCapability
            ? Substitute.For<IFormFileFormat, IUnreadableDesignerProperties>()
            : Substitute.For<IFormFileFormat>();
        if (formFormat is IUnreadableDesignerProperties capability)
            capability.UnreadableProperties(Arg.Any<ComponentInstance>()).Returns(Array.Empty<string>());
        var form = Load("Label", "Caption", UnreadableRecord, new Vb6ProjectFileFormat(), formFormat);
        using var designer = NewDesigner(form, Strings(), out var grid);

        var rows = grid.Properties.Where(r => r.Name == "Caption").ToArray();
        rows.Should().HaveCount(2);
        rows[0].Should().BeOfType<PropertyViewModel>().Which.Value.Should().Be("");
        rows[1].Should().BeOfType<RawPropertyViewModel>().Which.Value.Should().Be("(binary)");
    }

    private static FormDefinition Load(string control, string property, string record, Vb6ProjectFileFormat format,
        IFormFileFormat? formFormat = null)
    {
        var source = "VERSION 5.00\r\nBegin VB.Form Form1\r\n   ClientHeight = 3300\r\n   ClientWidth = 4000\r\n"
            + $"   Begin VB.{control} Ctl1\r\n      {property} = $\"Form1.frx\":0000\r\n"
            + "      BackColor = &H80000019&\r\n   End\r\nEnd\r\nAttribute VB_Name = \"Form1\"\r\n";
        var project = new ProjectDefinition(VBProjectType.EXE, "P") { Format = format, FormFormat = formFormat };
        return format.ReadForm(project, source, Convert.FromHexString(record), Substitute.For<IDeserializeErrorSink>())!;
    }

    private static ILocalizationService Strings()
    {
        var loc = Substitute.For<ILocalizationService>();
        loc.GetString("Str.Tool.Properties.Binary").Returns("(binary)");
        return loc;
    }

    private static FormEditViewModel NewDesigner(FormDefinition form, ILocalizationService loc, out PropertiesToolViewModel grid)
    {
        var bus = new EventBus();
        var dock = Substitute.For<IDocumentDockService>();
        var designer = new FormEditViewModel(null!, bus, Substitute.For<IProjectService>(),
            Substitute.For<IEditorService>(), Substitute.For<IWindowManager>(), Substitute.For<ISettingsService>(), loc)
            .Initialize(form);
        designer.SelectedComponent = designer.AllComponents.Single(c => c.Instance == form.Components[1]);
        dock.ActiveDocument.Returns(designer);
        grid = new PropertiesToolViewModel(dock, bus, Substitute.For<IWindowManager>(), loc);
        return designer;
    }
}
