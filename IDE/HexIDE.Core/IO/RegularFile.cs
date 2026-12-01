using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace HexIDE.IO;

/// <summary>
/// Refuses Unix devices and pipes before opening them (#5964): a FIFO can block the open, and /dev/zero
/// can exhaust memory. File.GetAttributes, FileInfo.Length and File.GetUnixFileMode cannot distinguish
/// these from regular files, as measured on that issue. Native queries follow links; errors retain the
/// caller's existing read and error handling. Windows is unchanged.
/// </summary>
internal static partial class RegularFile
{
    private static int missingNativeCallLogged;

    internal static byte[] ReadAllBytes(string path)
    {
        ThrowIfIrregular(path);
        return File.ReadAllBytes(path);
    }

    internal static Task<byte[]> ReadAllBytesAsync(string path)
    {
        ThrowIfIrregular(path);
        return File.ReadAllBytesAsync(path);
    }

    internal static string ReadAllText(string path)
    {
        ThrowIfIrregular(path);
        return File.ReadAllText(path);
    }

    internal static Task<string> ReadAllTextAsync(string path)
    {
        ThrowIfIrregular(path);
        return File.ReadAllTextAsync(path);
    }

    internal static void ThrowIfIrregular(string path)
    {
        if (IsKnownIrregular(path))
            throw new NotARegularFileException(path);
    }

    internal static bool IsKnownIrregular(string path)
    {
        // Native paths end at NUL; let the managed read reject the whole invalid path instead.
        if (path is null || path.Contains('\0'))
            return false;
        try
        {
            ushort mode;
            if (OperatingSystem.IsLinux())
            {
                var buffer = new byte[256];
                if (Statx(-100 /* AT_FDCWD */, path, 0 /* follows links */, 0x1 /* STATX_TYPE */, buffer) != 0
                    || (BitConverter.ToUInt32(buffer, 0) & 0x1) == 0)
                    return false;
                mode = BitConverter.ToUInt16(buffer, 28);
            }
            else if (OperatingSystem.IsMacOS())
            {
                var buffer = new byte[144];
                var result = RuntimeInformation.ProcessArchitecture == Architecture.X64
                    ? StatInode64(path, buffer) : Stat(path, buffer);
                if (result != 0)
                    return false;
                mode = BitConverter.ToUInt16(buffer, 4);
            }
            else
                return false;

            return (mode & 0xF000 /* S_IFMT */) != 0x8000 /* S_IFREG */;
        }
        catch (Exception ex) when (ex is EntryPointNotFoundException or DllNotFoundException)
        {
            if (Interlocked.Exchange(ref missingNativeCallLogged, 1) == 0)
                Trace.TraceWarning("Regular-file checks are unavailable; reads retain their existing behavior: {0}", ex.Message);
            return false;
        }
    }

    [LibraryImport("libc", EntryPoint = "statx", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int Statx(int directory, string path, int flags, uint mask, [Out] byte[] buffer);

    [LibraryImport("libc", EntryPoint = "stat$INODE64", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int StatInode64(string path, [Out] byte[] buffer);

    [LibraryImport("libc", EntryPoint = "stat", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int Stat(string path, [Out] byte[] buffer);
}

internal sealed class NotARegularFileException(string path) : IOException(path);
