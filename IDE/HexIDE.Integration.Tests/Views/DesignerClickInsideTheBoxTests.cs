using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using HexIDE.Automation;
using HexIDE.Controls;
using HexIDE.IDE;
using HexIDE.Integration.Tests.Automation;
using HexIDE.Localization;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.VisualDesigner;

namespace HexIDE.Integration.Tests.Views;

// HexIDE's settled previews take clicks across their whole boxes (#5603, comments 7268204012 and 7268280020).
// These guards hold today's selection unchanged; they do not claim measured VB6 behaviour.
public class DesignerClickInsideTheBoxTests
{
    private static ComponentInstance DiagonalLine() =>
        new ComponentInstance(LineComponentClass.Instance, "Line1")
            .SetProperty(VBProperties.X1Property, 0d)
            .SetProperty(VBProperties.Y1Property, 0d)
            .SetProperty(VBProperties.X2Property, 150d)
            .SetProperty(VBProperties.Y2Property, 150d);

    [AvaloniaFact]
    public Task A_click_far_from_a_diagonal_lines_stroke_selects_the_form() =>
        ClickInsideBox([DiagonalLine()], "Line1", "120,30", "Form1");

    [AvaloniaFact]
    public Task A_label_covering_the_point_in_a_lines_box_is_selected() =>
        ClickInsideBox([
            new ComponentInstance(LabelComponentClass.Instance, "Label1")
                .SetProperty(VBProperties.LeftProperty, 100d)
                .SetProperty(VBProperties.TopProperty, 10d)
                .SetProperty(VBProperties.WidthProperty, 40d)
                .SetProperty(VBProperties.HeightProperty, 40d),
            DiagonalLine()
        ], "Line1", "120,30", "Label1");

    [AvaloniaFact]
    public Task A_click_off_a_transparent_labels_caption_selects_the_label() =>
        ClickInsideBox([
            new ComponentInstance(LabelComponentClass.Instance, "Label1")
                .SetProperty(VBProperties.BackStyleProperty, BackStyles.Transparent)
                .SetProperty(VBProperties.CaptionProperty, "A")
                .SetProperty(VBProperties.WidthProperty, 120d)
                .SetProperty(VBProperties.HeightProperty, 40d)
        ], "Label1", "110,30", "Label1");

    [AvaloniaFact]
    public Task A_click_inside_a_shapes_default_transparent_fill_selects_the_shape() =>
        ClickInsideBox([
            new ComponentInstance(ShapeComponentClass.Instance, "Shape1")
                .SetProperty(VBProperties.WidthProperty, 100d)
                .SetProperty(VBProperties.HeightProperty, 60d)
        ], "Shape1", "50,30", "Shape1");

    internal static async Task ClickInsideBox(ComponentInstance[] controls, string? target, string point, string selected,
        VBScaleMode scaleMode = VBScaleMode.Pixel, double renderScaling = 1)
    {
        var form = new FormDefinition(new ProjectDefinition(VBProjectType.EXE, "P"), FormComponentClass.Instance, "Form1")
        {
            Scale = new RootScale((int)scaleMode, null, null)
        };
        if (scaleMode == VBScaleMode.Twip)
            form.Components[0].SetProperty(VBProperties.WidthProperty, 320d).SetProperty(VBProperties.HeightProperty, 240d);
        form.UpdateComponents([.. form.Components, .. controls]);
        var toolbox = new ToolBoxToolViewModel(Substitute.For<IDocumentDockService>(),
            InBoxRegistry.Create(), Substitute.For<ILocalizationService>());
        using var vm = new FormEditViewModel(toolbox, Substitute.For<IEventBus>(),
            Substitute.For<IProjectService>(), null!, null!, Substitute.For<ISettingsService>(),
            Substitute.For<ILocalizationService>()).Initialize(form);
        var view = new FormEditView { DataContext = vm };
        var window = new Window { Width = 800, Height = 600, Content = view };
        if (renderScaling != 1)
            window.SetRenderScaling(renderScaling);
        window.Show();
        try
        {
            DesignerOverlayTreeTests.Settle(window);
            var items = view.GetVisualDescendants().OfType<ControlItem>().ToArray();
            items.Should().HaveCount(controls.Length);
            Image?[] Pictures() => items.Select(item => item.GetVisualDescendants().OfType<Image>()
                .FirstOrDefault(i => i.Source is not null && i.Bounds.Width >= 1 && i.Bounds.Height >= 1)).ToArray();
            var rendered = false;
            for (var pass = 0; pass < 20; pass++)
            {
                var drawn = Pictures();
                DesignerOverlayTreeTests.Settle(window);
                var pictures = Pictures();
                if (pictures.All(p => p is not null) && drawn.Zip(pictures).All(p => ReferenceEquals(p.First, p.Second)))
                {
                    rendered = true;
                    break;
                }
            }
            rendered.Should().BeTrue("every preview must outlast a whole render pass before the click (#5603)");
            var item = target is null ? view.FindControl<DockPanel>("FormClient")!
                : (Control)items.Single(i => ((ComponentInstanceViewModel)i.DataContext!).Name == target);

            var click = await UiAutomationDriver.FinishAsync(UiAutomationDriver.Interact(item, "click", point));

            click.Success.Should().BeTrue(click.Error);
            vm.SelectedComponent.Should().Be(vm.AllComponents.Single(c => c.Name == selected), click.Detail);
        }
        finally { window.Close(); }
    }
}
