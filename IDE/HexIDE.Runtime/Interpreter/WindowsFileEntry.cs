using System.Buffers.Binary;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace HexIDE.Runtime.Interpreter;

/// <summary>One file or folder by its name, which Windows looks up directly. .NET can only read the whole folder, and doesn't say how the name is spelled there otherwise.</summary>
internal static partial class WindowsFileEntry
{
    // WIN32_FIND_DATAW: the attributes come first, and the name after 44 bytes.
    private const int Size = 592, NameAt = 44, NameLength = 260;

    /// <summary>The entry at <paramref name="path"/>, whose name has no wildcard in it, or null where there's none.</summary>
    /// <exception cref="IOException">Windows wouldn't say, as for a folder that may not be listed.</exception>
    [SupportedOSPlatform("windows")]
    internal static (string Name, FileAttributes Attributes)? Find(string path)
    {
        var data = new byte[Size];
        var found = FindFirstFileEx(path, 1 /* without the short name */, data, 0, 0, 0);
        if (found == -1)
            return Marshal.GetLastPInvokeError() is var error and not (2 or 3) // ERROR_FILE_NOT_FOUND, ERROR_PATH_NOT_FOUND
                ? throw new IOException(Marshal.GetPInvokeErrorMessage(error)) : null;
        FindClose(found);
        var name = MemoryMarshal.Cast<byte, char>(data.AsSpan(NameAt, NameLength * 2));
        return (name[..name.IndexOf('\0')].ToString(), (FileAttributes)BinaryPrimitives.ReadInt32LittleEndian(data));
    }

    [LibraryImport("kernel32.dll", EntryPoint = "FindFirstFileExW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial nint FindFirstFileEx(string name, int level, [Out] byte[] data, int search, nint filter, uint flags);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool FindClose(nint found);
}
