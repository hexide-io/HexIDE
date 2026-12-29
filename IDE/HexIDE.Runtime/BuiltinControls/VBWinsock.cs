using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading.Tasks;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using HexIDE.Runtime.Components.InBox;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.Net;
using HexIDE.Runtime.Utils;

namespace HexIDE.Runtime.BuiltinControls;

/// <summary>
/// MSWINSCK.OCX's Winsock (#6394), as far as it goes out: <c>Connect</c>, <c>SendData</c>, <c>GetData</c>, <c>PeekData</c> and <c>Close</c>
/// over TCP. Waiting for others to connect (<c>Listen</c>, <c>Accept</c>, <c>Bind</c>) and UDP stop the program and name the issue.
/// </summary>
/// <remarks>
/// <para>
/// Measured on VB6 SP6 (the oracle's "In-box controls: the Winsock"): <b>it only does something while the program is idle or in
/// <c>DoEvents</c>.</b> So everything it hears from the network waits its turn in the program's <see cref="EventPump"/>: only there does
/// <c>State</c> change, is what has arrived taken in, and does what was sent go out. While the program works, or is paused in the debugger,
/// the system holds what comes, and the other side waits once its buffer is full.
/// </para>
/// <para>
/// Four things differ from VB6 on purpose. What isn't fetched has a limit (<see cref="ProgramConnection.DefaultLimit"/>). After a pause in the
/// debugger the events come, where VB6's IDE loses them and all that arrives later. While a <c>MsgBox</c> is up they wait, as a Timer's do.
/// What was sent goes out then, or a program that closes after the box would lose it.
/// While data comes without a pause, clicks and Timers get in between two <c>DataArrival</c> events, where VB6 holds them back until the end.
/// </para>
/// </remarks>
public sealed class VBWinsock : PendingControl
{
    private const short Closed = 0, Bound = 1, FindingHost = 4, Connecting = 6, Connected = 7, OtherSideClosed = 8, Failed = 9;

    private static readonly VBStandardError BadState = new(40006, "Wrong protocol or connection state for the requested transaction or request"),
        InvalidOperation = new(40020, "Invalid operation at current state"), OutOfRange = new(40014, "The argument passed to a function was not in the correct format or in the specified range"),
        Unsupported = new(40018, "Unsupported variant types"),
        InvalidPropertyValue = new(380, "Invalid property value");

    private short state = Closed;
    private string remoteHost = "", remoteAddress = "";
    private long remotePort, localPort;
    private short protocol;
    private ProgramConnection? connection;
    private VBProgram? program;
    private bool sending, waitsForRoom, saidFull;

    internal override PendingComponentClass Class => PendingComponentClass.Winsock;

    /// <summary>What the form's file says, or another element of its control array has.</summary>
    internal void Start(string host, long port, long fromPort, short overProtocol) =>
        (remoteHost, remotePort, localPort, protocol) = (host, port, fromPort, overProtocol);

    internal void CopyTo(VBWinsock element) => element.Start(remoteHost, remotePort, localPort, protocol);

    internal override bool TryRead(string member, out Vb6Value value)
    {
        value = member.ToUpperInvariant() switch
        {
            "STATE" => new Vb6Value((int)state),
            "REMOTEHOST" => new Vb6Value(remoteHost),
            "REMOTEPORT" => new Vb6Value(remotePort),
            "REMOTEHOSTIP" => new Vb6Value(remoteAddress),
            "LOCALPORT" => new Vb6Value(connection is { LocalPort: > 0, IsClosed: false } ? connection.LocalPort : localPort),
            "LOCALHOSTNAME" => new Vb6Value(Environment.MachineName),
            "LOCALIP" => new Vb6Value(LocalAddress()),
            "PROTOCOL" => new Vb6Value((long)protocol),
            "SOCKETHANDLE" => new Vb6Value(connection?.Handle ?? -1),
            "BYTESRECEIVED" => new Vb6Value(connection?.Waiting ?? 0),
            _ => default,
        };
        return value.Value is not null;
    }

