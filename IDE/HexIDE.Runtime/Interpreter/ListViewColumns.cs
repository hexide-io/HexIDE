using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HexIDE.Runtime.BuiltinControls;

namespace HexIDE.Runtime.Interpreter;

internal interface IListViewCollection
{
    Vb6Value Item(IReadOnlyList<Vb6Value> args);
}

internal abstract class ListViewTextObject : ICSharpAsyncProxy, ICSharpPropertyBag, ITagged
{
    internal string Key { get; set; } = "";
    internal string Text { get; set; } = "";
    internal InBoxTag OwnTag { get; } = new();
    InBoxTag ITagged.Tag => OwnTag;
    public virtual void RequireTagChange() { }
    object? ITagged.TagOwner => Control;
    protected abstract object? Control { get; }
    /// <summary>Raises what VB6 does for one that was removed.</summary>
    protected abstract void Alive();
    internal Vb6Value DefaultText
    {
        get { TryGetProperty("Text", out var value); return value; }
    }
    public abstract bool TryGetProperty(string name, out Vb6Value value);
    public abstract bool TrySetProperty(string name, Vb6Value value);
    protected abstract void CheckKey(string key);

    protected bool SetTextProperty(string name, Vb6Value value)
    {
        switch (name.ToLowerInvariant())
        {
            case "text": Text = InBoxValues.Shown(InBoxValues.Text(value)); return true;
            case "key":
                var key = InBoxValues.Text(value);
                CheckKey(key);
                Key = key;
                return true;
            default: return false;
        }
    }

    void ICSharpProxy.Call(string method, List<Vb6Value> args) => throw new InvalidOperationException("Await ListView calls");
    public virtual Task<Vb6Value?> CallAsync(string method, List<Vb6Value> args)
    {
        if (args.Count != 0)
            throw new NotImplementedException($"ListView {method} arguments are unmeasured (#1085)");
        TryGetProperty(method, out var value);
        return Task.FromResult<Vb6Value?>(value);
    }
}

