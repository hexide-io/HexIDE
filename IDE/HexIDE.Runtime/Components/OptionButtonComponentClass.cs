using HexIDE.Runtime.BuiltinTypes;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using HexIDE.Runtime.BuiltinControls;
using static HexIDE.Runtime.Components.VBProperties;

namespace HexIDE.Runtime.Components;

public class OptionButtonComponentClass : ComponentBaseClass
{
    public OptionButtonComponentClass() : base([BackColorProperty,
        CaptionProperty,
        EnabledProperty,
        FontProperty,
        ForeColorProperty,
        MousePointerProperty,
        RightToLeftProperty,
        ToolTipTextProperty,
        OptionValueProperty,
        AppearanceProperty,
        CommandButtonProperties.MarkAlignmentProperty,
        CommandButtonProperties.ButtonStyleProperty,
        PictureProperty,
        ButtonPictureProperties.DownPictureProperty,
        ButtonPictureProperties.DisabledPictureProperty,
        ButtonPictureProperties.MaskColorProperty,
        ButtonPictureProperties.UseMaskColorProperty,
        TabStopProperty,
        TabIndexProperty], [ClickEvent, DblClickEvent, GotFocusEvent, LostFocusEvent, MouseDownEvent, MouseMoveEvent, MouseUpEvent, KeyDownEvent, KeyPressEvent, KeyUpEvent])
    {
    }

    public override string? DesignerDoubleClickEvent => "Click";

    public override string Name => "Option";
    public override string VBTypeName => "VB.OptionButton";

    protected override Control InstantiateInternal(ComponentInstance instance)
    {
        var option = new VBOptionButton()
        {
            Content = instance.GetPropertyOrDefault(CaptionProperty),
            Appearance = instance.GetPropertyOrDefault(AppearanceProperty),
            Alignment = instance.GetPropertyOrDefault(CommandButtonProperties.MarkAlignmentProperty),
            Style = instance.GetPropertyOrDefault(CommandButtonProperties.ButtonStyleProperty),
            Value = instance.GetPropertyOrDefault(OptionValueProperty),
            [AttachedProperties.BackColorProperty] = instance.GetPropertyOrDefault(BackColorProperty),
            [AttachedProperties.ForeColorProperty] = instance.GetPropertyOrDefault(ForeColorProperty),
            [AttachedProperties.FontProperty] = instance.GetPropertyOrDefault(FontProperty),
            Cursor = instance.GetPropertyOrDefault(MousePointerProperty).ToCursor(),
            FlowDirection = instance.GetPropertyOrDefault(RightToLeftProperty) ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
        };
        option.Pictures.Load(instance);
        return option;
    }

    public static ComponentBaseClass Instance { get; } = new OptionButtonComponentClass();
}