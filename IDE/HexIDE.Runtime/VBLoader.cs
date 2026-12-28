using System;
using System.Globalization;
using System.Runtime.InteropServices;
using HexIDE.Runtime.Utils;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Controls.Primitives;
using Avalonia.Styling;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using HexIDE.Imaging;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.Serialization;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Running;

namespace HexIDE.Runtime;

public class VBLoader
{
    /// <summary>
    /// The icon a form with no Icon line runs with: the runner and IDE give the neutral window icon (#4187). Null
    /// leaves Avalonia's, the executable's icon on Windows (#1594).
    /// </summary>
    public static Avalonia.Controls.WindowIcon? DefaultFormIcon { get; set; }

    /// <param name="standardLibrary">
    /// The run's library, which shows a CommonDialog's dialogs (#1084). Without one a form holding a CommonDialog is
    /// refused, as a form holding any control HexIDE can't create is.
    /// </param>
    /// <param name="form">The form instance the controls are put into, which is given their Controls collection (#1060).</param>
    public static Control SpawnComponents(FormDefinition element,
        ModuleExecutionContext executionContext,
        ExecutionEnvironment environment,
        IBasicStandardLibrary? standardLibrary = null,
        VbObject? form = null,
        VBProgram? program = null,
        VBWindowContext? windowContext = null) =>
        SpawnComponents(element, executionContext, environment, standardLibrary, form, program, windowContext, PictureLimits.Run);

    internal static Control SpawnComponentsForPreview(FormDefinition element, ModuleExecutionContext executionContext,
        ExecutionEnvironment environment, IBasicStandardLibrary standardLibrary) =>
        SpawnComponents(element, executionContext, environment, standardLibrary, null, null, null, PictureLimits.Preview, forPreview: true);

