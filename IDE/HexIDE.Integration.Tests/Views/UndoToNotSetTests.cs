using System.ComponentModel;
using Avalonia;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.VisualDesigner;

namespace HexIDE.Integration.Tests.Views;

/// <summary>
/// A property nothing has set is not set again after an Undo (#8541). Undo used to put back the default the property had answered
/// with. A Tag's is null, which the form's file can't hold: from then on nothing in the form could be saved, nor backed up. Any
/// other got a line in the file that wasn't there.
/// </summary>
public class UndoToNotSetTests
{
    private sealed class Sink : IDeserializeErrorSink
    {
        public void LogError(string message) => throw new InvalidOperationException(message);
    }

    private static readonly Dictionary<string, (IDesignerComponent Class, IControlLibrary? Library)> Toolbox =
        HexIDE.Runtime.BasicProvider.Toolbox.Select(t => (Class: t.Class as IDesignerComponent, Library: (IControlLibrary?)null))
            .Concat(HexIDE.Runtime.BasicProvider.Libraries.SelectMany(library => HexIDE.Runtime.BasicProvider.ControlsOf(library)
                .Select(control => (Class: control as IDesignerComponent, Library: (IControlLibrary?)library))))
            .Where(t => t.Class is not null)
            .GroupBy(t => t.Class!.VBTypeName).ToDictionary(g => g.Key, g => (g.First().Class!, g.First().Library));

    public static TheoryData<string> EveryObject => [.. Toolbox.Keys.Order().Prepend("the form")];

    // Not read at discovery: that is before the application starts, and .NET then keeps its avares:// hosts in lower case.
    [AvaloniaTheory]
    [MemberData(nameof(EveryObject), DisableDiscoveryEnumeration = true)]
    public void Every_property_set_in_the_Properties_window_can_be_undone_and_the_file_is_the_one_from_before(string what)
    {
        var (designer, form, grid) = Open();
        if (what == "the form")
            designer.SelectedComponent = designer.Form;
        else
            designer.SpawnControlAt(Toolbox[what].Class, new Rect(40, 40, 160, HeightFor(what)), library: Toolbox[what].Library);
        var target = designer.SelectedComponent!;
        var before = Saved(designer, form);
        var faults = new List<string>();
        var set = 0;

        foreach (var property in PropertyText.InWindowOrder(target.Instance.BaseClass).ToList())
        {
            var depth = Steps(designer);
            grid.UpdateValue(property, Another(property, target.Instance.GetBoxedPropertyOrDefault(property)));
            // Refused, as VB6 refuses it, or no change: there's nothing to undo.
            if (Steps(designer) == depth)
            {
                if (Saved(designer, form) != before) faults.Add($"{property.Name}: changed, with nothing to undo");
                continue;
            }
            set++;
            var after = Saved(designer, form);
            foreach (var (step, expected) in new[] { ("Undo", before), ("Redo", after), ("Undo again", before) })
            {
                if (step == "Redo") designer.UndoStack.Redo();
                else designer.UndoStack.Undo();
                if (Saved(designer, form) != expected) faults.Add($"{property.Name}, {step}:\n{expected}\nbecame\n{Saved(designer, form)}");
            }
        }

        faults.Should().BeEmpty();
        set.Should().BeGreaterThan(4, "the Properties window offers at least that for {0}", what);
        var (again, loaded, _) = Open(before);
        Saved(again, loaded).Should().Be(before);
    }

    [AvaloniaFact]
    public void A_picture_cleared_and_a_picture_undone_leave_the_file_as_it_was()
    {
        var (designer, form, grid) = Open();
        designer.SpawnControlAt(Toolbox["VB.PictureBox"].Class, new Rect(40, 40, 160, 120));
        var before = Saved(designer, form);
        grid.UpdateValue(VBProperties.PictureProperty, Picture());
        var with = Saved(designer, form);
        with.Should().NotBe(before).And.Contain("Picture ");

        grid.UpdateValue(VBProperties.PictureProperty, null);
        Saved(designer, form).Should().Be(before);
        designer.UndoStack.Undo();
        Saved(designer, form).Should().Be(with);
        designer.UndoStack.Redo();
        Saved(designer, form).Should().Be(before);
        designer.UndoStack.Undo();
        designer.UndoStack.Undo();
        Saved(designer, form).Should().Be(before);
    }

