using Avalonia.Controls;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.BuiltinTypes;
using static HexIDE.Runtime.Components.VBProperties;

namespace HexIDE.Runtime.Components;

public class TextBoxComponentClass : ComponentBaseClass
{
    public TextBoxComponentClass() : base([TextProperty, EnabledProperty, MultiLineProperty, AppearanceProperty,
        BackColorProperty, ForeColorProperty, FontProperty,
        TabStopProperty,
        MousePointerProperty,
        TabIndexProperty,
        ToolTipTextProperty], [KeyDownEvent, KeyPressEvent, KeyUpEvent, ChangeEvent, ClickEvent, DblClickEvent, GotFocusEvent, LostFocusEvent, MouseDownEvent, MouseMoveEvent, MouseUpEvent])
    {
    }

    static TextBoxComponentClass()
    {
        // A text box is drawn in the window colours, not the button face the other controls default to (#795).
        BackColorProperty.OverrideDefault<TextBoxComponentClass>(VBColor.FromSystemColor(VbSystemColor.Window));
        ForeColorProperty.OverrideDefault<TextBoxComponentClass>(VBColor.FromSystemColor(VbSystemColor.Windowtext));
    }

    public override string? DesignerDoubleClickEvent => "Change";

    public override string Name => "Text";
    public override string VBTypeName => "VB.TextBox";

    protected override Control InstantiateInternal(ComponentInstance instance)
    {
        var box = new VBTextBox()
        {
            Text = instance.GetPropertyOrDefault(TextProperty),
            SavedText = instance.GetPropertyOrDefault(TextProperty) ?? "",
            MaxLength = VBLoader.RawNumber(instance, "MaxLength") ?? 0,
            IsReadOnly = VBLoader.RawDouble(instance, "Locked") is { } locked && locked != 0,
            VbPasswordChar = TextBoxMembers.PasswordCharOf(VBLoader.RawText(instance, "PasswordChar") ?? ""),
            VbBorderStyle = VBLoader.RawNumber(instance, "BorderStyle") ?? 1,
            VbAlignment = VBLoader.RawNumber(instance, "Alignment") ?? 0,
            IsInactiveSelectionHighlightEnabled = VBLoader.RawDouble(instance, "HideSelection") is 0.0,
            Appearance = instance.GetPropertyOrDefault(AppearanceProperty),
            // Loaded, so a form's colours are drawn and a program reads them back (#795). They were not modelled.
            [AttachedProperties.BackColorProperty] = instance.GetPropertyOrDefault(BackColorProperty),
            [AttachedProperties.ForeColorProperty] = instance.GetPropertyOrDefault(ForeColorProperty),
            // Its own font, as every sibling control has had, so it draws in it and a program reads it (#915). It was not
            // modelled, so the box drew in the IDE's font at design time and the form's at run time.
            [AttachedProperties.FontProperty] = instance.GetPropertyOrDefault(FontProperty),
        };
        // ScrollBars is kept as the file's own line rather than modelled, as a form's WindowState is: it is read here and
        // nowhere else, since it can't change once the box exists (#1340).
        box.ApplyLayout(IsMultiLine(instance), VBLoader.RawNumber(instance, "ScrollBars") ?? 0);
        return box;
    }

    /// <summary>
    /// Whether the box is multi-line: the modelled property once it is set, by the reader or the designer (#6775), and
    /// otherwise the file's own line, read as main always read it: any number but 0 is True. The reader models only a
    /// line both readings agree on, so a spelling VB6 doesn't write, such as <c>0.5</c>, <c>1&amp;</c> or <c>True</c>,
    /// keeps its line and this reading. MultiLine is -1 for True, which RawNumber, reading digits only, would miss.
    /// </summary>
    internal static bool IsMultiLine(ComponentInstance instance) =>
        instance.TryGetProperty(MultiLineProperty, out var multiLine)
            ? multiLine
            : VBLoader.RawDouble(instance, "MultiLine") is { } number && number != 0;

    public static readonly EventClass ChangeEvent = new EventClass("Change");

    public static ComponentBaseClass Instance { get; } = new TextBoxComponentClass();
}
