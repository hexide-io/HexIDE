namespace HexIDE.Runtime.Interpreter;

// #1092 group 1: the collection and its owner selection.
internal sealed class ImageComboItems : ICSharpAsyncProxy, ICSharpPropertyBag, INamedParameterSource
{
    private readonly List<ImageComboItem> items = [];
    internal IEnumerable<InBoxTag> Tags => items.Select(i => i.OwnTag);
    internal ImageComboModel? Owner { get; }
    internal ImageComboItems(ImageComboModel? owner = null) => Owner = owner;
    internal int Count => items.Count;
    internal int Index(ImageComboItem item) => items.IndexOf(item) + 1;
    internal ImageComboItem Item(Vb6Value index) => items[Position(index)];
    internal static NotImplementedException Unmeasured() => new("This ImageCombo member or conversion is not implemented (#1092)");
    internal static VBRunTimeException Error(int number) => new(new VBStandardError(number, number switch
    {
        35600 => "Index out of bounds", 35601 => "Element not found", 35602 => "Key is not unique in collection",
        35603 => "Invalid key", 35613 => "ImageList must be initialized before it can be used",
        35605 => "This item's control has been deleted", 383 => "Property is read-only", 380 => "Invalid property value", _ => throw new ArgumentOutOfRangeException(nameof(number)),
    }));

    /// <summary>An indentation in steps of 10 pixels: 0 to 100, or 380 (measured, #8913).</summary>
    internal static int Indent(Vb6Value value) => InBoxValues.Within(value, 100, asInteger: true);

    private int Position(Vb6Value index) => InBoxValues.Position(index, items.Count, key => items.FindIndex(i => i.Key == key));

    internal void SetKey(ImageComboItem item, string key)
    {
        InBoxValues.CheckKey(key, items.Where(i => i != item).Select(i => i.Key));
        item.Key = key;
    }

    public void Call(string method, List<Vb6Value> args) => throw new InvalidOperationException("ComboItems calls must be awaited");
    public Task<Vb6Value?> CallAsync(string method, List<Vb6Value> args)
    {
        Vb6Value Arg(int i) => i < args.Count ? args[i] : Vb6Value.Missing;
        Vb6Value? result = null;
        switch (method.ToLowerInvariant())
        {
            case "count":
                if (args.Count != 0) throw Unmeasured();
                result = new Vb6Value((long)Count); break;
            case "item": result = new Vb6Value(Item(Arg(0))); break;
            case "remove":
                var removed = items[Position(Arg(0))];
                items.Remove(removed);
                removed.OwnTag.Leave();
                Owner?.Removed(removed);
                break;
            case "clear":
                if (items.Any(i => Owner?.IsSelected(i) == true)) throw Unmeasured();
                foreach (var held in Tags) held.Leave();
                items.Clear();
                break;
            case "add":
            {
                var at = InBoxValues.NewPosition(Arg(0), items.Count);
                var item = new ImageComboItem(this);
                SetKey(item, InBoxValues.ArgumentKey(Arg(1)));
                item.SetText(InBoxValues.ArgumentText(Arg(2)));
                if (!Arg(3).IsMissing) throw Error(35613);
                if (!Arg(4).IsMissing) throw Unmeasured();
                item.Indentation = Arg(5).IsMissing ? Owner?.Indentation ?? 0 : InBoxValues.ArgumentWithin(Arg(5), 100);
                items.Insert(at, item);
                result = new Vb6Value(item);
                break;
            }
            default: throw Unmeasured();
        }
        return Task.FromResult(result);
    }

    public bool TryGetProperty(string name, out Vb6Value value)
    {
        value = default;
        if (name.Equals("Count", StringComparison.OrdinalIgnoreCase))
        {
            value = new Vb6Value((long)Count);
            return true;
        }
        return false;
    }
    public bool TrySetProperty(string name, Vb6Value value) => name.Equals("Count", StringComparison.OrdinalIgnoreCase) ? throw Error(383) : false;
    public bool TryGetParameters(string member, out IReadOnlyList<string> names, out int required)
    {
        names = member.ToLowerInvariant() switch
        {
            "add" => ["Index", "Key", "Text", "Image", "SelImage", "Indentation"],
            "item" or "remove" => ["Index"], _ => [],
        };
        required = member.Equals("Add", StringComparison.OrdinalIgnoreCase) ? 0 : names.Count;
        return true;
    }
}

internal sealed class ImageComboItem(ImageComboItems items) : ICSharpAsyncProxy, ICSharpPropertyBag, ITagged
{
    internal string Key = "";
    private string text = "";
    internal InBoxTag OwnTag { get; } = new();
    InBoxTag ITagged.Tag => OwnTag;
    void ITagged.RequireTagChange() => Alive();
    object? ITagged.TagOwner => (object?)items.Owner ?? items;
    internal int Indentation { get; set; }
    internal string Text
    {
        get
        {
            Alive();
            return text;
        }
    }
    private void Alive()
    {
        if (items.Index(this) == 0) throw ImageComboItems.Error(35605);
    }
    internal void SetText(string value)
    {
        text = InBoxValues.Shown(value);
        items.Owner?.ItemTextChanged(this);
    }
    public bool TryGetProperty(string name, out Vb6Value value)
    {
        // A removed item's Tag can be read, and the rest raises (measured, #8913).
        value = OwnTag.Value;
        if (InBoxTag.IsTag(name))
            return true;
        Alive();
        value = name.ToLowerInvariant() switch
        {
            "text" => new Vb6Value(Text), "key" => new Vb6Value(Key),
            "selected" => new Vb6Value(items.Owner?.IsSelected(this) ?? throw ImageComboItems.Unmeasured()),
            "index" => new Vb6Value((long)items.Index(this)), "indentation" => new Vb6Value(Indentation),
            _ => throw ImageComboItems.Unmeasured(),
        };
        return true;
    }
    public bool TrySetProperty(string name, Vb6Value value)
    {
        Alive();
        switch (name.ToLowerInvariant())
        {
            case "text": SetText(InBoxValues.Text(value)); break;
            case "key": items.SetKey(this, InBoxValues.Text(value)); break;
            case "selected":
                // False selects it too, and leaves a selected one selected (measured, #8913).
                InBoxValues.Boolean(value);
                (items.Owner ?? throw ImageComboItems.Unmeasured()).Select(this);
                break;
            case "indentation": Indentation = ImageComboItems.Indent(value); break;
            case "index": throw ImageComboItems.Error(383);
            case "image": throw ImageComboItems.Error(35613);
            default: throw ImageComboItems.Unmeasured();
        }
        return true;
    }
    public void Call(string method, List<Vb6Value> args) => throw new InvalidOperationException("ComboItem calls must be awaited");
    public Task<Vb6Value?> CallAsync(string method, List<Vb6Value> args)
    {
        if (args.Count != 0) throw ImageComboItems.Unmeasured();
        TryGetProperty(method, out var value);
        return Task.FromResult<Vb6Value?>(value);
    }
}
