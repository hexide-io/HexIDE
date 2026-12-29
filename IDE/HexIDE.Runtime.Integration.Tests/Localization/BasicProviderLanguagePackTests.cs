using System.Text.Json;
using Avalonia.Platform;

namespace HexIDE.Runtime.Integration.Tests.Localization;

public class BasicProviderLanguagePackTests
{
    [AvaloniaFact]
    public void Standalone_resolves_both_messages_from_its_embedded_provider_English()
    {
        using var stream = typeof(HexIDE.Standalone.App).Assembly
            .GetManifestResourceStream("HexIDE.Standalone.ErrorStrings.json");
        stream.Should().NotBeNull();
        using var pack = JsonDocument.Parse(stream!);
        var strings = pack.RootElement.GetProperty("strings");
        // The whole of the provider's English, compared with the provider's own file rather than a literal count,
        // so a key added there needs no change here. A literal did, and two PRs each adding a key failed at merge.
        strings.EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo(RuntimeEnglishKeys());
        foreach (var key in new[] { "Str.Standalone.WaylandUnavailableEnvironment", "Str.ProjectRunner.NotImplementedYet",
                     "Str.ProjectRunner.NotRunByDesign",
                     "Str.Standalone.DownloadedCodeRefused", "Str.MakeProject.FileDamaged", "Str.MakeProject.FilesApart" })
            strings.GetProperty(key).GetString().Should().NotBeNullOrWhiteSpace();
    }

    private static string[] RuntimeEnglishKeys()
    {
        using var stream = AssetLoader.Open(new Uri("avares://HexIDE.Runtime/Localization/Packs/en.json"));
        using var pack = JsonDocument.Parse(stream);
        var keys = pack.RootElement.GetProperty("strings").EnumerateObject().Select(p => p.Name).ToArray();
        keys.Should().NotBeEmpty();
        return keys;
    }
}
