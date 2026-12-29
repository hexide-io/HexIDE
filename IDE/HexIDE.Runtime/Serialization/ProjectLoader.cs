using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using HexIDE.IDE;
using HexIDE.IO;
using HexIDE.Projects;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using Serilog;

namespace HexIDE.Runtime.Serialization;

/// <summary>
/// Reads a <c>.vbp</c> and every member it names into a <see cref="ProjectDefinition"/>: its UserControls, forms, standard
/// and class modules, property pages and carried documents, its startup object and its references. One loader for both
/// hosts that start from a project file (#1062): the IDE's open, which keeps its own record of what it read through
/// <see cref="FileRead"/>, and the Standalone host a made program runs in, which used to read only the forms and add none
/// of them to the project it ran.
/// </summary>
/// <remarks>
/// A member that fails to load costs only itself: the error goes to the sink, and the member's line is kept in
/// <see cref="ProjectDefinition.PreservedItemLines"/>, so a save writes it back rather than dropping it from the project.
/// </remarks>
public sealed partial class ProjectLoader
{
    /// <summary>The code page a file without a byte-order mark is read in.</summary>
    public Vb6TextEncoding HostAnsi { get; init; } = Vb6TextEncoding.Source;

    /// <summary>
    /// For a program that runs, and never saves what it has read: the package's project file says which code page each form's companion is in (#9127). The IDE doesn't look at that, since it's nothing
    /// a project it opens should say.
    /// </summary>
    public bool IsForRun { get; init; }

    private Vb6TextEncoding? CompanionPage(SerializedProject project, string member) => IsForRun ? ProjectEncodingRecords.ReadCompanion(project.ExtensionTail, member) : null;

    /// <summary>Each member file read, and each companion binary, with its bytes as they were on disk. Not the project file.</summary>
    public Action<string, byte[]>? FileRead { get; init; }

    /// <summary>Whether a member file, or a companion binary, exists; for tests, which record what is asked (#5920).</summary>
    internal Func<string, bool> FileExists { get; init; } = File.Exists;

    /// <summary>The local mapping for a drive root, never a member path (#5896).</summary>
    internal Func<string, DriveType> DriveTypeOf { get; init; } = root => new DriveInfo(root).DriveType;

    /// <summary>What a load produced.</summary>
    /// <param name="Project">The project, with every member that loaded.</param>
    /// <param name="Serialized">The project file as it was read, for what a caller reports beyond the project itself.</param>
    /// <param name="ReadByteForByte">
    /// The files the host's code page couldn't decode, which were read byte for byte instead: the project file by its name,
    /// a member by its path as the project file gives it.
    /// </param>
    /// <param name="ProjectFileBytes">The project file's bytes, read from disk or encoded from proposed text.</param>
    public sealed record Result(ProjectDefinition Project, SerializedProject Serialized, IReadOnlyList<string> ReadByteForByte,
        byte[] ProjectFileBytes)
    {
        /// <summary>The User Document paths skipped while reading the project file.</summary>
        public IReadOnlyList<string> SkippedUserDocumentPaths => Serialized.SkippedUserDocumentPaths;
    }

    /// <summary>Load the project at <paramref name="projectPath"/>. Errors short of an unreadable project file go to the sink.</summary>
    /// <exception cref="UnreadableProjectFileException">The file holds no project, or git's marks of an unfinished merge.</exception>
    public async Task<Result> LoadAsync(string projectPath, IDeserializeErrorSink errorSink)
    {
        var (projectText, projectBytes, projectEncoding, projectByteForByte) = await Vb6TextFile.ReadDocumentAsync(projectPath, null, HostAnsi);
        return await LoadContentAsync(projectPath, projectText, projectBytes, projectEncoding, projectByteForByte, errorSink);
    }

    /// <summary>
    /// Reads proposed project text without writing it. Members still resolve relative to the project's real path.
    /// Text that cannot be saved in the project's encoding is refused before any member is read (#3915).
    /// </summary>
    public Task<Result> LoadTextAsync(string projectPath, string text, Vb6TextEncoding encoding, IDeserializeErrorSink errorSink)
    {
        var bytes = Vb6TextFile.EncodeDocument(projectPath, text, encoding);
        return LoadContentAsync(projectPath, text, bytes, encoding, false, errorSink);
    }

