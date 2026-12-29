using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.BuiltinControls;

/// <summary>A VB6 control array — N controls sharing one <see cref="Name"/> with distinct integer indices
/// (<c>Command1(0)</c>, <c>Command1(1)</c>, …). Bound to the shared name in module scope as a
/// <see cref="Vb6Value"/> (<c>CSharpProxyObject</c>), so the array name is a first-class object: <c>Command1(i)</c>
/// indexes it (the resolution sites read <see cref="TryGetElement"/>) and <c>.Count</c>/<c>.LBound</c>/<c>.UBound</c>
/// are <see cref="ICSharpPropertyBag"/> reads (all oracle-verified against vb6.exe). Backed by a sparse
/// <see cref="SortedDictionary{TKey,TValue}"/> because VB6 indices can be sparse and are grown dynamically by
/// <c>Load</c>/<c>Unload</c>.</summary>
public sealed class ControlArrayGroup : ICSharpProxy, ICSharpPropertyBag
{
    private readonly SortedDictionary<int, Control> elements = new();
    private readonly HashSet<int> writingTemplate = new();
    // Indices present at load time (from the .frm) — VB6 refuses to Unload a design-time element (Err 362).
    private readonly HashSet<int> designTimeIndices = new();
    // The lowest-index design-time component — Load clones it into the same container it came from.
    private ComponentInstance? template;
    private int templateIndex = int.MaxValue;
    // The canvas each element actually sits on, by index. Not one canvas for the whole group: a VB6 control
    // array genuinely spans containers — ODBC Log In.frm has a Frame that is itself array element 0, and
    // Treeview Listview Splitter.frm puts a two-element lblTitle array entirely inside one picTitles — so a
    // single field would clone a new element into whichever container happened to be registered last.
    private readonly Dictionary<int, Canvas> hosts = new();
    // For a menu control array (#1126): the menu each element sits in, and how to make a new element from the first.
    private readonly Dictionary<int, ItemsControl> menuHosts = new();
    private System.Func<Control, Control>? newMenuLike;

    public ControlArrayGroup(string name) => Name = name;

    /// <summary>The form's Controls collection, which an element loaded or unloaded at run time joins or leaves (#1060).</summary>
    internal FormControls? FormControls { get; set; }
    internal VBProgram? Program { get; set; }

    // The array each element is in, so a statement given the element itself, `Unload c`, can find it (#1060).
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Control, ControlArrayGroup> owners = new();

    /// <summary>The control array <paramref name="control"/> is an element of, if it is one.</summary>
    internal static bool TryGetArrayOf(Control control, out ControlArrayGroup group) => owners.TryGetValue(control, out group!);

    public string Name { get; }

    public int Count => elements.Count;

    /// <summary>The elements, index-ordered (ascending) — the enumeration order the Locals tree uses.</summary>
    public IReadOnlyDictionary<int, Control> Elements => elements;

    /// <summary>Register a design-time element (from the .frm). Tracks the lowest-index component as the Load
    /// template, and remembers which canvas each element sits on, so a later <see cref="Load"/> clones into
    /// the container the template came from rather than onto the form.</summary>
    public void AddDesignTimeElement(int index, Control control, ComponentInstance component, Canvas parentCanvas)
    {
        elements[index] = control;
        owners.AddOrUpdate(control, this);
        designTimeIndices.Add(index);
        hosts[index] = parentCanvas;
        if (index < templateIndex)
        {
            templateIndex = index;
            template = component;
        }
    }

    /// <summary>
    /// Register a design-time element of a menu control array (#1126): the menu item, the menu it sits in, and how to
    /// make a new element like the first, which is what <see cref="Load"/> does for a menu.
    /// </summary>
    public void AddDesignTimeMenuElement(int index, Control control, ItemsControl parent, System.Func<Control, Control> newLike)
    {
        elements[index] = control;
        owners.AddOrUpdate(control, this);
        designTimeIndices.Add(index);
        menuHosts[index] = parent;
        newMenuLike = newLike;
        if (index < templateIndex)
            templateIndex = index;
    }

    public bool TryGetElement(int index, out Control control) => elements.TryGetValue(index, out control!);

