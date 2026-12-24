using System.Collections.Specialized;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace HexIDE.Runtime.BuiltinControls;

internal static class VBEnabled
{
    // A host has no parent until its container's template is applied, after Form_Load.
    private static readonly AttachedProperty<Control?> OwnerProperty =
        AvaloniaProperty.RegisterAttached<Control, Canvas, Control?>("EnabledContainerOwner");

    private static readonly AttachedProperty<Control?> DrawingOwnerProperty =
        AvaloniaProperty.RegisterAttached<Control, Control, Control?>("EnabledDrawingOwner", inherits: true);
    private static readonly ConditionalWeakTable<Control, DrawingStyle> DrawingStyles = new();

    static VBEnabled()
    {
        DrawingOwnerProperty.Changed.AddClassHandler<Control>((control, _) =>
        {
            if (control.GetValue(DrawingOwnerProperty) is not null)
                DrawingStyles.GetValue(control, c => new DrawingStyle(c)).QueueUpdate();
            else if (DrawingStyles.TryGetValue(control, out var style))
            {
                style.Detach();
                DrawingStyles.Remove(control);
            }
        });
        Control.IsEnabledProperty.Changed.AddClassHandler<Control>((control, _) =>
        {
            if (!DrawingStyles.TryGetValue(control, out var style))
                return;
            // An own Enabled assignment can leave IsEffectivelyEnabled and :disabled unchanged.
            style.QueueUpdate();
            foreach (var visual in control.GetVisualDescendants())
                if (visual is Control part && DrawingStyles.TryGetValue(part, out var partStyle))
                    partStyle.QueueUpdate();
        });
    }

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

    internal static void UseOwnStateForDrawing(Control control)
    {
        // #7788, VB6 SP6 (oracle PR #7812). The list and combo types include the filesystem lists.
        if (control is VBCommandButton or VBScrollBar or VBSlider or VBTextBox or VBComboBox or VBListBox or VBUpDown
            or VBFlatScrollBar)
            control.SetValue(DrawingOwnerProperty, control);
    }

    internal static bool IsEnabledForDrawing(Control control)
    {
        if (control.GetValue(DrawingOwnerProperty) is not { } owner)
            return control.IsEffectivelyEnabled;

        // Keep a part's own disabled state, along with any disabled part enclosing it.
        for (Control? part = control; part is not null && part != owner && part.GetValue(DrawingOwnerProperty) == owner;
             part = part.GetVisualParent<Control>())
            if (!part.IsEnabled)
                return false;
        return owner.IsEnabled;
    }

    private sealed class DrawingStyle
    {
        private readonly Control control;
        private bool pending;

        internal DrawingStyle(Control control)
        {
            this.control = control;
            control.Classes.CollectionChanged += OnClassesChanged;
        }

        private void OnClassesChanged(object? sender, NotifyCollectionChangedEventArgs e) => QueueUpdate();

        internal void Detach()
        {
            control.Classes.CollectionChanged -= OnClassesChanged;
            QueueUpdate();
        }

        internal void QueueUpdate()
        {
            if (pending || control.Classes.Contains(":disabled") == !IsEnabledForDrawing(control))
                return;
            // Avalonia sets :disabled after notifying IsEffectivelyEnabled, even when the value stays False.
            // Correct the style after that update. Input and focus still use IsEffectivelyEnabled.
            pending = true;
            Dispatcher.UIThread.Post(() =>
            {
                pending = false;
                ((IPseudoClasses)control.Classes).Set(":disabled", !IsEnabledForDrawing(control));
            });
        }
    }
}
