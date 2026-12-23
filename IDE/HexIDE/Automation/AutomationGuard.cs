using Avalonia;
using Avalonia.Controls;

namespace HexIDE.Automation;

/// <summary>
/// Marks a control that changes a security grant, such as Options' Start Automation box, so the automation tools refuse
/// to turn it on (#6996). The view model's property or command carries <see cref="HexIDE.IDE.SecurityGrantAttribute"/>
/// too; <c>SecurityInventoryTests</c> fails when a control bound to one lacks this mark. A marked control also keeps the core look
/// whatever look its window has (#7491), so none can be added without it.
/// </summary>
public static class AutomationGuard
{
    public static readonly AttachedProperty<bool> IsSecurityGrantProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("IsSecurityGrant", typeof(AutomationGuard));

    static AutomationGuard() => IsSecurityGrantProperty.Changed.AddClassHandler<Control>((control, change) =>
    {
        if (change.NewValue is true)
            HexIDE.Looks.CoreLook.SetPinned(control, true);
    });

    public static bool GetIsSecurityGrant(Control control) => control.GetValue(IsSecurityGrantProperty);

    public static void SetIsSecurityGrant(Control control, bool value) => control.SetValue(IsSecurityGrantProperty, value);

    /// <summary>Marks a control whose text may be a secret, such as an environment variable's value: a person sees it, and the
    /// automation tools say only that it is there (#1209).</summary>
    public static readonly AttachedProperty<bool> IsPrivateProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("IsPrivate", typeof(AutomationGuard));

    public static bool GetIsPrivate(Control control) => control.GetValue(IsPrivateProperty);

    public static void SetIsPrivate(Control control, bool value) => control.SetValue(IsPrivateProperty, value);

    /// <summary>Whether a tool may be told nothing of what a control holds: one marked private, or one whose data is a
    /// <see cref="Forms.ViewModels.PrivateText"/>, as the container a list makes for it is, which no view can mark.</summary>
    internal static bool Hides(Control control) => GetIsPrivate(control) || control.DataContext is Forms.ViewModels.PrivateText;
}