    private static Control SpawnComponents(FormDefinition element, ModuleExecutionContext executionContext,
        ExecutionEnvironment environment, IBasicStandardLibrary? standardLibrary, VbObject? form, VBProgram? program,
        VBWindowContext? windowContext, long pictureLimit, bool forPreview = false)
    {
        // #8003: a discarded name has no placement or scope slot, including when the designer carries its block as text.
        var omitted = forPreview ? null : RepeatedControlNames.ForRuntime(element, FormComponentOf(element));
        bool KeepComponent(ComponentInstance component) => omitted is not { Count: > 0 }
            || component.BaseClass is FormComponentClass
            || component.GetPropertyOrDefault(VBProperties.NameProperty) is not { } name || !omitted.Contains(name);
        bool KeepBlock(string text) => omitted is not { Count: > 0 }
            || !omitted.Contains(new VbFrmFormatDeserializer().Deserialize(text).Item1.Name);

        if (windowContext is not null)
        {
            windowContext.FormDefinition = element;
            if (MDIFormRootClass.IsRoot(element.RootVBTypeName))
                windowContext.AutoShowChildren = FormComponentOf(element).GetPropertyOrDefault(MDIFormRootClass.AutoShowChildren);
        }
        var carriedByForm = element.Components.Where(c => c.BaseClass is FormComponentClass)
            .SelectMany(c => c.PreservedChildSubtrees)
            .Where(block => KeepBlock(block.Text))
            .ToArray();
        var toolbarForms = carriedByForm
            .Select(block => (block.Text, Form: Components.InBox.ToolbarComponentClass.ReadForRuntime(block, element)))
            .Where(pair => pair.Form is not null).ToDictionary(pair => pair.Text, pair => pair.Form!);
        var runtimeBlocks = carriedByForm.Select(block => (block.Text, Component: (toolbarForms.TryGetValue(block.Text, out var read)
                ? read.Components.First(c => c.BaseClass is Components.InBox.ToolbarComponentClass)
                : Components.InBox.MonthViewComponentClass.ReadForRuntime(block.Text))))
            .Where(pair => pair.Component is not null).ToDictionary(pair => pair.Text, pair => pair.Component!);
        var runtimeComponents = element.Components.Concat(toolbarForms.Values.SelectMany(definition => definition.Components.Skip(1)))
            .Where(KeepComponent).ToArray();
        var mdi = MDIFormRootClass.IsRoot(element.RootVBTypeName);
        var ordinaryForm = element.RootVBTypeName == "VB.Form" && !AvaloniaInterop.MenuMembers.IsMdiChild(element);
        var useSavedCarriedContainers = element.RootVBTypeName == "VB.Form" || mdi;
        RefuseUnsupportedControls(element, runtimeBlocks, runtimeComponents, useSavedCarriedContainers, KeepBlock);
        if (ordinaryForm)
            FormToolbarArrayLayout.CheckControls(runtimeComponents);
        var mdiWindow = mdi ? windowContext?.Window as Window : null;
        if (mdi && mdiWindow is null && (element.Components.Count > 1 || runtimeBlocks.Count > 0))
            throw MDIFormRunRefusal.ControlsAndMenus();
        var hosted = form?.ClassDef.HostedControl == true;
        var canvas = hosted ? new UserControlClient() : new Canvas();
        canvas.ClipToBounds = true;
        AvaloniaInterop.DrawingHandles.Register(canvas, executionContext.State.DrawingHandles);
        // Every control on the form inherits whether the run takes RDCore's additions (#4967).
        var rdcoreAdditions = program?.Interpreter.RDCoreAdditions ?? false;
        if (rdcoreAdditions)
            VBProps.SetRDCoreAdditions(canvas, true);
        // And the run's picture limit, looser than the designer's, since the person chose to run this code (#5461).
        // Preview Form uses the designer's limit.
        VBProps.SetPictureLimit(canvas, pictureLimit);
        // The form's ScaleMode is the unit its controls' positions are read and written in (#933). The .frm holds them
        // in twips whatever it is.
        VBProps.SetScaleMode(canvas, (VBScaleMode)(element.Scale?.Mode ?? (int)VBScaleMode.Twip));
        // The form's own mouse events come from its client area, which is hit-tested only where it has a background: a
        // transparent one shows the form's BackColor through it (#974).
        canvas.Background = Avalonia.Media.Brushes.Transparent;
        if (mdiWindow is null)
            AttachedEvents.AttachFormMouse(canvas, windowContext, userControl: hosted);
        if (form is not null)
            AvaloniaInterop.ContainerMembers.Register(canvas, Vb6Value.NewObject(form));
        var mdiChild = form?.FormWindow as MdiChildFrame;
        Menu menu = mdiChild is null && (form?.FormWindow is Control || mdiWindow is not null) ? new VBMenuBar() : new Menu();
        DockPanel.SetDock(menu, Avalonia.Controls.Dock.Top);
        var shortcuts = new List<(KeyGesture Gesture, Action<Action> Invoke)>();
        var menus = new List<(ComponentInstance Component, Control Control, ItemsControl Parent)>();
        var nativeMenus = form?.FormWindow is Window menuWindow && FormNativeMenu.ForWindow(menuWindow);
        BuildMenuBar(element, menu, shortcuts, menus, nativeMenus);
        if (mdiChild is not null && menu.ItemCount > 0)
            mdiChild.Menus = menu;
        if (nativeMenus)
            FormNativeMenu.Attach((Window)form!.FormWindow!, menu, item =>
            {
                if (VBProps.GetName(item) is { } name) RaiseMenuClick(item, name, menu);
            });

        // A VB6 control array is 2+ controls sharing a Name, or a single control carrying an explicit `Index` (a
        // 1-element array). Detect the array Names first so each element joins a group rather than overwriting the
        // shared scope slot (the old behaviour — the last same-named control won, silently dropping the rest).
        var componentsByName = new Dictionary<string, List<ComponentInstance>>(StringComparer.OrdinalIgnoreCase);
        foreach (var component in runtimeComponents)
        {
            if (component.BaseClass is FormComponentClass)
                continue;
            if (component.GetPropertyOrDefault(VBProperties.NameProperty) is { } nm)
            {
                if (!componentsByName.TryGetValue(nm, out var list))
                    componentsByName[nm] = list = new List<ComponentInstance>();
                list.Add(component);
            }
        }
        var arrayGroups = new Dictionary<string, ControlArrayGroup>(StringComparer.OrdinalIgnoreCase);
        foreach (var (nm, list) in componentsByName)
            if (list.Count > 1 || list.Any(c => TryParseControlArrayIndex(c, out _)))
                arrayGroups[nm] = new ControlArrayGroup(nm) { Program = program };

        // What each block of the form became, for its Controls collection (#1060).
        var placed = new Dictionary<ComponentInstance, Control>();
        var dialogs = new Dictionary<string, Control>(StringComparer.Ordinal);

        void RegisterSavedOwner(Control control, Control? owner)
        {
            AvaloniaInterop.UserControlContainers.Register(control, owner);
            // During Load the nested host may not have joined the form's logical tree yet (#7528).
            if (useSavedCarriedContainers && windowContext is not null)
                ControlEvents.RegisterDeclaringRoot(control, windowContext);
        }

        void OnPlaced(ComponentInstance component, Control control, Canvas host)
        {
            if (control is VBCommonDialog dialog)
            {
                dialog.host = standardLibrary ?? throw new NotImplementedException("A CommonDialog needs a dialog host (#4148)");
                dialog.Files = program?.Interpreter.BuiltIns.Files;
            }
            placed[component] = control;
            if (control is IVBContainerControl { ChildHost: { } childHost })
                AvaloniaInterop.ContainerMembers.Register(childHost, new Vb6Value(control));
            var savedOwner = component.Container is { } owner ? placed.GetValueOrDefault(owner) : null;
            RegisterSavedOwner(control, savedOwner);
            if (AvaloniaInterop.UserControlMembers.IsUserControl(control))
            {
                // The extender's file properties are carried raw until the designer models them (group 2).
                if (RawNumber(component, "TabIndex") is { } tabIndex)
                    KeyboardNavigation.SetTabIndex(control, tabIndex);
                if (RawDouble(component, "TabStop") is { } tabStop)
                    KeyboardNavigation.SetIsTabStop(control, tabStop != 0);
                AvaloniaInterop.UserControlMembers.Configure(control);
            }
            if (control is VBUserControl userControl && program is not null)
            {
                var formHost = element.RootVBTypeName == "VB.Form";
                var mdiToolbar = mdi && savedOwner is VBToolbar toolbar && toolbar.Parent == canvas;
                if (formHost && savedOwner is VBUserControl holder && AvaloniaInterop.UserControlMembers.IsContainer(holder))
                    userControl.SavedAmbientContainer = holder;
                userControl.Attach(program, component.BaseClass.ClassName,
                    formHost || mdiToolbar ? form : null,
                    element.RootVBTypeName is "VB.Form" or "VB.UserControl" ? form : null,
                    component.GetPropertyOrDefault(VBProperties.NameProperty) ?? "",
                    RawDouble(FormComponentOf(element), "RightToLeft") is { } rtl && rtl != 0);
            }
            AvaloniaInterop.RDCoreMembers.ApplyFormFile(control, component, rdcoreAdditions);
            if (component.GetPropertyOrDefault(VBProperties.NameProperty) is not { } name)
                return;

            if (arrayGroups.TryGetValue(name, out var group))
            {
                // Stamp each element with its Index (parsed from the .frm; positional fallback for a malformed
                // array with no Index lines) so event dispatch can pass it to the shared handler. The component
                // + the canvas it actually landed on let a later runtime Load clone this element as a template
                // INTO THE SAME CONTAINER — a control array genuinely spans containers in VB6, so the host is
                // per element rather than one canvas for the whole group.
                var index = TryParseControlArrayIndex(component, out var parsed) ? parsed : group.Count;
                VBProps.SetIndex(control, index);
                group.AddDesignTimeElement(index, control, component, host);
            }
            else
            {
                // Form-module scope is flat in VB6: Text1 inside Frame1 is still Text1. So every control gets a
                // form-level variable regardless of how deeply it is nested.
                executionContext.AllocNamedControl(environment, name, new Vb6Value(control));
            }
            VBProps.SetRunTimeId(control);
        }

        foreach (var component in TopLevelComponents(element))
            PlaceComponentTree(component, canvas, canvas, element, OnPlaced, program?.Interpreter.BuiltIns.Files, program, keep: KeepComponent);

        // Toolbar and MonthView are runtime-only until their file slices; designer blocks remain carried verbatim.
        void PlaceRuntimeBlocks(bool holdsControls)
        {
            foreach (var (block, component) in runtimeBlocks)
            {
                if (holdsControls != (component.ContainedControls.Count > 0 || component.PreservedChildSubtrees.Count > 0))
                    continue;
                PlaceComponentTree(component, canvas, canvas, element, (part, control, host) =>
                {
                    OnPlaced(part, control, host);
                    if (control is VBToolbar toolbar && (mdi || element.RootVBTypeName == "VB.Form"
                        && !AvaloniaInterop.MenuMembers.IsMdiChild(element)))
                    {
                        // The shapes of oracle PR #7682: one bar that isn't an array element, holding nothing (#7268).
                        var alone = !mdi && !holdsControls && !part.IsControlArrayElement
                            && !runtimeComponents.Any(other => other != part && ((RawNumber(other, "Align")
                                    ?? (other.BaseClass is Components.InBox.ToolbarComponentClass ? 1 : null)) == toolbar.LoadedAlign
                                || (int)other.GetPropertyOrDefault(VBProperties.AlignProperty) == toolbar.LoadedAlign));
                        toolbar.SetLoadedEmptyHeight(alone);
                        // pb1 measured top and bottom bars. The reader refused any other Align before #7378, and a bar at
                        // Align 0, 3 or 4 mustn't be stretched to the form's width.
                        if (!mdi && toolbar.LoadedAlign is 1 or 2 && windowContext?.Window is Window toolbarWindow)
                        {
                            TrackToolbarWidth(toolbar, toolbarWindow, menu);
                            // #7268, oracle PR #7682 (sa7): the lone empty flat bar meets the bottom edge at load.
                            // It stays there when a Style assignment changes its height, until it has buttons.
                            if (alone && toolbar is { LoadedAlign: 2, Flat: true, HasHadButtons: false, SavedButtonHeight: 582 })
                            {
                                void MeetBottom() => Canvas.SetTop(toolbar,
                                    ControlPositions.ClientPixels(toolbarWindow, true, menu) - toolbar.Height);
                                MeetBottom();
                                toolbar.PropertyChanged += (_, e) =>
                                {
                                    if (e.Property == Layoutable.HeightProperty && !toolbar.HasHadButtons)
                                        MeetBottom();
                                };
                            }
                        }
                    }
                    if (part == component)
                        dialogs[block] = control;
                }, keep: KeepComponent);
            }
        }

        (Canvas Host, Control? Owner) CarriedHost(ComponentInstance component)
        {
            if (!useSavedCarriedContainers || component.BaseClass is FormComponentClass)
                return (canvas, null);
            var container = placed[component];
            ((ComponentBaseClass)component.BaseClass).TryGetChildHost(container, out var host);
            return (host!, container);
        }

        void PlaceCarriedControl((Canvas Host, Control? Owner) placement, Control control, string block, string name)
        {
            if (useSavedCarriedContainers)
                RegisterSavedOwner(control, placement.Owner);
            VBEnabled.UseOwnStateForDrawing(control);
            placement.Host.Children.Add(control);
            executionContext.AllocNamedControl(environment, name, new Vb6Value(control));
            dialogs[block] = control;
        }

        // Create the hosts before the other carried controls that use them.
        PlaceRuntimeBlocks(holdsControls: true);
        var carried = element.Components.SelectMany(component => component.PreservedChildSubtrees.Select(block => (component, block)))
            .Where(entry => KeepBlock(entry.block.Text))
            .OrderBy(entry => entry.block.DocumentOrder)
            .Select(entry => (entry.block.Text, Placement: CarriedHost(entry.component)))
            .Concat(toolbarForms.Values.SelectMany(definition => definition.Components.Skip(1))
                .SelectMany(component => component.PreservedChildSubtrees.Where(block => KeepBlock(block.Text)).Select(block =>
                {
                    var owner = placed[component];
                    var host = ((ComponentBaseClass)component.BaseClass).TryGetChildHost(owner, out var childHost)
                        ? childHost : canvas;
                    return (block.Text, Placement: (Host: host, Owner: ordinaryForm ? owner : null));
                })))
            .ToArray();
        foreach (var (block, placement) in carried)
            if (RuntimeControlBlock(block, "MSComCtl2.UpDown") is { } upDownBlock)
            {
                var upDown = (VBUpDown)Components.InBox.UpDownComponentClass.Instance.Instantiate(
                    new ComponentInstance(Components.InBox.UpDownComponentClass.Instance, upDownBlock.Name));
                foreach (var (property, value) in upDownBlock.Properties)
                {
                    double Pixels() => Convert.ToDouble(value.Value, CultureInfo.InvariantCulture) / 15;
                    switch (property.ToLowerInvariant())
                    {
                        case "left": Canvas.SetLeft(upDown, Pixels()); break;
                        case "top": Canvas.SetTop(upDown, Pixels()); break;
                        case "width": upDown.Width = Pixels(); break;
                        case "height": upDown.Height = Pixels(); break;
                        case "tabindex": Avalonia.Input.KeyboardNavigation.SetTabIndex(upDown, Convert.ToInt32(value.Value, CultureInfo.InvariantCulture)); break;
                        case "orientation" when Convert.ToInt32(value.Value, CultureInfo.InvariantCulture) is (0 or 1) and var orientation:
                            upDown.Horizontal = orientation == 1;
                            break;
                        case "visible": upDown.IsVisible = Convert.ToInt32(value.Value, CultureInfo.InvariantCulture) != 0; break;
                    }
                }
                upDown.LoadProperties(upDownBlock.Properties);
                VBProps.SetName(upDown, upDownBlock.Name);
                VBProps.SetRunTimeId(upDown);
                PlaceCarriedControl(placement, upDown, block, upDownBlock.Name);
            }

        // Runtime-only until the Animation file slice (#1096); the designer keeps its block verbatim.
        foreach (var (block, placement) in carried)
            if (RuntimeControlBlock(block, "MSComCtl2.Animation") is { } animationBlock)
            {
                var animation = new VBAnimation();
                animation.LoadProperties(animationBlock.Properties);
                VBProps.SetName(animation, animationBlock.Name);
                VBProps.SetRunTimeId(animation);
                PlaceCarriedControl(placement, animation, block, animationBlock.Name);
            }

        foreach (var (block, placement) in carried)
            if (RawRuntimeControlBlock(block, "MSComCtl2.FlatScrollBar") is { } savedFlat)
            {
                var bar = (VBFlatScrollBar)Components.InBox.FlatScrollBarComponentClass.Instance.Instantiate(
                    new ComponentInstance(Components.InBox.FlatScrollBarComponentClass.Instance, savedFlat.Name));
                var properties = new List<(string Property, Vb6Value Value)>();
                Dictionary<string, string>? unreadable = null;
                foreach (var (property, text) in savedFlat.Properties)
                {
                    var name = property.ToLowerInvariant();
                    if (name is "tag" or "tooltiptext")
                    {
                        var propertyName = name == "tag" ? VBProperties.TagProperty.Name : VBProperties.ToolTipTextProperty.Name;
                        if (FormDeserializer.WholeCompanionCitation(text) is not null)
                        {
                            (unreadable ??= [])[propertyName] = FormDeserializer.UnsupportedCompanionPropertyCause;
                            continue;
                        }
                        unreadable?.Remove(propertyName);
                    }
                    var value = DesignTimeValue(text);
                    properties.Add((property, value));
                    double Pixels() => Convert.ToDouble(value.Value, CultureInfo.InvariantCulture) / 15;
                    switch (name)
                    {
                        case "left": Canvas.SetLeft(bar, Pixels()); break;
                        case "top": Canvas.SetTop(bar, Pixels()); break;
                        case "width": bar.Width = Pixels(); break;
                        case "height": bar.Height = Pixels(); break;
                        case "tabindex": Avalonia.Input.KeyboardNavigation.SetTabIndex(bar, Convert.ToInt32(value.Value, CultureInfo.InvariantCulture)); break;
                        case "visible": bar.IsVisible = Convert.ToInt32(value.Value, CultureInfo.InvariantCulture) != 0; break;
                        case "tag": bar.Tag = value.Value; break;
                        case "tooltiptext": ToolTip.SetTip(bar, value.Value); break;
                    }
                }
                bar.LoadProperties(properties);
                VBProps.SetName(bar, savedFlat.Name);
                if (unreadable is { Count: > 0 })
                    AttachedProperties.SetUnreadableCompanionProperties(bar, unreadable);
                VBProps.SetRunTimeId(bar);
                PlaceCarriedControl(placement, bar, block, savedFlat.Name);
            }

        foreach (var (block, placement) in carried)
            if (RuntimeControlBlock(block, "MSComCtl2.DTPicker") is { } pickerBlock)
            {
                var picker = (VBDTPicker)Components.InBox.DTPickerComponentClass.Instance.Instantiate(
                    new ComponentInstance(Components.InBox.DTPickerComponentClass.Instance, pickerBlock.Name));
                foreach (var (property, value) in pickerBlock.Properties)
                {
                    double Pixels() => Convert.ToDouble(value.Value, CultureInfo.InvariantCulture) / 15;
                    try
                    {
                        switch (property.ToLowerInvariant())
                        {
                            case "left": Canvas.SetLeft(picker, Pixels()); break;
                            case "top": Canvas.SetTop(picker, Pixels()); break;
                            case "width": picker.Width = Pixels(); break;
                            case "height": picker.Height = Pixels(); break;
                            case "tabindex": Avalonia.Input.KeyboardNavigation.SetTabIndex(picker, Convert.ToInt32(value.Value, CultureInfo.InvariantCulture)); break;
                            default: throw new NotImplementedException($"Loading {pickerBlock.Name}'s {property} is not implemented until #1094 part C (DTPicker).");
                        }
                    }
                    catch (FormatException e)
                    {
                        throw new NotImplementedException($"Loading {pickerBlock.Name}'s {property} requires a numeric value (DTPicker).", e);
                    }
                }
                VBProps.SetName(picker, pickerBlock.Name);
                VBProps.SetRunTimeId(picker);
                PlaceCarriedControl(placement, picker, block, pickerBlock.Name);
            }

        PlaceRuntimeBlocks(holdsControls: false);
        // One with no TabIndex line comes after those that have one, in file order, as a control made at run time does. At 0 it sent the others
        // up by one as soon as code set any TabIndex (#7880).
        static bool HasSavedTabIndex(ComponentInstance component) =>
            component.TryGetProperty(VBProperties.TabIndexProperty, out _) || RawNumber(component, "TabIndex") is not null;
        var ordered = placed.Where(p => AvaloniaInterop.TabOrder.HasTabIndex(p.Value) && !AvaloniaInterop.UserControlMembers.IsUserControl(p.Value)).ToLookup(p => HasSavedTabIndex(p.Key), p => p.Value);
        var next = placed.Where(p => HasSavedTabIndex(p.Key)).Select(p => AvaloniaInterop.TabOrder.Get(p.Value))
            .Where(index => index < int.MaxValue).DefaultIfEmpty(-1).Max() + 1;
        foreach (var control in ordered[false])
            KeyboardNavigation.SetTabIndex(control, next++);

        // Saved references may name an ImageList later in the file (#2334).
        foreach (var toolbar in placed.Values.OfType<VBToolbar>())
        {
            if (toolbar.SavedImageListName is not { } name) continue;
            var matches = placed.Values.Where(c => string.Equals(VBProps.GetName(c), name, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (matches.Length != 1 || matches[0] is not VBImageList images || VBProps.GetIndex(images) is not null)
            {
                toolbar.UnresolvedSavedImageList = true;
                continue;
            }
            toolbar.TrySetProperty("ImageList", new Vb6Value((Control)images));
        }

        foreach (var (component, control) in placed)
        {
            if (control is not VBToolbar { KeepsLoadedGeometry: true } toolbar)
                continue;
            if (VBProps.GetIndex(toolbar) is not null)
                throw ToolbarItems.Unmeasured();
            toolbar.CheckLoadedGeometry(ordinaryForm && toolbar.Parent == canvas, out var realignOnResize);
            if (!toolbar.KeepsLoadedSideGeometry)
                continue;
            if (carried.Any(block => !runtimeBlocks.ContainsKey(block.Text)
                && block.Text.Split('\n').Any(FormPictureBoxLayout.HasSavedAlignment)))
                throw ToolbarItems.Unmeasured(7432);
            var neighbours = runtimeComponents.Where(other => other != component && HasAlignment(other)).Take(2).ToArray();
            VBToolbar? topBar = null;
            if (neighbours.Length != 0)
            {
                if (neighbours.Length != 1 || !placed.TryGetValue(neighbours[0], out var neighbour)
                    || neighbour is not VBToolbar { LoadedAlign: 1, IsVisible: true, ChildHost: null } top
                    || top.Buttons.Items.Count != 0 || VBProps.GetIndex(top) is not null || top.Parent != canvas)
                    throw ToolbarItems.Unmeasured(7432);
                topBar = top;
            }
            var sideWindow = windowContext?.Window as Window;
            var owningForm = FormComponentOf(element);
            toolbar.CheckSideToolbarPlacement(sideWindow is null ? owningForm.GetPropertyOrDefault(VBProperties.WidthProperty)
                : ControlPositions.ClientPixels(sideWindow, vertical: false, menu), realignOnResize, topBar);
            // A StatusBar or an alignable UserControl at Align 0 can still take an edge while the program runs, which
            // wasn't measured beside these bars (#7432).
            if ((realignOnResize || topBar is not null) && placed.Values.Any(CanTakeAnEdge))
                throw ToolbarItems.Unmeasured(7432);
            TrackSideToolbar(toolbar, sideWindow, menu, canvas, owningForm, realignOnResize, topBar);
        }

        static bool CanTakeAnEdge(Control control) => control is VBStatusBar || UserControlMembers.IsAlignable(control);

        static bool HasAlignment(ComponentInstance component) => component.BaseClass is Components.InBox.ToolbarComponentClass
            ? (RawNumber(component, "Align") ?? 1) != 0
            : component.GetPropertyOrDefault(VBProperties.AlignProperty) != VBAlign.vbNone
                || component.UnknownRawProperties.Any(property => property.Lines.Any(FormPictureBoxLayout.HasSavedAlignment));

        foreach (var (block, placement) in carried)
            if (ImageComboBlock(block) is { } comboBlock)
            {
                var combo = new VBImageCombo(windowContext?.Events ?? new EventPump(), () =>
                {
                    windowContext?.ExecuteSub($"{comboBlock.Name}_Change");
                    return Task.CompletedTask;
                });
                combo.Load(comboBlock);
                VBProps.SetRunTimeId(combo);
                PlaceCarriedControl(placement, combo, block, comboBlock.Name);
            }

        foreach (var list in placed.Values.OfType<VBListView>())
        {
            foreach (var (member, name) in list.SavedImageLists)
            {
                var matches = placed.Values.Where(c => VBProps.GetName(c) == name).ToArray();
                if (matches.Length != 1 || matches[0] is not VBImageList images)
                    throw new NotImplementedException("ListView saved ImageList reference is unmeasured (#1085)");
                list.TrySetProperty(member, new Vb6Value((Control)images));
            }
            foreach (var column in list.Columns.Entries)
                if (column.Icon.Value is int index && index != 0)
                    list.ValidateImage("ColumnHeaderIcons", column.Icon);
        }

        // A menu has a name in code as a control has (#1126): a variable of its own, or an element of its menu control
        // array, whose Click then passes the element's Index.
        foreach (var (component, control, parent) in menus)
        {
            placed[component] = control;
            if (ordinaryForm)
                RegisterSavedOwner(control, component.Container is { } owner ? placed.GetValueOrDefault(owner) : null);
            if (component.GetPropertyOrDefault(VBProperties.NameProperty) is not { } name)
                continue;
            VBProps.SetName(control, name);
            if (arrayGroups.TryGetValue(name, out var group))
            {
                var index = TryParseControlArrayIndex(component, out var parsed) ? parsed : group.Count;
                VBProps.SetIndex(control, index);
                group.AddDesignTimeMenuElement(index, control, parent, live => NewMenuLike(component, live, menu));
            }
            else
                executionContext.AllocNamedControl(environment, name, new Vb6Value(control));
            VBProps.SetRunTimeId(control);
        }

        // Bind each control-array group to its shared Name once every element is in place.
        foreach (var (name, group) in arrayGroups)
            executionContext.AllocNamedControl(environment, name, new Vb6Value(group));

        var fileOrder = InFileOrder(element, placed, dialogs, runtimeBlocks).ToList();
        // Preserved Animation blocks share the file's stacking order with ordinary controls (#1096).
        // The same restack is needed for every control placed from a carried block (#7536).
        // MDI children (#7655) and a .ctl's contents (#7657) need to host carried controls in their
        // saved containers before using the broader restack.
        if (ordinaryForm ? dialogs.Count > 0 : dialogs.Values.Any(control => control is VBAnimation))
        {
            var fallbackControls = new HashSet<Control>();
            foreach (var (block, placement) in carried)
                // RefuseUnsupportedControls refuses a saved owner with no child host, inside a Toolbar too (#7594).
                if (placement.Host == canvas && placement.Owner is not null && dialogs.TryGetValue(block, out var control))
                    fallbackControls.Add(control);

            foreach (var control in fileOrder.AsEnumerable().Reverse())
                if (!fallbackControls.Contains(control) && control.Parent is Panel parent)
                    ControlStacking.PlaceOver(control, ControlStacking.IsWindowless(control), parent);

            // Keep the fallback controls on top of their planes, in the order they were added to the canvas.
            foreach (var control in canvas.Children.Where(fallbackControls.Contains))
                ControlStacking.PlaceOver(control, ControlStacking.IsWindowless(control), canvas);
        }
        var controls = new FormControls(fileOrder.OrderBy(UserControlMembers.Windowless), arrayGroups,
            InFileOrder(element, placed, dialogs, runtimeBlocks, forControls: true).OrderBy(UserControlMembers.Windowless)) { Form = form };
        // #4371 / oracle PR #4376: the last holder in file order wins, independently for each role.
        var defaultButton = fileOrder.OfType<VBCommandButton>().LastOrDefault(button => button.Default);
        var cancelButton = fileOrder.OfType<VBCommandButton>().LastOrDefault(button => button.Cancel);
        if (defaultButton is not null)
            defaultButton.Default = true;
        if (cancelButton is not null)
            cancelButton.Cancel = true;
        foreach (var (block, control) in dialogs)
            if (control is VBUpDown upDown && RuntimeControlBlock(block, "MSComCtl2.UpDown") is { } saved)
                upDown.LoadBuddy(saved.Properties, controls);
        controls.Maker = (componentClass, name, container) => MakeAtRunTime(componentClass, name, container, canvas, element);
        foreach (var group in arrayGroups.Values)
            group.FormControls = controls;
        if (form is not null)
        {
            form.Controls = controls;
            if (form.FormWindow is { } formWindow)
            {
                AvaloniaInterop.FormAmbients.Register(formWindow, controls);
                ComponentBaseClass.ApplyUnreadableCompanionProperties(FormComponentOf(element), formWindow);
            }
        }

        var root = new DockPanel();
        if (mdiChild is null)
            root.Children.Add(menu);
        root.Children.Add(canvas);

        // Menu shortcuts are matched on the form's content, and in the TUNNEL phase, so they beat whatever
        // has focus. That is VB6's behaviour — Ctrl+S saves from inside a text box — and it is also the only
        // thing that works: KeyBindings on an ancestor are not evaluated for a key event raised on a
        // descendant, so binding them here and letting them bubble fires nothing at all.
        if (shortcuts.Count > 0 || mdiWindow is not null)
        {
            void HandleShortcut(KeyEventArgs e)
            {
                if (e.Handled)
                    return;
                foreach (var (gesture, invoke) in shortcuts)
                {
                    if (!gesture.Matches(e))
                        continue;
                    e.Handled = true;
                    var focused = TopLevel.GetTopLevel(root)?.FocusManager?.GetFocusedElement();
                    var target = controls.All.FirstOrDefault(c => AttachedEvents.OwnsThePointerEvent(c, focused));
                    void Deliver(EventClass ev, int code, int? shift, Action<int> completed)
                    {
                        if (target is not null)
                            TextBoxKeyEvents.Deliver(target, ev, code, shift, completed);
                        else if (root.FindAncestorOfType<IModuleExecutionRoot>() is { } executionRoot)
                        {
                            IReadOnlyList<Vb6Value> args = shift is { } mask
                                ? [new Vb6Value(code), new Vb6Value(mask)] : [new Vb6Value(code)];
                            executionRoot.ExecuteKeyboardEvent($"Form_{ev.Name}", args, 0, completed);
                        }
                        else
                            completed(code);
                    }
                    void Disabled()
                    {
                        if (e.KeyModifiers == KeyModifiers.Control && e.Key is >= Key.A and <= Key.Z)
                            Deliver(ComponentBaseClass.KeyPressEvent, 1 + e.Key - Key.A, null, _ => { });
                    }
                    var code = TextBoxKeyEvents.KeyCode(e);
                    var shift = (e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 1 : 0)
                        | (e.KeyModifiers.HasFlag(KeyModifiers.Control) ? 2 : 0)
                        | (e.KeyModifiers.HasFlag(KeyModifiers.Alt) ? 4 : 0);
                    // #5371: KeyDown completes before the menu chain; KeyCode = 0 still runs the shortcut.
                    if (code != 0)
                        Deliver(ComponentBaseClass.KeyDownEvent, code, shift, _ => invoke(Disabled));
                    else
                        invoke(Disabled);
                    return;
                }
            }

            if (mdiChild is not null)
                mdiChild.MenuShortcut = HandleShortcut;
            else
            {
                InputElement shortcutHost = mdiWindow is null ? root : mdiWindow;
                shortcutHost.AddHandler(InputElement.KeyDownEvent, (_, e) =>
                {
                    if (windowContext?.MdiWorkspace?.ActiveChild is { Menus: not null } child)
                        child.MenuShortcut?.Invoke(e);
                    else
                        HandleShortcut(e);
                }, RoutingStrategies.Tunnel | RoutingStrategies.Bubble);
            }
        }

        if (form?.FormWindow is Control menuHost)
            VBMenuBar.Initialize(menuHost, menu, insideClient: mdi);

        if (mdiWindow is VBFormRuntime parentWindow && windowContext is not null)
        {
            var windowList = menus.FirstOrDefault(entry =>
                entry.Component.GetPropertyOrDefault(VBProperties.WindowListProperty)).Control as MenuItem;
            var workspace = windowContext.MdiWorkspace = new MdiWorkspace(parentWindow,
                MdiFormLayout.ScrollBarsEnabled(FormComponentOf(element)),
                windowList is null ? null : new MdiWindowListMenu(windowList, NewMenuSeparator<Separator>()),
                (VBMenuBar)menu);
            AttachedEvents.AttachFormMouse(workspace, windowContext);
            canvas.UseLayoutRounding = false;
            canvas.Children.Insert(0, workspace.Viewport);
            windowContext.MdiLayout = new MdiFormLayout(mdiWindow, menu, workspace, TopLevelComponents(element).Reverse()
                .Where(component => component.BaseClass is PictureBoxComponentClass or Components.InBox.StatusBarComponentClass)
                .Select(component => LayoutEntry(component, MdiFormLayout.SavedEdge(component)))
                .Concat(runtimeBlocks.Values.Where(component => placed[component] is VBToolbar)
                    .Select(component => LayoutEntry(component, (VBAlign)((VBToolbar)placed[component]).LoadedAlign)))
                .ToArray());
            windowContext.MdiLayout.ResizeClient();

            (Control Control, VBAlign Edge, double Position) LayoutEntry(ComponentInstance component, VBAlign edge)
            {
                var control = placed[component];
                if (control is VBStatusBar bar)
                    bar.Align = (short)edge;
                return (control, edge, AlignedControlLayout.SavedPosition(component, edge));
            }
        }
        else if (windowContext?.Window is Window ordinaryWindow && element.RootVBTypeName == "VB.Form"
            && !AvaloniaInterop.MenuMembers.IsMdiChild(element))
        {
            foreach (var (component, control) in placed)
            {
                if (control is not VBPictureBox picture)
                    continue;
                if (picture.IsInFrame)
                    picture.LoadedAlign = VBAlign.vbNone;
                else if (picture.Parent == canvas)
                {
                    var edge = component.GetPropertyOrDefault(VBProperties.AlignProperty);
                    picture.LoadedAlign = Enum.IsDefined(edge) ? edge : null;
                }
            }
            windowContext.PictureBoxLayout = FormPictureBoxLayout.Create(ordinaryWindow, menu, canvas,
                placed, element.UnknownChildSubtreeTexts);
            windowContext.PictureBoxLayout?.PlaceAtLoad();
            windowContext.StatusBarLayout = FormStatusBarLayout.Create(ordinaryWindow, menu, canvas, placed,
                carried.Where(block => !runtimeBlocks.ContainsKey(block.Text)).Select(block => block.Text));
            windowContext.ToolbarArrayLayout = FormToolbarArrayLayout.Create(ordinaryWindow, menu, placed);
        }

        AvaloniaInterop.UserControlKeys.Attach(root, controls);
        AvaloniaInterop.UserControlFocus.Attach(root);
        // Avalonia runs one element's handlers for the way down in reverse, so the later of these two has a press first: the events
        // a Validate causes are held too.
        AvaloniaInterop.FocusMoves.Attach(root);
        AvaloniaInterop.PressOrder.Attach(root);
        root.SizeChanged += (_, _) =>
        {
            foreach (var control in controls.All)
                AvaloniaInterop.UserControlMembers.Align(control);
        };
        if (form?.FormWindow is { } window && window is Window or MdiChildFrame)
        {
            AvaloniaInterop.RuntimeScale.Initialize(window, canvas, element, windowContext?.MdiWorkspace);
            AvaloniaInterop.RuntimeDrawing.Initialize(window, canvas, FormComponentOf(element), executionContext.State.DrawingHandles);
        }
        return root;
    }

    private static void TrackToolbarWidth(VBToolbar toolbar, Window window, Menu menu)
    {
        // th1 (#7309): the top Toolbar follows the form width. Its child canvas keeps the same origin.
        // pb1: a top and bottom Toolbar holding nothing follow the form width too.
        void UpdateWidth() => toolbar.SetFormWidth(ControlPositions.ClientPixels(window, vertical: false, menu), window.IsVisible);
        UpdateWidth();
        window.PropertyChanged += (_, e) =>
        {
            if (e.Property == Layoutable.WidthProperty || e.Property == TopLevel.ClientSizeProperty)
                UpdateWidth();
        };
    }

    private static void TrackSideToolbar(VBToolbar toolbar, Window? window, Menu menu, Canvas canvas,
        ComponentInstance form, bool realignOnResize, VBToolbar? topBar)
    {
        // #7378 measured a lone side bar spanning the client height at its saved width.
        var savedWidth = toolbar.Width;
        var savedRight = Canvas.GetLeft(toolbar) + savedWidth;
        var roundWidth = realignOnResize || topBar is not null;
        var alignToClient = !realignOnResize || topBar is not null;
        Size client = default;
        Size? initialClient = null;
        // A height change during arrange can leave the old desired height in the Canvas until the next measure.
        toolbar.VerticalAlignment = VerticalAlignment.Top;
        void Place(double clientWidth, double clientHeight)
        {
            // #7432: nar at Align 3 and cap/flat/now kept their saved bounds on Show. nar at Align 4 met the right edge.
            // The first resize and the empty top neighbour used the side bar's width rounded to whole pixels.
            client = new Size(clientWidth, clientHeight);
            initialClient ??= client;
            alignToClient |= client != initialClient.Value || toolbar.LoadedAlign == 4 && Math.Round(savedRight) != clientWidth;
            if (!alignToClient)
                return;

            var width = roundWidth ? Math.Round(savedWidth) : savedWidth;
            var top = topBar is { IsVisible: true } ? topBar.Height : 0;
            if (roundWidth) toolbar.Width = width;
            Canvas.SetLeft(toolbar, toolbar.LoadedAlign == 3 ? 0 : clientWidth - width);
            Canvas.SetTop(toolbar, top);
            toolbar.Height = Math.Max(0, clientHeight - top);
        }
        void PlaceInForm()
        {
            if (window is not null)
                Place(ControlPositions.ClientPixels(window, vertical: false, menu),
                    ControlPositions.ClientPixels(window, vertical: true, menu));
            else
                Place(form.GetPropertyOrDefault(VBProperties.WidthProperty), form.GetPropertyOrDefault(VBProperties.HeightProperty));
        }
        PlaceInForm();
        if (topBar is not null)
        {
            Canvas.SetLeft(topBar, 0);
            Canvas.SetTop(topBar, 0);
            topBar.PropertyChanged += (_, e) =>
            {
                if (e.Property == Visual.IsVisibleProperty || e.Property == Layoutable.HeightProperty)
                    Place(client.Width, client.Height);
            };
        }
        if (window is null)
        {
            canvas.SizeChanged += (_, e) =>
            {
                if (topBar is not null) topBar.SetFormWidth(e.NewSize.Width, canvas.IsVisible);
                Place(e.NewSize.Width, e.NewSize.Height);
            };
            return;
        }
        window.PropertyChanged += (_, e) =>
        {
            if (e.Property == Layoutable.WidthProperty || e.Property == Layoutable.HeightProperty
                || e.Property == TopLevel.ClientSizeProperty)
                PlaceInForm();
        };
    }

    // Parse a control's VB6 `Index` off its preserved raw property lines (Index isn't a modelled PropertyClass in
    // Phase 1 — see the control-arrays ROADMAP entry). Anchored on the exact name "Index" so "TabIndex"/"ListIndex"
    // never match.
    internal static bool TryParseControlArrayIndex(ComponentInstance component, out int index)
    {
        foreach (var raw in component.UnknownRawPropertyLines)
        {
            var line = raw.Trim();
            if (line.Length <= 5 || !line.StartsWith("Index", StringComparison.OrdinalIgnoreCase)
                || char.IsLetterOrDigit(line[5]))   // reject "IndexFoo"; the next char must be '=' or whitespace
                continue;
            var eq = line.IndexOf('=');
            if (eq >= 0 && int.TryParse(line[(eq + 1)..].Split('\'', 2)[0].Trim().TrimEnd('&'),
                    NumberStyles.Integer, CultureInfo.InvariantCulture, out index))
                return true;
        }
        index = 0;
        return false;
    }

    /// <summary>
    /// Fills the form's menu bar from its menus, and collects a key binding for each shortcut.
    ///
    /// The menu tree is the one the loader records on each menu's SubItems. Menus are NOT placed on the
    /// canvas: a VB6 menu has no Left/Top/Width/Height, so every one of them used to land as a zero-sized
    /// child of the form's canvas while the bar itself stayed empty.
    /// </summary>
    private static void BuildMenuBar(FormDefinition element, Menu menu, List<(KeyGesture Gesture, Action<Action> Invoke)> shortcuts,
        List<(ComponentInstance Component, Control Control, ItemsControl Parent)> built, bool nativeMenus)
    {
        foreach (var component in TopLevelMenus(element))
            if (BuildMenuItem(component, menu, shortcuts, menu, built) is { } item)
                menu.Items.Add(item);

        // An empty bar still occupies a strip at the top of the form and pushes the canvas down, so a form
        // with no menus would be laid out differently from the same form in VB6. So does a bar whose menus are all
        // hidden, as a form's are when it keeps them only for PopupMenu, and VB6 shows no bar then (measured, #1127).
        menu.IsVisible = HasInWindowMenuBar(element, nativeMenus);
        // The first row; VBMenuBar counts further rows before Form_Load (#4978), keeping the .frm's ClientHeight below it.
        menu.Height = MenuBarHeight;
    }

    /// <summary>
    /// One row of a running form's menu bar, in pixels: 300 twips at 96 dpi (#1140). VBMenuBar adds the measured
    /// 19 pixels for each further row before Form_Load, and re-wraps when the client width changes (#4978).
    /// </summary>
    public const double MenuBarHeight = 20;

    /// <summary>
    /// Whether the form runs with a menu bar: it has a top-level menu that is visible. In VB6 the bar is outside the
    /// client area, so the window adds the bar's counted height to the form's ClientHeight (#4978). A form whose
    /// top-level menus are all hidden has no bar and is no taller (measured, #1127).
    /// </summary>
    public static bool HasMenuBar(FormDefinition element) =>
        TopLevelMenus(element).Any(menu => menu.GetPropertyOrDefault(VBProperties.VisibleProperty));

    private static bool HasInWindowMenuBar(FormDefinition element, bool nativeMenus) =>
        HasMenuBar(element) && !nativeMenus;

    internal static void CheckFormCanRun(FormDefinition definition)
    {
        var root = FormComponentOf(definition);
        if (AvaloniaInterop.MenuMembers.IsMdiChild(root))
            throw MDIFormRunRefusal.Child();
        // A caller can run a form even if it discarded the load diagnostic. Keep the refusal in that path too.
        var position = root.GetPropertyOrDefault(VBProperties.StartUpPositionProperty);
        var refused = root.GetPropertyOrDefault(FormDeserializer.RefusedStartUpPositionProperty)
            ?? (Enum.IsDefined(position) ? null : ((int)position).ToString(CultureInfo.InvariantCulture));
        if (refused is not null)
            throw new NotImplementedException($"{definition.Name}.StartUpPosition = {refused} isn't a value VB6 saves (0 to 3).");
        if (!MDIFormRootClass.IsRoot(definition.RootVBTypeName))
            return;
        MdiFormLayout.CheckControls(definition, root);
    }

    internal static IFormView OpenWindow(FormDefinition definition, IBasicStandardLibrary standardLibrary,
        Func<FormDefinition, IFormView> openForm)
    {
        if (!AvaloniaInterop.MenuMembers.IsMdiChild(definition))
            return openForm(definition);

        var root = FormComponentOf(definition);
        if (root.TryGetProperty(VBProperties.StartUpPositionProperty, out _)
            || root.UnknownRawProperties.Any(property =>
                property.Name.Equals("StartUpPosition", StringComparison.OrdinalIgnoreCase))
            || root.GetPropertyOrDefault(FormDeserializer.SavedOuterPositionProperty))
            throw MDIFormRunRefusal.For("Form.StartUpPosition (MDI child)");
        if (root.UnknownRawProperties.Any(property => property.Name.Equals("NegotiateMenus", StringComparison.OrdinalIgnoreCase)))
            throw MDIFormRunRefusal.For("Form.NegotiateMenus (MDI child)");
        if (definition.Components.Any(component => component.BaseClass is MenuComponentClass
            && component.GetPropertyOrDefault(VBProperties.WindowListProperty)))
            throw MDIFormRunRefusal.For("Menu.WindowList (MDI child)");
        // The MDI window uses an in-window bar even where ordinary forms use a native mirror. The mirror
        // does not support the generated WindowList entries, so leave that MDI window's menu path intact.
        if (FormNativeMenu.UseSystemMenuBar && TopLevelMenus(definition).Any())
            throw MDIFormRunRefusal.For("Form.Menu (MDI child, system menu bar)");
        return new MdiChildFrame(root, standardLibrary);
    }

    private static VBFormRuntime DesktopWindow(FormDefinition definition)
    {
        CheckFormCanRun(definition);
        var mdi = MDIFormRootClass.IsRoot(definition.RootVBTypeName);
        var nativeMenus = !mdi && FormNativeMenu.UseSystemMenuBar;
        var component = FormComponentOf(definition);
        var window = ((FormComponentClass)component.BaseClass).InstantiateWindow(component,
            !mdi && HasInWindowMenuBar(definition, nativeMenus), HasMenuBar(definition));
        FormNativeMenu.Register(window, nativeMenus);
        return window;
    }

    // The menus on the bar itself. A menu some other menu claims as a sub-item belongs in that menu, not on the bar:
    // the same filter the writer applies, and for the same reason.
    internal static IEnumerable<ComponentInstance> TopLevelMenus(FormDefinition element)
    {
        var claimed = new HashSet<ComponentInstance>();
        foreach (var component in element.Components)
            foreach (var child in SubItemsOf(component))
                claimed.Add(child);

        foreach (var component in element.Components)
            if (component.BaseClass is MenuComponentClass && !claimed.Contains(component))
                yield return component;
    }

    /// <summary>
    /// The line VB6 draws where a menu item's caption is a single hyphen.
    ///
    /// Templated and brushed here rather than left to whichever resource dictionaries happen to be merged,
    /// because both answers the environment gives are invisible. Under the base theme alone a Separator is
    /// laid out one pixel high and painted WhiteSmoke — a line that cannot be seen against a menu. With
    /// HexIDE's own dictionaries merged it collapses to zero height and is not drawn at all. Neither looks
    /// any different from a separator that was never added, which is exactly how this shipped: the object
    /// was in the menu, the space was reserved, and there was no rule to see.
    ///
    /// Doing it in code rather than as a keyed theme also keeps it out of the IDE's own chrome, which uses
    /// separators of its own that this has no business restyling.
    /// </summary>
    private static Separator NewMenuSeparator<T>() where T : Separator, new()
    {
        return new T
        {
            Height = 1,
            // Width is set to auto EXPLICITLY, and that is the whole reason this renders. The IDE's own
            // Classic theme carries an implicit ControlTheme for every Separator that makes it a 1px
            // VERTICAL toolbar divider. A local value is the only thing that beats it — without this, a menu
            // separator inherits Width=1, meets Height=1 here, and draws as a two-pixel dot in the middle of
            // the menu. It is invisible in a test that does not merge that theme, which is how it shipped.
            Width = double.NaN,
            Margin = new Thickness(2, 3),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center,
            // The 3-D shadow colour, which is what Win32 etches a menu separator in. Taken from the program's own
            // system colours (#806), Button Shadow, rather than written as a literal: a theme pack restyles the
            // IDE, not a running program's menus.
            //
            // A key that fails to resolve would leave the brush null and the rule invisible, which is exactly
            // the defect this started as. What makes that safe to rely on is the regression test: it asserts
            // the rule has a brush AND is wider than it is tall, against the same dictionaries the
            // application merges. If the key ever stops resolving, that fails rather than quietly shipping.
            [!TemplatedControl.BackgroundProperty] =
                new DynamicResourceExtension(VbSystemColor.Btnshadow.GetKey()),
            Template = new FuncControlTemplate<Separator>((separator, _) => new Border
            {
                [!Border.BackgroundProperty] = separator[!TemplatedControl.BackgroundProperty],
                // The shadow colour at full strength is a hard rule — near-black against a light menu, and
                // heavier than either VB6 or a modern menu draws. Win32 softens it by etching: the shadow
                // line with a highlight line beneath it, which reads as a groove rather than a bar. That
                // trick needs a background to lift against and does nothing on a white menu, so the same
                // effect is had by letting the menu show through the rule instead.
                //
                // Opacity rather than a lighter colour because it stays right in both directions: on a dark
                // theme pack the same rule softens against a dark menu, where a fixed light grey would glare.
                Opacity = 0.45,
            }),
        };
    }

    private static IReadOnlyList<ComponentInstance> SubItemsOf(ComponentInstance component) =>
        component.BaseClass is MenuComponentClass &&
        component.GetPropertyOrDefault(MenuComponentClass.SubItemsProperty) is { } subItems
            ? subItems
            : [];

    /// <summary>
    /// One menu item and everything under it, or a separator.
    ///
    /// Click is dispatched through the MENU rather than through the item, because a sub-item lives in a
    /// popup with its own visual root: the usual walk up the tree to find the execution root leaves the
    /// window entirely and finds nothing, so every submenu item would silently do nothing while the
    /// top-level ones worked.
    /// </summary>
    private static Control? BuildMenuItem(ComponentInstance component, Menu menu, List<(KeyGesture Gesture, Action<Action> Invoke)> shortcuts,
        ItemsControl parent, List<(ComponentInstance Component, Control Control, ItemsControl Parent)> built)
    {
        var caption = component.GetPropertyOrDefault(VBProperties.CaptionProperty);

        // VB6 spells a separator as a menu whose caption is a single hyphen.
        if (caption == "-")
        {
            var separator = NewMenuSeparator<VBMenuSeparator>();
            separator.IsVisible = component.GetPropertyOrDefault(VBProperties.VisibleProperty);
            ComponentBaseClass.ApplyUnreadableCompanionProperties(component, separator);
            built.Add((component, separator, parent));
            return separator;
        }

        var item = (VBMenu)((ComponentBaseClass)component.BaseClass).InstantiateForRun(component);
        built.Add((component, item, parent));

        var name = component.GetPropertyOrDefault(VBProperties.NameProperty);
        if (name is not null)
        {
            WireMenuClick(item, name, menu);

            if (VBMenuShortcut.TryParse(component, out var gesture))
            {
                // Displays right-aligned in the item, as VB6 draws it.
                item.InputGesture = gesture;
                shortcuts.Add((gesture, disabled => RaiseShortcut(item, name, menu, disabled)));
            }
        }

        foreach (var child in SubItemsOf(component))
            if (BuildMenuItem(child, menu, shortcuts, item, built) is { } childItem)
                item.Items.Add(childItem);

        return item;
    }

    private static void WireMenuClick(MenuItem item, string name, Menu menu)
    {
        // Click bubbles, so a submenu click reaches every ancestor item too, where VB6 raises the chosen item's alone.
        item.Click += (_, e) =>
        {
            if (ReferenceEquals(e.Source, item))
                RaiseMenuClick(item, name, menu);
        };
        // A menu that holds items raises its Click as they open, a submenu as much as a top-level one, so a program can
        // enable and disable them first (measured, #1344). Avalonia raises Click only for an item with none. Opening
        // bubbles too, so a submenu opening reaches its parent, which raised its own when it opened.
        item.SubmenuOpened += (_, e) =>
        {
            if (ReferenceEquals(e.Source, item))
                RaiseMenuClick(item, name, menu);
        };
    }

    // The item's Click, with its Index first when it is an element of a menu control array: `mnuLevel_Click(Index As
    // Integer)` (#1126).
    private static void RaiseMenuClick(Control item, string name, Menu menu) =>
        (MenuMembers.MdiOwner(item) ?? menu.FindAncestorOfType<IModuleExecutionRoot>())?.ExecuteSub($"{name}_Click", MenuArgs(item));

    private static Vb6Value[]? MenuArgs(Control item) => VBProps.GetIndex(item) is { } index ? [new Vb6Value(index)] : null;

    /// <summary>
    /// A menu shortcut, as vb6.exe raises it (measured, #1344): the Click of each menu from the top-level one down to the
    /// item, stopping at the first that is disabled or hidden, whose Click is not raised. So nothing is raised under a
    /// disabled or hidden top-level menu, only Top's under a disabled Sub, and Top's and Sub's for a disabled item.
    /// </summary>
    /// <remarks>
    /// Each is asked at its turn, after the Clicks above it have run: vb6.exe raised an item a parent's Click had just
    /// enabled. That a menu between the two is asked late as well is assumed rather than measured.
    /// </remarks>
    private static void RaiseShortcut(VBMenu item, string name, Menu menu, Action disabled)
    {
        var owner = MenuMembers.MdiOwner(item);
        if (owner?.Window is MdiChildFrame { IsActive: false }
            || (owner ?? menu.FindAncestorOfType<IModuleExecutionRoot>()) is not { } root)
            return;
        var chain = new List<VBMenu> { item };
        for (var parent = item.Parent as VBMenu; parent is not null; parent = parent.Parent as VBMenu)
            chain.Insert(0, parent);
        for (var i = 0; i < chain.Count; i++)
        {
            var reached = chain.GetRange(0, i + 1);
            var linkName = i == chain.Count - 1 ? name : VBProps.GetName(chain[i]);
            if (ReferenceEquals(chain[i], item))
            {
                Task CheckDisabled()
                {
                    if (item.IsVisible && !item.IsEnabled
                        && chain.Take(chain.Count - 1).All(m => m.IsEnabled && m.IsVisible))
                        disabled();
                    return Task.CompletedTask;
                }
                // Even an item without a Click handler passes its Ctrl character on (#5371).
                if (root.Events is { } events)
                    events.Raise("MenuShortcut", CheckDisabled);
                else
                    _ = CheckDisabled();
            }
            if (linkName is not null)
                root.ExecuteSubIf($"{linkName}_Click", MenuArgs(chain[i]), () => reached.TrueForAll(m => m.IsEnabled && m.IsVisible));
        }
    }

    /// <summary>
    /// A new element of a menu control array, for <c>Load mnuRecent(n)</c>: a copy of the array's first element as it
    /// stands, its caption, tick, Enabled and Visible included (measured, #1126). Unlike a loaded control, which starts
    /// hidden, a loaded menu is visible when the element it copies is. Its Shortcut is not copied, which is unmeasured.
    /// </summary>
    private static Control NewMenuLike(ComponentInstance component, Control live, Menu menu)
    {
        if (live is not VBMenu first)
        {
            var separator = new VBMenuSeparator { IsVisible = live.IsVisible };
            ComponentBaseClass.ApplyUnreadableCompanionProperties(component, separator);
            return separator;
        }
        var item = (VBMenu)((ComponentBaseClass)component.BaseClass).InstantiateForRun(component);
        item.Header = first.Header;
        item.Checked = first.Checked;
        item.IsEnabled = first.IsEnabled;
        item.IsVisible = first.IsVisible;
        if (component.GetPropertyOrDefault(VBProperties.NameProperty) is { } name)
            WireMenuClick(item, name, menu);
        return item;
    }

    /// <summary>
    /// The components a form places directly on its own canvas: everything the form itself contains, plus
    /// anything nothing has claimed.
    ///
    /// Two populations end up unclaimed, and both belong here. A form the designer built has no containment
    /// links recorded on it at all, so every one of its controls arrives with a null Container; and a menu
    /// is never contained by anything, yet it shares the component list with the controls. Filtering on
    /// "has a container" alone would drop the first population entirely and leave a blank form.
    /// </summary>
    /// <summary>
    /// The form's controls in the order its file holds their blocks: a container before what it holds, a menu before
    /// its submenus, and a block HexIDE keeps as text at the place it was read, among its container's children by its
    /// ordinal, as the writer puts it back. For the Controls collection, group each set of siblings by windowed,
    /// windowless and menu before visiting their contents (measured, #8004).
    /// </summary>
    private static IEnumerable<Control> InFileOrder(FormDefinition element, Dictionary<ComponentInstance, Control> placed,
        Dictionary<string, Control> dialogs, Dictionary<string, ComponentInstance> runtimeBlocks, bool forControls = false)
    {
        var root = element.Components.FirstOrDefault(c => c.BaseClass is FormComponentClass);
        if (root is null)
            yield break;
        var claimed = new HashSet<ComponentInstance>();
        foreach (var component in element.Components)
            if (component != root)
                foreach (var child in ChildrenOf(component))
                    claimed.Add(child);

        var order = new List<Control>();
        void AddCarried(string text)
        {
            if (dialogs.TryGetValue(text, out var dialog))
                order.Add(dialog);
            if (runtimeBlocks.TryGetValue(text, out var component))
                Walk(component, ChildrenOf(component));
        }

        void Walk(ComponentInstance container, IReadOnlyList<ComponentInstance> children)
        {
            var siblings = SiblingsInFileOrder(container, children);
            if (forControls)
                siblings = siblings.OrderBy(entry => entry.Component?.BaseClass switch
                {
                    MenuComponentClass => 2,
                    ComponentBaseClass { IsWindowless: true } => 1,
                    _ => 0,
                });
            foreach (var (component, carried) in siblings)
            {
                if (component is null)
                {
                    AddCarried(carried!);
                    continue;
                }
                if (placed.TryGetValue(component, out var control))
                    order.Add(control);
                Walk(component, ChildrenOf(component));
            }
        }
        Walk(root, element.Components.Where(c => c != root && !claimed.Contains(c)).ToList());
        foreach (var control in order)
            yield return control;

        static IEnumerable<(ComponentInstance? Component, string? Carried)> SiblingsInFileOrder(
            ComponentInstance container, IReadOnlyList<ComponentInstance> children)
        {
            var blocks = container.PreservedChildSubtrees;
            var child = 0;
            var block = 0;
            for (var position = 0; position < children.Count + blocks.Count; position++)
            {
                if (block < blocks.Count && blocks[block].Ordinal <= position)
                    yield return (null, blocks[block++].Text);
                else if (child < children.Count)
                    yield return (children[child++], null);
            }
            for (; block < blocks.Count; block++)
                yield return (null, blocks[block].Text);
            for (; child < children.Count; child++)
                yield return (children[child], null);
        }
    }

    // A menu's children are its submenus, and anything else's the controls it contains.
    private static IReadOnlyList<ComponentInstance> ChildrenOf(ComponentInstance component) =>
        component.BaseClass is MenuComponentClass ? SubItemsOf(component) : component.ContainedControls;

    private static IEnumerable<ComponentInstance> TopLevelComponents(FormDefinition element)
    {
        var form = element.Components.FirstOrDefault(c => c.BaseClass is FormComponentClass);
        foreach (var component in element.Components)
        {
            if (component.BaseClass is FormComponentClass)
                continue;
            // A menu belongs in the menu bar, not on the canvas. It has no Left/Top/Width/Height, so placing
            // one here made it a zero-sized child of the form at the origin — invisible, but present in the
            // visual tree and in the way.
            if (component.BaseClass is MenuComponentClass)
                continue;
            // Placed by its own container's recursion instead.
            if (component.Container is not null && !ReferenceEquals(component.Container, form))
                continue;
            yield return component;
        }
    }

    /// <summary>
    /// A control <c>Controls.Add</c> makes (#1556), as vb6.exe makes one (measured, the oracle's "Controls.Add and
    /// Controls.Remove"): at 0, 0 in its container, its class's size, hidden, with an empty Caption and Text, the form's
    /// font as it stands at that moment, and under every control already there.
    /// </summary>
    private static Control MakeAtRunTime(ComponentBaseClass componentClass, string name, Control? container, Canvas formCanvas,
        FormDefinition form)
    {
        var host = formCanvas;
        if (container is not null)
        {
            ComponentBaseClass containerClass = container is VBFrame ? FrameComponentClass.Instance : PictureBoxComponentClass.Instance;
            if (!containerClass.TryGetChildHost(container, out var childHost))
                throw new NotImplementedException($"Controls.Add into this {containerClass.ClassName} is not implemented (#1556)");
            host = childHost;
        }
        var font = formCanvas.FindLogicalAncestorOfType<Window>() is { } window ? AttachedProperties.GetFont(window) : null;
        font ??= form.Components.FirstOrDefault(c => c.BaseClass is FormComponentClass)?.GetPropertyOrDefault(VBProperties.FontProperty);

        var component = new ComponentInstance(componentClass, name)
            .SetProperty(VBProperties.CaptionProperty, "")
            .SetProperty(VBProperties.TextProperty, "")
            .SetProperty(VBProperties.VisibleProperty, false)
            .SetProperty(VBProperties.LeftProperty, 0)
            .SetProperty(VBProperties.TopProperty, 0);
        if (font is { } f)
            component.SetProperty(VBProperties.FontProperty, f);
        // A Timer's Interval is 0 (measured), which the property's own default isn't yet (#2068).
        if (componentClass is TimerComponentClass)
            component.SetProperty(VBProperties.IntervalProperty, 0);
        if (AddedSize(componentClass, font) is var (width, height))
            component.SetProperty(VBProperties.WidthProperty, width / VBScaleModeExtensions.PixelToTwips)
                .SetProperty(VBProperties.HeightProperty, height / VBScaleModeExtensions.PixelToTwips);

        Control? made = null;
        PlaceComponentTree(component, host, formCanvas, form, (_, control, _) => made = control, fromFile: false);
        VBProps.SetRunTimeId(made!);
        return made!;
    }

    // Each class's size when Controls.Add makes it, in twips (measured): 1200 by 480, but for these. None for a Timer, which
    // has no position, nor a Line, whose ends are all 0.
    private static (double Width, double Height)? AddedSize(ComponentBaseClass componentClass, VBFont? font) => componentClass switch
    {
        TimerComponentClass or LineComponentClass => null,
        // #7880 measured the added TreeView's tab order. Its size uses the existing component defaults.
        Components.InBox.TreeViewComponentClass => null,
        ListBoxComponentClass => (1200, AddedListBoxHeight(font)),
        ComboBoxComponentClass => (1200, 315),
        HScrollBarComponentClass => (1200, 240),
        VScrollBarComponentClass => (240, 1200),
        _ => (1200, 480),
    };

    private static double AddedListBoxHeight(VBFont? font)
    {
        if (ListBoxRowHeights.DefaultHeightTwips(font, forControlsAdd: true) is { } height)
            return height;
        throw new NotImplementedException(
            $"Controls.Add of a ListBox in {font?.FontFamilyName} {font?.Size} is not implemented: its height follows its font, " +
            "and was measured for fourteen fonts, not this one (#1556)");
    }

    /// <summary>
    /// Places one component on <paramref name="host"/> and recurses into whatever it contains.
    ///
    /// Shared by the running form and the hosted-UserControl spawner, which stay separate methods on
    /// purpose: only the first allocates interpreter variables and builds control-array groups, and folding
    /// them together would give a UserControl hosted on a form a second set of both.
    /// </summary>
    /// <param name="formCanvas">
    /// Where non-visual components go regardless of what contains them. A Timer is not drawn, so it has no
    /// place inside a Frame's clipped host; the model still records the container so the file round-trips.
    /// </param>
    private static void PlaceComponentTree(ComponentInstance component, Canvas host, Canvas formCanvas, FormDefinition form,
        Action<ComponentInstance, Control, Canvas>? onPlaced = null, VbFiles? files = null, VBProgram? program = null,
        bool forRun = true, Func<ComponentInstance, bool>? keep = null, bool fromFile = true)
    {
        if (keep?.Invoke(component) == false)
            return;
        var componentClass = (ComponentBaseClass)component.BaseClass;
        var control = componentClass switch
        {
            FileSystemListBoxComponentClass list when files is not null => list.InstantiateForRuntime(component, files),
            Components.InBox.ToolbarComponentClass toolbar when forRun => toolbar.InstantiateForRuntime(component, form),
            UserControlComponentClass userControl when program is not null && program.Interpreter.Modules.TryGet(userControl.ClassName, out _) =>
                userControl.InstantiateForRuntime(component),
            _ => forRun ? componentClass.InstantiateForRun(component) : componentClass.Instantiate(component),
        };
        if (control is VBImageList images)
            images.DrawingHandles = AvaloniaInterop.DrawingHandles.For(formCanvas);
        // A missing companion may leave no OleObjectBlob on the instance (#858).
        if (control is VBOLE ole && (form.UnfaithfulSaveCauses & UnfaithfulSaveCause.UnreproducibleBinaryContent) != 0)
            ole.HasObjectState = true;
        if (component.GetPropertyOrDefault(FormDeserializer.SavedDragIconLineProperty))
            ControlDragIcon.MarkSaved(control);
        var target = componentClass.IsVisual || control is VBImageList && VBEnabled.ContainerOrParent(host) is VBToolbar
            ? host : formCanvas;

        Canvas.SetLeft(control, component.GetPropertyOrDefault(VBProperties.LeftProperty));
        Canvas.SetTop(control, component.GetPropertyOrDefault(VBProperties.TopProperty));

        if (componentClass.IsVisual)
        {
            control.Width = component.GetPropertyOrDefault(VBProperties.WidthProperty);
            control.Height = component.GetPropertyOrDefault(VBProperties.HeightProperty);
            VBVisibility.Set(control, component.GetPropertyOrDefault(VBProperties.VisibleProperty));
        }
        else
        {
            // A non-visual control has no Width/Height/Visible in the .frm, so those read back as zero — and
            // zero is not what VBTimer renders at, because its template pins Min/MaxWidth to 28. That is why
            // a running form has always shown a clock face in its top-left corner.
            control.IsVisible = false;
        }

        // A Line lays itself out from its endpoints, which are in its container's scale (#163).
        if (control is VBLine line)
        {
            if (forRun && fromFile)
            {
                var (units, origin) = LineComponentClass.SavedScale(component, form);
                line.Resolve(units, origin);
            }
            else
                line.Resolve(LineComponentClass.TwipsPerUnit(component, form));
        }

        // Under what its plane already holds there, so the first block in a container is drawn on top, and a windowless
        // control under every windowed one, as VB6 runs a form (measured, #1497).
        var windowless = componentClass.IsWindowless || (forRun && UserControlMembers.Windowless(control));
        ControlStacking.PlaceUnder(control, windowless, target);
        target.Children.Add(control);
        onPlaced?.Invoke(component, control, target);

        // A PictureBox's ScaleMode is the unit of the controls inside it (measured: in a pixel PictureBox, a TextBox at 150
        // twips reads 10), and of its own mouse events' X and Y. HexIDE keeps it as the line the .frm wrote. A Frame has
        // none, so its children stay in twips.
        if (componentClass.TryGetChildHost(control, out var ownHost) && DeclaredScaleMode(component) is { } scaleMode)
            VBProps.SetScaleMode(ownHost, scaleMode);
        if (control is VBPictureBox picture)
        {
            AvaloniaInterop.RuntimeScale.Initialize(picture, component);
            AvaloniaInterop.RuntimeDrawing.Initialize(picture, picture.ChildHost!, component, AvaloniaInterop.DrawingHandles.For(formCanvas));
        }
        // Where a control's client area starts, which is where its mouse X and Y count from. A 3-D bordered TextBox's is 2 pixels in, and
        // a flat or borderless one's at the edge (measured with GetClientRect, #974).
        var flat = component.GetPropertyOrDefault(VBProperties.AppearanceProperty) == VBAppearance.Flat;
        if (componentClass is TextBoxComponentClass && !flat && RawNumber(component, "BorderStyle") != 0)
            VBProps.SetClientInset(control, 2);
        // A flat list's is 1 pixel in, a 3-D one's 2, and a 3-D FileListBox's 3 (measured with the mouse, #8228). A DriveListBox has no mouse events.
        if (componentClass is ListBoxComponentClass or DirListBoxComponentClass or FileListBoxComponentClass)
            VBProps.SetClientInset(control, flat ? 1 : componentClass is FileListBoxComponentClass ? 3 : 2);

        if (!componentClass.TryGetChildHost(control, out var childHost))
        {
            // A class that is not a container cannot have been recorded as one by the deserializer, so this
            // is unreachable from a loaded file. Placing the children on this control's own host keeps them
            // on screen rather than dropping them silently if some other path ever gets it wrong.
            childHost = host;
        }

        foreach (var child in component.ContainedControls)
            PlaceComponentTree(child, childHost, formCanvas, form, onPlaced, files, program, forRun, keep, fromFile);
        if (control is VBSSTab tab)
            component.GetPropertyOrDefault(Components.InBox.SSTabSavedState.Property)?.PlacePages(tab);
    }

    // The ScaleMode a container's .frm block declares, from the line HexIDE preserves for it: `ScaleMode = 3  'Pixel`.
    internal static VBScaleMode? DeclaredScaleMode(ComponentInstance component) =>
        SavedScaleMode(component) is { } mode && Enum.IsDefined(typeof(VBScaleMode), mode) ? (VBScaleMode)mode : null;

    /// <summary>
    /// The designer caption's image, generic-window stand-in and visibility (#2716), and the title bar BorderStyle gives
    /// it (#5304).
    /// </summary>
    internal static DesignerCaption ReadDesignerCaption(ComponentInstance form)
    {
        var icon = AvaloniaInterop.FormIcon.Read(form);
        var image = icon.Image;
        if (icon.Kind == AvaloniaInterop.FormIconKind.Default)
        {
            using var source = Avalonia.Platform.AssetLoader.Open(new Uri("avares://HexIDE.Runtime/form.ico"));
            using var bytes = new MemoryStream();
            source.CopyTo(bytes);
            image = bytes.ToArray();
        }
        var borderStyle = form.TryGetProperty(FormProperties.FormBorderStyleProperty, out var style)
            ? (int)style
            : RawNumber(form, "BorderStyle") ?? (int)form.GetPropertyOrDefault(FormProperties.FormBorderStyleProperty);
        var titleBar = (VBFormBorderStyle)borderStyle switch
        {
            VBFormBorderStyle.None => DesignerTitleBar.None,
            VBFormBorderStyle.FixedDialog => DesignerTitleBar.Dialog,
            VBFormBorderStyle.FixedToolWindow or VBFormBorderStyle.SizableToolWindow => DesignerTitleBar.ToolWindow,
            _ => DesignerTitleBar.Window,
        };
        // The designer's border matches the running form's at 96 dpi on Windows 10 (#6042, #6071, oracle PR #6070).
        var frame = AvaloniaInterop.FormFrame.Of(borderStyle, captionBar: true, menu: false);
        return new DesignerCaption(image, icon.Kind == AvaloniaInterop.FormIconKind.None,
            titleBar != DesignerTitleBar.ToolWindow && RawNumber(form, "ControlBox") != 0)
        {
            TitleBar = titleBar,
            FrameWidth = (int)(frame.Across / (2 * VBScaleModeExtensions.PixelToTwips)),
        };
    }

    // The number on a property line HexIDE preserves without modelling it, as a Double, sign and fraction included:
    // `ScaleTop = -12.5`. Null when the component has no such line, or its value is not a number.
    internal static double? RawDouble(ComponentInstance component, string name)
    {
        foreach (var property in component.UnknownRawProperties)
        {
            if (!property.Name.Equals(name, StringComparison.OrdinalIgnoreCase) || property.Lines.Count == 0)
                continue;
            if (ParseRawDouble(property.Lines[0]) is { } number)
                return number;
        }
        return null;
    }

    // #6775 keeps the legacy Boolean interpretation of carried MultiLine spellings, including NaN and Infinity.
    internal static double? ParseRawDouble(string line)
    {
        var value = line.AsSpan(line.IndexOf('=') + 1).Trim();
        var end = value.IndexOfAny(' ', '\'');
        return double.TryParse(end < 0 ? value : value[..end], NumberStyles.Float, CultureInfo.InvariantCulture,
            out var number) ? number : null;
    }

    // The number on a property line HexIDE preserves without modelling it, such as `BorderStyle = 0  'None`.
    internal static int? RawNumber(ComponentInstance component, string name)
    {
        foreach (var property in component.UnknownRawProperties)
        {
            if (!property.Name.Equals(name, StringComparison.OrdinalIgnoreCase) || property.Lines.Count == 0)
                continue;
            if (property.EditedValue is { } edited && int.TryParse(edited, out var editedNumber))
                return editedNumber;
            if (RawNumberFromLine(property.Lines[0]) is { } number)
                return number;
        }
        return null;
    }

    // A container's ScaleMode. VB6 goes by the last of several lines (#7773, oracle PR #7779); where one of them isn't a
    // number it sets, which wasn't measured beside others, the first number stands as it did.
    internal static int? SavedScaleMode(ComponentInstance component)
    {
        int? last = null;
        foreach (var property in component.UnknownRawProperties)
        {
            if (!property.Name.Equals("ScaleMode", StringComparison.OrdinalIgnoreCase) || property.Lines.Count == 0)
                continue;
            if (property.EditedValue is null && ParseRawDouble(property.Lines[0]) is { } mode and >= 0 and <= 100 && mode == Math.Truncate(mode))
                last = (int)mode;
            else
                return RawNumber(component, "ScaleMode");
        }
        return last;
    }

    internal static int? RawNumberFromLine(string line)
    {
        var value = line[(line.IndexOf('=') + 1)..].TrimStart();
        var digits = value.Length - value.TrimStart("0123456789".ToCharArray()).Length;
        return digits > 0 && int.TryParse(value[..digits], out var number) ? number : null;
    }

    private static string? UnknownClientSize(FormDefinition form) =>
        form.RootVBTypeName == "VB.Form" && (form.HeldOuterLines.Width is not null || form.HeldOuterLines.Height is not null)
            ? $"HexIDE can't size {form.Name} from its outer window lines: VB6 hasn't been measured with {form.OuterSizeUnmeasuredReason ?? "these window size lines"} (#6736)."
            : null;

    /// <summary>
    /// A form holding a control HexIDE cannot create, or a data-bound control, is refused before placement (#857, #859).
    /// Left out, the control made the form a different program: code naming it read Empty, was told the name was not defined, or skipped a call
    /// with Err.Number 0, and a form whose code never names it ran as if it had never held it. This is an engine limit,
    /// so no On Error in the program can trap it. A form the designer opens is not refused: it shows what it holds.
    /// </summary>
    private static void RefuseUnsupportedControls(FormDefinition element, Dictionary<string, ComponentInstance> runtimeBlocks,
        IReadOnlyList<ComponentInstance> runtimeComponents, bool useSavedCarriedContainers, Func<string, bool> keepBlock)
    {
        var lines = new List<(string Text, UserControlExpansion.Refusal? Expansion)>();
        // The lines that name a control HexIDE leaves out by design (#7025).
        var excluded = new HashSet<string>(StringComparer.Ordinal);
        if (UnknownClientSize(element) is { } sizeRefusal)
            lines.Add((sizeRefusal, null));
        var carried = runtimeComponents.SelectMany(component =>
        {
            var blocked = component.GetPropertyOrDefault(FormDeserializer.OverLimitUserControlBlocksProperty);
            return component.PreservedChildSubtrees.Select(block => (Owner: component, Block: block,
                Limit: blocked is not null && blocked.TryGetValue(block.DocumentOrder, out var reason) ? (UserControlExpansion.Limit?)reason : null));
        }).Where(item => keepBlock(item.Block.Text)).OrderBy(item => item.Block.DocumentOrder);
        HashSet<ComponentInstance>? placeable = null;
        foreach (var (owner, block, limit) in carried)
        {
            // The owner's type as its file spells it: a ComctlLib.ProgressBar isn't named as MSComctlLib's (#824).
            (string Type, string Name)? savedOwner = useSavedCarriedContainers && owner.BaseClass is not FormComponentClass
                ? (owner.BaseClass is Components.InBox.InBoxComponentClass inBox ? inBox.TypeNameOf(owner) : owner.VBTypeName,
                    owner.GetPropertyOrDefault(VBProperties.NameProperty) ?? "")
                : null;
            // An over-limit project control is refused even when its type name matches an in-box runtime reader.
            if (limit is not null || !runtimeBlocks.ContainsKey(block.Text) && RuntimeControlBlock(block.Text, "MSComCtl2.UpDown") is null
                && RuntimeControlBlock(block.Text, "MSComCtl2.FlatScrollBar") is null
                && RuntimeControlBlock(block.Text, "MSComCtl2.Animation") is null
                && RuntimeControlBlock(block.Text, "MSComCtl2.DTPicker") is null)
                DescribeUncreatable(block.Text, lines, limit, excluded, savedOwner);
            else if (savedOwner is not null && (!owner.BaseClass.IsContainer
                || !(placeable ??= CanvasComponents(element, runtimeBlocks.Values)).Contains(owner)))
            {
                var (control, _) = new VbFrmFormatDeserializer().Deserialize(block.Text);
                lines.Add((UncreatableControl(control.Type, control.Name, null, savedOwner), null));
            }
        }
        // A loaded .ctl can change in place. Recheck the current graph once at the form, before any recursive instantiation.
        if (element.RootVBTypeName != "VB.UserControl"
            && new UserControlExpansion().FirstOverLimitPlacement(element, runtimeComponents) is { } refusal)
            lines.Add((refusal.English, refusal));
        foreach (var component in runtimeComponents)
        {
            foreach (var (property, cause) in FormDeserializer.UnreadableCompanionProperties(component))
            {
                if (property == VBProperties.TagProperty.Name || property == VBProperties.ToolTipTextProperty.Name)
                    continue;
                if (property == VBProperties.TextProperty.Name && component.BaseClass is ComboBoxComponentClass
                    && ComboBoxComponentClass.IsDropdownList(component))
                    continue;
                var name = component.GetPropertyOrDefault(VBProperties.NameProperty);
                lines.Add((FormDeserializer.UnreadableCompanionMessage(name, property, cause), null));
            }
            if (component.BaseClass is PlaceholderComponentClass placeholder)
            {
                var name = component.GetPropertyOrDefault(VBProperties.NameProperty);
                lines.Add(($"HexIDE cannot create {name} ({placeholder.VBTypeName}), because its UserControl didn't load.", null));
            }
            if (component.BaseClass is ComponentBaseClass { RunTimeIssue: { } issue })
            {
                var text = UncreatableControl(component.VBTypeName, component.GetPropertyOrDefault(VBProperties.NameProperty), issue);
                lines.Add((text, null));
                if (ExcludedControls.ContainsKey(component.VBTypeName))
                    excluded.Add(text);
                continue;
            }
            foreach (var property in component.UnknownRawProperties)
                if (property.Name.Equals("DataSource", StringComparison.OrdinalIgnoreCase))
                {
                    var line = property.Lines.FirstOrDefault() ?? "";
                    var source = DesignTimeValue(line[(line.IndexOf('=') + 1)..].Trim());
                    var name = component.GetPropertyOrDefault(VBProperties.NameProperty);
                    lines.Add(($"HexIDE does not implement data binding: {name} has DataSource {source.Value}.", null));
                }
        }
        if (lines.Any(line => line.Expansion is not null))
            throw new UserControlExpansion.RunRefusal(lines);
        if (lines.Count > 0)
        {
            var message = string.Join("\n", lines.Select(line => line.Text).Distinct());
            throw lines.All(line => excluded.Contains(line.Text))
                ? new ExcludedControlRefusal(message)
                : new NotImplementedException(message);
        }
    }

    // The same trees PlaceComponentTree walks, a carried Toolbar's included (#7594). A component in the flat list can
    // have an unavailable owner.
    private static HashSet<ComponentInstance> CanvasComponents(FormDefinition element, IEnumerable<ComponentInstance> runtimeBlocks)
    {
        var components = new HashSet<ComponentInstance>();
        var pending = new Stack<ComponentInstance>(TopLevelComponents(element).Concat(runtimeBlocks));
        while (pending.TryPop(out var component))
            if (components.Add(component))
                foreach (var child in component.ContainedControls)
                    pending.Push(child);
        return components;
    }

    private static VBSerializedComponent? ImageComboBlock(string block)
    {
        var first = block.TrimStart().Split('\n', 2)[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (first.Length < 3 || !first[1].Equals("MSComctlLib.ImageCombo", StringComparison.OrdinalIgnoreCase))
            return null;
        var (component, _) = new VbFrmFormatDeserializer().Deserialize(block);
        if (component.SubComponents.Count != 0 || component.Properties.Keys.Any(k => k.Equals("Index", StringComparison.OrdinalIgnoreCase)))
            return null;
        return component;
    }

    /// <summary>
    /// A block for a control HexIDE creates at run time from the block itself, the UpDown's (#1093): its name, and the
    /// properties it sets, as code would set them. Null for any other block, and for one this can't create: one holding
    /// a control, or an element of a control array.
    /// </summary>
    /// <remarks>The OCX's own properties, <c>_ExtentX</c>, <c>_ExtentY</c> and <c>_Version</c>, mean nothing to a running program.</remarks>
    private static (string Name, List<(string Property, Vb6Value Value)> Properties)? RuntimeControlBlock(string block, string typeName) =>
        RawRuntimeControlBlock(block, typeName) is { } saved
            ? (saved.Name, saved.Properties.Select(p => (p.Property, DesignTimeValue(p.Text))).ToList())
            : null;

    private static (string Name, List<(string Property, string Text)> Properties)? RawRuntimeControlBlock(string block, string typeName)
    {
        var lines = block.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        if (lines.Count < 2)
            return null;
        var begin = lines[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (begin.Length < 3 || !begin[0].Equals("Begin", StringComparison.OrdinalIgnoreCase)
            || !begin[1].Equals(typeName, StringComparison.OrdinalIgnoreCase))
            return null;
        var properties = new List<(string, string)>();
        foreach (var line in lines.Skip(1).SkipLast(1))
        {
            if (line.StartsWith("Begin", StringComparison.OrdinalIgnoreCase))
                return null;
            var equals = line.IndexOf('=');
            if (equals < 0)
                continue;
            var name = line[..equals].Trim();
            var text = line[(equals + 1)..].Trim();
            if (name.Equals("Index", StringComparison.OrdinalIgnoreCase))
                return null;
            if (name.StartsWith('_'))
                continue;
            properties.Add((name, text));
        }
        return (begin[2], properties);
    }

    // A value as the .frm writes it: a quoted string, -1 or 0 for a Boolean, or a number, with any trailing comment
    // dropped. The control's own setter converts it to the property's type, as an assignment would.
    internal static Vb6Value DesignTimeValue(string text)
    {
        if (text.StartsWith('"'))
        {
            var end = text.LastIndexOf('"');
            return new Vb6Value(text[1..Math.Max(1, end)].Replace("\"\"", "\""));
        }
        var token = text.Split(' ', 2)[0];
        if (token.StartsWith("&H", StringComparison.OrdinalIgnoreCase)
            && long.TryParse(token[2..].TrimEnd('&'), System.Globalization.NumberStyles.HexNumber, null, out var hex))
            return new Vb6Value(hex);
        if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
            return new Vb6Value(number);
        return new Vb6Value(token);
    }

    // Every control in a preserved block, from its Begin lines: the block's own, then each nested one. A control nested in
    // one can't be created either, even one HexIDE models, because the block is carried as text and nothing in it is read.
    // A control array's elements share a name, so they are named once.
    private static void DescribeUncreatable(string block, List<(string Text, UserControlExpansion.Refusal? Expansion)> lines,
        UserControlExpansion.Limit? limit, ISet<string> excluded, (string Type, string Name)? savedOwner)
    {
        var containers = new Stack<(string Type, string Name)>();
        foreach (var raw in block.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Equals("End", StringComparison.OrdinalIgnoreCase) || line.StartsWith("End ", StringComparison.OrdinalIgnoreCase))
            {
                containers.TryPop(out _);
                continue;
            }
            // BeginProperty opens a property block, not a control.
            if (!line.StartsWith("Begin ", StringComparison.OrdinalIgnoreCase))
                continue;
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 3)
                continue;
            var hasParent = containers.TryPeek(out var parent);
            if (!hasParent && limit is { } reason)
            {
                var refusal = new UserControlExpansion.Refusal(parts[2], parts[1], reason);
                lines.Add((refusal.English, refusal));
            }
            else
            {
                var text = UncreatableControl(parts[1], parts[2], TrackingIssue(parts[1]), hasParent ? parent : savedOwner);
                lines.Add((text, null));
                if (ExcludedControls.ContainsKey(parts[1]))
                    excluded.Add(text);
            }
            containers.Push((parts[1], parts[2]));
        }
    }

    // The issue tracking a type HexIDE will model: Internet Explorer's WebBrowser, which #6995 will host through COM; an
    // in-box ActiveX control's (#1082); or the run time of a class it models only at design time, such as a FileListBox
    // carried inside a block it can't create (#164).
    // Since #164's runtime slice, a carried FileListBox still names its container but no longer names the issue.
    private static int? TrackingIssue(string typeName)
    {
        if (typeName.Equals("SHDocVwCtl.WebBrowser", StringComparison.OrdinalIgnoreCase))
            return 6995;
        if (typeName.Equals("MSWinsockLib.Winsock", StringComparison.OrdinalIgnoreCase))
            return 6394;
        if (typeName.Equals("InetCtlsObjects.Inet", StringComparison.OrdinalIgnoreCase))
            return 6395;
        return Components.InBox.InBoxComponentClass.IssueFor(typeName)
               ?? BasicProvider.Components.OfType<ComponentBaseClass>()
                   .FirstOrDefault(c => c.VBTypeName.Equals(typeName, StringComparison.OrdinalIgnoreCase))?.RunTimeIssue;
    }

    // No control is left out by design now (#7446).
    private static readonly Dictionary<string, (string Reason, int Issue)> ExcludedControls = new(StringComparer.OrdinalIgnoreCase);

    private static string UncreatableControl(string typeName, string? name, int? issue, (string Type, string Name)? outer = null)
    {
        if (ExcludedControls.TryGetValue(typeName, out var exclusion))
            return outer is { } parent
                ? $"{name}, inside {parent.Name} ({parent.Type}), {exclusion.Reason} (#{exclusion.Issue})."
                : $"{name} ({typeName}) {exclusion.Reason} (#{exclusion.Issue}).";

        // An in-box control HexIDE will model names the issue that tracks it (#1082).
        var tracked = issue is { } number ? $", which isn't implemented yet (#{number})" : "";
        return outer is { } container
            ? $"HexIDE cannot create {name}, inside {container.Name} ({container.Type}){tracked}."
            : $"HexIDE cannot create {name} ({typeName}){tracked}.";
    }

    public static Canvas SpawnComponentsForDesigner(
        FormDefinition formDef,
        IReadOnlyDictionary<string, ComponentBaseClass>? extraComponents = null)
    {
        var canvas = new Canvas { ClipToBounds = true };
        foreach (var component in TopLevelComponents(formDef))
            PlaceComponentTree(component, canvas, canvas, formDef, forRun: false);
        return canvas;
    }

    /// <summary>
    /// The project's code modules, in the shape <see cref="BasicInterpreter"/> takes them.
    ///
    /// <para>
    /// One place, because there are three run paths — a form, a form in the browser host, and <c>Sub
    /// Main</c> — and they answered this question differently. <c>Sub Main</c> loaded the modules and the
    /// form paths loaded none, so the same project behaved differently depending on its startup object
    /// (hexide-io/HexIDE#220). A shared helper is what stops that recurring the next time a fourth path
    /// appears.
    /// </para>
    ///
    /// <para>
    /// <b>UserControls and PropertyPages are deliberately excluded.</b> They are component-backed: each is
    /// instantiated through the component model with its own execution context, and its code runs there.
    /// Loading one here as a free-standing module would run its declarations a second time, in the wrong
    /// scope.
    /// </para>
    ///
    /// <para>
    /// <b>Each module is its whole file, header included</b> (hexide-io/HexIDE#273 task 3.6), so the line
    /// a statement is on in the interpreter is the line the code window shows it on. The grammar parses the
    /// header and the walk executes none of it.
    /// </para>
    /// </summary>
    public static (IReadOnlyList<(string Name, string Code)> Standard,
                   IReadOnlyList<(string Name, string Code)> Classes)
        InterpreterModules(ProjectDefinition? project)
    {
        if (project is null)
            return ([], []);

        static IReadOnlyList<(string, string)> Of(ProjectDefinition p, ModuleKind kind) =>
            p.Modules.Where(m => m.Kind == kind).Select(m => (m.Name, FormCodeText.WholeFile(m))).ToList();

        return (Of(project, ModuleKind.StandardModule), Of(project, ModuleKind.ClassModule));
    }

    public static Task RunForm(FormDefinition element, CancellationToken token, out VBFormRuntime window,
        Debugging.IDebugGate? debugController = null) => RunForm(element, token, out window, debugController, false);

    public static Task RunForm(FormDefinition element, CancellationToken token, out VBFormRuntime window,
        Debugging.IDebugGate? debugController, bool win64OnlySetOnWindows, OSPlatform? host = null) =>
        RunForm(element, token, out window, debugController, win64OnlySetOnWindows, host, commandLine: null);

    internal static Task RunForm(FormDefinition element, CancellationToken token, out VBFormRuntime window,
        Debugging.IDebugGate? debugController, bool win64OnlySetOnWindows, OSPlatform? host, bool compileOnDemand) =>
        RunForm(element, token, out window, debugController, win64OnlySetOnWindows, host, commandLine: null, compileOnDemand);

    /// <summary>
    /// Close the window made for a form whose preparation threw, before the caller rethrows (#7544). The preparation's
    /// exception is what the run reports, so a failure to close is logged rather than put in its place.
    /// </summary>
    internal static void CloseRefusedWindow(Action close)
    {
        try
        {
            close();
        }
        catch (Exception e)
        {
            Serilog.Log.Warning(e, "A refused form's window didn't close");
        }
    }

    private static Task RunForm(FormDefinition element, CancellationToken token, out VBFormRuntime window,
        Debugging.IDebugGate? debugController, bool win64OnlySetOnWindows, OSPlatform? host, string? commandLine,
        bool compileOnDemand = false, Action<VBProgram>? prepared = null)
    {
        var shown = window = DesktopWindow(element);
        VBProgram program;
        try
        {
            // Another form of the program gets a window of its own the same way (#822).
            program = PrepareForm(element, shown.Context, content => shown.Content = content, debugController, OpenWindow,
                win64OnlySetOnWindows, host, compileOnDemand);
        }
        catch
        {
            CloseRefusedWindow(shown.Close);
            throw;
        }
        // A made program's own command line, in place of the project's Command32 (#6391). Set before the form's Initialize.
        if (commandLine is not null)
            program.Interpreter.BuiltIns.CommandLine = commandLine;
        prepared?.Invoke(program);

        // The run lasts until the program ends, not until this window closes: the startup form can unload and leave
        // another form running (measured, #822).
        return StartAndShow(shown.Context, token, close: shown.Close, closeUnshown: shown.Close, showUntilClosed: () =>
        {
            // One that Load showed is left as it is: another form shown there keeps the activation (measured, #8066).
            if (!shown.IsShown)
                shown.ShowForm();
            return new TaskCompletionSource().Task;
        });
    }

    /// <summary>
    /// Run a loaded project as a made program runs it (#1062): from its startup form, or from <c>Sub Main</c> where the
    /// project starts there, with every form and module the project holds. The task completes when the program has ended.
    /// A project with no startup object, a missing or ambiguous Main, and a syntax error in any module throw before
    /// anything runs.
    /// </summary>
    /// <param name="startupWindow">The startup form's own window, or null for Sub Main or a child hosted by an MDI form.</param>
    public static Task RunMadeProgram(ProjectDefinition project, CancellationToken token, out VBFormRuntime? startupWindow,
        Debugging.IDebugGate? debugController = null) =>
        RunMadeProgramCore(project, token, out startupWindow, debugController, commandLine: null, waitForForms: true,
            compileOnDemand: false);

    internal static Task RunMadeProgram(ProjectDefinition project, CancellationToken token, out VBFormRuntime? startupWindow,
        Debugging.IDebugGate? debugController, string? commandLine, bool waitForForms, Action<VBProgram>? prepared = null) =>
        RunMadeProgramCore(project, token, out startupWindow, debugController, commandLine, waitForForms, compileOnDemand: false,
            prepared);

    /// <summary>
    /// Start with Compile On Demand enabled. The corpus smoke worker is the only caller.
    /// </summary>
    internal static Task RunAtF5ForCorpus(ProjectDefinition project, CancellationToken token, out VBFormRuntime? startupWindow) =>
        RunMadeProgramCore(project, token, out startupWindow, debugController: null, commandLine: null, waitForForms: true,
            compileOnDemand: true);

    private static Task RunMadeProgramCore(ProjectDefinition project, CancellationToken token, out VBFormRuntime? startupWindow,
        Debugging.IDebugGate? debugController, string? commandLine, bool waitForForms, bool compileOnDemand,
        Action<VBProgram>? prepared = null)
    {
        var form = project.StartsAtSubMain ? null
            : project.StartupForm ?? throw new VBCompileErrorException(BasicInterpreter.NoStartupObject);
        if (form is not null && !AvaloniaInterop.MenuMembers.IsMdiChild(form))
        {
            startupWindow = null;
            var run = RunForm(form, token, out var window, debugController, win64OnlySetOnWindows: false, host: null,
                commandLine, compileOnDemand, prepared);
            startupWindow = window;
            return run;
        }
        // Main has no window of its own, so its MsgBox and InputBox are centred on the screen: an owner that is never shown,
        // closed when the run ends so a box still open goes with it, as one over a form does.
        startupWindow = null;
        var owner = new Window();
        try
        {
            var context = new VBWindowContext(new StandaloneStandardLib(owner, ""));
            var program = form is null
                ? new VBProgram(project, context, debugController, OpenWindow, win64OnlySetOnWindows: false, host: null, compileOnDemand)
                : VBProgram.ForStartupChild(project, form, context, debugController, compileOnDemand: compileOnDemand);
            if (commandLine is not null)
                program.Interpreter.BuiltIns.CommandLine = commandLine;
            prepared?.Invoke(program);
            if (form is null)
                program.Interpreter.FindStartupSubMain();
            return RunThenClose(RunProgramEntry(program, token, waitForForms), owner);
        }
        catch
        {
            owner.Close();
            throw;
        }

        static async Task RunThenClose(Task run, Window owner)
        {
            try
            {
                await run;
            }
            finally
            {
                owner.Close();
            }
        }
    }

    /// <summary>A desktop window for one of a program's forms (#822).</summary>
    public static IFormView OpenWindow(FormDefinition definition)
    {
        return DesktopWindow(definition);
    }

    /// <summary>
    /// Run a program that starts at <c>Sub Main</c> until it ends (#822): Main has returned and no form is loaded, or the
    /// run was cancelled, by End, Stop or a fault, which closes every window. An error in Main is thrown, once every window
    /// it left has gone.
    /// </summary>
    public static Task RunSubMain(VBProgram program, CancellationToken token) =>
        RunProgramEntry(program, token);

    internal static async Task RunProgramEntry(VBProgram program, CancellationToken token, bool waitForForms = true)
    {
        await using var registration = token.Register(program.Abandon);
        try
        {
            await program.RunMainAsync();
            if ((waitForForms || program.Ended.IsCompleted) && !token.IsCancellationRequested)
                await program.Ended;
        }
        finally
        {
            if (!program.Ended.IsCompleted)
                program.Abandon();
            program.Events.Close();
            program.Interpreter.BuiltIns.Files.CloseAll();
        }
    }

    /// <summary>The form's own component in its definition.</summary>
    public static ComponentInstance FormComponentOf(FormDefinition element) =>
        element.Components.FirstOrDefault(x => x.BaseClass is FormComponentClass)
        ?? throw new Exception("No form found");

    /// <summary>
    /// Build a form's program into its window's context (#822). Every module the run loads is parsed here, so a syntax
    /// error throws before anything is shown. The form's whole file is the primary module, so its line numbers are the
    /// code window's, and it is named after the form, so the debug gate reports, and matches breakpoints by, the form's
    /// real name: the bare name the IDE pushes each document's breakpoints under. Then the form's instance is made and
    /// its controls put into it, held until it loads.
    /// </summary>
    /// <param name="openForm">
    /// How the host makes a window for the program's other forms (#822), or null in a host that runs the startup form only:
    /// a use of another form is then refused, naming #822.
    /// </param>
    public static VBProgram PrepareForm(FormDefinition element, VBWindowContext context, Action<Control> setContent,
        Debugging.IDebugGate? debugController, Func<FormDefinition, IFormView>? openForm = null) =>
        PrepareForm(element, context, setContent, debugController, openForm, false);

    public static VBProgram PrepareForm(FormDefinition element, VBWindowContext context, Action<Control> setContent,
        Debugging.IDebugGate? debugController, Func<FormDefinition, IFormView>? openForm, bool win64OnlySetOnWindows, OSPlatform? host = null) =>
        PrepareForm(element, context, setContent, debugController, openForm, win64OnlySetOnWindows, host, compileOnDemand: false);

    private static VBProgram PrepareForm(FormDefinition element, VBWindowContext context, Action<Control> setContent,
        Debugging.IDebugGate? debugController, Func<FormDefinition, IFormView>? openForm, bool win64OnlySetOnWindows,
        OSPlatform? host, bool compileOnDemand)
    {
        var program = new VBProgram(element, context, debugController, openForm, win64OnlySetOnWindows, host, compileOnDemand);
        setContent(SpawnComponents(element, context.ExecutionContext, context.InstanceEnv, context.StandardLibrary,
            context.FormInstance, program, context));
        context.HoldControlsUntilLoad();
        return program;
    }

    // OLE Automation, the one in-box library a .vbp lists as a Reference: VBA, VBRUN and VB are implicit.
    private const string StdoleGuid = "00020430-0000-0000-C000-000000000046";

    private static bool IsStdoleReference(VbReference reference) =>
        string.Equals(reference.Guid.Trim('{', '}'), StdoleGuid, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Tell an interpreter what of its project a declaration may name (#822 review): the project's forms, which are
    /// types though only the running one is a module, and whether the project references a type library beyond the
    /// in-box four, whose types the interpreter can't read.
    /// </summary>
    public static void DescribeProject(BasicInterpreter interpreter, ProjectDefinition? project)
    {
        if (project is null)
            return;
        interpreter.ProjectFormNames = new HashSet<string>(project.Forms.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
        interpreter.ReferencesOtherLibraries = project.References.Any(r => !IsStdoleReference(r));
        interpreter.ReferencesStdole = !project.ReferencesRead || project.References.Any(IsStdoleReference);
    }

    /// <summary>
    /// Start a prepared form, then show its window, as VB6 shows its startup form: Initialize and Load run before the
    /// window appears (measured, #822), so a Resize comes after Load. One they hid stays hidden (#8066). The task completes when the window closes, or when
    /// the start does not end in a form to show: a fault in Initialize or Load, End, the debugger's Stop, or the run
    /// cancelled first. Shown or not, a cancellation closes the form.
    /// </summary>
    /// <param name="closeUnshown">
    /// How to close the form before it was ever shown, or null when there is nothing to close. A desktop window must be
    /// closed even then: a MsgBox or InputBox opened from Initialize or Load waits on its owner's Closed, so a window
    /// left unclosed left the box standing, and answering it ran the ended run's Load on beside the next one (#820,
    /// #1010 review).
    /// </param>
    public static Task StartAndShow(VBWindowContext context, CancellationToken token, Action close, Func<Task> showUntilClosed,
        Action? closeUnshown = null)
    {
        var run = new TaskCompletionSource();
        var program = context.Program;
        // How the window goes while it was never shown, and then how it goes once it has been: also how an unloaded form's
        // window goes, once its handler has returned.
        context.CloseWindow = closeUnshown;
        // Where the run ends, its event pump closes, so nothing it left waiting can run beside the next one (#766). That is
        // the program's end (#822).
        void Ended()
        {
            context.Events.Close();
            // The program's files close with it, so what it printed reaches the disk (#1145).
            context.CloseFiles();
            run.TrySetResult();
        }
        token.Register(() =>
        {
            // Ended from outside the program, by End, Stop or a fault: every form's window goes, shown or not.
            if (program is not null)
            {
                program.Interpreter.DiscardPrinting();
                program.CloseAll();
            }
            else
                context.CloseOnce();
            Ended();
        });

        async Task StartThenShow()
        {
            try
            {
                var started = await context.StartAsync();
                if (token.IsCancellationRequested || run.Task.IsCompleted)
                    return;
                Task? closed = null;
                if (started)
                {
                    context.CloseWindow = close;
                    // One that Load or Initialize hid isn't shown, and the program runs on without it (#8066).
                    if (program is null || !context.HiddenByCode)
                        closed = showUntilClosed();
                }
                // A form that unloaded itself in Load is never shown, and its unload completes here (#1046 review). A form
                // whose start was a fault, or that the program ended, is never shown either, and nothing more runs (#1010).
                else if (context.UnloadedDuringStart)
                    await context.FinishUnloadAsync(closeUnshown);
                else
                {
                    // Its windows go with it, and their Timers, whoever hears of End.
                    program?.CloseAll();
                    return;
                }
                // The run lasts until the program ends: until no form is loaded (measured, #822). A host whose window can
                // close without an unload ends it there too.
                if (program is null)
                    await (closed ?? Task.CompletedTask);
                else if (closed is null)
                    await program.Ended;
                else
                    await await Task.WhenAny(program.Ended, closed);
            }
            catch (Exception fault) when (program?.Ended.IsFaulted == true)
            {
                run.TrySetException(fault);
            }
            finally
            {
                Ended();
            }
        }
        StartThenShow().ListenErrors();
        return run.Task;
    }
}