    // The Format menu's commands record what they changed in a step of their own.
    [AvaloniaFact]
    public void Centring_a_control_whose_file_gives_it_no_place_can_be_undone()
    {
        var (designer, form, _) = Open();
        designer.SpawnControlAt(Toolbox["VB.CommandButton"].Class, new Rect(0, 0, 80, 32));
        var button = designer.SelectedComponent!;
        button.Instance.RestoreProperty(VBProperties.LeftProperty, UnsetValue.Instance);
        var before = Saved(designer, form);

        designer.CenterHorizontally();
        Saved(designer, form).Should().NotBe(before);
        designer.UndoStack.Undo();

        Saved(designer, form).Should().Be(before);
        button.Instance.GetAllSetProperties().Should().NotContainKey(VBProperties.LeftProperty);
    }

    // A Dropdown List's Text goes to its name, which VB6's designer does along with the Style.
    [AvaloniaFact]
    public void What_the_designer_changed_along_with_a_property_goes_back_to_not_set_too()
    {
        var (designer, form, grid) = Open("""
            VERSION 5.00
            Begin VB.Form Form1
               ClientHeight    =   3195
               ClientLeft      =   60
               ClientTop       =   345
               ClientWidth     =   4680
               ScaleHeight     =   3195
               ScaleWidth      =   4680
               Begin VB.ComboBox Combo1
                  Height          =   315
                  Left            =   600
                  TabIndex        =   0
                  Top             =   600
                  Width           =   1215
               End
            End
            Attribute VB_Name = "Form1"
            """.ReplaceLineEndings("\r\n") + "\r\n" + Companion);
        designer.SelectedComponent = designer.AllComponents.Single(c => c.Name == "Combo1");
        var combo = designer.SelectedComponent.Instance;
        var before = Saved(designer, form);
        combo.GetAllSetProperties().Should().NotContainKey(VBProperties.TextProperty);

        grid.UpdateValue(VBProperties.ComboStyleProperty, "2");
        combo.GetPropertyOrDefault(VBProperties.TextProperty).Should().Be("Combo1");
        designer.UndoStack.Undo();

        Saved(designer, form).Should().Be(before);
        combo.GetAllSetProperties().Should().NotContainKey(VBProperties.TextProperty);
    }

    [AvaloniaTheory]
    [InlineData("Tag", "note")]
    [InlineData("Enabled", "False")]
    public async Task A_property_set_by_automation_can_be_undone_and_the_form_saved(string property, string value)
    {
        await using var owned = new RealComposition();
        var setup = owned.Composition;
        var directory = Directory.CreateTempSubdirectory("hexide-form-8541-");
        try
        {
            var (_, drawn, _) = Open();
            var formPath = Path.Join(directory.FullName, "Form1.frm");
            File.WriteAllText(Path.Join(directory.FullName, "P.vbp"), "Type=Exe\r\nForm=Form1.frm\r\nStartup=\"Form1\"\r\nName=\"P\"\r\n");
            File.WriteAllText(formPath, new FormSerializer().Serialize(drawn, "Form1.frm").frmText);
            await setup.ProjectService.OpenProject(Path.Join(directory.FullName, "P.vbp"));
            var form = setup.ProjectManager.LoadedProjects.Single().Forms.Single();
            using var context = new HexIDE.Desktop.Server.IdeContext(setup.ProjectManager, setup.DocumentDockService, setup.LspClient,
                setup.EditorService, setup.ProjectRunnerService, setup.ProjectService, setup.EventBus,
                setup.BookmarkService, setup.BreakpointService, setup.DebugController, setup.Root, setup.ToolBoxViewModel,
                setup.ProfileService, setup.AddinProjectTemplateService, setup.LanguageSwitchService, setup.Capture,
                setup.Pseudonyms, setup.LocalizationService, setup.SettingsService);
            var tools = new HexIDE.Desktop.Server.HexIdeTools(context);
            (await tools.ViewDesignerAsync("Form1")).Success.Should().BeTrue();
            var before = new FormSerializer().Serialize(form, "Form1.frm").frmText;

            var reply = await tools.SetControlPropertyAsync("Form1", "Form1", property, value);
            reply.Success.Should().BeTrue(reply.Error);
            File.ReadAllText(formPath).Should().NotBe(before);
            (await tools.InvokeDesignerUndoAsync(TestContext.Current.CancellationToken)).Success.Should().BeTrue();
            await setup.ProjectService.SaveForm(form, false);

            File.ReadAllText(formPath).Should().Be(before);
        }
        finally
        {
            setup.ProjectManager.UnloadAllProjects();
            directory.Delete(recursive: true);
        }
    }

