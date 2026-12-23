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

    /// <summary>
    /// A control's Enabled as a program reads it: False in a disabled container, or on a disabled form. A menu and a Timer have
    /// no window for one to disable, so theirs is their own (measured, #2245 and a-controls-enabled-inside-a-disabled-container.md).
    /// </summary>
    public static bool Get(Control control)
    {
        if (control is VBMenu or VBMenuSeparator or VBTimer)
            return control.IsEnabled;
        for (Control? current = control; current is not null; current = ContainerOrParent(current))
        {
            if (!current.IsEnabled)
                return false;
        }
        return true;
    }
}