    // This computer's own settings, and no lookup: the debugger reads it too. A browser doesn't tell. A program shows it to tell somebody where to
    // connect, so a card with a way out goes before those of virtual machines and the like. What VB6 says with several cards wasn't asked.
    private static string LocalAddress() => ((OperatingSystem.IsBrowser() ? [] : NetworkInterface.GetAllNetworkInterfaces())
        .Where(card => card.OperationalStatus == OperationalStatus.Up && card.NetworkInterfaceType != NetworkInterfaceType.Loopback)
        .Select(card => card.GetIPProperties()).OrderByDescending(HasGateway).SelectMany(card => card.UnicastAddresses).Select(each => each.Address)
        .FirstOrDefault(address => address.AddressFamily == AddressFamily.InterNetwork) ?? IPAddress.Loopback).ToString();

    internal static bool HasGateway(IPInterfaceProperties card) => card.GatewayAddresses
        .Any(gateway => gateway.Address.AddressFamily == AddressFamily.InterNetwork && !gateway.Address.Equals(IPAddress.Any));

    internal override bool TryWrite(string member, Vb6Value value)
    {
        var name = member.ToUpperInvariant();
        if (name is "STATE" or "BYTESRECEIVED" or "REMOTEHOSTIP" or "LOCALIP" or "LOCALHOSTNAME" or "SOCKETHANDLE")
            throw new VBRunTimeException(VBStandardError.PropertySetCantBeUsedWithAReadOnlyProperty);
        if (name is not ("REMOTEHOST" or "REMOTEPORT" or "LOCALPORT" or "PROTOCOL"))
            return false;
        var text = name == "REMOTEHOST" ? VB6BuiltIns.TextOf(value) : "";
        var number = name == "REMOTEHOST" ? 0 : NumberOf(value);
        if (state is not Closed)
            throw ErrorOf(InvalidOperation);
        switch (name)
        {
            case "REMOTEHOST":
                remoteHost = text;
                break;
            case "REMOTEPORT":
                remotePort = number is >= 0 and <= 65535 ? number : throw ErrorOf(OutOfRange);
                break;
            case "LOCALPORT":
                localPort = number is >= 0 and <= 65535 ? number : throw ErrorOf(InvalidPropertyValue);
                break;
            default:
                protocol = number is 0 or 1 ? (short)number : throw new VBRunTimeException(InvalidPropertyValue);
                break;
        }
        return true;
    }

    private static long NumberOf(Vb6Value value) => Convert.ToInt64(VB6BuiltIns.NumericArgument(value, Vb6Value.ValueType.Long).Value);

    /// <summary>Whether <paramref name="method"/> writes into the variable it's given.</summary>
    internal static bool WritesInto(string method) =>
        method.Equals("GetData", StringComparison.OrdinalIgnoreCase) || method.Equals("PeekData", StringComparison.OrdinalIgnoreCase);

    internal override bool TryCall(string method, IReadOnlyList<Vb6Value> arguments)
    {
        switch (method.ToUpperInvariant())
        {
            case "CONNECT":
                Require(arguments, 0, 2);
                Connect(arguments);
                return true;
            case "SENDDATA":
                Require(arguments, 1, 1);
                SendData(arguments[0]);
                return true;
            case "GETDATA":
                Require(arguments, 1, 3);
                Fetch(arguments, keep: false);
                return true;
            case "PEEKDATA":
                Require(arguments, 1, 3);
                Fetch(arguments, keep: true);
                return true;
            case "CLOSE":
                Require(arguments, 0, 0);
                CloseConnection();
                return true;
            default:
                return false;
        }
    }

    private static void Require(IReadOnlyList<Vb6Value> arguments, int least, int most)
    {
        if (arguments.Count < least || least > 0 && arguments[0].IsMissing)
            throw new VBCompileErrorException("Argument not optional");
        if (arguments.Count > most)
            throw new VBCompileErrorException("Wrong number of arguments or invalid property assignment");
    }

