using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Components.InBox;

namespace HexIDE.Runtime.Interpreter;

/// <summary>
/// The Tag of a ListView's, TreeView's, Toolbar's, StatusBar's, TabStrip's, ImageList's or ImageCombo's item. It's a Variant. Let gives it
/// a value, an array among them as a copy, and Set an object (measured in #8913, "The Tag of a node, a button, a panel and the like").
/// </summary>
/// <remarks>
/// An object lives as long as the Tag holds it, and the Tag as long as its item: until the item has left its control, by Remove, Clear or
/// because the control itself went, and the program holds it no more. Till then the program reads the Tag of an item that's gone (measured
/// alike for all nine kinds).
/// </remarks>
internal sealed class InBoxTag
{
    // The program that counts what the Tag holds, an object or an array that may have objects in it.
    private BasicInterpreter? holder;
    // How many times the program holds the item, and whether the item has left its control.
    private int references;
    private bool gone;

    internal Vb6Value Value { get; private set; } = new Vb6Value("").AsVariant();

    internal static InBoxTag Loaded(string text) => new() { Value = new Vb6Value(text).AsVariant() };

    /// <summary>The Tag a form file gives.</summary>
    internal void Load(string text) => Value = new Vb6Value(text).AsVariant();

    /// <summary>Lets an item's Tag have a value, where <paramref name="target"/> is an item and <paramref name="member"/> is Tag.</summary>
    internal static bool TryLet(BasicInterpreter interpreter, object? target, string member, Vb6Value value)
    {
        if (target is not ITagged item || !IsTag(member))
            return false;
        item.RequireTagChange();
        item.Tag.Let(interpreter, value);
        return true;
    }

    internal static bool IsTag(string member) => member.Equals("Tag", StringComparison.OrdinalIgnoreCase);

    internal void Let(BasicInterpreter interpreter, Vb6Value value)
    {
        var next = interpreter.CopyForStore(InBoxValues.Tag(value));
        LetGo();
        (Value, holder) = (next.AsVariant(), next.Value is VBArray ? interpreter : null);
    }

    /// <param name="control">The control that the Tag's item belongs to.</param>
    /// <param name="value">The object.</param>
    /// <param name="interpreter">The program that counts references to it.</param>
    internal void Set(BasicInterpreter interpreter, object? control, Vb6Value value)
    {
        if (control is not null && ReferenceEquals(ControlOf(value.Value), control))
            throw new VBRunTimeException(new VBStandardError(35700, "Circular object referencing is not allowed"));
        interpreter.AddRef(value);
        LetGo();
        (Value, holder) = (value.AsVariant(), interpreter);
    }

    /// <summary>The program holds the item once more.</summary>
    internal void Hold() => references++;

    /// <summary>The program holds the item once less. Gives what the Tag held, where it was the last to hold an item that's gone.</summary>
    internal Vb6Value? Drop()
    {
        if (--references > 0 || !gone || holder is null)
            return null;
        holder = null;
        return Value;
    }

    /// <summary>The item leaves its control, or the control goes with it.</summary>
    internal void Leave()
    {
        gone = true;
        if (references <= 0)
            LetGo();
    }

    // The control's own code can't await a Class_Terminate, so what the Tag held is released as the statement ends.
    private void LetGo()
    {
        holder?.ReleaseAfterStatement(Value);
        holder = null;
    }

    private static object? ControlOf(object? value) => value switch
    {
        ITagged item => item.TagOwner,
        ListViewItems items => items.Owner,
        ListViewColumns columns => columns.Control,
        ListViewSubItems subItems => subItems.Control,
        TreeNodes nodes => nodes.Control ?? nodes,
        StatusBarPanels panels => panels.Owner,
        ToolbarItems buttons => buttons.Toolbar,
        TabStripTabs tabs => tabs.Owner,
        ImageListImages images => images.Owner,
        ImageComboItems items => (object?)items.Owner ?? items,
        VBImageCombo combo => combo.Model,
        _ => value,
    };
}

/// <summary>An item whose Tag takes any value.</summary>
internal interface ITagged
{
    /// <summary>The Tag, which can be read when the item is gone, too.</summary>
    InBoxTag Tag { get; }

    /// <summary>The item's control.</summary>
    object? TagOwner { get; }

    /// <summary>Raises what VB6 does for an item that is gone and whose Tag can't be changed then: a ComboItem or a ColumnHeader.</summary>
    void RequireTagChange() { }
}

/// <summary>A control whose items' Tags let go of what they hold as it goes, with its form or alone.</summary>
internal interface IHoldsTags
{
    IEnumerable<InBoxTag> Tags { get; }
}