    /// <summary>VB6 <c>Load Command1(i)</c> — create a new element by cloning the lowest-index element's properties,
    /// forced to <c>Visible=False</c> (oracle: a loaded control starts hidden). Err 360 if the index already
    /// exists.</summary>
    public async Task Load(int index)
    {
        if (elements.ContainsKey(index) || writingTemplate.Contains(index))
            throw new VBRunTimeException(VBStandardError.ObjectAlreadyLoaded);            // 360
        FormControls?.CheckControlAddition("Load control array element");
        if (newMenuLike is not null)
        {
            LoadMenu(index);
            return;
        }
        if (template is not { } tmpl || !hosts.TryGetValue(templateIndex, out var parent))
            throw new VBRunTimeException(VBStandardError.CantLoadOrUnloadThisObject);      // 361 (defensive)

        if (tmpl.BaseClass is FileSystemListBoxComponentClass)
            throw new NotImplementedException("Load of a filesystem list box array element is not implemented (#164).");
        var templateControl = elements[templateIndex];
        FormToolbarArrayLayout? toolbarLayout = null;
        if (templateControl is VBToolbar toolbar)
        {
            toolbarLayout = FormToolbarArrayLayout.Of(toolbar);
            if (toolbarLayout?.CanLoad(toolbar) != true)
                throw new NotImplementedException("Load of a Toolbar array element is not implemented (#8371).");
        }
        if (templateControl is not (VBUserControl or VBLine))
        {
            var snapshot = new ComponentInstance(tmpl.BaseClass, Name);
            foreach (var (property, value) in tmpl.GetAllSetProperties())
                snapshot.SetUntypedProperty(property, value);
            snapshot.UnknownRawProperties.AddRange(tmpl.UnknownRawProperties);
            foreach (var property in tmpl.BaseClass.Properties)
                if (AvaloniaInterop.AvaloniaInteroperability.TryGetForInstantiation(templateControl, property, out var value))
                    snapshot.SetUntypedProperty(property, value);
            // These values come from the live template, including whether it can supply them (#6731).
            snapshot.SetProperty(FormDeserializer.UnreadableCompanionPropertiesProperty,
                AttachedProperties.GetUnreadableCompanionProperties(templateControl));
            snapshot.SetProperty(FormDeserializer.CarriedUnreadableCompanionPropertiesProperty, null);
            tmpl = snapshot;
        }

        UserControlPropertyBag? bag = null;
        if (templateControl is VBUserControl source && Program is not null)
        {
            // #6800: WriteProperties runs on the live template before the new element starts.
            writingTemplate.Add(index);
            try
            {
                bag = await source.WritePropertiesForLoad();
            }
            finally
            {
                writingTemplate.Remove(index);
            }
        }

        // The clone is the control alone: if the template is itself a container, its contents are NOT
        // cloned with it. Pinned as a test rather than asserted as correct — what VB6 does when you Load a
        // new element of a Frame array is an open oracle question (see the change's open list).
        // A project UserControl recreates the controls in its own .ctl during Attach (#6685).
        var componentClass = (ComponentBaseClass)tmpl.BaseClass;
        var control = componentClass is UserControlComponentClass userControlClass && templateControl is VBUserControl { Context: not null }
            ? userControlClass.InstantiateForRuntime(tmpl)
            : componentClass.InstantiateForRun(tmpl);
        // None of them is among a TextBox's modelled properties, which the snapshot copied (#7954). PasswordChar is reasoned from the other two.
        if (control is VBTextBox box && templateControl is VBTextBox firstBox)
        {
            box.MaxLength = firstBox.MaxLength;
            box.IsReadOnly = firstBox.IsReadOnly;
            box.VbPasswordChar = firstBox.VbPasswordChar;
            // Measured (#8901): as if made with them, so a border that code took away from the first leaves no margin here.
            box.VbAlignment = firstBox.VbAlignment;
            box.VbBorderStyle = firstBox.VbBorderStyle;
        }
        // Nor is a Shape's DrawMode, which its form file keeps as text (#8351).
        if (control is VBShape shape && templateControl is VBShape firstShape)
            shape.DrawMode = firstShape.DrawMode;
        // Its form file's RDCore members, as the template had them when it was placed (#4967).
        AvaloniaInterop.RDCoreMembers.ApplyFormFile(control, tmpl, VBProps.GetRDCoreAdditions(parent));
        if (control is VBCommonDialog dialog && elements[templateIndex] is VBCommonDialog sourceDialog)
        {
            dialog.host = sourceDialog.host;
            dialog.Files = sourceDialog.Files;
        }
        if (control is VBWinsock winsock && elements[templateIndex] is VBWinsock firstWinsock)
            firstWinsock.CopyTo(winsock);
        control.IsVisible = false;
        VBProps.SetName(control, Name);
        VBProps.SetIndex(control, index);
        VBProps.SetRunTimeId(control);
        // The template's as it is now, which code may have set (measured, #7947).
        AttachedProperties.SetCausesValidation(control, AttachedProperties.GetCausesValidation(templateControl));
        AvaloniaInterop.ExtenderMembers.CopyToElement(templateControl, control);
        elements[index] = control;
        owners.AddOrUpdate(control, this);
        hosts[index] = parent;
        FormControls?.Loaded(control);
        var placedBeforeEvents = false;
        if (control is VBUserControl userControl && templateControl is VBUserControl attachedTemplate
            && Program is { } program && bag is not null)
        {
            // #4337 measured Resize before ReadProperties with extender Width 0 when Initialize reads Extender.
            // #6800 measured ReadProperties before Resize when Initialize leaves Extender alone.
            Canvas.SetLeft(control, 0);
            Canvas.SetTop(control, 0);
            control.Width = control.Height = 0;
            control.Tag = templateControl.Tag;
            if (AttachedProperties.GetUnreadableCompanionProperties(templateControl)?.ContainsKey(VBProperties.TagProperty.Name) != true)
                AttachedProperties.ClearUnreadableCompanionProperty(control, VBProperties.TagProperty.Name);
            try
            {
                AvaloniaInterop.UserControlMembers.Configure(control);
                // #6701 measured the loaded UserControl taking the next TabIndex after the placed controls.
                if (FormControls is { } form && AvaloniaInterop.TabOrder.HasTabIndex(control))
                    AvaloniaInterop.TabOrder.Append(control, form);
                userControl.AttachLike(attachedTemplate, program, tmpl.BaseClass.ClassName);
                if (AvaloniaInterop.UserControlMembers.Windowless(control))
                {
                    // #7641 Form Q: Extender.ZOrder 0 in the windowless element's Resize stands after Load.
                    ControlStacking.PlaceUnder(control, windowless: true, parent);
                    placedBeforeEvents = true;
                }
                parent.Children.Add(control);
                await userControl.StartLoaded(attachedTemplate, bag);
            }
            catch
            {
                if (elements.TryGetValue(index, out var element) && ReferenceEquals(element, control))
                    RemoveElement(index, control);
                throw;
            }
        }
        else
        {
            Canvas.SetLeft(control, tmpl.GetPropertyOrDefault(VBProperties.LeftProperty));
            Canvas.SetTop(control, tmpl.GetPropertyOrDefault(VBProperties.TopProperty));
            control.Width = tmpl.GetPropertyOrDefault(VBProperties.WidthProperty);
            control.Height = tmpl.GetPropertyOrDefault(VBProperties.HeightProperty);
        }
        // A Line lays itself out from the template's endpoints, in the template's container's scale (#163).
        if (control is VBLine line && elements.TryGetValue(templateIndex, out var first)
            && first is VBLine { TwipsPerUnit: { } scale } templateLine)
            line.Resolve(scale, templateLine.SavedOrigin);
        // Under every control of its plane already there, where VB6 puts a loaded CommandButton (measured, #1497). A
        // project UserControl's plane is its .ctl's Windowless setting, as when the form placed its template (#7631).
        if (!placedBeforeEvents)
            ControlStacking.PlaceUnder(control, componentClass.IsWindowless || AvaloniaInterop.UserControlMembers.Windowless(control), parent);
        if (control.Parent is null)
            parent.Children.Add(control);
        if (control is VBToolbar loadedBar && toolbarLayout is not null)
        {
            // #7400: the ordinary form's new element starts hidden, with its template's size and saved buttons.
            loadedBar.Width = templateControl.Width;
            loadedBar.Height = templateControl.Height;
            loadedBar.SetLoadedEmptyHeight(aloneOnItsEdge: false);
            if (ControlEvents.DeclaringRoot(templateControl) is { } root)
                ControlEvents.RegisterDeclaringRoot(loadedBar, root);
            toolbarLayout.Add(loadedBar);
        }
        if (control is VBUserControl loaded)
        {
            loaded.WatchLoadedVisibility();
            loaded.ConnectContainerEvents();
        }
    }

