using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using HexIDE.Runtime.BuiltinControls;

namespace HexIDE.Runtime.Components.InBox;

/// <summary>
/// The class of a control that a form can hold and that a program can't use yet, or only in part (<see cref="PendingControl"/>). The form opens, runs,
/// and is saved back as it was. The toolbox doesn't offer it.
/// </summary>
/// <remarks>
/// The members are the type libraries' (corpus/inbox-controls/typelib), and the order of the lines is the controls' own: VB6 SP6's saves in
/// corpus/inbox-controls/saved/network.
/// </remarks>
public sealed class PendingComponentClass : InBoxComponentClass
{
    private readonly Func<ComponentInstance, Control> make;
    private readonly string[] hidden;
    private readonly (int X, int Y) extent;

    private PendingComponentClass(string name, string defaultMember, RuntimeLibrary library, (int X, int Y) extent, Func<ComponentInstance, Control> make,
        string[] saved, string[] properties, string[] methods, string[] events, string[] hidden, params string[] answered)
        : base([VBProperties.LeftProperty, VBProperties.TopProperty], [], [], invisible: true)
    {
        (ControlClassName, DefaultMember, Library, this.extent, this.make, CarriedPropertyOrder, this.hidden) =
            (name, defaultMember, library, extent, make, saved, hidden);
        Members =
        [
            .. properties.Select(member => new InBoxMember(member, MemberKind.Property, MemberOrigin.Version6, saved.Contains(member), answered.Contains(member))),
            .. methods.Select(member => new InBoxMember(member, MemberKind.Method, MemberOrigin.Version6, false, answered.Contains(member))),
            .. events.Select(member => new InBoxMember(member, MemberKind.Event, MemberOrigin.Version6, false, answered.Contains(member))),
        ];
    }

    static PendingComponentClass()
    {
        VBProperties.WidthProperty.OverrideDefault<PendingComponentClass>(32);
        VBProperties.HeightProperty.OverrideDefault<PendingComponentClass>(32);
    }

    public static PendingComponentClass Winsock { get; } = new("Winsock", "RemoteHost", ControlLibraries.MSWinsockLib, (741, 741), MakeWinsock,
        saved: ["Protocol", "RemoteHost", "RemotePort", "LocalPort"],
        properties: ["Protocol", "RemoteHostIP", "LocalHostName", "LocalIP", "SocketHandle", "RemotePort", "LocalPort", "State", "BytesReceived", "RemoteHost"],
        methods: ["Connect", "Listen", "Accept", "SendData", "GetData", "PeekData", "Close", "Bind"],
        events: ["Error", "DataArrival", "Connect", "ConnectionRequest", "Close", "SendProgress", "SendComplete"],
        hidden: ["AboutBox", "_RemoteHost"],
        // All but waiting for others to connect.
        "Protocol", "RemoteHostIP", "LocalHostName", "LocalIP", "SocketHandle", "RemotePort", "LocalPort", "State", "BytesReceived", "RemoteHost",
        "Connect", "SendData", "GetData", "PeekData", "Close", "Error", "DataArrival", "SendProgress", "SendComplete");

    // Its form's file says only what isn't the default.
    private static VBWinsock MakeWinsock(ComponentInstance instance)
    {
        var winsock = new VBWinsock();
        winsock.Start(VBLoader.RawText(instance, "RemoteHost") ?? "", VBLoader.RawNumber(instance, "RemotePort") ?? 0,
            VBLoader.RawNumber(instance, "LocalPort") ?? 0, (short)(VBLoader.RawNumber(instance, "Protocol") ?? 0));
        return winsock;
    }

    public static PendingComponentClass Inet { get; } = new("Inet", "URL", ControlLibraries.InetCtlsObjects, (2646, 1323), _ => new VBInet(),
        saved: ["AccessType", "Protocol", "RemoteHost", "RemotePort", "URL", "Proxy", "Document", "UserName", "Password", "RequestTimeout"],
        properties: ["Protocol", "RemoteHost", "RemotePort", "ResponseInfo", "ResponseCode", "hInternet", "StillExecuting", "URL", "Proxy", "Document",
            "AccessType", "UserName", "Password", "RequestTimeout"],
        methods: ["OpenURL", "Execute", "Cancel", "GetChunk", "GetHeader"],
        events: ["StateChanged"],
        hidden: ["AboutBox", "_URL"]);

    // Settings has no line of its own: it's BaudRate, ParitySetting, DataBits and StopBits.
    public static PendingComponentClass MSComm { get; } = new("MSComm", "CommPort", ControlLibraries.MSCommLib, (2646, 1323), _ => new VBMSComm(),
        saved: ["CommPort", "DTREnable", "Handshaking", "InBufferSize", "InputLen", "NullDiscard", "OutBufferSize", "ParityReplace", "RThreshold", "RTSEnable",
            "BaudRate", "ParitySetting", "DataBits", "StopBits", "SThreshold", "EOFEnable", "InputMode"],
        properties: ["CDHolding", "CommID", "CommPort", "CTSHolding", "DSRHolding", "DTREnable", "Handshaking", "InBufferSize", "InBufferCount", "Break",
            "InputLen", "NullDiscard", "OutBufferSize", "OutBufferCount", "ParityReplace", "PortOpen", "RThreshold", "RTSEnable", "Settings", "SThreshold",
            "Output", "Input", "CommEvent", "EOFEnable", "InputMode"],
        methods: [],
        events: ["OnComm"],
        hidden: ["CDTimeout", "_CommPort", "CTSTimeout", "DSRTimeout", "Interval", "AboutBox"]);

    /// <summary>All of them.</summary>
    public static IReadOnlyList<PendingComponentClass> All { get; } = [Winsock, Inet, MSComm];

    public override string Name => ControlClassName;
    public override string ControlClassName { get; }
    public override RuntimeLibrary Library { get; }
    public override IReadOnlyList<InBoxMember> Members { get; }
    public override bool IsVisual => false;

    /// <summary>What VB6 writes for one read without its extents.</summary>
    public override (int X, int Y) DefaultExtent => extent;

    // It has no size to change.
    public override (int X, int Y) ExtentsToWrite(ComponentInstance instance, int? readX, int? readY) => (readX ?? extent.X, readY ?? extent.Y);

    public override IReadOnlyList<string> CarriedPropertyOrder { get; }

    /// <summary>The issue that makes it work.</summary>
    internal int Issue => Library.Controls[ControlClassName];

    /// <summary>What the control itself is as a value (measured).</summary>
    internal string DefaultMember { get; }

    /// <summary>Whether code can use this member of it in VB6: one of its own, a hidden one, or <c>Object</c>, the control without what VB6 adds.</summary>
    internal bool DeclaresMember(string name) => name.Equals("Object", StringComparison.OrdinalIgnoreCase) || hidden.Contains(name, StringComparer.OrdinalIgnoreCase)
        || Members.Any(member => member.Kind != MemberKind.Event && member.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    public override Control InstantiateForDesigner(ComponentInstance instance) => PlaceholderComponentClass.ForType(VBTypeName).Instantiate(instance);

    protected override Control InstantiateInternal(ComponentInstance instance) => make(instance);
}
