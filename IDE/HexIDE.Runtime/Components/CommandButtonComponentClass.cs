using Avalonia.Controls;
using Avalonia.Input;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.BuiltinTypes;
using static HexIDE.Runtime.Components.VBProperties;
using static HexIDE.Runtime.Components.CommandButtonProperties;
using static HexIDE.Runtime.Components.ButtonPictureProperties;

namespace HexIDE.Runtime.Components;

public class CommandButtonComponentClass : ComponentBaseClass
{
    public CommandButtonComponentClass() : base([CaptionProperty,
        BackColorProperty,
        ForeColorProperty,
        AppearanceProperty,
        FontProperty,
        MousePointerProperty,
        // An unmodelled property that cites the companion file makes the whole FORM refuse to save, so these are also what lets
        // VB6's own Mover ListBox.frm and Button ListBox.frm round-trip at all.
        PictureProperty,
        DownPictureProperty,
        DisabledPictureProperty,
        MaskColorProperty,
        UseMaskColorProperty,
        ButtonStyleProperty,
        EnabledProperty,
        TabStopProperty,
        DefaultProperty,
        CancelProperty,
        TabIndexProperty,
        ToolTipTextProperty], [ClickEvent, GotFocusEvent, LostFocusEvent, MouseDownEvent, MouseMoveEvent, MouseUpEvent, KeyDownEvent, KeyPressEvent, KeyUpEvent])
    {
    }

    public override string? DesignerDoubleClickEvent => "Click";

    public override string Name => "Command";
    public override string VBTypeName => "VB.CommandButton";

    protected override Control InstantiateInternal(ComponentInstance instance)
    {
        var button = new VBCommandButton()
        {
            Style = instance.GetPropertyOrDefault(ButtonStyleProperty),
            Default = instance.GetPropertyOrDefault(DefaultProperty),
            Cancel = instance.GetPropertyOrDefault(CancelProperty),
            Content = instance.GetPropertyOrDefault(CaptionProperty),
            [AttachedProperties.BackColorProperty] = instance.GetPropertyOrDefault(BackColorProperty),
            [AttachedProperties.ForeColorProperty] = instance.GetPropertyOrDefault(ForeColorProperty),
            [AttachedProperties.FontProperty] = instance.GetPropertyOrDefault(FontProperty),
            Cursor = instance.GetPropertyOrDefault(MousePointerProperty).ToCursor(),
        };
        button.Pictures.Load(instance);
        return button;
    }

    public static CommandButtonComponentClass Instance { get; } = new();
}