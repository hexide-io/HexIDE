using System;
using System.Collections.ObjectModel;
using AvaloniaEdit.Utils;
using HexIDE.IDE;
using HexIDE.Runtime.ProjectElements;
using CommunityToolkit.Mvvm.ComponentModel;

namespace HexIDE.Forms.ViewModels;

public class SaveChangesViewModel : ObservableObject, IDialog
{
    public string Title => HexIDE.IDE.Distribution.DisplayName;
    public bool CanResize => false;
    public event Action<bool>? CloseRequested;

    public ObservableCollection<ChangedFileViewModel> ChangedFiles { get; } = new();

    public ObservableCollection<ChangedFileViewModel> SelectedFiles { get; } = new();

    public SaveChangesViewModel()
    {
    }

    public bool SaveChanges { get; private set; }

    public void Yes()
    {
        SaveChanges = true;
        CloseRequested?.Invoke(true);
    }

    public void No()
    {
        SaveChanges = false;
        CloseRequested?.Invoke(true);
    }

    public void Cancel()
    {
        CloseRequested?.Invoke(false);
    }

    public void Add(ProjectDefinition project)
    {
        ChangedFiles.Add(new ChangedFileViewModel(project));
    }

    public void Add(FormDefinition form)
    {
        ChangedFiles.Add(new ChangedFileViewModel(form));
    }

    public void Add(ModuleDefinition module)
    {
        ChangedFiles.Add(new ChangedFileViewModel(module));
    }

    public void Add(RelatedDocumentEditorViewModel carried)
    {
        ChangedFiles.Add(new ChangedFileViewModel(carried));
    }
}

public class ChangedFileViewModel : ObservableObject
{
    public ProjectDefinition? Project { get; }
    public FormDefinition? Form { get; }
    public ModuleDefinition? Module { get; }

    /// <summary>The open editor of a file the project carries, which holds the only copy of its unsaved text.</summary>
    public RelatedDocumentEditorViewModel? Carried { get; }

    public ChangedFileViewModel(ProjectDefinition project, string? name = null)
    {
        Project = project;
        Name = name ?? project.Name;
        Indent = false;
    }

    public ChangedFileViewModel(FormDefinition form)
    {
        Form = form;
        Name = form.Name;
        Indent = true;
    }

    public ChangedFileViewModel(ModuleDefinition module)
    {
        Module = module;
        Name = module.Name;
        Indent = true;
    }

    public ChangedFileViewModel(RelatedDocumentEditorViewModel carried)
    {
        Carried = carried;
        Name = carried.RelatedDocument?.Name ?? carried.Title;
        Indent = true;
    }

    internal ChangedFileViewModel(FormDefinition form, string name) : this(form) => Name = name;

    internal ChangedFileViewModel(ModuleDefinition module, string name) : this(module) => Name = name;

    internal ChangedFileViewModel(string name) => Name = name;

    public string Name { get; }

    public bool Indent { get; }

    public override string ToString()
    {
        return Indent ? $"    {Name}" : Name;
    }
}