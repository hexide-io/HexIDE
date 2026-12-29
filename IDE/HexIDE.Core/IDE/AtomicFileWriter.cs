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
    internal static void WriteAllBytes(string path, byte[] content, Action<string>? beforeReplace, Action? lastLook = null) =>
        Write(path, stream => stream.Write(content), null, beforeReplace, lastLook);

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

    /// <summary>The same, with the previous bytes kept in <paramref name="recoveryFolder"/>, for a file in a folder that isn't HexIDE's
    /// own. Null keeps them beside it.</summary>
    internal static void WriteRecoverableText(string path, string content, string? recoveryFolder) =>
        WriteRecoverableBytes(path, new UTF8Encoding(false, true).GetBytes(content), recoveryFolder, null);

    public static void WriteRecoverableBytes(string path, byte[] content) => WriteRecoverableBytes(path, content, null, null);

    /// <summary>
    /// As <see cref="WriteRecoverableBytes(string, byte[])"/>, with <paramref name="mayReplace"/> given what the file holds in the
    /// last moment. Where it says no, nothing is written, the file stays as it is, and this returns false.
    /// </summary>
    /// <param name="recoveryFolder">As <see cref="WriteRecoverableText(string, string, string?)"/>'s.</param>
    /// <param name="besideInstead">Told why <paramref name="recoveryFolder"/> couldn't take the previous bytes, as on a full disk. They go beside the file then, and
    /// it's written. Null writes nothing in that case, and throws.</param>
    internal static bool WriteRecoverableBytes(string path, byte[] content, string? recoveryFolder, Func<byte[], bool>? mayReplace,
        Action<Exception>? besideInstead = null)
    {
        // What the copies are named after, and lie beside.
        var kept = recoveryFolder is null ? path : Path.Combine(recoveryFolder, Path.GetFileName(path));
        string? made = null;
        // Before anything reads the old file: a FIFO would block the read (#6054). The destination is left as it is.
        HexIDE.IO.RegularFile.ThrowIfIrregular(path);
        try
        {
            Write(path, stream => stream.Write(content), null, lastLook: () => made = KeepWhatIsReplaced(path, ref kept, content, mayReplace, besideInstead));
        }
        catch (ReplacingRefused)
        {
            return false;
        }
        if (kept == path || Directory.Exists(recoveryFolder))
            PruneRecoveryCopies(kept, made);
        return true;
    }

    private sealed class ReplacingRefused : Exception;

    // Looks again after each copy, until the file still holds what was copied: another program can write it meanwhile, and that
    // version would be gone from the file and from every copy (#8413).
    private static string? KeepWhatIsReplaced(string path, ref string copyBeside, byte[] content, Func<byte[], bool>? mayReplace, Action<Exception>? besideInstead)
    {
        byte[]? kept = null;
        string? made = null;
        for (var copies = 0; copies < RecoveryCopiesKept && File.Exists(path); copies++)
        {
            using var held = new MemoryStream();
            FilePermissions.Kept permissions;
            using (var input = File.OpenRead(path))
            {
                permissions = FilePermissions.Of(input);
                input.CopyTo(held);
            }
            var now = held.ToArray();
            if (kept is not null && now.AsSpan().SequenceEqual(kept)) break;
            if (mayReplace?.Invoke(now) == false) throw new ReplacingRefused();
            if (now.AsSpan().SequenceEqual(content)) break;
            try
            {
                made = CopyForRecovery(copyBeside, now, permissions);
            }
            catch (Exception e) when (besideInstead is not null && copyBeside != path && e is (IOException or UnauthorizedAccessException))
            {
                besideInstead(e);
                copyBeside = path;
                made = CopyForRecovery(copyBeside, now, permissions);
            }
            kept = now;
        }
        return made;
    }

    private static string CopyForRecovery(string copyBeside, byte[] bytes, FilePermissions.Kept permissions)
    {
        if (Path.GetDirectoryName(copyBeside) is { Length: > 0 } folder) Directory.CreateDirectory(folder);
        var recovery = RecoveryPath(copyBeside);
        var created = false;
        try
        {
            using var output = FilePermissions.CreateNew(recovery, permissions);
            created = true;
            output.Write(bytes);
            output.Flush(flushToDisk: true);
            return recovery;
        }
        catch
        {
            // A partial recovery copy is not usable. The destination has not been touched.
            try { if (created) FilePermissions.Delete(recovery); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            throw;
        }
    }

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
                    FilePermissions.Delete(file.FullName);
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

    /// <summary>Gives the file at <paramref name="path"/> back what it held, with the permissions it had then, also where it's gone.</summary>
    internal static void PutBack(string path, byte[] content, FilePermissions.Kept permissions) =>
        Write(path, stream => stream.Write(content), null, asItWas: permissions);

    // Scoped to the caller's execution context so fault injection cannot affect another save.
    internal static readonly AsyncLocal<Func<string, FileStream>?> OpenStream = new();

    /// <param name="beforeReplace">Given the new file once it's complete, to change it. It's made writable for that where it isn't.</param>
    /// <param name="lastLook">The last thing before the new file is moved into place, for a look at the old one, or for the file that
    /// has to go in before it. Where it throws, the old one stays.</param>
    internal static void Write(string path, Action<Stream> write, Func<string, FileStream>? open, Action<string>? beforeReplace = null,
        Action? lastLook = null, FilePermissions.Kept? asItWas = null)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var permissions = asItWas ?? FilePermissions.Of(path);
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
            lastLook?.Invoke();
            FilePermissions.Move(tmp, path, given);
        }
        finally
        {
            // A cleanup refusal must not hide the write error the caller reports.
            try { FilePermissions.Delete(tmp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
