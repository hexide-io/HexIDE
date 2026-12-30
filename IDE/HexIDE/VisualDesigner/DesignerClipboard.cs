using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.VisualDesigner;

internal static class DesignerClipboard
{
    /// <summary>
    /// A copied control and its contents.
    /// </summary>
    /// <param name="Name">Its name when it was copied, which a paste keeps where it can (<see cref="PastedNames"/>).</param>
    /// <param name="Index">Its Index, for an element of a control array.</param>
    /// <param name="Origin">
    /// The control's position in twips relative to its source container, using the smaller endpoints for a Line (#1480).
    /// Only the roots of the copied selection contribute to the paste origin.
    /// </param>
    /// <param name="LineTwipsPerUnit">The source container's scale for a top-level Line, when supported.</param>
    /// <param name="UnknownProperties">
    /// Its properties HexIDE does not model, with the companion records they cite. Not in <paramref name="Properties"/>,
    /// which is only what the property bag holds, so a paste used to leave them behind (#1453).
    /// </param>
    /// <param name="PreservedChildren">
    /// The controls inside it HexIDE does not model, kept as the text they were read as with the records they cite. They
    /// are no <see cref="ComponentInstance"/>, so <paramref name="Children"/> cannot hold them (#1453).
    /// </param>
    internal record ClipboardEntry(
        IComponentClass BaseClass,
        string? Name,
        int? Index,
        IReadOnlyDictionary<PropertyClass, object?> Properties,
        Point? Origin,
        (double X, double Y)? LineTwipsPerUnit,
        IReadOnlyList<ClipboardEntry> Children,
        IReadOnlyList<ComponentInstance.UnknownRawProperty> UnknownProperties,
        IReadOnlyList<ComponentInstance.PreservedSubtree> PreservedChildren);

    private static IReadOnlyList<ClipboardEntry>? _contents;
    private static IReadOnlyList<WeakReference<ComponentInstance>> _sources = [];
    private static WeakReference<ProjectDefinition>? _sourceProject;

    public static IReadOnlyList<ClipboardEntry>? Contents => _contents;

    // A name can be shared by several members of a control array, or reused by a pasted cut.
    public static bool WasCopiedFrom(ComponentInstance instance) =>
        _sources.Any(source => source.TryGetTarget(out var original) && ReferenceEquals(original, instance));

    /// <summary>
    /// The <c>Object =</c> lines of the form the contents came from: the libraries its controls are declared from. A
    /// control HexIDE does not model names its class, not the OCX that holds it, so a paste that carries it brings the
    /// source form's missing declarations as written (#1458).
    /// </summary>
    public static IReadOnlyList<string> SourceDeclarations { get; private set; } = [];

    public static bool IsFromProject(ProjectDefinition project) =>
        _sourceProject is not null && _sourceProject.TryGetTarget(out var source) && ReferenceEquals(source, project);

    /// <summary>
    /// Why <paramref name="control"/> can't be copied, or null where it can: a save would lose one of its texts, which the reader of its form has
    /// noted (#6731). A form it's pasted into couldn't be saved any more, for a control that nobody may think of.
    /// </summary>
    internal static string? WhyNotCopied(ComponentInstance control) =>
        control.GetAllSetProperties().FirstOrDefault(property => property.Key.Name == "(LostText)").Value is not string text ? null
            : $"{control.GetPropertyOrDefault(VBProperties.NameProperty)} can't be copied: HexIDE can't read its {text} from the .frx file yet (#6731).";

    public static void Set(IEnumerable<ComponentInstanceViewModel> components, bool isCut = false)
    {
        var selection = components.ToList();
        var selected = new HashSet<ComponentInstance>(selection.Select(v => v.Instance));

        // Only the roots of the selection are captured at top level; a selected control inside a selected
        // container arrives as part of that container's subtree instead, so it is not copied twice.
        bool IsRoot(ComponentInstanceViewModel vm)
        {
            for (var container = vm.Instance.Container; container is not null; container = container.Container)
                if (selected.Contains(container))
                    return false;
            return true;
        }

        _contents = selection.Where(IsRoot).Select(vm => Capture(vm, topLevel: true)).ToList();
        _sources = isCut ? [] : selection.Select(vm => new WeakReference<ComponentInstance>(vm.Instance)).ToList();
        var form = selection.FirstOrDefault()?.Owner.FormDefinition;
        _sourceProject = form is null ? null : new WeakReference<ProjectDefinition>(form.Owner);
        SourceDeclarations = form is not null
            ? form.HeaderLines.Where(line => ObjectReference.TryParse(line, out _)).ToList()
            : [];
    }

    private static ClipboardEntry Capture(ComponentInstanceViewModel vm, bool topLevel = false)
    {
        var children = new List<ClipboardEntry>();
        foreach (var child in vm.Instance.ContainedControls)
            if (WhyNotCopied(child) is null && vm.Owner.TryGetViewModel(child, out var childVm))
                children.Add(Capture(childVm));

        var instance = vm.Instance;
        Point? origin = null;
        (double X, double Y)? lineUnits = null;
        if (topLevel && vm.IsLine)
        {
            (double X, double Y) units = (1, 1);
            if (vm.Owner.FormDefinition is not { } form || DesignerClassCalls.LineTwipsPerUnit(form, instance, out units))
            {
                lineUnits = units;
                origin = new Point(
                    Math.Min(instance.GetPropertyOrDefault(VBProperties.X1Property),
                        instance.GetPropertyOrDefault(VBProperties.X2Property)) * units.X,
                    Math.Min(instance.GetPropertyOrDefault(VBProperties.Y1Property),
                        instance.GetPropertyOrDefault(VBProperties.Y2Property)) * units.Y);
            }
        }
        else if (topLevel && instance.BaseClass.Properties.Contains(VBProperties.LeftProperty)
                          && instance.BaseClass.Properties.Contains(VBProperties.TopProperty))
        {
            origin = new Point(vm.RelativeLeft * VBScaleModeExtensions.PixelToTwips,
                vm.RelativeTop * VBScaleModeExtensions.PixelToTwips);
        }

        // A property snapshot rather than the instance: the copy is rebuilt from fresh instances at paste
        // time, which is also what stops a pasted container being handed the original's children by
        // reference.
        return new ClipboardEntry(
            instance.BaseClass,
            instance.GetPropertyOrDefault(VBProperties.NameProperty),
            PropertyText.ArrayIndexOf(instance),
            instance.GetAllSetProperties(),
            origin,
            lineUnits,
            children,
            [.. vm.Instance.UnknownRawProperties],
            [.. vm.Instance.PreservedChildSubtrees]);
    }

    public static void Clear()
    {
        _contents = null;
        _sources = [];
        _sourceProject = null;
        SourceDeclarations = [];
    }
}
