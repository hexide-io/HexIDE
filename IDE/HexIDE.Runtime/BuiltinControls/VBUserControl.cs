using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Threading;
using Avalonia.Controls;
using Avalonia.Media;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Runtime.BuiltinControls;

// A placed control's code has its own instance and uses its program's interpreter and event queue (#1631).
internal sealed partial class VBUserControl : Decorator, IModuleExecutionRoot
{
    internal VBWindowContext? Context { get; private set; }
    // Clipped at the UserControl's edge, as Windows clips a window's children (measured, #7790).
    internal Canvas ContainerHost { get; } = new() { ClipToBounds = true };
    private BackStyles backStyle;
    private VBColor backColor;
    private VBColor foreColor;
    private int borderStyle;
    private int appearance;
    // The border, and in it the control's own contents under what its container puts on it.
    private readonly Classic.Avalonia.Theme.ClassicBorderDecorator frame = new() { BorderStyle = Classic.Avalonia.Theme.ClassicBorderStyle.None };
    private Grid area = new();
    private Canvas? client;
    internal string AccessKeys { get; private set; } = "";
    internal bool DisplayAsDefault { get; private set; }
    internal VBUserControl? SavedAmbientContainer { get; set; }
    private readonly Ambient ambient;
    private readonly Extender extender;
    private int extenderSlot;
    private bool hidingAtUnload;
    private bool shownWithContainer;
    private bool teardownStarted;
    private readonly FormDefinition definition;
    internal IReadOnlyList<Components.ComponentInstance.UnknownRawProperty> SavedProperties { get; }
    private VbObject? ambientForm;
    private VbObject? eventContainer;
    private string ambientName = "";
    private bool ambientRightToLeft;
    private bool containerEventsConnected;

    internal VBUserControl(Control contents, string accessKeys, FormDefinition definition, IReadOnlyList<Components.ComponentInstance.UnknownRawProperty> savedProperties)
    {
        this.definition = definition;
        SavedProperties = savedProperties;
        area.Children.AddRange([contents, ContainerHost]);
        frame.Child = area;
        Child = frame;
        var root = definition.Components.First(c => c.BaseClass is Components.FormComponentClass);
        backColor = root.GetPropertyOrDefault(VBProperties.BackColorProperty);
        SetValue(AttachedProperties.BackColorProperty, backColor);
        foreColor = root.GetPropertyOrDefault(VBProperties.ForeColorProperty);
        SetValue(AttachedProperties.ForeColorProperty, foreColor);
        borderStyle = VBLoader.RawNumber(root, "BorderStyle") == 1 ? 1 : 0;
        appearance = VBLoader.RawNumber(root, "Appearance") == 0 ? 0 : 1;
        ApplyBorder();
        SetValue(AttachedProperties.FontProperty, root.GetPropertyOrDefault(VBProperties.FontProperty));
        backStyle = VBLoader.RawNumber(root, "BackStyle") == 0 ? BackStyles.Transparent : BackStyles.Opaque;
        AccessKeys = accessKeys;
        ColourEdge();
        ambient = new Ambient(this);
        extender = new Extender(this);
    }

    /// <summary>
    /// Attaches an array element made by <c>Load</c> (#4337) as its template was attached: the same form, extender name and
    /// right-to-left, since it sits in the template's container. Ambient.DisplayName reads the element's own index.
    /// </summary>
    internal void AttachLike(VBUserControl template, VBProgram program, string moduleName) =>
        Attach(program, moduleName, template.ambientForm, template.eventContainer, template.ambientName, template.ambientRightToLeft);