    private protected override string WhyNot(string member) => member.ToUpperInvariant() switch
    {
        "LISTEN" or "ACCEPT" or "BIND" => "a program can connect to another computer, but it can't wait for others to connect yet",
        "CONNECT" or "SENDDATA" or "GETDATA" or "PEEKDATA" or "CLOSE" => "it's called here for what it returns, and HexIDE can't do that yet",
        _ => "HexIDE's Winsock doesn't have that yet",
    };

    private void RefuseUdp(string member)
    {
        if (protocol != 0)
            throw Stop(member, "a program can't use UDP yet, only TCP");
    }

    private void Connect(IReadOnlyList<Vb6Value> arguments)
    {
        RefuseUdp("Connect");
        if (OperatingSystem.IsBrowser())
            throw Stop("Connect", "a program that runs in a browser can't connect to another computer");
        if (state is not Closed)
            throw ErrorOf(InvalidOperation);
        if (arguments.Count > 0 && !arguments[0].IsMissing)
            remoteHost = VB6BuiltIns.TextOf(arguments[0]);
        if (arguments.Count > 1 && !arguments[1].IsMissing)
            remotePort = PortOf(arguments[1]);
        if (remotePort == 0)
        {
            state = Bound;
            throw ErrorOf(SocketError.AddressNotAvailable);
        }
        // Only a damaged form's file has these.
        if (remotePort is < 0 or > 65535 || localPort is < 0 or > 65535)
            throw ErrorOf(OutOfRange);
        program = this.FindLogicalAncestorOfType<IFormView>()?.Context.Program
            ?? throw new NotImplementedException("A Winsock needs a program of forms, which this host doesn't run (#6394).");
        var connections = program.Interpreter.BuiltIns.Connections;
        ProgramConnection begun;
        try
        {
            begun = connections.Begin((int)localPort);
        }
        catch (SocketException refused)
        {
            throw ErrorOf(refused.SocketErrorCode);
        }
        connection = begun;
        if (!connections.AreOn && !connections.SaidOff)
        {
            connections.SaidOff = true;
            Say($"{ProgramConnections.OffVariable} is set, so this program gets no connection.");
        }
        var address = ProgramConnection.AddressIn(remoteHost);
        state = address is null ? FindingHost : Connecting;
        Dial(begun, remoteHost, address, (int)remotePort).ListenErrors();
    }

    private static long PortOf(Vb6Value value)
    {
        long port;
        try
        {
            port = NumberOf(value);
        }
        catch (VBRunTimeException)
        {
            // Connect's own error for a text that is no number, where setting RemotePort is 13 (measured).
            throw ErrorOf(Unsupported);
        }
        return port is >= 0 and <= 65535 ? port : throw ErrorOf(OutOfRange);
    }

    private async Task Dial(ProgramConnection dialled, string host, IPAddress? address, int port)
    {
        try
        {
            if (address is null)
            {
                await dialled.FindAsync(host);
                address = dialled.RemoteAddress!;
                InTurn(dialled, "Connect", () => state = Connecting);
            }
            await dialled.ConnectAsync(address, port);
        }
        catch (Exception ended) when (dialled.IsClosed && ended is OperationCanceledException or ObjectDisposedException or SocketException)
        {
            return;
        }
        catch (SocketException refused)
        {
            InTurn(dialled, "Error", () => Fail(refused.SocketErrorCode));
            return;
        }
        InTurn(dialled, "Connect", () =>
        {
            state = Connected;
            remoteAddress = address.ToString();
            WaitForMore(dialled).ListenErrors();
            Raise(dialled, "Connect");
        });
    }

    // Behind what the program is doing now, and only if it hasn't closed the connection by then, or begun another. First runs in any case.
    private void InTurn(ProgramConnection of, string eventName, Action step, Action? first = null)
    {
        if (program is not { Events: var events })
            return;
        using var behind = events.Posting();
        events.Raise($"{VBProps.GetName(this)}_{eventName}", () =>
        {
            // Only the step waits its turn. In an idle program it runs right here, and what its handlers set off runs inside them.
            behind.Dispose();
            first?.Invoke();
            if (ReferenceEquals(of, connection) && !of.IsClosed)
                step();
            return Task.CompletedTask;
        });
    }

