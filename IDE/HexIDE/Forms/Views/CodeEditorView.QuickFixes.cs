using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using AvaloniaEdit.Document;
using HexIDE.Forms.ViewModels;
using HexIDE.Utils;

namespace HexIDE.Forms.Views;

public partial class CodeEditorView
{
    private QuickFixBulb? _quickFixBulb;
    private MenuFlyout? _quickFixes;

    // Where the last request for the list was made that has no answer yet.
    private sealed record FixesAsked(int Caret, ITextSourceVersion Version);
    private FixesAsked? _fixesAsked;

    // Enter was the last key pressed here, and is still down.
    private bool _enterIsDown;
    private void NoteKeyDown(object? sender, KeyEventArgs e) => _enterIsDown = e.Key == Key.Enter;
    private void NoteKeyUp(object? sender, KeyEventArgs e) => _enterIsDown &= e.Key != Key.Enter;

    internal QuickFixBulb? QuickFixBulb => _quickFixBulb;

    private void AttachQuickFixBulb(CodeEditorViewModel vm)
    {
        _quickFixBulb = new QuickFixBulb(TextEditor, QuickFixLayer, StickyHeaders, vm, ShowQuickFixes);
        // On the whole view: the command takes its keys on their way to the editor.
        AddHandler(KeyDownEvent, NoteKeyDown, RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, NoteKeyUp, RoutingStrategies.Tunnel);
    }

    private void DetachQuickFixBulb()
    {
        RemoveHandler(KeyDownEvent, NoteKeyDown);
        RemoveHandler(KeyUpEvent, NoteKeyUp);
        _quickFixes?.Hide();
        _quickFixBulb?.Dispose();
        _quickFixBulb = null;
    }

    /// <summary>Opens the quick fixes for the caret's line, at the caret. The key's, the bulb's and the Edit menu's.</summary>
    public void ShowQuickFixes()
    {
        if (TextEditor.TextArea.IsKeyboardFocusWithin)
        {
            ShowQuickFixesAsync().ListenErrors();
            return;
        }
        // The menu still has the keyboard, and closes only after this. The list opens for whoever is in the code.
        Dispatcher.UIThread.Post(() =>
        {
            TextEditor.TextArea.Focus();
            ShowQuickFixesAsync().ListenErrors();
        });
    }

    internal async Task ShowQuickFixesAsync()
    {
        if (DataContext is not CodeEditorViewModel vm) return;
        var mine = new FixesAsked(TextEditor.CaretOffset, TextEditor.Document.Version);
        if (_fixesAsked == mine) return;   // the key again, before the answer came
        _fixesAsked = mine;
        var members = _completionWindow;
        IReadOnlyList<MenuItem> items;
        MenuItem? first = null;
        try
        {
            (items, first) = CodeActionMenu.Fixes(vm, await vm.RequestCodeActionsAsync(mine.Caret));
        }
        catch (Exception ex)
        {
            items = [new MenuItem { Header = ex.Message.Replace("_", "__"), IsEnabled = false }];
        }

        if (!ReferenceEquals(_fixesAsked, mine)) return;   // asked for another place since
        _fixesAsked = null;
        // Somebody who has typed, gone elsewhere or closed the tab meanwhile isn't waiting for it any more.
        if (!ReferenceEquals(DataContext, vm) || TextEditor.CaretOffset != mine.Caret || TextEditor.Document.Version != mine.Version
            || !TextEditor.TextArea.IsKeyboardFocusWithin) return;
        // Nor is somebody who has opened the member list since: an Enter meant for that would apply a fix.
        if (_completionWindow is not null && !ReferenceEquals(_completionWindow, members)) return;

        if (items.Count == 0) items = [new MenuItem { Header = vm.NoCodeActionsMenuLabel, IsEnabled = false }];
        var flyout = new KeyboardMenuFlyout(_enterIsDown) { Placement = PlacementMode.BottomEdgeAlignedLeft };
        foreach (var item in items) flyout.Items.Add(item);
        PutAnchorAtCaret();
        flyout.Closed += (_, _) =>
        {
            RemoveHandler(KeyDownEvent, OnKeyWithNothingToChoose);
            if (!ReferenceEquals(_quickFixes, flyout)) return;
            _quickFixes = null;
            TextEditor.TextArea.Focus();
        };
        _completionWindow?.Close();   // it opens at the same place
        _quickFixes?.Hide();
        _quickFixes = flyout;
        FlyoutBase.SetAttachedFlyout(QuickFixAnchor, flyout);
        flyout.ShowAt(QuickFixAnchor);
        if (!flyout.IsOpen) return;
        // Opening it has moved the focus to whatever comes next, which can be outside it. So it's put in its place only now.
        if (first is not null)
        {
            first.Focus(NavigationMethod.Directional);
            return;
        }
        TextEditor.TextArea.Focus();
        AddHandler(KeyDownEvent, OnKeyWithNothingToChoose, RoutingStrategies.Tunnel);
    }

    // With nothing to choose the keyboard stays in the code, and the next key takes the message away. Esc does no more than that.
    // The keys that brought it, held down, would only bring it again: somebody who presses them anew starts with Ctrl or Alt.
    private void OnKeyWithNothingToChoose(object? sender, KeyEventArgs e)
    {
        if (ApplicationCommands.QuickFixCommand.Gestures.Any(gesture => gesture.Matches(e)))
        {
            e.Handled = true;
            return;
        }
        _quickFixes?.Hide();
        e.Handled = e.Key == Key.Escape;
    }

    private void PutAnchorAtCaret()
    {
        var area = TextEditor.TextArea;
        area.Caret.BringCaretToView();
        UpdateLayout();
        var caret = area.Caret.CalculateCaretRectangle();
        var view = area.TextView;
        var origin = view.TranslatePoint(default, QuickFixLayer) ?? default;
        QuickFixAnchor.Height = caret.Height;
        Canvas.SetLeft(QuickFixAnchor, origin.X + caret.X - view.HorizontalOffset);
        Canvas.SetTop(QuickFixAnchor, origin.Y + caret.Y - view.VerticalOffset);
        QuickFixLayer.UpdateLayout();
    }
}