    internal void Attach(VBProgram program, string moduleName, VbObject? form, VbObject? eventContainer, string name, bool rightToLeft)
    {
        if (!program.Interpreter.Modules.TryGet(moduleName, out var module))
            return;
        ambientForm = form;
        this.eventContainer = eventContainer;
        ambientName = name;
        ambientRightToLeft = rightToLeft;
        Context = new VBWindowContext(program.StandardLibrary);
        Context.AttachControl(program, module);
        area.Children.Clear();
        var contents = VBLoader.SpawnComponents(definition, Context.ExecutionContext, Context.InstanceEnv, program.StandardLibrary,
            Context.FormInstance, program);
        var canvas = contents is Canvas direct ? direct : ((Panel)contents).Children.OfType<Canvas>().Single();
        client = canvas;
        // A Shape made by Load, too, is the control's to click when it's transparent.
        canvas.Children.CollectionChanged += (_, _) => ApplyBackground();
        RuntimeScale.Initialize(this, canvas, definition);
        RuntimeDrawing.Initialize(this, canvas, VBLoader.FormComponentOf(definition), Context.ExecutionContext.State.DrawingHandles);
        Context.FormInstance!.UserControlHost = this;
        ownTag = VBLoader.FormComponentOf(definition).GetPropertyOrDefault(VBProperties.TagProperty)?.ToString() ?? "";
        area.Children.AddRange([contents, ContainerHost]);
        ApplyBackground();
        var value = new Vb6Value(new RootObject(this));
        Context.ExecutionContext.AllocVariable(Context.InstanceEnv, "UserControl", value);
        Context.ExecutionContext.AllocVariable(Context.InstanceEnv, "Ambient", new Vb6Value(ambient));
        var state = Context.ExecutionContext.State;
        extenderSlot = state.Alloc(new Vb6Value(extender));
        Context.InstanceEnv.DefineVariable("Extender", extenderSlot);
        state.MarkReadOnly(extenderSlot);
        state.RefuseUntilAssigned(extenderSlot, Extender.BeforeSiting);
    }

    internal async Task InitializeInstance(VBWindowContext context)
    {
        // #4337's Initialize runs before siting, even when the host already knows the name and index.
        var state = context.ExecutionContext.State;
        state.RefuseUntilAssigned(extenderSlot, Extender.BeforeSiting);
        await context.ControlEvent("UserControl_Initialize");
        sited = true;
        state[extenderSlot] = new Vb6Value(extender);
    }

    internal Task ResizeAtCreation(VBWindowContext context) => context.ControlEvent("UserControl_Resize");

    internal void ShowWithContainer(Func<bool> when)
    {
        Context?.ShowControls();
        shownWithContainer = true;
        Context?.RaiseUserControlShow(when);
    }

    internal void BeginTeardown() => teardownStarted = true;

    internal async Task HideAtUnload(VBWindowContext context)
    {
        hidingAtUnload = true;
        try
        {
            await context.ControlEvent("UserControl_Hide");
        }
        finally
        {
            hidingAtUnload = false;
        }
    }

    internal async Task<UserControlPropertyBag> WritePropertiesForLoad()
    {
        var bag = new UserControlPropertyBag();
        try
        {
            if (Context is { } context)
                await context.ControlEvent("UserControl_WriteProperties", [new Vb6Value(bag)]);
        }
        finally
        {
            bag.FinishWriting();
        }
        return bag;
    }

    // What the form puts inside it comes after this, and isn't there to be counted yet (measured, #9085).
    internal async Task ReadProperties(VBWindowContext context, UserControlPropertyBag bag)
    {
        beforeContents = true;
        try { await context.ControlEvent("UserControl_ReadProperties", [new Vb6Value(bag)]); }
        finally { beforeContents = false; }
    }

    internal async Task StartLoaded(Control template, UserControlPropertyBag bag)
    {
        if (Context is { } context)
        {
            await InitializeInstance(context);
            await context.StartControls();
            loadedLike = template;
            await ReadProperties(context, bag);
            loadedLike = null;
        }

        // #6800: ReadProperties sees zero geometry, then Resize sees the template's live position and size.
        Canvas.SetLeft(this, Canvas.GetLeft(template));
        Canvas.SetTop(this, Canvas.GetTop(template));
        Width = template.Width;
        Height = template.Height;
        RuntimeScale.Refit(this, definition);
        if (Context is { } initialized)
            await ResizeAtCreation(initialized);
    }

    // #6556: Initialize, ReadProperties and Resize raises are lost during load (oracle PR #6559).
    internal void ConnectContainerEvents()
    {
        if (eventContainer is { } container && Context?.FormInstance is { } source)
        {
            source.AddSink(new EventSink(Vb6Value.NewObject(container), ambientName) { ControlIndex = VBProps.GetIndex(this) });
            containerEventsConnected = true;
        }
    }

    internal void DisconnectContainerEvents()
    {
        if (eventContainer is { } container && Context?.FormInstance is { } source)
            source.RemoveSink(container, ambientName);
        containerEventsConnected = false;
    }

