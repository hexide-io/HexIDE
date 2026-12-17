using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HexIDE.IDE;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Runtime.Serialization;

internal sealed class UserControlExpansion
{
    internal readonly record struct Limits(int PlacedHeight, int Controls, int? RereadCopyControls = null);

    // A copy includes its root and every control it holds. Its own budget counts only what project UserControls expand.
    internal readonly record struct Size(int Height, int Controls, int ExpandedControls = 0, int EditedDepth = 0, int EditedCopies = 0);

    internal enum Limit { Nesting, Expansion }

    internal readonly record struct Refusal(string Name, string Type, Limit Reason)
    {
        private (string Key, string Format) Diagnostic => Reason == Limit.Nesting
            ? ("Str.ProjectLoad.UserControlNestingLimit",
                "Control {0} ({1}) exceeds HexIDE's UserControl nesting limit of {2} levels. The expansion limit is {3:N0} controls.")
            : ("Str.ProjectLoad.UserControlExpansionLimit",
                "Control {0} ({1}) exceeds HexIDE's UserControl expansion limit of {3:N0} controls. The nesting limit is {2} levels.");

        internal string English => string.Format(CultureInfo.InvariantCulture, Diagnostic.Format, Name, Type,
            FormNesting.MaxUserControlHeight, FormNesting.MaxExpandedControls);

        internal void Log(IDeserializeErrorSink sink)
        {
            var (key, format) = Diagnostic;
            sink.LogError(key, format, Name, Type, FormNesting.MaxUserControlHeight, FormNesting.MaxExpandedControls);
        }

        internal string? Localized(IProgramHost host) => host.UserControlLimitExceeded(Name, Type, Reason == Limit.Nesting,
            FormNesting.MaxUserControlHeight, FormNesting.MaxExpandedControls);
    }

    internal sealed class RunRefusal(IReadOnlyList<(string Text, Refusal? Expansion)> diagnostics)
        : NotImplementedException(string.Join("\n", diagnostics.Select(d => d.Text).Distinct()))
    {
        internal string Localized(IProgramHost host) =>
            string.Join("\n", diagnostics.Select(d => d.Expansion?.Localized(host) ?? d.Text).Distinct());
    }

    private const int ControlSaturation = FormNesting.MaxExpandedControls + 1;
    private static readonly Size OverLimit = new(FormNesting.MaxUserControlHeight + 1, ControlSaturation, ControlSaturation);
    private readonly Dictionary<FormDefinition, Size> measured = new(ReferenceEqualityComparer.Instance);

    internal static Limits DefaultLimits(string rootType) => new(
        rootType == "VB.UserControl" ? FormNesting.MaxUserControlHeight - 1 : FormNesting.MaxUserControlHeight,
        FormNesting.MaxExpandedControls);

    internal static Limits LimitsForReread(ProjectDefinition project, FormDefinition edited)
    {
        // Model the edited definition as a slot. Each ancestor has a fixed cost plus one copy of the new
        // expansion per slot. A definition's replacement is applied in place, including in already-loaded forms.
        var expansion = new UserControlExpansion();
        expansion.measured.Add(edited, new Size(0, 0, EditedDepth: 1, EditedCopies: 1));
        var limits = DefaultLimits("VB.UserControl");
        foreach (var module in project.Modules)
            if (module.Kind == ModuleKind.UserControl && module.FormPart is { } definition && !ReferenceEquals(definition, edited))
                Constrain(definition, FormNesting.MaxUserControlHeight);
        foreach (var form in project.Forms)
            Constrain(form, FormNesting.MaxUserControlHeight + 1);
        return limits;

        void Constrain(FormDefinition definition, int maxHeight)
        {
            var size = expansion.Measure(definition);
            if (size.EditedCopies == 0)
                return;
            // The ancestor spends its budget on expansions. Each slot is charged for the entire edited copy.
            var available = (FormNesting.MaxExpandedControls - size.ExpandedControls) / size.EditedCopies;
            limits = new Limits(Math.Min(limits.PlacedHeight, maxHeight - size.EditedDepth),
                limits.Controls, Math.Min(limits.RereadCopyControls ?? ControlSaturation, available));
        }
    }

    internal Size Measure(UserControlComponentClass control) => Measure(control.Definition);

    internal Refusal? FirstOverLimitPlacement(FormDefinition definition, IReadOnlyList<ComponentInstance>? placements = null)
    {
        var limits = DefaultLimits(definition.RootVBTypeName);
        var remaining = limits.Controls;
        foreach (var placement in placements ?? definition.Components)
        {
            if (placement.BaseClass is not UserControlComponentClass control)
                continue;
            var size = Measure(control);
            var name = placement.GetPropertyOrDefault(VBProperties.NameProperty) ?? "";
            if (size.Height > limits.PlacedHeight)
                return new Refusal(name, control.VBTypeName, Limit.Nesting);
            if (size.Controls > remaining)
                return new Refusal(name, control.VBTypeName, Limit.Expansion);
            remaining -= size.Controls;
        }
        return null;
    }

    private Size Measure(FormDefinition root)
    {
        if (measured.TryGetValue(root, out var size))
            return size;

        // Walk definitions once, from the leaves up. A reread can see an edited model.
        var active = new HashSet<FormDefinition>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<(FormDefinition Definition, bool Summarize)>();
        pending.Push((root, false));
        while (pending.TryPop(out var item))
        {
            var (definition, summarize) = item;
            if (measured.ContainsKey(definition))
                continue;
            if (summarize)
            {
                measured.Add(definition, SumChildren(definition));
                active.Remove(definition);
            }
            else if (active.Add(definition))
            {
                pending.Push((definition, true));
                foreach (var component in definition.Components)
                    if (component.BaseClass is UserControlComponentClass child && !measured.ContainsKey(child.Definition))
                        pending.Push((child.Definition, false));
            }
        }
        return measured[root];
    }

    private Size SumChildren(FormDefinition definition)
    {
        var height = 1;
        var localControls = 0;
        var expandedControls = 0;
        var editedDepth = 0;
        var editedCopies = 0;
        foreach (var component in definition.Components)
        {
            localControls = AddControls(localControls, component.GetPropertyOrDefault(FormDeserializer.CarriedRuntimeControlCountProperty));
            if (component.BaseClass is not UserControlComponentClass child)
            {
                localControls = AddControls(localControls, 1);
                continue;
            }
            if (!measured.TryGetValue(child.Definition, out var size))
                return OverLimit; // The child is already on the current path.
            height = Math.Min(OverLimit.Height, Math.Max(height, size.Height + 1));
            expandedControls = AddControls(expandedControls, size.Controls);
            if (size.EditedCopies > 0)
            {
                editedDepth = Math.Min(OverLimit.Height, Math.Max(editedDepth, size.EditedDepth + 1));
                editedCopies = AddControls(editedCopies, size.EditedCopies);
            }
        }
        return new Size(height, AddControls(localControls, expandedControls), expandedControls, editedDepth, editedCopies);
    }

    internal static int AddControls(int count, int added) => Math.Min(ControlSaturation, count + added);
}
