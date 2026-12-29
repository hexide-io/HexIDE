using System.Text.RegularExpressions;
using HexIDE.Events;
using HexIDE.IO;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using Serilog;

namespace HexIDE.Projects;

// A build of the project in place builds what the IDE shows (#749): File > Make and Make With with
// VB6's compiler, F5 and Start Once With. With something unsaved, the project file is copied beside its own,
// naming each unsaved form and module in a folder beside it, and vb6.exe builds the copy. The developer's files are never
// written, and no document is repointed: vb6.exe runs for up to 180 s, and a save made in that time goes where it always does.
//
// AutoIncrementVer=1 is the one setting measured to make /make write back into the project file it builds, which for a copy
// would be lost with it. Five others don't (oracle, "Which settings make `/make` write the project file back", #6680). The VB6
// project-file rules the copy applies here belong behind the VB6 type's toolchain, not in the shell (#6681, part of #3411).
public partial class ProjectService : IVb6BuildSources
{
    /// <summary>How old a copy must be before a later build removes it: well over the build's 180 s limit.</summary>
    private static readonly TimeSpan LeftCopyAge = TimeSpan.FromMinutes(10);

    private static readonly Regex AutoIncrements = new(@"^[\t ]*AutoIncrementVer[\t ]*=[\t ]*1[\t ]*\r?$",
        RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // One naming a program: a blank one names none, as the type's maker reads it (#6647).
    private static readonly Regex ProgramNameLine = new(@"^[\t ]*ExeName32[\t ]*=[\t ]*""?[\t ]*[^""\s]",
        RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex ProgramLines = new(@"^[\t ]*(?:ExeName32|Path32)[\t ]*=[^\r\n]*(?:\r\n|\r|\n|$)",
        RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <inheritdoc/>
    /// <remarks>
    /// <para>
    /// Every file is checked, as a save checks it, before any is written: a form or module HexIDE can't reproduce, a name that
    /// isn't a file name, a path that leads off this computer or outside the project's folder without consent, a form whose
    /// text or size a designer file can't hold as it stands, and a character the file's code page can't hold. Nothing is
    /// asked: a copy that would need a question refuses the build. Nothing is awaited between deciding what's unsaved and the
    /// last write.
    /// </para>
    /// <para>
    /// An <c>AutoIncrementVer=1</c> project with something unsaved builds its saved files, as before, once the developer says
    /// OK: VB6 writes the new revision back into the project file it built, which for a copy is then removed, and what its
    /// own IDE does there isn't measured yet (#749's third slice).
    /// </para>
    /// </remarks>
    public async Task<Vb6BuildSource?> PrepareVb6BuildAsync(ProjectDefinition project, string program,
        Func<string, Task<bool>> buildSavedFiles, Action<string, bool> refused)
    {
        var own = project.AbsolutePath ?? throw new InvalidOperationException($"{project.Name} has no project file to build.");
        eventBus.Publish(new ApplyAllUnsavedChangesEvent());

        var unsaved = UnsavedMembers(project);
        var projectChanged = IsDirty(project);
        // Its bytes as they are, since the project can be changed while VB6 raises the number in its file.
        if (unsaved.Count == 0 && !projectChanged)
            return Vb6BuildSource.ProjectsOwn(own, KnownBytes(own));

        var folder = Path.GetDirectoryName(LocalPath.FullPath(own))!;
        var name = Vb6BuildSource.CopyPrefix + Guid.NewGuid().ToString("N");
        var copyFile = ConfinedPath.Join(folder, name + ".vbp")!;
        var copyFolder = ConfinedPath.Join(folder, name)!;

        // Each unsaved member's file is named after it, as a save names it, so a project from elsewhere picks the name, and
        // one that isn't a plain file name would land outside the folder (#5622).
        var going = new Dictionary<object, string>(ReferenceEqualityComparer.Instance);
        foreach (var member in unsaved)
        {
            if (ConfinedPath.Join(copyFolder, CopyFile(member)) is not { } path
                || going.Values.Contains(path, HostFilePath.Comparer))
            {
                Log.Warning("Not building {Project} with VB6: {Member}'s file would land outside its build folder", project.Name,
                    MemberName(member));
                refused($"{MemberName(member)}'s file would be written outside the folder the build reads its unsaved work from, so "
                    + "nothing was written", true);
                await windowManager.MessageBox(string.Format(localization.GetString("Str.Naming.Msg.NotAFileName"),
                    project.Name, "VB_Name", MemberName(member)), icon: MessageBoxIcon.Information);
                return null;
            }
            going[member] = path;
        }
        string? PathOf(object member) => going.GetValueOrDefault(member);

        // Judged from the copy as it would be written, so an unsaved change to the setting counts as VB6 would read it.
        if (AutoIncrements.IsMatch(RenderProjectFile(project, copyFile, PathOf)))
        {
            if (await BuildSavedFiles(project, unsaved, projectChanged, buildSavedFiles))
                return Vb6BuildSource.ProjectsOwn(own, KnownBytes(own));
            refused("building the saved files, without the unsaved changes, was declined", false);
            return null;
        }

        if (unsaved.Where(RefusesUnfaithful).ToList() is { Count: > 0 })
        {
            refused(Unfaithful(), true);
            await ReportRefusedSaves();
            return null;
        }

        if (!MayWriteCopy(project, own, copyFile, going, refused))
            return null;

        var said = false;
        try
        {
            return await WithSaveRefusals(() => Task.FromResult(WriteCopy(project, program, copyFile, copyFolder, going, PathOf)),
                refusing: (whyNot, boxOpen) =>
                {
                    said = true;
                    refused(whyNot, boxOpen);
                });
        }
        catch (Exception) when (said)
        {
            // A refusal a save has too, said as a save says it. No copy is left.
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The build's own failure report says it, in the provider's words, which the shell doesn't read here.
            Log.Warning(ex, "Not building {Project} with VB6: its unsaved work couldn't be written beside it", project.Name);
            throw;
        }
    }

    /// <summary>The forms and modules with work a build of their saved files would leave out: unsaved, or never saved.</summary>
    private List<object> UnsavedMembers(ProjectDefinition project) =>
    [
        // A UserControl's or PropertyPage's designer half is its module's file, so the module stands for it.
        .. project.Forms.Where(form => form.OwningModule is not { } module || DesignerPartOf(module) is null).Where(IsDirty),
        .. project.Modules.Where(IsDirty),
    ];

    private static string CopyFile(object member) => member switch
    {
        FormDefinition form => MemberFile(form),
        ModuleDefinition module => MemberFile(module),
        _ => throw new ArgumentException($"A VB6 build copies forms and modules, not a {member.GetType().Name}.", nameof(member)),
    };

    // AutoIncrementVer=1 with something unsaved: the saved files are built, as before, when the developer says so. Asked by
    // the caller, in the provider's words.
    private static async Task<bool> BuildSavedFiles(ProjectDefinition project, IReadOnlyList<object> unsaved, bool projectChanged,
        Func<string, Task<bool>> ask)
    {
        var names = unsaved.Select(member => Shown(MemberName(member))).ToList();
        if (projectChanged)
            names.Add(Shown(Path.GetFileName(project.AbsolutePath!)));
        Log.Information("{Project} increments its version at each build, so VB6 builds its saved files, leaving out {Unsaved}",
            project.Name, string.Join(", ", names));
        return await ask(string.Join(", ", names));
    }

    /// <summary>
    /// Whether the copy may be written, by the gates a save passes, with no question asked: nothing may lead off this computer
    /// (#5998, #6001, #6024), and nothing may land outside the project's folder, or outside its group's, without consent
    /// already given (#5920, #5983). The project's own file is judged for its group: the copy has a name of its own, which no
    /// consent ever names. A member's copy is always in the project's folder, so its own consent check can't fail while its
    /// folder is a new one. When one may not, the status bar says so, naming the developer's files.
    /// </summary>
    private bool MayWriteCopy(ProjectDefinition project, string own, string copyFile, Dictionary<object, string> going,
        Action<string, bool> refused)
    {
        // The copy has names of its own, so no link of the project is replaced by it.
        List<Destination> destinations = [.. going.Select(entry => new Destination(entry.Key, entry.Value)), new Destination(project, copyFile)];
        List<Destination> itsOwn = [new(project, own)];
        var notLocal = destinations.Where(destination => NotLocal(destination, destinations)).ToList();
        var outside = destinations.Where(destination => destination.Document is not ProjectDefinition
                && Unapproved(destination, destinations, (_, _) => false, out _).Count > 0).ToList();
        var projectOutside = Unapproved(itsOwn[0], itsOwn, (_, _) => false, out _).Count > 0;
        if (notLocal.Count == 0 && outside.Count == 0 && !projectOutside)
            return true;

        var (key, held) = notLocal.Count > 0
            ? ("Str.StatusBar.SaveOutside.NotLocal", notLocal)
            : ("Str.StatusBar.SaveOutside.NotSaved", projectOutside ? [.. outside, itsOwn[0]] : outside);
        var names = string.Join(", ", held.Select(destination => Shown(destination.Document is ProjectDefinition
            ? Path.GetFileName(own) : MemberName(destination.Document))));
        Log.Warning("Not building {Project} with VB6: its unsaved work would be written where a save may not write ({Files})",
            project.Name, names);
        refused($"its unsaved work ({names}) would be written where a save may not write, so nothing was written", false);
        eventBus.Publish(new StatusMessageEvent(string.Format(localization.GetString(key), names)));
        return false;
    }

    // Renders and encodes every file before writing any, then writes them, with nothing awaited. Not through a save's writers,
    // which repoint the document and record what they wrote as its baseline: the copy is no document's file. A copy of code
    // whose download mark is still to be kept carries the mark, as a save's file does (#7511).
    private Vb6BuildSource WriteCopy(ProjectDefinition project, string program, string copyFile, string copyFolder,
        Dictionary<object, string> going, Func<object, string?> pathOf)
    {
        List<Destination> destinations = [.. going.Select(entry => new Destination(entry.Key, entry.Value))];
        EnsureHeldOuterAxesUnchanged(destinations);
        EnsureQuotedTextCanBeSaved(destinations);
        var files = new List<(string Path, byte[] Bytes, Action<string>? KeepMark)>();
        var mapped = new List<(string Copy, string Own)>();
        foreach (var (member, path) in going)
        {
            var (document, rendered, encoding) = member switch
            {
                FormDefinition form => (form.Name, RenderForm(form, path), form.TextEncoding),
                ModuleDefinition module => (module.Name, RenderModule(module, path), module.TextEncoding),
                _ => throw new ArgumentException($"A VB6 build copies forms and modules, not a {member.GetType().Name}."),
            };
            var text = Requalified(member, path, rendered.Text);
            if (rendered.Companion is { Length: > 0 } companion && CompanionPathOf(project, path) is { } companionPath)
                files.Add((companionPath, companion, null));
            files.Add((path, Vb6TextFile.EncodeDocument(document, text, encoding), KeepMark(MemberPath(member), member, path)));
            if (MemberPath(member) is { } ownPath)
                mapped.Add((path, ownPath));
        }
        var projectText = NamesItsProgram(program, RenderProjectFile(project, copyFile, pathOf));
        files.Add((copyFile, Vb6TextFile.EncodeDocument(project.Name, projectText, project.TextEncoding),
            KeepMark(project.AbsolutePath, null, copyFile)));

        // A fresh name, so nothing is there; one that is was put there by something else, and isn't written over.
        if (Path.Exists(copyFile) || Path.Exists(copyFolder))
            throw new IOException($"{Path.GetFileName(copyFile)} is already in {Path.GetDirectoryName(copyFile)}.");
        Vb6BuildSource.Sweep(Path.GetDirectoryName(copyFile)!, LeftCopyAge);

        var source = Vb6BuildSource.Copy(project.AbsolutePath!, copyFile, copyFolder, mapped);
        try
        {
            // A change to the project alone copies no member, so needs no folder.
            if (going.Count > 0)
            {
                Directory.CreateDirectory(copyFolder);
                Hide(copyFolder);
            }
            foreach (var (path, bytes, keepMark) in files)
                AtomicFileWriter.WriteAllBytes(path, bytes, keepMark);
            Hide(copyFile);
        }
        catch
        {
            source.Dispose();
            throw;
        }
        Log.Information("Building {Project} with VB6 from {Copy}, which holds its unsaved work", project.Name, copyFile);
        return source;
    }

    private static void Hide(string path)
    {
        if (OperatingSystem.IsWindows())
            File.SetAttributes(path, File.GetAttributes(path) | FileAttributes.Hidden);
    }

    /// <summary>
    /// The member's text with the attribute qualifiers a save of it would write (#273 task 4.4), which VB6's own File > Make
    /// builds with (measured on #749, 2026-11-22). Applied to the code at the end of the rendered text, so the member, its
    /// buffer and its header stay as they are. A save gates the rewrite on the member being unsaved, which every copied one
    /// is.
    /// </summary>
    private string Requalified(object member, string path, string rendered)
    {
        var (owner, code) = member switch
        {
            FormDefinition form => (form.Owner, form.Code),
            ModuleDefinition module => (module.Owner, module.Code),
            _ => throw new ArgumentException($"A VB6 build copies forms and modules, not a {member.GetType().Name}."),
        };
        var prefix = member is FormDefinition f ? FormatOf(owner).CodePrefix(f) : FormatOf(owner).CodePrefix((ModuleDefinition)member);
        if (RewrittenQualifiers(member, MemberPath(member) ?? path, ownCommand: false, prefix, code, rewrites: null) is not { } requalified)
            return rendered;
        if (code.Length > 0 && rendered.EndsWith(code, StringComparison.Ordinal))
            return rendered[..^code.Length] + requalified;
        Log.Warning("{Member}'s rendered file doesn't end with its code, so its build copy keeps the qualifiers as they are",
            MemberName(member));
        return rendered;
    }

    /// <summary>
    /// <paramref name="text"/>, the copy's project file, naming <paramref name="program"/>, the program the project's own file
    /// would build, as the type's maker answers it. With no <c>ExeName32</c>, <c>vb6.exe</c> names the program after the project
    /// file (measured, oracle PR #6650), which for the copy would be <c>.hexide-vb6build-…exe</c>. So the copy names it. Its
    /// <c>Path32</c> goes, as VB6 ignores one with no <c>ExeName32</c>. A project with <c>ExeName32</c> is left as it is. A VB6
    /// rule in the shell, to move behind the type's toolchain (#6681).
    /// </summary>
    private static string NamesItsProgram(string program, string text)
    {
        if (ProgramNameLine.IsMatch(text))
            return text;
        var line = $"ExeName32=\"{Path.GetFileName(program)}\"\r\n";
        text = ProgramLines.Replace(text, "");
        // In the top section, before the first named one.
        var section = Regex.Match(text, @"^[\t ]*\[", RegexOptions.Multiline);
        return section.Success ? text.Insert(section.Index, line) : text + (text.EndsWith('\n') ? "" : "\r\n") + line;
    }
}
