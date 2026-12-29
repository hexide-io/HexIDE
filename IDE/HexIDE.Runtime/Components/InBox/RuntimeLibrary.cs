using System.Text.Json;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Runtime.Components.InBox;

/// <summary>
/// A library HexIDE implements, identified by a project's Object= or Reference= line. Control libraries carry their
/// control catalogue and constants; class libraries supply managed factories, GlobalMultiUse members and enums.
/// </summary>
/// <remarks>
/// The in-box control libraries' GUIDs, versions, control lists and constants were read from their type libraries on
/// the oracle VM (the oracle's "In-box controls: the ProgressBar"). Nothing is hosted through COM.
/// </remarks>
public sealed class RuntimeLibrary : IControlLibrary, IControlLibraryContents
{
    private readonly Lazy<Constants> constants;

    internal RuntimeLibrary(string name, string description, string guid, string version, string file, int persistedVersion,
        IReadOnlyDictionary<string, int> controls, string constantsResource)
    {
        Name = name;
        Description = description;
        Guid = guid;
        Version = version;
        File = file;
        PersistedVersion = persistedVersion;
        Controls = controls;
        constants = new Lazy<Constants>(() => Load(constantsResource), isThreadSafe: true);
    }

    public RuntimeLibrary(string name, string guid, string version,
        IReadOnlyList<LibraryClass> classes, IReadOnlyDictionary<string, IReadOnlyDictionary<string, long>> enums)
    {
        Name = name;
        Description = name;
        Guid = guid;
        Version = version;
        File = "";
        Controls = new Dictionary<string, int>();
        Classes = classes;
        constants = new Lazy<Constants>(() =>
        {
            var bare = new Dictionary<string, Vb6Value>(StringComparer.OrdinalIgnoreCase);
            var containers = new Dictionary<string, Dictionary<string, Vb6Value>>(StringComparer.OrdinalIgnoreCase);
            var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (container, entries) in enums)
            {
                var members = new Dictionary<string, Vb6Value>(StringComparer.OrdinalIgnoreCase);
                foreach (var (member, value) in entries)
                    bare.TryAdd(member, members[member] = new Vb6Value(value));
                containers[container] = members;
                names[container] = container;
            }
            return new Constants(bare, containers, names);
        });
    }

    public IReadOnlyList<LibraryClass> Classes { get; } = [];

    // #2265 and oracle PRs #3956/#4023: measured names; Tab is qualified only.
    public IReadOnlyList<string> ControlClasses { get; internal init; } = [];

    // Built on first read, so the classes FindComponentClass looks among load only once the Object Browser asks.
    private IReadOnlyList<LibraryType>? types;

    /// <summary>
    /// Its measured control names, its controls and its classes, each once, as the Object Browser lists them when no type
    /// library answers (#5610): a control's component class where HexIDE models it, and a class's declared members.
    /// </summary>
    public IReadOnlyList<LibraryType> Types => types ??=
    [
        .. ControlClasses.Concat(Controls.Keys).Concat(Classes.Select(c => c.Name)).Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(name => new LibraryType(name, FindComponentClass(name),
                Classes.FirstOrDefault(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Members ?? [])),
    ];

    /// <summary>An existing component model for a declared control, including controls outside the toolbox.</summary>
    public ComponentBaseClass? FindComponentClass(string name)
    {
        if (!Controls.ContainsKey(name)) return null;
        return InBoxComponentClass.Modelled
            .FirstOrDefault(c => c.ClassName.Equals(name, StringComparison.OrdinalIgnoreCase));
    }

    public bool IsNamedBy(VbReference reference) =>
        Guid.Equals(reference.Guid, StringComparison.OrdinalIgnoreCase) && Version == reference.Version;

    /// <summary>
    /// What VB6's Components dialog lists the library as: its type library's registry description, which the dialog shows
    /// as it is (measured, #1103). The service pack is part of it: "Microsoft Windows Common Controls 6.0 (SP6)".
    /// </summary>
    public string Description { get; }

    /// <summary>The <c>.vbp</c> line that references the library, as VB6's Save Project writes it (measured, #1103).</summary>
    public string ProjectLine => $"Object={Guid}#{Version}#0; {File}";

    /// <summary>The form header line that declares the library, as VB6's designer writes it when one is placed (#1082).</summary>
    public string FormLine => $"Object = \"{Guid}#{Version}#0\"; \"{File}\"";

    /// <summary>The library's name, which qualifies its controls' type names and its constants: <c>MSComctlLib</c>.</summary>
    public string Name { get; }

    /// <summary>Its type library's GUID, with braces.</summary>
    public string Guid { get; }

    /// <summary>Its type library's version: 2.0.</summary>
    public string Version { get; }

    /// <summary>The control file: MSCOMCTL.OCX.</summary>
    public string File { get; }

    /// <summary>
    /// The <c>_Version</c> each of its controls writes in a <c>.frm</c>: 393216 (&amp;H60000) for the 6.0 library and 327682
    /// (&amp;H50002) for 5.0 (measured: VB6's save writes it where the file had none).
    /// </summary>
    public int PersistedVersion { get; }

    /// <summary>Every control the library declares, by class name, with the issue that implements it.</summary>
    public IReadOnlyDictionary<string, int> Controls { get; }

    /// <summary>A control's type name in this library: <c>MSComctlLib.ProgressBar</c>.</summary>
    public string TypeName(string className) => $"{Name}.{className}";

    /// <summary>Whether <paramref name="reference"/> names this library, whatever version it asks for.</summary>
    public bool IsNamedBy(ObjectReference reference) => reference.Names(Guid);

    /// <summary>A constant of this library by its bare name: <c>ccScrollingSmooth</c>.</summary>
    internal bool TryBare(string name, out Vb6Value value) => constants.Value.Bare.TryGetValue(name, out value);

    /// <summary>Whether <paramref name="name"/> is one of this library's enums: <c>ScrollingConstants</c>.</summary>
    internal bool IsContainer(string name) => constants.Value.Containers.ContainsKey(name);

    /// <summary>A member of one of this library's enums, which is strict: a member of another enum is not found.</summary>
    internal bool TryInContainer(string container, string member, out Vb6Value value)
    {
        value = default;
        return constants.Value.Containers.TryGetValue(container, out var members) && members.TryGetValue(member, out value);
    }

    /// <summary>The enum's name as the library spells it, for <paramref name="name"/> in any case.</summary>
    internal string? ContainerName(string name) =>
        constants.Value.Containers.TryGetValue(name, out _) ? constants.Value.ContainerNames[name] : null;

    /// <summary>How many constants the library's enums have together.</summary>
    internal int ConstantCount => constants.Value.Containers.Values.Sum(members => members.Count);

    private static Constants Load(string constantsResource)
    {
        var asm = typeof(RuntimeLibrary).Assembly;
        var resource = asm.GetManifestResourceNames().Single(n => n.EndsWith(constantsResource, StringComparison.Ordinal));
        using var stream = asm.GetManifestResourceStream(resource)!;
        using var doc = JsonDocument.Parse(stream);
        var bare = new Dictionary<string, Vb6Value>(StringComparer.OrdinalIgnoreCase);
        var containers = new Dictionary<string, Dictionary<string, Vb6Value>>(StringComparer.OrdinalIgnoreCase);
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var container in doc.RootElement.GetProperty("containers").EnumerateObject())
        {
            var members = new Dictionary<string, Vb6Value>(StringComparer.OrdinalIgnoreCase);
            foreach (var member in container.Value.GetProperty("members").EnumerateObject())
            {
                // Every one is a Long, as the in-box libraries' constants are (measured: TypeName(ccScrollingSmooth)).
                var value = new Vb6Value((long)member.Value.GetInt64());
                members[member.Name] = value;
                bare.TryAdd(member.Name, value);
            }
            containers[container.Name] = members;
            names[container.Name] = container.Name;
        }
        return new Constants(bare, containers, names);
    }

    private sealed record Constants(
        Dictionary<string, Vb6Value> Bare,
        Dictionary<string, Dictionary<string, Vb6Value>> Containers,
        Dictionary<string, string> ContainerNames);
}

