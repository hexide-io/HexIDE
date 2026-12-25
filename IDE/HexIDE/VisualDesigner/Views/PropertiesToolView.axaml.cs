using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Controls;
using HexIDE.Events;

namespace HexIDE.VisualDesigner.Views;

public partial class PropertiesToolView : UserControl
{
    private IDisposable? sub;
    private IDisposable? flushSub;

    public PropertiesToolView()
    {
        InitializeComponent();
    }

    private void PropertyGotFocus(object? sender, FocusChangedEventArgs e)
    {
        if (e.Source is Control c)
        {
            if (c.FindAncestorOfType<ListBoxItem>() is { } listBoxItem &&
                c.FindAncestorOfType<ListBox>() is { } listBox)
            {
                var dataContext = listBoxItem.DataContext;
                listBox.SelectedItem = dataContext;
            }
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Unsubscribe();
        if (DataContext is PropertiesToolViewModel vm)
        {
            sub = vm.EventBus.Subscribe<TextInputForPropertyEvent>(OnTextInputForProperty);
            flushSub = vm.EventBus.Subscribe<ApplyAllUnsavedChangesEvent>(OnApplyAllUnsavedChanges);
        }
    }

    private void Unsubscribe()
    {
        sub?.Dispose();
        sub = null;
        flushSub?.Dispose();
        flushSub = null;
    }

    /// <summary>
    /// Counts what is being typed into a row as part of the form when a save, a close, a run or a Make asks (#8501).
    /// </summary>
    /// <remarks>
    /// A row hands its text over when it loses the focus, and none of Ctrl+S, the toolbar or closing the window takes the
    /// focus away. So a save left the typed value out, and a close didn't ask about it. The change it makes passes itself on
    /// to the form, so it doesn't matter whether an open designer has answered this event already.
    /// </remarks>
    private void OnApplyAllUnsavedChanges(ApplyAllUnsavedChangesEvent e)
    {
        // Crash recovery asks this every few seconds, while the value may still be half typed.
        if (e.OnlyWhereAhead)
            return;
        // An automation caller's save can ask from another thread, as for the code window (#334).
        if (Dispatcher.UIThread.CheckAccess())
            HandOverTyped();
        else
            Dispatcher.UIThread.Invoke(HandOverTyped);
    }

    private void HandOverTyped()
    {
        if (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is TextBox typing && this.IsLogicalAncestorOf(typing))
            PropertyBox.HandOverTyped(typing);
    }

    private void OnTextInputForProperty(TextInputForPropertyEvent e)
    {
        var listBox = AlphabeticPropertiesTab.IsSelected ? AlphabeticProperties : CategorizedProperties;

        var container = listBox.ContainerFromIndex(listBox.SelectedIndex);
        if (container == null)
            return;

        Control? control = null;

        if (container.FindDescendantOfType<ComboBox>() is { } comboBox)
        {
            control = comboBox;
        }
        else if (container.FindDescendantOfType<TextBox>() is { } textBox)
        {
            control = textBox;
            textBox.SelectAll();
        }

        if (control != null)
        {
            control.Focus();
            control.RaiseEvent(new TextInputEventArgs()
            {
                RoutedEvent = TextBox.TextInputEvent,
                Source = this,
                Text = e.Text
            });
        }

    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Unsubscribe();
    }
}