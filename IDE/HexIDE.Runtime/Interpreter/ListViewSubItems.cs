using System.Collections.Generic;

namespace HexIDE.Runtime.Interpreter;

internal sealed class ListViewSubItems(Action alive, Action? changed = null, Func<Vb6Value, Vb6Value>? validateIcon = null, Func<long>? foreColor = null)
    : ListViewTextCollection<ListViewSubItem>
{
    internal long ForeColor => foreColor?.Invoke() ?? unchecked((int)0x80000008);
    internal Vb6Value ValidateIcon(Vb6Value value) => validateIcon is not null ? validateIcon(value) : throw ListViewItems.Error(35613);
    internal override void Changed() => changed?.Invoke();
    internal override void Alive() => alive();
    protected override IReadOnlyList<string> AddParameters => ["Index", "Key", "Text", "ReportIcon", "ToolTipText"];
    protected override ListViewSubItem Create(List<Vb6Value> args, int at)
    {
        var icon = ListViewItems.Argument(args, 3).IsMissing ? Vb6Value.Variant : ValidateIcon(args[3]);
        return new ListViewSubItem(this) { ReportIcon = icon, ToolTipText = InBoxValues.ArgumentText(ListViewItems.Argument(args, 4)) };
    }
}

internal sealed class ListViewSubItem(ListViewSubItems items) : ListViewTextObject
{
    internal Vb6Value ReportIcon = Vb6Value.Variant;
    internal string ToolTipText = "";
    private long? foreColor;
    internal long ForeColor => foreColor ?? items.ForeColor;
    private bool bold;
    internal bool Bold => bold;
    internal ListViewSubItem CopyFor(ListViewSubItems copies) =>
        new(copies) { Key = Key, Text = Text, ToolTipText = ToolTipText, foreColor = foreColor, bold = bold };
    protected override void CheckKey(string key) => items.CheckKey(key, this);
    protected override object? Control => items.Control;
    protected override void Alive()
    {
        items.Alive();
        if (!items.Entries.Contains(this))
            throw new NotImplementedException("Removed ListSubItem assignments are unmeasured (#1085)");
    }
    public override bool TryGetProperty(string name, out Vb6Value value)
    {
        value = OwnTag.Value;
        if (InBoxTag.IsTag(name))
            return true;
        items.Alive();
        if (!items.Entries.Contains(this))
            throw new NotImplementedException("Removed ListSubItem reads are unmeasured (#1085)");
        value = name.ToLowerInvariant() switch
        {
            "text" => new Vb6Value(Text), "key" => new Vb6Value(Key),
            "index" => new Vb6Value((long)items.Entries.IndexOf(this) + 1),
            "reporticon" => ReportIcon,
            "bold" => new Vb6Value(bold), "tooltiptext" => new Vb6Value(ToolTipText),
            "forecolor" => new Vb6Value(ForeColor),
            _ => throw new NotImplementedException($"ListSubItem.{name} is not implemented (#1085)"),
        };
        return true;
    }
    public override bool TrySetProperty(string name, Vb6Value value)
    {
        items.Alive();
        if (!items.Entries.Contains(this))
            throw new NotImplementedException("Removed ListSubItem assignments are unmeasured (#1085)");
        if (SetTextProperty(name, value))
        {
            items.Changed();
            return true;
        }
        switch (name.ToLowerInvariant())
        {
            case "bold": bold = InBoxValues.Boolean(value); break;
            case "tooltiptext": ToolTipText = InBoxValues.Text(value); break;
            case "reporticon": ReportIcon = items.ValidateIcon(value); break;
            case "forecolor": foreColor = AvaloniaInterop.AvaloniaInteroperability.OleColor(value); break;
            default: throw new NotImplementedException($"ListSubItem.{name} assignment is not implemented (#1085)");
        }
        items.Changed();
        return true;
    }
}
