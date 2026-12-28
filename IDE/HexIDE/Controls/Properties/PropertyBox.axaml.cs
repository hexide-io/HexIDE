using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.VisualDesigner;

namespace HexIDE.Controls;

public class PropertyBox : TemplatedControl
{
    private static readonly FuncValueConverter<object?, string?> PictureValueConverter =
        new(PropertiesToolViewModel.FormatPictureValue);

    private Panel? panel;
    public static readonly StyledProperty<IDataTemplate?> GenericTemplateProperty = AvaloniaProperty.Register<PropertyBox, IDataTemplate?>(nameof(GenericTemplate));
    public static readonly StyledProperty<IDataTemplate?> ColorTemplateProperty = AvaloniaProperty.Register<PropertyBox, IDataTemplate?>(nameof(ColorTemplate));
    public static readonly StyledProperty<IDataTemplate?> EnumTemplateProperty = AvaloniaProperty.Register<PropertyBox, IDataTemplate?>(nameof(EnumTemplate));
    public static readonly StyledProperty<IDataTemplate?> FontTemplateProperty = AvaloniaProperty.Register<PropertyBox, IDataTemplate?>(nameof(FontTemplate));
    public static readonly StyledProperty<IDataTemplate?> StringListTemplateProperty = AvaloniaProperty.Register<PropertyBox, IDataTemplate?>(nameof(StringListTemplate));

    public static readonly StyledProperty<PropertyClass?> PropertyClassProperty = AvaloniaProperty.Register<PropertyBox, PropertyClass?>("Property");
    public static readonly StyledProperty<object?> ObjectProperty = AvaloniaProperty.Register<PropertyBox, object?>("Object", defaultBindingMode: BindingMode.TwoWay);

    public object? Object
    {
        get => GetValue(ObjectProperty);
        set => SetValue(ObjectProperty, value);
    }

    public PropertyClass? PropertyClass
    {
        get => GetValue(PropertyClassProperty);
        set => SetValue(PropertyClassProperty, value);
    }

    public IDataTemplate? GenericTemplate
    {
        get => GetValue(GenericTemplateProperty);
        set => SetValue(GenericTemplateProperty, value);
    }

    public IDataTemplate? ColorTemplate
    {
        get => GetValue(ColorTemplateProperty);
        set => SetValue(ColorTemplateProperty, value);
    }

    public IDataTemplate? EnumTemplate
    {
        get => GetValue(EnumTemplateProperty);
        set => SetValue(EnumTemplateProperty, value);
    }

    public IDataTemplate? FontTemplate
    {
        get => GetValue(FontTemplateProperty);
        set => SetValue(FontTemplateProperty, value);
    }

    public IDataTemplate? StringListTemplate
    {
        get => GetValue(StringListTemplateProperty);
        set => SetValue(StringListTemplateProperty, value);
    }

    static PropertyBox()
    {
        PropertyClassProperty.Changed.AddClassHandler<PropertyBox>((box, e) =>
        {
            box.UpdatePropertyVisibility();
        });
        KeyDownEvent.AddClassHandler<PropertyBox>(OnKeyDownTunnel, RoutingStrategies.Tunnel);
    }

    /// <summary>
    /// Enter commits the text typed into a property row, as it does in VB6's Properties window.
    /// </summary>
    /// <remarks>
    /// The row's text box commits on focus loss, and nothing handled Enter, so a person pressing it saw the text
    /// stay and nothing change until they clicked elsewhere; <c>press_key</c> Enter on the row did nothing at
    /// all (#625). Tunnelled so the text box cannot take the key first. The text is selected afterwards, so the
    /// next keystroke replaces the committed value rather than appending to it.
    /// </remarks>
    private static void OnKeyDownTunnel(PropertyBox box, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Delete) || e.KeyModifiers != KeyModifiers.None) return;
        if ((e.Source as Visual)?.FindAncestorOfType<TextBox>(includeSelf: true) is not { } textBox) return;

        if (e.Key == Key.Delete)
        {
            if (textBox.IsFocused && box.DataContext is PropertyViewModel { CanLoadPicture: true } row)
            {
                row.ClearPicture();
                e.Handled = true;
            }
            return;
        }

        HandOver(textBox);
        textBox.SelectAll();
        e.Handled = true;
    }

    private static void HandOver(TextBox textBox) =>
        BindingOperations.GetBindingExpressionBase(textBox, TextBox.TextProperty)?.UpdateSource();

    /// <summary>
    /// Hands over what has been typed into a row and not yet entered, as Enter does, but leaves the caret and the selection
    /// alone. A row whose text still says what its property holds hands over nothing.
    /// </summary>
    /// <remarks>
    /// A refused value is what the row holds until its old one is put back, which is posted. So a second call before then
    /// hands over nothing either, and the refusal is shown once.
    /// </remarks>
    internal static void HandOverTyped(TextBox textBox)
    {
        if (MayHoldTyped(textBox))
            HandOver(textBox);
    }

    /// <summary>
    /// Whether <paramref name="textBox"/> is a row's and holds text its property doesn't. A colour's box and a list's write
    /// their value in a way of their own, so theirs is compared with that. One that only has the keyboard holds nothing (#8579).
    /// </summary>
    internal static bool MayHoldTyped(TextBox textBox)
    {
        if (textBox.IsReadOnly || textBox.FindLogicalAncestorOfType<PropertyBox>() is not { } box)
            return false;
        var text = textBox.Text ?? "";
        if (textBox.FindLogicalAncestorOfType<PropertyColorBox>() is { } colour)
            return !VBColor.TryParse(text, out var typed) || typed != colour.Color;
        return text != ((textBox.FindLogicalAncestorOfType<PropertyStringListBox>() is { } list ? list.ElementsAsText
            : Convert.ToString(box.Object, CultureInfo.CurrentCulture)) ?? "");
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        panel = e.NameScope.Get<Panel>("PART_Panel");
        UpdatePropertyVisibility();
    }

    private void UpdatePropertyVisibility()
    {
        if (panel == null)
            return;

        panel.Children.Clear();

        if (PropertyClass == null)
            return;

        if (PropertyClass.PropertyType == typeof(VBColor))
        {
            panel.Children.Add(ColorTemplate?.Build(null)!);
        }
        else if (PropertyClass.PropertyType == typeof(VBFont))
        {
            panel.Children.Add(FontTemplate?.Build(null)!);
        }
        else if (PropertyClass.PropertyType.IsEnum || PropertyClass.PropertyType == typeof(bool))
        {
            panel.Children.Add(EnumTemplate?.Build(null)!);
        }
        else if (PropertyClass.PropertyType == typeof(List<string>))
        {
            panel.Children.Add(StringListTemplate?.Build(null)!);
        }
        else
        {
            var editor = GenericTemplate?.Build(null)!;
            if (editor is TextBox textBox && PropertiesToolViewModel.IsPicture(PropertyClass))
            {
                // The VB6 value label is display-only. The property still holds the original picture record.
                textBox.IsReadOnly = true;
                textBox.Bind(TextBox.TextProperty, new Binding(nameof(Object))
                {
                    Source = this,
                    Mode = BindingMode.OneWay,
                    Converter = PictureValueConverter,
                });
            }
            panel.Children.Add(editor);
        }
    }
}