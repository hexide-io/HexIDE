using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Avalonia;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Serialization;
using static HexIDE.Runtime.Components.VBProperties;

namespace HexIDE.Runtime.Components;

public abstract class ComponentBaseClass : IDesignerComponentClass, ILanguageProperties
{
    public ComponentBaseClass(IReadOnlyList<PropertyClass> extendedProperties,
        IReadOnlyList<EventClass>? events = null)
        : this(extendedProperties, events, hasBounds: true)
    {
    }

    /// <param name="hasBounds">
    /// False for a control with no Left, Top, Width or Height, which is the Line: its geometry is two endpoints (#163). A
    /// program reading one of them is 438 in VB6 (measured), and the .frm never holds them.
    /// </param>
    /// <param name="hasVisible">
    /// False for a class whose Properties window has no Visible: a UserControl's or PropertyPage's designer root (measured,
    /// #1585).
    /// </param>
    protected ComponentBaseClass(IReadOnlyList<PropertyClass> extendedProperties, IReadOnlyList<EventClass>? events,
        bool hasBounds, bool hasVisible = true)
    {
        var properties = new List<PropertyClass>(extendedProperties) { NameProperty };
        if (hasBounds)
            properties.AddRange([LeftProperty, TopProperty, WidthProperty, HeightProperty]);
        if (hasVisible)
            properties.Add(VisibleProperty);
        properties.Add(TagProperty);
        Properties = properties;
        PropertiesByName = Properties.ToDictionary(p => p.Name, p => p, StringComparer.OrdinalIgnoreCase);   // #811
        Events = events ?? [];
    }

    /// <summary>Declared members with origin marks; empty for controls not yet migrated to a member table.</summary>
    public virtual IReadOnlyList<InBox.InBoxMember> Members => [];

    /// <summary>
    /// <see cref="Members"/> as the IDE reads them (#5610): those a control of <paramref name="library"/> has, or every one
    /// for null. Whether a member is written in a <c>.frm</c>, and whether HexIDE implements it, stay with the runtime.
    /// </summary>
    /// <remarks>
    /// A class that overrides <see cref="Members"/> declares <see cref="IComponentMemberTable"/>, which this implements, and
    /// only such a class does: the Object Browser describes a library's class without one by its properties and events, and
    /// one with one by its table, even an empty one. A test fails on a class that keeps a table and doesn't say so.
    /// </remarks>
    public IReadOnlyList<ComponentMember> MembersIn(IControlLibrary? library)
    {
        var members = new List<ComponentMember>();
        foreach (var member in Members)
        {
            if (library is not null && !member.IsIn(library))
                continue;
            var kind = member.Kind switch
            {
                InBox.MemberKind.Property => ComponentMemberKind.Property,
                InBox.MemberKind.Event => ComponentMemberKind.Event,
                _ => ComponentMemberKind.Method,
            };
            members.Add(new ComponentMember(member.Name, kind, (member.Origin & InBox.MemberOrigin.HexIde) != 0));
        }
        return members;
    }

    public IReadOnlyList<PropertyClass> Properties { get; }

    public IReadOnlyDictionary<string, PropertyClass> PropertiesByName { get; }

