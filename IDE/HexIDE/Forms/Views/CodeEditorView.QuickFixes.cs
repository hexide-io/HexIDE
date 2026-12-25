using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using AvaloniaEdit.Document;
using HexIDE.Forms.ViewModels;
using HexIDE.Lsp;
using HexIDE.Utils;

namespace HexIDE.Forms.Views;

public partial class CodeEditorView
{
    // Where the last request was made that has no answer yet.
    private sealed record FixesAsked(int Caret, ITextSourceVersion Version);
    private FixesAsked? _fixesAsked;
    private MenuFlyout? _quickFixes;

    /// <summary>Opens the quick fixes for the caret's line at the caret: the key's way to what the context menu lists.</summary>
    public void ShowQuickFixes() => ShowQuickFixesAsync().ListenErrors();

    internal async Task ShowQuickFixesAsync()
    {
        if (DataContext is not CodeEditorViewModel vm) return;
        var mine = new FixesAsked(TextEditor.CaretOffset, TextEditor.Document.Version);
        if (_fixesAsked == mine) return;   // the key again, before the answer came
        _fixesAsked = mine;
        var members = _completionWindow;

        var flyout = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
        try
        {
            var servers = (await vm.RequestLineCodeActionsAsync(mine.Caret)).GroupBy(action => action.Server).ToList();
            foreach (var server in servers)
            {
                // Nothing to open first, so that Enter takes a fix: a server's name stands above its fixes, where there is more than one.
                if (servers.Count > 1)
                    flyout.Items.Add(new MenuItem { Header = AsCaption(server.First().ServerDisplayName ?? server.Key), IsEnabled = false });
                foreach (var action in server) flyout.Items.Add(FixItem(vm, action));
            }
        }
        catch (Exception ex)
        {
            flyout.Items.Add(new MenuItem { Header = AsCaption(ex.Message), IsEnabled = false });
        }

        if (!ReferenceEquals(_fixesAsked, mine)) return;   // asked for another place since
        _fixesAsked = null;
        // Somebody who has typed, gone elsewhere or closed the tab meanwhile isn't waiting for it any more.
        if (!ReferenceEquals(DataContext, vm) || TextEditor.CaretOffset != mine.Caret || TextEditor.Document.Version != mine.Version
            || !TextEditor.TextArea.IsKeyboardFocusWithin) return;
        // Nor is somebody who has opened the member list since: an Enter meant for that would apply a fix.
        if (_completionWindow is not null && !ReferenceEquals(_completionWindow, members)) return;

        if (flyout.Items.Count == 0) flyout.Items.Add(new MenuItem { Header = vm.NoCodeActionsMenuLabel, IsEnabled = false });
        PutQuickFixAnchorAtCaret();
        flyout.Closed += (_, _) =>
        {
            TextEditor.TextArea.RemoveHandler(KeyDownEvent, OnKeyWithNothingToChoose);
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
        if (flyout.Items.OfType<MenuItem>().FirstOrDefault(item => item.IsEnabled) is { } first)
        {
            first.Focus(NavigationMethod.Directional);
            return;
        }
        TextEditor.TextArea.Focus();
        TextEditor.TextArea.AddHandler(KeyDownEvent, OnKeyWithNothingToChoose, RoutingStrategies.Tunnel);
    }

    // With nothing to choose the keyboard stays in the code, and the next key takes the message away. Esc does no more than that.
    private void OnKeyWithNothingToChoose(object? sender, KeyEventArgs e)
    {
        _quickFixes?.Hide();
        e.Handled = e.Key == Key.Escape;
    }

    private static MenuItem FixItem(CodeEditorViewModel vm, OfferedCodeAction action)
    {
        var item = new MenuItem
        {
            Header = AsCaption(action.DisabledReason is { } reason ? $"{action.Title} — {reason}" : action.Title),
            IsEnabled = action.DisabledReason is null
        };
        item.Click += async (_, _) =>
        {
            try
            {
                if (await vm.ApplyCodeActionAsync(action) is { } refusal) await vm.ShowRefusalAsync(refusal);
            }
            catch (Exception ex) { await vm.ShowRefusalAsync(ex.Message); }
        };
        return item;
    }

    // A menu takes a text's first underscore for an access key, and a fix can name a variable that has one.
    private static string AsCaption(string text) => text.Replace("_", "__");

    private void PutQuickFixAnchorAtCaret()
    {
        var (area, view) = (TextEditor.TextArea, TextEditor.TextArea.TextView);
        area.Caret.BringCaretToView();
        UpdateLayout();
        var caret = area.Caret.CalculateCaretRectangle();
        var origin = view.TranslatePoint(default, QuickFixLayer) ?? default;
        QuickFixAnchor.Height = caret.Height;
        Canvas.SetLeft(QuickFixAnchor, origin.X + caret.X - view.HorizontalOffset);
        Canvas.SetTop(QuickFixAnchor, origin.Y + caret.Y - view.VerticalOffset);
        QuickFixLayer.UpdateLayout();
    }
}
