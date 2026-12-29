using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.BuiltinTypes;
using static HexIDE.Runtime.Components.VBProperties;

namespace HexIDE.Runtime.Components;

public class LabelComponentClass : ComponentBaseClass
{
    public LabelComponentClass() : base([CaptionProperty,
        EnabledProperty, FontProperty, BackColorProperty,
        BackStyleProperty, AlignmentProperty, AppearanceProperty,
        AutoSizeProperty, BorderStyleProperty, ForeColorProperty,
        MousePointerProperty, RightToLeftProperty, ToolTipTextProperty,
        UseMnemonicProperty, WhatsThisHelpIdProperty,  WordWrapProperty,
        // A Label has a place in the tab order, though it takes no focus: VB6 writes TabIndex on every Label (#925).
        TabIndexProperty], [ClickEvent, DblClickEvent, MouseDownEvent, MouseMoveEvent, MouseUpEvent, TextBoxComponentClass.ChangeEvent])
    {
    }

    public override string? DesignerDoubleClickEvent => "Click";

    public override string Name => "Label";
    public override string VBTypeName => "VB.Label";
    public override bool IsWindowless => true;

    protected override Control InstantiateInternal(ComponentInstance instance)
    {
        var vbFont = instance.GetPropertyOrDefault(FontProperty);
        var control = new VBLabel()
        {
            Text = instance.GetPropertyOrDefault(CaptionProperty),
            // Through the attached property, as the other controls with a font, whose handler applies it, so a symbol
            // font draws its glyphs (#1133) and a read finds the font rather than nothing (#934).
            [AttachedProperties.FontProperty] = vbFont,
            // Through the attached property, as every other control's ForeColor: a run-time assignment writes it and
            // its handler repaints, and a read finds the form's colour rather than nothing (#795).
            [AttachedProperties.ForeColorProperty] = instance.GetPropertyOrDefault(ForeColorProperty),
            BackColor = instance.GetPropertyOrDefault(BackColorProperty),
            BackStyle = instance.GetPropertyOrDefault(BackStyleProperty),
            BorderStyle = instance.GetPropertyOrDefault(BorderStyleProperty),
            Appearance = instance.GetPropertyOrDefault(AppearanceProperty),
            Alignment = instance.GetPropertyOrDefault(AlignmentProperty),
            Cursor = instance.GetPropertyOrDefault(MousePointerProperty).ToCursor(),
            FlowDirection = instance.GetPropertyOrDefault(RightToLeftProperty) ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
            WordWrap = instance.GetPropertyOrDefault(WordWrapProperty),
            RecognizesAccessKey = instance.GetPropertyOrDefault(UseMnemonicProperty),
        };
        LabelAutoSize.Load(control, instance.GetPropertyOrDefault(AutoSizeProperty));
        return control;
    }

    // #922: the measured designer triggers are in docs/vb6-fidelity-oracle/autosize-on-a-label-and-a-picturebox.md.
    public override IReadOnlyList<PropertyChange> ApplyDesignerConsequences(ComponentInstance instance, PropertyClass property)
    {
        if ((property != CaptionProperty && property != AutoSizeProperty) || !instance.GetPropertyOrDefault(AutoSizeProperty))
            return [];

        var old = new Rect(instance.GetPropertyOrDefault(LeftProperty), instance.GetPropertyOrDefault(TopProperty),
            instance.GetPropertyOrDefault(WidthProperty), instance.GetPropertyOrDefault(HeightProperty));
        var label = (VBLabel)InstantiateInternal(instance);
        label.Width = old.Width;
        var next = LabelAutoSize.Place(old, LabelCaptionMetrics.Measure(label), label.Alignment, label.WordWrap);

        List<PropertyChange> changes = [];
        Apply(LeftProperty, old.X, next.X);
        Apply(WidthProperty, old.Width, next.Width);
        Apply(HeightProperty, old.Height, next.Height);
        return changes;

        void Apply(PropertyClass<double> dimension, double before, double after)
        {
            if (before == after) return;
            instance.SetProperty(dimension, after);
            changes.Add(new PropertyChange(dimension, before, after));
        }
    }

    static LabelComponentClass()
    {
        BackStyleProperty.OverrideDefault<LabelComponentClass>(BackStyles.Opaque);
    }

    public static ComponentBaseClass Instance { get; } = new LabelComponentClass();
}