    // #6584: a Width change raises Resize inside the assignment once the nested control has loaded.
    // From the form, or through the Extender (#6701, #7123). The control's own Width and Height are SetSize's.
    internal void SetRuntimeWidth(double width) => SetFormSize(width, Height);

    internal void SetRuntimeHeight(double height) => SetFormSize(Width, height);

    private bool watchLoadedVisibility;
    internal bool LoadedAtRunTime => watchLoadedVisibility;
    internal void WatchLoadedVisibility() => watchLoadedVisibility = true;

    internal async ValueTask VisibilityAssigned(bool previous)
    {
        // #6899 measured placements directly on the form. Loaded array elements use their existing Show path.
        // Their Hide is unmeasured.
        if (!shownWithContainer || LoadedAtRunTime || teardownStarted || previous == IsVisible
            || Context is not { } context || !IsOnShownForm())
            return;
        if (IsVisible)
            PostShow(() => IsVisible && IsOnShownForm());
        else
            await context.ControlEvent("UserControl_Hide");
    }

    private bool IsOnShownForm() =>
        RuntimePaint.Form(this) is { IsShown: true }
        && ContainerMembers.TryGet(this, "Container", out var container)
        && container.Value is VbObject { ClassDef.Kind: InterpreterModuleKind.Form };

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        bool IsShown() => IsVisible && TopLevel.GetTopLevel(this) is Window { IsVisible: true };
        if (watchLoadedVisibility && change.Property == IsVisibleProperty && IsShown())
        {
            // #4337: Show is posted, after the Visible statement returns.
            PostShow(IsShown);
        }
    }

    private void PostShow(Func<bool> isShown)
    {
        if (teardownStarted)
            return;
        bool CanShow() => !teardownStarted && isShown();
        Dispatcher.UIThread.Post(() =>
        {
            if (!CanShow() || Context is not { } context)
                return;
            context.ShowControls();
            context.RaiseUserControlShow(CanShow);
        });
    }

    private void ApplyBackground()
    {
        // A click on a transparent control's empty area is the form's, and one on a Label or a filled Shape in it is the
        // control's (measured, #7936). A windowless one takes no clicks at all, on its Label neither, unless its HitTest says so,
        // which isn't read here: with a handler for it, the control takes every click, as it did. In one with a window HitTest never runs.
        var clear = backStyle == BackStyles.Transparent;
        var hitTested = UserControlMembers.Windowless(this) && Context?.Handles("UserControl_HitTest") == true;
        area.Background = clear && !hitTested ? null : clear ? Brushes.Transparent : backColor.ToBrush();
        if (client is not null)
        {
            if (client is UserControlClient own)
                own.TakesClicks = !clear || hitTested;
            if (client.Background is null)
                client.Background = Brushes.Transparent;
            foreach (var shape in client.Children.OfType<VBShape>())
                shape.IsHitTestVisible = clear;
        }
        IsHitTestVisible = !clear || hitTested || !UserControlMembers.Windowless(this) || UserControlMembers.IsContainer(this);
    }

    internal void AccessKey(int ascii) => ExecuteSub("UserControl_AccessKeyPress", [new Vb6Value(ascii)]);

    internal void SetDisplayAsDefault(bool display)
    {
        if (DisplayAsDefault == display)
            return;
        DisplayAsDefault = display;
        ExecuteSub("UserControl_AmbientChanged", [new Vb6Value("DisplayAsDefault")]);
    }

    public void ExecuteSub(string name, IReadOnlyList<Vb6Value>? args = null) => Context?.ExecuteSub(name, args);
    public void ExecuteSubIf(string name, IReadOnlyList<Vb6Value>? args, Func<bool> when) => Context?.ExecuteSubIf(name, args, when);
    public void ExecuteKeyboardEvent(string name, IReadOnlyList<Vb6Value> args, int writable, Action<int> completed)
    {
        if (Context is { } context)
            context.ExecuteKeyboardEvent(name, args, writable, completed);
        else
            completed(Convert.ToInt32(args[writable].Value));
    }
    // Each kind of event goes the way it does on a form: a Timer's tick is dropped while its own handler runs, a waiting MouseMove gives way to the next, and what a
    // handler puts into a ByRef argument comes back (#9128).
    public void ExecuteEvent(string name, Func<IReadOnlyList<Vb6Value>> args, EventCoalescing coalescing = EventCoalescing.None, Func<bool>? when = null) =>
        Context?.ExecuteEvent(name, args, coalescing, when);
    public void ExecuteTimer(string name, IReadOnlyList<Vb6Value>? args = null, Func<bool>? when = null) => Context?.ExecuteTimer(name, args, when);
    public void ExecuteEventByRef(string name, IReadOnlyList<Vb6Value> args, int byRefIndex, Action<Vb6Value> completed)
    {
        if (Context is { } context)
            context.ExecuteEventByRef(name, args, byRefIndex, completed);
        else
            completed(args[byRefIndex]);
    }
    public Task ExecuteEditEventAsync(string name, IList<Vb6Value> args) => Context?.ExecuteEditEventAsync(name, args) ?? Task.CompletedTask;
    public Task ExecuteControlEventAsync(string name, IReadOnlyList<CallArg> args) => Context?.ExecuteControlEventAsync(name, args) ?? Task.CompletedTask;
    public Task<int> CompareRowsAsync(string name, int row1, int row2, int cmp, int? index = null) =>
        Context?.CompareRowsAsync(name, row1, row2, cmp, index) ?? Task.FromResult(cmp);
    public EventPump? Events => Context?.Events;
    public bool Handles(string name) => Context?.Handles(name) == true;
    // The measured root surface is implemented here; other members remain an explicit engine refusal.
    internal sealed class RootObject(VBUserControl owner) : ICSharpProxy, ICSharpPropertyBag
    {
        internal VBUserControl Owner => owner;

        /// <summary>The object that has <paramref name="name"/>: <paramref name="value"/>, or, where that is <c>UserControl</c> and a control placed
        /// on it has the name, the instance it is a member of. VB6's own member goes first, before a Label called Tag, and a Public member of the
        /// project's control isn't to be had this way (measured, #9085).</summary>
        internal static Vb6Value Holding(Vb6Value value, string name) => value.Value is RootObject { Owner.Context.FormInstance: { Controls: { } placed } instance }
            && !VB6FormMembers.TryGetUserControl(name, out _) && placed.Has(name) ? Vb6Value.NewObject(instance) : value;

        public void Call(string method, List<Vb6Value> args)
        {
            CheckOwn(method);
            owner.CallOwn(method, args);
        }

        public bool TryGetProperty(string name, out Vb6Value value)
        {
            CheckOwn(name);
            value = owner.ReadOwn(name);
            return true;
        }

        public bool TrySetProperty(string name, Vb6Value value)
        {
            CheckOwn(name);
            owner.WriteOwn(name, value);
            return true;
        }
    }

    /// <summary>The controls a form puts inside this one, as they lie, the one in front first: a Label is behind every windowed control. Measured
    /// on 2026-12-27, native and p-code (#9085).</summary>
    internal sealed class ContainedControls(VBUserControl owner) : ICSharpAsyncProxy, IListViewCollection, IIndexedControlCollection
    {
        public void Call(string method, List<Vb6Value> args) => throw new InvalidOperationException("ContainedControls calls must be awaited");

        public Task<Vb6Value?> CallAsync(string method, List<Vb6Value> args) => Task.FromResult<Vb6Value?>(method.ToLowerInvariant() switch
        {
            // There's no place to look before it is on the form, in Initialize.
            "count" when args.Count == 0 => owner.sited ? new Vb6Value((long)FromTheFront().Count)
                : throw new VBRunTimeException(new VBStandardError(398, "Client Site not available")),
            "item" => Item(args),
            _ => throw new NotImplementedException($"ContainedControls.{method} is not implemented (#9085)"),
        });

        public Vb6Value Item(IReadOnlyList<Vb6Value> args)
        {
            if (args.Count != 1)
                throw new NotImplementedException("ContainedControls with other than one index is not implemented (#9085)");
            var position = Convert.ToInt32(VB6BuiltIns.NumericArgument(args[0], Vb6Value.ValueType.Long).Value);
            return FromTheFront().ElementAtOrDefault(position) is { } control ? new Vb6Value(control).AsVariant()
                : throw new VBRunTimeException(VBStandardError.InvalidPropertyArrayIndex);
        }

        IEnumerable<Vb6Value> IIndexedControlCollection.EnumerateByIndex() => FromTheFront().Select(control => new Vb6Value(control));

        private List<Control> FromTheFront() => owner.beforeContents ? [] : [.. owner.ContainerHost.Children.OrderByDescending(control => control.ZIndex)];
    }

    internal sealed class Extender(VBUserControl owner) : ICSharpProxy, ICSharpPropertyBag, ICSharpAsyncPropertyBag
    {
        internal const string BeforeSiting = "Extender before the UserControl is sited is not implemented (#6898)";
        internal static NotImplementedException Refused(string use) => new($"{use} is not implemented (#6899)");
        private PanelPicture? dragIcon;
        private VbObject Instance => owner.Context!.FormInstance!;
        internal string ClassName => Instance.ClassName;

        // #6899's later calls were made after Show, outside Resize.
        private bool CanUseShownMembers => owner.shownWithContainer && !owner.LoadedAtRunTime && !owner.teardownStarted
            && !(owner.Context?.Events.Current is { Name: "UserControl_Resize", EventInstance: { } instance }
                && ReferenceEquals(instance, Instance));

        public void Call(string method, List<Vb6Value> args)
        {
            VBProps.RefuseIfRemoved(owner);
            // The one whole number given, as an Integer or a Long: VB6's own constants, vbSendToBack among them, are Longs.
            long? whole = args is [{ Value: var value }]
                ? value switch { int i => i, long l => l, short s => s, byte b => b, _ => null } : null;
            // #6899 measured Move, ZOrder with 0 or no argument, ShowWhatsThis and Drag 0.
            switch (method.ToLowerInvariant())
            {
                case "move":
                case "zorder" when args is [] || whole is 0:
                    AvaloniaMethodsInteroperability.Call(owner, method, args);
                    return;
                case "zorder" when CanUseShownMembers && whole is 1 or 5:
                case "setfocus" when CanUseShownMembers && args.Count == 0:
                    UserControlMembers.Check(new Vb6Value(owner), method);
                    AvaloniaMethodsInteroperability.Call(owner, method, args);
                    return;
                case "showwhatsthis" when args.Count == 0:
                case "drag" when whole is 0:
                    return;
                default:
                    throw Refused($"Extender.{method}");
            }
        }

        internal Vb6Value? ResolveOwnMember(string name, PlacedUserControlMembers.Access access)
        {
            VBProps.RefuseIfRemoved(owner);
            if (name.Equals("Enabled", StringComparison.OrdinalIgnoreCase))
                return PlacedUserControlMembers.HasPublicEnabledAccessor(Instance, access)
                    ? Vb6Value.NewObject(Instance) : (Vb6Value?)null;
            if (PlacedUserControlMembers.IsExtenderName(name))
                return null;
            if (!PlacedUserControlMembers.IsPublic(PlacedUserControlMembers.FindProcedure(Instance, name, access)))
                return null;
            return Vb6Value.NewObject(Instance);
        }

        public bool TryGetProperty(string name, out Vb6Value value)
        {
            // Name is measured in #6608. #4337 measured Index and Width in the creation Resize.
            if (IdentityMembers.TryGet(owner, name, out value))
                return true;
            var member = name.ToLowerInvariant();
            if (PlacementProperty(member) is { } property && AvaloniaInteroperability.TryGet(owner, property, out value))
                return true;
            value = member switch
            {
                // #6701: local visibility can already be True before the form shows, and reads False during unload's Hide.
                "visible" => new Vb6Value(owner.IsVisible && !owner.hidingAtUnload),
                "object" => Vb6Value.NewObject(Instance),
                "parent" when owner.eventContainer is { } parent => Vb6Value.NewObject(parent),
                "container" when ContainerMembers.TryGet(owner, name, out var container) && container.Value is VbObject => container,
                "tabindex" when UserControlMembers.HasTabIndex(owner) => new Vb6Value(TabOrder.Get(owner)),
                "tabstop" when UserControlMembers.HasTabStop(owner) => new Vb6Value(TabOrder.GetTabStop(owner)),
                "tooltiptext" when HasDefaultSavedValue(name, "\"\"") => new Vb6Value(""),
                // The shared extender help IDs use the Long type measured on the OLE container (#858).
                "helpcontextid" when UserControlMembers.HasTabStop(owner) && HasDefaultSavedValue(name, "0") => new Vb6Value(0L),
                "whatsthishelpid" when HasDefaultSavedValue(name, "0") => new Vb6Value(0L),
                "dragmode" when HasDefaultSavedValue(name, "0") => new Vb6Value(0),
                // #6899 measured the default icon's TypeName, without a saved icon or a native handle read.
                "dragicon" when !owner.SavedProperties.Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                    => new Vb6Value(dragIcon ??= new PanelPicture([])),
                "enabled" when PlacedUserControlMembers.IsUnexposed(new Vb6Value(owner), name) => throw MissingMember(),
                "default" or "cancel" when !UserControlMembers.HasDefaultCancel(owner) => throw MissingMember(),
                "enabled" => throw Refused($"Extender.{name}"),
                _ when PlacedUserControlMembers.IsExtenderName(name) => throw Refused($"Extender.{name}"),
                _ => throw MissingMember(),
            };
            return true;
        }

        public bool TrySetProperty(string name, Vb6Value value)
        {
            var member = name.ToLowerInvariant();
            if (member == "enabled" && PlacedUserControlMembers.IsUnexposed(new Vb6Value(owner), name))
                throw MissingMember();
            // Measured in the control's own Click and MouseDown (#7936), not while it's being made.
            if (member == "visible" && owner.containerEventsConnected)
                return AvaloniaInteroperability.TrySet(owner, VBProperties.VisibleProperty, value);
            if (PlacementProperty(member) is not { } property
                || member == "tag" && value.Type != Vb6Value.ValueType.String
                || !AvaloniaInteroperability.TrySet(owner, property, value))
                throw Refused($"Assignment to Extender.{name}");
            return true;
        }

        public ValueTask<bool> TrySetPropertyAsync(string name, Vb6Value value)
        {
            if (!name.Equals("Visible", StringComparison.OrdinalIgnoreCase))
                return ValueTask.FromResult(false);
            if (!CanUseShownMembers || value.Type != Vb6Value.ValueType.Boolean)
                throw Refused($"Assignment to Extender.{name}");
            return ControlMembers.TryWriteAsync(new Vb6Value(owner), name, null, value);
        }

        private static PropertyClass? PlacementProperty(string name) => name switch
        {
            "left" => VBProperties.LeftProperty,
            "top" => VBProperties.TopProperty,
            "width" => VBProperties.WidthProperty,
            "height" => VBProperties.HeightProperty,
            "tag" => VBProperties.TagProperty,
            _ => null,
        };

        // The probe read these members at their defaults. A different saved value still needs a measurement.
        private bool HasDefaultSavedValue(string name, string expected)
        {
            var property = owner.SavedProperties.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (property.Name is null)
                return true;
            if (property.Lines.Count != 1)
                return false;
            var line = property.Lines[0];
            var text = property.EditedValue ?? line[(line.IndexOf('=') + 1)..];
            return text.Split('\'')[0].Trim() == expected;
        }

        private static VBRunTimeException MissingMember() => new(VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
    }

    internal sealed class Ambient(VBUserControl owner) : ICSharpProxy, ICSharpPropertyBag
    {

        public void Call(string method, List<Vb6Value> args) => throw new NotImplementedException($"Ambient.{method}");
        public bool TryGetProperty(string name, out Vb6Value value)
        {
            var member = name.ToLowerInvariant();
            var mdi = owner.ambientForm?.ClassDef.IsMdiForm == true;
            // #7699 measured only these members in the MDIForm Toolbar and the ControlContainer on a form.
            var measured = member is "backcolor" or "forecolor" or "font" or "displayname" or "usermode"
                or "scaleunits" or "textalign" or "uidead" or "palette";
            var inFormHolder = measured && IsInFormHolder();
            var host = inFormHolder ? owner.ambientForm?.FormWindow : FindHost(name);
            if (member == "displayasdefault")
            {
                value = new Vb6Value(owner.DisplayAsDefault);
                return true;
            }
            if (host is null || mdi && !measured)
                throw new NotImplementedException($"Ambient.{name} without a supported UserControl or form host is not implemented (#7699)");
            value = member switch
            {
                "backcolor" => new Vb6Value((long)(AttachedProperties.GetBackColor(host)
                    ?? throw new NotImplementedException("Ambient.BackColor is not implemented (#7699)")).ToOle()),
                // The MDIForm exposes no ForeColor of its own. Its Toolbar's Ambient uses vbWindowText (#7699).
                "forecolor" when mdi => new Vb6Value((long)unchecked((int)0x80000008)),
                "forecolor" => new Vb6Value((long)(AttachedProperties.GetForeColor(host)
                    ?? throw new NotImplementedException("Ambient.ForeColor is not implemented (#7699)")).ToOle()),
                "font" => new Vb6Value(ControlFont.Get(host)),
                // A control-array element's name carries its index, as `AmbCtl1(0)` (measured, oracle PR #4271).
                "displayname" => new Vb6Value(VBProps.GetIndex(owner) is { } index ? $"{owner.ambientName}({index})" : owner.ambientName),
                // 1033 whatever the user locale, on a Windows whose system locale and interface languages are US
                // English (measured, oracle PR #4271). Which of those it follows, if any, is unmeasured (#4266).
                "localeid" when WindowsLanguages.Current is { AllUsEnglish: true } => new Vb6Value(1033L),
                "localeid" => throw new NotImplementedException(
                    "Ambient.LocaleID has not been measured where the system locale or interface language is not US English (#7699)"),
                "textalign" => new Vb6Value(0),
                "scaleunits" => new Vb6Value("Twip"),
                "showgrabhandles" or "showhatching" => new Vb6Value(false),
                "uidead" when mdi || inFormHolder || IsToolbarOnForm() || IsFormHost() => new Vb6Value(false),
                "righttoleft" when IsFormHost() => !owner.ambientRightToLeft && host.FlowDirection == FlowDirection.LeftToRight
                    ? new Vb6Value(false) : throw new NotImplementedException($"Ambient.{name} is not implemented (#7589)"),
                "usermode" => new Vb6Value(true),
                "supportsmnemonics" or "messagereflect" => new Vb6Value(true),
                // Each read is another object: `Ambient.Palette Is Ambient.Palette` is False (measured, oracle PR #7721).
                "palette" => new Vb6Value(new PanelPicture([]) { AmbientPalette = true }),
                _ => throw new NotImplementedException($"Ambient.{name} is not implemented (#7699)"),
            };
            return true;
        }

        private bool IsInFormHolder() => owner.SavedAmbientContainer is { } holder
            && UserControlContainers.TryGet(owner, "Container", out var current) && ReferenceEquals(current.Value, holder)
            && ContainerMembers.TryGet(holder, "Container", out var container) && ReferenceEquals(container.Value, owner.ambientForm);

        private bool IsToolbarOnForm() => ContainerMembers.TryGet(owner, "Container", out var container)
            && container.Value is VBToolbar toolbar
            && ContainerMembers.TryGet(toolbar, "Container", out var parent) && ReferenceEquals(parent.Value, owner.ambientForm);

        // #7581: containers pass through the nearest UserControl or form's ambients.
        private Control? FindHost(string member)
        {
            for (Control? child = owner; child is not null; child = VBEnabled.ContainerOrParent(child))
            {
                // #7699: a child placed in the container is distinct from a constituent in the host's own .ctl.
                if (UserControlContainers.TryGet(child, "Container", out _) || child != owner && child is VBUserControl)
                    throw new NotImplementedException($"Ambient.{member} on a contained child of a UserControl is not implemented (#7699)");
                if (ContainerMembers.TryGet(child, "Container", out var container) && container.Value is VbObject placement)
                    return placement.UserControlHost ?? (ReferenceEquals(placement, owner.ambientForm) ? placement.FormWindow : null);
            }
            return null;
        }

        // #4448: a PictureBox or Frame child reads the form too; other containers remain unmeasured.
        private bool IsFormHost() => !UserControlContainers.TryGet(owner, "Container", out _)
            && ContainerMembers.TryGet(owner, "Container", out var container)
            && FormAmbients.TryForm(container.Value, owner.ambientForm, out _);

        public bool TrySetProperty(string name, Vb6Value value) => throw new NotImplementedException($"Ambient.{name}");
    }
}