/// <summary>The in-box control libraries HexIDE knows (#1082), and which of them a project references.</summary>
public static class ControlLibraries
{
    /// <summary>MSCOMCTL.OCX, Microsoft Windows Common Controls 6.0.</summary>
    public static readonly RuntimeLibrary MSComctlLib = new("MSComctlLib", "Microsoft Windows Common Controls 6.0 (SP6)",
        "{831FDD16-0C5C-11D2-A9FC-0000F8754DA1}", "2.0",
        "MSCOMCTL.OCX", 393216,
        new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["TabStrip"] = 1089, ["Toolbar"] = 1088, ["StatusBar"] = 1087, ["ProgressBar"] = 1082, ["TreeView"] = 1086,
            ["ListView"] = 1085, ["ImageList"] = 1083, ["Slider"] = 1091, ["ImageCombo"] = 1092,
        },
        "mscomctl-constants.json")
    {
        ControlClasses = ["ImageList", "ListImages", "ListImage", "ListView", "ListItems", "ListItem",
            "ColumnHeaders", "ColumnHeader", "TreeView", "Nodes", "Node", "ProgressBar",
            "StatusBar", "Panels", "Panel", "Toolbar", "Buttons", "Button", "TabStrip", "Tabs", "Tab",
            "ListSubItems", "ListSubItem", "ButtonMenus", "ButtonMenu", "ImageCombo", "ComboItems", "ComboItem", "Slider"],
    };

    /// <summary>COMCTL32.OCX, Microsoft Windows Common Controls 5.0: the same controls but ImageCombo, which 6.0 added.</summary>
    public static readonly RuntimeLibrary ComctlLib = new("ComctlLib", "Microsoft Windows Common Controls 5.0 (SP2)",
        "{6B7E6392-850A-101B-AFC0-4210102A8DA7}", "1.3",
        "COMCTL32.OCX", 327682,
        new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["TabStrip"] = 1089, ["Toolbar"] = 1088, ["StatusBar"] = 1087, ["ProgressBar"] = 1082, ["TreeView"] = 1086,
            ["ListView"] = 1085, ["ImageList"] = 1083, ["Slider"] = 1091,
        },
        "comctl32-constants.json")
    {
        ControlClasses = ["ImageList", "ListImages", "ListImage", "ListView", "ListItems", "ListItem",
            "ColumnHeaders", "ColumnHeader", "TreeView", "Nodes", "Node", "ProgressBar",
            "StatusBar", "Panels", "Panel", "Toolbar", "Buttons", "Button", "TabStrip", "Tabs", "Tab", "Slider"],
    };

    public static readonly RuntimeLibrary MSFlexGridLib = new("MSFlexGridLib", "MSFLXGRD.OCX",
        "{5E9E78A0-531B-11CF-91F6-C2863C385E30}", "1.0", "MSFLXGRD.OCX", 393216,
        new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["MSFlexGrid"] = 1099 }, "msflxgrd-constants.json")
    {
        ControlClasses = ["MSFlexGrid"],
    };

    public static readonly RuntimeLibrary TabDlg = new("TabDlg", "TabDlg",
        "{BDC217C8-ED16-11CD-956C-0000C04E4C0A}", "1.1", "TABCTL32.OCX", 393216,
        new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["SSTab"] = 1090 }, "tabdlg-constants.json")
    {
        ControlClasses = ["SSTab"],
    };

    /// <summary>COMDLG32.OCX, Microsoft Common Dialog Control 6.0.</summary>
    public static readonly RuntimeLibrary MSComDlg = new("MSComDlg", "Microsoft Common Dialog Control 6.0",
        "{F9043C88-F6F2-101A-A3C9-08002B2F49FB}", "1.2", "COMDLG32.OCX", 393216,
        new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["CommonDialog"] = 1084 },
        "comdlg32-constants.json")
    {
        ControlClasses = ["CommonDialog"],
    };

    /// <summary>MSCOMCT2.OCX, Microsoft Windows Common Controls-2 6.0 (SP6), from VB6's UpDown save (#1093).</summary>
    public static readonly RuntimeLibrary MSComCtl2 = new("MSComCtl2", "Microsoft Windows Common Controls-2 6.0 (SP6)",
        "{86CF1D34-0C5F-11D2-A9FC-0000F8754DA1}", "2.0",
        "MSCOMCT2.OCX", 393216,
        new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["UpDown"] = 1093, ["DTPicker"] = 1094, ["MonthView"] = 1095, ["Animation"] = 1081, ["FlatScrollBar"] = 1097,
        }, "mscomct2-constants.json")
    {
        ControlClasses = ["DTPicker", "MonthView", "UpDown", "Animation", "FlatScrollBar"],
    };

    /// <summary>MSMASK32.OCX: identity and constants measured in the MaskedEdBox oracle (#1098).</summary>
    public static readonly RuntimeLibrary MSMask = new("MSMask", "MSMask",
        "{C932BA88-4374-101B-A56C-00AA003668DC}", "1.1", "MSMASK32.OCX", 393216,
        new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["MaskEdBox"] = 1098 },
        "msmask32-constants.json")
    {
        ControlClasses = ["MaskEdBox"],
    };

    // Its registry description is unmeasured; the dialog uses the recorded library name.
    public static readonly RuntimeLibrary RichTextLib = new("RichTextLib", "RichTextLib",
        "{3B7C8863-D78F-101B-B9B5-04021C009402}", "1.2", "RICHTX32.OCX", 393217,
        new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["RichTextBox"] = 1100 }, "richtx32-constants.json")
    {
        ControlClasses = ["RichTextBox"],
    };

    /// <summary>MSWINSCK.OCX, Microsoft Winsock Control 6.0 (SP6).</summary>
    public static readonly RuntimeLibrary MSWinsockLib = new("MSWinsockLib", "Microsoft Winsock Control 6.0 (SP6)",
        "{248DD890-BB45-11CF-9ABC-0080C7E7B78D}", "1.0", "MSWINSCK.OCX", 393216,
        new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["Winsock"] = 6394 }, "mswinsck-constants.json")
    {
        ControlClasses = ["Winsock"],
    };

    /// <summary>MSINET.OCX, Microsoft Internet Transfer Control 6.0 (SP6).</summary>
    public static readonly RuntimeLibrary InetCtlsObjects = new("InetCtlsObjects", "Microsoft Internet Transfer Control 6.0 (SP6)",
        "{48E59290-9880-11CF-9754-00AA00C00908}", "1.0", "MSINET.OCX", 393216,
        new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["Inet"] = 6395 }, "msinet-constants.json")
    {
        ControlClasses = ["Inet"],
    };

    /// <summary>MSCOMM32.OCX, Microsoft Comm Control 6.0.</summary>
    public static readonly RuntimeLibrary MSCommLib = new("MSCommLib", "Microsoft Comm Control 6.0",
        "{648A5603-2C6E-101B-82B6-000000000014}", "1.1", "MSCOMM32.OCX", 393216,
        new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["MSComm"] = 9039 }, "mscomm32-constants.json")
    {
        ControlClasses = ["MSComm"],
    };

    /// <summary>
    /// Those the IDE is told of, for the Components dialog, the toolbox and the Object Browser. The others' controls can be on a form, and there's
    /// nothing to place or to use yet (#6394), so the dialog goes on saying that HexIDE doesn't implement them.
    /// </summary>
    public static IReadOnlyList<RuntimeLibrary> Registered { get; } = [MSComctlLib, ComctlLib, MSFlexGridLib, TabDlg, MSComDlg, MSComCtl2, MSMask, RichTextLib];

    /// <summary>Every in-box control library HexIDE knows.</summary>
    public static IReadOnlyList<RuntimeLibrary> All { get; } = [.. Registered, MSWinsockLib, InetCtlsObjects, MSCommLib];

    /// <summary>The library <paramref name="reference"/> names, or null for one HexIDE doesn't know.</summary>
    public static RuntimeLibrary? For(ObjectReference reference) => All.FirstOrDefault(l => l.IsNamedBy(reference));

    /// <summary>The library a control's type name is in, by its prefix: <c>MSComctlLib.ListView</c>'s is MSComctlLib.</summary>
    public static RuntimeLibrary? ForTypeName(string typeName)
    {
        var dot = typeName.IndexOf('.');
        return dot < 0 ? null : All.FirstOrDefault(l => typeName.AsSpan(0, dot).Equals(l.Name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// The libraries <paramref name="project"/> references: its <c>.vbp</c>'s <c>Object=</c> lines, then any a form's
    /// header names that the project doesn't, each once, in that order.
    /// </summary>
    /// <remarks>VB6 writes both lines for a form that holds the control, and a form copied in from another project may
    /// bring its header line alone; the CommonDialog's reference is read the same way (#1084).</remarks>
    public static IReadOnlyList<RuntimeLibrary> ReferencedBy(ProjectDefinition project) =>
        ControlLibraryReferences.NamedByObjectLines(project, All);
}

/// <summary>A managed class supplied by a library. Members lists the names it exposes without an instance.</summary>
public sealed record LibraryClass(string Name, Func<ICSharpProxy> Factory,
    IReadOnlyList<string> Members, bool GlobalMultiUse = false);

public static class RuntimeLibraries
{
    public static IReadOnlyList<RuntimeLibrary> All { get; } = ControlLibraries.All;

    // The order is Core's, which the IDE reads over the registered libraries too (#5610).
    public static IReadOnlyList<RuntimeLibrary> ReferencedBy(ProjectDefinition project,
        IReadOnlyList<RuntimeLibrary>? known = null) =>
        ControlLibraryReferences.ReferencedBy(project, known ?? All, ControlLibraries.All);
}
