using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

namespace HexIDE.Addins;

/// <summary>
/// The assembly names the host's own HexIDE assemblies grant their internals to, which an add-in's entry may not take
/// (#7526). Assemblies here aren't strong-named, so the name is the whole of <c>InternalsVisibleTo</c>'s check: an entry
/// built as <c>HexIDE.Desktop.dll</c> would compile against Core's internals with no reflection needed.
/// </summary>
/// <remarks>
/// <para>
/// Read from the <c>HexIDE*.dll</c> files beside the host, by metadata, so an assembly that loads only later still counts;
/// and from the HexIDE assemblies already loaded, for a host whose assemblies aren't files, such as a single-file bundle.
/// Read by name from the attributes, rather than a list kept here: <c>HostFriendAssembliesTests</c> checks the result
/// against every project's <c>InternalsVisibleTo</c>.
/// </para>
/// <para>
/// It's defence in depth. An add-in runs in the IDE's process and reaches internals by reflection anyway, so this keeps
/// "internal" meaning "not add-in API" for an honest add-in, and keeps a package's names out of the host's grants.
/// </para>
/// </remarks>
internal static class HostFriendAssemblies
{
    private static readonly KeptOnceRead<IReadOnlySet<string>> BesideHost = new(() => GrantsBeside(HostDirectory()));

    /// <summary>Every name a host HexIDE assembly grants its internals to, without regard to case.</summary>
    public static IReadOnlySet<string> Names
    {
        get
        {
            var names = new HashSet<string>(BesideHost.Value, StringComparer.OrdinalIgnoreCase);
            foreach (var assembly in AssemblyLoadContext.Default.Assemblies.Where(IsHexIde))
                foreach (var grant in assembly.GetCustomAttributes<InternalsVisibleToAttribute>())
                    names.Add(SimpleName(grant.AssemblyName));
            return names;
        }
    }

    /// <summary>The names the <c>HexIDE*.dll</c> files in <paramref name="directory"/> grant their internals to.</summary>
    internal static IReadOnlySet<string> GrantsBeside(string directory)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(directory))
            return names;
        foreach (var file in Directory.EnumerateFiles(directory, "HexIDE*.dll"))
            names.UnionWith(GrantsIn(file));
        return names;
    }

    /// <summary>
    /// The names one file grants its internals to. A file that isn't a managed assembly, such as a native library, grants
    /// none; one that can't be read throws, so the package being checked is refused rather than let through.
    /// </summary>
    internal static IReadOnlyList<string> GrantsIn(string file)
    {
        using var stream = File.OpenRead(file);
        using var pe = new PEReader(stream);
        if (!pe.HasMetadata)
            return [];
        var metadata = pe.GetMetadataReader();
        if (!metadata.IsAssembly)
            return [];
        var names = new List<string>();
        foreach (var handle in metadata.GetAssemblyDefinition().GetCustomAttributes())
        {
            var attribute = metadata.GetCustomAttribute(handle);
            if (!IsInternalsVisibleTo(metadata, attribute.Constructor))
                continue;
            var value = metadata.GetBlobReader(attribute.Value);
            // A custom attribute's blob starts with the prolog 0x0001, then its one string argument.
            if (value.ReadUInt16() == 1 && value.ReadSerializedString() is { } name)
                names.Add(SimpleName(name));
        }
        return names;
    }

    private static bool IsInternalsVisibleTo(MetadataReader metadata, EntityHandle constructor)
    {
        if (constructor.Kind != HandleKind.MemberReference)
            return false;
        var parent = metadata.GetMemberReference((MemberReferenceHandle)constructor).Parent;
        if (parent.Kind != HandleKind.TypeReference)
            return false;
        var type = metadata.GetTypeReference((TypeReferenceHandle)parent);
        return metadata.StringComparer.Equals(type.Name, nameof(InternalsVisibleToAttribute))
            && metadata.StringComparer.Equals(type.Namespace, "System.Runtime.CompilerServices");
    }

    // A grant may carry ", PublicKey=…" after the name; the runtime compares the simple name.
    internal static string SimpleName(string grant) => grant.Split(',')[0].Trim();

    private static bool IsHexIde(Assembly assembly) =>
        assembly.GetName().Name is { } name
        && (name.Equals("HexIDE", StringComparison.OrdinalIgnoreCase) || name.StartsWith("HexIDE.", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// What <paramref name="read"/> gave, kept once it works. A read that throws isn't kept, as <see cref="Lazy{T}"/> would keep it:
    /// a file locked for a moment at start then refuses the add-ins checked in that moment, not every one until HexIDE closes
    /// (#7904).
    /// </summary>
    internal sealed class KeptOnceRead<T>(Func<T> read) where T : class
    {
        private T? kept;

        public T Value => kept ??= read();
    }

    // The application's own folder, where the host's assemblies are deployed.
    private static string HostDirectory() => AppContext.BaseDirectory;
}
