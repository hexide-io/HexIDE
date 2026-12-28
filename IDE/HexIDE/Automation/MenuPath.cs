using System.Linq;
using System.Windows.Input;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using HexIDE.Forms.ViewModels;

namespace HexIDE.Automation;

/// <summary>
/// Resolves a slash-separated menu path (<c>Project/Add Module</c>) to a menu entry, the way a user reads the
/// menu: by its displayed text, not by the header string with its access-key markers.
/// </summary>
/// <remarks>
/// The walk goes through logical <see cref="ItemsControl.Items"/>, which a closed menu already holds. Only
/// the <em>visual</em> children wait for the popup to open, so nothing here needs a menu expanded first.
/// </remarks>
public static class MenuPath
{
    /// <summary>
    /// The entry a path named, or why it could not be found. <see cref="Error"/> is null exactly when it was
    /// found. <see cref="Item"/> is the <see cref="MenuItem"/> when there is one; an entry of an
    /// <c>ItemsSource</c>-backed submenu that has not been opened is a view model with no container yet, and
    /// then only <see cref="Header"/>, <see cref="Command"/> and <see cref="CommandParameter"/> are set.
    /// </summary>
    public readonly record struct Result(
        MenuItem? Item, string? Error, string? Header = null, ICommand? Command = null, object? CommandParameter = null);

    /// <summary>
    /// The header as displayed. Mirrors Avalonia's <c>AccessText.RemoveAccessKeyMarker</c>, which is internal:
    /// the first underscore not doubled and not last marks the access key and is dropped, wherever it falls,
    /// and every doubled underscore then becomes a literal one.
    /// </summary>
    public static string StripAccessKey(string header)
    {
        var marker = FindAccessKeyMarker(header);
        var text = marker >= 0 ? header.Remove(marker, 1) : header;
        return text.Replace("__", "_");
    }

    private static int FindAccessKeyMarker(string text)
    {
        for (var i = text.IndexOf('_'); i >= 0 && i + 1 < text.Length; i = text.IndexOf('_', i + 2))
        {
            if (text[i + 1] != '_')
                return i;
        }
        return -1;
    }

    /// <summary>One entry of a menu, whatever it is made of.</summary>
    private readonly record struct Entry(
        string Header, MenuItem? Item, ICommand? Command, object? Parameter, IEnumerable<object?> Children, bool Visible,
        string? AddinId)
    {
        /// <summary>Whether an add-in names this entry, as it does its launches and toolchains.</summary>
        public bool FromAddin => AddinId is not null;

        public Result ToResult() => new(Item, null, Header, Command, Parameter);
    }

    public static Result Resolve(IEnumerable<object?> menuBarItems, string path)
    {
        var segments = path.Split('/');
        if (segments.All(string.IsNullOrEmpty))
            return new Result(null, "Path is empty");

        IEnumerable<object?> items = menuBarItems;
        MenuItem? parent = null;
        Entry? found = null;
        Result? literal = null;
        var remainderStart = 0;
        for (var i = 0; i < segments.Length; i++)
        {
            var segment = segments[i];
            if (segment.Length == 0) continue;
            var entries = items.Select(item => EntryOf(item, parent)).OfType<Entry>().ToList();

            // The segment as typed is what the menu displays, and a displayed underscore is literal: stripping
            // the segment as well lost it, so "Remove My_App" could not reach the item showing exactly that
            // (#544). The stripped form is tried second, for a caller who typed the raw header. Third, both
            // without a trailing ellipsis, which says "this opens a dialog" and is not part of the command's
            // name: "Tools/Protocol Inspector" missed the item showing "Protocol Inspector..." (#564). Last, so
            // a menu holding both "Save" and "Save..." still gives each caller the one they spelled.
            // An add-in names its launches and toolchains, so one of those is matched only by the text it shows, or by its id, and
            // only when no other fits (#7720).
            var stripped = StripAccessKey(segment);
            var match = entries.FirstOrDefault(e => Named(e, segment)) is { Header: not null } exact
                ? exact
                : entries.FirstOrDefault(e => !e.FromAddin && Named(e, stripped)) is { Header: not null } unmarked
                    ? unmarked
                    : entries.FirstOrDefault(e => !e.FromAddin && string.Equals(
                        WithoutEllipsis(e.Header), WithoutEllipsis(stripped), StringComparison.OrdinalIgnoreCase));
            var where = found is null ? "the menu bar" : $"menu '{found.Value.Header}'";

            // Such a header can contain slashes of its own. Keep empty segments in the remainder
            // and use the literal header only if the normal walk cannot resolve the path.
            if (remainderStart < segments.Length - 1 && entries.Any(e => e.FromAddin))
            {
                var remainder = string.Join("/", segments, remainderStart, segments.Length - remainderStart);
                if (Contributed(remainder) is { Length: > 0 } fallbacks)
                    literal = fallbacks.Length == 1 ? fallbacks[0].ToResult() : Unclear(remainder, fallbacks);
            }
            if ((match.Header is null || match.FromAddin) && Contributed(segment) is { Length: > 0 } contributed)
            {
                if (contributed.Length > 1)
                    return Unclear(segment, contributed);
                match = contributed[0];
            }

            // As written, or without regard to case when nothing fits as written.
            Entry[] Contributed(string text)
            {
                var offered = entries.Where(e => e.FromAddin && e.Visible).ToArray();
                var written = offered.Where(e => e.Header == text || e.AddinId == text).ToArray();
                return written.Length > 0 ? written : offered.Where(e => Named(e, text)).ToArray();
            }

            Result Unclear(string text, Entry[] fitting) => new(null,
                $"'{text}' fits {fitting.Length} items in {where}, so it doesn't say which. Use one's id in its place: "
                + string.Join("; ", fitting.Select(e => $"'{e.AddinId}' for {e.Header}")) + ".");

            if (match.Header is null)
            {
                if (literal is { } fallback)
                    return fallback;

                var visible = entries.Where(e => e.Visible).Select(e => e.Header).ToList();
                var holds = visible.Count == 0 ? "It has no items." : $"It holds: {string.Join(", ", visible)}";
                return new Result(null, $"No item '{segment}' in {where}. {holds}");
            }

            // A hidden item is not in the menu the user sees, so it is neither listed nor run: invoking the
            // desktop-hidden "Go to github repo" opened a browser from an entry nothing displays (#544).
            if (!match.Visible)
                return new Result(null,
                    $"'{match.Header}' is in {where} but hidden in this IDE, so it was not invoked.");

            found = match;
            parent = match.Item;
            // Opening a submenu raises SubmenuOpened, and a handler may fill it then: Window → Panel Layouts holds a
            // placeholder until it does, so in a session where nothing had opened it the path found "no items" (#2321).
            // A click opens it before its items are read, so raise the event as opening does, without showing a popup.
            if (match.Item is { HasSubMenu: true, IsSubMenuOpen: false } submenu)
                submenu.RaiseEvent(new RoutedEventArgs(MenuItem.SubmenuOpenedEvent, submenu));
            items = match.Children;
            remainderStart = i + 1;
        }

        return found!.Value.ToResult();
    }

