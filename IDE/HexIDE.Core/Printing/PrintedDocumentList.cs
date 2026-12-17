using System.Diagnostics;
using Microsoft.Win32.SafeHandles;

namespace HexIDE.Printing;

/// <summary>A printed document the IDE checked and listed. On Windows its file is held until it's dismissed.</summary>
internal sealed class PrintedDocument : IDisposable
{
    private readonly SafeFileHandle? held;

    internal PrintedDocument(string name, string path, FileIdentity identity, SafeFileHandle? held)
    {
        Name = name;
        FullPath = path;
        Identity = identity;
        this.held = held;
    }

    /// <summary>The name the engine reported, which matched <see cref="PrintedDocumentNames.Pattern"/>.</summary>
    internal string Name { get; }

    /// <summary>The path the IDE rebuilt from its own folder and the checked name, never the engine's text.</summary>
    internal string FullPath { get; }

    internal FileIdentity Identity { get; }

    public void Dispose() => held?.Dispose();
}

/// <summary>
/// The documents one run printed, as the IDE checks and keeps them (#7107, the Printer design's decision 3). An engine
/// reports only a name, which is untrusted: <see cref="Accept"/> takes it only if it matches the printer's pattern and
/// names a regular file with one link in the folder pinned at the run's first EndDoc, opened without following a link.
/// <see cref="Open"/> and <see cref="ShowInFolder"/> check the file again and hand over the rebuilt path.
/// </summary>
/// <remarks>
/// The list owns the pinned folder and every document's handle, and releases them when it's disposed, or a document's
/// when it's dismissed. Ignored names and refused files are logged through the callback, quoted, and never shown.
/// </remarks>
internal sealed class PrintedDocumentList(PinnedFolder folder, Action<string> log) : IDisposable
{
    /// <summary>The most documents one run lists; later events are counted and logged (decision 3, step 8).</summary>
    internal const int MostListed = 1000;

    private readonly object gate = new();
    private readonly List<PrintedDocument> documents = [];
    private bool disposed;

    /// <summary>Starts a process for <see cref="Open"/> and <see cref="ShowInFolder"/>; a test records it instead.</summary>
    internal Func<ProcessStartInfo, bool> Start { get; init; } = DocumentLauncher.Start;

    /// <summary>Shows a file selected in its folder on Windows; a test records it instead.</summary>
    internal Func<string, bool> ShowSelected { get; init; } = DocumentLauncher.ShowSelected;

    internal DocumentLauncher.Platform Platform { get; init; } = DocumentLauncher.Current;

    /// <summary>The folder held for the run.</summary>
    internal string FolderPath => folder.FullPath;

    internal IReadOnlyList<PrintedDocument> Documents
    {
        get { lock (gate) return documents.ToArray(); }
    }

    /// <summary>How many documents were reported after the list was full.</summary>
    internal int Unlisted { get; private set; }

    /// <summary>
    /// Checks the document an engine reports as <paramref name="name"/> and lists it, or ignores it and logs why.
    /// </summary>
    /// <returns>The listed document, or null when the name or the file was refused, or the name is already listed.</returns>
    internal PrintedDocument? Accept(string? name)
    {
        lock (gate)
        {
            if (disposed)
                return null;
            if (documents.Count >= MostListed)
            {
                Unlisted++;
                log($"Ignored printed document {PrintedDocumentNames.Quoted(name)}: this run already lists {MostListed} ({Unlisted} not listed)");
                return null;
            }
            if (name is null || !PrintedDocumentNames.Pattern().IsMatch(name))
            {
                log($"Ignored printed document {PrintedDocumentNames.Quoted(name)}: not a name the printer makes");
                return null;
            }
            if (documents.Any(listed => listed.Name == name))
                return null;

            var (identity, held, refusal) = Checked(() => folder.OpenDocument(name), error => (default, null, error));
            if (refusal is not null)
            {
                log($"Ignored printed document {PrintedDocumentNames.Quoted(name)}: {refusal}");
                return null;
            }
            // One file under two spellings, on a volume that ignores case, is listed once.
            if (documents.Any(listed => listed.Identity == identity))
            {
                held?.Dispose();
                return null;
            }
            var document = new PrintedDocument(name, Path.Join(folder.FullPath, name), identity, held);
            documents.Add(document);
            return document;
        }
    }

    /// <summary>Opens the document in the platform's handler for PDFs, after checking it again. False if refused.</summary>
    internal bool Open(PrintedDocument document) => Launch(document, show: false);

    /// <summary>Shows the document in its folder, after checking it again. False if refused.</summary>
    internal bool ShowInFolder(PrintedDocument document) => Launch(document, show: true);

    /// <summary>Removes the document from the list and releases its file.</summary>
    internal void Dismiss(PrintedDocument document)
    {
        lock (gate)
        {
            if (documents.Remove(document))
                document.Dispose();
        }
    }

    private bool Launch(PrintedDocument document, bool show)
    {
        lock (gate)
        {
            if (disposed || !documents.Contains(document))
                return false;
            if (Checked(() => folder.Verify(document.Name, document.Identity), error => error) is { } refusal)
            {
                log($"Didn't {(show ? "show" : "open")} printed document {PrintedDocumentNames.Quoted(document.Name)}: {refusal}");
                return false;
            }
            // Still under the lock, so the document can't be dismissed and its Windows handle released before the handler
            // has the path.
            return DocumentLauncher.StartInfo(document.FullPath, show, Platform) is { } info
                ? Start(info) : ShowSelected(document.FullPath);
        }
    }

    // A check that fails with an error refuses, never accepts: the error is the reason given.
    private static T Checked<T>(Func<T> check, Func<string, T> refused)
    {
        try { return check(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException
                                       or EntryPointNotFoundException or DllNotFoundException)
        {
            return refused(ex.Message);
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (disposed)
                return;
            disposed = true;
            foreach (var document in documents)
                document.Dispose();
            documents.Clear();
            folder.Dispose();
        }
    }
}
