using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace HexIDE.IO;

/// <summary>
/// Whether the operating system marks a file as downloaded: the evidence the IDE's <c>CodeTrust</c> asks on (#1121), and
/// that <c>HexIDE.Standalone</c> refuses a run of a project's sources on without <c>--allow-downloaded</c> (#7015). It is
/// in Core so both reach it; the IDE's trace listener carries its warnings into the IDE's log.
/// </summary>
/// <remarks>
/// <para>
/// <b>Windows:</b> the Mark of the Web, a <c>Zone.Identifier</c> stream beside the file, which browsers, mail clients and
/// Explorer's own unzipping write and Office reads. A <c>ZoneId</c> of 3 (Internet) or 4 (Restricted) marks the file. A
/// stream that is there but can't be read, or names no zone HexIDE recognises, marks it too: a mark is evidence, and
/// evidence that can't be read is not taken as its absence. A volume that can't hold streams at all, such as FAT, carries
/// no mark.
/// </para>
/// <para>
/// <b>macOS:</b> the <c>com.apple.quarantine</c> extended attribute, which Gatekeeper reads. Any value marks the file.
/// </para>
/// <para>
/// <b>Linux</b> has no mark the system writes, so nothing marks a file there.
/// </para>
/// <para>
/// The stream's other lines, such as <c>HostUrl</c>, are written by whoever supplied the file, so nothing here reads them.
/// </para>
/// </remarks>
public static partial class DownloadMark
{
    /// <summary>Whether <paramref name="path"/> carries its platform's download mark.</summary>
    public static bool IsDownloaded(string path)
    {
        if (OperatingSystem.IsWindows())
            return WindowsMark(path);
        if (OperatingSystem.IsMacOS())
            return QuarantineMark(path);
        return false;
    }

    /// <summary>
    /// The mark <paramref name="path"/> carries, as its platform keeps it, so a save can write it onto the new file (#7511):
    /// the <c>Zone.Identifier</c> stream's bytes on Windows, the <c>com.apple.quarantine</c> attribute's value on macOS. Null
    /// when nothing marks the file, and always on Linux. A mark that is there but can't be read is given as
    /// <see cref="Fallback"/>, since <see cref="IsDownloaded"/> takes it as a mark.
    /// </summary>
    internal static byte[]? Read(string path)
    {
        if (OperatingSystem.IsWindows())
            return WindowsMarkBytes(path);
        if (OperatingSystem.IsMacOS())
            return QuarantineBytes(path);
        return null;
    }

    /// <summary>
    /// The mark written where one was seen but couldn't be read: zone 3, the Internet, on Windows, and a quarantine value
    /// naming HexIDE as the agent on macOS. Both mark a file as <see cref="IsDownloaded"/> reads it.
    /// </summary>
    internal static byte[] Fallback => OperatingSystem.IsMacOS()
        ? Encoding.UTF8.GetBytes("0081;00000000;HexIDE;")
        : Encoding.UTF8.GetBytes("[ZoneTransfer]\r\nZoneId=3\r\n");

    /// <summary>
    /// Writes <paramref name="mark"/> onto <paramref name="path"/>, as <see cref="Read"/> gave it. False where the volume
    /// can't hold a mark at all: on Windows ERROR_INVALID_NAME (123), which FAT32 and exFAT give for a stream (measured
    /// 2026-12-21), or ERROR_NOT_SUPPORTED (50); on macOS ENOTSUP; and always on Linux, which has none. Any other failure
    /// throws, so a save can refuse rather than write a file that has lost its mark (#7511).
    /// </summary>
    internal static bool Write(string path, byte[] mark)
    {
        if (OperatingSystem.IsWindows())
        {
            try
            {
                using var stream = new FileStream(path + ":Zone.Identifier", FileMode.Create, FileAccess.Write, FileShare.None);
                stream.Write(mark);
                stream.Flush(flushToDisk: true);
                return true;
            }
            catch (IOException e) when (e.HResult is InvalidName or NotSupportedHere) { return false; }
        }
        if (OperatingSystem.IsMacOS())
        {
            if (SetAttribute(path, Quarantine, mark, (nuint)mark.Length, 0, 0) == 0)
                return true;
            var error = Marshal.GetLastPInvokeError();
            if (error == NotSupported)
                return false;
            throw new IOException($"The quarantine mark could not be written on {path} (errno {error})");
        }
        return false;
    }

