using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.BuiltinControls;

namespace HexIDE.Runtime;

internal sealed class MdiWindowListMenu
{
    internal const int ChildLimit = 9;

    private readonly MenuItem menu;
    private readonly Separator separator;
    private readonly List<MenuItem> generated = [];
    private HashSet<Control> ownItems = [];

    internal MdiWindowListMenu(MenuItem menu, Separator separator)
    {
        this.menu = menu;
        this.separator = separator;
        TrackOwnItems();
        menu.Items.CollectionChanged += (_, _) => TrackOwnItems();
    }

    internal void Update(IReadOnlyList<MdiChildFrame> children, MdiChildFrame? active)
    {
        menu.Items.Remove(separator);
        foreach (var item in generated)
            menu.Items.Remove(item);
        generated.Clear();

        for (var i = 0; i < Math.Min(children.Count, ChildLimit); i++)
        {
            var child = children[i];
            var caption = FormattableString.Invariant($"&{i + 1} {child.Caption.Replace("&", "&&")}");
            var item = Add(caption);
            var isActive = ReferenceEquals(child, active);
            item.ToggleType = MenuItemToggleType.CheckBox;
            item.IsChecked = isActive;
            item.Click += (_, _) =>
            {
                item.IsChecked = isActive;
                // #7254: choosing a child uses the usual activation path by inference. It runs once the menu has
                // closed, as a Windows menu command arrives after its menu closes. Activating here rebuilt the list
                // under the chosen item, and the menu stayed open.
                Dispatcher.UIThread.Post(child.ActivateForm);
            };
        }

        // #7254 measures the entry. Its dialog is unmeasured, so choosing it has no action.
        if (children.Count > ChildLimit)
            Add("&More Windows...");

        UpdateSeparator();
    }

    private MenuItem Add(string caption)
    {
        var item = new MenuItem { Header = caption, HeaderTemplate = AccessTextDataTemplate.MenuAccess };
        generated.Add(item);
        menu.Items.Add(item);
        return item;
    }

    private void TrackOwnItems()
    {
        var items = menu.Items.OfType<Control>().Where(MenuMembers.IsMenu).ToHashSet();
        if (ownItems.SetEquals(items))
            return;
        foreach (var item in ownItems.Except(items))
            item.PropertyChanged -= OwnItemChanged;
        foreach (var item in items.Except(ownItems))
            item.PropertyChanged += OwnItemChanged;
        ownItems = items;
        UpdateSeparator();
    }

    private void OwnItemChanged(object? sender, AvaloniaPropertyChangedEventArgs change)
    {
        if (change.Property == Visual.IsVisibleProperty)
            UpdateSeparator();
    }

    private void UpdateSeparator()
    {
        // #7254 measures a separator after visible items. Hidden items are reasoned to contribute none.
        if (generated.Count == 0 || !ownItems.Any(item => item.IsVisible))
            menu.Items.Remove(separator);
        else if (!menu.Items.Contains(separator))
            menu.Items.Insert(menu.Items.IndexOf(generated[0]), separator);
    }
}
