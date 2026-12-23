using System.Runtime.CompilerServices;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Runtime.Components;

/// <summary>
/// A control library's identity, as it first answered (#7735). An add-in's library can answer one way while its registration
/// is checked (<c>ComponentRegistry.RegisterLibrary</c>) and another way afterwards, or throw. So the check and everything
/// after it read the answers here, never the library's own members, and what goes into a user's file is built from them.
/// </summary>
/// <param name="Name">The library's name, which qualifies its controls' type names.</param>
/// <param name="Guid">Its type library's GUID, with braces.</param>
/// <param name="Version">Its type library's version.</param>
/// <param name="File">The control file.</param>
/// <param name="Description">What the Components dialog lists it as.</param>
internal sealed record PinnedControlLibrary(string Name, string Guid, string Version, string File, string Description)
{
    /// <summary>The <c>.vbp</c> line that references the library, as VB6's Save Project writes it (measured, #1103).</summary>
    public string ProjectLine => $"Object={Guid}#{Version}#0; {File}";

    /// <summary>The form header line that declares the library, as VB6's designer writes it when one is placed (#1082).</summary>
    public string FormLine => $"Object = \"{Guid}#{Version}#0\"; \"{File}\"";

    /// <summary>A control's type name in this library: <c>MSComctlLib.ProgressBar</c>.</summary>
    public string TypeName(string className) => $"{Name}.{className}";

    /// <summary>Whether <paramref name="reference"/> names this library, whatever version it asks for.</summary>
    public bool IsNamedIn(ObjectReference reference) => reference.Names(Guid);

    /// <summary>Whether <paramref name="reference"/> names this library at its own version: GUID and version both match.</summary>
    public bool IsNamedIn(VbReference reference) =>
        Guid.Equals(reference.Guid, StringComparison.OrdinalIgnoreCase) && Version == reference.Version;
}

/// <summary>Reads a control library's <see cref="PinnedControlLibrary"/>.</summary>
internal static class PinnedControlLibraries
{
    // By instance, as registrations are held, and for as long as the library is.
    private static readonly ConditionalWeakTable<IControlLibrary, PinnedControlLibrary> Held = new();

    // A library that throws is asked again next time. A registered one has answered already. A null is an add-in's to give,
    // whatever the interface says, and is held as no text, which no registration takes.
    public static PinnedControlLibrary Pinned(this IControlLibrary library) =>
        Held.GetValue(library, static asked =>
            new PinnedControlLibrary(asked.Name ?? "", asked.Guid ?? "", asked.Version ?? "", asked.File ?? "", asked.Description ?? ""));
}
