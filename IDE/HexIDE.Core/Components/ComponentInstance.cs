using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using static HexIDE.Runtime.Components.VBProperties;

namespace HexIDE.Runtime.Components;

public partial class ComponentInstance
{
    public IComponentClass BaseClass { get; }

    /// <summary>
    /// The type name its form's file gives it, unless it's from a library that spells it otherwise: the class's
    /// <see cref="IComponentClass.VBTypeName"/>, as the class first answered (#5609).
    /// </summary>
    public string VBTypeName => BaseClass.PinnedTypeName();

    public event Action<ComponentInstance, PropertyClass, object?, object?> OnComponentPropertyChanging = delegate { };
    public event Action<ComponentInstance, PropertyClass> OnComponentPropertyChanged = delegate { };

    private Dictionary<PropertyClass, object?> properties { get; } = new();

    /// <summary>
    /// Properties HexIDE does not model, preserved verbatim for round-trip fidelity — each with the name
    /// it was read under, because VB6 writes a component's properties in alphabetical order and a
    /// preserved property has to take its place in that order like any other.
    ///
    /// Grouped rather than flat: a <c>BeginProperty</c> block HexIDE does not understand is several lines
    /// under one name, and they have to move together.
    /// </summary>
    public List<UnknownRawProperty> UnknownRawProperties { get; } = [];

