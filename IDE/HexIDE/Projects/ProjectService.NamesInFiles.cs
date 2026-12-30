using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;
using HexIDE.Events;
using HexIDE.IDE;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Projects;

// The name in a module's file, when the file is read again (#8587). A checkout, a merge or VB6 can have renamed the module there.
public partial class ProjectService
{
    // The names in their files that modules couldn't take, until TakeNamesSetFree finds them free or SettleNames has said so.
    private readonly ConditionalWeakTable<ModuleDefinition, string> namesNotTaken = new();

    // Projects with a module that took its file's name, whose marks are still kept under the old one.
    private readonly HashSet<ProjectDefinition> renamedByFiles = new(ReferenceEqualityComparer.Instance);

    private static bool CanBeNamed(ModuleDefinition module, string name) => ProjectNaming.IsValidName(name)
        && !ProjectNaming.IsNameTaken(module.Owner, name, DocumentIdentity.For(module));

    /// <summary>
    /// Gives a module that has just been read again the name its file has, and makes what was read its saved state. Where the
    /// project can't use that name, the module keeps its own and counts as unsaved, since a save would write another name than
    /// the file has. Whoever has files read again calls <see cref="SettleNames"/> after the last of them.
    /// </summary>
    private void TakeNameInFile(ModuleDefinition module, string? nameInFile)
    {
        namesNotTaken.Remove(module);
        if (string.IsNullOrEmpty(nameInFile) || nameInFile == module.Name)
        {
            SnapshotRenderBaseline(module);
        }
        else if (CanBeNamed(module, nameInFile))
        {
            RenamedByFile(module, () => GiveName(module, nameInFile));
        }
        else
        {
            SnapshotRenderBaseline(module);
            namesNotTaken.Add(module, nameInFile);
            CountAsUnsaved(module);
        }
    }

    private void GiveName(ModuleDefinition module, string name)
    {
        module.Name = name;
        SnapshotRenderBaseline(module);
        TakeProjectFileThatAgrees(module.Owner);
        renamedByFiles.Add(module.Owner);
    }

    // The forms and UserControls that nobody has touched since a UserControl on them took the name its file has, as they are with that name.
    private readonly ConditionalWeakTable<object, string> untouchedButForNames = new();

    /// <summary>
    /// A form's file names the UserControls on it, so the form counts as unsaved once one of them has another name (#9259). Where that name
    /// comes from the control's file, a checkout has usually changed the form's file as well, and there's nothing of anybody's to ask about
    /// before that is read. So those that had nothing unsaved are remembered.
    /// </summary>
    private void RenamedByFile(ModuleDefinition module, Action rename)
    {
        List<object> untouched = module.Kind != ModuleKind.UserControl ? []
            : [.. module.Owner.Forms.Cast<object>().Concat(module.Owner.Modules)
                .Where(member => !ReferenceEquals(member, module) && (!MemberDirty(member) || IsUntouchedButForNames(member)))];
        rename();
        foreach (var member in untouched)
            if (MemberDirty(member))
                untouchedButForNames.AddOrUpdate(member, StateOf(member));
        headerRefresher.TellWhatHolds(module);
    }

    /// <inheritdoc/>
    public bool IsUntouchedButForNames(object member) => untouchedButForNames.TryGetValue(member, out var state) && state == StateOf(member);

    private void CountAsUnsaved(ModuleDefinition module)
    {
        if (module.AbsolutePath is { } path)
            renderBaselines.Remove(path);
        // Which version its file was read from stays known, so a save has nothing to ask.
        if (copyBaselines.TryGetValue(module, out var baseline))
            copyBaselines.AddOrUpdate(module, baseline with { Render = "" });
    }

