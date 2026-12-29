using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.BuiltinControls;

public class AttachedProperties
{
    private static readonly AttachedProperty<Dictionary<string, string>?> UnreadableCompanionPropertiesProperty =
        AvaloniaProperty.RegisterAttached<VBProps, Control, Dictionary<string, string>?>("UnreadableCompanionProperties");

    internal static IReadOnlyDictionary<string, string>? GetUnreadableCompanionProperties(Control control) =>
        control.GetValue(UnreadableCompanionPropertiesProperty);

    internal static void SetUnreadableCompanionProperties(Control control, Dictionary<string, string> properties)
    {
        control.SetValue(UnreadableCompanionPropertiesProperty, properties);
        if (properties.ContainsKey(VBProperties.ToolTipTextProperty.Name))
        {
            // A non-null tip makes Avalonia raise ToolTipOpening. An empty string also has no declared text for automation.
            ToolTip.SetTip(control, string.Empty);
            ToolTip.AddToolTipOpeningHandler(control, RefuseUnreadableTip);
        }
    }

    internal static void ClearUnreadableCompanionProperty(Control control, string property) =>
        control.GetValue(UnreadableCompanionPropertiesProperty)?.Remove(property);

    internal static void RefuseUnreadableCompanionProperty(Control control, string property)
    {
        if (GetUnreadableCompanionProperties(control)?.GetValueOrDefault(property) is { } cause)
            throw new NotImplementedException(FormDeserializer.UnreadableCompanionMessage(VBProps.GetName(control), property, cause));
    }

    private static void RefuseUnreadableTip(object? sender, CancelRoutedEventArgs e)
    {
        var control = (Control)sender!;
        var property = VBProperties.ToolTipTextProperty.Name;
        if (ToolTip.GetTip(control) is not "" || GetUnreadableCompanionProperties(control)?.GetValueOrDefault(property) is not { } cause)
            return;

        e.Cancel = true;
        var context = (control as IModuleExecutionRoot ?? control.FindLogicalAncestorOfType<IModuleExecutionRoot>()) switch
        {
            IFormView form => form.Context,
            VBUserControl userControl => userControl.Context,
            _ => null,
        };
        if (context is not null)
        {
            var error = new NotImplementedException(FormDeserializer.UnreadableCompanionMessage(VBProps.GetName(control), property, cause));
            context.Events.Raise("ToolTipText input", () => context.DispatchInput(() => Task.FromException(error)));
        }
    }

    public static readonly AttachedProperty<bool> KeyPreviewProperty = AvaloniaProperty.RegisterAttached<VBProps, Control, bool>("KeyPreview");
    public static bool GetKeyPreview(AvaloniaObject element) => element.GetValue(KeyPreviewProperty);
    public static void SetKeyPreview(AvaloniaObject element, bool value) => element.SetValue(KeyPreviewProperty, value);

    // Whether taking the focus validates the control a person leaves, and then makes this one the next to be asked (#7947).
    public static readonly AttachedProperty<bool> CausesValidationProperty = AvaloniaProperty.RegisterAttached<VBProps, Control, bool>("CausesValidation", true);
    public static bool GetCausesValidation(AvaloniaObject element) => element.GetValue(CausesValidationProperty);
    public static void SetCausesValidation(AvaloniaObject element, bool value) => element.SetValue(CausesValidationProperty, value);

    // The numbers of a control's help topics, and whether the mouse drags it. They're kept for the program that reads them (#9011).
    private static readonly AttachedProperty<int> HelpContextIDProperty = AvaloniaProperty.RegisterAttached<VBProps, Control, int>("HelpContextID");
    internal static int GetHelpContextID(AvaloniaObject element) => element.GetValue(HelpContextIDProperty);
    internal static void SetHelpContextID(AvaloniaObject element, int value) => element.SetValue(HelpContextIDProperty, value);
    private static readonly AttachedProperty<int> WhatsThisHelpIDProperty = AvaloniaProperty.RegisterAttached<VBProps, Control, int>("WhatsThisHelpID");
    internal static int GetWhatsThisHelpID(AvaloniaObject element) => element.GetValue(WhatsThisHelpIDProperty);
    internal static void SetWhatsThisHelpID(AvaloniaObject element, int value) => element.SetValue(WhatsThisHelpIDProperty, value);
    private static readonly AttachedProperty<int> DragModeProperty = AvaloniaProperty.RegisterAttached<VBProps, Control, int>("DragMode");
    internal static int GetDragMode(AvaloniaObject element) => element.GetValue(DragModeProperty);
    internal static void SetDragMode(AvaloniaObject element, int value) => element.SetValue(DragModeProperty, value);

