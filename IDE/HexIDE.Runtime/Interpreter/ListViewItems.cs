using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HexIDE.Runtime.BuiltinControls;

namespace HexIDE.Runtime.Interpreter;

// Measured on vb6.exe SP6, native and p-code (docs/vb6-fidelity-oracle/in-box-controls-the-listview.md).
internal sealed class ListViewItems(VBListView owner) : ICSharpAsyncProxy, INamedParameterSource, ICSharpPropertyBag, IListViewCollection, IIndexedControlCollection
{
    internal List<ListViewItem> Entries { get; } = [];
    internal VBListView Owner => owner;
    private int changes;

    IEnumerable<Vb6Value> IIndexedControlCollection.EnumerateByIndex()
    {
        owner.CheckSort();
        return ControlCollectionEnumeration.ByIndex(Entries, () => changes);
    }

    internal static VBRunTimeException Error(int number) => new ListViewError(number, number switch
    {
        35610 => "Invalid object",
        35604 => "The first column in a ListView control must be left aligned",
        382 => "Property cannot be set at runtime",
        35605 => "This item's control has been deleted",
        380 => "Invalid property value",
        // Only the numbers of the others have been measured; do not pin their descriptions.
        _ => CollectionErrorText(number) ?? "",
    });

    /// <summary>The texts that a ListView and a TreeView give for their collections' errors (measured, SP6, native and p-code, #1085).</summary>
    internal static string? CollectionErrorText(int number) => number switch
    {
        35600 => "Index out of bounds",
        35601 => "Element not found",
        35602 => "Key is not unique in collection",
        35603 => "Invalid key",
        35613 => "ImageList must be initialized before it can be used",
        _ => null,
    };

    internal sealed class ListViewError(int number, string description) : VBRunTimeException(new VBStandardError(number, description))
    {
        internal bool HasDescription => Error.Description.Length > 0;
    }

    private int Position(Vb6Value index) => InBoxValues.Position(index, Entries.Count, key => Entries.FindIndex(e => e.Key == key));

    internal void CheckKey(string key, ListViewItem? except = null) => InBoxValues.CheckKey(key, Entries.Where(e => e != except).Select(e => e.Key));

    public Vb6Value Item(IReadOnlyList<Vb6Value> args)
    {
        owner.CheckSort();
        if (args.Count != 1)
            throw new NotImplementedException("ListItems argument count is unmeasured (#1085)");
        owner.SortPendingItems();
        return new Vb6Value(Entries[Position(args[0])]);
    }

    void ICSharpProxy.Call(string method, List<Vb6Value> args) => throw new InvalidOperationException("Await ListItems calls");

    public Task<Vb6Value?> CallAsync(string method, List<Vb6Value> args)
    {
        owner.CheckSort();
        var arity = method.ToLowerInvariant() switch { "add" => 5, "item" or "remove" => 1, _ => 0 };
        if (args.Count > arity || (arity == 1 && args.Count != 1))
            throw new NotImplementedException("ListItems argument count is unmeasured (#1085)");
        Vb6Value? result = null;
        switch (method.ToLowerInvariant())
        {
            case "count": result = new Vb6Value((long)Entries.Count); break;
            case "item": result = Item(args); break;
            case "add":
            {
                var key = InBoxValues.ArgumentKey(Argument(args, 1));
                CheckKey(key);
                var at = InBoxValues.NewPosition(Argument(args, 0), Entries.Count);
                var icon = Argument(args, 3);
                var smallIcon = Argument(args, 4);
                if (!icon.IsMissing) owner.ValidateImage("Icons", icon);
                if (!smallIcon.IsMissing) owner.ValidateImage("SmallIcons", smallIcon);
                var item = new ListViewItem(owner, this, key, InBoxValues.Shown(InBoxValues.ArgumentText(Argument(args, 2))), !owner.Checkboxes);
                if (!icon.IsMissing) item.Icon = icon;
                if (!smallIcon.IsMissing) item.SmallIcon = smallIcon;
                var first = Entries.Count == 0;
                Entries.Insert(at, item);
                try { owner.ItemAdded(item); }
                catch { Entries.Remove(item); throw; }
                changes++;
                if (first)
                    owner.Select(item);
                result = new Vb6Value(item);
                break;
            }
            case "remove":
            {
                var at = Position(args[0]);
                var wasSelectedItem = Entries[at] == owner.SelectedItem;
                Entries[at].LeaveWithTags();
                Entries.RemoveAt(at);
                changes++;
                if (wasSelectedItem)
                    owner.SelectedItem = Entries.Count == 0 ? null : Entries[System.Math.Min(at, Entries.Count - 1)];
                break;
            }
            case "clear":
                foreach (var entry in Entries)
                    entry.LeaveWithTags();
                Entries.Clear();
                owner.SelectedItem = null;
                break;
            default: throw new NotImplementedException($"ListItems.{method} is not implemented (#1085)");
        }
        owner.InvalidateVisual();
        return Task.FromResult(result);
    }

