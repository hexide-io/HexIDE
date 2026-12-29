using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using AwesomeAssertions.Execution;
using Avalonia;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Avalonia.Controls;
using System.Linq;
using Avalonia.Headless.XUnit;
using Classic.Avalonia.Theme;
using HexIDE.Controls;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Runtime;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.VisualDesigner;

namespace HexIDE.Integration.Tests.Views;

/// <summary>
/// A UserControl's or PropertyPage's Properties window lists only properties VB6's lists for that kind (#1585). Each VB6
/// list is the Properties window's Alphabetic tab for a new one, read on vb6.exe (the oracle's "What VB6's Properties
/// window lists for a UserControl and a PropertyPage"). HexIDE models only some of them; it must show no property VB6
/// doesn't, as a form's Caption on a UserControl was.
/// </summary>
public class DesignerRootPropertiesTests
{
    private sealed class NullSink : IDeserializeErrorSink { public void LogError(string _) { } }

    // VB6's Properties window, Alphabetic tab, for a new UserControl: 51 rows. Three names were cut at the column's edge
    // in the capture, and are VB6's own: DataBindingBehavior, DataSourceBehavior and InvisibleAtRuntime.
    private static readonly string[] Vb6UserControl =
    [
        "(Name)", "AccessKeys", "Alignable", "Appearance", "AutoRedraw", "BackColor", "BackStyle", "BorderStyle",
        "CanGetFocus", "ClipBehavior", "ClipControls", "ControlContainer", "DataBindingBehavior", "DataSourceBehavior",
        "DefaultCancel", "DrawMode", "DrawStyle", "DrawWidth", "EditAtDesignTime", "Enabled", "FillColor", "FillStyle",
        "Font", "FontTransparent", "ForeColor", "ForwardFocus", "HasDC", "Height", "HitBehavior", "InvisibleAtRuntime",
        "KeyPreview", "MaskColor", "MaskPicture", "MouseIcon", "MousePointer", "OLEDropMode", "Palette", "PaletteMode",
        "Picture", "PropertyPages", "Public", "RightToLeft", "ScaleHeight", "ScaleLeft", "ScaleMode", "ScaleTop",
        "ScaleWidth", "Tag", "ToolboxBitmap", "Width", "Windowless",
    ];

    // The same for a new PropertyPage: 33 rows.
    private static readonly string[] Vb6PropertyPage =
    [
        "(Name)", "Appearance", "AutoRedraw", "BackColor", "Caption", "ClipControls", "DrawMode", "DrawStyle", "DrawWidth",
        "FillColor", "FillStyle", "Font", "FontTransparent", "ForeColor", "HasDC", "Height", "HelpContextID", "KeyPreview",
        "MouseIcon", "MousePointer", "OLEDropMode", "Palette", "PaletteMode", "Picture", "RightToLeft", "ScaleHeight",
        "ScaleLeft", "ScaleMode", "ScaleTop", "ScaleWidth", "StandardSize", "Tag", "Width",
    ];

    private static string File(string kind, string name) =>
        $"VERSION 5.00\r\nBegin VB.{kind} {name} \r\n   ClientHeight    =   3600\r\n   ClientLeft      =   0\r\n"
      + $"   ClientTop       =   0\r\n   ClientWidth     =   4800\r\nEnd\r\nAttribute VB_Name = \"{name}\"\r\n";

