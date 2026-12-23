using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.Loader;
using HexIDE.Addins;

namespace HexIDE.Looks;

/// <summary>
/// Whether a look's code was built against a version of the UI framework this IDE can run it on (#7491). One built against another
/// major version, or a newer one, can call what isn't there, and does it while drawing, where the process ends with no error to
/// catch: that's what an Avalonia 11 build of the border theme did to every option button.
/// </summary>
internal static class LookCompatibility
{
    /// <summary>Why the look in <paramref name="assembly"/> can't run here, or null when it can.</summary>
    internal static string? Refusal(Assembly assembly)
    {
        // Every assembly its package ships, since the look's templates can hold another's controls. One HexIDE composes ships none.
        if (AssemblyLoadContext.GetLoadContext(assembly) is AddinLoadContext package)
            return CarriedCopy(package.Shipped.Keys) ?? package.Shipped
                .Select(shipped => Refusal(shipped.Key, References(shipped.Value), HostVersion)).FirstOrDefault(reason => reason is not null);
        return Refusal(assembly.GetName().Name!, assembly.GetReferencedAssemblies(), HostVersion);
    }

    /// <summary>
    /// Refuses a package that ships its own copy of a UI theme package the IDE shares. It would load as a second assembly of the
    /// same name, whose <c>avares://</c> addresses and types are the core's to look at and not the core's.
    /// </summary>
    internal static string? CarriedCopy(IEnumerable<string> shipped) =>
        shipped.FirstOrDefault(IsClassic) is { } copy ? $"its package carries its own copy of {copy}" : null;

    /// <summary>
    /// Refuses a reference to a UI framework assembly of another major version than the IDE's, or a newer one, or one the IDE
    /// doesn't have. An older one of the same major version runs: the core's own border theme is built against 12.0 and runs on 12.1.
    /// </summary>
    internal static string? Refusal(string name, IEnumerable<AssemblyName> references, Func<string, Version?> host)
    {
        foreach (var reference in references)
        {
            if (reference is not { Name: { } wanted, Version: { } built } || !(IsClassic(wanted) || wanted.StartsWith("Avalonia", StringComparison.OrdinalIgnoreCase)))
                continue;
            if (host(wanted) is not { } running)
                return $"{name} needs {wanted}, which this HexIDE doesn't have";
            if (built.Major != running.Major || built > running)
                return $"{name} was built for {wanted} {built}, and this HexIDE runs {running}";
        }
        return null;
    }

    private static bool IsClassic(string name) => name.StartsWith("Classic.", StringComparison.OrdinalIgnoreCase);

    private static Version? HostVersion(string name)
    {
        try { return AssemblyLoadContext.Default.LoadFromAssemblyName(new AssemblyName(name)).GetName().Version; }
        catch (Exception ex) when (ex is FileNotFoundException or FileLoadException or BadImageFormatException) { return null; }
    }

    // Read from the file: loading an assembly to ask would run what it's asking about.
    private static List<AssemblyName> References(string path)
    {
        using var file = new PEReader(File.OpenRead(path));
        if (!file.HasMetadata)
            return [];
        var metadata = file.GetMetadataReader();
        return metadata.AssemblyReferences.Select(handle => metadata.GetAssemblyReference(handle))
            .Select(reference => new AssemblyName(metadata.GetString(reference.Name)) { Version = reference.Version }).ToList();
    }
}
