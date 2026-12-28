using System;
using System.ComponentModel;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Reactive;
using Avalonia.VisualTree;
using AvaloniaEdit;
using HexIDE.Controls;
using HexIDE.Forms.ViewModels;

namespace HexIDE.Forms.Views;

public partial class ArchiveDocumentView : UserControl
{
    private ArchiveDocumentViewModel? model;
    private bool syncing;
    private LspTextMarkerService? markers;
    private readonly InactiveCodeColorizer inactive;
    private IDisposable? inactiveBrush;
    public ArchiveDocumentView()
    {
        AvaloniaXamlLoader.Load(this);
        // Only while it's on screen. The dock gives a kept view its context back before the editor's own Document
        // binding has run, and attaching binds it again once that has (#8151).
        DataContextChanged += (_, _) => { if (this.IsAttachedToVisualTree()) BindModel(); };
        var editor = this.FindControl<TextEditor>("Editor")!;
        PlainEditorCommands.Bind(editor);
        editor.TextArea.Caret.PositionChanged += (_, _) =>
        {
            if (!syncing && model != null) model.CaretOffset = editor.CaretOffset;
        };
        // A .twin entry's inactive #If branches, greyed as the code window greys them (#1691).
        inactive = new InactiveCodeColorizer(() => model?.InactiveLines ?? []);
        editor.TextArea.TextView.LineTransformers.Add(inactive);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        BindModel();
        var view = this.FindControl<TextEditor>("Editor")!.TextArea.TextView;
        inactiveBrush = this.GetResourceObservable("InactiveCodeTextBrush").Subscribe(new AnonymousObserver<object?>(value =>
        {
            inactive.Brush = value as IBrush;
            view.Redraw();
        }));
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        inactiveBrush?.Dispose();
        inactiveBrush = null;
        if (model != null)
        {
            model.PropertyChanged -= SyncSelection;
            model.MarkersChanged -= OnMarkersChanged;
        }
        ClearMarkers();
        model = null;
        base.OnDetachedFromVisualTree(e);
    }

    private void BindModel()
    {
        if (model != null)
        {
            model.PropertyChanged -= SyncSelection;
            model.MarkersChanged -= OnMarkersChanged;
        }
        ClearMarkers();
        model = DataContext as ArchiveDocumentViewModel;
        if (model != null)
        {
            PlainEditorCommands.IndentAsTheTextDoes(this.FindControl<TextEditor>("Editor")!, SettingsDefaults.TabWidth);
            model.PropertyChanged += SyncSelection;
            model.MarkersChanged += OnMarkersChanged;
            ResetMarkers();
            SyncSelection(model, new PropertyChangedEventArgs(model.SelectionLength > 0
                ? nameof(model.SelectionStart) : nameof(model.CaretOffset)));
        }
    }

    private void ClearMarkers()
    {
        if (markers == null) return;
        var view = this.FindControl<TextEditor>("Editor")!.TextArea.TextView;
        view.BackgroundRenderers.Remove(markers);
        markers = null;
    }

    private void ResetMarkers()
    {
        ClearMarkers();
        var editor = this.FindControl<TextEditor>("Editor")!;
        markers = new LspTextMarkerService(editor);
        editor.TextArea.TextView.BackgroundRenderers.Add(markers);
        OnMarkersChanged(model?.Markers ?? []);
    }

    private void OnMarkersChanged(IReadOnlyList<LspMarker> values) => markers?.SetMarkers(values);

    private void SyncSelection(object? sender, PropertyChangedEventArgs e)
    {
        if (model == null || syncing) return;
        var editor = this.FindControl<TextEditor>("Editor")!;
        if (e.PropertyName == nameof(model.Document))
        {
            ResetMarkers();
            return;
        }
        if (e.PropertyName == nameof(model.InactiveLines))
        {
            editor.TextArea.TextView.Redraw();
            return;
        }
        syncing = true;
        try
        {
            if (e.PropertyName is nameof(model.SelectionStart) or nameof(model.SelectionLength))
            {
                var start = Math.Clamp(model.SelectionStart, 0, editor.Document.TextLength);
                editor.Select(start, Math.Clamp(model.SelectionLength, 0, editor.Document.TextLength - start));
                editor.TextArea.Caret.BringCaretToView();
            }
            else if (e.PropertyName == nameof(model.CaretOffset))
                editor.CaretOffset = Math.Clamp(model.CaretOffset, 0, editor.Document.TextLength);
        }
        finally { syncing = false; }
    }
}