    private static (FormDefinition File, FormEditViewModel Designer) Open(string kind, string name, ProjectDefinition? project = null, string? text = null)
    {
        project ??= new ProjectDefinition(VBProjectType.EXE, "P");
        var file = new FormDeserializer().Deserialize(project, text ?? File(kind, name), new NullSink())!;
        var localization = Substitute.For<ILocalizationService>();
        localization.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>());
        return (file, new FormEditViewModel(null!, Substitute.For<IEventBus>(), Substitute.For<HexIDE.Projects.IProjectService>(),
            null!, null!, Substitute.For<ISettingsService>(), localization).Initialize(file));
    }

    private static string[] Listed(FormEditViewModel designer) =>
        [.. PropertyText.InWindowOrder(designer.Form.Instance.BaseClass).Select(p => p.Name)];

    [AvaloniaFact]
    public void A_UserControl_lists_only_properties_VB6s_UserControl_has()
    {
        var (_, designer) = Open("UserControl", "UserControl1");

        Listed(designer).Should().Equal("(Name)", "BackColor", "Enabled", "Font", "ForeColor", "Height", "KeyPreview", "Tag", "Width");
        Listed(designer).Should().BeSubsetOf(Vb6UserControl);
    }

    // #1631, issuecomment-6426450412: HelpContextID belongs in the PropertyPage Properties window.
    [AvaloniaFact]
    public void A_PropertyPage_lists_only_properties_VB6s_PropertyPage_has()
    {
        var (_, designer) = Open("PropertyPage", "PropertyPage1");

        Listed(designer).Should().Equal("(Name)", "BackColor", "Caption", "Font", "ForeColor", "Height", "HelpContextID", "KeyPreview", "Tag", "Width");
        Listed(designer).Should().BeSubsetOf(Vb6PropertyPage);
    }

    // VB6's Properties window lists no Index row for an MDIForm (measured, #5887, issuecomment-7268948373).
    [AvaloniaFact]
    public void An_MDIForm_has_no_Index_row() =>
        PropertyText.InWindowOrder(MDIFormRootClass.Instance).Should().NotContain(VBProperties.DesignIndexProperty);

    // #1970 and #1596: the form lists its measured MousePointer and BorderStyle properties.
    [AvaloniaFact]
    public void A_form_keeps_its_list()
    {
        var (_, designer) = Open("Form", "Form1");

        Listed(designer).Should().Equal("(Name)", "BackColor", "BorderStyle", "Caption", "Enabled", "Font", "ForeColor", "Height", "Icon",
            "KeyPreview", "Left", "MaxButton", "MinButton", "MousePointer", "ShowInTaskbar", "StartUpPosition", "Tag", "Top", "Visible", "Width");
    }

    // The designer finds the root of each kind, and its class is the kind the file names.
    [AvaloniaTheory]
    [InlineData("Form", "Form1")]
    [InlineData("UserControl", "UserControl1")]
    [InlineData("PropertyPage", "PropertyPage1")]
    public void The_root_is_found_and_its_class_is_the_files_kind(string kind, string name)
    {
        var (file, designer) = Open(kind, name);

        designer.Form.Should().NotBeNull();
        designer.Form.Name.Should().Be(name);
        file.Name.Should().Be(name);
        designer.Form.Instance.BaseClass.VBTypeName.Should().Be(file.RootVBTypeName).And.Be($"VB.{kind}");
        designer.Form.Instance.BaseClass.Should().BeAssignableTo<FormComponentClass>();
        VBLoader.FormComponentOf(file).Should().BeSameAs(designer.Form.Instance);
    }

    // Renaming the root renames the document, so it takes the project's rule: a UserControl can't take a module's name.
    [AvaloniaFact]
    public void A_UserControls_root_cannot_take_a_modules_name()
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        project.AddModule(new ModuleDefinition(project, "Module1", ModuleKind.StandardModule));
        var (_, designer) = Open("UserControl", "UserControl1", project);

        var rename = () => designer.Form.Instance.SetUntypedProperty(VBProperties.NameProperty, "Module1");

        rename.Should().Throw<Avalonia.Data.DataValidationException>();
        designer.Form.Name.Should().Be("UserControl1");
    }

    // Designer measurements: docs/vb6-fidelity-oracle/
    // a-picture-in-the-properties-window-and-the-save-and-the-designers-caption-icon.md (#2716).
    private static byte[] IconBytes(string asset)
    {
        using var stream = AssetLoader.Open(new Uri(asset));
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return bytes.ToArray();
    }

    private static byte[] Png(Bitmap bitmap)
    {
        using var stream = new MemoryStream();
        bitmap.Save(stream, PngBitmapEncoderOptions.Default);
        return stream.ToArray();
    }

    private static void Caption(FormEditViewModel designer, Action<Panel> check)
    {
        var view = new FormEditView { DataContext = designer };
        var window = new Window { Content = view, Width = 800, Height = 600 };
        try
        {
            window.Show();
            window.UpdateLayout();
            var panel = (Panel)view.FindControl<Border>("PART_FormTitleBar")!.Parent!;
            check(panel);
        }
        finally { window.Close(); }
    }

    private static Image[] CaptionImages(Panel caption) =>
        caption.GetVisualDescendants().OfType<Image>()
            .Where(i => i.IsEffectivelyVisible).ToArray();

    private static Avalonia.Controls.Shapes.Path[] CaptionGlyphs(Panel caption) =>
        caption.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>()
            .Where(p => p.IsEffectivelyVisible && ReferenceEquals(p.Data, caption.FindResource("Geo.Form")))
            .ToArray();

    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void The_caption_draws_the_forms_own_icon(int border)
    {
        var (_, designer) = Open("Form", "Form1");
        using (designer)
        {
            designer.Form.Instance.UnknownRawProperties.Add(new ComponentInstance.UnknownRawProperty("BorderStyle", [$"BorderStyle = {border}"]));
            var bytes = IconBytes("avares://HexIDE/Icons/AppIcon/hexide.ico");
            designer.Form.Instance.SetProperty(VBProperties.IconProperty, bytes);
            Caption(designer, caption =>
            {
                var images = CaptionImages(caption);
                images.Should().ContainSingle();
                images[0].Width.Should().Be(16);
                images[0].Height.Should().Be(16);
                using var expected = new Bitmap(new MemoryStream(bytes));
                Png((Bitmap)images[0].Source!).Should().Equal(Png(expected));
                CaptionGlyphs(caption).Should().BeEmpty();
            });
        }
    }

    [AvaloniaFact]
    public void No_Icon_line_draws_the_shared_neutral_form_icon()
    {
        var (_, designer) = Open("Form", "Form1");
        using (designer)
        Caption(designer, caption =>
        {
            var images = CaptionImages(caption);
            images.Should().ContainSingle();
            using var expected = new Bitmap(new MemoryStream(IconBytes("avares://HexIDE.Runtime/form.ico")));
            Png((Bitmap)images[0].Source!).Should().Equal(Png(expected));
            CaptionGlyphs(caption).Should().BeEmpty();
        });
    }

    [AvaloniaFact]
    public void Caption_and_BackColor_edits_reuse_the_default_caption_icon()
    {
        using var designer = Open("Form", "Form1").Designer;
        var icon = designer.CaptionIcon;
        icon.Should().NotBeNull();

        using var assertions = new AssertionScope();
        designer.Form.Instance.SetProperty(VBProperties.CaptionProperty, "Renamed caption");
        designer.CaptionIcon.Should().BeSameAs(icon, "the caption edit keeps the same icon bytes");

        designer.Form.Instance.SetProperty(VBProperties.BackColorProperty, VBColor.FromOle(0x00C0FFFF));
        designer.CaptionIcon.Should().BeSameAs(icon, "the background edit keeps the same icon bytes");
    }

    [AvaloniaTheory]
    [InlineData(4, -1)]
    [InlineData(5, -1)]
    [InlineData(2, 0)]
    public void Tool_windows_and_ControlBox_False_draw_no_caption_icon(int border, int controlBox)
    {
        var (_, designer) = Open("Form", "Form1");
        using (designer)
        {
            designer.Form.Instance.UnknownRawProperties.Add(new ComponentInstance.UnknownRawProperty("BorderStyle", [$"BorderStyle = {border}"]));
            designer.Form.Instance.UnknownRawProperties.Add(new ComponentInstance.UnknownRawProperty("ControlBox", [$"ControlBox = {controlBox}"]));
            designer.Form.Instance.SetProperty(VBProperties.IconProperty, IconBytes("avares://HexIDE/Icons/AppIcon/hexide.ico"));
            Caption(designer, caption =>
            {
                CaptionImages(caption).Should().BeEmpty();
                CaptionGlyphs(caption).Should().BeEmpty();
            });
        }
    }

    [AvaloniaTheory]
    [InlineData(2)]
    [InlineData(3)]
    public void None_keeps_the_form_glyph_as_the_generic_window_standin(int border)
    {
        var (_, designer) = Open("Form", "Form1");
        using (designer)
        {
            designer.Form.Instance.UnknownRawProperties.Add(new ComponentInstance.UnknownRawProperty("BorderStyle", [$"BorderStyle = {border}"]));
            designer.Form.Instance.SetProperty(VBProperties.IconProperty, new byte[] { 0x6c, 0x74, 0, 0, 0, 0, 0, 0 });
            Caption(designer, caption =>
            {
                CaptionImages(caption).Should().BeEmpty();
                CaptionGlyphs(caption).Should().ContainSingle();
            });
        }
    }

    [AvaloniaFact]
    public void A_loaded_tool_window_draws_no_caption_icon()
    {
        var text = File("Form", "Form1").Replace("End\r\n", "   BorderStyle = 4 'Fixed ToolWindow\r\nEnd\r\n");
        var (_, designer) = Open("Form", "Form1", text: text);
        using (designer)
        {
            designer.Form.Instance.UnknownRawProperties.Should().NotContain(p => p.Name == "BorderStyle");
            Caption(designer, caption =>
            {
                CaptionImages(caption).Should().BeEmpty();
                CaptionGlyphs(caption).Should().BeEmpty();
            });
        }
    }

    private static void DesignerWindow(FormEditViewModel designer, Action<FormEditView, Window> check) =>
        DesignerWindow(designer, 1, check);

    private static void DesignerWindow(FormEditViewModel designer, double scaling, Action<FormEditView, Window> check)
    {
        var view = new FormEditView { DataContext = designer };
        var window = new Window { Content = view, Width = 800, Height = 600 };
        if (scaling != 1)
            window.SetRenderScaling(scaling);
        // App.axaml compiles the caption-button and resize-handle themes into its merged dictionaries.
        var app = new App();
        app.LoadMarkup();
        var resources = app.Resources;
        app.Resources = new ResourceDictionary();
        window.Resources.MergedDictionaries.Add(resources);
        try
        {
            window.Show();
            var buttons = view.GetVisualDescendants().OfType<MDICaptionButtons>().Single();
            buttons.Theme = (ControlTheme)window.FindResource(typeof(MDICaptionButtons))!;
            buttons.ApplyStyling();
            buttons.ApplyTemplate();
            window.UpdateLayout();
            check(view, window);
        }
        finally { window.Close(); }
    }

    private static Border TitleBar(FormEditView view) => view.FindControl<Border>("PART_FormTitleBar")!;

    private static ClassicBorderDecorator Frame(FormEditView view) => view.FindControl<ClassicBorderDecorator>("FormContainer")!;

    private static DockPanel Client(FormEditView view) => view.FindControl<DockPanel>("FormClient")!;

    private static Button[] VisibleCaptionButtons(FormEditView view) => ((Panel)TitleBar(view).Parent!)
        .GetVisualDescendants().OfType<Button>().Where(button => button.IsEffectivelyVisible).ToArray();

    private static void CheckFrameless(FormEditView view)
    {
        TitleBar(view).IsEffectivelyVisible.Should().BeFalse("the designer has no title bar");
        Frame(view).BorderThickness.Should().Be(default(Thickness));
        Frame(view).Padding.Should().Be(default(Thickness));
        Frame(view).Bounds.Size.Should().Be(Client(view).Bounds.Size);
        Client(view).TranslatePoint(default, Frame(view)).Should().Be(new Point(0, 0));
    }

    private static FormEditViewModel OpenFormWithBorderStyle(int border, string properties = "")
    {
        var text = File("Form", "Form1").Replace("End\r\n", $"   Caption = \"Form1\"\r\n   BorderStyle = {border}\r\n{properties}End\r\n");
        return Open("Form", "Form1", text: text).Designer;
    }

    // VB6 SP6's designer, 2026-12-01 at 96 dpi: https://github.com/hexide-io/HexIDE/pull/6041 (#5304).
    [AvaloniaFact]
    public void A_loaded_borderless_form_draws_only_its_client()
    {
        using var designer = OpenFormWithBorderStyle(0);
        DesignerWindow(designer, (view, _) =>
        {
            CheckFrameless(view);
            Client(view).Bounds.Size.Should().Be(new Size(320, 240));
            view.FindControl<Button>("PreviewFormButton")!.IsEffectivelyVisible.Should().BeTrue();
        });
    }

    [AvaloniaTheory]
    [InlineData(4)]
    [InlineData(5)]
    public void A_loaded_tool_window_draws_only_a_16_pixel_close_button(int border)
    {
        using var designer = OpenFormWithBorderStyle(border);
        DesignerWindow(designer, (view, _) =>
        {
            TitleBar(view).IsEffectivelyVisible.Should().BeTrue();
            var buttons = VisibleCaptionButtons(view);
            buttons.Select(button => button.Name).Should().Equal("PART_CloseButton");
            buttons.Single().Bounds.Size.Should().Be(new Size(16, 16));
        });
    }

    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(2)]
    public void A_loaded_fixed_or_sizable_window_keeps_its_three_buttons_and_frame(int border)
    {
        using var designer = OpenFormWithBorderStyle(border);
        DesignerWindow(designer, (view, _) =>
        {
            TitleBar(view).IsEffectivelyVisible.Should().BeTrue();
            VisibleCaptionButtons(view).Select(button => button.Name).Should()
                .Equal("PART_MinimizeButton", "PART_RestoreButton", "PART_CloseButton");
            Frame(view).BorderThickness.Should().Be(new Thickness(2));
            Frame(view).Padding.Should().Be(new Thickness(border == 1 ? 1 : 6));
        });
    }

    // VB6 SP6's designer at 96 dpi, Windows 10's default theme (#6042, #6071):
    // https://github.com/hexide-io/HexIDE/pull/6041 and https://github.com/hexide-io/HexIDE/pull/6070.
    [AvaloniaTheory]
    [InlineData(1, 326, 269, 3, 26, false, 14, "")]
    [InlineData(2, 336, 279, 8, 31, false, 14, "")]
    [InlineData(3, 326, 269, 3, 26, true, 14, "")]
    [InlineData(3, 326, 269, 3, 26, true, 14, "   MinButton = 0\r\n   MaxButton = 0\r\n   ShowInTaskbar = 0\r\n")]
    [InlineData(3, 326, 269, 3, 26, true, 14, "   MinButton = -1\r\n   MaxButton = -1\r\n")]
    [InlineData(4, 326, 269, 3, 26, true, 16, "")]
    [InlineData(5, 336, 279, 8, 31, true, 16, "")]
    public void A_loaded_form_draws_the_measured_frame_and_caption_buttons(int border, int width, int height,
        int left, int top, bool closeOnly, int closeHeight, string properties)
    {
        using var designer = OpenFormWithBorderStyle(border, properties);
        DesignerWindow(designer, (view, _) =>
        {
            using var assertions = new AssertionScope();
            Frame(view).Bounds.Size.Should().Be(new Size(width, height));
            Client(view).TranslatePoint(default, Frame(view)).Should().Be(new Point(left, top));
            TitleBar(view).Bounds.Height.Should().Be(22);
            CheckCaptionButtons(view, closeOnly);
            // HexIDE's normal Close stays 16 × 14, including on a Fixed Dialog. Tool windows have their own 16 × 16 Close.
            VisibleCaptionButtons(view).Single(button => button.Name == "PART_CloseButton").Bounds.Size.Should()
                .Be(new Size(16, closeHeight));
        });
    }

    private static void CheckCaptionButtons(FormEditView view, bool closeOnly)
    {
        string[] names = closeOnly ? ["PART_CloseButton"] : ["PART_MinimizeButton", "PART_RestoreButton", "PART_CloseButton"];
        VisibleCaptionButtons(view).Select(button => button.Name).Should().Equal(names);
    }

    private static FormEditViewModel OpenCaptionForm(int border, bool showIcon) => Open("Form", "Form1", text: $"""
        VERSION 5.00
        Begin VB.Form Form1
           Caption         =   "Form1"
           BorderStyle     =   {border}
           ControlBox      =   {(showIcon ? -1 : 0)}
           ClientHeight    =   4410
           ClientWidth     =   7755
        End
        Attribute VB_Name = "Form1"
        """).Designer;

    // https://github.com/hexide-io/HexIDE/issues/6764 saw a 131-character caption widen a 7755-twip designer form at 150% scaling.
    private static readonly string LongCaption = new('W', 131);

    [AvaloniaTheory]
    [InlineData(2, true, 1)]
    [InlineData(2, true, 1.5)]
    [InlineData(2, false, 1)]
    [InlineData(2, false, 1.5)]
    [InlineData(3, true, 1)]
    [InlineData(3, true, 1.5)]
    public void A_long_caption_trims_inside_the_width_of_the_client(int border, bool showIcon, double scaling)
    {
        using var designer = OpenCaptionForm(border, showIcon);
        DesignerWindow(designer, scaling, (view, window) =>
        {
            var frame = Frame(view);
            var client = Client(view);
            var titleBar = TitleBar(view);
            var caption = ((Panel)titleBar.Parent!).GetVisualDescendants().OfType<TextBlock>().Single();
            var buttons = ((DockPanel)caption.Parent!).Children.OfType<MDICaptionButtons>().Single();
            var shortFrame = frame.Bounds;
            var shortClientOrigin = client.TranslatePoint(default, frame);
            var shortCaptionSpace = caption.Bounds;
            var shortButtons = buttons.Bounds;
            window.RenderScaling.Should().Be(scaling);
            designer.HasCaptionIcon.Should().Be(showIcon);
            designer.HasDialogTitleBar.Should().Be(border == 3);
            designer.Form.Width.Should().Be(517);

            designer.Form.Instance.SetProperty(VBProperties.CaptionProperty, LongCaption);
            window.UpdateLayout();

            using var assertions = new AssertionScope();
            frame.Bounds.Should().Be(shortFrame, "the caption must not widen the frame");
            client.TranslatePoint(default, frame).Should().Be(shortClientOrigin, "the client must stay aligned with the title bar");
            titleBar.Bounds.Width.Should().Be(client.Bounds.Width);
            buttons.Bounds.Should().Be(shortButtons, "the caption buttons stay at the right edge of the client");
            caption.Bounds.Left.Should().Be(shortCaptionSpace.Left, "the caption starts after the icon when one is shown");
            caption.Bounds.Width.Should().BeLessThanOrEqualTo(shortCaptionSpace.Width, "the text is limited to the space before the buttons");
            caption.Text.Should().Be(LongCaption);
            caption.TextTrimming.Should().Be(TextTrimming.CharacterEllipsis);
            caption.TextLayout.TextLines.Single().HasCollapsed.Should().BeTrue();
        });
    }

    [AvaloniaTheory]
    [InlineData(2, true, 1)]
    [InlineData(2, true, 1.5)]
    [InlineData(2, false, 1)]
    [InlineData(2, false, 1.5)]
    [InlineData(3, true, 1)]
    [InlineData(3, true, 1.5)]
    public void A_short_caption_keeps_its_frame_and_caption_bounds(int border, bool showIcon, double scaling)
    {
        using var designer = OpenCaptionForm(border, showIcon);
        DesignerWindow(designer, scaling, (view, _) =>
        {
            var frame = Frame(view);
            var titleBar = TitleBar(view);
            var caption = ((Panel)titleBar.Parent!).GetVisualDescendants().OfType<TextBlock>().Single();
            var client = Client(view);
            var left = showIcon ? 16 : 0;
            var buttonsWidth = border == 3 ? 16 : 50;
            var frameSide = border == 3 ? 3 : 8;
            var tolerance = 1 / scaling;

            frame.Bounds.Width.Should().BeApproximately(517 + 2 * frameSide, tolerance);
            frame.Bounds.Height.Should().BeApproximately(294 + 23 + 2 * frameSide, tolerance);
            titleBar.Bounds.Width.Should().Be(client.Bounds.Width);
            caption.Bounds.Left.Should().Be(left);
            caption.Bounds.Width.Should().BeApproximately(client.Bounds.Width - 2 - left - buttonsWidth, tolerance);
            caption.Bounds.Center.Y.Should().BeApproximately(titleBar.Bounds.Height / 2, tolerance);
            caption.TextLayout.TextLines.Single().HasCollapsed.Should().BeFalse();
        });
    }

    // The client grows by whole units wherever the pointer stops, so what's saved is a multiple of 15 twips, as VB6's is (#8376).
    [AvaloniaTheory]
    [InlineData(1, 40, 20, 40, 20)]
    [InlineData(1.25, 51, 26, 41, 21)]
    [InlineData(1.5, 61, 31, 41, 21)]
    [InlineData(1.75, 71, 36, 41, 21)]
    public void Dragging_the_frames_handle_with_a_long_caption_moves_the_frame_and_resizes_its_client(double scaling,
        int devicePixelsAcross, int devicePixelsDown, int across, int down)
    {
        using var designer = OpenCaptionForm(2, showIcon: true);
        designer.Form.Instance.SetProperty(VBProperties.CaptionProperty, LongCaption);
        designer.SelectedComponent = designer.Form;
        DesignerWindow(designer, scaling, (view, window) =>
        {
            window.Width = 2200;
            window.UpdateLayout();
            var frame = Frame(view);
            var client = Client(view);
            var adorner = AdornerLayer.GetAdorner(frame)!;
            var handle = adorner.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PART_BottomRight");
            var center = handle.Bounds.Size / 2;
            var start = handle.TranslatePoint(new Point(center.Width, center.Height), window)!.Value;
            var end = start + new Vector(devicePixelsAcross / scaling, devicePixelsDown / scaling);
            var expected = new Size(designer.Form.Width + across, designer.Form.Height + down);
            var expectedFrame = frame.Bounds.Size + new Size(across, down);
            var tolerance = 1 / scaling + 0.01;
            window.MouseDown(start, MouseButton.Left);
            window.MouseMove(end, RawInputModifiers.LeftMouseButton);
            window.MouseUp(end, MouseButton.Left);
            window.UpdateLayout();

            using var assertions = new AssertionScope();
            new Size(designer.Form.Width, designer.Form.Height).Should().Be(expected);
            // What's drawn is rounded to a device pixel.
            client.Bounds.Width.Should().BeApproximately(expected.Width, tolerance);
            client.Bounds.Height.Should().BeApproximately(expected.Height, tolerance);
            frame.Bounds.Width.Should().BeApproximately(expectedFrame.Width, tolerance);
            frame.Bounds.Height.Should().BeApproximately(expectedFrame.Height, tolerance);
            var handleNow = handle.TranslatePoint(new Point(center.Width, center.Height), window)!.Value;
            handleNow.X.Should().BeApproximately(end.X, 1);
            handleNow.Y.Should().BeApproximately(end.Y, 1);
        });
    }

    [AvaloniaFact]
    public void An_unrecognised_BorderStyle_uses_the_fixed_frame_with_a_window_title_bar()
    {
        using var designer = OpenFormWithBorderStyle(6);
        DesignerWindow(designer, (view, _) =>
        {
            Client(view).TranslatePoint(default, Frame(view)).Should().Be(new Point(3, 26));
            CheckCaptionButtons(view, closeOnly: false);
        });
    }

    [AvaloniaFact]
    public void A_UserControl_stays_frameless()
    {
        using var designer = Open("UserControl", "UserControl1").Designer;
        DesignerWindow(designer, (view, _) => CheckFrameless(view));
    }

    [AvaloniaFact]
    public void Dragging_a_borderless_forms_resize_handle_sizes_its_client()
    {
        using var designer = OpenFormWithBorderStyle(0);
        designer.SelectedComponent = designer.Form;
        DesignerWindow(designer, (view, window) =>
        {
            var adorner = AdornerLayer.GetAdorner(Frame(view))!;
            var handle = adorner.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PART_BottomRight");
            var start = handle.TranslatePoint(new Point(handle.Bounds.Width / 2, handle.Bounds.Height / 2), window)!.Value;
            var end = start + new Vector(40, 20);
            window.MouseDown(start, MouseButton.Left);
            window.MouseMove(end, RawInputModifiers.LeftMouseButton);
            window.MouseUp(end, MouseButton.Left);
            window.UpdateLayout();

            Client(view).Bounds.Size.Should().Be(new Size(360, 260));
        });
    }

    [AvaloniaFact]
    public void BorderStyle_None_edit_and_undo_refresh_the_frame_and_title_bar()
    {
        var bus = new EventBus();
        var loc = Substitute.For<ILocalizationService>();
        var form = new FormDefinition(new ProjectDefinition(VBProjectType.EXE, "P"), FormComponentClass.Instance, "Form1");
        form.Components[0].SetUntypedProperty(FormProperties.FormBorderStyleProperty, Enum.ToObject(FormProperties.FormBorderStyleProperty.PropertyType, 2));
        using var designer = new FormEditViewModel(null!, bus, null!, null!, null!, Substitute.For<ISettingsService>(), loc).Initialize(form);
        var dock = Substitute.For<IDocumentDockService>();
        dock.ActiveDocument.Returns(designer);
        var grid = new PropertiesToolViewModel(dock, bus, Substitute.For<IWindowManager>(), loc);
        designer.SelectedComponent = designer.Form;
        var row = grid.Properties.OfType<PropertyViewModel>().Single(p => p.PropertyClass == FormProperties.FormBorderStyleProperty);
        DesignerWindow(designer, (view, window) =>
        {
            TitleBar(view).IsEffectivelyVisible.Should().BeTrue();
            row.Value = Enum.ToObject(row.PropertyClass.PropertyType, 0);
            window.UpdateLayout();
            CheckFrameless(view);
            designer.UndoStack.Undo();
            window.UpdateLayout();
            TitleBar(view).IsEffectivelyVisible.Should().BeTrue();
            Frame(view).BorderThickness.Should().Be(new Thickness(2));
            designer.UndoStack.Redo();
            window.UpdateLayout();
            CheckFrameless(view);
        });
    }

    [AvaloniaTheory]
    [InlineData(2, 1, 8, 3, false)]
    [InlineData(1, 3, 3, 3, true)]
    public void BorderStyle_edits_undo_and_redo_update_the_frame_and_buttons(int before, int after,
        int beforeInset, int afterInset, bool closeOnlyAfterEdit)
    {
        var bus = new EventBus();
        var loc = Substitute.For<ILocalizationService>();
        var form = new FormDefinition(new ProjectDefinition(VBProjectType.EXE, "P"), FormComponentClass.Instance, "Form1");
        form.Components[0].SetUntypedProperty(FormProperties.FormBorderStyleProperty, Enum.ToObject(FormProperties.FormBorderStyleProperty.PropertyType, before));
        using var designer = new FormEditViewModel(null!, bus, null!, null!, null!, Substitute.For<ISettingsService>(), loc).Initialize(form);
        var dock = Substitute.For<IDocumentDockService>();
        dock.ActiveDocument.Returns(designer);
        var grid = new PropertiesToolViewModel(dock, bus, Substitute.For<IWindowManager>(), loc);
        designer.SelectedComponent = designer.Form;
        var row = grid.Properties.OfType<PropertyViewModel>().Single(p => p.PropertyClass == FormProperties.FormBorderStyleProperty);
        DesignerWindow(designer, (view, window) =>
        {
            void Check(int inset, bool closeOnly, string step)
            {
                using var assertions = new AssertionScope(step);
                window.UpdateLayout();
                Client(view).TranslatePoint(default, Frame(view)).Should().Be(new Point(inset, inset + 23));
                CheckCaptionButtons(view, closeOnly);
            }

            using var assertions = new AssertionScope();
            Check(beforeInset, closeOnly: false, "before edit");
            row.Value = Enum.ToObject(row.PropertyClass.PropertyType, after);
            Check(afterInset, closeOnlyAfterEdit, "after edit");
            designer.UndoStack.Undo();
            Check(beforeInset, closeOnly: false, "after undo");
            designer.UndoStack.Redo();
            Check(afterInset, closeOnlyAfterEdit, "after redo");
        });
    }

    [AvaloniaFact]
    public void BorderStyle_row_updates_the_caption_through_undo_and_redo()
    {
        var bus = new EventBus();
        var loc = Substitute.For<ILocalizationService>();
        var form = new FormDefinition(new ProjectDefinition(VBProjectType.EXE, "P"), FormComponentClass.Instance, "Form1");
        using var designer = new FormEditViewModel(null!, bus, null!, null!, null!, Substitute.For<ISettingsService>(), loc).Initialize(form);
        var dock = Substitute.For<IDocumentDockService>();
        dock.ActiveDocument.Returns(designer);
        var grid = new PropertiesToolViewModel(dock, bus, Substitute.For<IWindowManager>(), loc);
        designer.SelectedComponent = designer.Form;
        var row = grid.Properties.OfType<PropertyViewModel>().Single(p => p.PropertyClass == FormProperties.FormBorderStyleProperty);
        Caption(designer, caption =>
        {
            CaptionImages(caption).Should().ContainSingle();
            var original = Png((Bitmap)CaptionImages(caption).Single().Source!);
            row.Value = Enum.ToObject(row.PropertyClass.PropertyType, 4);
            CaptionImages(caption).Should().BeEmpty();
            CaptionGlyphs(caption).Should().BeEmpty();
            designer.UndoStack.Undo();
            Png((Bitmap)CaptionImages(caption).Single().Source!).Should().Equal(original);
            designer.UndoStack.Redo();
            CaptionImages(caption).Should().BeEmpty();
            CaptionGlyphs(caption).Should().BeEmpty();
        });
    }

    [AvaloniaFact]
    public async Task Loading_the_Icon_row_updates_the_caption_and_undo_restores_it()
    {
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid() + ".ico");
        System.IO.File.WriteAllBytes(path, IconBytes("avares://HexIDE/Icons/AppIcon/hexide.ico"));
        try
        {
            var bus = new EventBus();
            var loc = Substitute.For<ILocalizationService>();
            var form = new FormDefinition(new ProjectDefinition(VBProjectType.EXE, "P"), FormComponentClass.Instance, "Form1");
            using var designer = new FormEditViewModel(null!, bus, null!, null!, null!, Substitute.For<ISettingsService>(), loc).Initialize(form);
            var dock = Substitute.For<IDocumentDockService>();
            dock.ActiveDocument.Returns(designer);
            var windows = Substitute.For<IWindowManager>();
            windows.OpenFilePickerAsync(Arg.Any<FilePickerOpenOptions>()).Returns(new[] { path });
            var grid = new PropertiesToolViewModel(dock, bus, windows, loc);
            designer.SelectedComponent = designer.Form;
            var row = grid.Properties.OfType<PropertyViewModel>().Single(p => p.PropertyClass == VBProperties.IconProperty);
            var view = new FormEditView { DataContext = designer };
            var window = new Window { Content = view, Width = 800, Height = 600 };
            try
            {
                window.Show();
                window.UpdateLayout();
                var caption = (Panel)view.FindControl<Border>("PART_FormTitleBar")!.Parent!;
                var before = CaptionImages(caption);
                before.Should().ContainSingle();
                var original = Png((Bitmap)before[0].Source!);
                await row.LoadPictureCommand.ExecuteAsync(null);
                window.UpdateLayout();
                using var expected = new Bitmap(path);
                Png((Bitmap)CaptionImages(caption).Single().Source!).Should().Equal(Png(expected)).And.NotEqual(original);
                designer.UndoStack.Undo();
                window.UpdateLayout();
                Png((Bitmap)CaptionImages(caption).Single().Source!).Should().Equal(original);
                designer.UndoStack.Redo();
                window.UpdateLayout();
                Png((Bitmap)CaptionImages(caption).Single().Source!).Should().Equal(Png(expected));
            }
            finally { window.Close(); }
        }
        finally { System.IO.File.Delete(path); }
    }

    // ── The root's class gives the caption (#5633) ──────────────────────────────────────────────────

    // A Form whose class answers the caption contract its own way, for the containment tests: the rest is the Form's.
    private sealed class OwnCaptionForm(Func<ComponentInstance, DesignerCaption?> caption) : FormComponentClass, IDesignerCaption
    {
        public int Asked { get; private set; }
        DesignerCaption IDesignerCaption.CaptionOf(ComponentInstance instance)
        {
            Asked++;
            return caption(instance)!;
        }
    }

    private sealed class FormWithoutCaption() : ComponentBaseClass([VBProperties.CaptionProperty])
    {
        public override string Name => "Form";
        public override string VBTypeName => "VB.Form";
        public override ComponentRole Role => ComponentRole.Form;
        protected override Control InstantiateInternal(ComponentInstance instance) => new();
    }

    // A plain control that also answers the caption contract: only a designer's root is ever asked.
    private sealed class CaptionedControl : IComponentClass, IDesignerCaption
    {
        public int Asked { get; private set; }
        public string Name => "Gauge";
        public string VBTypeName => "Acme.Gauge";
        public string ClassName => "Gauge";
        public bool IsVisual => true;
        public IReadOnlyList<PropertyClass> Properties => [VBProperties.NameProperty];
        public IReadOnlyDictionary<string, PropertyClass> PropertiesByName => new Dictionary<string, PropertyClass>();
        public IReadOnlyList<EventClass> Events => [];
        public IReadOnlyList<PropertyChange> ApplyDesignerConsequences(ComponentInstance instance, PropertyClass property) => [];
        public DesignerCaption CaptionOf(ComponentInstance instance)
        {
            Asked++;
            return new DesignerCaption(null, UseFormGlyph: false, Visible: false);
        }
    }

    private sealed class Captured : Serilog.Core.ILogEventSink, IDisposable
    {
        private readonly Serilog.ILogger previous = Serilog.Log.Logger;
        public List<Serilog.Events.LogEvent> Events { get; } = [];
        public Captured() => Serilog.Log.Logger = new Serilog.LoggerConfiguration().MinimumLevel.Verbose().WriteTo.Sink(this).CreateLogger();
        public void Emit(Serilog.Events.LogEvent logEvent) { lock (Events) Events.Add(logEvent); }
        public void Dispose() => Serilog.Log.Logger = previous;
    }

    private static FormEditViewModel Designer(FormDefinition form)
    {
        var localization = Substitute.For<ILocalizationService>();
        localization.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>());
        return new FormEditViewModel(null!, Substitute.For<IEventBus>(), Substitute.For<HexIDE.Projects.IProjectService>(),
            null!, null!, Substitute.For<ISettingsService>(), localization).Initialize(form);
    }

    [AvaloniaFact]
    public void A_root_class_can_request_no_title_bar()
    {
        var root = new OwnCaptionForm(_ => new DesignerCaption(null, UseFormGlyph: false, Visible: false)
            { TitleBar = DesignerTitleBar.None });
        using var designer = Designer(new FormDefinition(new ProjectDefinition(VBProjectType.EXE, "P"), root, "Form1"));
        DesignerWindow(designer, (view, _) => CheckFrameless(view));
    }

    [AvaloniaFact]
    public void A_root_class_can_change_its_title_bar_when_Caption_changes()
    {
        const string editedCaption = "Dialog caption";
        var root = new OwnCaptionForm(instance => new DesignerCaption(null, UseFormGlyph: false, Visible: false)
        {
            TitleBar = instance.GetPropertyOrDefault(VBProperties.CaptionProperty) == editedCaption
                ? DesignerTitleBar.Dialog : DesignerTitleBar.Window
        });
        using var designer = Designer(new FormDefinition(new ProjectDefinition(VBProjectType.EXE, "P"), root, "Form1"));
        using var monitor = designer.Form.Monitor();
        designer.HasDialogTitleBar.Should().BeFalse();

        designer.Form.Instance.SetProperty(VBProperties.CaptionProperty, editedCaption);

        designer.HasDialogTitleBar.Should().BeTrue();
        monitor.Should().RaisePropertyChangeFor(form => form.Caption);
    }

    // #6307 measured only Width and Height changes while dragging the form's bottom-right handle.
    [AvaloniaFact]
    public void Dragging_the_forms_resize_handle_keeps_its_caption_without_asking_the_root_class()
    {
        var bytes = IconBytes("avares://HexIDE.Runtime/form.ico");
        var root = new OwnCaptionForm(_ => new DesignerCaption(bytes, UseFormGlyph: false, Visible: true));
        var form = new FormDefinition(new ProjectDefinition(VBProjectType.EXE, "P"), root, "Form1");
        form.Components[0].SetProperty(VBProperties.WidthProperty, 320d).SetProperty(VBProperties.HeightProperty, 240d);
        using var designer = Designer(form);
        designer.SelectedComponent = designer.Form;
        var icon = designer.CaptionIcon;
        icon.Should().NotBeNull();
        var asked = root.Asked;

        DesignerWindow(designer, (view, window) =>
        {
            var adorner = AdornerLayer.GetAdorner(Frame(view))!;
            var handle = adorner.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PART_BottomRight");
            var start = handle.TranslatePoint(new Point(handle.Bounds.Width / 2, handle.Bounds.Height / 2), window)!.Value;
            var end = start + new Vector(40, 20);
            window.MouseDown(start, MouseButton.Left);
            window.MouseMove(end, RawInputModifiers.LeftMouseButton);
            window.MouseUp(end, MouseButton.Left);
            window.UpdateLayout();

            Client(view).Bounds.Size.Should().Be(new Size(360, 260));
            designer.CaptionIcon.Should().BeSameAs(icon);
            root.Asked.Should().Be(asked);
        });
    }

    // #8883: at the top left and a DIP for each pixel, on any display, under the controls.
    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(1.5)]
    public void The_designer_shows_the_picture_a_form_was_saved_with(double scaling)
    {
        var image = IconBytes("avares://HexIDE.Runtime/form.ico");
        byte[] record = [.. BitConverter.GetBytes(image.Length + 8), 0x6C, 0x74, 0, 0, .. BitConverter.GetBytes(image.Length), .. image];
        var form = new FormDefinition(new ProjectDefinition(VBProjectType.EXE, "P"), FormComponentClass.Instance, "Form1");
        using (var plain = Designer(form))
            plain.BackgroundPicture.Should().BeNull();
        form.Components[0].UnknownRawProperties.Add(new("Picture", ["   Picture         =   \"Form1.frx\":0000"], new Dictionary<int, byte[]> { [0] = record }));
        using var designer = Designer(form);
        var size = designer.BackgroundPicture!.PixelSize;

        DesignerWindow(designer, (view, window) =>
        {
            window.SetRenderScaling(scaling);
            window.UpdateLayout();
            var picture = view.FindControl<Image>("FormPicture")!;
            picture.Bounds.Should().Be(new Rect(0, 0, size.Width, size.Height));
            picture.TranslatePoint(default, Client(view)).Should().Be(new Point(0, 0));
            view.InputHitTest(picture.TranslatePoint(new Point(4, 4), view)!.Value).Should().NotBeSameAs(picture, "a click there is the form's");
        });
    }

    [AvaloniaFact]
    public void A_root_class_without_the_caption_contract_gets_a_window_title_bar()
    {
        using var designer = Designer(new FormDefinition(new ProjectDefinition(VBProjectType.EXE, "P"), new FormWithoutCaption(), "Form1"));
        DesignerWindow(designer, (view, _) =>
        {
            TitleBar(view).IsEffectivelyVisible.Should().BeTrue();
            Frame(view).Padding.Should().Be(new Thickness(2));
            TitleBar(view).Bounds.Height.Should().Be(22);
            VisibleCaptionButtons(view).Select(button => button.Name).Should()
                .Equal("PART_MinimizeButton", "PART_RestoreButton", "PART_CloseButton");
        });
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_root_class_that_throws_or_answers_null_shows_the_form_glyph_and_is_logged_once(bool throws)
    {
        DesignerClassCalls.ForgetReported();
        using var log = new Captured();
        var root = new OwnCaptionForm(_ => throws ? throw new InvalidOperationException("caption broke") : null);
        var form = new FormDefinition(new ProjectDefinition(VBProjectType.EXE, "P"), root, "Form1");
        var designer = Designer(form);
        using (designer)
        {
            designer.RefreshCaptionIcon();
            root.Asked.Should().Be(2, "the designer asked as it opened, and again here");
            Caption(designer, caption =>
            {
                CaptionImages(caption).Should().BeEmpty();
                CaptionGlyphs(caption).Should().ContainSingle();
            });
        }
        var reports = log.Events.Where(e => e.RenderMessage().Contains("IDesignerCaption", StringComparison.Ordinal)).ToList();
        reports.Select(e => e.Level).Should().StartWith(Serilog.Events.LogEventLevel.Warning)
            .And.HaveCountGreaterThanOrEqualTo(2);
        reports.Skip(1).Should().OnlyContain(e => e.Level == Serilog.Events.LogEventLevel.Debug);
        if (throws) reports[0].Exception!.Message.Should().Be("caption broke");
    }

    [AvaloniaFact]
    public void A_control_on_the_form_is_never_asked_for_a_caption_whatever_its_class_implements()
    {
        var root = new OwnCaptionForm(_ => new DesignerCaption(null, UseFormGlyph: true, Visible: true));
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var shell = new FormDefinition(project, root, "Form1");
        var control = new CaptionedControl();
        var gauge = new ComponentInstance(control, "Gauge1")
            .SetProperty(VBProperties.WidthProperty, 100d).SetProperty(VBProperties.HeightProperty, 50d);
        gauge.SetContainer(shell.Components[0]);
        var form = new FormDefinition(project, [shell.Components[0], gauge], "");
        var designer = Designer(form);
        using (designer)
        {
            designer.RefreshCaptionIcon();

            designer.AllComponents.Select(c => c.Instance).Should().Contain(gauge);
            root.Asked.Should().Be(2);
            control.Asked.Should().Be(0);
        }
    }

    [AvaloniaFact]
    public void A_class_whose_drawn_defaults_throw_is_logged_and_the_control_keeps_its_name()
    {
        DesignerClassCalls.ForgetReported();
        using var log = new Captured();
        var throwing = Substitute.For<IComponentClass, IDesignerDrawnDefaults>();
        ((IDesignerDrawnDefaults)throwing).When(d => d.Drawn(Arg.Any<ComponentInstance>(), Arg.Any<string>()))
            .Do(_ => throw new InvalidOperationException("drawn broke"));
        throwing.VBTypeName.Returns("Acme.Dial");
        var dial = new ComponentInstance(throwing, "Dial1");

        DesignerClassCalls.Drawn(dial, "Dial1");
        DesignerClassCalls.Drawn(dial, "Dial1");

        dial.GetPropertyOrDefault(VBProperties.NameProperty).Should().Be("Dial1");
        log.Events.Where(e => e.Exception?.Message == "drawn broke").Select(e => e.Level)
            .Should().Equal(Serilog.Events.LogEventLevel.Warning, Serilog.Events.LogEventLevel.Debug);
    }
}