    /// <summary>
    /// A checkout that renames a module usually changes the project file's line for it as well. Where that file already holds
    /// what a save would write, closing has nothing to ask about it.
    /// </summary>
    private void TakeProjectFileThatAgrees(ProjectDefinition project)
    {
        if (project.AbsolutePath is not { } path || !project.Offers.WritesProjectFile || IsScratchFile(project, path)
            || !FileWatcherService.TryReadAllBytes(path, out var onDisk))
            return;
        string rendered;
        try
        {
            rendered = RenderProjectFile(project, path);
            if (!onDisk.AsSpan().SequenceEqual(Vb6TextFile.EncodeDocument(project.Name, rendered, project.TextEncoding)))
                return;
        }
        catch (Exception cantSave) when (cantSave is RenderRefusal or SourceEncodingRefusal)
        {
            return;
        }
        RecordRead(path, onDisk);
        renderBaselines[path] = FileHasher.Hash(rendered);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyCollection<ModuleDefinition>> TakeNamesSetFree(IReadOnlyCollection<ModuleDefinition> readAgain)
    {
        var waiting = readAgain.Distinct().Where(module => namesNotTaken.TryGetValue(module, out _)
            && projectManager.LoadedProjects.Contains(module.Owner)).ToList();
        // A name passed on in the same change is free once the module that had it has taken its own.
        while (waiting.FirstOrDefault(module => CanBeNamed(module, NameInFileOf(module))) is { } free)
        {
            await RefreshViews(free, () =>
            {
                var name = NameInFileOf(free);
                RenamedByFile(free, () =>
                {
                    ModuleRename.Apply(free, name, eventBus);
                    GiveName(free, name);
                });
                return Task.FromResult(true);
            });
            namesNotTaken.Remove(free);
            waiting.Remove(free);
        }
        // Its designer and its code took the file's name along with the rest of it.
        foreach (var module in waiting)
            ModuleRename.Apply(module, module.Name, eventBus);

        // Breakpoints and bookmarks are kept under the module's name, and the next opening looks for them under the new one.
        foreach (var project in renamedByFiles.ToArray())
        {
            renamedByFiles.Remove(project);
            if (projectManager.LoadedProjects.Contains(project))
                await sidecar.SaveAsync(project);
        }
        return waiting;
    }

    /// <inheritdoc/>
    public async Task SettleNames(IReadOnlyCollection<ModuleDefinition> readAgain)
    {
        var said = new StringBuilder();
        foreach (var module in await TakeNamesSetFree(readAgain))
        {
            var name = NameInFileOf(module);
            namesNotTaken.Remove(module);
            if (said.Length > 0) said.Append("\n\n");
            said.Append(string.Format(localization.GetString("Str.Dialog.FileReload.NameKept"),
                    Path.GetFileName(module.AbsolutePath), name, module.Name))
                .Append("\n\n")
                .Append(string.Format(localization.GetString(ProjectNaming.IsValidName(name)
                    ? "Str.Naming.Msg.DocumentNameTaken" : "Str.Naming.Msg.NotAVb6Name"), name));
        }
        if (said.Length > 0)
            await windowManager.MessageBox(said.ToString(), icon: MessageBoxIcon.Warning);
    }

    private string NameInFileOf(ModuleDefinition module) => namesNotTaken.TryGetValue(module, out var name) ? name : module.Name;
}

/// <summary>A module's rename, as the Properties window makes it and as its file's own name can ask for it.</summary>
internal static class ModuleRename
{
    /// <summary>Gives the module and its designer <paramref name="name"/>, and has whatever shows them follow.</summary>
    public static void Apply(ModuleDefinition module, string name, IEventBus events)
    {
        if (module.FormPart is { } form)
        {
            form.Components[0].SetProperty(VBProperties.NameProperty, name);
            form.NotifyRootPropertiesChanged();
        }
        module.Name = name;
        if (module.FormPart is { } designer)
            events.Publish(new FormLayoutChangedEvent(designer));
        events.Publish(new DocumentNameChangedEvent(DocumentIdentity.For(module)));
    }
}
