using System;
using System.Collections.Generic;
using System.Linq;
using HexIDE.Runtime.Components;

namespace HexIDE.VisualDesigner;

/// <summary>
/// Which controls of a paste keep the names they were copied with, so their event procedures go on running, and the Index an
/// element of a control array gets where its own is taken (#8013).
/// </summary>
/// <remarks>
/// <para>
/// VB6 keeps a name wherever the form it's pasted into has no control of it, as after a cut, and asks about a control array where
/// it has (measured, docs/vb6-fidelity-oracle/the-tabindex-a-new-or-pasted-control-takes.md). HexIDE asks nothing: the control
/// gets the next default name, as VB6's No gives it. An element keeps its Index too. Where the form's array has that Index, the
/// element joins it under another, and VB6 doesn't ask then either. Which one is as for a rename into an array, one past the
/// highest: VB6's rows can't tell that from the lowest free one.
/// </para>
/// <para>
/// <b>Settled for the whole paste before any new name is given,</b> where VB6 settles one control at a time: copied to a form with
/// a Command1, its Command1 and Command2 become Command2 and Command3. By then it has asked about each. HexIDE hasn't, so a
/// control whose name is free keeps it, and only Command1 is renamed, to Command3.
/// </para>
/// </remarks>
internal sealed class PastedNames
{
    private readonly IReadOnlyList<ComponentInstance> form;
    private readonly HashSet<string> onForm;
    private readonly HashSet<string> carriedOnForm;

    private readonly HashSet<DesignerClipboard.ClipboardEntry> keeping = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<DesignerClipboard.ClipboardEntry, int> newIndexes = new(ReferenceEqualityComparer.Instance);

    // By where each is among its container's, since a block is a value.
    private readonly Dictionary<DesignerClipboard.ClipboardEntry, HashSet<int>> keepingCarried = new(ReferenceEqualityComparer.Instance);

    // The Index of each pasted control keeping a name: several elements of a control array share one, and nothing else does.
    private readonly Dictionary<string, List<int?>> claimed = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="entries">What is pasted.</param>
    /// <param name="form">Every component of the form it's pasted into, the root included.</param>
    internal PastedNames(IReadOnlyList<DesignerClipboard.ClipboardEntry> entries, IReadOnlyList<ComponentInstance> form)
    {
        this.form = form;
        onForm = ComponentNaming.NamesInUse(form);
        carriedOnForm = ComponentNaming.PreservedNames(form).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
            Keep(entry);
        // Once every element that can keep its place has it.
        foreach (var entry in entries)
            Join(entry);
        InUse = new HashSet<string>(onForm.Concat(claimed.Keys), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Every name the form has or a pasted control keeps, which a new name may not be.</summary>
    internal HashSet<string> InUse { get; }

    /// <summary>Whether a pasted control keeps its name.</summary>
    internal bool Has(DesignerClipboard.ClipboardEntry entry) => keeping.Contains(entry);

    /// <summary>The Index a pasted element gets in place of its own, or null to keep the one it has.</summary>
    internal int? NewIndexOf(DesignerClipboard.ClipboardEntry entry) => newIndexes.TryGetValue(entry, out var index) ? index : null;

    /// <summary>Whether the controls in one of a pasted container's carried blocks keep their names.</summary>
    internal bool HasCarried(DesignerClipboard.ClipboardEntry entry, int block) =>
        keepingCarried.TryGetValue(entry, out var blocks) && blocks.Contains(block);

    private void Keep(DesignerClipboard.ClipboardEntry entry)
    {
        if (entry.Name is { Length: > 0 } name
            && (!onForm.Contains(name) || entry.Index is { } index && IndexesOnForm(entry, name) is { } held && !held.Contains(index))
            && Claim(name, entry.Index))
            keeping.Add(entry);

        var blocks = keepingCarried[entry] = [];
        foreach (var (at, block) in entry.PreservedChildren.Index())
        {
            var declared = ComponentNaming.NamesDeclaredBy(block.Text).ToList();
            if (declared.Any(onForm.Contains) || declared.Any(claimed.ContainsKey))
                continue;
            blocks.Add(at);
            // Their Indexes are in text HexIDE doesn't read, so nothing may share their names.
            foreach (var each in declared)
                claimed.TryAdd(each, [null]);
        }

        foreach (var child in entry.Children)
            Keep(child);
    }

    private void Join(DesignerClipboard.ClipboardEntry entry)
    {
        if (!keeping.Contains(entry) && entry is { Name: { Length: > 0 } name, Index: not null } && IndexesOnForm(entry, name) is { } held)
        {
            var next = held.Concat(claimed.GetValueOrDefault(name, []).OfType<int>()).Max() + 1;
            // VB6's Index is an Integer. A file can say anything, and one past the largest int is negative.
            if (next is > 0 and <= short.MaxValue && Claim(name, next))
            {
                keeping.Add(entry);
                newIndexes[entry] = next;
            }
        }
        foreach (var child in entry.Children)
            Join(child);
    }

    private bool Claim(string name, int? index)
    {
        if (!claimed.TryGetValue(name, out var indexes))
        {
            claimed.Add(name, [index]);
            return true;
        }
        if (index is null || indexes.Contains(null) || indexes.Contains(index))
            return false;
        indexes.Add(index);
        return true;
    }

    // The Indexes of the form's control array of this name and class, or null when it has none: its name is a single control's
    // there, another class's, or a carried control's, whose Index is in text HexIDE doesn't read.
    private List<int>? IndexesOnForm(DesignerClipboard.ClipboardEntry entry, string name)
    {
        if (carriedOnForm.Contains(name))
            return null;
        var holders = form.Where(c => string.Equals(c.GetPropertyOrDefault(VBProperties.NameProperty), name, StringComparison.OrdinalIgnoreCase)).ToList();
        var indexes = holders.Where(c => ReferenceEquals(c.BaseClass, entry.BaseClass)).Select(PropertyText.ArrayIndexOf).OfType<int>().ToList();
        return holders.Count > 0 && indexes.Count == holders.Count ? indexes : null;
    }
}
