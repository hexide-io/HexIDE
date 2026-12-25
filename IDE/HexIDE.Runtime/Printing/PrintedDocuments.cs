using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using HexIDE.IDE;
using HexIDE.Pdf;

namespace HexIDE.Runtime.Printing;

/// <summary>
/// The name a printed document is saved under (#7107, the Printer design's decision 2): the program's title reduced to
/// an allowlist, then the local time at <c>EndDoc</c>. No other text the program controls reaches the name.
/// </summary>
internal static partial class PrintedDocumentName
{
    internal const int TitleLength = 40;
    internal const int MostNumbered = 999;

    internal static string From(string? title, DateTime localTime)
    {
        var kept = new StringBuilder();
        foreach (var c in title ?? "")
            if (c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or ' ' or '-' or '_')
                kept.Append(c);
        var stem = kept.ToString(0, Math.Min(kept.Length, TitleLength)).Trim();
        if (stem.Length == 0)
            stem = "Document";
        // The timestamp always follows the title, so a name is never a bare reserved device name such as PRN.
        return $"{stem} {localTime.ToString("yyyy-MM-dd HH-mm-ss", CultureInfo.InvariantCulture)}.pdf";
    }

    /// <summary>The name with ` (n)` added before the extension, from 2 up; 1 is the name itself.</summary>
    internal static string Numbered(string name, int number) =>
        number == 1 ? name : $"{name[..^".pdf".Length]} ({number.ToString(CultureInfo.InvariantCulture)}).pdf";

    /// <summary>Every name this class makes, and nothing else: one ASCII path segment (design decision 3).</summary>
    [GeneratedRegex(@"^[A-Za-z0-9 _-]{1,40} [0-9]{4}-[0-9]{2}-[0-9]{2} [0-9]{2}-[0-9]{2}-[0-9]{2}( \([0-9]{1,3}\))?\.pdf\z",
        RegexOptions.CultureInvariant)]
    internal static partial Regex Pattern();
}

/// <summary>The printed-documents folder a made program and a directly run runner use (design decision 2).</summary>
internal static class PrintedDocumentsFolder
{
    internal const string DefaultName = "Printouts";

    /// <summary>
    /// <c>Printouts</c> in the user's documents folder, created on first use. A <c>Printouts</c> that is a link is refused
    /// rather than followed. A folder the person chose is used as they chose it, by its caller.
    /// </summary>
    internal static string Default(string? documents = null)
    {
        documents ??= Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if (string.IsNullOrEmpty(documents))
            throw VbPrinter.Failed("There's no documents folder to save the printed document in.");
        var folder = Path.Combine(documents, DefaultName);
        RefuseLink(folder);
        try
        {
            Directory.CreateDirectory(folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw VbPrinter.Failed($"The folder '{DefaultName}' for printed documents can't be made: {ex.Message}");
        }
        // Checked again: CreateDirectory succeeds on a link to a folder made between the two.
        RefuseLink(folder);
        return folder;
    }

    // A link by the rule the IDE's check uses (HexIDE.IO.Links): a symbolic link, or on Windows a junction or other
    // name-surrogate reparse point. A cloud placeholder holds the folder's own content and is the folder itself, so a
    // Documents folder that OneDrive syncs still prints (the supervisor, 2026-12-17).
    private static void RefuseLink(string folder)
    {
        bool link;
        try
        {
            link = HexIDE.IO.Links.IsLink(folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw VbPrinter.Failed($"The folder '{DefaultName}' for printed documents can't be read: {ex.Message}");
        }
        if (link)
            throw VbPrinter.Failed($"The folder '{DefaultName}' for printed documents is a link, which isn't followed.");
    }
}

/// <summary>
/// Saves a finished document as a PDF in a printed-documents folder (#7107, design decision 2). The PDF is written to a
/// temporary file in the folder itself, created new, then given its finished name by a rename that never replaces
/// anything, with ` (2)` and on added while a name is taken. A document never lands half-written under a finished name,
/// and no file this class didn't create is replaced or deleted.
/// </summary>
internal sealed class FolderPrinterOutput(string folder, Action<PrintedDocumentReport>? printed = null) : IPrinterOutput
{
    internal Func<DateTime> Now { get; init; } = () => DateTime.Now;

    /// <summary>The no-replace rename; a test sets it to stand in for a filesystem without one.</summary>
    internal Func<string, string, bool> Move { get; init; } = NoReplaceRename.TryMove;

    public void Deliver(string title, IReadOnlyList<PdfPage> pages, int copies = 1)
    {
        var name = PrintedDocumentName.From(title, Now());
        // The random name can never match the finished names' pattern.
        var temporary = Path.Combine(folder, $"~hexide-print-{Guid.NewGuid():N}.tmp");
        var created = false;
        var moved = false;
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                PdfPageWriter.Write(stream, pages);
                stream.Flush(flushToDisk: true);
            }
            for (var number = 1; number <= PrintedDocumentName.MostNumbered; number++)
            {
                var candidate = PrintedDocumentName.Numbered(name, number);
                if (Move(temporary, Path.Combine(folder, candidate)))
                {
                    moved = true;
                    printed?.Invoke(new PrintedDocumentReport(candidate, pages.Count, copies));
                    return;
                }
            }
            throw VbPrinter.Failed(
                $"Every name for the printed document up to ({PrintedDocumentName.MostNumbered}) is taken.");
        }
        catch (NoReplaceRenameUnavailableException)
        {
            throw VbPrinter.Failed("The folder for printed documents is on a filesystem that can't rename without replacing.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw VbPrinter.Failed($"The printed document can't be saved: {ex.Message}");
        }
        finally
        {
            // Only the temporary file this call created is removed, and only while it has its temporary name.
            if (created && !moved)
                File.Delete(temporary);
        }
    }
}