    /// <summary>
    /// What an item's header displays. A header that is a control, as #2140 gives a saved layout a TextBlock so an
    /// underscore in its name is not an access key, is read by the item's automation name, which the dump shows it by,
    /// or else its text: its ToString is its type's name, which a miss used to list (#2321).
    /// </summary>
    private static string HeaderOf(MenuItem item) => item.Header switch
    {
        string text => StripAccessKey(text),
        null => string.Empty,
        _ when AutomationProperties.GetName(item) is { Length: > 0 } name => name,
        AccessText { Text: { } text } => StripAccessKey(text),
        TextBlock { Text: { } text } => text,
        { } other => other.ToString() ?? string.Empty,
    };

    private static bool Named(Entry e, string text) => string.Equals(e.Header, text, StringComparison.OrdinalIgnoreCase);

    /// <summary>A header without the "..." or "…" that marks an item as opening a dialog.</summary>
    private static string WithoutEllipsis(string text)
    {
        var trimmed = text.TrimEnd();
        if (trimmed.EndsWith("...", StringComparison.Ordinal)) return trimmed[..^3].TrimEnd();
        if (trimmed.EndsWith('…')) return trimmed[..^1].TrimEnd();
        return trimmed;
    }

    /// <summary>
    /// A menu entry from a logical item: a <see cref="MenuItem"/>, the container realised for a bound item, or,
    /// for an <c>ItemsSource</c>-backed submenu that has not been opened, the item's own view model.
    /// </summary>
    /// <remarks>
    /// Such a submenu holds view models until its popup opens, so it used to answer "It has no items." while
    /// Recent Projects was plainly showing entries (#544). Their container theme binds <c>Header</c> and
    /// <c>Command</c> straight off the view model, so reading the same members gives what the menu would show
    /// and run. A separator, or anything else without a header, is not an entry.
    /// </remarks>
    private static Entry? EntryOf(object? item, MenuItem? parent)
    {
        if (item is null)
            return null;

        var addinId = item switch { RunMenuItemViewModel run => run.Id, MakeMenuItemViewModel make => make.Id, _ => null };
        if ((item as MenuItem ?? parent?.ContainerFromItem(item) as MenuItem) is { } menuItem)
            return new Entry(HeaderOf(menuItem), menuItem,
                menuItem.Command, menuItem.CommandParameter, menuItem.Items, menuItem.IsVisible, addinId);

        var type = item.GetType();
        if (type.GetProperty("Header")?.GetValue(item)?.ToString() is not { } header)
            return null;
        return new Entry(StripAccessKey(header), null,
            type.GetProperty("Command")?.GetValue(item) as ICommand,
            type.GetProperty("CommandParameter")?.GetValue(item),
            type.GetProperty("Items")?.GetValue(item) as IEnumerable<object?> ?? [],
            Visible: true, AddinId: addinId);
    }
}
