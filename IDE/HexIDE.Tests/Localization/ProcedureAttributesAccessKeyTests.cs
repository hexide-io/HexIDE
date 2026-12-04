using System.Text.RegularExpressions;
using AwesomeAssertions.Execution;
using HexIDE.Localization;

namespace HexIDE.Tests.Localization;

public class ProcedureAttributesAccessKeyTests
{
    private static readonly string[] Captions =
        ["Name", "Description", "HelpContextId", "Advanced", "ProcedureId", "PropertyPage", "PropertyCategory",
            "Hide", "UiDefault", "Apply"];
    private static readonly string[] BindingCaptions =
        ["DontShow", "DataBound", "DataField", "DataBindings", "CanPropertyChange", "UpdateImmediately"];

    private static string KeyOf(string caption) =>
        Regex.Match(caption, @"(?<!_)_(\p{L})").Groups[1].Value.ToUpperInvariant();

    private static string[] Keys(IReadOnlyDictionary<string, string> strings) =>
        Captions.Select(caption => KeyOf(strings["Str.Dialog.ProcedureAttributes." + caption])).ToArray();

    // VB6 SP6 captions measured with WM_GETTEXT (https://github.com/hexide-io/HexIDE/pull/6083).
    [Theory]
    [InlineData("en")]
    [InlineData("ja")]
    [InlineData("zh-Hans")]
    [InlineData("zh-Hant")]
    public void CaptionsUseTheMeasuredKeys(string id) =>
        Keys(InTreeLanguagePacks.Merged(id)).Should().Equal("N", "D", "C", "V", "I", "B", "G", "M", "U", "A");

    // The Data Binding and Don't show captions were read with the same WM_GETTEXT probe (#6083).
    [Theory]
    [InlineData("en")]
    [InlineData("ja")]
    [InlineData("zh-Hans")]
    [InlineData("zh-Hant")]
    public void BindingCaptionsUseTheMeasuredKeys(string id)
    {
        var strings = InTreeLanguagePacks.Merged(id);
        BindingKeys(strings).Should().Equal("S", "T", "F", "W", "P", "E");
        KeyOf(strings["Str.Dialog.ProcedureAttributes.DataBinding"]).Should().BeEmpty();
    }

    private static IEnumerable<string> BindingKeys(IReadOnlyDictionary<string, string> strings) =>
        BindingCaptions.Select(caption => KeyOf(strings.GetValueOrDefault("Str.Dialog.ProcedureAttributes." + caption, "")));

    [Fact]
    public void CaptionKeysAreUniqueInEveryShippedPackAndRegion()
    {
        using var scope = new AssertionScope();
        var english = InTreeLanguagePacks.Merged("en");
        foreach (var pack in LanguageManifest.Packs)
        {
            var neutral = Overlay(english, pack.Id);
            CheckKeys(pack.Id, neutral);
            if (LanguageManifest.Regions.TryGetValue(pack.Id, out var regions))
                foreach (var region in regions)
                    CheckKeys(region.Id, Overlay(neutral, region.Id));
        }
    }

    private static Dictionary<string, string> Overlay(Dictionary<string, string> parent, string id)
    {
        var strings = new Dictionary<string, string>(parent);
        foreach (var pair in InTreeLanguagePacks.Merged(id))
            strings[pair.Key] = pair.Value;
        return strings;
    }

    private static void CheckKeys(string id, Dictionary<string, string> strings)
    {
        var keys = Keys(strings).Concat(BindingKeys(strings)).ToArray();
        keys.Where(key => key.Length > 0).Should().OnlyHaveUniqueItems(id);
        if (keys.Any(key => key.Length > 0))
            KeyOf(strings["Str.Dialog.ProcedureAttributes.Advanced"]).Should().NotBeEmpty(id);
    }
}
