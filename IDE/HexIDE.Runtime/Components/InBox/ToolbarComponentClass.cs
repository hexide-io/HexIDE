using System.Diagnostics.CodeAnalysis;
using Avalonia.Controls;
using HexIDE.IDE;
using HexIDE.Runtime.Serialization;
using static HexIDE.Runtime.Components.VBProperties;

namespace HexIDE.Runtime.Components.InBox;

/// <summary>The MSComctlLib Toolbar's runtime model, drawing, events and property-bag loading (#1088).</summary>
public sealed class ToolbarComponentClass : InBoxComponentClass
{
    private ToolbarComponentClass() : base([TabIndexProperty, ToolTipTextProperty], [], [ClickEvent, MouseDownEvent, MouseUpEvent, ButtonClickEvent, ButtonDropDownEvent, ButtonMenuClickEvent]) { }

    public static readonly EventClass ButtonClickEvent = new("ButtonClick", new EventClassArgument("Button", "MSComctlLib.Button"));
    public static readonly EventClass ButtonDropDownEvent = new("ButtonDropDown", new EventClassArgument("Button", "MSComctlLib.Button"));
    public static readonly EventClass ButtonMenuClickEvent = new("ButtonMenuClick", new EventClassArgument("ButtonMenu", "MSComctlLib.ButtonMenu"));

    public static ToolbarComponentClass Instance { get; } = new();
    public override string Name => "Toolbar";
    public override string ControlClassName => "Toolbar";
    public override (int X, int Y) DefaultExtent => (10583, 1164);
    public override (int Width, int Height) AddedSize => (6000, 660);
    public override bool IsContainer => true;
    public override IEnumerable<RuntimeLibrary> Libraries => [ControlLibraries.MSComctlLib];

    private static InBoxMember Property(string name, bool implemented = true) =>
        new(name, MemberKind.Property, MemberOrigin.Version6, IsFrmProperty: false, Implemented: implemented);

    public override IReadOnlyList<InBoxMember> Members { get; } =
    [
        Property("Appearance"), Property("AllowCustomize"), Property("BorderStyle"), Property("ButtonHeight"),
        Property("ButtonWidth"), Property("Enabled"), Property("ShowTips"), Property("Style"), Property("TextAlignment"),
        Property("Wrappable"), Property("HelpContextID"), Property("HelpFile"), Property("MousePointer"), Property("OLEDropMode"),
        Property("Buttons"), Property("Controls", false), Property("ImageList"),
        Property("DisabledImageList"), Property("HotImageList"), Property("MouseIcon", false), Property("hWnd", false),
        new("Refresh", MemberKind.Method, MemberOrigin.Version6, false, false),
        new("Customize", MemberKind.Method, MemberOrigin.Version6, false, false),
        new("SaveToolbar", MemberKind.Method, MemberOrigin.Version6, false, false),
        new("RestoreToolbar", MemberKind.Method, MemberOrigin.Version6, false, false),
        new("OLEDrag", MemberKind.Method, MemberOrigin.Version6, false, false),
    ];

    private sealed class NullSink : IDeserializeErrorSink { public void LogError(string _) { } }

