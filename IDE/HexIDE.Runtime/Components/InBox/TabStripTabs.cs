using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Components.InBox;

internal sealed class TabStripTabs(VBTabStrip owner) : ICSharpAsyncProxy, ICSharpPropertyBag, INamedParameterSource
{
    private readonly Dictionary<TabStripModel.Tab, TabStripTab> wrappers = [];
    internal VBTabStrip Owner => owner;
    internal TabStripTab Wrap(TabStripModel.Tab tab)
    {
        if (!wrappers.TryGetValue(tab, out var wrapper))
            wrappers[tab] = wrapper = new TabStripTab(owner, tab);
        return wrapper;
    }
    internal IEnumerable<InBoxTag> Tags => wrappers.Values.Select(tab => tab.OwnTag);
    private void LetGoOfRemoved()
    {
        foreach (var (tab, wrapper) in wrappers)
            if (!owner.Model.Tabs.Contains(tab))
                wrapper.OwnTag.Leave();
    }
    internal Vb6Value Item(Vb6Value index) => new(Wrap(owner.Model.Item(index)));
    public void Call(string method, List<Vb6Value> args) => throw new InvalidOperationException();
    public Task<Vb6Value?> CallAsync(string method, List<Vb6Value> args)
    {
        Vb6Value? result = null;
        switch (method.ToLowerInvariant())
        {
            case "count": result = new Vb6Value(owner.Model.Tabs.Count); break;
            case "item": result = Item(args[0]); break;
            case "clear": owner.Model.Clear(); LetGoOfRemoved(); break;
            case "remove": owner.Model.Remove(args[0]); LetGoOfRemoved(); break;
            case "add":
                var index = InBoxValues.NewPosition(ListViewItems.Argument(args, 0), owner.Model.Tabs.Count) + 1;
                var key = InBoxValues.ArgumentKey(ListViewItems.Argument(args, 1));
                var caption = InBoxValues.Shown(InBoxValues.ArgumentText(ListViewItems.Argument(args, 2)));
                if (args.Count > 3 && !args[3].IsMissing)
                    throw new VBRunTimeException(new VBStandardError(35613, "ImageList must be initialized before it can be used"));
                result = new Vb6Value(Wrap(owner.Model.Add(index, key, caption)));
                break;
            default: throw new NotImplementedException($"TabStrip Tabs.{method} is not implemented (#1089)");
        }
        return Task.FromResult(result);
    }
    bool INamedParameterSource.TryGetParameters(string member, out IReadOnlyList<string> names, out int required)
    {
        (IReadOnlyList<string> Names, int Required) signature = member.ToLowerInvariant() switch
        {
            "add" => (["Index", "Key", "Caption", "Image"], 0),
            "item" or "remove" => (["Index"], 1),
            "clear" or "count" => ([], 0),
            _ => ([], 0),
        };
        (names, required) = signature;
        return member.ToLowerInvariant() is "add" or "item" or "remove" or "clear" or "count";
    }
    public bool TryGetProperty(string name, out Vb6Value value) { value = default; return false; }
    public bool TrySetProperty(string name, Vb6Value value) => name.Equals("Count", StringComparison.OrdinalIgnoreCase)
        ? throw new VBRunTimeException(VBStandardError.PropertySetCantBeUsedWithAReadOnlyProperty)
        : throw new NotImplementedException($"TabStrip Tabs.{name} assignment is not implemented (#1089)");
}

internal sealed class TabStripTab(VBTabStrip owner, TabStripModel.Tab tab) : ICSharpAsyncProxy, ICSharpPropertyBag, ITagged
{
    internal VBTabStrip Owner => owner;
    internal TabStripModel.Tab Tab => tab;
    internal InBoxTag OwnTag { get; } = new();
    InBoxTag ITagged.Tag => OwnTag;
    object? ITagged.TagOwner => owner;
    private string tip = "";
    private bool highlighted;

    /// <summary>For a control array's new element. HighLighted isn't kept (measured).</summary>
    internal void CopyTo(TabStripTab copy)
    {
        copy.tip = tip;
        copy.OwnTag.Load(BuiltinControls.ArrayElementState.SavedTag(OwnTag.Value));
    }

    public void Call(string method, List<Vb6Value> args) => throw new InvalidOperationException();
    public Task<Vb6Value?> CallAsync(string method, List<Vb6Value> args)
    {
        var value = method.ToLowerInvariant() switch
        {
            "caption" => new Vb6Value(tab.Caption),
            "key" => new Vb6Value(tab.Key),
            "index" => new Vb6Value(tab.Index),
            "selected" => new Vb6Value(tab.Selected),
            "tag" => OwnTag.Value,
            "tooltiptext" => new Vb6Value(tip),
            "highlighted" => new Vb6Value(highlighted),
            _ => throw new NotImplementedException($"TabStrip Tab.{method} is not implemented (#1089)"),
        };
        return Task.FromResult<Vb6Value?>(value);
    }
    public bool TryGetProperty(string name, out Vb6Value value) { value = default; return false; }
    public bool TrySetProperty(string name, Vb6Value value)
    {
        switch (name.ToLowerInvariant())
        {
            case "caption": tab.Caption = InBoxValues.Shown(InBoxValues.Text(value)); break;
            case "key": tab.Key = InBoxValues.Text(value); break;
            case "tooltiptext": tip = InBoxValues.Shown(InBoxValues.Text(value)); break;
            case "highlighted": highlighted = InBoxValues.Boolean(value); break;
            case "image": throw new VBRunTimeException(new VBStandardError(35613, "ImageList must be initialized before it can be used"));
            case "index" or "left" or "top" or "width" or "height":
                throw new VBRunTimeException(VBStandardError.PropertySetCantBeUsedWithAReadOnlyProperty);
            default: throw new NotImplementedException($"TabStrip Tab.{name} assignment is not implemented (#1089)");
        }
        return true;
    }
}
