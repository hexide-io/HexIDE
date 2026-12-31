using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using HexIDE.IDE;
using HexIDE.IO;
using HexIDE.Runtime.ProjectElements;
using Path = System.IO.Path;

namespace HexIDE.Runtime.Serialization;

public class ProjectSerializer
{
    /// <summary>
    /// The spelling VB6 uses, which is <c>Exe</c> and not <c>EXE</c>.
    ///
    /// All seven .vbp files in VB6's own Template tree agree, and the other three names here were already
    /// right — only the EXE row was shouting. VB6 reads either (verified with <c>/make</c>), so this was
    /// never a load failure; it was a project that came back different from the one that went in, which
    /// shows up as a spurious diff and as an untouched project reporting itself modified.
    /// </summary>
    private static string ProjectTypeToString(VBProjectType type) => type switch
    {
        VBProjectType.EXE     => "Exe",
        VBProjectType.OleDll  => "OleDll",
        VBProjectType.OleExe  => "OleExe",
        VBProjectType.Control => "Control",
        _                     => throw new ArgumentOutOfRangeException(nameof(type), type, null)
    };

    // What a designer file will hold, which for one that HexIDE can't write is what it holds now.
    private static string InItsFile(FormDefinition designer, string code, string path) =>
        designer is { CanSaveFaithfully: false, DesignerText: { } asRead } ? asRead + code
            : new FormSerializer().Serialize(designer, code, Path.GetFileName(path)).frmText;

