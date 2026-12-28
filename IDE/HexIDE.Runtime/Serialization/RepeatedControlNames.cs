using System;
using System.Collections.Generic;
using System.Linq;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Runtime.Serialization;

internal static class RepeatedControlNames
{
    internal const string OmittedDiagnostic = "Str.ProjectLoad.RepeatedControlName";
    internal const string RetainedDiagnostic = "Str.ProjectLoad.RepeatedControlNameWithMenuOrChildren";

    internal static readonly PropertyClass<HashSet<string>?> LoadedOmissions =
        new("(RepeatedControlNames)", "Saved duplicate names whose controls are omitted at run time.", PropertyCategory.Internal);

    private readonly record struct Block(string Name, bool Indexed, bool MenuOrContainer, int Line = 0);

    internal readonly record struct Clash(string Name, int Line, bool OmitAtRuntime);

    // #8003 and docs/vb6-fidelity-oracle/two-controls-of-one-name.md. The form's own name is outside the set.
    internal static Clash[] InFile(VBSerializedComponent root) =>
        Find(Blocks(root).Skip(1)).OrderBy(clash => clash.Line).ToArray();

    private static IEnumerable<Block> Blocks(VBSerializedComponent root)
    {
        var pending = new Stack<VBSerializedComponent>();
        pending.Push(root);
        while (pending.TryPop(out var part))
        {
            yield return new(part.Name,
                part.OrderedRawProperties.Any(property => property.Name.Equals("Index", StringComparison.OrdinalIgnoreCase)),
                part.SubComponents.Count > 0 || part.Type.Equals("VB.Menu", StringComparison.OrdinalIgnoreCase),
                part.BeginLine);
            for (var i = part.SubComponents.Count - 1; i >= 0; i--)
                pending.Push(part.SubComponents[i]);
        }
    }

    private static IEnumerable<Clash> Find(IEnumerable<Block> blocks) =>
        blocks.GroupBy(block => block.Name, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Skip(1).Any() && !group.Any(block => block.Indexed))
            .Select(group => new Clash(group.ElementAt(1).Name, group.ElementAt(1).Line,
                !group.Any(block => block.MenuOrContainer)));

    internal static HashSet<string>? ForRuntime(FormDefinition form, ComponentInstance root)
    {
        if (root.GetPropertyOrDefault(LoadedOmissions) is not { Count: > 0 } candidates)
            return null;

        // A rename, removal or Index edit can repair the saved collision before the next run.
        var controls = form.Components.Where(component => component != root
            && component.GetPropertyOrDefault(VBProperties.NameProperty) is not null);
        var modeled = controls.Select(component => new Block(component.GetPropertyOrDefault(VBProperties.NameProperty)!,
            component.IsControlArrayElement, component.BaseClass is MenuComponentClass
                || component.ContainedControls.Count > 0 || component.PreservedChildSubtrees.Count > 0));
        var carried = form.Components.SelectMany(component => component.PreservedChildSubtrees)
            .Select(block => block.Text).Distinct()
            .ToDictionary(text => text, text => new VbFrmFormatDeserializer().Deserialize(text).Item1);

        // Visit each carried placement. Identical text can occur in more than one container.
        var carriedParts = form.Components.SelectMany(component => component.PreservedChildSubtrees)
            .SelectMany(block => Blocks(carried[block.Text]));
        return Find(modeled.Concat(carriedParts).Where(block => candidates.Contains(block.Name)))
            .Where(clash => clash.OmitAtRuntime).Select(clash => clash.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }
}