    internal static Vb6Value Argument(List<Vb6Value> args, int at) => at < args.Count ? args[at] : Vb6Value.Missing;

    public bool TryGetParameters(string member, out IReadOnlyList<string> names, out int required)
    {
        required = 0;
        names = member.ToLowerInvariant() switch
        {
            "add" => ["Index", "Key", "Text", "Icon", "SmallIcon"],
            "item" or "remove" => ["Index"],
            _ => [],
        };
        if (names.Count == 1)
            required = 1;
        return true;
    }

    public bool TryGetProperty(string name, out Vb6Value value)
    {
        value = new Vb6Value((long)Entries.Count);
        return name.Equals("Count", StringComparison.OrdinalIgnoreCase);
    }

    public bool TrySetProperty(string name, Vb6Value value)
    {
        if (name.Equals("Count", StringComparison.OrdinalIgnoreCase))
            throw new VBRunTimeException(VBStandardError.PropertySetCantBeUsedWithAReadOnlyProperty);
        throw new NotImplementedException($"ListItems.{name} assignment is not implemented (#1085)");
    }
}

internal sealed class ListViewItem(VBListView owner, ListViewItems items, string key, string text, bool isChecked)
    : ICSharpAsyncProxy, ICSharpPropertyBag, ITagged
{
    private readonly InBoxTag tag = new();
    InBoxTag ITagged.Tag => tag;
    object? ITagged.TagOwner => owner;
    internal IEnumerable<InBoxTag> Tags => (subItems?.Entries.Select(s => s.OwnTag) ?? []).Prepend(tag);
    internal void LeaveWithTags()
    {
        foreach (var held in Tags)
            held.Leave();
    }

    /// <summary>For a control array's new element. Its colour, Bold, Tag, tip and Ghosted aren't kept, and its sub-items' looks are (measured).</summary>
    internal ListViewItem CopyFor(VBListView element, ListViewItems copies)
    {
        var copy = new ListViewItem(element, copies, Key, caption, check) { HasCheckbox = HasCheckbox };
        foreach (var sub in subItems?.Entries ?? [])
            copy.SubItems.Entries.Add(sub.CopyFor(copy.SubItems));
        return copy;
    }

    internal string Key { get; private set; } = key;
    private bool selected;
    internal bool IsSelected
    {
        get => selected;
        set { selected = value; owner.InvalidateVisual(); }
    }
    private string caption = text;
    private string toolTipText = "";
    private bool check = isChecked;
    internal bool HasCheckbox { get; private set; } = !isChecked;
    private ListViewSubItems? subItems;
    internal ListViewSubItems SubItems => subItems ??= new(() =>
    {
        if (!items.Entries.Contains(this))
            throw new NotImplementedException("ListSubItems after removing its owner is unmeasured (#1085)");
    }, owner.InvalidateVisual, value => owner.ValidateImage("SmallIcons", value), () => owner.ForeColor) { Control = owner };
    internal Vb6Value Icon = Vb6Value.Variant;
    internal Vb6Value SmallIcon = Vb6Value.Variant;
    private bool ghosted;
    private bool bold;
    // Without one of its own, an item is written in its list's colour, also when that changes.
    private long? foreColor;
    // For drawing and input, which must not raise a refusal kept for the program's next read (#8101).
    internal bool Ghosted => ghosted;
    internal bool Bold => bold;
    internal bool Checked
    {
        get => check;
        set { check = value; HasCheckbox = true; owner.InvalidateVisual(); }
    }
    internal long ForeColor => foreColor ?? owner.ForeColor;
    internal string Caption => caption;
    internal string SortText(int key) => key == 0 ? caption : SubItems.Entries.ElementAtOrDefault(key - 1)?.Text ?? "";
    /// <summary>
    /// The text that FindItem compares, <c>-1</c> for True. Null where the Tag has none: Null, Nothing, an Error, an array, or an object
    /// without a value. VB6 never comes back from a search that meets one (measured, #8913). HexIDE passes the item over.
    /// </summary>
    internal async ValueTask<string?> TagText(BasicInterpreter? interpreter)
    {
        var value = interpreter is null ? tag.Value : await interpreter.ResolveDefaultMember(tag.Value);
        try
        {
            return InBoxValues.HasNoValue(value.Value) || value.Value is VbObject ? null : InBoxValues.ArgumentText(ObjectAsValue.Scalar(value, null));
        }
        catch (VBRunTimeException)
        {
            return null;
        }
    }

    private int SubIndex(IReadOnlyList<Vb6Value> args)
    {
        Alive();
        if (args.Count != 1)
            throw new NotImplementedException("SubItems argument count is unmeasured (#1085)");
        var index = InBoxValues.Within(args[0], Math.Max(0, owner.Columns.Entries.Count - 1), asInteger: true);
        return index > 0 ? index - 1 : throw ListViewItems.Error(380);
    }

    internal void SetSubItem(IReadOnlyList<Vb6Value> args, Vb6Value value)
    {
        var at = SubIndex(args);
        var text = InBoxValues.Shown(InBoxValues.Text(value));
        while (SubItems.Entries.Count <= at)
            SubItems.Entries.Add(new ListViewSubItem(SubItems));
        SubItems.Entries[at].Text = text;
        owner.InvalidateVisual();
    }

    private void Alive()
    {
        owner.CheckSort();
        if (!items.Entries.Contains(this))
            throw ListViewItems.Error(35605);
    }

    internal Vb6Value DefaultText
    {
        get { Alive(); return new Vb6Value(caption); }
    }

    public bool TryGetProperty(string name, out Vb6Value value)
    {
        value = tag.Value;
        if (InBoxTag.IsTag(name))
            return true;
        Alive();
        value = name.ToLowerInvariant() switch
        {
            "listsubitems" => new Vb6Value(SubItems),
            "ghosted" => new Vb6Value(ghosted),
            "bold" => new Vb6Value(bold),
            "forecolor" => new Vb6Value(ForeColor),
            "tooltiptext" => new Vb6Value(toolTipText),
            "text" => new Vb6Value(caption),
            "key" => new Vb6Value(Key),
            "index" => new Vb6Value((long)items.Entries.IndexOf(this) + 1),
            "selected" => new Vb6Value(IsSelected),
            "checked" => new Vb6Value(check),
            "icon" => Icon, "smallicon" => SmallIcon,
            _ => throw new NotImplementedException($"ListItem.{name} is not implemented (#1085)"),
        };
        return true;
    }

    public bool TrySetProperty(string name, Vb6Value value)
    {
        Alive();
        switch (name.ToLowerInvariant())
        {
            case "text": caption = InBoxValues.Shown(InBoxValues.Text(value)); break;
            case "key":
                var next = InBoxValues.Text(value);
                items.CheckKey(next, this);
                Key = next;
                break;
            case "selected":
                if (InBoxValues.Boolean(value))
                    owner.Select(this);
                else
                    IsSelected = false;
                break;
            case "checked": Checked = InBoxValues.Boolean(value); break;
            case "ghosted": ghosted = InBoxValues.Boolean(value); break;
            case "bold": bold = InBoxValues.Boolean(value); break;
            case "forecolor": foreColor = AvaloniaInterop.AvaloniaInteroperability.OleColor(value); break;
            case "tooltiptext": toolTipText = InBoxValues.Text(value); break;
            case "icon": Icon = owner.ValidateImage("Icons", value); break;
            case "smallicon": SmallIcon = owner.ValidateImage("SmallIcons", value); break;
            case "index" or "width": throw new VBRunTimeException(VBStandardError.PropertySetCantBeUsedWithAReadOnlyProperty);
            case "left": break;
            default: throw new NotImplementedException($"ListItem.{name} is not implemented (#1085)");
        }
        owner.InvalidateVisual();
        return true;
    }

    void ICSharpProxy.Call(string method, List<Vb6Value> args) => throw new InvalidOperationException("Await ListItem calls");

    public Task<Vb6Value?> CallAsync(string method, List<Vb6Value> args)
    {
        if (args.Count == 0 && InBoxTag.IsTag(method))
            return Task.FromResult<Vb6Value?>(tag.Value);
        Alive();
        if (method.Equals("SubItems", StringComparison.OrdinalIgnoreCase))
            return Task.FromResult<Vb6Value?>(new Vb6Value(SubItems.Entries.ElementAtOrDefault(SubIndex(args))?.Text ?? ""));
        if (method.Equals("ListSubItems", StringComparison.OrdinalIgnoreCase) && args.Count > 0)
            return Task.FromResult<Vb6Value?>(SubItems.Item(args));
        if (method.Equals("EnsureVisible", StringComparison.OrdinalIgnoreCase))
            return Task.FromResult<Vb6Value?>(new Vb6Value(true));
        if (args.Count != 0)
            throw new NotImplementedException($"ListItem.{method} arguments are not implemented (#1085)");
        TryGetProperty(method, out var value);
        return Task.FromResult<Vb6Value?>(value);
    }
}