internal abstract class ListViewTextCollection<T> : ICSharpAsyncProxy, ICSharpPropertyBag, INamedParameterSource, IListViewCollection, IIndexedControlCollection
    where T : ListViewTextObject
{
    internal List<T> Entries { get; } = [];
    /// <summary>The ListView, whose own items a Tag may not hold.</summary>
    internal object? Control { get; init; }
    private int changes;
    protected abstract IReadOnlyList<string> AddParameters { get; }
    protected abstract T Create(List<Vb6Value> args, int at);
    internal virtual void Alive() { }
    internal virtual void Changed() { }
    protected virtual void Added(T item, int at) { }
    protected virtual void Removing(T item) { }

    // Add's text. A column takes what has none, such as Null, for an empty one.
    protected virtual string AddedText(Vb6Value value) => InBoxValues.ArgumentText(value);

    private int Position(Vb6Value value)
    {
        Alive();
        return InBoxValues.Position(value, Entries.Count, key => Entries.FindIndex(e => e.Key == key));
    }
    internal void CheckKey(string key, T? except = null) => InBoxValues.CheckKey(key,
        Entries.Where(e => e != except).Select(e => e.Key));

    public Vb6Value Item(IReadOnlyList<Vb6Value> args) => args.Count == 1
        ? new Vb6Value(Entries[Position(args[0])])
        : throw new NotImplementedException("ListView collection argument count is unmeasured (#1085)");
    IEnumerable<Vb6Value> IIndexedControlCollection.EnumerateByIndex()
    {
        Alive();
        return ControlCollectionEnumeration.ByIndex(Entries, () => changes);
    }
    void ICSharpProxy.Call(string method, List<Vb6Value> args) => throw new InvalidOperationException("Await ListView calls");
    public Task<Vb6Value?> CallAsync(string method, List<Vb6Value> args)
    {
        Alive();
        var arity = method.ToLowerInvariant() switch { "add" => AddParameters.Count, "item" or "remove" => 1, _ => 0 };
        if (args.Count > arity || arity == 1 && args.Count != 1)
            throw new NotImplementedException("ListView collection argument count is unmeasured (#1085)");
        Vb6Value? result = null;
        switch (method.ToLowerInvariant())
        {
            case "count": result = new Vb6Value((long)Entries.Count); break;
            case "item": result = Item(args); break;
            case "add":
                var key = InBoxValues.ArgumentKey(ListViewItems.Argument(args, 1));
                CheckKey(key);
                var at = InBoxValues.NewPosition(ListViewItems.Argument(args, 0), Entries.Count);
                var item = Create(args, at);
                item.Key = key;
                item.Text = InBoxValues.Shown(AddedText(ListViewItems.Argument(args, 2)));
                Entries.Insert(at, item);
                changes++;
                Added(item, at);
                result = new Vb6Value(item);
                break;
            case "remove":
                var removed = Entries[Position(args[0])];
                Removing(removed);
                Entries.Remove(removed);
                removed.OwnTag.Leave();
                changes++;
                break;
            case "clear":
                foreach (var entry in Entries.ToArray())
                {
                    Removing(entry);
                    entry.OwnTag.Leave();
                }
                Entries.Clear();
                break;
            default: throw new NotImplementedException($"ListView collection {method} is not implemented (#1085)");
        }
        Changed();
        return Task.FromResult(result);
    }

    public bool TryGetProperty(string name, out Vb6Value value)
    {
        Alive();
        value = new Vb6Value((long)Entries.Count);
        return name.Equals("Count", StringComparison.OrdinalIgnoreCase);
    }
    public bool TrySetProperty(string name, Vb6Value value) => throw (name.Equals("Count", StringComparison.OrdinalIgnoreCase)
        ? new VBRunTimeException(VBStandardError.PropertySetCantBeUsedWithAReadOnlyProperty)
        : new NotImplementedException($"ListView collection {name} assignment is not implemented (#1085)"));
    public bool TryGetParameters(string member, out IReadOnlyList<string> names, out int required)
    {
        names = member.ToLowerInvariant() switch { "add" => AddParameters, "item" or "remove" => ["Index"], _ => [] };
        required = names.Count == 1 ? 1 : 0;
        return true;
    }
}

internal sealed class ListViewColumns(Action? changed = null, Func<Vb6Value, Vb6Value>? validateIcon = null) : ListViewTextCollection<ListViewColumn>
{
    internal Vb6Value ValidateIcon(Vb6Value value) => validateIcon is not null ? validateIcon(value) : throw ListViewItems.Error(35613);
    internal override void Changed() => changed?.Invoke();
    internal List<ListViewColumn> DisplayOrder { get; } = [];
    protected override IReadOnlyList<string> AddParameters => ["Index", "Key", "Text", "Width", "Alignment", "Icon"];
    protected override ListViewColumn Create(List<Vb6Value> args, int at)
    {
        var column = new ListViewColumn(this);
        if (!ListViewItems.Argument(args, 3).IsMissing)
            column.SetWidth(args[3], adding: true);
        if (!ListViewItems.Argument(args, 4).IsMissing)
        {
            var alignment = InBoxValues.ArgumentWithin(args[4], 2);
            if (at == 0 && alignment != 0)
                throw ListViewItems.Error(35604);
            column.Alignment = alignment;
        }
        if (!ListViewItems.Argument(args, 5).IsMissing)
            column.Icon = ValidateIcon(args[5]);
        return column;
    }
    protected override string AddedText(Vb6Value value)
    {
        try
        {
            return base.AddedText(value);
        }
        catch (VBRunTimeException)
        {
            return "";
        }
    }
    protected override void Added(ListViewColumn item, int at) => DisplayOrder.Insert(at, item);
    protected override void Removing(ListViewColumn item)
    {
        item.Removed = true;
        DisplayOrder.Remove(item);
    }
}