    // An event of a connection that the program has closed meanwhile isn't raised. Once one handler has it, every other gets it too, though the
    // first one closes the connection (measured).
    private void Raise(ProgramConnection of, string eventName, params Vb6Value[] arguments)
    {
        var taken = false;
        foreach (var handler in Handlers(eventName))
            handler.Root.ExecuteEvent(handler.Name, () => WithIndex(handler, arguments), when: () => taken = taken || ReferenceEquals(of, connection));
    }

    private List<ControlEvents.Handler> Handlers(string eventName) =>
        ControlEvents.Handlers(this, this.FindLogicalAncestorOfType<IModuleExecutionRoot>(), eventName);

    private Vb6Value[] WithIndex(ControlEvents.Handler handler, Vb6Value[] arguments) =>
        handler.Own && VBProps.GetIndex(this) is { } index ? [new Vb6Value(index), .. arguments] : arguments;

    private async Task WaitForMore(ProgramConnection from)
    {
        try
        {
            await from.ArrivalAsync();
            await LetInputIn();
        }
        catch (Exception ended) when (ended is OperationCanceledException or ObjectDisposedException or SocketException)
        {
            return;
        }
        InTurn(from, "DataArrival", () => Arrived(from));
    }

    // One DoEvents takes in what has arrived meanwhile in one go (measured), up to this many pieces and milliseconds.
    private const int InOneGo = 8, AtMost = 50;

    private int inOneGo, doEventsCount;
    private long begun;

    // What's awaited comes back ahead of the keys and clicks that wait. While data keeps coming, none would get in, as in VB6 (measured in an idle
    // program), where only the program stands still. Here the whole IDE would, with its Stop, and a loop with DoEvents would never go on.
    private Task LetInputIn()
    {
        if (program is not { Events: var events })
            return Task.CompletedTask;
        if (events.IsInDoEvents)
        {
            if (doEventsCount != events.DoEventsCount)
                (doEventsCount, inOneGo, begun) = (events.DoEventsCount, 0, Environment.TickCount64);
            if (++inOneGo < InOneGo && Environment.TickCount64 - begun < AtMost)
                return Task.CompletedTask;
        }
        return EventPump.YieldToInput();
    }

    private void Arrived(ProgramConnection from)
    {
        var taken = from.TakeArrived();
        if (taken == ProgramConnection.Taken.End)
        {
            // A reset looks the same to a program (measured).
            state = OtherSideClosed;
            Raise(from, "Close");
            return;
        }
        if (taken == ProgramConnection.Taken.Data)
            Raise(from, "DataArrival", new Vb6Value(from.Waiting));
        // The handler has begun, and may be in DoEvents by now: there the next one comes inside it (measured).
        if (ReferenceEquals(from, connection) && !from.IsClosed)
            ReadOn(from);
    }

    // Waits for more, unless too much is waiting to be fetched already.
    private void ReadOn(ProgramConnection from)
    {
        waitsForRoom = from.IsFull;
        if (!waitsForRoom)
            WaitForMore(from).ListenErrors();
        else if (!saidFull)
        {
            saidFull = true;
            SayFull(from.Limit);
        }
    }

    // Or nobody would find out why the program stands still. A made program has no Immediate window.
    private void SayFull(long limit)
    {
        var index = VBProps.GetIndex(this) is { } element ? $"({element})" : "";
        Say($"{VBProps.GetName(this)}{index} has {limit / (1024 * 1024)} MB that the program hasn't fetched. It receives no more until the program calls GetData.");
    }

    // On a line of its own in Immediate.
    private void Say(string line)
    {
        var host = program!.StandardLibrary;
        host.DebugWrite($"{(host.DebugColumn > 0 ? "\r\n" : "")}{line}\r\n");
    }

    private void SendData(Vb6Value data)
    {
        RefuseUdp("SendData");
        if (state is not Connected)
            throw ErrorOf(BadState);
        var bytes = BytesOf(data);
        if (bytes.Length == 0)
            return;
        connection!.Queue(bytes);
        if (sending)
            return;
        sending = true;
        SendInTurn(connection, 0);
    }

