using System.Runtime.CompilerServices;

namespace HexIDE.Runtime.Components;

/// <summary>
/// A component class's role and whether it's a container, as it first answered (#5748). An add-in's class can answer one way
/// while its registration is checked for a grant (<c>ComponentRegistry.Register</c>) and another way afterwards. So the check
/// and everything after it read the answers here, never the class's own properties.
/// </summary>
internal static class PinnedComponentClass
{
    private sealed record Answers(ComponentRole Role, bool IsContainer);

    // By instance, as registrations are held, and for as long as the class is.
    private static readonly ConditionalWeakTable<IComponentClass, Answers> Pinned = new();

    public static ComponentRole PinnedRole(this IComponentClass componentClass) => Of(componentClass).Role;

    public static bool PinnedIsContainer(this IComponentClass componentClass) => Of(componentClass).IsContainer;

    // A class that throws is asked again next time, and its throw reaches the caller as it did from the property.
    private static Answers Of(IComponentClass componentClass) =>
        Pinned.GetValue(componentClass, static asked => new Answers(asked.Role, asked.IsContainer));
}