    // A design-time Index is carried raw until #4284 makes it a property; that change updates this one line.
    public bool IsControlArrayElement => UnknownRawProperties.Any(p => p.Name.Equals("Index", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The preserved lines in document order — the flat view, which is what every reader outside the
    /// writer has ever wanted. Derived, so there is no second copy to keep in step.
    /// </summary>
    public IReadOnlyList<string> UnknownRawPropertyLines =>
        UnknownRawProperties.SelectMany(p => p.Lines).ToList();

    public ComponentInstance(IComponentClass baseClass, string name)
    {
        BaseClass = baseClass;
        SetProperty(NameProperty, name);
    }

    private readonly List<ComponentInstance> containedControls = [];

    /// <summary>
    /// The component this one is drawn inside, or null when it sits directly on the designer root.
    ///
    /// Deliberately a typed member rather than an entry in the property bag. <see cref="GetAllSetProperties"/>
    /// is a shallow copy and the designer clipboard replays every entry it returns through
    /// <see cref="SetUntypedProperty"/>, so a containment list kept there would hand a pasted container the
    /// *original's* children. It is not on <see cref="IComponentClass.Properties"/> either, or the writer's
    /// property loop and the Properties window would both try to render it.
    /// </summary>
    public ComponentInstance? Container { get; private set; }

    /// <summary>
    /// The components drawn inside this one, in document order.
    ///
    /// The order is load-bearing twice over: it is the z-order, and it is the order the writer emits nested
    /// <c>Begin</c> blocks in. Menus are NOT in here — a menu is not drawn inside anything, and its tree
    /// lives on <c>MenuComponentClass.SubItemsProperty</c>; the serializer bridges the two with one
    /// children-of helper rather than by merging the mechanisms.
    /// </summary>
    public IReadOnlyList<ComponentInstance> ContainedControls => containedControls;

    /// <summary>
    /// The one way to change containment. Maintains both directions at once, so the back-pointer and the
    /// child list can never disagree — a drift there makes the writer emit a control twice or not at all.
    ///
    /// Enforces one container per component (attaching detaches from the previous one) and refuses a cycle,
    /// neither of which the writer's recursion guards against on its own.
    /// </summary>
    /// <param name="container">The new container, or null to detach.</param>
    /// <param name="index">Where among the container's existing contents to insert; negative appends.</param>
    public void SetContainer(ComponentInstance? container, int index = -1)
    {
        for (var ancestor = container; ancestor is not null; ancestor = ancestor.Container)
        {
            if (ReferenceEquals(ancestor, this))
                throw new InvalidOperationException(
                    $"'{GetPropertyOrDefault(NameProperty)}' cannot be placed inside itself or its own contents.");
        }

        Container?.containedControls.Remove(this);
        Container = container;

        if (container is null)
            return;

        if (index < 0 || index >= container.containedControls.Count)
            container.containedControls.Add(this);
        else
            container.containedControls.Insert(index, this);
    }

    /// <summary>
    /// A <c>Begin</c> block for a control class HexIDE does not model, preserved verbatim, together with
    /// the two positions it held.
    ///
    /// <paramref name="Ordinal"/> is its place among its container's children, which is what lets the
    /// writer interleave it back among the modelled siblings instead of dumping every preserved block at
    /// the end of the form.
    ///
    /// <paramref name="DocumentOrder"/> is its place in the file as a whole. The two differ, and only this
    /// one can reconstruct the flat view: aggregating per container walks containers in turn, so a block
    /// read from inside a Frame would come back *after* a form-level block that followed the Frame in the
    /// file.
    ///
    /// <paramref name="Records"/> holds the companion records its lines cite, keyed by the offset each line cites,
    /// so a save can put them back and rewrite those citations to wherever they land (#60).
    /// </summary>
    public readonly record struct PreservedSubtree(
        int Ordinal, int DocumentOrder, string Text, IReadOnlyDictionary<int, byte[]>? Records = null);

    /// <summary>
    /// A property HexIDE does not model, kept exactly as it was read, under the name it was read as.
    ///
    /// <paramref name="Lines"/> is more than one line whenever the property was a <c>BeginProperty</c>
    /// block; the lines carry their own indentation, because that is the indentation the file had.
    /// <paramref name="Records"/> is as on <see cref="PreservedSubtree"/>: the companion records the lines cite.
    /// </summary>
    public readonly record struct UnknownRawProperty(
        string Name, IReadOnlyList<string> Lines, IReadOnlyDictionary<int, byte[]>? Records = null)
    {
        // An edited scalar uses the serializer’s normal property columns at its current nesting depth.
        public string? EditedValue { get; init; }
    }

    private readonly List<PreservedSubtree> preservedChildSubtrees = [];

    /// <summary>
    /// Unmodelled child blocks read from inside this component, in ordinal order.
    ///
    /// Held on the container rather than on the form because an unmodelled control inside a Frame that is
    /// re-emitted at form level has been silently re-parented — it keeps its frame-relative coordinates and
    /// lands somewhere else entirely. Modelling a control type used to be what lost its children; this is
    /// the half of that inversion that applies to the ones still unmodelled.
    /// </summary>
    public IReadOnlyList<PreservedSubtree> PreservedChildSubtrees => preservedChildSubtrees;

    public void AddPreservedChildSubtree(
        int ordinal, int documentOrder, string text, IReadOnlyDictionary<int, byte[]>? records = null)
        => preservedChildSubtrees.Add(new PreservedSubtree(ordinal, documentOrder, text, records));

    /// <summary>Replaces a carried block's text while retaining its place and companion records.</summary>
    public void SetPreservedChildText(int index, string text)
        => preservedChildSubtrees[index] = preservedChildSubtrees[index] with { Text = text };

    /// <summary>
    /// Gives each carried block a new place among this component's children, in the order they are held, when the designer
    /// has moved a control past one (#1498). The blocks themselves are not touched.
    /// </summary>
    public void SetPreservedChildOrdinals(IReadOnlyList<int> ordinals)
    {
        if (ordinals.Count != preservedChildSubtrees.Count)
            throw new ArgumentException(
                $"{ordinals.Count} ordinals for {preservedChildSubtrees.Count} carried blocks.", nameof(ordinals));
        for (var i = 0; i < ordinals.Count; i++)
            preservedChildSubtrees[i] = preservedChildSubtrees[i] with { Ordinal = ordinals[i] };
    }

    public ComponentInstance SetProperty<T>(PropertyClass<T> propertyClass, T? value)
    {
        if (ReferenceEquals(propertyClass, DesignIndexProperty))
        {
            SetUntypedProperty(propertyClass, value);
            return this;
        }
        var oldValue = properties.GetValueOrDefault(propertyClass, UnsetValue.Instance);
        OnComponentPropertyChanging?.Invoke(this, propertyClass, oldValue, value);
        properties[propertyClass] = value;
        OnComponentPropertyChanged?.Invoke(this, propertyClass);
        return this;
    }

    public void SetUntypedProperty(PropertyClass propertyClass, object? untypedValue)
    {
        if (ReferenceEquals(propertyClass, DesignIndexProperty))
        {
            var text = untypedValue as string ?? "";
            if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var index))
                text = index.ToString(CultureInfo.InvariantCulture);
            var before = GetBoxedPropertyOrDefault(propertyClass);
            OnComponentPropertyChanging(this, propertyClass, before, text);
            UnknownRawProperties.RemoveAll(p => p.Name.Equals("Index", StringComparison.OrdinalIgnoreCase));
            if (text.Length > 0)
                UnknownRawProperties.Add(new UnknownRawProperty("Index", ["Index = " + text]) { EditedValue = text });
            OnComponentPropertyChanged(this, propertyClass);
            return;
        }
        if (untypedValue == null || propertyClass.PropertyType.IsInstanceOfType(untypedValue))
        {
            if (ReferenceEquals(propertyClass, NameProperty) &&
                string.IsNullOrEmpty(untypedValue as string))
                throw new InvalidOperationException("Name can't be empty");
            var oldValue = properties.GetValueOrDefault(propertyClass, UnsetValue.Instance);
            OnComponentPropertyChanging?.Invoke(this, propertyClass, oldValue, untypedValue);
            properties[propertyClass] = untypedValue;
            OnComponentPropertyChanged?.Invoke(this, propertyClass);
        }
    }

