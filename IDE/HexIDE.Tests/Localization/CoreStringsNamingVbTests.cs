using System.Text.RegularExpressions;

namespace HexIDE.Tests.Localization;

public class CoreStringsNamingVbTests
{
    private static readonly Regex VbName = new(@"\bVB6\b|Visual Basic|\bVBA\b|\bVB\b", RegexOptions.None);

    // Measured at ef2193918. Keys leave this list as they move to the provider's pack in
    // phase 4 of the split (#6819) or take neutral wording.
    private static readonly string[] AllowedKeys =
    [
        "Str.MemberOrigin.HexIde",
        "Str.Startup.NoVb6Summary",
        "Str.CodeEditor.ViewAs.Vb6",
        "Str.CodeEditor.ViewAs.Vba32",
        "Str.CodeEditor.ViewAs.Vba64",
        "Str.ProjectConsents.Make",
        "Str.ProjectConsents.Run",
        "Str.Tool.ObjectBrowser.Vba.NoAnswer",
        "Str.Tool.ObjectBrowser.Vba.Failed",
        "Str.Dialog.UnfaithfulSave.Body.One",
        "Str.Dialog.UnfaithfulSave.Body.Many",
        "Str.Designer.NestingLimit",
        "Str.TranslationEditor.Area.Vb6Toolchain",
        "Str.Dialog.About.Tagline",
        "Str.Tool.LanguageServers.None",
        "Str.Menu.File.MakeWithVb6Format",
        "Str.Menu.File.MakeWithVb6Fallback",
        "Str.Naming.Msg.ReservedWord",
        "Str.Naming.Msg.DocumentNameTaken",
        "Str.Dialog.ProjectGroup.OtherKindRefused",
        "Str.Office.LockedMessage",
        "Str.Office.NoProject",
        "Str.Dialog.NetworkOutput.Run",
    ];

    [Fact]
    public void No_new_core_string_names_VB()
    {
        var newKeys = CoreKeysNamingVb().Except(AllowedKeys, StringComparer.Ordinal).ToArray();
        newKeys.Should().BeEmpty("a core string that names VB belongs in the provider's pack " +
            "(HexIDE.Runtime/Localization/Packs), or wants a neutral word; no language is special in the core ({0})",
            string.Join(", ", newKeys));
    }

    [Fact]
    public void The_list_only_shrinks()
    {
        var staleKeys = AllowedKeys.Except(CoreKeysNamingVb(), StringComparer.Ordinal).ToArray();
        staleKeys.Should().BeEmpty("keys that no longer name VB in the core pack must be removed from the list " +
            "so it can only shrink ({0})", string.Join(", ", staleKeys));
    }

    private static IEnumerable<string> CoreKeysNamingVb() => InTreeLanguagePacks.Read(Path.Combine(
        InTreeLanguagePacks.IdeDirectory, "HexIDE", "Localization", "Packs", "en.json"))
        .Where(pair => VbName.IsMatch(pair.Value)).Select(pair => pair.Key);
}
