using Avalonia.Controls;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.Serialization;
using static HexIDE.Runtime.Components.VBProperties;

namespace HexIDE.Runtime.Components.InBox;

/// <summary>The saved page lists are independent of the children's positions (#1090).</summary>
internal sealed class SSTabSavedState(IReadOnlyDictionary<string, object> properties)
{
    internal static readonly PropertyClass<SSTabSavedState?> Property =
        new("(SSTabPages)", "Saved SSTab page metadata.", PropertyCategory.Internal);

    internal object? Value(string name) => properties.FirstOrDefault(p =>
        p.Key.Equals(name, StringComparison.OrdinalIgnoreCase)).Value;
    internal int Number(string name, int fallback) => Value(name) switch
    {
        null => fallback,
        int value => value,
        _ => throw new NotImplementedException("SSTab saved property conversion is not measured"),
    };

    private bool Flag(string name, bool fallback) => Number(name, fallback ? -1 : 0) switch
    {
        0 => false,
        -1 => true,
        _ => throw new NotImplementedException("SSTab saved Boolean conversion is not measured"),
    };

    internal Dictionary<string, object> CopyProperties() => new(properties, StringComparer.OrdinalIgnoreCase);

    internal bool CanDesign(ComponentInstance instance) =>
        instance.PreservedChildSubtrees.Count == 0 && PageReferenceRefusal(instance) is null;

    internal IEnumerable<string?> ControlNames(int page)
    {
        for (var index = 0; index < Number($"Tab({page}).ControlCount", 0); index++)
            yield return Value($"Tab({page}).Control({index})") as string;
    }

    internal static void DropUnresolvedControlNames(IReadOnlyList<ComponentInstance> components)
    {
        if (components.Any(c => c.PreservedChildSubtrees.Count != 0))
            return;

        foreach (var instance in components)
        {
            if (instance.GetPropertyOrDefault(Property) is not { } saved || saved.PageReferenceRefusal(instance) is not null)
                continue;

            Dictionary<string, object>? rewritten = null;
            for (var page = 0; page < saved.Number("Tabs", 3); page++)
            {
                var prefix = $"Tab({page}).Control";
                if (instance.UnknownRawProperties.Any(p => p.Name.StartsWith(prefix + "(", StringComparison.OrdinalIgnoreCase)
                    && p.Name.EndsWith(").Enabled", StringComparison.OrdinalIgnoreCase)))
                    continue;

                // PageReferenceRefusal has already ruled out null names. Search the whole form before dropping one (#6456).
                var names = saved.ControlNames(page).OfType<string>().ToArray();
                var kept = 0;
                for (var index = 0; index < names.Length; index++)
                {
                    var name = names[index];
                    var keep = PropertyText.Named(components, name).Count != 0;
                    if (!keep || kept != index)
                    {
                        rewritten ??= saved.CopyForLoadRewrite();
                        var key = $"{prefix}({index})";
                        rewritten.Remove(key);
                        instance.UnknownRawProperties.RemoveAll(p => p.Name.Equals(key, StringComparison.OrdinalIgnoreCase));
                        if (keep)
                            SetPropertyLine(instance, rewritten, $"{prefix}({kept})", name);
                    }
                    if (keep)
                        kept++;
                }
                if (kept != names.Length)
                    SetPropertyLine(instance, rewritten!, prefix + "Count", kept);
            }
            if (rewritten is not null)
                instance.SetProperty(Property, new SSTabSavedState(rewritten));
        }
    }

    private Dictionary<string, object> CopyForLoadRewrite()
    {
        // Match Value's first case-insensitive key when the form has differently cased duplicates.
        var copy = new Dictionary<string, object>(properties.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in properties)
            copy.TryAdd(key, value);
        return copy;
    }

