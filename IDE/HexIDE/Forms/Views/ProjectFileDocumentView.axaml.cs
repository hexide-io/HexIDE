using System;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.VisualTree;
using AvaloniaEdit;
using HexIDE.Forms.ViewModels;

namespace HexIDE.Forms.Views;

public partial class ProjectFileDocumentView : UserControl
{
    private ProjectFileDocumentViewModel? model;
    private bool syncing;
    public DelegateCommand Undo { get; }
    public DelegateCommand Redo { get; }
    public ProjectFileDocumentView()
    {
        Undo = new DelegateCommand(() => this.FindControl<TextEditor>("Editor")!.Undo(),
            () => this.FindControl<TextEditor>("Editor") is { IsReadOnly: false, CanUndo: true });
        Redo = new DelegateCommand(() => this.FindControl<TextEditor>("Editor")!.Redo(),
            () => this.FindControl<TextEditor>("Editor") is { IsReadOnly: false, CanRedo: true });
        AvaloniaXamlLoader.Load(this);
        // Only while it's on screen. The dock gives a kept view its context back before the editor's own Document
        // binding has run, and attaching binds it again once that has (#8151).
        DataContextChanged += (_, _) => { if (this.IsAttachedToVisualTree()) BindModel(); };
        var editor = this.FindControl<TextEditor>("Editor")!;
        editor.TextArea.Caret.PositionChanged += (_, _) =>
        {
            if (!syncing && model != null) model.CaretOffset = editor.CaretOffset;
        };
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        BindModel();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (model != null) model.PropertyChanged -= SyncSelection;
        model = null;
        base.OnDetachedFromVisualTree(e);
    }

    private void BindModel()
    {
        if (model != null) model.PropertyChanged -= SyncSelection;
        model = DataContext as ProjectFileDocumentViewModel;
        if (model != null)
        {
            model.PropertyChanged += SyncSelection;
            SyncSelection(model, new PropertyChangedEventArgs(model.SelectionLength > 0
                ? nameof(model.SelectionStart) : nameof(model.CaretOffset)));
        }
    }

    private void SyncSelection(object? sender, PropertyChangedEventArgs e)
    {
        if (model == null || syncing) return;
        var editor = this.FindControl<TextEditor>("Editor")!;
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
