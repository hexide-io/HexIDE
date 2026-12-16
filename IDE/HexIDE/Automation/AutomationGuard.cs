using Avalonia;
using Avalonia.Controls;

namespace HexIDE.Automation;

/// <summary>
/// Marks a control that changes a security grant, such as Options' Start Automation box, so the automation tools refuse
/// to turn it on (#6996). The view model's property or command carries <see cref="HexIDE.IDE.SecurityGrantAttribute"/>
/// too; <c>SecurityGrantTests</c> fails when a control bound to one lacks this mark.
/// </summary>
public static class AutomationGuard
{
    public static readonly AttachedProperty<bool> IsSecurityGrantProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("IsSecurityGrant", typeof(AutomationGuard));

    public static bool GetIsSecurityGrant(Control control) => control.GetValue(IsSecurityGrantProperty);

    public static void SetIsSecurityGrant(Control control, bool value) => control.SetValue(IsSecurityGrantProperty, value);
}
