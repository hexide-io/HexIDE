using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.BuiltinTypes;
using Avalonia.Threading;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.BuiltinControls;

// The measured object model; file writing follows separately (#1085).
public sealed partial class VBListView : Decorator, ICSharpPropertyBag, INamedParameterSource, IHoldsTags
{
    IEnumerable<InBoxTag> IHoldsTags.Tags =>
        Items.Entries.SelectMany(item => item.Tags).Concat(Columns.Entries.Select(column => column.OwnTag));

    static VBListView()
    {
        AffectsRender<VBListView>(IsFocusedProperty, IsEnabledProperty, AttachedProperties.FontProperty);
        AttachedProperties.FontProperty.Changed.AddClassHandler<VBListView>((list, _) => list.UpdateLabelEditorFont());
    }

    public VBListView()
    {
        Items = new ListViewItems(this);
        Columns = new ListViewColumns(InvalidateVisual, value => ValidateImage("ColumnHeaderIcons", value)) { Control = this };
        Focusable = true;
        AttachedProperties.SetFont(this, VBFont.Default);
        UpdateClientInset();
    }

    private void UpdateClientInset() =>
        VBProps.SetClientInset(this, (Number("Appearance") == 1 ? 2 : 0) + (Number("BorderStyle") == 1 ? 1 : 0));