    // The second net: a form that already holds such a null is saved, without a line for it.
    [AvaloniaFact]
    public void A_property_that_holds_no_value_has_no_line_in_the_file()
    {
        var (designer, form, _) = Open();
        designer.SpawnControlAt(Toolbox["VB.TextBox"].Class, new Rect(40, 40, 80, 32));
        var before = Saved(designer, form);

        foreach (var property in designer.SelectedComponent!.Instance.BaseClass.Properties.Where(p => p != VBProperties.NameProperty
                     && !p.PropertyType.IsValueType).ToList())
            if (!designer.SelectedComponent.Instance.GetAllSetProperties().ContainsKey(property))
                designer.SelectedComponent.Instance.SetUntypedProperty(property, null);

        Saved(designer, form).Should().Be(before);
    }

    // A list box is a whole number of rows high once its form is loaded, so it's drawn at such a height here.
    private static double HeightFor(string what) => what switch { "VB.ListBox" => 108, "VB.FileListBox" => 110, _ => 120 };

    private static (FormEditViewModel Designer, FormDefinition Form, PropertiesToolViewModel Grid) Open(string? saved = null)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var form = saved is null ? new FormDefinition(project, FormComponentClass.Instance, "Form1") : Load(project, saved);
        project.AddForm(form);
        var settings = Substitute.For<ISettingsService>();
        var localization = new LocalizationService();
        var bus = new EventBus();
        var toolbox = new ToolBoxToolViewModel(Substitute.For<IDocumentDockService>(), InBoxRegistry.Create(), localization);
        var designer = new FormEditViewModel(toolbox, bus, Substitute.For<IProjectService>(), null!, null!, settings, localization).Initialize(form);
        var dock = Substitute.For<IDocumentDockService>();
        dock.ActiveDocument.Returns(designer);
        return (designer, form, new PropertiesToolViewModel(dock, bus, Substitute.For<IWindowManager>(), localization));
    }

    // The form's text and, below it, what its companion file holds.
    private static string Saved(FormEditViewModel designer, FormDefinition form)
    {
        designer.CommitLayout();
        var (text, companion) = new FormSerializer().Serialize(form, "Form1.frm");
        return text + Companion + Convert.ToHexString(companion ?? []);
    }

    private const string Companion = "\u001acompanion:";

    private static FormDefinition Load(ProjectDefinition project, string saved)
    {
        var parts = saved.Split(Companion);
        var companion = Convert.FromHexString(parts[1]);
        return new FormDeserializer().Deserialize(project, parts[0], new Sink(),
            companion.Length == 0 ? null : FrxDeserializer.Read(companion, parts[0]))!;
    }

    private static int Steps(FormEditViewModel designer)
    {
        var steps = 0;
        while (designer.UndoStack.CanUndo) { designer.UndoStack.Undo(); steps++; }
        for (var i = 0; i < steps; i++) designer.UndoStack.Redo();
        return steps;
    }

    // Some other value of the property's type, as a person would choose or type it.
    private static object Another(PropertyClass property, object? now)
    {
        if (property == VBProperties.DesignIndexProperty) return "3";
        if (property == VBProperties.NameProperty) return "Renamed1";
        var type = property.PropertyType;
        if (type == typeof(bool)) return !(bool)(now ?? false);
        if (type == typeof(string) || type == typeof(object)) return now as string == "1" ? "0" : "1";
        if (type == typeof(int)) return (int)(now ?? 0) == 1 ? 0 : 1;
        if (type == typeof(double)) return (double)(now ?? 0d) + 15;
        if (type == typeof(float)) return (float)(now ?? 0f) + 1;
        if (type == typeof(VBColor)) return VBColor.FromColor(1, 2, 3);
        if (type == typeof(VBFont)) return new VBFont("Tahoma", 12);
        if (type == typeof(byte[])) return Picture();
        if (type.IsEnum) return Enum.GetValues(type).Cast<object>().First(value => !Equals(value, now));
        throw new InvalidOperationException($"{property.Name} is a {type}: give it a value here");
    }

    // A 1 x 1 bitmap, framed as LoadPictureAsync frames one.
    private static byte[] Picture()
    {
        byte[] bitmap = [0x42, 0x4D, 58, 0, 0, 0, 0, 0, 0, 0, 54, 0, 0, 0, 40, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 24, 0, 0, 0, 0, 0, 4, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 10, 20, 30, 0];
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(bitmap.Length + 8);
        writer.Write(0x746c);
        writer.Write(bitmap.Length);
        writer.Write(bitmap);
        return stream.ToArray();
    }
}
