using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace HexIDE.Runtime.Net;

/// <summary>
/// The connections a running program has open (#6394). It connects to other computers and never listens: nothing here waits for anybody to
/// call. All of them end with the run, however that ends, and afterwards there are no new ones.
/// </summary>
internal sealed class ProgramConnections
{
    /// <summary>
    /// The environment variable that takes a program's connections away: set to anything but 0, every one fails as on a computer without a
    /// network. HexIDE's tests and the machines that run collections of other people's programs set it. A program that HexIDE starts gets it too.
    /// </summary>
    internal const string OffVariable = "HEXIDE_NO_CONNECTIONS";

    private readonly List<ProgramConnection> open = [];
    private bool ended;

    /// <summary>Whether <see cref="OffVariable"/>, with this value, takes connections away.</summary>
    internal static bool AreOff(string? value) => value is not (null or "" or "0");

    /// <summary>Whether the program gets any. Read once, as the run begins.</summary>
    internal bool AreOn { get; set; } = !AreOff(Environment.GetEnvironmentVariable(OffVariable));

    /// <summary>Whether the program's user has been told that there are none.</summary>
    internal bool SaidOff { get; set; }

    /// <summary>Finds a name's addresses, by asking the system.</summary>
    internal Func<string, CancellationToken, Task<IPAddress[]>> FindHost { get; set; } =
        static (host, stop) => Dns.GetHostAddressesAsync(host, AddressFamily.InterNetwork, stop);

    /// <summary>How many the program has asked for. Nothing but its own <c>Connect</c> asks.</summary>
    internal int Asked { get; private set; }

    internal int OpenCount => open.Count;

    /// <summary>What a connection holds that the program hasn't fetched, before it stops reading.</summary>
    internal long Limit { get; set; } = ProgramConnection.DefaultLimit;

    /// <summary>Makes one, which goes out from <paramref name="localPort"/>, or from any where that is 0. It connects to nothing yet.</summary>
    /// <exception cref="SocketException">The port is in use, or the run is over.</exception>
    internal ProgramConnection Begin(int localPort)
    {
        Asked++;
        if (ended)
            throw new SocketException((int)SocketError.OperationAborted);
        var connection = new ProgramConnection(this, localPort, closed => open.Remove(closed));
        open.Add(connection);
        return connection;
    }

    /// <summary>
    /// The run is over: every connection closes at once, and there are no more. <paramref name="byError"/>: a run-time error's box comes up, and
    /// in VB6 what the program sent goes out while it does (measured). Here the system gets as much of it as it takes at once.
    /// </summary>
    internal void End(bool byError = false)
    {
        ended = true;
        foreach (var connection in open.ToArray())
        {
            if (byError)
                connection.SendNow();
            connection.Close();
        }
    }
}

/// <summary>
/// One connection to another computer. It knows nothing of VB6: <see cref="BuiltinControls.VBWinsock"/> says when it reads and sends, which is
/// when the program is idle or in <c>DoEvents</c>. Everything is called on the program's thread. What waits, waits in the system.
/// </summary>
internal sealed class ProgramConnection
{
    internal const int PieceSize = 65536;

    private const int SmallPiece = 4096;

    /// <summary>64 MB, a decision: VB6's Winsock showed no limit up to there. A program that waits for the whole of something needs room.</summary>
    internal const long DefaultLimit = 64L * 1024 * 1024;

    /// <summary>What <see cref="TakeArrived"/> found.</summary>
    internal enum Taken { Nothing, Data, End }

    private readonly Action<ProgramConnection> closed;
    private readonly Func<string, CancellationToken, Task<IPAddress[]>> findHost;
    // None where connections are off.
    private readonly Socket? socket;
    private readonly CancellationTokenSource ending = new();
    private readonly LinkedList<ReadOnlyMemory<byte>> held = [];
    private readonly LinkedList<ReadOnlyMemory<byte>> toSend = [];
    private long heldCount;
    private bool connected, pieceUnderWay;

    /// <summary>In how many pieces it keeps what waits. For tests.</summary>
    internal int PieceCount => held.Count;

