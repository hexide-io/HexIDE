using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

namespace HexIDE.Shared;

/// <summary>The menu beside the Apple on a Mac, which has the application's name. Compiled into the IDE and the runner, and internal in
/// each.</summary>
internal static class MacAppMenu
{
    /// <summary>
    /// Gives <paramref name="app"/> its menu, with <paramref name="first"/> at the top. Without one, Avalonia puts "About Avalonia" there.
    /// </summary>
    /// <remarks>This must precede Avalonia's after-setup callback, so it belongs in the application's <c>Initialize</c> (#4511).</remarks>
    internal static void Set(Application app, params NativeMenuItem[] first)
    {
        var menu = new NativeMenu();
        foreach (var item in first)
            menu.Items.Add(item);
        // Avalonia 12.1.6 appends its standard items to this collection before exporting the menu, and a line before them.
        // Change the generated Hide Others item's gesture in place to keep its native action, and hide a line with nothing above it.
        if (menu.Items is INotifyCollectionChanged items)
        {
            items.CollectionChanged += (_, e) =>
            {
                if (e.NewItems is null)
                    return;
                if (e is { NewStartingIndex: 0, NewItems: [NativeMenuItemSeparator line, ..] })
                    line.IsVisible = false;
                foreach (var item in e.NewItems)
                    if (item is NativeMenuItem { Header: "Hide Others", Gesture: { Key: Key.Q } gesture } hideOthers
                        && gesture.KeyModifiers == (KeyModifiers.Meta | KeyModifiers.Alt))
                        hideOthers.Gesture = new KeyGesture(Key.H, gesture.KeyModifiers);
            };
        }
        NativeMenu.SetMenu(app, menu);
    }
}
