using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace HexIDE.Runtime.Interpreter;

/// <summary>
/// A file open <c>For Append</c> that another program may write to as well (#8762). What's printed waits here, and goes to wherever the file
/// ends when it's written out, in one piece that ends with a line, so two programs that keep one log open don't write over or into each
/// other's lines. VB6's go on from where the file ended at their <c>Open</c>, and the last to close wins (measured,
/// docs/vb6-fidelity-oracle/open-and-a-file-another-program-has-open.md). That's a fault in VB6, and isn't copied.
/// </summary>
internal sealed partial class SharedAppendStream : Stream
{
    // Written out from 4 KB on, as a FileStream does, but only up to the last line's end while what's left is short.
    private const int Enough = 4096, TooLong = 1 << 16;

    private readonly SafeFileHandle file;
    // On Linux and macOS, a second handle to the file, on which the system puts every write at the end.
    private readonly SafeFileHandle? atEnd;
    private byte[] waiting = new byte[Enough * 2];
    private int count;
    // How much of it is whole lines.
    private int lines;
    private long position;
    // After a Seek statement to anywhere but the end, text goes where the program said.
    private bool placed;

    public SharedAppendStream(string path, FileShare share)
    {
        file = File.OpenHandle(path, FileMode.OpenOrCreate, FileAccess.Write, share);
        try
        {
            position = RandomAccess.GetLength(file);
            if (OperatingSystem.IsLinux())
                atEnd = OpenAtEnd(path, 0x400, 0x80000);
            else if (OperatingSystem.IsMacOS())
                atEnd = OpenAtEnd(path, 0x8, 0x1000000);
        }
        catch
        {
            file.Dispose();
            throw;
        }
    }

    public override bool CanRead => false;
    public override bool CanSeek => true;
    public override bool CanWrite => true;

    /// <summary>The file's length as it is now, and what waits here.</summary>
    public override long Length => RandomAccess.GetLength(file) + count;

    /// <summary>Where the file ended at the <c>Open</c>, and what this program has printed since, whatever another one added.</summary>
    public override long Position
    {
        get => position;
        set
        {
            Flush();
            placed = value != Length;
            position = value;
        }
    }

    public override void Write(ReadOnlySpan<byte> bytes)
    {
        if (placed)
            RandomAccess.Write(file, bytes, position);
        else
        {
            if (count + bytes.Length > waiting.Length)
                Array.Resize(ref waiting, Math.Max(waiting.Length * 2, count + bytes.Length));
            bytes.CopyTo(waiting.AsSpan(count));
            if (bytes.LastIndexOf((byte)'\n') is var lineEnd and >= 0)
                lines = count + lineEnd + 1;
            count += bytes.Length;
            if (count >= Enough)
                WriteOut(count >= TooLong ? count : lines);
        }
        position += bytes.Length;
    }

    public override void Write(byte[] buffer, int offset, int length) => Write(buffer.AsSpan(offset, length));

    public override void Flush() => WriteOut(count);

    private void WriteOut(int length)
    {
        if (length == 0)
            return;
        AddAtEnd(waiting.AsSpan(0, length));
        waiting.AsSpan(length, count - length).CopyTo(waiting);
        count -= length;
        lines = 0;
    }

    // One call to the system, which finds the end and writes there with nobody in between.
    private void AddAtEnd(ReadOnlySpan<byte> bytes)
    {
        if (OperatingSystem.IsWindows())
        {
            // This offset stands for the file's end.
            var end = new Overlapped { OffsetLow = -1, OffsetHigh = -1 };
            if (!WriteFile(file, bytes, bytes.Length, out _, ref end))
                throw Failed(0x80070000);
        }
        else if (atEnd is not null)
            while (bytes.Length > 0)
            {
                var written = Write(atEnd, bytes, bytes.Length);
                if (written >= 0)
                    bytes = bytes[(int)written..];
                else if (Marshal.GetLastPInvokeError() != 4 /* EINTR */)
                    throw Failed(0);
            }
        else
            RandomAccess.Write(file, bytes, RandomAccess.GetLength(file));
    }

    protected override void Dispose(bool disposing)
    {
        if (!disposing || file.IsClosed)
            return;
        try
        {
            Flush();
        }
        finally
        {
            atEnd?.Dispose();
            file.Dispose();
        }
    }

    public override int Read(byte[] buffer, int offset, int length) => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();

    // Linux's O_APPEND and O_CLOEXEC are the same on x64 and Arm64. .NET opened the file first, and created it.
    private static SafeFileHandle OpenAtEnd(string path, int append, int closeOnExec)
    {
        var descriptor = Open(path, 1 /* O_WRONLY */ | append | closeOnExec);
        return descriptor >= 0 ? new SafeFileHandle(descriptor, ownsHandle: true) : throw Failed(0);
    }

    private static IOException Failed(uint facility)
    {
        var error = Marshal.GetLastPInvokeError();
        return new IOException(Marshal.GetPInvokeErrorMessage(error), unchecked((int)(facility | (uint)error)));
    }

    // The runtime's own NativeOverlapped can't be passed by reference without turning marshalling off for the whole assembly.
    [StructLayout(LayoutKind.Sequential)]
    private struct Overlapped
    {
        public nint Internal, InternalHigh;
        public int OffsetLow, OffsetHigh;
        public nint Event;
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WriteFile(SafeFileHandle file, ReadOnlySpan<byte> bytes, int length, out int written, ref Overlapped at);

    [LibraryImport("libc", EntryPoint = "open", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int Open(string path, int flags);

    [LibraryImport("libc", EntryPoint = "write", SetLastError = true)]
    private static partial nint Write(SafeFileHandle file, ReadOnlySpan<byte> bytes, nint length);
}