    internal static void SetPropertyLine(ComponentInstance owner, Dictionary<string, object> properties,
        string name, object value)
    {
        properties[name] = value;
        owner.UnknownRawProperties.RemoveAll(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        var writer = new VbFrmFormatSerializer(includeVersionHeader: false);
        if (name.EndsWith(".Enabled", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith(".ControlEnabled", StringComparison.OrdinalIgnoreCase))
            writer.WriteProperty(name, typeof(bool), (int)value == -1);
        else
            writer.WriteProperty(name, value.GetType(), value);
        owner.UnknownRawProperties.Add(new(name, [writer.GetOutput().TrimEnd('\r', '\n')]));
    }

    private const string AmbiguousReference = "a saved control reference HexIDE cannot resolve to one modelled child";

    internal (int Page, string? Name, string Reason)? PageReferenceRefusal(ComponentInstance instance)
    {
        for (var page = 0; page < Number("Tabs", 3); page++)
            foreach (var name in ControlNames(page))
            {
                var child = ResolveChild(instance, name, out var refusal);
                if (refusal is not null)
                    return (page, name, refusal);
                if (child is null && name is not null && instance.PreservedChildSubtrees.Any(b => NamesCarriedControl(b.Text, name)))
                    return (page, name, "a carried control HexIDE does not model");
            }
        return null;
    }

    private static bool NamesCarriedControl(string text, string name)
    {
        if (UnmodelledControl.Read(text) is not { } carried)
            return false;
        if (string.Equals(carried.Name, name, StringComparison.OrdinalIgnoreCase))
            return true;
        if (!carried.InArray)
            return false;

        var (component, _) = new VbFrmFormatDeserializer().Deserialize(text);
        return PropertyText.Named([component], name, c => c.Name, c => c.PropertyAssignments
            .LastOrDefault(p => p.Key.Equals("Index", StringComparison.OrdinalIgnoreCase)).Value as int?).Count != 0;
    }

    internal static ComponentInstance? ResolveChild(ComponentInstance instance, string? name, out string? refusal)
    {
        if (name is null)
        {
            refusal = AmbiguousReference;
            return null;
        }
        return ResolveChild(instance.ContainedControls, name, c => c.GetPropertyOrDefault(NameProperty),
            PropertyText.ArrayIndexOf, out refusal);
    }

    // The saved address resolves within this SSTab's children, as measured in #6402 (oracle PR #6445).
    private static T? ResolveChild<T>(IEnumerable<T> children, string name, Func<T, string?> nameOf,
        Func<T, int?> indexOf, out string? refusal) where T : class
    {
        refusal = null;
        var matches = PropertyText.Named(children, name, nameOf, indexOf);
        if (matches.Count == 0)
            return null;

        // Named also returns every array element for a bare name. Page lists need an index for an array.
        if (string.Equals(name, nameOf(matches[0]), StringComparison.OrdinalIgnoreCase))
        {
            matches = matches.Where(c => indexOf(c) is null).ToArray();
            if (matches.Count == 0)
            {
                refusal = "An SSTab tab list naming a control array without an index is not measured (#6402)";
                return null;
            }
        }

        if (matches.Count == 1)
            return matches[0];
        refusal = AmbiguousReference;
        return null;
    }

    internal void Apply(VBSSTab tab, ComponentInstance instance, bool forDesigner = false)
    {
        // Set counts and orientation before placing children: loading trusts the saved positions.
        tab.Tabs = Number("Tabs", 3);
        tab.TabsPerRow = Number("TabsPerRow", 3);
        tab.VbStyle = Number("Style", 0);
        tab.TabOrientation = Number("TabOrientation", 0);
        tab.TabHeightHimetric = Number("TabHeight", 520) is > 0 and var height ? height : 520;
        tab.TabMaxWidthHimetric = Math.Max(0, Number("TabMaxWidth", 0));
        tab.WordWrap = Flag("WordWrap", true);
        tab.ShowFocusRect = Flag("ShowFocusRect", true);
        for (var i = 0; i < tab.Tabs; i++)
        {
            if (Value($"TabCaption({i})") is not { } value)
                continue;
            if (value is not string caption)
                throw new NotImplementedException("SSTab saved caption conversion is not measured");
            tab.Caption(i, caption);
        }
        // #7566 measured saved bitmaps in Style 0. Empty and broken records keep the tab's empty picture.
        if (tab.VbStyle == 0)
            ApplyPictures(tab, instance);
        // The designer shows the saved page; ControlEnabled's tab-zero quirk is runtime-only.
        if (forDesigner)
            tab.Tab = Number("Tab", 0);
    }

    private static void ApplyPictures(VBSSTab tab, ComponentInstance instance)
    {
        for (var index = 0; index < tab.Tabs; index++)
        {
            var name = $"TabPicture({index})";
            var raw = instance.UnknownRawProperties.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (raw.Records is not { Count: 1 } records)
                continue;

            var record = records.Values.Single();
            if (!PanelPicture.IsPictureRecord(record))
                continue;
            var file = record.AsSpan(PanelPicture.PersistenceHeaderLength);
            // Saved bitmaps are measured. A cursor keeps the existing saved-picture refusal (#6525).
            if (!file.StartsWith("BM"u8) && file is not [0, 0, 2, 0, ..])
                continue;

            tab.TabPicture(index, limit => DecodePicture(record, limit));
        }
    }

    private static PanelPicture DecodePicture(byte[] record, long limit)
    {
        try
        {
            return PanelPicture.FromRecord(record, limit);
        }
        catch (NotImplementedException refusal)
        {
            return new PanelPicture([]) { EmptyHandleMeasured = true, SavedTabDrawRefusal = refusal };
        }
    }

    internal void PlacePages(VBSSTab tab)
    {
        var lists = new List<IReadOnlyList<Control>>();
        var flags = new List<bool>();
        for (var i = 0; i < tab.Tabs; i++)
        {
            var children = new List<Control>();
            foreach (var name in ControlNames(i))
            {
                if (name is null)
                    continue;
                var child = ResolveChild(tab.ChildHost.Children, name, VBProps.GetName, VBProps.GetIndex, out var refusal);
                if (refusal is not null)
                    throw new NotImplementedException(refusal);
                if (child is not null)
                    children.Add(child);
            }
            lists.Add(children);
            flags.Add(Flag($"Tab({i}).ControlEnabled", true));
        }
        tab.LoadPages(Number("Tab", 0), lists, flags);
    }
}