    // What VB6 sends goes out while the program is idle, in DoEvents or showing a box or a dialog (measured). No queued step runs under those
    // here, so the bytes go without it, and the events follow once the window is answered.
    private void SendInTurn(ProgramConnection by, long already)
    {
        var events = program!.Events;
        var overtaken = false;
        void UnderWindow()
        {
            // All of it is out already, but the program may give it more before the next box.
            if (!by.IsClosed && by.Unsent == 0)
                return;
            events.WindowAwaited -= UnderWindow;
            if (by.IsClosed)
                return;
            overtaken = true;
            already += by.SendNow();
            if (by.Unsent > 0)
                SendRest(by, already).ListenErrors();
            else
                SendInTurn(by, already);
        }
        events.WindowAwaited += UnderWindow;
        InTurn(by, "SendProgress", () =>
        {
            if (!overtaken)
                Send(by, already);
        }, first: () => events.WindowAwaited -= UnderWindow);
    }

    private static byte[] BytesOf(Vb6Value data)
    {
        if (data.Value is VBArray array)
            return array.ElementType == Vb6Value.ValueType.Byte ? [.. array.EnumerateElements().Select(each => (byte)each.Value!)]
                : throw ErrorOf(Unsupported);
        // An object without a default member sends nothing, and says nothing (measured on a Collection and on Nothing).
        if (data.IsNull || !data.HeldAsVariant && BasicInterpreter.IsObjectResult(data))
            return [];
        // CVErr(5) is the Long that VB6 has for it, &H800A0005.
        if (data.Type == Vb6Value.ValueType.Error)
            data = new Vb6Value((long)unchecked((int)(0x800A0000 + (ushort)data.Value!)));
        if (data.Type == Vb6Value.ValueType.String)
            return VB6BuiltIns.BytesInCodePage((string)data.Value!, "SendData");
        if (WinsockFetch.SizeOf(data.Type) == 0)
            throw ErrorOf(Unsupported);
        var writer = new VbRecordFormat.Writer();
        VbRecordFormat.WriteTyped(writer, data, data.Type, prefixed: false);
        return writer.ToArray();
    }

    private void Send(ProgramConnection by, long already)
    {
        var sent = already + by.SendNow();
        var left = by.Unsent;
        sending = left > 0;
        if (sending)
            SendRest(by, 0).ListenErrors();
        if (sent > 0)
            Raise(by, "SendProgress", new Vb6Value(sent), new Vb6Value(left));
        if (left == 0)
            Raise(by, "SendComplete");
    }

    private async Task SendRest(ProgramConnection by, long already)
    {
        try
        {
            do
            {
                already += await by.SendPieceAsync();
                await LetInputIn();
            }
            while (by.Unsent > 0 && program is { Events.IsAwaitingWindow: true });
        }
        catch (Exception ended) when (ended is OperationCanceledException or ObjectDisposedException or SocketException)
        {
            // Closed. If the other side did it, reading finds that out.
            return;
        }
        SendInTurn(by, already);
    }

    private void Fetch(IReadOnlyList<Vb6Value> arguments, bool keep)
    {
        var member = keep ? "PeekData" : "GetData";
        RefuseUdp(member);
        if (state is not Connected)
            throw ErrorOf(BadState);
        // CallByName hands values on, and the bytes would be gone without a word. What VB6 does there wasn't asked.
        if (arguments is not CallArgumentValues { KeepsVariables: true })
            throw Stop(member, "through CallByName it isn't known what it's to write into");
        try
        {
            WinsockFetch.Into(program!.Interpreter.ExecutionContext.State, connection!, arguments, keep);
        }
        catch (NotImplementedException cantHold)
        {
            // Bits that VB6's Boolean or Date keeps and HexIDE's can't, or a text in a double-byte code page.
            throw new NotImplementedException($"{VBProps.GetName(this)}.{member}: {cantHold.Message}", cantHold);
        }
        if (waitsForRoom && !connection!.IsFull)
            ReadOn(connection);
    }

