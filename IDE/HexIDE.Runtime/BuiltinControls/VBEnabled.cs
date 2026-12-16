using Avalonia;
using Avalonia.Controls;

namespace HexIDE.Runtime.BuiltinControls;

internal static class VBEnabled
{
    // A host has no parent until its container's template is applied, after Form_Load.
    private static readonly AttachedProperty<Control?> OwnerProperty =
        AvaloniaProperty.RegisterAttached<Control, Canvas, Control?>("EnabledContainerOwner");

    public static void SetOwner(Canvas host, Control owner) => host.SetValue(OwnerProperty, owner);

    internal static Control? ContainerOrParent(Control control) =>
        control.GetValue(OwnerProperty) ?? control.Parent as Control;

    public static bool Get(Control control)
    {
        for (Control? current = control; current is not null; current = ContainerOrParent(current))
        {
            if (!current.IsEnabled)
                return false;
        }
        return true;
    }
}
