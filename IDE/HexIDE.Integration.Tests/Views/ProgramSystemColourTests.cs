using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using HexIDE.Converters;
using HexIDE.Runtime;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Themes;

namespace HexIDE.Integration.Tests.Views;

/// <summary>
/// A VB6 system colour is the program's, not the IDE theme's (#806). A theme pack restyles the IDE's chrome through
/// <see cref="ColorKeyMapping"/>; nothing it can set may reach a control as a running program or the designer draws it,
/// nor the colour a form's BackColor or a Properties window swatch resolves to.
/// </summary>
public sealed class ProgramSystemColourTests : IDisposable
{
    // No VB6 system colour and no shipped pack uses it, so a pixel of it can only have come from the pack below.
    private static readonly Color Sentinel = Color.Parse("#13579B");

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "HexIDE-806-" + Guid.NewGuid());

    public ProgramSystemColourTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, true);

    // Every system colour a pack can name set to the sentinel. What SimpleTheme draws from its own palette, the Theme*
    // brushes and the variant a dark pack switches, is #909's, so this pack names neither and stays Light.
    private ThemeService SentinelPack()
    {
        var colours = string.Join(",", ColorKeyMapping.Table.Where(entry => entry.Value.Key is Classic.CommonControls.SystemResourceKey)
            .Select(entry => $"\"{entry.Key}\":\"#13579B\""));
        File.WriteAllText(Path.Combine(_directory, "Sentinel.json"),
            "{\"name\":\"Sentinel\",\"themeVariant\":\"Light\",\"colors\":{" + colours + "}}");
        return new ThemeService(_directory);
    }

    // By name, not from BasicProvider.Components: test data is read at discovery, before the application starts, and
    // reading the provider then makes its avares:// addresses before Avalonia has registered the scheme, so they lose
    // their case and HarnessMatchesTheAppTests can't find them. The guard below keeps the list whole.
    private static readonly string[] ControlNames =
        ["Picture", "Label", "Text", "Frame", "Command", "Check", "Option", "Combo", "List", "HScroll", "VScroll", "Timer",
            "Drive", "Dir", "File", "Shape", "Image"];

    public static IEnumerable<object[]> Controls() =>
        ControlNames.SelectMany(name => new[] { new object[] { name, false }, new object[] { name, true } });

    [AvaloniaFact]
    public void The_control_list_is_every_control_the_provider_registers() =>
        ControlNames.Should().Equal(BasicProvider.Components.Where(component => component is not FormComponentClass)
            .Select(component => component.Name));

    [AvaloniaTheory]
    [MemberData(nameof(Controls))]
    public void A_pack_reaches_no_pixel_of_a_control(string name, bool designer)
    {
        var component = (ComponentBaseClass)BasicProvider.Components.Single(c => c.Name == name);
        var instance = new ComponentInstance(component, name + "1");
        if (component is LabelComponentClass)
            instance.SetProperty(VBProperties.BorderStyleProperty, VBBorder.FixedSingle);
        var service = SentinelPack();
        var app = Application.Current!;
        var original = app.RequestedThemeVariant;
        Window? window = null;
        try
        {
            service.Apply("Sentinel");
            var control = designer && component is IDesignerComponentClass drawn
                ? drawn.InstantiateForDesigner(instance)
                : component.Instantiate(instance);
            control.Width = 90;
            control.Height = 45;
            var canvas = new Canvas { Width = 120, Height = 70, Background = Brushes.White };
            Canvas.SetLeft(control, 10);
            Canvas.SetTop(control, 10);
            canvas.Children.Add(control);
            window = new Window { Width = 120, Height = 70, Content = canvas, Background = Brushes.White };
            window.Show();
            using var frame = window.CaptureRenderedFrame();
            frame.Should().NotBeNull();
            Count(frame!, Sentinel).Should().Be(0, "{0} drawn {1} takes no colour from the IDE's theme pack", name,
                designer ? "in the designer" : "in a running program");
        }
        finally
        {
            window?.Close();
            service.Apply("Classic");
            app.RequestedThemeVariant = original;
        }
    }

    [AvaloniaTheory]
    [InlineData("Drive")]
    [InlineData("Dir")]
    [InlineData("File")]
    public void A_hidden_disabled_filesystem_list_box_draws_empty_in_its_saved_colours_font_and_appearance(string name)
    {
        // The non-default FileListBox in the VB6 SP6 designer oracle (#164).
        var component = (ComponentBaseClass)BasicProvider.Components.Single(c => c.VBTypeName == $"VB.{name}ListBox");
        var instance = new ComponentInstance(component, name + "1");
        AttachedProperties.GetBackColor(component.InstantiateForDesigner(instance)).Should().Be(VBColor.FromSystemColor(VbSystemColor.Window));
        AttachedProperties.GetForeColor(component.InstantiateForDesigner(instance)).Should().Be(VBColor.FromSystemColor(VbSystemColor.Windowtext));
        instance.SetProperty(VBProperties.EnabledProperty, false);
        instance.SetProperty(VBProperties.VisibleProperty, false);
        instance.SetProperty(VBProperties.BackColorProperty, VBColor.FromOle(0x00C0FFFF));
        instance.SetProperty(VBProperties.ForeColorProperty, VBColor.FromOle(0x000000FF));
        instance.SetProperty(VBProperties.FontProperty, new VBFont("Arial", 9.75, bold: true, italic: true));
        instance.SetProperty(VBProperties.AppearanceProperty, VBAppearance.Flat);
        var flat = component.InstantiateForDesigner(instance).Should().BeAssignableTo<ItemsControl>().Subject;
        flat.Should().BeAssignableTo(name == "Drive" ? typeof(VBComboBox) : typeof(VBListBox));
        flat.ItemCount.Should().Be(0);
        flat.IsEnabled.Should().BeTrue();
        flat.IsVisible.Should().BeTrue();
        flat.FontFamily.Name.Should().Be("Arial");
        flat.FontWeight.Should().Be(FontWeight.Bold);
        flat.FontStyle.Should().Be(FontStyle.Italic);
        ((ISolidColorBrush)flat.Foreground!).Color.Should().Be(Color.FromRgb(255, 0, 0));

        instance.SetProperty(VBProperties.AppearanceProperty, VBAppearance._3D);
        var sunken = component.InstantiateForDesigner(instance);
        var window = new Window
        {
            Background = Brushes.White,
            Width = 200,
            Height = 60,
            Content = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Children = { flat, sunken } }
        };
        flat.Width = sunken.Width = 81;
        flat.Height = sunken.Height = 32;
        try
        {
            window.Show();
            using var frame = window.CaptureRenderedFrame();
            frame.Should().NotBeNull();
            Count(frame!, Color.FromRgb(255, 255, 192)).Should().BeGreaterThan(0);
            if (name != "Drive")
                Count(frame!, Resolved(VbSystemColor.Windowframe)).Should().BeGreaterThan(0, "the flat list has a border, and a flat drive list is sunken");
            Count(frame!, Resolved(VbSystemColor.Btnshadow)).Should().BeGreaterThan(0, "the 3D list has a sunken border");
        }
        finally { window.Close(); }
    }

    // Windows 10's GetSysColor values, read back with Point in vb6.exe (oracle PR #5501).
    [AvaloniaTheory]
    [InlineData("Sentinel")]
    [InlineData("Dark")]
    public void A_form_and_a_swatch_resolve_windows_values_under_any_pack(string pack)
    {
        var service = SentinelPack();
        var app = Application.Current!;
        var original = app.RequestedThemeVariant;
        try
        {
            service.Apply(pack);
            Resolved(VbSystemColor.Btnface).Should().Be(Color.Parse("#F0F0F0"));
            Resolved(VbSystemColor.Window).Should().Be(Color.Parse("#FFFFFF"));
            Resolved(VbSystemColor.Btntext).Should().Be(Color.Parse("#000000"));
            Resolved(VbSystemColor.Highlight).Should().Be(Color.Parse("#0078D7"));
            service.Apply("Classic");
            Resolved(VbSystemColor.Window).Should().Be(Color.Parse("#FFFFFF"), "switching back changes nothing either");
        }
        finally
        {
            service.Apply("Classic");
            app.RequestedThemeVariant = original;
        }
    }

    [AvaloniaFact]
    public void A_pack_that_names_a_programs_key_is_ignored()
    {
        File.WriteAllText(Path.Combine(_directory, "Named.json"),
            """{"name":"Named","colors":{"VBSystemColor.Window":"#13579B","Window":"#13579B"}}""");
        var service = new ThemeService(_directory);
        var app = Application.Current!;
        var original = app.RequestedThemeVariant;
        try
        {
            service.Apply("Named");
            Resolved(VbSystemColor.Window).Should().Be(Color.Parse("#FFFFFF"));
        }
        finally
        {
            service.Apply("Classic");
            app.RequestedThemeVariant = original;
        }
    }

    [AvaloniaFact]
    public void Only_the_provider_holds_the_programs_keys()
    {
        ColorKeyMapping.Table.Values.Select(entry => entry.Key).OfType<string>()
            .Should().NotContain(key => key.StartsWith("VBSystemColor.", StringComparison.Ordinal), "a theme pack styles the IDE");
        foreach (var colour in Enum.GetValues<VbSystemColor>())
            HexIDE.Addins.RegistrationGrants.All.Where(grant => grant.CoversResourceKey(colour.GetKey())).Select(grant => grant.OwnerId)
                .Should().Equal([HexIDE.Addins.RegistrationGrants.BasicProvider], "{0} is the Basic provider's", colour);
    }

    private static Color Resolved(VbSystemColor colour) =>
        ((ISolidColorBrush)VBColorBrushes.ToBrush(VBColor.FromSystemColor(colour))).Color;

    private static int Count(Bitmap bitmap, Color colour)
    {
        var size = bitmap.PixelSize;
        var pixels = new byte[size.Width * size.Height * 4];
        var handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try
        {
            bitmap.CopyPixels(new PixelRect(size), handle.AddrOfPinnedObject(), pixels.Length, size.Width * 4);
        }
        finally { handle.Free(); }
        // In the bitmap's own order: a RenderTargetBitmap is RGBA on macOS and BGRA elsewhere.
        var rgba = bitmap.Format == Avalonia.Platform.PixelFormat.Rgba8888;
        var count = 0;
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var (r, g, b) = rgba ? (pixels[i], pixels[i + 1], pixels[i + 2]) : (pixels[i + 2], pixels[i + 1], pixels[i]);
            if (r == colour.R && g == colour.G && b == colour.B) count++;
        }
        return count;
    }
}