    // A new element of a menu control array, copied from the first as it stands, and placed in its menu after the
    // element below it in index order, or before the first when it is the lowest. Where VB6 puts an element loaded
    // into a gap is unmeasured.
    private void LoadMenu(int index)
    {
        if (!elements.TryGetValue(templateIndex, out var first) || !menuHosts.TryGetValue(templateIndex, out var menu))
            throw new VBRunTimeException(VBStandardError.CantLoadOrUnloadThisObject);      // 361 (defensive)
        menu = first.Parent as ItemsControl ?? menu;
        var item = newMenuLike!(first);
        VBProps.SetName(item, Name);
        VBProps.SetIndex(item, index);
        VBProps.SetRunTimeId(item);
        var below = elements.Keys.Where(k => k < index).Select(k => elements[k]).LastOrDefault();
        var position = below is not null ? menu.Items.IndexOf(below) + 1 : menu.Items.IndexOf(elements[elements.Keys.First()]);
        if (menu is VBMenuBar bar)
        {
            AvaloniaInterop.MenuMembers.ChangeRows(bar, added: item, position: position);
            bar.PrepareItem(item);
        }
        menu.Items.Insert(position, item);
        elements[index] = item;
        owners.AddOrUpdate(item, this);
        menuHosts[index] = menu;
        FormControls?.Loaded(item);
    }