    /// <summary>
    /// Removes <paramref name="path"/>'s mark, as Windows' Unblock and <c>xattr -d</c> do (#7511). True once the file carries
    /// none, including where it carried none to begin with or its volume can't hold one; false, with a warning, when the
    /// mark is still there.
    /// </summary>
    internal static bool Remove(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            try
            {
                File.Delete(path + ":Zone.Identifier");
                return true;
            }
            catch (IOException e) when (e.HResult is InvalidName or NotSupportedHere) { return true; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Trace.TraceWarning("The download mark on {0} could not be removed, so it is asked about again: {1}", path, e.Message);
                return false;
            }
        }
        if (OperatingSystem.IsMacOS())
        {
            if (RemoveAttribute(path, Quarantine, 0) == 0)
                return true;
            var error = Marshal.GetLastPInvokeError();
            if (error is NoAttribute or NotSupported)
                return true;
            Trace.TraceWarning("The quarantine mark on {0} could not be removed (errno {1}), so it is asked about again", path, error);
            return false;
        }
        return true;
    }

    /// <summary>The most of a <c>Zone.Identifier</c> stream read: a real one is a few hundred bytes.</summary>
    private const int MostRead = 64 * 1024;

    // ERROR_INVALID_NAME: a volume with no alternate streams, such as FAT, can't name one. ERROR_NOT_SUPPORTED: a share whose
    // server keeps none.
    private const int InvalidName = unchecked((int)0x8007007B);
    private const int NotSupportedHere = unchecked((int)0x80070032);

    private const string Quarantine = "com.apple.quarantine";

    private static bool WindowsMark(string path)
    {
        if (!File.Exists(path))
            return false;
        byte[] read;
        try
        {
            using var stream = new FileStream(path + ":Zone.Identifier", FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            read = new byte[(int)Math.Min(stream.Length, MostRead)];
            stream.ReadExactly(read);
        }
        catch (FileNotFoundException) { return false; }
        catch (IOException e) when (e.HResult == InvalidName) { return false; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning("The download mark on {0} could not be read, so it is taken as downloaded: {1}", path, e.Message);
            return true;
        }
        return ZoneIsDownloaded(Encoding.UTF8.GetString(read));
    }

    // As WindowsMark, giving the stream itself.
    private static byte[]? WindowsMarkBytes(string path)
    {
        if (!File.Exists(path))
            return null;
        byte[] read;
        try
        {
            using var stream = new FileStream(path + ":Zone.Identifier", FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            read = new byte[(int)Math.Min(stream.Length, MostRead)];
            stream.ReadExactly(read);
        }
        catch (FileNotFoundException) { return null; }
        catch (IOException e) when (e.HResult == InvalidName) { return null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return Fallback; }
        return ZoneIsDownloaded(Encoding.UTF8.GetString(read)) ? read : null;
    }

    /// <summary>
    /// Whether a <c>Zone.Identifier</c> stream's text marks its file as downloaded: a <c>ZoneId</c> under
    /// <c>[ZoneTransfer]</c> other than 0 (this computer), 1 (intranet) or 2 (trusted sites), or no zone that can be read.
    /// </summary>
    internal static bool ZoneIsDownloaded(string stream)
    {
        var inSection = false;
        foreach (var raw in stream.Split('\n'))
        {
            var line = raw.Trim().TrimStart('\uFEFF');
            if (line.StartsWith('['))
            {
                inSection = string.Equals(line, "[ZoneTransfer]", StringComparison.OrdinalIgnoreCase);
                continue;
            }
            if (!inSection || line.IndexOf('=') is not (> 0 and var equals)
                || !string.Equals(line[..equals].Trim(), "ZoneId", StringComparison.OrdinalIgnoreCase))
                continue;
            return !int.TryParse(line[(equals + 1)..].Trim(), System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var zone) || zone > 2;
        }
        return true;
    }

    // errno values on macOS.
    private const int NoSuchFile = 2, NotSupported = 45, NoAttribute = 93;

    private static bool QuarantineMark(string path)
    {
        try
        {
            if (GetAttribute(path, Quarantine, 0, 0, 0, 0) >= 0)
                return true;
            var error = Marshal.GetLastPInvokeError();
            if (error is NoAttribute or NotSupported or NoSuchFile)
                return false;
            Trace.TraceWarning("The quarantine mark on {0} could not be read (errno {1}), so it is taken as downloaded", path, error);
            return true;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            Trace.TraceWarning("The quarantine mark could not be read, so {0} is taken as downloaded: {1}", path, e.Message);
            return true;
        }
    }

    // As QuarantineMark, giving the attribute's value.
    private static byte[]? QuarantineBytes(string path)
    {
        try
        {
            var size = GetAttribute(path, Quarantine, 0, 0, 0, 0);
            if (size < 0)
                return Marshal.GetLastPInvokeError() is NoAttribute or NotSupported or NoSuchFile ? null : Fallback;
            var value = new byte[(int)Math.Min(size, MostRead)];
            var read = GetAttributeValue(path, Quarantine, value, (nuint)value.Length, 0, 0);
            return read < 0 ? Fallback : value[..(int)read];
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            return Fallback;
        }
    }

    // macOS's getxattr, which takes a position and options that Linux's does not; called on macOS only.
    [LibraryImport("libc", EntryPoint = "getxattr", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint GetAttribute(string path, string name, nint value, nuint size, uint position, int options);

    [LibraryImport("libc", EntryPoint = "getxattr", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint GetAttributeValue(string path, string name, [Out] byte[] value, nuint size, uint position, int options);

    // macOS's setxattr and removexattr, likewise; called on macOS only.
    [LibraryImport("libc", EntryPoint = "setxattr", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int SetAttribute(string path, string name, byte[] value, nuint size, uint position, int options);

    [LibraryImport("libc", EntryPoint = "removexattr", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int RemoveAttribute(string path, string name, int options);
}
