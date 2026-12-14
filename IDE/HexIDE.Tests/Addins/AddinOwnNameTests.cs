using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using HexIDE.Addins;

namespace HexIDE.Tests.Addins;

// A package's entry asked for by its own name, from inside its own load context (#6392). HexIDE.* names are shared with the
// host, and the Basic provider's entry is HexIDE.Runtime, which a Release host won't carry after 3.1.6. The context answers
// from the assemblies it has already loaded before it asks its Load override, so the entry is its own answer, for any package,
// with nothing in AddinLoadContext to grant it. Measured here, so a change in that order fails this rather than the provider.
// A request from outside the context, such as an avares:// address resolved by name, isn't covered: 3.1.6c checks that.
public sealed class AddinOwnNameTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "hexide-own-name-" + Guid.NewGuid().ToString("N"));

    public AddinOwnNameTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    [Fact]
    public void A_third_party_entry_with_a_shared_name_is_its_own_answer_in_its_context()
    {
        const string name = "HexIDE.Something";
        var entry = Path.Combine(_root, name + ".dll");
        Compile(entry, name);
        var context = new AddinLoadContext(_root, new AddinManifest
        {
            Id = "com.example.something", Entry = name + ".dll", Files = [new AddinFileHash { Path = name + ".dll" }],
        });
        try
        {
            var loaded = context.LoadFromAssemblyPath(entry);

            AddinLoadContext.MustShareWithHost(name).Should().BeTrue("the name is one the host's rule shares");
            context.LoadFromAssemblyName(new AssemblyName(name)).Should().BeSameAs(loaded);
        }
        finally
        {
            context.Unload();
        }
    }

    private static void Compile(string path, string assemblyName)
    {
        var source = """
            public sealed class OwnNameProbe : HexIDE.Addins.IAddin
            {
                public void Initialize(HexIDE.Addins.IHexIdeHost host) { }
                public void Dispose() { }
            }
            """;
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Append(typeof(IAddin).Assembly.Location).Distinct()
            .Select(file => MetadataReference.CreateFromFile(file));
        var result = CSharpCompilation.Create(assemblyName, [CSharpSyntaxTree.ParseText(source)], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)).Emit(path);
        result.Success.Should().BeTrue(string.Join("; ", result.Diagnostics));
    }
}