    internal ProgramConnection(ProgramConnections of, int localPort, Action<ProgramConnection> closed)
    {
        (Limit, findHost, this.closed) = (of.Limit, of.FindHost, closed);
        if (!of.AreOn)
            return;
        // A stream is TCP without saying so. Said, .NET sets SO_REUSEADDR by itself when it binds outside Windows (measured), and a port in use
        // looks free.
        socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Unspecified);
        if (localPort == 0)
            return;
        try
        {
            // Never SO_REUSEADDR: on Windows it lets one program take another's port. This is its opposite there.
            if (OperatingSystem.IsWindows())
                socket.ExclusiveAddressUse = true;
            socket.Bind(new IPEndPoint(IPAddress.Any, localPort));
        }
        catch (SocketException)
        {
            socket.Dispose();
            throw;
        }
    }

    internal long Limit { get; }

    internal bool IsClosed { get; private set; }

    // What a computer without a network says.
    private Socket Wire => socket ?? throw new SocketException((int)SocketError.NetworkUnreachable);

    /// <summary>The other computer's address, once it's known.</summary>
    internal IPAddress? RemoteAddress { get; private set; }

    /// <summary>The port it goes out from, once it's connected.</summary>
    internal int LocalPort { get; private set; }

    internal long Handle => IsClosed || socket is null ? -1 : socket.Handle;

    /// <summary>
    /// What was taken in and wasn't fetched. What the system still has isn't counted, and can't be fetched yet: as in VB6 (measured).
    /// </summary>
    internal long Waiting => heldCount;

    /// <summary>Nothing more is read until the program fetches some of it, so the other side has to wait. Nothing is lost.</summary>
    internal bool IsFull => heldCount >= Limit;

    internal long Unsent { get; private set; }

    private int Available
    {
        get
        {
            try
            {
                return Wire.Available;
            }
            catch (SocketException)
            {
                return 0;
            }
        }
    }

    /// <summary>The address that <paramref name="host"/> writes out, without asking anybody, or null for a name.</summary>
    internal static IPAddress? AddressIn(string host) =>
        IPAddress.TryParse(host.TrimEnd(' '), out var address) && address.AddressFamily == AddressFamily.InterNetwork ? address : null;

    /// <summary>
    /// Finds the address of a name. Without one it's this computer, as in VB6 (measured). An address written wrong, with a space before it or as
    /// http://, is a name that nobody has. The system does it, and on Linux and macOS it can't be stopped there: a pool thread then waits for its
    /// answer, which nobody takes.
    /// </summary>
    internal async Task FindAsync(string host)
    {
        _ = Wire;
        if (host.Length == 0)
        {
            RemoteAddress = IPAddress.Loopback;
            return;
        }
        // No name has these, as in "http://example", " 127.0.0.1" or "::1". Windows says so at once, and Linux would ask a name server.
        // And none is longer than 255.
        if (host.Length > 255 || host.AsSpan().IndexOfAny(" /:\\\0") >= 0)
            throw new SocketException((int)SocketError.HostNotFound);
        IPAddress[] found;
        try
        {
            var lookup = findHost(host, ending.Token);
            // After Close nobody waits for it any more, and it may still fail.
            _ = lookup.ContinueWith(static late => late.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
            found = await lookup.WaitAsync(ending.Token);
        }
        catch (ArgumentException)
        {
            // What can't be written as a name in the first place.
            throw new SocketException((int)SocketError.HostNotFound);
        }
        RemoteAddress = found.Length > 0 ? found[0] : throw new SocketException((int)SocketError.NoData);
    }

    internal async Task ConnectAsync(IPAddress address, int port)
    {
        RemoteAddress = address;
        await Wire.ConnectAsync(new IPEndPoint(address, port), ending.Token);
        // Reading and sending never wait, so the program's thread doesn't.
        Wire.Blocking = false;
        LocalPort = ((IPEndPoint)Wire.LocalEndPoint!).Port;
        connected = true;
    }

    /// <summary>Waits until something has arrived, or the other side has closed, and takes nothing (measured, on Windows and Linux).</summary>
    internal async Task ArrivalAsync()
    {
        try
        {
            await Wire.ReceiveAsync(Memory<byte>.Empty, SocketFlags.None, ending.Token);
        }
        catch (SocketException) when (!IsClosed)
        {
            // The other side reset it. TakeArrived finds that out.
        }
    }

    /// <summary>Takes in one piece of what has arrived, as far as the limit leaves room: 64 KB at most, as in VB6 (measured).</summary>
    internal Taken TakeArrived()
    {
        if (IsFull)
            return Taken.Nothing;
        if (IsClosed)
            return Taken.End;
        var piece = new byte[Math.Min(PieceSize, Math.Min(Limit - heldCount, Math.Max(1, Available)))];
        int count;
        try
        {
            count = Wire.Receive(piece);
        }
        catch (SocketException e) when (e.SocketErrorCode == SocketError.WouldBlock)
        {
            return Taken.Nothing;
        }
        catch (SocketException)
        {
            return Taken.End;
        }
        if (count == 0)
            return Taken.End;
        // Small ones are put together, or a side that sends byte by byte would make us keep a hundred times what the limit says.
        if (held.Last is { } last && last.Value.Length + count <= SmallPiece)
            last.Value = (byte[])[.. last.Value.Span, .. piece.AsSpan(0, count)];
        else
            held.AddLast(piece.AsMemory(0, count));
        heldCount += count;
        return Taken.Data;
    }

    /// <summary>The first <paramref name="count"/> bytes that wait, or as many as there are. They stay until <see cref="Drop"/>.</summary>
    internal byte[] Peek(long count)
    {
        var fetched = new byte[Math.Min(count, heldCount)];
        var at = 0;
        foreach (var piece in held)
        {
            if (at == fetched.Length)
                break;
            var part = piece[..Math.Min(piece.Length, fetched.Length - at)];
            part.CopyTo(fetched.AsMemory(at));
            at += part.Length;
        }
        return fetched;
    }

    /// <summary>The program has the first <paramref name="count"/> bytes that <see cref="Peek"/> gave.</summary>
    internal void Drop(int count)
    {
        heldCount -= count;
        while (count > 0)
        {
            var part = Math.Min(count, held.First!.Value.Length);
            TakeOff(held, part);
            count -= part;
        }
    }

    // The first piece without its first bytes, or none of it if that's all of it.
    private static void TakeOff(LinkedList<ReadOnlyMemory<byte>> pieces, int count)
    {
        var first = pieces.First!.Value;
        pieces.RemoveFirst();
        if (count < first.Length)
            pieces.AddFirst(first[count..]);
    }

    /// <summary>Keeps <paramref name="data"/> to be sent. Nothing goes out yet.</summary>
    internal void Queue(byte[] data)
    {
        toSend.AddLast(data);
        Unsent += data.Length;
    }

    /// <summary>
    /// Gives the system as much as it takes without waiting. Returns how much that was. Piece by piece: Windows takes a single send whole,
    /// whatever its size, and after a Close the other side would still get all of it.
    /// </summary>
    internal long SendNow()
    {
        long sent = 0;
        try
        {
            while (!IsClosed && !pieceUnderWay && toSend.First is { } piece)
            {
                var count = Wire.Send(piece.Value.Span[..Math.Min(piece.Value.Length, PieceSize)]);
                Sent(count);
                sent += count;
            }
        }
        catch (SocketException)
        {
            // It takes no more for now, or the connection is gone, which reading finds out.
        }
        return sent;
    }

    /// <summary>Waits until the system takes some more, and gives it one piece. Returns how much it took.</summary>
    internal async Task<int> SendPieceAsync()
    {
        var piece = toSend.First!.Value;
        pieceUnderWay = true;
        try
        {
            var count = await Wire.SendAsync(piece[..Math.Min(piece.Length, PieceSize)], SocketFlags.None, ending.Token);
            Sent(count);
            return count;
        }
        finally
        {
            pieceUnderWay = false;
        }
    }

    private void Sent(int count)
    {
        TakeOff(toSend, count);
        Unsent -= count;
    }

    /// <summary>
    /// Closes it at once. What the system has taken still goes out, and what hasn't been given to it doesn't, as in VB6 (measured).
    /// </summary>
    internal void Close()
    {
        if (IsClosed)
            return;
        IsClosed = true;
        if (connected)
            try
            {
                // Without this, closing while ArrivalAsync waits resets the connection, and the other side loses what was sent (measured).
                Wire.Shutdown(SocketShutdown.Send);
                // And macOS resets it when something unread is left (measured). So what's here goes, and nothing more is waited for. If the
                // other side is still sending, every system cuts it off.
                if (Available is > 0 and var unread)
                {
                    var rest = new byte[PieceSize];
                    while (unread > 0 && Wire.Receive(rest) is > 0 and var count)
                        unread -= count;
                }
            }
            catch (SocketException)
            {
                // The other side was faster.
            }
        ending.Cancel();
        socket?.Dispose();
        closed(this);
    }
}
