using Avalonia;
using Avalonia.Headless.XUnit;
using HexIDE.IDE;
using HexIDE.Keymaps;
using HexIDE.Localization;
using HexIDE.Tests.Infrastructure;
using HexIDE.Themes;

namespace HexIDE.Tests.IDE;

/// <summary>A theme, keymap or translation file that is a link is never opened, as in a profile bundle (#7804).</summary>
public sealed class UserPackFilesTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("hexide-7804-packs-").FullName;

    public static bool RunLinks => SymbolicLinks.RunTests;
    public static bool OnLinux => FollowedLinks.OnLinux;

    private string Packs => Path.Combine(_root, "packs");
    private string Target => Path.Combine(_root, "target.json");

    public UserPackFilesTests()
    {
        Directory.CreateDirectory(Packs);
        File.WriteAllText(Target, "{}");
        File.WriteAllText(Path.Combine(Packs, "xx-own.json"), "{}");
    }

    public void Dispose() => Directory.Delete(_root, true);

    [Theory(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(RunLinks))]
    [InlineData("theme")]
    [InlineData("keymap")]
    public void A_pack_that_is_a_link_is_not_offered(string kind)
    {
        File.CreateSymbolicLink(Path.Combine(Packs, "xx-linked.json"), Target);

        var offered = kind == "theme" ? new ThemeService(Packs).AvailableThemes : new KeymapService(Packs).AvailableKeymaps;

        offered.Should().Contain("xx-own").And.NotContain("xx-linked");
    }

    // Windows finds a path of up to 259 characters as it's written, and says a longer one isn't there.
    [Theory(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(RunLinks))]
    [InlineData(259)]
    [InlineData(260)]
    [InlineData(300)]
    public void Nor_is_one_whose_path_is_long(int length)
    {
        // Made long by its folders: one name can't be this long on Linux.
        var packs = Packs;
        while (length - packs.Length > 60)
            packs = Path.Combine(packs, new string('d', 40));
        Directory.CreateDirectory(packs);
        File.WriteAllText(Path.Combine(packs, "xx-own.json"), "{}");
        var link = Path.Combine(packs, new string('l', length - packs.Length - 1 - ".json".Length) + ".json");
        link.Should().HaveLength(length);
        File.CreateSymbolicLink(link, Target);

        UserPackFiles.List(packs).Should().ContainSingle().Which.Should().EndWith("xx-own.json");
        new ThemeService(packs).AvailableThemes.Should().Contain("xx-own").And.NotContain(Path.GetFileNameWithoutExtension(link));
        FluentActions.Invoking(() => UserPackFiles.OpenRead(link)).Should().Throw<IOException>().WithMessage("*is a link*");
    }

    [Theory(Skip = "The record of a followed link is Linux's", SkipUnless = nameof(OnLinux))]
    [InlineData("theme")]
    [InlineData("keymap")]
    [InlineData("translation")]
    public void Reading_a_folder_of_packs_never_follows_a_link_in_it(string kind)
    {
        var links = new FollowedLinks();
        var link = Path.Combine(Packs, "xx-linked.json");
        File.CreateSymbolicLink(link, Target);
        links.Watch(link);

        switch (kind)
        {
            case "theme": _ = new ThemeService(Packs); break;
            case "keymap": _ = new KeymapService(Packs); break;
            default: new UserTranslationsService(Packs).LoadAll(); break;
        }

        links.Followed().Should().BeEmpty();
    }

    [Fact(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(RunLinks))]
    public void A_pack_that_became_a_link_after_it_was_listed_is_not_opened()
    {
        var pack = UserPackFiles.List(Packs).Should().ContainSingle().Subject;
        using (UserPackFiles.OpenRead(pack)) { }
        File.Delete(pack);
        File.CreateSymbolicLink(pack, Target);

        FluentActions.Invoking(() => UserPackFiles.OpenRead(pack)).Should().Throw<IOException>().WithMessage("*is a link*");
    }

    // Each service lists the packs once and opens one when it is chosen, which can be hours later. The link leads to a good
    // pack, so opening it would work.
    [AvaloniaFact(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(RunLinks))]
    public void A_theme_or_keymap_that_became_a_link_since_HexIDE_started_is_not_applied()
    {
        var variant = Application.Current!.RequestedThemeVariant;
        var themes = new ThemeService(Packs);
        var keymaps = new KeymapService(Packs);
        try
        {
            themes.Apply("xx-own");
            keymaps.Apply("xx-own");
            themes.ActiveTheme.Should().Be("xx-own");
            keymaps.ActiveKeymap.Should().Be("xx-own");
            themes.Apply("Classic");
            keymaps.Apply("Default");

            var pack = Path.Combine(Packs, "xx-own.json");
            File.Delete(pack);
            File.CreateSymbolicLink(pack, Target);

            themes.Apply("xx-own");
            keymaps.Apply("xx-own");
            themes.ActiveTheme.Should().Be("Classic");
            keymaps.ActiveKeymap.Should().Be("Default");
            FluentActions.Invoking(() => keymaps.GetPackBindings("xx-own")).Should().Throw<IOException>().WithMessage("*is a link*");
        }
        finally
        {
            themes.Apply("Classic");
            keymaps.Apply("Default");
            Application.Current.RequestedThemeVariant = variant;
        }
    }

    // Someone who keeps their HexIDE folders elsewhere links the folder, and that's their own choice of place.
    [Fact(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(RunLinks))]
    public void The_folder_itself_may_be_a_link()
    {
        var linked = Path.Combine(_root, "linked");
        Directory.CreateSymbolicLink(linked, Packs);

        new KeymapService(linked).AvailableKeymaps.Should().Contain("xx-own");
    }

    // Windows asks a marked file about itself, which can fail for one such as a cloud placeholder.
    [Theory]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    public void A_file_that_cannot_be_checked_is_left_out_and_hides_no_other(Type failure)
    {
        foreach (var name in new[] { "a.json", "b.json" })
            File.WriteAllText(Path.Combine(Packs, name), "{}");

        var listed = UserPackFiles.List(Packs, entry => Path.GetFileName(entry.Path) == "b.json"
            ? throw (Exception)Activator.CreateInstance(failure)!
            : false);

        listed.Select(Path.GetFileName).Should().Equal("a.json", "xx-own.json");
    }

    [Fact]
    public void Only_json_files_are_listed_in_name_order()
    {
        foreach (var name in new[] { "b.json", "a.json", "notes.txt" })
            File.WriteAllText(Path.Combine(Packs, name), "{}");
        Directory.CreateDirectory(Path.Combine(Packs, "folder.json"));

        UserPackFiles.List(Packs).Select(Path.GetFileName).Should().Equal("a.json", "b.json", "xx-own.json");
    }
}