    /// <summary>VB6 <c>Unload Command1(i)</c> — remove a runtime-loaded element. Err 340 if the index doesn't
    /// exist, Err 362 if it is a design-time element (which can't be unloaded).</summary>
    public async Task Unload(int index)
    {
        if (!elements.TryGetValue(index, out var control))
            throw new VBRunTimeException(VBStandardError.ControlArrayElementIsMissing(index));       // 340
        if (designTimeIndices.Contains(index))
            throw new VBRunTimeException(VBStandardError.CantUnloadControlsCreatedAtDesignTime);      // 362
        // #7560: standalone Unload runs the element's events before removing it, with Hide only when shown.
        if (control is VBUserControl userControl && !await VBWindowContext.StopControl(userControl, standaloneUnload: true))
            return;
        AvaloniaInterop.FocusMoves.Changing(control, () =>
        {
            RemoveElement(index, control);
            return true;
        }, unload: true);
    }

    private void RemoveElement(int index, Control control)
    {
        var menu = menuHosts.TryGetValue(index, out var savedMenu) ? control.Parent as ItemsControl ?? savedMenu : null;
        if (menu is VBMenuBar rowBar)
            AvaloniaInterop.MenuMembers.ChangeRows(rowBar, control, visible: false);
        // A bar that isn't a VBMenuBar counts no rows: it goes when its last visible menu is unloaded (#1140).
        else if (menu is Menu plainBar && control.IsVisible
            && !plainBar.Items.OfType<Control>().Any(other => !ReferenceEquals(other, control) && other.IsVisible))
            AvaloniaInterop.MenuMembers.ChangeBar(plainBar, 0);
        if (control is VBToolbar bar)
        {
            FormToolbarArrayLayout.Of(bar)?.Remove(bar);
            bar.DetachImageLists();
            ControlEvents.UnregisterDeclaringRoot(bar);
        }
        if (hosts.TryGetValue(index, out var host))
            host.Children.Remove(control);
        // CallByName can have moved it into a Frame since (#7569). hosts keeps where Load puts the next one.
        (control.Parent as Canvas)?.Children.Remove(control);
        if (menu is not null)
        {
            menu.Items.Remove(control);
        }
        elements.Remove(index);
        hosts.Remove(index);
        menuHosts.Remove(index);
        owners.Remove(control);
        FormControls?.Unloaded(control);
        foreach (var tag in (control as IHoldsTags)?.Tags.ToArray() ?? [])
            tag.Leave();
    }

    // VB6: a control array's LBound/UBound are the lowest/highest indices present. An empty array (every element
    // Unloaded) is a degenerate case VB6 barely reaches; report 0/-1 rather than throwing.
    private int LBound()
    {
        foreach (var key in elements.Keys)
            return key;
        return 0;
    }

    private int UBound()
    {
        int last = -1;
        foreach (var key in elements.Keys)
            last = key;
        return last;
    }

    // ICSharpPropertyBag — the array's read-only metadata (`n = Command1.Count`). Names are matched
    // case-insensitively, as VB6 members are.
    public bool TryGetProperty(string name, out Vb6Value value)
    {
        switch (name.ToLowerInvariant())
        {
            case "count": value = new Vb6Value(Count); return true;
            case "lbound": value = new Vb6Value(LBound()); return true;
            case "ubound": value = new Vb6Value(UBound()); return true;
        }
        value = default;
        return false;
    }

    // The array's metadata is read-only (`Command1.Count = 3` is not valid VB6).
    public bool TrySetProperty(string name, Vb6Value value) => false;

    // ICSharpProxy is required to store the group as a Vb6Value. A control array exposes no void methods on the
    // group itself (indexing goes through the resolution sites, not Call), so this is intentionally a no-op.
    public void Call(string method, List<Vb6Value> args) { }
}
