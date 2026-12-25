using System.Linq;
using System.IO;
using System.Text;
using HexIDE.IO;

namespace HexIDE.IDE;

/// <summary>
/// Writes and flushes a sibling temporary file before replacing the destination. The new file is made with the permissions of the
/// one it replaces.
/// </summary>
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

    /// <summary>On Linux and macOS the copy has its source's permissions, which say whether it can be started. On Windows a file it
    /// replaces keeps its own rights, as with a save.</summary>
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

    public static void WriteRecoverableBytes(string path, byte[] content)
    {
        // Before anything reads the old file: a FIFO would block HasContent's read or the recovery copy's open (#6054).
        // The destination is left as it is.
        HexIDE.IO.RegularFile.ThrowIfIrregular(path);
        if (File.Exists(path) && !HasContent(path, content))
        {
            using var input = File.OpenRead(path);
            var recovery = RecoveryPath(path);
            var created = false;
            try
            {
                using var output = FilePermissions.CreateNew(recovery, FilePermissions.Of(input));
                created = true;
                input.CopyTo(output);
                output.Flush(flushToDisk: true);
            }
            catch
            {
                // A partial recovery copy is not usable. The destination has not been touched.
                try { if (created) FilePermissions.Delete(recovery); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                throw;
            }
        }
        WriteAllBytes(path, content);
        PruneRecoveryCopies(path);
    }

    private static bool HasContent(string path, byte[] content) =>
        new FileInfo(path).Length == content.Length && File.ReadAllBytes(path).AsSpan().SequenceEqual(content);

    // Settings and session state are saved constantly, and each copy would otherwise stay in the user's folder for good.
    // The folder may be a project's, so it is listed without asking a link where it leads (#7215).
    private static void PruneRecoveryCopies(string path)
    {
        foreach (var file in HexIDE.IO.RecoveryCopies.Stale(path, ".", ".recovery", RecoveryCopiesKept))
            try { FilePermissions.Delete(file.FullName); }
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

        var permissions = FilePermissions.Of(path);
        // macOS puts no mark on a file its owner can't write, so a read-only one becomes so after the mark.
        var readOnlyLast = beforeReplace is not null && permissions.Mode is { } own && !own.HasFlag(UnixFileMode.UserWrite);
        var tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        byte[]? given = null;
        try
        {
            using (var stream = (open ?? OpenStream.Value)?.Invoke(tmp)
                ?? FilePermissions.CreateNew(tmp,
                    readOnlyLast ? permissions with { Mode = permissions.Mode | UnixFileMode.UserWrite } : permissions, out given))
            {
                write(stream);
                stream.Flush(flushToDisk: true);
            }
            if (beforeReplace is not null)
                FilePermissions.Change(tmp, given, beforeReplace);
            if (readOnlyLast)
                FilePermissions.MakeReadOnlyToItsOwner(tmp);
            FilePermissions.Move(tmp, path, given);
        }
        finally
        {
            // A cleanup refusal must not hide the write error the caller reports.
            try { FilePermissions.Delete(tmp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
