using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.BuiltinTypes;
using static HexIDE.Runtime.Components.VBProperties;

namespace HexIDE.Runtime.Components;

public class CheckBoxComponentClass : ComponentBaseClass
{
    public CheckBoxComponentClass() : base([BackColorProperty,
        CaptionProperty,
        EnabledProperty,
        FontProperty,
        ForeColorProperty,
        MousePointerProperty,
        RightToLeftProperty,
        ToolTipTextProperty,
        CheckValueProperty,
        AppearanceProperty,
        CommandButtonProperties.MarkAlignmentProperty,
        CommandButtonProperties.ButtonStyleProperty,
        PictureProperty,
        ButtonPictureProperties.DownPictureProperty,
        ButtonPictureProperties.DisabledPictureProperty,
        ButtonPictureProperties.MaskColorProperty,
        ButtonPictureProperties.UseMaskColorProperty,
        TabStopProperty,
        TabIndexProperty], [ClickEvent, GotFocusEvent, LostFocusEvent, MouseDownEvent, MouseMoveEvent, MouseUpEvent, KeyDownEvent, KeyPressEvent, KeyUpEvent])
    {
    }

    public override string? DesignerDoubleClickEvent => "Click";

    public override string Name => "Check";
    public override string VBTypeName => "VB.CheckBox";

    protected override Control InstantiateInternal(ComponentInstance instance)
    {
        var checkBox = new VBCheckBox()
        {
            Content = instance.GetPropertyOrDefault(CaptionProperty),
            Appearance = instance.GetPropertyOrDefault(AppearanceProperty),
            Alignment = instance.GetPropertyOrDefault(CommandButtonProperties.MarkAlignmentProperty),
            Style = instance.GetPropertyOrDefault(CommandButtonProperties.ButtonStyleProperty),
            Value = instance.GetPropertyOrDefault(CheckValueProperty),
            [AttachedProperties.BackColorProperty] = instance.GetPropertyOrDefault(BackColorProperty),
            [AttachedProperties.ForeColorProperty] = instance.GetPropertyOrDefault(ForeColorProperty),
            [AttachedProperties.FontProperty] = instance.GetPropertyOrDefault(FontProperty),
            Cursor = instance.GetPropertyOrDefault(MousePointerProperty).ToCursor(),
            FlowDirection = instance.GetPropertyOrDefault(RightToLeftProperty) ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
        };
        checkBox.Pictures.Load(instance);
        return checkBox;
    }

    static CheckBoxComponentClass()
    {
        BackColorProperty.OverrideDefault<CheckBoxComponentClass>(VBColor.FromSystemColor(VbSystemColor.Btnface));
    }

    public static ComponentBaseClass Instance { get; } = new CheckBoxComponentClass();
}