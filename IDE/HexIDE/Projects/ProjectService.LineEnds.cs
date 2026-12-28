using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using HexIDE.IDE;
using HexIDE.IO;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Projects;

public partial class ProjectService
{
    // Files of the save under way whose LF line ends became CRLF, with the project or group each belongs to (#8336).
    private readonly List<(object Owner, string Name)> lineEndsChanged = [];

    /// <summary>
    /// Runs <paramref name="write"/>, and notes the file if that gave CRLF to one that had LF line ends, so that it can be said
    /// afterwards (#8336). Writing CRLF is right: VB6 can't open a form without it (#6858). But one changed line then shows as
    /// every line of the file in git, and nothing explained that.
    /// </summary>
    /// <remarks>Only for a file in VB6's own format, saved where it was. Any other format decides its line ends itself.</remarks>
    private void NotingLineEnds(object owner, IFormFileFormat? format, string? own, string path, byte[] bytes,
        SaveRewriteReport? rewrites, Action write)
    {
        var fromLf = own is not null && IsItsOwnFile(own, path) && ReferenceEquals(format, Vb6Type?.Type.Format)
            && !HasBareLf(bytes) && HoldsBareLf(path);
        write();
        if (!fromLf)
            return;
        var name = Path.GetFileName(path);
        rewrites?.Add($"{name} had LF line ends, and was saved with CRLF, since the project's format needs that.");
        lineEndsChanged.Add((owner, name));
    }

    // One that can't be read says nothing here. If it can't be written either, the write says so.
    private static bool HoldsBareLf(string path)
    {
        try
        {
            return File.Exists(path) && HasBareLf(RegularFile.ReadAllBytes(path));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool HasBareLf(ReadOnlySpan<byte> bytes)
    {
        for (var i = 0; i < bytes.Length; i++)
            if (bytes[i] == '\n' && (i == 0 || bytes[i - 1] != '\r'))
                return true;
        return false;
    }

    /// <summary>
    /// Tells the developer which files got other line ends, once for a project, whatever session that was in: git often checks
    /// files out with LF again and again, and the second message would tell nobody anything new.
    /// </summary>
    private async Task SayLineEndsChanged()
    {
        static string? FileOf(object owner) => (owner as ProjectDefinition)?.AbsolutePath ?? (owner as ProjectGroupDefinition)?.AbsolutePath;

        var files = lineEndsChanged.Where(changed => FileOf(changed.Owner) is not { } file || !runRecords.SaidLineEnds(file)).ToList();
        lineEndsChanged.Clear();
        if (files.Count == 0)
            return;
        foreach (var file in files.Select(changed => FileOf(changed.Owner)).OfType<string>().Distinct())
            runRecords.RecordSaidLineEnds(file);
        const int most = 10;
        await windowManager.MessageBox(string.Format(localization.GetString("Str.Dialog.LineEndsChanged"),
                string.Join("\n", files.Take(most).Select(changed => "  • " + changed.Name)) + (files.Count > most ? "\n  …" : "")),
            Distribution.DisplayName, MessageBoxButtons.Ok, MessageBoxIcon.Information);
    }
}