internal sealed class ListViewColumn(ListViewColumns columns) : ListViewTextObject
{
    internal Vb6Value Icon = new(0);
    internal bool Removed { get; set; }
    protected override object? Control => columns.Control;
    protected override void Alive()
    {
        if (Removed)
            throw new NotImplementedException("Removed ColumnHeader assignments are unmeasured (#1085)");
    }
    public override void RequireTagChange()
    {
        if (Removed)
            throw ListViewItems.Error(35605);
    }
    internal int Alignment { get; set; }
    private float width = 1440;
    internal float Width => width;
    internal void LoadProperties(float loadedWidth, string tag)
    {
        width = loadedWidth;
        OwnTag.Load(tag);
    }
    public override bool TryGetProperty(string name, out Vb6Value value)
    {
        value = name.ToLowerInvariant() switch
        {
            "text" => new Vb6Value(Text), "key" => new Vb6Value(Key), "tag" => OwnTag.Value,
            "index" => new Vb6Value((long)Index() + 1),
            "width" => new Vb6Value(width), "alignment" => new Vb6Value((long)Alignment),
            "position" => new Vb6Value(Position()),
            "subitemindex" => new Vb6Value(Index()),
            "left" => new Vb6Value(columns.Entries.Take(Index()).Sum(c => c.Width)),
            "icon" => Icon,
            _ => throw new NotImplementedException($"ColumnHeader.{name} is not implemented (#1085)"),
        };
        return true;
    }
    private int Position()
    {
        Index();
        return columns.DisplayOrder.IndexOf(this) + 1;
    }
    private int Index() => columns.Entries.IndexOf(this) is var at && at >= 0 ? at
        : throw new NotImplementedException("Removed ColumnHeader geometry/index is unmeasured (#1085)");

    protected override void CheckKey(string key) => columns.CheckKey(key, this);

    internal void SetWidth(Vb6Value value, bool adding)
    {
        var number = adding ? InBoxValues.ArgumentDouble(value) : InBoxValues.Double(value);
        // 400000 twips are taken and 491505, which are 32767 pixels, aren't. Where between them it stops wasn't looked for.
        if (number is < 0 or >= 491505)
            throw ListViewItems.Error(380);

        // #8071 measured whole HIMETRIC units with a Single readback. Keep the exact existing values
        // of the original measured widths (0, 1200, 1440 and 2000 twips), which are also used for drawing.
        var himetric = ToolbarItems.RoundToHimetric(number);
        var readback = himetric switch
        {
            0 => 0f, 2117 => 1200.189f, 2540 => 1440f, 3528 => 2000.126f,
            _ => ToolbarItems.ReadRoundedHimetric(himetric),
        };
        width = readback;
    }

    public override bool TrySetProperty(string name, Vb6Value value)
    {
        if (Removed)
            throw new NotImplementedException("Removed ColumnHeader assignments are unmeasured (#1085)");
        if (SetTextProperty(name, value))
        {
            columns.Changed();
            return true;
        }
        switch (name.ToLowerInvariant())
        {
            case "width":
                SetWidth(value, adding: false);
                break;
            case "alignment":
                var alignment = InBoxValues.Within(value, 2);
                if (Index() == 0 && alignment != 0)
                    throw ListViewItems.Error(35604);
                Alignment = alignment;
                break;
            case "position":
                Index();
                var position = InBoxValues.Within(value, columns.Entries.Count, asInteger: true);
                if (position == 0)
                    throw ListViewItems.Error(380);
                columns.DisplayOrder.Remove(this);
                columns.DisplayOrder.Insert(position - 1, this);
                break;
            case "icon": Icon = columns.ValidateIcon(value); break;
            case "index" or "left": throw new VBRunTimeException(VBStandardError.PropertySetCantBeUsedWithAReadOnlyProperty);
            case "subitemindex": throw ListViewItems.Error(382);
            default: throw new NotImplementedException($"ColumnHeader.{name} is not implemented (#1085)");
        }
        columns.Changed();
        return true;
    }
}
