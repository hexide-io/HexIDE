using Avalonia;
using Avalonia.VisualTree;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using System.Linq;
using HexIDE.Controls;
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
/// A ComboBox's Style in the designer (#1428), as VB6's designer was measured to do it (the oracle's "Drawn in the VB6
/// IDE's designer"): setting Style to 2 resets the Text to the control's name, a Dropdown List's Text is never written,
/// and going back to Style 0 writes that name, so a Text typed earlier is gone.
/// </summary>
public class ComboStyleDesignerTests
{
    private sealed class NullSink : IDeserializeErrorSink { public void LogError(string _) { } }

    private static (FormEditViewModel Vm, FormDefinition Form, ComponentInstance Combo) Drawn()
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var form = new FormDeserializer().Deserialize(project,
            "VERSION 5.00\r\nBegin VB.Form Form1\r\nEnd\r\nAttribute VB_Name = \"Form1\"\r\n", new NullSink())!;
        project.AddForm(form);
        var toolbox = new ToolBoxToolViewModel(Substitute.For<IDocumentDockService>(),
            InBoxRegistry.Create(), Substitute.For<ILocalizationService>());
        var vm = new FormEditViewModel(toolbox, Substitute.For<IEventBus>(), Substitute.For<IProjectService>(), null!, null!,
            Substitute.For<ISettingsService>(), Substitute.For<ILocalizationService>()).Initialize(form);
        vm.SpawnControlAt(ComboBoxComponentClass.Instance, new Rect(10, 10, 80, 25));
        return (vm, form, vm.SelectedComponent!.Instance);
    }

    // As the Properties window and set_control_property both do it: set the value, then record it.
    private static void Set<T>(FormEditViewModel vm, ComponentInstance combo, PropertyClass<T> property, T value)
    {
        var before = combo.GetBoxedPropertyOrDefault(property);
        combo.SetProperty(property, value);
        vm.PushSetPropertyCommand(combo, property, before, value);
    }

    private static string Saved(FormEditViewModel vm, FormDefinition form)
    {
        vm.FlushComponentsToModel();
        return new FormSerializer().Serialize(form, "Form1.frm").Item1;
    }

    [AvaloniaFact]
    public void Setting_Style_2_resets_the_Text_to_the_name_and_Style_0_writes_the_name()
    {
        var (vm, form, combo) = Drawn();
        Set(vm, combo, VBProperties.TextProperty, "zz");

        Set(vm, combo, VBProperties.ComboStyleProperty, VBComboStyle.DropdownList);

        combo.GetPropertyOrDefault(VBProperties.TextProperty).Should().Be("Combo1");
        var list = Saved(vm, form);
        list.Should().Contain("      Style           =   2  'Dropdown List\r\n").And.NotContain("Text            =");

        Set(vm, combo, VBProperties.ComboStyleProperty, VBComboStyle.DropdownCombo);

        Saved(vm, form).Should().Contain("      Text            =   \"Combo1\"\r\n").And.NotContain("Style           =");
    }

    // A Dropdown List renamed and set back to Style 0 writes the name it has then, not the one it was drawn with: VB6's
    // designer, on SP6, wrote Text = "cboNewCombo1" for Combo1 renamed so (the oracle's "What VB6's designer draws in a
    // Dropdown List's box").
    [AvaloniaFact]
    public void A_Dropdown_List_renamed_then_set_to_Style_0_writes_its_new_name()
    {
        var (vm, form, combo) = Drawn();
        Set(vm, combo, VBProperties.ComboStyleProperty, VBComboStyle.DropdownList);

        Set(vm, combo, VBProperties.NameProperty, "cboNewCombo1");
        Set(vm, combo, VBProperties.ComboStyleProperty, VBComboStyle.DropdownCombo);

        Saved(vm, form).Should().Contain("Begin VB.ComboBox cboNewCombo1 \r\n")
            .And.Contain("      Text            =   \"cboNewCombo1\"\r\n");
    }

    // A rename of a combo that isn't a Dropdown List leaves its Text alone, as VB6's designer does a Dropdown Combo's.
    [AvaloniaFact]
    public void A_Dropdown_Combo_renamed_keeps_its_Text()
    {
        var (vm, _, combo) = Drawn();

        Set(vm, combo, VBProperties.NameProperty, "cboNew");

        combo.GetPropertyOrDefault(VBProperties.TextProperty).Should().Be("Combo1");
    }

    // One change: Undo puts the Style and the Text back together, and Redo makes both again.
    [AvaloniaFact]
    public void Undo_takes_back_the_Style_and_the_Text_together()
    {
        var (vm, _, combo) = Drawn();
        Set(vm, combo, VBProperties.TextProperty, "zz");
        Set(vm, combo, VBProperties.ComboStyleProperty, VBComboStyle.DropdownList);

        vm.UndoStack.Undo();

        combo.GetPropertyOrDefault(VBProperties.ComboStyleProperty).Should().Be(VBComboStyle.DropdownCombo);
        combo.GetPropertyOrDefault(VBProperties.TextProperty).Should().Be("zz");

        vm.UndoStack.Redo();

        combo.GetPropertyOrDefault(VBProperties.ComboStyleProperty).Should().Be(VBComboStyle.DropdownList);
        combo.GetPropertyOrDefault(VBProperties.TextProperty).Should().Be("Combo1");
    }

    // #1655: docs/vb6-fidelity-oracle/a-simple-combos-list-drawn-and-clicked.md, designer measurement.
    [AvaloniaFact]
    public void Loading_a_Simple_Combo_snaps_its_designer_height_and_next_save()
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var source = "VERSION 5.00\nBegin VB.Form Form1\n   Begin VB.ComboBox Combo1\n"
            + "      Height = 1500\n      Width = 2000\n      Style = 1\n   End\nEnd\nAttribute VB_Name = \"Form1\"\n";
        var form = new FormDeserializer().Deserialize(project, source.ReplaceLineEndings("\r\n"), new NullSink())!;
        project.AddForm(form);
        var toolbox = new ToolBoxToolViewModel(Substitute.For<IDocumentDockService>(),
            InBoxRegistry.Create(), Substitute.For<ILocalizationService>());
        var vm = new FormEditViewModel(toolbox, Substitute.For<IEventBus>(), Substitute.For<IProjectService>(), null!, null!,
            Substitute.For<ISettingsService>(), Substitute.For<ILocalizationService>()).Initialize(form);
        var combo = form.Components.Single(c => c.BaseClass is ComboBoxComponentClass);

        combo.GetPropertyOrDefault(VBProperties.HeightProperty).Should().Be(90);
        Saved(vm, form).ReplaceLineEndings("\n").Should().Contain("      Height          =   1350\n");
        var again = new FormDeserializer().Deserialize(project, Saved(vm, form), new NullSink())!;
        again.Components.Single(c => c.BaseClass is ComboBoxComponentClass)
            .GetPropertyOrDefault(VBProperties.HeightProperty).Should().Be(90, "snapping is idempotent");
    }

    // Half of a wide border is outside the Shape, and the designer shows that half as the running form does (#8907).
    [AvaloniaTheory]
    [InlineData(1, 0)]
    [InlineData(2, 1)]
    [InlineData(5, 2)]
    [InlineData(5, 0, "BorderStyle = 6")]
    public void The_whole_of_a_Shapes_border_is_drawn(int width, int beyond, string more = "")
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var form = new FormDeserializer().Deserialize(project, ("VERSION 5.00\nBegin VB.Form Form1\n   BackColor = &HFFFFFF&\n   ClientHeight = 3000\n   ClientWidth = 3000\n   ScaleHeight = 3000\n   ScaleWidth = 3000\n"
            + $"   Begin VB.Shape Shape1\n      BorderWidth = {width}\n      BorderColor = &HFF&\n      {more}\n      Height = 600\n      Left = 600\n      Top = 600\n      Width = 900\n   End\nEnd\nAttribute VB_Name = \"Form1\"\n").ReplaceLineEndings("\r\n"), new NullSink())!;
        project.AddForm(form);
        var toolbox = new ToolBoxToolViewModel(Substitute.For<IDocumentDockService>(), InBoxRegistry.Create(), Substitute.For<ILocalizationService>());
        var vm = new FormEditViewModel(toolbox, Substitute.For<IEventBus>(), Substitute.For<IProjectService>(), null!, null!,
            Substitute.For<ISettingsService>(), Substitute.For<ILocalizationService>()).Initialize(form);
        var window = new Window { Width = 600, Height = 500, Content = new HexIDE.VisualDesigner.FormEditView { DataContext = vm } };
        window.Show();
        try
        {
            for (var i = 0; i < 4; i++) { Avalonia.Threading.Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); }
            var item = window.GetVisualDescendants().OfType<ControlItem>().Single();
            var at = item.TranslatePoint(default, window)!.Value;
            using var frame = Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(window)!;
            var stride = frame.PixelSize.Width * 4;
            var pixels = new byte[stride * frame.PixelSize.Height];
            using (var buffer = frame.Lock())
                System.Runtime.InteropServices.Marshal.Copy(buffer.Address, pixels, 0, pixels.Length);
            var bgr = frame.Format == Avalonia.Platform.PixelFormat.Bgra8888;
            bool Red(int x, int y)
            {
                var p = ((int)at.Y + y) * stride + ((int)at.X + x) * 4;
                return pixels[p + (bgr ? 2 : 0)] == 255 && pixels[p + 1] == 0;
            }
            var (left, right) = (Enumerable.Range(-6, 16).Where(x => Red(x, 20)).ToArray(), Enumerable.Range(50, 16).Where(x => Red(x, 20)).ToArray());
            left.Should().HaveCount(width).And.StartWith(-beyond);
            right.Should().HaveCount(width);
            Enumerable.Range(-6, 16).Count(y => Red(30, y)).Should().Be(width);
            item.Bounds.Size.Should().Be(new Size(60, 40));
        }
        finally { window.Close(); }
    }

    // Only Style 2 does it: a Simple Combo keeps its Text.
    [AvaloniaFact]
    public void Setting_Style_1_keeps_the_Text()
    {
        var (vm, _, combo) = Drawn();
        Set(vm, combo, VBProperties.TextProperty, "zz");

        Set(vm, combo, VBProperties.ComboStyleProperty, VBComboStyle.SimpleCombo);

        combo.GetPropertyOrDefault(VBProperties.TextProperty).Should().Be("zz");
    }

    // VB6 makes a drop-down as high as its font needs, whatever Height its file has, and the file keeps that Height (#8908).
    [AvaloniaTheory]
    [InlineData("ComboBox", 12, 21, 28)]
    [InlineData("ComboBox", 12, 60, 28)]
    [InlineData("DriveListBox", 12, 21, 28)]
    [InlineData("DriveListBox", 8.25, 60, 21)]
    [InlineData("TextBox", 12, 21, 21)]
    public void The_whole_of_a_drop_down_is_drawn(string type, double points, double saved, double shown)
    {
        ComponentBaseClass kind = type switch
        {
            "ComboBox" => ComboBoxComponentClass.Instance,
            "DriveListBox" => DriveListBoxComponentClass.Instance,
            _ => TextBoxComponentClass.Instance,
        };
        var control = new ComponentInstance(kind, "c1").SetProperty(VBProperties.FontProperty, new VBFont("MS Sans Serif", points))
            .SetProperty(VBProperties.LeftProperty, 10d).SetProperty(VBProperties.TopProperty, 10d)
            .SetProperty(VBProperties.WidthProperty, 90d).SetProperty(VBProperties.HeightProperty, saved);
        var form = new FormDefinition(new ProjectDefinition(VBProjectType.EXE, "P"), FormComponentClass.Instance, "Form1");
        form.UpdateComponents([.. form.Components, control]);
        var toolbox = new ToolBoxToolViewModel(Substitute.For<IDocumentDockService>(),
            InBoxRegistry.Create(), Substitute.For<ILocalizationService>());
        using var vm = new FormEditViewModel(toolbox, Substitute.For<IEventBus>(), Substitute.For<IProjectService>(), null!, null!,
            Substitute.For<ISettingsService>(), Substitute.For<ILocalizationService>()).Initialize(form);
        var view = new FormEditView { DataContext = vm };
        var window = new Window { Width = 800, Height = 600, Content = view };
        window.Show();
        try
        {
            for (var pass = 0; pass < 5; pass++)
                Automation.DesignerOverlayTreeTests.Settle(window);
            var item = view.GetVisualDescendants().OfType<ControlItem>().Single();
            item.Bounds.Height.Should().Be(shown);
            var picture = item.GetVisualDescendants().OfType<Image>().Single();
            picture.Source!.Size.Height.Should().Be(shown);
            picture.TranslatePoint(default, item).Should().Be(default(Point));
            control.GetPropertyOrDefault(VBProperties.HeightProperty).Should().Be(saved);
        }
        finally { window.Close(); }
    }
}
