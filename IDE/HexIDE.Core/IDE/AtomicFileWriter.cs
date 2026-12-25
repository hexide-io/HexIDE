using System.Linq;
using System.IO;
using System.Text;

namespace HexIDE.IDE;

/// <summary>Writes and flushes a sibling temporary file before replacing the destination.</summary>
public static class AtomicFileWriter
{
    public static void WriteAllText(string path, string content) =>
        WriteAllBytes(path, new UTF8Encoding(false, true).GetBytes(content));

    public static void WriteAllBytes(string path, byte[] content) =>
        Write(path, stream => stream.Write(content));

    /// <summary>
    /// As <see cref="WriteAllBytes(string, byte[])"/>, with <paramref name="beforeReplace"/> given the temporary file once it
    /// is written and closed, before it replaces <paramref name="path"/>. What it puts on that file, such as a download mark
    /// (#7511), is in place the moment the new file is; if it throws, <paramref name="path"/> is left as it was.
    /// </summary>
    internal static void WriteAllBytes(string path, byte[] content, Action<string>? beforeReplace) =>
        Write(path, stream => stream.Write(content), null, beforeReplace);

    public static void Copy(string source, string path) =>
        Write(path, stream =>
        {
            using var input = File.OpenRead(source);
            input.CopyTo(stream);
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(((FileStream)stream).SafeFileHandle, File.GetUnixFileMode(input.SafeFileHandle));
        });

    /// <summary>Retains the previous disk bytes in a unique recovery sibling before saving.</summary>
    public static void WriteRecoverableText(string path, string content) =>
        WriteRecoverableBytes(path, new UTF8Encoding(false, true).GetBytes(content));

    /// <summary>The same, with the previous bytes kept in <paramref name="recoveryFolder"/>, for a file in a folder that isn't HexIDE's
    /// own. Null keeps them beside it.</summary>
    internal static void WriteRecoverableText(string path, string content, string? recoveryFolder) =>
        WriteRecoverableBytes(path, new UTF8Encoding(false, true).GetBytes(content), recoveryFolder);

    public static void WriteRecoverableBytes(string path, byte[] content) => WriteRecoverableBytes(path, content, null);

    private static void WriteRecoverableBytes(string path, byte[] content, string? recoveryFolder)
    {
        // What the copies are named after, and lie beside.
        var kept = recoveryFolder is null ? path : Path.Combine(recoveryFolder, Path.GetFileName(path));
        string? made = null;
        // Before anything reads the old file: a FIFO would block HasContent's read or the recovery copy's open (#6054).
        // The destination is left as it is.
        HexIDE.IO.RegularFile.ThrowIfIrregular(path);
        if (File.Exists(path) && !HasContent(path, content))
        {
            using var input = File.OpenRead(path);
            if (recoveryFolder is not null)
                Directory.CreateDirectory(recoveryFolder);
            var recovery = RecoveryPath(kept);
            var created = false;
            try
            {
                using var output = new FileStream(recovery, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                created = true;
                input.CopyTo(output);
                output.Flush(flushToDisk: true);
                made = recovery;
            }
            catch
            {
                // A partial recovery copy is not usable. The destination has not been touched.
                try { if (created) File.Delete(recovery); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                throw;
            }
        }
        WriteAllBytes(path, content);
        if (recoveryFolder is null || Directory.Exists(recoveryFolder))
            PruneRecoveryCopies(kept, made);
    }

    private static bool HasContent(string path, byte[] content) =>
        new FileInfo(path).Length == content.Length && File.ReadAllBytes(path).AsSpan().SequenceEqual(content);

    // Settings and session state are saved constantly, and each copy would otherwise stay in the user's folder for good.
    // The folder may be a project's, so it is listed without asking a link where it leads (#7215).
    // Only a name this writer gives is its to delete, and never the copy just made, which a clock set back would date the oldest.
    private static void PruneRecoveryCopies(string path, string? justMade)
    {
        var own = Path.GetFileName(path).Length + 1;
        bool IsOurs(string name) => name.Length == own + 32 + ".recovery".Length && Guid.TryParseExact(name.AsSpan(own, 32), "N", out _);
        foreach (var file in HexIDE.IO.RecoveryCopies.Stale(path, ".", ".recovery", RecoveryCopiesKept))
            try
            {
                if (IsOurs(file.Name) && file.Name != Path.GetFileName(justMade))
                    file.Delete();
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
    }

    /// <summary>Removes the active file by moving it to a recovery sibling, without replacing anything.</summary>
    public static void DeleteRecoverable(string path)
    {
        if (File.Exists(path))
            File.Move(path, RecoveryPath(path));
    }

    private const int RecoveryCopiesKept = 5;

    private static string RecoveryPath(string path) => path + "." + Guid.NewGuid().ToString("N") + ".recovery";

    public static void Write(string path, Action<Stream> write) => Write(path, write, null);

    // Scoped to the caller's execution context so fault injection cannot affect another save.
    internal static readonly AsyncLocal<Func<string, FileStream>?> OpenStream = new();

    internal static void Write(string path, Action<Stream> write, Func<string, FileStream>? open, Action<string>? beforeReplace = null)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = (open ?? OpenStream.Value)?.Invoke(tmp) ?? new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                write(stream);
                stream.Flush(flushToDisk: true);
            }
            beforeReplace?.Invoke(tmp);
            File.Move(tmp, path, overwrite: true);
        }
        finally
        {
            // A cleanup refusal must not hide the write error the caller reports.
            try { File.Delete(tmp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
