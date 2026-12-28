using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using HexIDE.Lsp;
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
    public bool ApplyRecovered(FormDefinition form, UnsavedDocument document)
    {
        if (document.Content is not { } content || !ApplyRecovered(form, content, document.Encoding, document.ReadByteForByte))
            return false;
        KeepRecoveredMark(form, document);
        BaseOnBackup(form, form.Owner, form.AbsolutePath, document);
        return true;
    }

    /// <inheritdoc/>
    public bool ApplyRecovered(ModuleDefinition module, UnsavedDocument document)
    {
        if (document.Content is not { } content || !ApplyRecovered(module, content, document.Encoding, document.ReadByteForByte))
            return false;
        // Matched by its file, so its name can be one it was given since the last save (#8570). A form's is in its text.
        module.Name = document.Name;
        KeepRecoveredMark(module, document);
        BaseOnBackup(module, module.Owner, module.AbsolutePath, document);
        return true;
    }

    // Restored work was done on the file as the backup saw it, not as this session has just opened it. Where somebody has changed
    // the file in between, the next save then asks before it writes over that, as any save does (#8863), and another backup taken
    // meanwhile still says that the file has changed.
    private void BaseOnBackup(object member, ProjectDefinition project, string? path, UnsavedDocument document)
    {
        if (path is null)
            return;
        var beside = CompanionPathOf(project, path);
        var companion = document.CompanionDiskBaseline is { } known
            && string.Equals(Path.GetFileName(beside), known.FileName, StringComparison.OrdinalIgnoreCase) ? known.Hash : null;
        Base(path, document.DiskHash);
        if (beside is not null)
            Base(beside, companion);
        // A file that another open project holds as well has a question of its own.
        if (copyBaselines.TryGetValue(member, out var copy))
            copyBaselines.AddOrUpdate(member, copy with { Disk = document.DiskHash ?? copy.Disk, CompanionDisk = companion ?? copy.CompanionDisk });

        void Base(string file, string? hash)
        {
            if (hash is not null && baselineStore.TryGet(file) is { } now && now.Hash != hash)
                baselineStore.Record(file, now with { Hash = hash, Length = FileBaselineStore.UnknownLength });
        }
    }

    // Code put back from a backup taken while it was to keep a download mark is downloaded code again (#7619), whatever
    // carries it now: a member with no file of its own is recorded by itself, and a file that no longer carries a mark is
    // taken as marked. A backup that doesn't say, as an older build's doesn't, is taken as marked where the code has no
    // file to read a mark from; a member read from its file has that file's own mark.
    private void KeepRecoveredMark(FormDefinition form, UnsavedDocument document) =>
        KeepRecoveredMark(form, form.AbsolutePath, () => DocumentWireName.For(form), document);

    private void KeepRecoveredMark(ModuleDefinition module, UnsavedDocument document) =>
        KeepRecoveredMark(module, module.AbsolutePath, () => DocumentWireName.For(module), document);

    private void KeepRecoveredMark(object member, string? path, Func<string> name, UnsavedDocument document)
    {
        if (trust is null || document.Marked == false)
            return;
        if (path is null)
            trust.Recovered(member, document.Path, name());
        else if (document.Marked == true)
            trust.RecoveredOver(path);
    }

    // Whether a member's code was to keep a download mark when its backup is taken (#7619): its file's, or, for code crash
    // recovery put back with no file of its own, the member's. Asked of what CodeTrust holds already, so nothing is read.
    private bool KeepsMark(object member, string? path) =>
        trust is not null && (path is not null ? trust.MarkToKeep(path) : trust.MarkToKeep(member)) is not null;

    /// <inheritdoc/>
    public bool ApplyRecovered(FormDefinition form, UnsavedFile content) => ApplyRecovered(form, content, null, null);

    private bool ApplyRecovered(FormDefinition form, UnsavedFile content, Vb6TextEncoding? encoding, bool? readByteForByte)
    {
        var fresh = ReadRecoveredForm(form.Owner, content, encoding, readByteForByte);
        if (fresh is null)
            return false;
        if (DecodeIn(encoding, readByteForByte) is { } codePage)
            form.TextEncoding = codePage;
        form.ReadByteForByte = readByteForByte;
        form.UpdateCode(fresh.Code);
        form.UpdateComponents(fresh.Components);
        var loadedWithErrors = form.LoadedWithErrors;
        form.AdoptFidelityState(fresh);
        // A backup renders recovered zeroes, but does not replace the original on disk (#4179).
        form.LoadedWithErrors |= loadedWithErrors;
        return true;
    }

    /// <inheritdoc/>
    public bool ApplyRecovered(ModuleDefinition module, UnsavedFile content) => ApplyRecovered(module, content, null, null);

    private bool ApplyRecovered(ModuleDefinition module, UnsavedFile content, Vb6TextEncoding? encoding, bool? readByteForByte)
    {
        if (module.Kind is ModuleKind.UserControl or ModuleKind.PropertyPage)
        {
            var reader = FormFormatOf(module.Owner);
            var companion = CompanionOf(content);
            var problems = new DeserializeErrorSink(localization);
            var fresh = DecodeIn(encoding, readByteForByte) is { } partCodePage
                ? reader.ReadDesignerPart(module, content.Text, companion, partCodePage, byteForByte: false, problems)
                : reader.ReadDesignerPart(module, content.Text, companion, problems);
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
        }
        else
        {
            var (header, body) = FormatOf(module.Owner, module).SplitModule(content.Text, module.Kind);
            module.RecordOriginalHeader(header);
            module.UpdateCode(body);
        }

        if (DecodeIn(encoding, readByteForByte) is { } codePage)
            module.TextEncoding = codePage;
        module.ReadByteForByte = readByteForByte;
        return true;
    }

    private FormDefinition? ReadRecoveredForm(ProjectDefinition project, UnsavedFile content,
        Vb6TextEncoding? encoding, bool? readByteForByte)
    {
        var reader = FormFormatOf(project);
        var companion = CompanionOf(content);
        var problems = new DeserializeErrorSink(localization);
        return DecodeIn(encoding, readByteForByte) is { } codePage
            ? reader.ReadForm(project, content.Text, companion, codePage, byteForByte: false, problems)
            : reader.ReadForm(project, content.Text, companion, problems);
    }

    // Only a backup recording that its source was read in its code page, not byte for byte, has its companion text
    // decoded in that code page (#6953). The member then takes the code page, so a save writes the text in the one it
    // was decoded in. With any other outcome it keeps the code page it has, as a restore did before.
    private static Vb6TextEncoding? DecodeIn(Vb6TextEncoding? encoding, bool? readByteForByte) =>
        readByteForByte == false ? encoding : null;

    /// <inheritdoc/>
    public bool RecoveredMatches(FormDefinition form, UnsavedFile content) => RendersAs(() => RenderForm(form, content.FileName), content);

    /// <inheritdoc/>
    public bool RecoveredMatches(ModuleDefinition module, UnsavedFile content) => RendersAs(() => RenderModule(module, content.FileName), content);

    // Each document the opening itself changed: a hash of what it rendered as then, and the baseline its file had. A save moves the
    // baseline on, and from then on what differs from the file is somebody's work, whatever it looks like.
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, Tuple<string, string?>> changedByOpening = new();

    /// <inheritdoc/>
    public async Task<ReadMember?> ReadMovedFile(DocumentIdentity member, UnsavedDocument document)
    {
        var errors = new DeserializeErrorSink(localization);
        if (member.Form is { } form)
            return await ReadFormAgain(form, errors, document.Path) is not { } read ? null : new(read.Name, () =>
            {
                read.Put();
                eventBus.Publish(new FormMovedEvent(form));
                return form;
            });
        var module = member.Module!;
        return await ReadModuleAgain(module, errors, document.Path) is not { } put ? null : new(document.Name, () =>
        {
            put();
            // It can have been renamed as well. A form's name comes with its text.
            module.Name = document.Name;
            eventBus.Publish(new ModuleMovedEvent(module));
            return module;
        });
    }

    /// <inheritdoc/>
    public async Task<ReadMember?> ReadUnlistedFile(ProjectDefinition project, UnsavedDocument document)
    {
        // Its backed-up text gives it its own name straight afterwards, so only without one does the file's have to be free.
        var nameMustBeFree = document.Content is null;
        if (document.Kind == "Form")
        {
            var (name, adopt) = await ReadExistingForm(project, document.Path!);
            return name is null ? null : new(name, () => adopt(nameMustBeFree).Document);
        }
        if (!Enum.TryParse<ModuleKind>(document.Kind, out var kind))
            return null;
        var read = await ReadExistingModule(project, document.Path!, kind);
        return new(read.Name, () => read.Adopt(nameMustBeFree).Document);
    }

    /// <inheritdoc/>
    public bool CanReadRecovered(ProjectDefinition project, UnsavedDocument document) => document.Content is not { } content
        || (document.Kind == "Form"
            ? ReadRecoveredForm(project, content, document.Encoding, document.ReadByteForByte) is not null
            : Enum.TryParse<ModuleKind>(document.Kind, out var kind) && ApplyRecovered(
                new ModuleDefinition(project, document.Name, kind), content, document.Encoding, document.ReadByteForByte));

    // The file the project on disk lists for a member that has been saved as another one since, and the project file that was true
    // of. The next one a save writes lists the new file (#8688).
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, Tuple<string, string?>> listedAs = new();

    private string? ProjectFileHashOf(ProjectDefinition project) =>
        project.AbsolutePath is { } path ? baselineStore.TryGet(path)?.Hash : null;

    private void KeepListing(object member, ProjectDefinition project, string? from, string to)
    {
        if (from is not null && !HexIDE.IO.HostFilePath.Comparer.Equals(from, to) && ListedAs(member, project) is null)
            listedAs.AddOrUpdate(member, Tuple.Create(from, ProjectFileHashOf(project)));
    }

    private string? ListedAs(object member, ProjectDefinition project) =>
        listedAs.TryGetValue(member, out var listed) && listed.Item2 == ProjectFileHashOf(project) ? listed.Item1 : null;

    /// <inheritdoc/>
    public bool HasUnsavedWork(FormDefinition form) =>
        HasUnsavedChanges(form) && !IsAsOpened(form, form.AbsolutePath, path => RenderForm(form, path));

    /// <inheritdoc/>
    public bool HasUnsavedWork(ModuleDefinition module) =>
        HasUnsavedChanges(module) && !IsAsOpened(module, module.AbsolutePath, path => RenderModule(module, path));

    private void RememberAsOpened(object document, string? path, Func<string, RenderedFile> render)
    {
        if (path is not null && HashOf(path, render) is { } hash)
            changedByOpening.AddOrUpdate(document, Tuple.Create(hash, renderBaselines.GetValueOrDefault(path)));
    }

    private bool IsAsOpened(object document, string? path, Func<string, RenderedFile> render) =>
        path is not null && changedByOpening.TryGetValue(document, out var opened)
        && opened.Item2 == renderBaselines.GetValueOrDefault(path) && opened.Item1 == HashOf(path, render);

    // Nothing when it can't be rendered: then it can't be said to be as it was.
    private static string? HashOf(string path, Func<string, RenderedFile> render)
    {
        try
        {
            var rendered = render(path);
            return FileHasher.Hash(rendered.Text) + FileHasher.Hash(rendered.Companion ?? []);
        }
        catch (RenderRefusal)
        {
            return null;
        }
    }

    // An add-in's format that can't render the document can't say it matches, so the copy is offered.
    private static bool RendersAs(Func<RenderedFile> render, UnsavedFile content)
    {
        try
        {
            var rendered = render();
            return string.Equals(rendered.Text, content.Text, StringComparison.Ordinal)
                && rendered.Companion.AsSpan().SequenceEqual(content.Companion.AsSpan());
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
            var form = ReadRecoveredForm(project, content, document.Encoding, document.ReadByteForByte);
            if (form is null)
                return null;
            form.TextEncoding = document.Encoding;
            form.ReadByteForByte = document.ReadByteForByte;
            // Before the project says it has the form, since whoever hears that asks what may be told about it (#7906).
            KeepRecoveredMark(form, document);
            project.AddForm(form);
            ForgetLineOf(project, document);
            return form;
        }

        if (!Enum.TryParse<ModuleKind>(document.Kind, out var kind))
            return null;
        var module = new ModuleDefinition(project, document.Name, kind) { TextEncoding = document.Encoding };
        if (!ApplyRecovered(module, document))
            return null;
        project.AddModule(module);
        ForgetLineOf(project, document);
        return module;
    }

    // The load kept the line of a file it didn't find. The member back in its place has a line of its own (#8689). Only of a file
    // that is missing: one the load refused keeps its line. Compared by text alone, since the other lines can be refused ones.
    private void ForgetLineOf(ProjectDefinition project, UnsavedDocument document)
    {
        if (document.Path is not { } path || project.ItemLinesDirectory is not { } folder
            || !HexIDE.IO.ProjectPathReach.MayRead(HexIDE.IO.LocalPath.FullPath(path), folder) || FileExists(path))
            return;
        var full = HexIDE.IO.LocalPath.FullPath(path);
        ForgetKeptLines(project, line => KeptLinePath(line) is { } kept && Vb6ProjectPaths.ResolveMemberPath(folder, kept) is { } named
            && HexIDE.IO.HostFilePath.Comparer.Equals(HexIDE.IO.LocalPath.FullPath(named), full));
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
    /// <b>A text counts as restored only once a member has taken it.</b> One that none has taken is added as a new, unsaved
    /// member, and one that can't be added is named in <paramref name="unplaced"/>, so that its backup is kept (#8639).
    /// </para>
    /// <para>
    /// <b>Then everything put back is made unsaved again:</b> the project and those members lose their paths and take
    /// their recorded code pages, and the folder goes. Nothing put back is recorded as a file on disk.
    /// </para>
    /// <para>
    /// <b>Only a folder that is new or empty is written to,</b> so a backup can't overwrite anything.
    /// </para>
    /// </remarks>
    public async Task<ProjectDefinition?> RestoreUnsavedProject(UnsavedProject backup, ICollection<string> unplaced)
    {
        if (backup.ProjectFile is not { } projectFile || backup.RenderedAt is not { Length: > 0 } renderedAt
            || Path.GetDirectoryName(renderedAt) is not { Length: > 0 } directory)
            return null;
        // Both places a backup is rendered against are under TEMP: a never-saved project's own folder, and a scratch
        // project's. A record naming anywhere else is not followed.
        var temp = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())) + Path.DirectorySeparatorChar;
        // The folder can have become a link to another computer since the backup. Asking whether it's there follows the link,
        // and an empty folder at the other end would then be written to (#7737). It's judged
        // before GetFullPath, which goes through the link itself where the path holds a short name (#6115).
        if (!HexIDE.IO.ProjectPathReach.MayRead(HexIDE.IO.LocalPath.FullPath(directory), temp))
        {
            Log.Warning("Crash recovery did not restore {Project}: {Folder} leads off this computer", backup.Name, directory);
            return null;
        }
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
        // The document each file put back holds, and those a member of the project has taken.
        var home = new Dictionary<string, UnsavedDocument>(StringComparer.OrdinalIgnoreCase);
        var placed = new HashSet<UnsavedDocument>(ReferenceEqualityComparer.Instance);
        try
        {
            PutBack(renderedAt, projectFile.Text);
            foreach (var document in backup.Documents)
            {
                if (document.Content is not { } content || FileNameIn(content.FileName) is not { } fileName)
                    continue;
                // The project file names here only what never had a file, and what was in a scratch project's own folder. It names
                // any other where its file was, and two of those can have one file name.
                var place = Path.Combine(directory, fileName);
                if (document.Path is { } path && (OnDisk(path) || !IsHere(path, place))
                    || !home.TryAdd(Path.GetFullPath(place), document))
                    continue;
                PutBack(place, content.Text);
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

            // Here, while the lines can still be told: their folder is about to go.
            foreach (var document in backup.Documents.Where(d => d.Content is not null))
                ForgetLineOf(project, document);

            project.AbsolutePath = null;
            project.ItemLinesDirectory = null;
            project.WorkingDirectory = null;
            project.TextEncoding = backup.Encoding;
            Adopt(project, type, own);

            foreach (var form in project.Forms)
                Unsave(form.AbsolutePath, () => form.AbsolutePath = null, document =>
                {
                    // Put back from its backup, with no file of its own now (#7619).
                    KeepRecoveredMark(form, document);
                    var reread = RereadCompanion(document);
                    if (reread && ApplyRecovered(form, document))
                        return;
                    form.TextEncoding = document.Encoding;
                    // A reread that failed leaves what the UTF-8 copy gave it, which the backup's outcome doesn't describe.
                    form.ReadByteForByte = reread ? null : document.ReadByteForByte;
                });
            foreach (var module in project.Modules)
                Unsave(module.AbsolutePath, () =>
                {
                    module.AbsolutePath = null;
                    if (module.FormPart is { } part)
                        part.AbsolutePath = null;
                }, document =>
                {
                    // Put back from its backup, with no file of its own now (#7619).
                    KeepRecoveredMark(module, document);
                    var reread = RereadCompanion(document);
                    if (reread && ApplyRecovered(module, document))
                        return;
                    module.TextEncoding = document.Encoding;
                    // A reread that failed leaves what the UTF-8 copy gave it, which the backup's outcome doesn't describe.
                    module.ReadByteForByte = reread ? null : document.ReadByteForByte;
                });

            SnapshotRenderBaselines(project);
            projectManager.AddProject(project);
            EnsureGroupIfMultiple();

            // A member with a file of its own was read from it, so it takes its backup now, after its baseline. It's found by that
            // file: it can have been renamed since, and its file still has the old name (#8639).
            var taken = new HashSet<object>(ReferenceEqualityComparer.Instance);
            foreach (var document in backup.Documents)
            {
                if (document is not { Content: not null, Path: { } path } || placed.Contains(document) || !OnDisk(path))
                    continue;
                if (document.Kind == "Form")
                {
                    if (project.Forms.FirstOrDefault(f => IsAt(f, f.AbsolutePath, path)) is { } form && ApplyRecovered(form, document))
                        placed.Add(document);
                }
                else if (project.Modules.FirstOrDefault(m => m.Kind.ToString() == document.Kind && IsAt(m, m.AbsolutePath, path)) is { } module
                    && ApplyRecovered(module, document))
                    placed.Add(document);
            }
            // The rest has no file to be read from any more, or none that may be read.
            foreach (var document in backup.Documents)
            {
                if (document.Content is { } content && !placed.Contains(document) && AddRecovered(project, document) is null)
                    unplaced.Add(content.FileName);
            }
            // What was typed into a scratch project's own file, which has no file to be typed into now.
            if (backup.ProjectFileEdit is { } edit)
                unplaced.Add(edit.FileName);
            return project;

            // By their text: the path can be one that OnDisk has just refused.
            static bool IsHere(string path, string place) =>
                HexIDE.IO.HostFilePath.Comparer.Equals(HexIDE.IO.LocalPath.Comparable(path), HexIDE.IO.LocalPath.Comparable(place));

            bool IsAt(object member, string? own, string path) =>
                own is not null && RecoveryOffers.SamePath(own, path) && taken.Add(member);

            // A member's file is judged by the walk before File.Exists follows its path (#6908). Its folder can have become a
            // link to another computer while the IDE was down, and asking whether the file exists contacted that host. One
            // that leads off this computer is taken as a file that isn't there, as the load refuses it (#5920).
            bool OnDisk(string path) =>
                HexIDE.IO.ProjectPathReach.MayRead(HexIDE.IO.LocalPath.FullPath(path), directory) && FileExists(path);

            void Unsave(string? path, Action clearPath, Action<UnsavedDocument> restoreReadOutcome)
            {
                if (path is null || !put.Contains(Path.GetFullPath(path)))
                    return;
                clearPath();
                if (home.TryGetValue(Path.GetFullPath(path), out var document) && placed.Add(document))
                    restoreReadOutcome(document);
            }

            // The loader saw UTF-8 in the temporary file. Only the snapshot can supply a code page for its companion.
            static bool RereadCompanion(UnsavedDocument document) =>
                document is { ReadByteForByte: false, Content.Companion.Length: > 0 };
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

    // The last segment of a name from a backup's record, where it is a file name at all.
    private static string? FileNameIn(string candidate) =>
        Path.GetFileName(candidate) is { Length: > 0 } name && name is not ("." or "..")
            && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
            ? name
            : null;
}