    // The socket stays until the program calls Close, or ends (measured: SocketHandle still answers).
    private void Fail(SocketError number)
    {
        state = Failed;
        var error = ErrorOf(number).Error;
        // Error(Number, Description, Scode, Source, HelpFile, HelpContext, CancelDisplay): the last one comes back (measured: True as it arrives,
        // and only a handler that sets it to False gets a box).
        Vb6Value[] arguments = [new(error.ErrNo), new(error.Description), new((long)unchecked((int)(0x800A0000 + (uint)error.ErrNo))), new(Library), new(""), new(0L), new(true)];
        foreach (var handler in Handlers("Error"))
        {
            var given = WithIndex(handler, arguments);
            handler.Root.ExecuteEventByRef(handler.Name, given, given.Length - 1, cancel =>
            {
                if (cancel.Value is false)
                    ShowError(error.Description);
            });
        }
    }

    // VB6's title is the library's whole path.
    private const string Library = "MSWINSCK.OCX";

    private void ShowError(string description)
    {
        var events = program!.Events;
        events.Raise($"{VBProps.GetName(this)}_Error", async () => await program.Interpreter.CallBuiltIn("MsgBox", [new(description), new(0), new(Library)], compareText: false));
    }

    private static VBRunTimeException ErrorOf(SocketError error) => ErrorOf(new VBStandardError((int)error, WinsockErrors.Describe((int)error)));

    /// <summary>An error of the control's own, which says so in Err.Source (measured).</summary>
    internal static VBRunTimeException ErrorOf(VBStandardError error) => new(error) { VbSource = "Winsock" };

    /// <summary>The program's <c>Close</c>, and the end of the control: no event follows.</summary>
    private void CloseConnection()
    {
        (state, sending, waitsForRoom, saidFull) = (Closed, false, false, false);
        connection?.Close();
        connection = null;
    }

    /// <summary>The form unloads, and its Winsocks close with it, without an event (measured).</summary>
    internal static void FormUnloaded(ILogical form)
    {
        foreach (var winsock in form.GetLogicalDescendants().OfType<VBWinsock>().ToList())
            winsock.CloseConnection();
    }

    // Unload Winsock1(2), or Controls.Remove. A control can also be moved from one parent to another, so it's asked again afterwards.
    protected override void OnDetachedFromLogicalTree(LogicalTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromLogicalTree(e);
        if (connection is not null)
            Dispatcher.UIThread.Post(() =>
            {
                if (!((ILogical)this).IsAttachedToLogicalTree)
                    CloseConnection();
            });
    }
}

/// <summary>What the library says of its error numbers.</summary>
internal static class WinsockErrors
{
    private static readonly Dictionary<int, string> Texts = new()
    {
        [10004] = "The operation is canceled",
        [10014] = "Invalid argument",
        [10035] = "Socket is non-blocking and the specified operation will block",
        [10036] = "A blocking winsock operation is in progress",
        [10037] = "The operation is completed. No blocking operation is in progress.",
        [10038] = "The descriptor is not a socket",
        [10040] = "The datagram is too large to fit into the buffer and is truncated",
        [10043] = "The specified port is not supported",
        [10048] = "Address in use",
        [10049] = "Address is not available from the local machine",
        [10050] = "Network subsystem failed",
        [10051] = "The network cannot be reached from this host at this time",
        [10052] = "Connection has timed out when SO_KEEPALIVE is set",
        [10053] = "Connection is aborted due to timeout or other failure",
        [10054] = "The connection is reset by remote side",
        [10055] = "No buffer space is available",
        [10056] = "Socket is already connected",
        [10057] = "Socket is not connected",
        [10058] = "Socket has been shut down",
        [10060] = "The attempt to connect timed out",
        [10061] = "Connection is forcefully rejected",
        [10093] = "WinsockInit should be called first",
        [11001] = "Authoritative answer: Host not found",
        [11002] = "Non-Authoritative answer: Host not found",
        [11003] = "Non-recoverable errors",
        [11004] = "Valid name, no data record of requested type",
    };

    // Windows' own text for a number the library has none for, such as 10065, no route to the host. What VB6 says there wasn't asked.
    internal static string Describe(int number) => Texts.GetValueOrDefault(number) ?? new SocketException(number).Message;
}