    /// <param name="pathOf">
    /// Where a form or module will be when this text is written, for a caller checking a save before it moves
    /// anything; null for a member staying where it is. Without it, each member is named where it is now.
    /// </param>
    public string Serialize(ProjectDefinition project, string projectPath, Func<object, string?>? pathOf = null,
        bool includeRelatedDocuments = true)
    {
        var writer = new StringWriter { NewLine = "\r\n" };
        var output = new List<string>();
        var readObjects = project.UnknownPreSectionLines
            .Where(u => u.PositionHint != ProjectDefinition.AfterFormsHint && u.RawLine.StartsWith("Object=", StringComparison.OrdinalIgnoreCase))
            .Select(u => u.RawLine).ToList();
        // Sort by PositionHint so interleaving is correct even if unknowns were appended out of order
        // (e.g. by the loader). The trailing-remainder loop already guarantees none are lost; this
        // hardens their ORDER. OrderBy is stable, so equal-hint lines keep their insertion order.
        var unknowns = project.UnknownPreSectionLines.OrderBy(u => u.PositionHint).ToList();
        int knownKeyCount = 0;
        int unknownIdx = 0;

        // A line kept as it was read names its file relative to the folder it was read in. Written to a project file in
        // another folder, by Save Project As or a save to a directory, it names the same file from there: a member kept
        // as its line, a carried file's original line (#737), and the paths VB6's own Save As rebases among the lines
        // HexIDE does not model, Designer=, ResFile32= and Path32= (#1406). HelpFile= is left as it was, as VB6 leaves it.
        var keptFrom = project.ItemLinesDirectory
                       ?? (project.AbsolutePath is { } current ? Path.GetDirectoryName(current) : null);
        var writtenIn = Path.GetDirectoryName(projectPath) ?? "";
        string Kept(string line) => keptFrom is null ? line : SerializedProject.RebaseItemLine(line, keptFrom, writtenIn);

        // GetFullPath and GetRelativePath expand a short name, which reads the file system through any link on the way, and
        // this runs on every render of the project file. A member folder that became a link to a share after load
        // contacted that host on save (#6906). So both sides expand, as before, only where the walk keeps each on this
        // computer or the project's share; otherwise both are taken by text.
        var share = LocalPath.ShareOf(writtenIn);
        bool MayExpand(string path) => LocalPath.MayExpand(path, share);

        string MemberPath(string path, (string Written, string Resolved, string Directory)? loaded)
        {
            var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (loaded is { } original
                && (original.Written.StartsWith('\\') || original.Written.StartsWith('/')
                    || (original.Written.Length >= 2 && original.Written[1] == ':'))
                && (MayExpand(path) && MayExpand(original.Resolved)
                    ? string.Equals(Path.GetFullPath(path), Path.GetFullPath(original.Resolved), comparison)
                    : string.Equals(LocalPath.FullPath(path), LocalPath.FullPath(original.Resolved), comparison)))
                return SerializedProject.RebasePath(original.Written, original.Directory, writtenIn);
            return SerializedProject.ToProjectFilePath(LocalPath.RelativePathIfLocal(writtenIn, path, share));
        }

        void WriteKnownLine(string line, bool omit = false)
        {
            // Interleave unknown lines whose position hint falls at or before this known key
            while (unknownIdx < unknowns.Count && unknowns[unknownIdx].PositionHint <= knownKeyCount)
                output.Add(Kept(unknowns[unknownIdx++].RawLine));
            if (!omit)
                output.Add(line);
            knownKeyCount++;
        }

        // The template order is the default for new lines and projects with no read slots. Existing lines
        // return to their read slots, unless the References dialog was accepted (#2274).
        var lines = new List<(string Text, int? Slot, bool Omit)>();
        void AddKnownLine(string line, int? slot = null, bool omit = false) => lines.Add((line, slot, omit));

        AddKnownLine($"{SerializedProject.TypeKey}={ProjectTypeToString(project.ProjectType)}");

        foreach (var r in project.References)
        {
            // VB6 reference format: *\G{GUID}#Version#LCID#LibPath#Name. The trailing Name is REQUIRED:
            // vb6.exe /make reports "could not be loaded" for a name-less reference even when the GUID
            // resolves via the registry. LibPath may be empty — VB6 then resolves the typelib from the GUID.
            //
            // Registry lookup is unavailable here; an empty path stays empty (#2274).
            // The destination may be a Windows path even on a non-Windows host.
            var referenceDirectory = projectPath[..(projectPath.Length - SerializedProject.FileNameOf(projectPath).Length)];
            var libPath = SerializedProject.ReferencePath(r.LibPath ?? "", keptFrom ?? referenceDirectory, referenceDirectory);
            var refName = r.Name ?? "";
            AddKnownLine($"{SerializedProject.ReferenceKey}=*\\G{r.Guid}#{r.Version}#{r.Lcid:x}#{libPath}#{refName}");
        }

        var encodingPaths = new List<string>();
        foreach (var form in project.Forms)
        {
            if ((pathOf?.Invoke(form) ?? form.AbsolutePath) is not { } formPath)
                continue;
            var relativePath = MemberPath(formPath, LoadedMemberPaths.Of(form));
            AddKnownLine($"{SerializedProject.FormKey}={relativePath}");
            if (form.TextEncoding == Vb6TextEncoding.Utf8 &&
                ProjectEncodingRecords.NeedsRecord(form.TextEncoding,
                    InItsFile(form, form.Code, formPath)))
                encodingPaths.Add(relativePath);
        }

        foreach (var module in project.Modules)
        {
            if ((pathOf?.Invoke(module) ?? module.AbsolutePath) is not { } modulePath)
                continue;
            var relativePath = MemberPath(modulePath, LoadedMemberPaths.Of(module));
            if (module.TextEncoding == Vb6TextEncoding.Utf8)
            {
                var text = module.Kind is ModuleKind.UserControl or ModuleKind.PropertyPage && module.FormPart is { } designer
                    ? InItsFile(designer, module.Code, modulePath)
                    : ModuleFileFormat.ToFileContent(module.Code, module.Name, module.Kind, module.OriginalHeader);
                if (ProjectEncodingRecords.NeedsRecord(module.TextEncoding, text))
                    encodingPaths.Add(relativePath);
            }
            var key = module.Kind switch
            {
                ModuleKind.ClassModule  => SerializedProject.ClassKey,
                ModuleKind.UserControl  => SerializedProject.UserControlKey,
                ModuleKind.PropertyPage => SerializedProject.PropertyPageKey,
                _                       => SerializedProject.ModuleKey
            };

            // Two shapes, and VB6 is strict about which key takes which — all five measured, not assumed
            // (docs/vb6-fidelity-oracle/a-vbp-item-line-has-two-shapes-and-the-keys-do-not-agree-on-which.md, 2026-09-20). `Module=` and `Class=` REQUIRE the `Name; File`
            // form: given `Module=Mod1.bas`, VB6 refuses the whole project with "The project file … is
            // corrupt, and can't be loaded", naming no line. The designer kinds require the bare path:
            // given `UserControl=Gauge; Gauge.ctl`, VB6 reads the entire value as a filename and fails with
            // "File not found: 'Gauge; Gauge.ctl'" — as does `Form=Form1; Form1.frm`, which is why the form
            // loop above writes the path alone. Writing the `Name; File` shape for all four kinds here is
            // what HexIDE did until #483, which made every project it saved that held a UserControl or a
            // PropertyPage unopenable in VB6.
            AddKnownLine(module.Kind is ModuleKind.UserControl or ModuleKind.PropertyPage
                ? $"{key}={relativePath}"
                : $"{key}={module.Name}; {relativePath}");
        }

        // Related documents — files the project carries but does not compile.
        //
        // Two shapes, and the difference matters. One HexIDE read from a `RelatedDoc=` line, or one the
        // developer added, is written as `RelatedDoc=`. One RECLASSIFIED from a `Module=`/`Class=` line is
        // written back as the line it arrived on, byte for byte: reclassifying is an inference about what
        // the developer meant, and rewriting their project file on an inference is a bigger liberty than
        // declining to. The line changes only when membership actually changes.
        foreach (var document in project.RelatedDocuments)
        {
            if (document.OriginalItemLine is { } original)
            {
                AddKnownLine(Kept(original), document.OriginalItemSlot, omit: !includeRelatedDocuments);
                continue;
            }
            if (document.AbsolutePath == null)
                continue;
            var relativePath = MemberPath(document.AbsolutePath, LoadedMemberPaths.Of(document));
            AddKnownLine($"{SerializedProject.RelatedDocKey}={relativePath}", omit: !includeRelatedDocuments);
        }

        // Preserved item lines (unsupported UserDocuments, missing-file forms): emit verbatim so the
        // round-trip never drops a node.
        //
        // Through WriteKnownLine, NOT writer.WriteLine — the line is verbatim but it still has to COUNT.
        // The reader increments knownKeyCount for a UserDocument= line (it is a recognised key whose value
        // is merely unmodelled), so a writer that skips the counter leaves every unknown line after it one
        // position out. ActiveX Document Dll.vbp is the corpus case: its Name= came back ahead of the
        // HelpFile= and Command32= lines that had preceded it.
        for (var i = 0; i < project.PreservedItemLines.Count; i++)
        {
            var original = project.PreservedItemLines[i];
            var kept = Kept(original);
            AddKnownLine(kept,
                project.PreservedItemLineSlots.TryGetValue(i, out var slot) ? slot : null);
            if (SerializedProject.ItemLineFile(original) is { } member
                && ProjectEncodingRecords.Read(project.ExtensionTail, original.Substring(member.Start, member.Length)) is not null
                && SerializedProject.ItemLineFile(kept) is { } written)
            {
                var path = kept.Substring(written.Start, written.Length);
                if (!encodingPaths.Contains(path, StringComparer.OrdinalIgnoreCase))
                    encodingPaths.Add(path);
            }
        }

        // Startup form name survives even when the form itself couldn't be loaded (missing .frm), so the
        // Startup= line is never dropped. The live StartupForm (if any) takes precedence over the fallback.
        //
        // QUOTED, as VB6 writes it — every Startup= line in its Template tree carries them, including
        // `Startup="(None)"`. They are not decoration for a value with a space in it: `Startup="Sub Main"`
        // is the canonical form and dropping the quotes made an untouched project differ from itself.
        // VB6 accepts the unquoted form too (verified with /make), so this was cosmetic — but cosmetic is
        // the whole of what a round-trip is about.
        // `Sub Main` is a startup object like any form, and outranks the retained name: choosing it in
        // Project Properties must replace whatever the .vbp previously said, not lose to the fallback.
        // A Sub Main nobody chose keeps the file's own line, or its lack of one, while reading that again still gives Sub Main
        // (#8012). VB6 writes Startup="Sub Main" on any save.
        var keepsFileLine = project.SubMainIsImplied && (project.StartupFormName is { } named
            ? !project.Forms.Any(form => string.Equals(form.Name, named, StringComparison.OrdinalIgnoreCase))
            : project.Forms.Count == 0);
        var startupName = project.StartsAtSubMain && !keepsFileLine
            ? SerializedProject.SubMainStartup
            : project.StartupForm?.Name ?? project.StartupFormName;
        // An empty name is a line too: without it, VB6 starts at the first form instead of Sub Main.
        var quotedStartupName = startupName is null ? null : $"\"{startupName.Replace("\"", "\"\"")}\"";
        if (quotedStartupName is not null)
            AddKnownLine($"{SerializedProject.StartupKey}={quotedStartupName}");

        // Name follows Startup in the default sequence; read slots can put either elsewhere.
        AddKnownLine($"{SerializedProject.NameKey}=\"{(project.Name ?? "").Replace("\"", "\"\"")}\"");

        // After Name, as a known key, so it lands where VB6 writes it: HelpContextID, which VB6 writes between the two, is an
        // unknown line counted before it, and CompatibleMode, which follows it, one counted after (#42). Not written when
        // there is no description, as VB6 writes none. A file read with none has a slot made for it after HelpContextID
        // (ProjectDeserializer.MakeRoomForDescription), splitting the trailing unknown run when a description is added.
        if (!string.IsNullOrEmpty(project.Description))
            AddKnownLine($"{SerializedProject.DescriptionKey}=\"{project.Description.Replace("\"", "\"\"")}\"");

        // Reserve kept/reclassified entries first, so an earlier missing Form cannot trade slots with a
        // loaded one. All other lines take the next unclaimed slot of their key, including renamed items.
        var claimed = new bool[project.KnownLineKeys.Count];
        var slots = new int?[lines.Count];
        for (var i = 0; i < lines.Count; i++)
            if (lines[i].Slot is { } slot && slot >= 0 && slot < claimed.Length && !claimed[slot])
            {
                slots[i] = slot;
                claimed[slot] = true;
            }
        for (var i = 0; i < lines.Count; i++)
        {
            if (slots[i] is not null)
                continue;
            var key = lines[i].Text.Split('=', 2)[0];
            for (var slot = 0; slot < claimed.Length; slot++)
                if (!claimed[slot] && key.Equals(project.KnownLineKeys[slot], StringComparison.OrdinalIgnoreCase))
                {
                    slots[i] = slot;
                    claimed[slot] = true;
                    break;
                }
        }
        var order = Enumerable.Range(0, lines.Count).Where(i => slots[i] is not null)
            .OrderBy(i => slots[i]).ToList();
        // New lines follow their predecessor in today's generation sequence; removed slots simply vanish.
        for (var i = 0; i < lines.Count; i++)
            if (slots[i] is null)
                order.Insert(i == 0 ? 0 : order.IndexOf(i - 1) + 1, i);
        // An Object= line the Components dialog added goes just after the last Form= line, where VB6's Save Project puts
        // one (measured, #1103), or after Type= in a project with no form.
        var afterForms = order.FindLastIndex(i => lines[i].Text.StartsWith(SerializedProject.FormKey + "=", StringComparison.OrdinalIgnoreCase)) + 1;
        if (unknowns.Any(u => u.PositionHint == ProjectDefinition.AfterFormsHint))
            unknowns = unknowns.Select(u => u.PositionHint == ProjectDefinition.AfterFormsHint ? (PositionHint: Math.Max(afterForms, 1), u.RawLine) : u)
                .OrderBy(u => u.PositionHint).ToList();
        // Omitted package entries still count their slots, so unknown lines keep their neighbours (#750).
        foreach (var i in order)
            WriteKnownLine(lines[i].Text, lines[i].Omit);

        // Emit any remaining unknown lines that appeared after all known keys
        while (unknownIdx < unknowns.Count)
            output.Add(Kept(unknowns[unknownIdx++].RawLine));

        // Accepting References regroups the next save, even with no selection change (#2274).
        if (project.ReferencesDialogAccepted)
        {
            var prefix = output.Where(l => l.StartsWith("Type=", StringComparison.OrdinalIgnoreCase)
                || l.StartsWith("Reference=", StringComparison.OrdinalIgnoreCase)).ToList();
            prefix = prefix.OrderBy(l => l.StartsWith("Type=", StringComparison.OrdinalIgnoreCase) ? 0 : 1).ToList();
            foreach (var line in prefix)
                output.Remove(line);
            foreach (var line in readObjects)
                output.Remove(line);
            output.InsertRange(0, prefix.Concat(readObjects));
        }
        // #2459: only OleExe with these adjacent neighbours was measured. Other types,
        // missing neighbours and other orders keep today's output until VB6 is measured.
        if (project.ProjectType == VBProjectType.OleExe
            && !output.Any(l => l.Split('=', 2)[0].Trim().Equals("Retained", StringComparison.OrdinalIgnoreCase)))
        {
            var unattended = output.IndexOf("Unattended=0");
            if (unattended >= 0 && unattended + 1 < output.Count && output[unattended + 1] == "ThreadPerObject=0")
                output.Insert(unattended + 1, "Retained=0");
        }
        // #6863 (VB6 SP6, oracle PR #6870): a missing startup that resolves to a form gets its IconForm
        // immediately above Startup. Insert after interleaving so the kept lines still use their read slots.
        if (quotedStartupName is not null && project.StartupForm is not null
            && project.KnownLineKeys.Count > 0
            && !project.KnownLineKeys.Contains(SerializedProject.StartupKey, StringComparer.OrdinalIgnoreCase)
            && !output.Any(l => l.Split('=', 2)[0].Trim().Equals("IconForm", StringComparison.OrdinalIgnoreCase)))
        {
            // Always present, as AddKnownLine above never omits it; checked so a save can't throw on it.
            if (output.IndexOf($"{SerializedProject.StartupKey}={quotedStartupName}") is var startup and >= 0)
                output.Insert(startup, $"IconForm={quotedStartupName}");
        }
        foreach (var line in output)
            writer.WriteLine(line);

        // Append the extension tail (third-party [SectionName]...EOF content)
        var extensionTail = ProjectEncodingRecords.Write(Vb6LineEndings.ToCrLf(project.ExtensionTail ?? ""),
            encodingPaths, project.VbaBitness, ProjectTargets.Of(project));
        if (!string.IsNullOrEmpty(extensionTail))
        {
            writer.WriteLine();
            writer.Write(extensionTail);
        }

        return writer.ToString();
    }
}