    public object? GetBoxedPropertyOrDefault(PropertyClass property)
    {
        if (property == DesignIndexProperty)
            return PropertyText.DesignIndexText(this);
        if (properties.TryGetValue(property, out var result))
        {
            return result;
        }

        return property.BoxedDefaultValue(BaseClass);
    }

    /// <summary>
    /// What <paramref name="property"/> is set to, or <see cref="UnsetValue"/> when nothing has set it and it answers with its
    /// class's default. An Undo needs to know which: a default put back as a value is written to the form, where there was no
    /// line, and one that is null can't be written at all (#8541).
    /// </summary>
    internal object? GetBoxedPropertyOrUnset(PropertyClass property) =>
        ReferenceEquals(property, DesignIndexProperty)
            ? GetBoxedPropertyOrDefault(property)
            : properties.GetValueOrDefault(property, UnsetValue.Instance);

    /// <summary>Puts back what <see cref="GetBoxedPropertyOrUnset"/> answered: that value, or not set.</summary>
    internal void RestoreProperty(PropertyClass property, object? held)
    {
        if (held is not UnsetValue)
        {
            SetUntypedProperty(property, held);
            return;
        }
        if (!properties.TryGetValue(property, out var oldValue))
            return;
        OnComponentPropertyChanging?.Invoke(this, property, oldValue, property.BoxedDefaultValue(BaseClass));
        properties.Remove(property);
        OnComponentPropertyChanged?.Invoke(this, property);
    }

    public T? GetPropertyOrDefault<T>(PropertyClass<T> property)
    {
        if (TryGetProperty<T>(property, out var result))
            return result;
        return property.DefaultValue(BaseClass);
    }

    public bool TryGetProperty<T>(PropertyClass<T> property, out T value)
    {
        if (ReferenceEquals(property, DesignIndexProperty) && GetBoxedPropertyOrDefault(property) is T index)
        {
            value = index;
            return true;
        }
        if (properties.TryGetValue(property, out var result))
        {
            if (result == null)
            {
                value = default!;
                return true;
            }

            if (result is T t)
            {
                value = t;
                return true;
            }
        }

        value = default!;
        return false;
    }

    public bool TryGetBoxedProperty(PropertyClass property, out object? value)
    {
        if (properties.TryGetValue(property, out var result))
        {
            value = result;
            return true;
        }

        value = default!;
        return false;
    }

    public IReadOnlyDictionary<PropertyClass, object?> GetAllSetProperties()
        => new Dictionary<PropertyClass, object?>(properties);

    public int this[PropertyClass<int> property] => GetPropertyOrDefault(property);
    public double this[PropertyClass<double> property] => GetPropertyOrDefault(property);
    public string? this[PropertyClass<string> property] => GetPropertyOrDefault(property);
}
