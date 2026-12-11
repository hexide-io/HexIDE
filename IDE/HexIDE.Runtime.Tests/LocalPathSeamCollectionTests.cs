using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace HexIDE.Runtime.Tests;

public class LocalPathSeamCollectionTests
{
    [Fact]
    public void LocalPath_seam_switchers_share_a_nonparallel_collection()
    {
        var files = Directory.EnumerateFiles(SourceDirectory(), "*.cs", SearchOption.AllDirectories)
            .Where(file => Path.GetFileName(file) != nameof(LocalPathSeamCollectionTests) + ".cs")
            .Where(file => Regex.IsMatch(File.ReadAllText(file),
                @"\bLocalPath\s*\.\s*(?:Attributes|DriveTypeOf)\s*(?:[+-]|\?\?)?=(?!=|>)"))
            .ToArray();
        files.Should().NotBeEmpty("the guard must find the process-wide LocalPath seam switchers (#6768)");

        var testClasses = typeof(LocalPathSeamCollectionTests).Assembly.GetTypes()
            .Where(type => type.GetMethods().Any(method => method.GetCustomAttributes<FactAttribute>().Any()))
            .ToArray();
        foreach (var file in files)
        {
            var source = File.ReadAllText(file);
            var classes = testClasses.Where(type => Regex.IsMatch(source, @"\bclass\s+" + type.Name + @"\b")).ToArray();
            classes.Should().NotBeEmpty("{0} assigns a LocalPath seam and must have a test class", file);
            foreach (var testClass in classes)
            {
                var collection = testClass.GetCustomAttributes().OfType<Xunit.v3.ICollectionAttribute>().SingleOrDefault();
                collection.Should().NotBeNull("{0} swaps process-wide LocalPath seams (#6768)", testClass.Name);
                collection.Type.Should().Be(typeof(LocalPathSeamCollection),
                    "{0} swaps process-wide LocalPath seams (#6768)", testClass.Name);
            }
        }

        var definition = typeof(LocalPathSeamCollection).GetCustomAttribute<CollectionDefinitionAttribute>();
        definition.Should().NotBeNull();
        definition.DisableParallelization.Should().BeTrue(
            "LocalPathSeamCollection isolates process-wide LocalPath seams (#6768)");
    }

    // Follow UnavailableTestGuardTests to locate the suite's sources.
    private static string SourceDirectory([CallerFilePath] string source = "") => Path.GetDirectoryName(source)!;
}

// Classes in this collection swap process-wide LocalPath seams (#6768).
[CollectionDefinition(DisableParallelization = true)]
public sealed class LocalPathSeamCollection;
