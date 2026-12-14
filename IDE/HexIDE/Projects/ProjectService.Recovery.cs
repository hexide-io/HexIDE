using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using HexIDE.Recovery;
using HexIDE.Runtime.Serialization;
using Serilog;

namespace HexIDE.Projects;

// Crash recovery's restore (hexide-io/HexIDE#499 task group 2). Restored work comes back as unsaved work: the model
// takes the backup, and every baseline stays what the file on disk is, so the document reads edited and only a save
// writes it.
public partial class ProjectService
{
    /// <inheritdoc/>
    public bool ApplyRecovered(FormDefinition form, UnsavedFile content)
    {
        var fresh = FormFormatOf(form.Owner).ReadForm(form.Owner, content.Text, CompanionOf(content), new DeserializeErrorSink(localization));
        if (fresh is null)
            return false;
        form.UpdateCode(fresh.Code);
        form.UpdateComponents(fresh.Components);
        var loadedWithErrors = form.LoadedWithErrors;
        form.AdoptFidelityState(fresh);
        // A backup renders recovered zeroes, but does not replace the original on disk (#4179).
        form.LoadedWithErrors |= loadedWithErrors;
        return true;
    }

    /// <inheritdoc/>
    public bool ApplyRecovered(ModuleDefinition module, UnsavedFile content)
    {
        if (module.Kind is ModuleKind.UserControl or ModuleKind.PropertyPage)
        {
            var fresh = FormFormatOf(module.Owner).ReadDesignerPart(module, content.Text, CompanionOf(content), new DeserializeErrorSink(localization));
            if (fresh is null)
                return false;
            module.UpdateCode(fresh.Code);
            if (module.FormPart is { } existing)
            {
                // In place, so an open designer's reference to it stays good, as a reload from disk does.
                existing.UpdateCode(fresh.Code);
                existing.UpdateComponents(fresh.Components);
                var loadedWithErrors = existing.LoadedWithErrors;
                existing.AdoptFidelityState(fresh);
                existing.LoadedWithErrors |= loadedWithErrors;
            }
            else
            {
                fresh.AbsolutePath = module.AbsolutePath;
                module.UpdateFormPart(fresh);
            }
            return true;
        }

        var (header, body) = FormatOf(module.Owner).SplitModule(content.Text, module.Kind);
        module.RecordOriginalHeader(header);
        module.UpdateCode(body);
        return true;
    }

    /// <inheritdoc/>
    public bool RecoveredMatches(FormDefinition form, UnsavedFile content) => RendersAs(() => RenderForm(form, content.FileName), content);

    /// <inheritdoc/>
    public bool RecoveredMatches(ModuleDefinition module, UnsavedFile content) => RendersAs(() => RenderModule(module, content.FileName), content);

    // An add-in's format that can't render the document can't say it matches, so the copy is offered.
    private static bool RendersAs(Func<RenderedFile> render, UnsavedFile content)
    {
        try
        {
            return string.Equals(render().Text, content.Text, StringComparison.Ordinal);
        }
        catch (RenderRefusal)
        {
            return false;
        }
    }

    /// <inheritdoc/>
    public object? AddRecovered(ProjectDefinition project, UnsavedDocument document)
    {
        // Not where the type doesn't offer it: a member its add-in no longer lists is not HexIDE's to add back.
        if (!project.Offers.ChangesMembership)
            return null;
        if (document.Content is not { } content || CheckAdoptedName(project, document.Name) != AdoptionRefusal.None)
            return null;

        if (document.Kind == "Form")
        {
            var form = FormFormatOf(project).ReadForm(project, content.Text, CompanionOf(content), new DeserializeErrorSink(localization));
            if (form is null)
                return null;
            form.TextEncoding = document.Encoding;
            project.AddForm(form);
            return form;
        }

        if (!Enum.TryParse<ModuleKind>(document.Kind, out var kind))
            return null;
        var module = new ModuleDefinition(project, document.Name, kind) { TextEncoding = document.Encoding };
        if (!ApplyRecovered(module, content))
            return null;
        project.AddModule(module);
        return module;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// <para>
    /// <b>The project is rebuilt by the loader every project goes through,</b> from its backed-up project file put back
    /// where it was rendered. Every member the text names with no file of its own was rendered beside it, so it is put
    /// back there too, as UTF-8 with a byte-order mark, which the loader reads whatever the characters. A member whose
    /// file is still on disk is read from there, and takes its backup afterwards.
    /// </para>
    /// <para>
    /// <b>Then everything put back is made unsaved again:</b> the project and those members lose their paths and take
    /// their recorded code pages, and the folder goes. Nothing put back is recorded as a file on disk.
    /// </para>
    /// <para>
    /// <b>Only a folder that is new or empty is written to,</b> so a backup can't overwrite anything.
    /// </para>
    /// </remarks>
    public async Task<ProjectDefinition?> RestoreUnsavedProject(UnsavedProject backup)
    {
        if (backup.ProjectFile is not { } projectFile || backup.RenderedAt is not { Length: > 0 } renderedAt
            || Path.GetDirectoryName(renderedAt) is not { Length: > 0 } directory)
            return null;
        // Both places a backup is rendered against are under TEMP: a never-saved project's own folder, and a scratch
        // project's. A record naming anywhere else is not followed.
        var temp = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())) + Path.DirectorySeparatorChar;
        if (!Path.GetFullPath(directory).StartsWith(temp, StringComparison.OrdinalIgnoreCase))
        {
            Log.Warning("Crash recovery did not restore {Project}: {Folder} is not under the temporary directory", backup.Name, directory);
            return null;
        }
        if (Directory.Exists(directory) && Directory.EnumerateFileSystemEntries(directory).Any())
        {
            Log.Warning("Crash recovery did not restore {Project}: {Folder} is not empty", backup.Name, directory);
            return null;
        }