    /// <inheritdoc/>
    /// <remarks>From the class's own member table where it has one, or the measured list of the intrinsic controls (#1433).</remarks>
    public bool HasLanguageProperty(string name) =>
        Members.Any(member => member.Kind == InBox.MemberKind.Property && (member.Origin & InBox.MemberOrigin.HexIde) == 0
            && member.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
        || Interpreter.VB6ControlMembers.KindOf(ClassName, name) is { } kind && kind != Interpreter.VB6ControlMembers.MemberKind.Method;

    public IReadOnlyList<EventClass> Events { get; }

    // Unmeasured controls keep their first event until measured (#4411).
    public virtual string? DesignerDoubleClickEvent => Events.FirstOrDefault()?.Name;

    /// <summary>
    /// The issue tracking this class's run time, for a class HexIDE models only at design time. F5 refuses a form holding
    /// one before anything is placed, and names the issue, as it does for a carried control (#164).
    /// </summary>
    public virtual int? RunTimeIssue => null;

    public abstract string Name { get; }
    public abstract string VBTypeName { get; }
    public string ClassName => VBTypeName[(VBTypeName.LastIndexOf('.') + 1)..];

    /// <summary>Visible controls (default) have Width/Height/Visible; invisible ones (Timer) override false.</summary>
    public virtual bool IsVisual => true;

    public virtual ComponentRole Role => ComponentRole.Control;
    public virtual bool IsContainer => false;

    /// <summary>
    /// True for a control VB6 draws on its container's own surface rather than in a window of its own: the Label, Shape,
    /// Line, Image and OLE container. Such a control is drawn under every windowed control in its container, whatever their order, and
    /// VB6 writes it after them (measured, #1481), so each container's blocks run windowed first, then windowless, each run
    /// with its top control first.
    /// </summary>
    public virtual bool IsWindowless => false;

    /// <summary>
    /// The size, in twips, VB6's designer gives a control of this class added by double-clicking its tool (measured,
    /// #1473): 1215 x 495 for most classes. A Timer has no size of its own in the file, and VB6 places it as a control of
    /// this size.
    /// </summary>
    public virtual (int Width, int Height) AddedSize => (1215, 495);

    /// <summary>
    /// The Canvas this control hosts its contained controls on, when it is a container. False for everything
    /// else, which is most classes.
    ///
    /// Declared here rather than on <see cref="IComponentClass"/> on purpose. HexIDE.Core declares no
    /// third-party dependencies and has no Avalonia reference, so it cannot name a Canvas; and
    /// IComponentClass is the interface an add-in implements, where this would be a question no add-in can
    /// answer — a class HexIDE did not build is not a container, and a control nested under one keeps the
    /// form read-only.
    /// </summary>
    public virtual bool TryGetChildHost(Control control, [NotNullWhen(true)] out Canvas? host)
    {
        host = null;
        return false;
    }

    /// <summary>
    /// How far inside this control's own bounds its contained controls are measured from — zero for
    /// everything that is not a bordered container.
    ///
    /// The run time gets this for free by hosting children inside the border decorator, which insets its
    /// child by what it draws. The designer keeps one flat canvas and has to do the arithmetic, so it needs
    /// the same number as a value; this is the single place it comes from, so the two cannot disagree.
    /// </summary>
    public virtual DesignerInset ClientInset(ComponentInstance instance) => default;

    /// <inheritdoc/>
    public virtual IReadOnlyList<PropertyChange> ApplyDesignerConsequences(ComponentInstance instance, PropertyClass property) => [];

    /// <summary>
    /// The Canvas a container class hands to its control at instantiation.
    ///
    /// <c>TabNavigation = Continue</c> is not a detail. VB6's tab order is a single flat form-wide
    /// <c>TabIndex</c> sequence, and Avalonia resolves TabIndex among siblings within a navigation scope
    /// before descending into one. Every control being a sibling on one canvas is the only reason the flat
    /// order falls out for free today; the moment children move onto a container's own canvas, a scope here
    /// would make ODBC Log In.frm tab 13, 12, 14 and only then descend into 0-11.
    /// </summary>
    protected static Canvas CreateChildHost()
    {
        var host = new Canvas { ClipToBounds = true };
        KeyboardNavigation.SetTabNavigation(host, KeyboardNavigationMode.Continue);
        return host;
    }

    protected abstract Control InstantiateInternal(ComponentInstance instance);

    internal virtual Control InstantiateInternalForRun(ComponentInstance instance) => InstantiateInternal(instance);

    /// <summary>
    /// The control the designer draws, where VB6's designer draws a control differently from the running one: a Dropdown
    /// List shows its name in its box (#1604). Otherwise the running control.
    /// </summary>
    public virtual Control InstantiateForDesigner(ComponentInstance instance) => Instantiate(instance);

    public Control Instantiate(ComponentInstance instance) => ApplyInstanceProperties(instance, InstantiateInternal(instance));

    internal Control InstantiateForRun(ComponentInstance instance)
    {
        var control = ApplyInstanceProperties(instance, InstantiateInternalForRun(instance), forRun: true);
        // A Shape takes no mouse events: what's under it does (measured, #7979). A transparent UserControl's are its own (VBUserControl).
        if (control is VBShape)
            control.IsHitTestVisible = false;
        return control;
    }

    internal static Control ApplyInstanceProperties(ComponentInstance instance, Control control, bool forRun = false)
    {
        if (instance.TryGetProperty(MousePointerProperty, out var mousePointer))
            AttachedProperties.SetMousePointer(control, mousePointer);
        // Disabled by its own Enabled, or by what it is: a UserControl whose .ctl saved Enabled = False is disabled wherever
        // it is placed, and the extender has no Enabled of its own (measured, #1101).
        control.IsEnabled = control.IsEnabled && instance.GetPropertyOrDefault(EnabledProperty);
        // No tip at all where the text is empty, as VB6 shows none (#1403).
        ToolTip.SetTip(control, instance.GetPropertyOrDefault(ToolTipTextProperty) is { Length: > 0 } tip ? tip : null);
        if (instance.GetPropertyOrDefault(TagProperty) is {} tag)
            control.Tag = tag;
        // A menu's item has none, and 0 would put it before every control (#9055).
        if (control is not MenuItem)
            KeyboardNavigation.SetTabIndex(control, instance.GetPropertyOrDefault(TabIndexProperty));
        KeyboardNavigation.SetIsTabStop(control, control is not MenuItem && instance.GetPropertyOrDefault(TabStopProperty));
        VBProps.SetName(control, instance.GetPropertyOrDefault(NameProperty));
        if (forRun)
        {
            if (control is VBUserControl || AvaloniaInterop.ExtenderMembers.IsFromLibrary(control))
                ApplyCarriedToolTipText(instance, control);
            ApplyUnreadableCompanionProperties(instance, control);
            VBEnabled.UseOwnStateForDrawing(control);
            // Most classes don't model it, so the designer's grid leaves it out and the file's own line is read: any number but 0.
            AttachedProperties.SetCausesValidation(control, instance.TryGetProperty(CausesValidationProperty, out var validates)
                ? validates : VBLoader.RawDouble(instance, "CausesValidation") is not 0.0);
            AvaloniaInterop.ExtenderMembers.Load(control, instance);
        }
        return control;
    }

    // These controls carry the quoted line for saving. Read it for the running control without modelling it in the designer (#8034).
    private static void ApplyCarriedToolTipText(ComponentInstance instance, Control control)
    {
        if (CarriedToolTipText(instance) is { Length: >= 2 } text && text[0] == '"' && text[^1] == '"'
            && VBLoader.DesignTimeValue(text).Value is string { Length: > 0 } tip)
            ToolTip.SetTip(control, tip);
    }

    private static string? CarriedToolTipText(ComponentInstance instance)
    {
        var property = instance.UnknownRawProperties.LastOrDefault(p => p.Name.Equals(ToolTipTextProperty.Name, StringComparison.OrdinalIgnoreCase));
        return property.Lines is { Count: 1 } lines ? (property.EditedValue ?? lines[0][(lines[0].IndexOf('=') + 1)..]).Trim() : null;
    }

    internal static void ApplyUnreadableCompanionProperties(ComponentInstance instance, Control control)
    {
        Dictionary<string, string>? unreadable = null;
        foreach (var (property, cause) in FormDeserializer.UnreadableCompanionProperties(instance))
            if (property == TagProperty.Name || property == ToolTipTextProperty.Name)
                (unreadable ??= [])[property] = cause;
        // VB6 keeps a long tip in the form's .frx. On a control that carries the line, no reader has seen it (#9011).
        if (AvaloniaInterop.ExtenderMembers.IsFromLibrary(control) && CarriedToolTipText(instance) is { } tip && FormDeserializer.WholeCompanionCitation(tip) is not null)
            (unreadable ??= []).TryAdd(ToolTipTextProperty.Name, FormDeserializer.UnsupportedCompanionPropertyCause);
        if (unreadable is not null)
            AttachedProperties.SetUnreadableCompanionProperties(control, unreadable);
    }

    public static EventClass ClickEvent = new EventClass("Click");
    public static EventClass DblClickEvent = new EventClass("DblClick");
    public static EventClass GotFocusEvent = new EventClass("GotFocus");
    public static EventClass LostFocusEvent = new EventClass("LostFocus");
    public static EventClass KeyDownEvent = new EventClass("KeyDown", new EventClassArgument("KeyCode", "Integer"), new EventClassArgument("Shift", "Integer"));
    public static EventClass KeyPressEvent = new EventClass("KeyPress", new EventClassArgument("KeyAscii", "Integer"));
    public static EventClass KeyUpEvent = new EventClass("KeyUp", new EventClassArgument("KeyCode", "Integer"), new EventClassArgument("Shift", "Integer"));
    public static EventClass MouseDownEvent = new EventClass("MouseDown", new EventClassArgument("Button", "Integer"), new EventClassArgument("Shift", "Integer"), new EventClassArgument("X", "Single"), new EventClassArgument("Y", "Single"));
    public static EventClass MouseMoveEvent = new EventClass("MouseMove", new EventClassArgument("Button", "Integer"), new EventClassArgument("Shift", "Integer"), new EventClassArgument("X", "Single"), new EventClassArgument("Y", "Single"));
    public static EventClass MouseUpEvent = new EventClass("MouseUp", new EventClassArgument("Button", "Integer"), new EventClassArgument("Shift", "Integer"), new EventClassArgument("X", "Single"), new EventClassArgument("Y", "Single"));
}
