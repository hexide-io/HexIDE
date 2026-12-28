using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace HexIDE.Forms.Views;

/// <summary>
/// A list that a key opens wherever the mouse happens to lie. A menu chooses the entry the mouse is over, also when it was the menu
/// that came to the mouse, and Enter would take that one. Here the mouse chooses only by moving (#8970). A menu also takes Enter
/// whatever is held with it, so an Alt+Enter that opened the list would choose from it when pressed again or held down. Here Enter
/// chooses only by itself, and once it has been let go. Made anew for each opening.
/// </summary>
/// <param name="enterIsDown">Whether Enter was pressed last and is still down, so that it goes on repeating.</param>
internal sealed class KeyboardMenuFlyout(bool enterIsDown) : MenuFlyout
{
    private bool _enterIsDown = enterIsDown;
    private Point? _mouse;

    protected override Control CreatePresenter()
    {
        var presenter = base.CreatePresenter();
        presenter.AddHandler(MenuItem.PointerEnteredItemEvent, OnEntered);   // before the menu's own, which it gets as it is shown
        // The first place the mouse is seen at says nothing: a list that opens under it reports that too, and Windows as a move.
        presenter.PointerEntered += (_, e) => _mouse ??= e.GetPosition(null);
        presenter.AddHandler(InputElement.PointerMovedEvent, OnMoved, handledEventsToo: true);
        presenter.AddHandler(InputElement.KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        presenter.AddHandler(InputElement.KeyUpEvent, (_, e) => _enterIsDown &= e.Key != Key.Enter, RoutingStrategies.Tunnel);
        return presenter;
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        _enterIsDown |= e.KeyModifiers != KeyModifiers.None;
        e.Handled = _enterIsDown;
    }

    private static void OnEntered(object? sender, RoutedEventArgs e) => e.Handled = e is not EnteredByMoving;

    private void OnMoved(object? sender, PointerEventArgs e)
    {
        // The same place can come back a pixel off, since it's kept in whole ones.
        var now = e.GetPosition(null);
        if (_mouse is not { } before || Math.Abs(now.X - before.X) < 2 && Math.Abs(now.Y - before.Y) < 2) return;
        _mouse = now;
        if ((e.Source as Visual)?.FindAncestorOfType<MenuItem>(includeSelf: true) is { IsSelected: false } item)
            item.RaiseEvent(new EnteredByMoving());
    }

    private sealed class EnteredByMoving() : RoutedEventArgs(MenuItem.PointerEnteredItemEvent);
}