        var put = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            PutBack(renderedAt, projectFile.Text);
            foreach (var document in backup.Documents)
            {
                if (document.Content is not { } content || document.Path is { } path && OnDisk(path))
                    continue;
                if (FileNameIn(content.FileName) is not { } fileName)
                    continue;
                PutBack(Path.Combine(directory, fileName), content.Text);
                if (content is { CompanionFileName: { } companionName, Companion: { } companion }
                    && FileNameIn(companionName) is { } companionFile)
                {
                    var companionPath = Path.Combine(directory, companionFile);
                    AtomicFileWriter.WriteAllBytes(companionPath, companion);
                    put.Add(Path.GetFullPath(companionPath));
                }
            }

            var errorSink = new DeserializeErrorSink(localization);
            // Read back by the type that reads the file the backup was rendered as, as it was opened.
            var type = contributed.Find(renderedAt);
            var own = type?.Type.Format ?? Vb6Type?.Type.Format
                ?? throw new InvalidOperationException($"No registered project type reads {Path.GetFileName(renderedAt)}.");
            var (project, _, _, _) = await own.ReadProjectAsync(renderedAt, HostAnsi, (path, bytes) =>
            {
                if (!put.Contains(Path.GetFullPath(path)))
                    RecordRead(path, bytes);
            }, errorSink);

            project.AbsolutePath = null;
            project.ItemLinesDirectory = null;
            project.WorkingDirectory = null;
            project.TextEncoding = backup.Encoding;
            var encodings = backup.Documents.ToDictionary(d => d.Name, d => d.Encoding, StringComparer.OrdinalIgnoreCase);
            foreach (var form in project.Forms)
                Unsave(form.AbsolutePath, () => form.AbsolutePath = null, encoding => form.TextEncoding = encoding, form.Name);
            foreach (var module in project.Modules)
                Unsave(module.AbsolutePath, () =>
                {
                    module.AbsolutePath = null;
                    if (module.FormPart is { } part)
                        part.AbsolutePath = null;
                }, encoding => module.TextEncoding = encoding, module.Name);

            Adopt(project, type, own);
            SnapshotRenderBaselines(project);
            projectManager.AddProject(project);
            EnsureGroupIfMultiple();

            // A member with a file of its own was read from it, so it takes its backup now, after its baseline.
            foreach (var document in backup.Documents)
            {
                if (document is not { Content: { } content, Path: { } path } || !OnDisk(path))
                    continue;
                if (project.Forms.FirstOrDefault(f => Same(f.Name, document.Name)) is { } form)
                    ApplyRecovered(form, content);
                else if (project.Modules.FirstOrDefault(m => Same(m.Name, document.Name)) is { } module)
                    ApplyRecovered(module, content);
            }
            return project;

            // A member's file is judged by the walk before File.Exists follows its path (#6908). Its folder can have become a
            // link to another computer while the IDE was down, and asking whether the file exists contacted that host. One
            // that leads off this computer is taken as a file that isn't there, as the load refuses it (#5920).
            bool OnDisk(string path) =>
                HexIDE.IO.ProjectPathReach.MayRead(HexIDE.IO.LocalPath.FullPath(path), directory) && FileExists(path);

            void Unsave(string? path, Action clearPath, Action<Vb6TextEncoding> setEncoding, string name)
            {
                if (path is null || !put.Contains(Path.GetFullPath(path)))
                    return;
                clearPath();
                if (encodings.TryGetValue(name, out var encoding))
                    setEncoding(encoding);
            }
        }
        finally
        {
            try
            {
                if (Directory.Exists(directory))
                    Directory.Delete(directory, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log.Warning(ex, "Crash recovery could not remove {Folder} after restoring {Project}", directory, backup.Name);
            }
        }

        void PutBack(string path, string text)
        {
            AtomicFileWriter.WriteAllBytes(path, [.. Encoding.UTF8.GetPreamble(), .. new UTF8Encoding(false).GetBytes(text)]);
            put.Add(Path.GetFullPath(path));
        }
    }

    /// <summary>Whether a file exists, asked by the restore of a never-saved project. For tests to see what it asks about.</summary>
    internal Func<string, bool> FileExists { get; set; } = File.Exists;

    private static byte[]? CompanionOf(UnsavedFile content) => content.Companion is { Length: > 0 } companion ? companion : null;

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    // The last segment of a name from a backup's record, where it is a file name at all.
    private static string? FileNameIn(string candidate) =>
        Path.GetFileName(candidate) is { Length: > 0 } name && name is not ("." or "..")
            && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
            ? name
            : null;
}