    // The list and everything it is in, any of which can take it off the screen: a hidden container, a minimized MDI
    // child's client area, or the form's window, hidden or minimized (#8101).
    private Control[] paintPath = [];

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        paintPath = this.GetSelfAndVisualAncestors().OfType<Control>().ToArray();
        foreach (var control in paintPath)
            control.PropertyChanged += OnPaintPathPropertyChanged;
        PaintIfOnScreen();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        foreach (var control in paintPath)
            control.PropertyChanged -= OnPaintPathPropertyChanged;
        paintPath = [];
        base.OnDetachedFromVisualTree(e);
    }

    private void OnPaintPathPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs change)
    {
        // WindowState is the window's own property, or the one the IDE's single view attaches to a form it hosts.
        if (change.Property == IsVisibleProperty || change.Property == VBVisibility.HiddenProperty
            || change.Property.Name == nameof(Window.WindowState))
            PaintIfOnScreen();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || labelEditor is not null)
            return;
        labelTimer?.Stop();
        DispatchMouse(async () =>
        {
            await RaiseKeyEvent("KeyDown", e);
            Navigate(e);
            await WaitForMouseEvents();
        });
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (!e.Handled && labelEditor is null)
            DispatchMouse(() => RaiseKeyEvent("KeyUp", e));
    }

    private void Navigate(KeyEventArgs e)
    {
        if (SelectedItem is not { } item || !Items.Entries.Contains(item))
            return;
        if (e.Key == Key.Space && e.KeyModifiers == KeyModifiers.None && Checkboxes)
        {
            item.Checked = !item.Checked;
            RaiseItemEvent("ItemCheck", item);
            RaiseItemEvent("ItemClick", item);
            e.Handled = true;
        }
        else if (e.Key is Key.Up or Key.Down or Key.Home
            && (e.KeyModifiers == KeyModifiers.None
                || MultiSelect && (e.Key is Key.Up or Key.Down) && (e.KeyModifiers is KeyModifiers.Control or KeyModifiers.Meta)))
        {
            var index = e.Key == Key.Home ? 0 : Items.Entries.IndexOf(item) + (e.Key == Key.Up ? -1 : 1);
            if (index < 0 || index >= Items.Entries.Count)
                return;
            var next = Items.Entries[index];
            if (ReferenceEquals(next, item))
                return;
            if (e.KeyModifiers == KeyModifiers.None)
            {
                foreach (var other in Items.Entries)
                    other.IsSelected = false;
                Select(next);
                RaiseItemEvent("ItemClick", next);
            }
            else
                SelectedItem = next;
            e.Handled = true;
        }
    }

    private void RaiseItemEvent(string name, ICSharpProxy item)
    {
        foreach (var handler in ControlEvents.Handlers(this, this.FindLogicalAncestorOfType<IModuleExecutionRoot>(), name))
            handler.Root.ExecuteEvent(handler.Name, () => handler.Own && VBProps.GetIndex(this) is { } index
                ? [new Vb6Value(index), new Vb6Value(item)] : [new Vb6Value(item)]);
    }

    internal ListViewItems Items { get; }
    internal ListViewColumns Columns { get; }
    private readonly Dictionary<string, Vb6Value> properties = new(StringComparer.OrdinalIgnoreCase)
    {
        ["View"] = new(0L), ["Arrange"] = new(0L), ["LabelEdit"] = new(0L),
        ["SortOrder"] = new(0L), ["TextBackground"] = new(0L), ["PictureAlignment"] = new(0L),
        ["SortKey"] = new(0), ["LabelWrap"] = new(true), ["HideSelection"] = new(true),
        ["TabStop"] = new(true), ["HideColumnHeaders"] = new(false), ["FullRowSelect"] = new(false), ["GridLines"] = new(false),
        ["Sorted"] = new(false), ["AllowColumnReorder"] = new(false), ["FlatScrollBar"] = new(false),
        ["HotTracking"] = new(false), ["HoverSelection"] = new(false),
        ["BorderStyle"] = new(1L), ["Appearance"] = new(1L),
        ["BackColor"] = new((long)unchecked((int)0x80000005)), ["ForeColor"] = new((long)unchecked((int)0x80000008)),
        ["OLEDragMode"] = new(0L), ["OLEDropMode"] = new(0L), ["MousePointer"] = new(0L),
        ["Picture"] = Vb6Value.Nothing, ["DropHighlight"] = Vb6Value.Nothing,
        ["Font"] = Vb6Value.Nothing,
        ["Icons"] = Vb6Value.Nothing, ["SmallIcons"] = Vb6Value.Nothing, ["ColumnHeaderIcons"] = Vb6Value.Nothing,
    };
    private bool Sorted => (bool)properties["Sorted"].Value!;
    // What an item and a sub-item without a colour of their own are written in.
    internal long ForeColor => (long)properties["ForeColor"].Value!;
    // An item read can sort before the paint that settles an add (#8101).
    private bool pendingSort;
    private bool addedSincePaint;
    private NotImplementedException? sortFailure;
    internal void CheckSort()
    {
        if (sortFailure is { } missing)
            throw missing;
    }
    internal void ItemAdded(ListViewItem item)
    {
        if (!addedSincePaint)
        {
            if (Sorted)
            {
                var key = (int)properties["SortKey"].Value!;
                foreach (var other in Items.Entries)
                    Compare(item.SortText(key), other.SortText(key));
            }
            Dispatcher.UIThread.Post(PaintIfOnScreen);
        }
        pendingSort |= Sorted;
        addedSincePaint = true;
    }

    internal void SortPendingItems()
    {
        if (pendingSort)
            Sort();
    }

    private bool IsOnScreen => paintPath.Length > 0
        && paintPath.All(control => control.IsVisible && !control.GetValue(VBVisibility.HiddenProperty)
            && control is not Window { WindowState: WindowState.Minimized })
        && RuntimePaint.Form(this)?.Extent.State != WindowState.Minimized;

    private void SettlePaint()
    {
        SortPendingItems();
        addedSincePaint = false;
    }

    private void PaintIfOnScreen()
    {
        if (!addedSincePaint || !IsOnScreen)
            return;
        try
        {
            SettlePaint();
        }
        catch (NotImplementedException missing)
        {
            // A deferred comparison can refuse too; report it on the next model access, not on the UI dispatcher.
            sortFailure = missing;
            pendingSort = false;
            addedSincePaint = false;
        }
    }

    // Stable. A loop that adds an item and then reads one by key sorts on every pass (#8101), so only the items after the
    // ones already in order are sorted, and then merged into them.
    private void Sort()
    {
        var key = (int)properties["SortKey"].Value!;
        var direction = (long)properties["SortOrder"].Value! == 0 ? 1 : -1;
        var order = Comparer<string>.Create((a, b) => direction * Compare(a, b));
        var entries = Items.Entries.Select(item => (Item: item, Text: item.SortText(key))).ToArray();
        var settled = Math.Min(1, entries.Length);
        while (settled < entries.Length && order.Compare(entries[settled - 1].Text, entries[settled].Text) <= 0)
            settled++;
        (ListViewItem Item, string Text)[] added;
        try
        {
            added = entries.Skip(settled).OrderBy(entry => entry.Text, order).ToArray();
        }
        catch (InvalidOperationException ex) when (ex.InnerException is NotImplementedException missing)
        {
            throw missing;
        }
        var sorted = new List<ListViewItem>(entries.Length);
        var next = 0;
        foreach (var (item, text) in added)
        {
            while (next < settled && order.Compare(entries[next].Text, text) <= 0)
                sorted.Add(entries[next++].Item);
            sorted.Add(item);
        }
        while (next < settled)
            sorted.Add(entries[next++].Item);
        Items.Entries.Clear();
        Items.Entries.AddRange(sorted);
        pendingSort = false;
        InvalidateVisual();
    }

    private static readonly CompareInfo WordOrder = CultureInfo.GetCultureInfo("en-US").CompareInfo;

    private static int Compare(string a, string b)
    {
        static string Word(string s) => s.Replace("-", "", StringComparison.Ordinal).Replace("'", "", StringComparison.Ordinal);
        var word = WordOrder.Compare(Word(a), Word(b), CompareOptions.IgnoreCase);
        if (word != 0)
            return word;
        if (a.Equals(b, StringComparison.OrdinalIgnoreCase))
            return 0;
        var aPunctuation = a.Length - Word(a).Length;
        var bPunctuation = b.Length - Word(b).Length;
        if (aPunctuation == 0 || bPunctuation == 0)
            return aPunctuation.CompareTo(bPunctuation);
        throw new NotImplementedException("ListView sorting ties between two punctuated words are unmeasured (#1085)");
    }

    internal Vb6Value CallMember(string name, IReadOnlyList<Vb6Value> args)
    {
        VBProps.RefuseIfRemoved(this);
        CheckSort();
        switch (name.ToLowerInvariant())
        {
            case "columnheaders": return Columns.Item(args);
            case "listitems": return Items.Item(args);
            case "getfirstvisible" when args.Count == 0:
                return Items.Entries.FirstOrDefault() is { } first ? new Vb6Value(first) : Vb6Value.Nothing;
            case "refresh" when args.Count == 0:
                SettlePaint();
                InvalidateVisual();
                return Vb6Value.Nothing;
            // Without the program's own default members, which only FindItem as a value reads. Nothing to wait for, then.
            case "finditem": return Find(args, null).GetAwaiter().GetResult();
            case "hittest" when args.Count == 2:
                if (InBoxValues.Long(args[0]) < 0 || InBoxValues.Long(args[1]) < 0
                    || InBoxValues.Long(args[0]) == 100000 && InBoxValues.Long(args[1]) == 100000)
                    return Vb6Value.Nothing;
                throw new NotImplementedException("ListView.HitTest item geometry awaits drawing (#1085)");
            default: throw new NotImplementedException($"ListView.{name} is not implemented (#1085)");
        }
    }

    internal ValueTask<Vb6Value> FindItem(IReadOnlyList<Vb6Value> args, BasicInterpreter interpreter)
    {
        VBProps.RefuseIfRemoved(this);
        CheckSort();
        return Find(args, interpreter);
    }

    private async ValueTask<Vb6Value> Find(IReadOnlyList<Vb6Value> args, BasicInterpreter? interpreter)
    {
        if (args.Count is < 1 or > 4)
            throw new NotImplementedException("FindItem argument count is unmeasured (#1085)");
        Vb6Value Arg(int n) => args.Count > n ? args[n] : Vb6Value.Missing;
        var text = InBoxValues.Text(args[0]);
        var where = Arg(1).IsMissing ? 0 : InBoxValues.ArgumentWithin(args[1], 2);
        var start = Arg(2).IsMissing ? 1 : InBoxValues.ArgumentWithin(args[2], Items.Entries.Count);
        if (start == 0)
            throw ListViewItems.Error(380);
        var partial = !Arg(3).IsMissing && InBoxValues.ArgumentWithin(args[3], 1) == 1;
        if (where == 2 && partial)
            throw new NotImplementedException("ListView.FindItem partial Tag searches are unmeasured (#1085)");
        bool Matches(string candidate) => partial
            ? candidate.StartsWith(text, StringComparison.OrdinalIgnoreCase)
            : candidate.Equals(text, StringComparison.OrdinalIgnoreCase);
        foreach (var item in Items.Entries.Skip(start - 1).ToArray())
            if (where switch
                {
                    0 => Matches(item.Caption),
                    1 => !partial && item.SubItems.Entries.Any(s => Matches(s.Text)),
                    _ => await item.TagText(interpreter) is { } tag && Matches(tag),
                })
                return new Vb6Value(item);
        return Vb6Value.Nothing;
    }

    public bool TryGetParameters(string member, out IReadOnlyList<string> names, out int required)
    {
        names = member.ToLowerInvariant() switch
        {
            "finditem" => ["String", "Where", "Index", "fPartial"],
            "hittest" => ["X", "Y"],
            _ => [],
        };
        required = names.Count == 4 ? 1 : names.Count;
        return true;
    }

    internal bool Checkboxes { get; private set; }
    internal bool MultiSelect { get; private set; }
    private ListViewItem? selectedItem;
    internal ListViewItem? SelectedItem
    {
        get => selectedItem;
        set { selectedItem = value; InvalidateVisual(); }
    }

    internal void Select(ListViewItem item)
    {
        if (!MultiSelect)
            foreach (var other in Items.Entries)
                other.IsSelected = false;
        item.IsSelected = true;
        SelectedItem = item;
    }

    public bool TryGetProperty(string name, out Vb6Value value)
    {
        CheckSort();
        if (name.Equals("Font", StringComparison.OrdinalIgnoreCase))
        {
            value = new Vb6Value(ControlFont.Get(this));
            return true;
        }
        if (properties.TryGetValue(name, out value))
            return true;
        if (name.Equals("Enabled", StringComparison.OrdinalIgnoreCase))
        {
            value = new Vb6Value(IsEnabled);
            return true;
        }
        if (name.Equals("ColumnHeaders", StringComparison.OrdinalIgnoreCase))
        {
            value = new Vb6Value(Columns);
            return true;
        }
        if (name.Equals("GetFirstVisible", StringComparison.OrdinalIgnoreCase))
        {
            value = CallMember(name, []);
            return true;
        }
        value = name.ToLowerInvariant() switch
        {
            "listitems" => new Vb6Value(Items),
            "checkboxes" => new Vb6Value(Checkboxes),
            "multiselect" => new Vb6Value(MultiSelect),
            "selecteditem" => SelectedItem is { } item ? new Vb6Value(item) : Vb6Value.Nothing,
            _ => default,
        };
        if (name.Equals("ListItems", StringComparison.OrdinalIgnoreCase)
            || name.Equals("Checkboxes", StringComparison.OrdinalIgnoreCase)
            || name.Equals("MultiSelect", StringComparison.OrdinalIgnoreCase)
            || name.Equals("SelectedItem", StringComparison.OrdinalIgnoreCase))
            return true;
        RefusePending(name);
        return false;
    }

    public bool TrySetProperty(string name, Vb6Value value)
    {
        CheckSort();
        InvalidateVisual();
        if (IsImageListMember(name))
        {
            BindImages(name, value);
            return true;
        }
        if (properties.TryGetValue(name, out var previous))
        {
            if (previous.Type == Vb6Value.ValueType.Boolean)
            {
                var boolean = InBoxValues.Boolean(value);
                properties[name] = new Vb6Value(boolean);
                if (name.Equals("TabStop", StringComparison.OrdinalIgnoreCase))
                    Avalonia.Input.KeyboardNavigation.SetIsTabStop(this, boolean);
                if (name.Equals("Sorted", StringComparison.OrdinalIgnoreCase))
                {
                    if (boolean)
                        Sort();
                    else
                        pendingSort = false;
                }
                return true;
            }
            var property = name.ToLowerInvariant();
            var maximum = property switch
            {
                "view" => 3, "arrange" => 2, "labeledit" or "sortorder" or "textbackground" => 1,
                "picturealignment" => 5, "sortkey" => Math.Max(0, Columns.Entries.Count - 1),
                _ => -1,
            };
            if (maximum >= 0)
            {
                var sortKey = property == "sortkey";
                var number = InBoxValues.Within(value, maximum, asInteger: sortKey);
                properties[name] = sortKey ? new Vb6Value(number) : new Vb6Value((long)number);
                if (number != (sortKey ? (int)previous.Value! : (long)previous.Value!))
                {
                    if (property == "view")
                        SettlePaint();
                    else if (Sorted && property is "sortkey" or "sortorder")
                    {
                        if (addedSincePaint)
                            pendingSort = true;
                        else
                            Sort();
                    }
                }
                return true;
            }
            if (property is "backcolor" or "forecolor")
            {
                properties[name] = new Vb6Value(AvaloniaInterop.AvaloniaInteroperability.OleColor(value));
                return true;
            }
            throw new NotImplementedException($"ListView.{name} assignment is unmeasured in group 1 (#1085)");
        }
        switch (name.ToLowerInvariant())
        {
            case "enabled":
                var enabled = InBoxValues.Boolean(value);
                if (enabled != IsEnabled)
                {
                    IsEnabled = enabled;
                    if (IsOnScreen)
                        SettlePaint();
                }
                return true;
            case "checkboxes": Checkboxes = InBoxValues.Boolean(value); return true;
            case "multiselect": MultiSelect = InBoxValues.Boolean(value); return true;
            case "selecteditem":
                if (value.Value is null)
                    SelectedItem = null;
                else if (value.Value is ListViewItem item && Items.Entries.Contains(item))
                    Select(item);
                else
                    throw new NotImplementedException("Assigning a foreign SelectedItem is unmeasured (#1085)");
                return true;
            case "listitems": throw new VBRunTimeException(VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
        }
        RefusePending(name);
        return false;
    }

    private static void RefusePending(string name)
    {
        if (Components.InBox.ListViewComponentClass.Instance.Member(name) is not null)
            throw new NotImplementedException($"ListView.{name} is not implemented (#1085)");
    }
}