    private async Task<Result> LoadContentAsync(string projectPath, string projectText, byte[] projectBytes,
        Vb6TextEncoding projectEncoding, bool projectByteForByte, IDeserializeErrorSink errorSink)
    {
        var projectDeserializer = new ProjectDeserializer();
        var formDeserializer = new FormDeserializer(new UserControlExpansion());
        var readByteForByte = new List<string>();
        var projectDir = Path.GetDirectoryName(projectPath)!;

        if (projectByteForByte)
            readByteForByte.Add(Path.GetFileName(projectPath));
        var serializedProject = projectDeserializer.Deserialize(projectText, errorSink);
        // Before any member is read. An empty file, or one of anything else, would open as an empty project, and one with git's
        // marks as a mixture of both sides, and the next save would hide it (#8508).
        if (serializedProject.MergeMarkAtLine is not null || serializedProject.KnownLineKeys.Count == 0)
            throw new UnreadableProjectFileException(projectPath, serializedProject.MergeMarkAtLine);

        var project = new ProjectDefinition(serializedProject.ProjectType, serializedProject.Name ?? "Project1");
        project.AbsolutePath = projectPath;
        project.Description = serializedProject.Description ?? "";
        project.ItemLinesDirectory = projectDir;
        project.TextEncoding = projectEncoding;

        // Pass 1: .ctl files — load UserControls first so FormParts are available when building the registry
        await LoadUserControls(project, serializedProject, projectDir, errorSink, readByteForByte, formDeserializer);

        var userControlRegistry = BuildUserControlRegistry(project);

        // Pass 2: .frm files — load forms using the UC registry
        for (var index = 0; index < serializedProject.RelativeFormPaths.Count; index++)
        {
            var formPath = serializedProject.RelativeFormPaths[index];
            var formAbsolutePath = Vb6ProjectPaths.ResolveMemberPath(projectDir, formPath);

            try
            {
                if (formAbsolutePath is not null && Refused(project, formPath, formAbsolutePath, projectDir, errorSink))
                {
                    project.PreserveItemLine($"{SerializedProject.FormKey}={formPath}", serializedProject.FormLineSlots[index]);
                    continue;
                }
                if (formAbsolutePath is null || !FileExists(formAbsolutePath))
                {
                    errorSink.LogError("Str.ProjectLoad.MemberNotFound", "Project file not found: {0}", formPath);
                    // Preserve the Form= line so the missing node survives an open->save round-trip
                    // (mirrors modules, whose lines are kept when their files are absent). Not loaded into
                    // the model — Project Explorer shows the preserved entry with a missing-file marker.
                    project.PreserveItemLine($"{SerializedProject.FormKey}={formPath}", serializedProject.FormLineSlots[index]);
                    continue;
                }

                // Form text before companion: the .frm's cited offsets partition the .frx.
                var (formSource, _, formEncoding, formByteForByte) = await ReadSourceAsync(formAbsolutePath, ProjectEncodingRecords.Read(serializedProject.ExtensionTail, formPath));

                var frxBlobs = await LoadCompanionBlobs(formAbsolutePath, projectDir, errorSink, formSource);
                var form = formDeserializer.Deserialize(project, formSource, errorSink, frxBlobs, userControlRegistry,
                    normalizeTabIndexes: true, companionEncoding: CompanionPage(serializedProject, formPath) ?? FormDeserializer.CompanionTextEncoding(formEncoding, formByteForByte));
                if (form != null)
                {
                    form.AbsolutePath = formAbsolutePath;
                    LoadedMemberPaths.Remember(form, formPath, formAbsolutePath, projectDir);
                    form.TextEncoding = formEncoding;
                    form.ReadByteForByte = formByteForByte;
                    project.AddForm(form);
                    if (formByteForByte)
                        readByteForByte.Add(formPath);
                }
                else
                {
                    errorSink.LogError("Str.ProjectLoad.FormFailed", "Failed to load form {0}", formPath);
                    project.PreserveItemLine($"{SerializedProject.FormKey}={formPath}", serializedProject.FormLineSlots[index]);
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Failed to load form {FormPath}", formPath);
                if (ex is NotARegularFileException)
                    errorSink.LogError("Str.ProjectLoad.NotARegularFile", "{0} wasn't opened, because it isn't an ordinary file: it's a device, a pipe or the like.", formPath);
                else
                    errorSink.LogError("Str.ProjectLoad.FormFailedWithReason", "Failed to load form {0}: {1}", formPath, ex.Message);
                // Kept, as a missing form's line is: see the module passes.
                project.PreserveItemLine($"{SerializedProject.FormKey}={formPath}", serializedProject.FormLineSlots[index]);
            }
        }

        // Pass 4: related documents — files the project carries but does not compile.
        //
        // Note what this pass does NOT do: read the file. A related document's content belongs to the
        // editor that opens it, not to project load. Reading here would mean loading every README and
        // spec in a project on open, and — worse — would hand a text buffer to machinery built for VB6
        // source, which is precisely how a non-code file ends up with an Attribute header written into it.
        for (var index = 0; index < serializedProject.RelativeRelatedDocPaths.Count; index++)
        {
            var (docName, docPath, originalItemLine) = serializedProject.RelativeRelatedDocPaths[index];
            try
            {
                var absolute = Vb6ProjectPaths.ResolveMemberPath(projectDir, docPath);
                if (absolute is null)
                {
                    errorSink.LogError("Str.ProjectLoad.MemberNotFound", "Project file not found: {0}", docPath);
                    project.PreserveItemLine(originalItemLine ?? $"{SerializedProject.RelatedDocKey}={docPath}",
                        serializedProject.RelatedDocumentLineSlots[index]);
                    continue;
                }
                if (Refused(project, docPath, absolute, projectDir, errorSink))
                {
                    project.PreserveItemLine(originalItemLine ?? $"{SerializedProject.RelatedDocKey}={docPath}",
                        serializedProject.RelatedDocumentLineSlots[index]);
                    continue;
                }
                var document = new RelatedDocumentDefinition(project, docName, absolute, originalItemLine)
                {
                    OriginalItemSlot = originalItemLine is null ? null : serializedProject.RelatedDocumentLineSlots[index],
                };
                LoadedMemberPaths.Remember(document, docPath, absolute, projectDir);
                project.AddRelatedDocument(document);
            }
            catch (Exception ex)
            {
                // A malformed path costs one entry, never the project load.
                Log.Error(ex, "Failed to load related document {DocPath}", docPath);
            }
        }

        // Pass 3: remaining modules (.bas, .cls, .pag) — UserControls already loaded in pass 1
        for (var index = 0; index < serializedProject.RelativeModulePaths.Count; index++)
        {
            var (moduleName, modulePath, moduleKind) = serializedProject.RelativeModulePaths[index];
            if (moduleKind == ModuleKind.UserControl)
                continue;

            try
            {
                var moduleAbsolutePath = Vb6ProjectPaths.ResolveMemberPath(projectDir, modulePath);
                if (moduleAbsolutePath is not null && Refused(project, modulePath, moduleAbsolutePath, projectDir, errorSink))
                {
                    project.PreserveItemLine(ItemLineFor(moduleKind, moduleName, modulePath), serializedProject.ModuleLineSlots[index]);
                    continue;
                }
                if (moduleAbsolutePath is null || !FileExists(moduleAbsolutePath))
                {
                    errorSink.LogError("Str.ProjectLoad.MemberNotFound", "Project file not found: {0}", modulePath);
                    project.PreserveItemLine(ItemLineFor(moduleKind, moduleName, modulePath), serializedProject.ModuleLineSlots[index]);
                    continue;
                }
                var module = new ModuleDefinition(project, moduleName, moduleKind);
                module.AbsolutePath = moduleAbsolutePath;
                LoadedMemberPaths.Remember(module, modulePath, moduleAbsolutePath, projectDir);
                var (moduleSource, _, moduleEncoding, moduleByteForByte) = await ReadSourceAsync(moduleAbsolutePath, ProjectEncodingRecords.Read(serializedProject.ExtensionTail, modulePath));
                module.TextEncoding = moduleEncoding;
                module.ReadByteForByte = moduleByteForByte;
                // .bas/.cls: strip the VB6 header so Code is the body only (no-op for .pag/.ctl).
                int[]? lineMap = null;
                var oldHeaderLines = 0;
                var designerAsModule = ModuleFileFormat.HandlesHeader(moduleKind) && ModuleFileFormat.IsDesignerFile(moduleSource);
                var (preservedHeader, moduleBody) = designerAsModule ? ("", moduleSource)
                    : ModuleFileFormat.SplitHeader(moduleSource, moduleKind, out lineMap, out oldHeaderLines);
                if (designerAsModule)
                    module.MarkUnfaithfulToSave(UnfaithfulSaveCause.DesignerFileAsModule,
                        $"'{project.Name}' listed '{moduleAbsolutePath}' as a code module, but it is a designer file.");
                module.LoadedLineMap = lineMap;
                module.LoadedOldHeaderLines = oldHeaderLines;

                module.RecordOriginalHeader(preservedHeader);

                module.UpdateCode(moduleBody);
                if (moduleKind == ModuleKind.PropertyPage)
                {
                    var pgxBlobs = await LoadCompanionBlobs(moduleAbsolutePath, projectDir, errorSink, moduleSource);
                    var formPart = formDeserializer.Deserialize(project, moduleSource, errorSink, pgxBlobs, extraComponents: null,
                        normalizeTabIndexes: true, companionEncoding: CompanionPage(serializedProject, modulePath) ?? FormDeserializer.CompanionTextEncoding(moduleEncoding, moduleByteForByte));
                    if (formPart != null)
                    {
                        formPart.AbsolutePath = moduleAbsolutePath;
                        module.UpdateFormPart(formPart);
                        TakeDesignerName(module, formPart);
                        // StripHeader above is a no-op for .pag, so Code still holds the whole file —
                        // replace it with the body only or the next save writes the header twice.
                        module.UpdateCode(formPart.Code);
                    }
                }
                project.AddModule(module);
                // Only once it has joined: a notice that the file will save back unchanged is untrue of a
                // member that then failed to load.
                if (moduleByteForByte)
                    readByteForByte.Add(modulePath);
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Failed to load module {ModulePath}", modulePath);
                if (ex is NotARegularFileException)
                    errorSink.LogError("Str.ProjectLoad.NotARegularFile", "{0} wasn't opened, because it isn't an ordinary file: it's a device, a pipe or the like.", modulePath);
                else
                    errorSink.LogError("Str.ProjectLoad.ModuleFailed", "Failed to load module {0}: {1}", modulePath, ex.Message);
                // Kept, as a missing file's line is. Not loaded, so a save cannot write its file; dropping the
                // line would have the next Save Project remove the member from the project instead.
                project.PreserveItemLine(ItemLineFor(moduleKind, moduleName, modulePath), serializedProject.ModuleLineSlots[index]);
            }
        }

        // Decide after every member has loaded: a later module can collide too. For the collision left
        // unmeasured in #3774, VB6 SP6's IDE keeps the .vbp name and drops the .bas code (oracle PR #6651).
        // HexIDE keeps the project-line name and the code by design, without choosing a winner by load order.
        var names = project.Modules.Select(m => (Module: m, Original: m.Name,
            Loaded: ModuleFileFormat.HandlesHeader(m.Kind)
                ? ModuleFileFormat.ModuleNameFor(m.Name,
                    m.UnfaithfulSaveCauses.HasFlag(UnfaithfulSaveCause.DesignerFileAsModule) ? m.Code : m.OriginalHeader) : m.Name)).ToArray();
        foreach (var item in names)
        {
            // VB6 SP6's IDE keeps a legal project-line name when the .bas header name is illegal (oracle PR #6651).
            if (item.Module.Kind == ModuleKind.StandardModule && !ProjectNaming.IsValidName(item.Loaded) &&
                ProjectNaming.IsValidName(item.Original))
                continue;
            if (names.Any(other => other.Module != item.Module &&
                    (string.Equals(other.Original, item.Loaded, StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(other.Loaded, item.Loaded, StringComparison.OrdinalIgnoreCase))) ||
                project.Forms.Any(f => string.Equals(f.Name, item.Loaded, StringComparison.OrdinalIgnoreCase)))
                continue;
            if (!string.Equals(item.Original, item.Loaded, StringComparison.OrdinalIgnoreCase))
                item.Module.ProjectLineName = item.Original;
            item.Module.Name = item.Loaded;
        }

        // Always retain the startup form NAME so Startup= survives round-trip even when its .frm was
        // missing and no FormDefinition was created (the live StartupForm, if found, takes precedence).
        project.StartupFormName = serializedProject.StartupFormName;
        // `Startup="Sub Main"` names a procedure, not a form — the ordinary shape of a code-only Standard
        // EXE. Read before the form lookup, which would otherwise find nothing and leave the project with
        // no startup at all: the .vbp round-tripped, and F5 refused.
        if (string.Equals(serializedProject.StartupFormName, SerializedProject.SubMainStartup,
                StringComparison.OrdinalIgnoreCase))
            project.StartsAtSubMain = true;
        else
        {
            if (serializedProject.StartupFormName != null)
                project.StartupForm = project.Forms.FirstOrDefault(x =>
                    string.Equals(x.Name, serializedProject.StartupFormName, StringComparison.OrdinalIgnoreCase));
            if (project.StartupForm is null && ImpliesSubMain(project))
                project.SubMainIsImplied = true;
        }

        foreach (var reference in serializedProject.References)
            project.AddReference(reference);
        project.ReferencesRead = true;

        project.UnknownPreSectionLines.AddRange(serializedProject.UnknownPreSectionLines);
        project.KnownLineKeys.AddRange(serializedProject.KnownLineKeys);
        for (var i = 0; i < serializedProject.PreservedItemLines.Count; i++)
            project.PreserveItemLine(serializedProject.PreservedItemLines[i], serializedProject.PreservedItemLineSlots[i]);
        project.ExtensionTail = serializedProject.ExtensionTail;
        project.VbaBitness = ProjectEncodingRecords.ReadBitness(serializedProject.ExtensionTail);

        return new Result(project, serializedProject, readByteForByte, projectBytes);
    }

    // With no startup form to start, VB6 starts at Sub Main (measured, #8012): a Startup= line that names nothing in the project,
    // "(None)" and an empty one included, or no line and no form. The caller has found any form there is.
    private static bool ImpliesSubMain(ProjectDefinition project)
    {
        var measured = project.ProjectType switch
        {
            VBProjectType.EXE => true,
            // "(None)" is an ActiveX EXE's own way to say that nothing runs when it starts. VB6 wasn't measured with it.
            VBProjectType.OleExe => !string.Equals(project.StartupFormName, "(None)", StringComparison.OrdinalIgnoreCase),
            _ => false
        };
        // A form that didn't load may be the one that starts.
        return measured
            && !project.PreservedItemLines.Any(line => line.StartsWith($"{SerializedProject.FormKey}=", StringComparison.OrdinalIgnoreCase))
            // Whether it can start is for the run to say, as it does for a chosen one.
            && project.Modules.Any(module => module.Kind == ModuleKind.StandardModule && SubMain().IsMatch(module.Code));
    }

    [GeneratedRegex(@"^[ \t]*(?:(?:Public|Private|Friend|Static)[ \t]+)*Sub[ \t]+Main(?!\w)", RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex SubMain();

    private sealed record UserControlFile(int Index, ModuleDefinition Module, string TypeName, string Source,
        FormDeserializer.ParsedForm? Parsed, IReadOnlyDictionary<int, byte[]>? Companion, bool ByteForByte);

    private async Task LoadUserControls(ProjectDefinition project, SerializedProject serializedProject, string projectDir,
        IDeserializeErrorSink errorSink, List<string> readByteForByte, FormDeserializer formDeserializer)
    {
        var files = new List<UserControlFile>();
        var byType = new Dictionary<string, UserControlFile>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < serializedProject.RelativeModulePaths.Count; index++)
        {
            var (moduleName, modulePath, moduleKind) = serializedProject.RelativeModulePaths[index];
            if (moduleKind != ModuleKind.UserControl)
                continue;

            try
            {
                var moduleAbsolutePath = Vb6ProjectPaths.ResolveMemberPath(projectDir, modulePath);
                if (moduleAbsolutePath is not null && Refused(project, modulePath, moduleAbsolutePath, projectDir, errorSink))
                {
                    project.PreserveItemLine(ItemLineFor(moduleKind, moduleName, modulePath), serializedProject.ModuleLineSlots[index]);
                    continue;
                }
                if (moduleAbsolutePath is null || !FileExists(moduleAbsolutePath))
                {
                    errorSink.LogError("Str.ProjectLoad.MemberNotFound", "Project file not found: {0}", modulePath);
                    project.PreserveItemLine(ItemLineFor(moduleKind, moduleName, modulePath), serializedProject.ModuleLineSlots[index]);
                    continue;
                }
                var module = new ModuleDefinition(project, moduleName, moduleKind);
                module.AbsolutePath = moduleAbsolutePath;
                LoadedMemberPaths.Remember(module, modulePath, moduleAbsolutePath, projectDir);
                var (moduleSource, _, moduleEncoding, moduleByteForByte) = await ReadSourceAsync(moduleAbsolutePath, ProjectEncodingRecords.Read(serializedProject.ExtensionTail, modulePath));
                module.TextEncoding = moduleEncoding;
                module.ReadByteForByte = moduleByteForByte;
                var ctxBlobs = await LoadCompanionBlobs(moduleAbsolutePath, projectDir, errorSink, moduleSource);
                var parsed = FormDeserializer.Parse(moduleSource, errorSink);
                var typeName = $"{project.Name}.{parsed?.Root.Name ?? module.Name}";
                var file = new UserControlFile(index, module, typeName, moduleSource, parsed, ctxBlobs, moduleByteForByte);
                files.Add(file);
                if (parsed is not null)
                    byType[typeName] = file;
            }
            catch (Exception ex)
            {
                KeepFailedModule(index, ex);
            }
        }

        // Read each definition on demand, keeping an explicit stack for chains chosen by the file.
        // A dependency already being read has no class in the registry yet, so its placement is carried.
        var registry = new Dictionary<string, ComponentBaseClass>(StringComparer.OrdinalIgnoreCase);
        var started = new HashSet<int>();
        var loaded = new HashSet<int>();
        var pending = new Stack<(UserControlFile File, bool Build)>();
        foreach (var file in files)
        {
            pending.Push((file, false));
            while (pending.TryPop(out var item))
            {
                var member = item.File;
                if (item.Build)
                {
                    Build(member);
                    continue;
                }
                if (!started.Add(member.Index))
                    continue;

                pending.Push((member, true));
                if (member.Parsed is { RootType: "VB.UserControl" } parsed)
                    foreach (var dependency in FormDeserializer.PlacedProjectControlTypes(parsed, byType.ContainsKey).Reverse())
                        pending.Push((byType[dependency], false));
            }
        }

        // The project model and its writer still see the .vbp's order.
        foreach (var file in files)
        {
            if (!loaded.Contains(file.Index))
                continue;
            project.AddModule(file.Module);
            // Only once it has joined: a notice that the file will save back unchanged is untrue of a
            // member that then failed to load.
            if (file.ByteForByte)
                readByteForByte.Add(serializedProject.RelativeModulePaths[file.Index].Path);
        }

        void Build(UserControlFile file)
        {
            var module = file.Module;
            try
            {
                var formPart = file.Parsed is { } parsed
                    ? formDeserializer.Deserialize(project, parsed, file.Source, errorSink, file.Companion,
                        parsed.RootType == "VB.UserControl" ? registry : null,
                        companionEncoding: CompanionPage(serializedProject, serializedProject.RelativeModulePaths[file.Index].Path)
                            ?? FormDeserializer.CompanionTextEncoding(module.TextEncoding, file.ByteForByte))
                    : null;
                if (formPart != null)
                {
                    formPart.AbsolutePath = module.AbsolutePath;
                    module.UpdateFormPart(formPart);
                    TakeDesignerName(module, formPart);
                    // Body only. FormSerializer regenerates the Begin..End header and then appends Code
                    // verbatim, so storing the whole file here emits the header twice on every save.
                    module.UpdateCode(formPart.Code);
                }
                else
                {
                    // Unparseable .ctl: keep it verbatim so a save round-trips it unchanged (SaveModule
                    // falls through to the header-less branch when FormPart is null).
                    module.UpdateCode(file.Source);
                }
                if (formPart is not null && ReferenceEquals(byType[file.TypeName], file))
                    registry[file.TypeName] = UserControlComponentClass.ForModule(file.TypeName, formPart, registry);
                loaded.Add(file.Index);
            }
            catch (Exception ex)
            {
                KeepFailedModule(file.Index, ex);
            }
        }

        void KeepFailedModule(int index, Exception ex)
        {
            var (moduleName, modulePath, moduleKind) = serializedProject.RelativeModulePaths[index];
            Log.Error(ex, "Failed to load module {ModulePath}", modulePath);
            if (ex is NotARegularFileException)
                errorSink.LogError("Str.ProjectLoad.NotARegularFile", "{0} wasn't opened, because it isn't an ordinary file: it's a device, a pipe or the like.", modulePath);
            else
                errorSink.LogError("Str.ProjectLoad.ModuleFailed", "Failed to load module {0}: {1}", modulePath, ex.Message);
            // Kept, as a missing file's line is. Not loaded, so a save cannot write its file; dropping the
            // line would have the next Save Project remove the member from the project instead.
            project.PreserveItemLine(ItemLineFor(moduleKind, moduleName, modulePath), serializedProject.ModuleLineSlots[index]);
        }
    }

    private async Task<(string Text, byte[] Bytes, Vb6TextEncoding Encoding, bool ByteForByte)> ReadSourceAsync(string path, Vb6TextEncoding? recorded)
    {
        var read = await Vb6TextFile.ReadDocumentAsync(path, null, HostAnsi, recorded);
        FileRead?.Invoke(path, read.Bytes);
        return read;
    }

    /// <summary>
    /// Whether a member path the project file names is refused, before anything touches it (#5920): it names another
    /// computer, a device or a file stream, or resolves through a link somewhere not local, unless it is on the network
    /// share the project itself was opened from (<see cref="HexIDE.IO.ProjectPathReach.MayOpen"/>). A downloaded project
    /// chooses these paths, and even asking whether a network path exists has Windows connect to the host, offering it
    /// the signed-in account's credentials. The caller keeps the member's line, as it does a missing file's.
    /// </summary>
    // A refusal is recorded on the project too, as written, for the code-trust question a language server waits on (#7484).
    private bool Refused(ProjectDefinition project, string written, string joined, string projectDir, IDeserializeErrorSink errorSink)
    {
        if (MayOpenMember(written, joined, projectDir, DriveTypeOf))
            return false;
        errorSink.LogError("Str.ProjectLoad.MemberRefused",
            "Not opened, because it names another computer, a device or a file stream: {0}", written);
        var refused = RefusedPath.Of(written, joined);
        project.RecordRefusedMember(refused.Written, refused.Where);
        return true;
    }

    /// <summary>
    /// The host path a member path the project file wrote resolves to, or null when it can't resolve on this host
    /// (<see cref="Vb6ProjectPaths.ResolveMemberPath"/>, #5896). For a reader outside the load, such as the runner's
    /// check, so it resolves members as the load does.
    /// </summary>
    internal static string? ResolveMember(string projectDir, string written) =>
        Vb6ProjectPaths.ResolveMemberPath(projectDir, written);

    /// <summary>
    /// Whether a resolved member may be opened: not on a network drive other than the project's own (#5896), and passed by
    /// <see cref="HexIDE.IO.ProjectPathReach.MayOpen"/> (#5920). The drive is checked first, since MayOpen reads each
    /// component's attributes while it looks for links. Shared by the load and the runner's check.
    /// </summary>
    internal static bool MayOpenMember(string written, string resolved, string projectDir, Func<string, DriveType> driveType) =>
        !Vb6ProjectPaths.IsOtherNetworkDrive(resolved, projectDir, driveType)
        && HexIDE.IO.ProjectPathReach.MayOpen(written, HexIDE.IO.LocalPath.FullPath(resolved), projectDir);

    /// <summary>
    /// Read the companion binary resource file (.frx / .ctx / .pgx) beside a .frm / .ctl / .pag, if present.
    /// Always route companion reads through here — hardcoding ".frx" silently drops UserControl and
    /// PropertyPage resources, and the save path then deletes the companion it never read.
    /// </summary>
    /// <remarks>
    /// The companion's name follows its member's, but the file can be a link, and one to a share has Windows connect to the
    /// host as it's read, offering the signed-in account's credentials (#5946). So a companion that resolves neither
    /// somewhere local nor on the share the project was opened from is not read: the load says so, and a form citing records
    /// in it can't be saved, as with any missing companion.
    /// </remarks>
    private async Task<IReadOnlyDictionary<int, byte[]>?> LoadCompanionBlobs(string sourceFilePath, string projectDir,
        IDeserializeErrorSink errorSink, string? citingSource = null)
    {
        var companionPath = Path.ChangeExtension(sourceFilePath, CompanionBinaryExtension(sourceFilePath));
        if (!HexIDE.IO.ProjectPathReach.MayRead(HexIDE.IO.LocalPath.FullPath(companionPath), projectDir))
        {
            errorSink.LogError("Str.ProjectLoad.CompanionRefused",
                "Not read, because it leads to another computer: {0}", Path.GetFileName(companionPath));
            return null;
        }
        if (!FileExists(companionPath))
            return null;

        if (RegularFileCheck.IsKnownIrregular(companionPath))
        {
            Log.Warning("Companion {CompanionPath} was not read because it is not a regular file", companionPath);
            return null;
        }
        var bytes = await File.ReadAllBytesAsync(companionPath);
        FileRead?.Invoke(companionPath, bytes);
        return citingSource is null
            ? FrxDeserializer.Read(bytes)
            : FrxDeserializer.Read(bytes, citingSource);
    }

    /// <summary>The companion binary's extension for a designer file: .ctx for a .ctl, .pgx for a .pag, .frx otherwise.</summary>
    public static string CompanionBinaryExtension(string sourceFilePath) =>
        Path.GetExtension(sourceFilePath).ToLowerInvariant() switch
        {
            ".ctl" => ".ctx",
            ".pag" => ".pgx",
            _ => ".frx"
        };

    /// <summary>
    /// The project-file line for a member, as kept when it fails to load so a save writes it back rather than dropping
    /// it. In the shape VB6 requires for each kind: <c>Name; File</c> for a module or class, the bare path
    /// for the designer kinds (see <see cref="ProjectSerializer"/>).
    /// </summary>
    public static string ItemLineFor(ModuleKind kind, string name, string relativePath) => kind switch
    {
        ModuleKind.ClassModule  => $"{SerializedProject.ClassKey}={name}; {relativePath}",
        ModuleKind.UserControl  => $"{SerializedProject.UserControlKey}={relativePath}",
        ModuleKind.PropertyPage => $"{SerializedProject.PropertyPageKey}={relativePath}",
        _                       => $"{SerializedProject.ModuleKey}={name}; {relativePath}",
    };

    /// <summary>Each UserControl of the project as a component its forms can place, keyed by its project-qualified type name.</summary>
    /// <summary>
    /// Names a UserControl or PropertyPage by its designer block's <c>Begin</c> line, as VB6 does, whatever its file
    /// or its <c>Attribute VB_Name</c> says (#1411).
    /// </summary>
    /// <remarks>
    /// Measured with <c>vb6.exe /make</c>. With <c>Gauge.ctl</c> holding <c>Begin VB.UserControl ctlDial</c>, a form's
    /// <c>Begin probe.ctlDial</c> builds, and <c>Begin probe.Gauge</c> fails: "Class probe.Gauge of control uc1 was not
    /// a loaded control class". With <c>Dial.ctl</c> holding <c>Begin VB.UserControl ucBegin</c> and
    /// <c>VB_Name = "Gauge"</c>, only <c>probe.ucBegin</c> builds. The project file's bare-path line gives no name, so
    /// the file's was all HexIDE had, and a form naming the control as VB6 does found no class.
    /// </remarks>
    private static void TakeDesignerName(ModuleDefinition module, FormDefinition formPart)
    {
        if (formPart.Name is { Length: > 0 } name && !string.Equals(module.Name, name, StringComparison.Ordinal))
            module.Name = name;
    }

    public static IReadOnlyDictionary<string, ComponentBaseClass> BuildUserControlRegistry(ProjectDefinition project)
    {
        var projectName = project.Name;
        var dict = new Dictionary<string, ComponentBaseClass>(StringComparer.OrdinalIgnoreCase);
        foreach (var module in project.Modules)
        {
            if (module.Kind != ModuleKind.UserControl)
                continue;
            var typeName = $"{projectName}.{module.Name}";
            if (module.FormPart != null)
                dict[typeName] = UserControlComponentClass.ForModule(typeName, module.FormPart, dict);
            else
                dict[typeName] = PlaceholderComponentClass.ForType(typeName);
        }
        return dict;
    }
}
