using System.IO;
using System.Text.Json;
using HexIDE.Localization;
using HexIDE.Menus;

namespace HexIDE.Tests.Automation;

/// <summary>
/// Tools → Stop Automation is the keyboard's route to Stop (#6942), so its access key must reach it in every shipped pack:
/// a letter no other Tools entry uses, in a Latin script; the English letter in parentheses, in Japanese and Chinese, as
/// those packs mark the menu; and no marker at all where the pack's other Tools entries carry none.
/// </summary>
public class StopAutomationAccessKeyTests
{
    private const string Key = "Str.Menu.Tools.StopAutomation";
    private static readonly string[] Cjk = ["ja", "zh-Hans", "zh-Hant"];
    private static readonly string[] Regions = ["en-GB", "es-MX", "fr-CA", "pt-BR"];

    public static IEnumerable<object[]> Packs() =>
        LanguageManifest.Packs.Select(p => p.Id).Concat(Regions).Select(id => new object[] { id });

    [Theory]
    [MemberData(nameof(Packs))]
    public void Its_access_key_is_free_in_the_Tools_menu(string packId)
    {
        var strings = PackStrings(packId);
        var label = strings[Key];
        label.Should().NotContain("&");
        label.Count(c => c == '_').Should().BeLessThanOrEqualTo(1, $"{packId}: {label}");
        var siblings = ToolsLabelKeys().Where(k => k != Key).Select(k => strings[k]).ToArray();
        var used = siblings.Select(AccessKey).OfType<char>().ToHashSet();

        if (Cjk.Contains(packId))
        {
            label.Should().MatchRegex(@"\(_[A-Z]\)$", $"{packId} appends the English access key");
            used.Should().NotContain(AccessKey(label)!.Value, $"{packId}: {label} must not share a key with another Tools entry");
        }
        else if (used.Count == 0)
            label.Should().NotContain("_", $"{packId}'s other Tools entries carry no access key, so this one doesn't either");
        else
        {
            AccessKey(label).Should().NotBeNull($"{packId}: {label} needs an access key to be reached from the keyboard");
            used.Should().NotContain(AccessKey(label)!.Value, $"{packId}: {label} must not share a key with another Tools entry");
        }
    }

    [Fact]
    public void The_entry_is_in_the_Tools_menu_behind_the_opt_in()
    {
        var entry = MainMenuDeclaration.Load().Single(i => i.Id == "tools").Children!.Single(i => i.Id == "tools.stopautomation");
        entry.LabelKey.Should().Be(Key);
        entry.Command.Should().Be("shell.StopAutomationCommand");
        entry.Visibility.Should().Be("{CompiledBinding IsAutomationOptedIn}");
    }

    private static string[] ToolsLabelKeys() => MainMenuDeclaration.Load().Single(i => i.Id == "tools").Children!
        .Where(child => child.LabelKey is not null && child.LabelBinding is null).Select(child => child.LabelKey!).ToArray();

    private static char? AccessKey(string label)
    {
        var index = label.IndexOf('_');
        return index >= 0 && index < label.Length - 1 ? char.ToUpperInvariant(label[index + 1]) : null;
    }

    private static Dictionary<string, string> PackStrings(string packId)
    {
        var strings = JsonSerializer.Deserialize(File.ReadAllText(Path.Combine(PacksDirectory(), packId + ".json")),
            LocalizationJsonContext.Default.LanguagePackRecord)!.Strings!;
        if (!Regions.Contains(packId)) return strings;
        var neutral = PackStrings(packId.Split('-')[0]);
        foreach (var (key, value) in strings) neutral[key] = value;
        return neutral;
    }

    private static string PacksDirectory()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var packs = Path.Combine(dir.FullName, "IDE", "HexIDE", "Localization", "Packs");
            if (Directory.Exists(packs)) return packs;
        }
        throw new DirectoryNotFoundException("Could not locate localization packs");
    }
}