    // Cursor loses the VB value: Default, Arrow, Icon and Custom can all draw the same pointer (#769).
    public static readonly AttachedProperty<VBCursorType> MousePointerProperty = AvaloniaProperty.RegisterAttached<VBProps, Control, VBCursorType>("MousePointer", VBCursorType.Default);
    public static VBCursorType GetMousePointer(AvaloniaObject element) => element.GetValue(MousePointerProperty);
    public static void SetMousePointer(AvaloniaObject element, VBCursorType value) => element.SetValue(MousePointerProperty, value);

    public static readonly AttachedProperty<VBColor?> BackColorProperty = AvaloniaProperty.RegisterAttached<VBProps, TemplatedControl, VBColor?>("BackColor", null);
    public static VBColor? GetBackColor(AvaloniaObject element) => element.GetValue(BackColorProperty);
    public static void SetBackColor(AvaloniaObject element, VBColor? value) => element.SetValue(BackColorProperty, value);

    public static readonly AttachedProperty<VBColor?> ForeColorProperty = AvaloniaProperty.RegisterAttached<VBProps, TemplatedControl, VBColor?>("ForeColor", null);
    public static VBColor? GetForeColor(AvaloniaObject element) => element.GetValue(ForeColorProperty);
    public static void SetForeColor(AvaloniaObject element, VBColor? value) => element.SetValue(ForeColorProperty, value);

    public static readonly AttachedProperty<VBFont?> FontProperty = AvaloniaProperty.RegisterAttached<VBProps, TemplatedControl, VBFont?>("Font", null);
    public static VBFont? GetFont(AvaloniaObject element) => element.GetValue(FontProperty);
    public static void SetFont(AvaloniaObject element, VBFont? value)
    {
        var changed = GetFont(element) != value;
        if (element is Control control && value is { } font
            && AvaloniaInterop.ControlFont.DescriptorChanged(control, font))
            return;
        element.SetValue(FontProperty, value);
        if (element is Control owner)
        {
            if (changed && owner is VBLabel label)
                LabelAutoSize.Resize(label);
            AvaloniaInterop.FormAmbients.Changed(owner, "Font");
        }
    }

    internal static void UpdateBackColor(TemplatedControl control)
    {
        // Standard keeps BackColor for reads, but only Graphical paints it (measured, #913 / #752).
        var color = control is VBCommandButton { Style: VBButtonStyle.Standard }
            ? VBColor.FromSystemColor(VbSystemColor.Btnface)
            : GetBackColor(control);
        control.Background = color is { } value ? value.ToBrush() : Brushes.Transparent;
    }

    static AttachedProperties()
    {
        FontDecorationDrawing.AttachToTextPresenters();
        BackColorProperty.Changed.AddClassHandler<TemplatedControl>((control, _) => UpdateBackColor(control));
        ForeColorProperty.Changed.AddClassHandler<TemplatedControl>((control, e) =>
        {
            if (e.NewValue is VBColor color)
                control.Foreground = color.ToBrush();
            else
                control.Foreground = Brushes.Transparent;
        });
        FontProperty.Changed.AddClassHandler<TemplatedControl>((control, e) =>
        {
            if (control is VBLabel or VBCommandButton or VBCheckBox or VBOptionButton or VBFrame or VBTextBox or VBListBox)
                Inline.SetTextDecorations(control, FontDecorationDrawing.For(e.GetNewValue<VBFont?>()));
            else if (control is VBComboBox combo)
                combo.UpdateEditDecorations();

            if (e.NewValue is VBFont font)
            {
                control.FontFamily = font.ToFontFamily();
                control.FontWeight = font.ToFontWeight();
                control.FontSize = font.ToFontSize();
                control.FontStyle = font.ToFontStyle();
                // It's inherited, so only a control that holds no others gets it. A Frame gives it to its caption alone.
                if (control is VBLabel or VBCommandButton or VBCheckBox or VBOptionButton or VBTextBox or VBListBox or VBComboBox)
                    control.LetterSpacing = LetterFit.ForMadeBold(control);
                // Only on the controls that draw a caption in their own font. It is inherited, so set on a form it would
                // reach the form's menus, which VB6 draws in the menu font whatever the form's is.
                if (control is VBLabel or VBCommandButton or VBCheckBox or VBOptionButton)
                    SymbolFontText.Apply(control, font);
                if (control is VBLabel label)
                    label.UpdateStyle();
            }
        });
    }
}