    internal static FormDefinition? ReadForRuntime(ComponentInstance.PreservedSubtree block, FormDefinition form)
    {
        var begin = block.Text.TrimStart().Split('\n', 2)[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (begin.Length < 3 || !begin[1].Equals(Instance.VBTypeName, StringComparison.OrdinalIgnoreCase))
            return null;
        var registry = new Dictionary<string, ComponentBaseClass>(ProjectLoader.BuildUserControlRegistry(form.Owner),
            StringComparer.OrdinalIgnoreCase)
        {
            [begin[1]] = Instance,
            [MonthViewComponentClass.Instance.VBTypeName] = MonthViewComponentClass.Instance,
        };
        var definition = new FormDeserializer().Deserialize(form.Owner,
            "VERSION 5.00\r\nBegin VB.Form Form1\r\n" + block.Text + "\r\nEnd\r\nAttribute VB_Name = \"Form1\"\r\n",
            new NullSink(), block.Records, registry, normalizeTabIndexes: false, companionEncoding: form.TextEncoding);
        if (definition?.Components.FirstOrDefault(c => c.BaseClass is ToolbarComponentClass) is not { } toolbar)
            return null;

        if (toolbar.IsControlArrayElement
            && (form.RootVBTypeName is not ("VB.Form" or "VB.MDIForm") || AvaloniaInterop.MenuMembers.IsMdiChild(form)))
            return null;

        if (!CanHostControls(VBLoader.RawNumber(toolbar, "Align"), form.RootVBTypeName,
            toolbar.ContainedControls.Count > 0 || toolbar.PreservedChildSubtrees.Count > 0,
            definition.Components.Skip(1).Where(child => child != toolbar)
                .Select(child => ((IComponentClass?)child.BaseClass, child.Container?.BaseClass))))
            return null;
        return definition;
    }

    internal static bool CanHostControls(int? align, string rootType, bool holdsControls,
        IEnumerable<(IComponentClass? Class, IComponentClass? Container)> children)
    {
        if (holdsControls && (rootType is not ("VB.Form" or "VB.MDIForm") || align == 2))
            return false;

        // th1 and se1 (#7309) measured a ComboBox and a TextBox. Container follows the saved parent
        // for other runnable windowed controls by inference, including the non-drawing ImageList.
        return children.All(child => child.Container is not null && child.Class is not (null or ToolbarComponentClass)
            && (child.Container is not ToolbarComponentClass || child.Class is ImageListComponentClass
                || child.Class is ComponentBaseClass { IsVisual: true, IsWindowless: false, RunTimeIssue: null }
                && (child.Class is not UserControlComponentClass userControl
                    || !userControl.Setting("Windowless") && !userControl.Setting("InvisibleAtRuntime"))));
    }

    public override bool TryGetChildHost(Control control, [NotNullWhen(true)] out Canvas? host)
    {
        host = (control as VBToolbar)?.ChildHost;
        return host is not null;
    }

    protected override Control InstantiateInternal(ComponentInstance instance) => ReadToolbar(instance, ordinaryForm: false);

    internal Control InstantiateForRuntime(ComponentInstance instance, FormDefinition form) =>
        ApplyInstanceProperties(instance, ReadToolbar(instance,
            form.RootVBTypeName == "VB.Form" && !AvaloniaInterop.MenuMembers.IsMdiChild(form)), forRun: true);

    private static VBToolbar ReadToolbar(ComponentInstance instance, bool ordinaryForm)
    {
        var toolbar = new VBToolbar { Focusable = false };
        if (instance.ContainedControls.Count > 0 || instance.PreservedChildSubtrees.Count > 0)
            toolbar.HostControls(CreateChildHost());
        var lines = instance.UnknownRawProperties.SelectMany(p => p.Lines);
        var (bag, _) = new VbFrmFormatDeserializer().Deserialize(
            "VERSION 5.00\r\nBegin MSComctlLib.Toolbar Toolbar1\r\n" + string.Join("\r\n", lines) + "\r\nEnd\r\n");
        foreach (var (name, value) in bag.Properties)
        {
            switch (name.ToLowerInvariant())
            {
                case "align":
                    var align = ToolbarItems.FileInteger(value);
                    if (align is not (1 or 2)
                        && (!ordinaryForm || instance.IsControlArrayElement || align is not (0 or 3 or 4)))
                        throw ToolbarItems.Unmeasured();
                    toolbar.LoadedAlign = align;
                    break;
                case "buttons": toolbar.Buttons.Load(value as Dictionary<string, object> ?? throw ToolbarItems.Unmeasured()); break;
                case "tooltips": toolbar.TrySetProperty("ShowTips", new Vb6Value(ToolbarItems.FileBoolean(value))); break;
                case "allowcustomize": case "wrappable": case "enabled":
                    toolbar.TrySetProperty(name, new Vb6Value(ToolbarItems.FileBoolean(value))); break;
                case "appearance": case "borderstyle": case "style": case "textalignment":
                case "helpcontextid": case "mousepointer": case "oledropmode":
                    toolbar.TrySetProperty(name, new Vb6Value((long)ToolbarItems.FileInteger(value))); break;
                case "helpfile": toolbar.TrySetProperty(name, new Vb6Value(value is string text ? text : throw ToolbarItems.Unmeasured())); break;
                // Resolve the saved name after every form control has been created (#2334).
                case "imagelist":
                    toolbar.SavedImageListName = value is string listName ? listName : throw ToolbarItems.Unmeasured();
                    break;
                // The names aren't used, but a Load must not copy a bar that has one (#7400).
                case "hotimagelist": case "disabledimagelist":
                    toolbar.SavedAlternateImageList = true;
                    break;
                // Saved sizes are HIMETRIC, not runtime assignments. Contents determine runtime geometry.
                case "buttonwidth": break;
                case "buttonheight":
                    toolbar.SavedButtonHeight = value is int buttonHeight ? buttonHeight : null;
                    break;
                default: VBToolbar.RefusePending(name); break;
            }
        }
        // #7378, SP6 n0/n3/n4 and h0/h3/h4. Enable the runtime restrictions after applying the saved properties.
        toolbar.KeepsLoadedGeometry = toolbar.LoadedAlign is 0 or 3 or 4;
        toolbar.RefreshButtons();
        return toolbar;
    }
}
