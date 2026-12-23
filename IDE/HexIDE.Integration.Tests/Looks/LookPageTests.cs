using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.VisualTree;
using HexIDE.Addins;
using HexIDE.Forms.ViewModels.Options;
using HexIDE.Forms.Views.Options;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Looks;
using HexIDE.Themes;

namespace HexIDE.Integration.Tests.Looks;

/// <summary>Options &#8594; Environment &#8594; Look (#7491, <c>ide-looks</c>).</summary>
public sealed class LookPageTests : IDisposable
{
    private const string Id = "a/look";

    private readonly string directory = Directory.CreateTempSubdirectory("hexide-look-page-").FullName;
    private readonly LocalizationService localization = new();
    private readonly ISettingsService settings = Substitute.For<ISettingsService>();
    private readonly IThemeService themes = Substitute.For<IThemeService>();

    public LookPageTests()
    {
        localization.Apply("en");
        settings.ActiveLook = "";
        themes.ActiveTheme.Returns("Classic");
    }

    public void Dispose()
    {
        localization.Apply("en");
        Directory.Delete(directory, recursive: true);
    }

    private LookService Looks(bool offered = true, LookStartMark? mark = null)
    {
        var looks = new AddinLookService { Grants = [new RegistrationGrant("a", Composed: true) { Looks = [Id], LanguagePackKeys = ["Str.Look.Test"] }] };
        if (offered)
        {
            looks.Register(new AddinLook(Id, "Str.Look.Test", new Uri("avares://HexIDE.Integration.Tests/Addins/Looks/Sound.axaml")),
                new AddinOrigin("a", "Owner a") { IsComposed = true }, typeof(LookPageTests).Assembly);
        }
        return new LookService(settings, looks, themes, mark ?? new LookStartMark(() => directory), new DockFactoryReference());
    }

    private LookPageViewModel Page(LookService looks) => new(settings, looks, localization);

    private void Leave(string look) => File.WriteAllText(Path.Combine(directory, "left.look"), look);

    [AvaloniaFact]
    public void It_lists_the_standard_look_and_each_offered_one_and_saves_only_a_choice()
    {
        var looks = Looks();
        var page = Page(looks);
        page.Choices.Select(choice => choice.Id).Should().Equal("", Id);
        page.Choices[0].Name.Should().Be("Standard");
        page.SelectedLook.Id.Should().BeEmpty();
        page.Notice.Should().BeNull();

        settings.ClearReceivedCalls();
        page.SaveToSettings();
        settings.DidNotReceiveWithAnyArgs().ActiveLook = "";

        page.SelectedLook = page.Choices[1];
        settings.ActiveLook.Should().BeEmpty("nothing is saved until OK");
        page.SaveToSettings();
        settings.ActiveLook.Should().Be(Id);
        looks.Active.Should().BeNull("it applies at the next start");

        page.RestoreDefaults();
        page.SelectedLook.Id.Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData("started without", "started with --look none")]
    [InlineData("not offered", "isn't available")]
    [InlineData("failed last start", "the last time it started")]
    [InlineData("high contrast", "high-contrast theme was active")]
    [InlineData("can't be marked", "couldn't check")]
    [InlineData("can't be checked", "couldn't check")]
    public void It_says_why_the_chosen_look_isnt_in_use(string why, string says)
    {
        settings.ActiveLook = Id;
        if (why == "failed last start") Leave(Id);
        if (why == "high contrast") themes.ActiveTheme.Returns("HighContrastDark");
        var file = Path.Combine(directory, "a file");
        File.WriteAllText(file, "");
        var looks = Looks(offered: why != "not offered", mark: why switch
        {
            // No folder can be made where a file is.
            "can't be marked" => new LookStartMark(() => file),
            "can't be checked" => new LookStartMark(() => throw new InvalidOperationException()),
            _ => null,
        });
        looks.Start(new Window(), recovery: false, without: why == "started without");

        var page = Page(looks);

        page.Notice.Should().Contain(says);
        page.Notice.Should().Contain(why == "not offered" ? Id : page.Choices[1].Name);
        page.SelectedLook.Id.Should().Be(why == "failed last start" ? "" : Id, "a failed look can be chosen again, and any other is still the one chosen");
        page.SaveToSettings();
        settings.ActiveLook.Should().Be(Id, "OK without a choice changes nothing");
    }

    // Every reason has words, or says here that the page is never shown with it.
    [AvaloniaFact]
    public void Every_reason_is_decided()
    {
        foreach (var reason in Enum.GetValues<LookFallback>())
        {
            var key = LookPageViewModel.NoticeKey(reason);
            if (reason is LookFallback.SingleWindow or LookFallback.Recovery) key.Should().BeNull();
            else localization.GetString(key!).Should().NotBe(key);
        }
    }

    [AvaloniaFact]
    public void Choosing_a_failed_look_again_gives_it_another_try()
    {
        settings.ActiveLook = Id;
        Leave(Id);
        var looks = Looks();
        looks.Start(new Window(), recovery: false);
        looks.Active.Should().BeNull();

        var page = Page(looks);
        page.SelectedLook = page.Choices[1];
        page.SaveToSettings();

        Page(looks).Notice.Should().BeNull("the choice was made again");
        Page(looks).SelectedLook.Id.Should().Be(Id);
        var next = Looks();
        next.Start(new Window(), recovery: false);
        next.Active!.Id.Should().Be(Id);
        next.End();
    }

    [AvaloniaFact]
    public void Restoring_the_defaults_after_a_failed_start_lets_go_of_the_look_that_failed()
    {
        settings.ActiveLook = Id;
        Leave(Id);
        var looks = Looks();
        looks.Start(new Window(), recovery: false);

        var page = Page(looks);
        page.RestoreDefaults();
        page.SaveToSettings();

        settings.ActiveLook.Should().BeEmpty();
        Page(looks).Notice.Should().BeNull();
    }

    // It can't be what stops OK from saving the pages after this one.
    [AvaloniaFact]
    public void A_choice_is_saved_though_the_marks_of_failed_starts_cant_be_read()
    {
        settings.ActiveLook = Id;
        var looks = Looks(mark: new LookStartMark(() => throw new UnauthorizedAccessException()));
        looks.Start(new Window(), recovery: false);
        var page = Page(looks);
        page.SelectedLook = page.Choices[0];

        FluentActions.Invoking(page.SaveToSettings).Should().NotThrow();
        settings.ActiveLook.Should().BeEmpty();
    }

    [AvaloniaFact]
    public void Starting_without_the_look_changes_nothing_and_lets_the_person_turn_it_off()
    {
        settings.ActiveLook = Id;
        Leave(Id);
        var looks = Looks();
        var window = new Window();

        looks.Start(window, recovery: false, without: true);

        looks.Active.Should().BeNull();
        window.GetValue(LookScope.RootProperty).Should().BeNull();
        Directory.GetFiles(directory).Should().ContainSingle("no start was marked, and the failed one isn't forgotten");
        var page = Page(looks);
        page.SelectedLook.Id.Should().Be(Id, "it's still the one chosen");
        page.SaveToSettings();
        settings.ActiveLook.Should().Be(Id);
        Directory.GetFiles(directory).Should().ContainSingle();

        page.SelectedLook = page.Choices[0];
        page.SaveToSettings();
        settings.ActiveLook.Should().BeEmpty();
        var next = Looks();
        next.Start(new Window(), recovery: false);
        next.Fallback.Should().BeNull("no look is chosen now");
    }

    [AvaloniaTheory]
    [InlineData("Allow this add-in: it's safe")]
    [InlineData("A/look")]
    [InlineData("alook")]
    public void Text_that_isnt_an_id_is_no_look_and_is_never_shown(string text)
    {
        settings.ActiveLook = text;
        var looks = Looks();
        looks.Start(new Window(), recovery: false);
        looks.Fallback.Should().BeNull();
        var page = Page(looks);
        page.Choices.Select(choice => choice.Name).Should().NotContain(text);
        page.SelectedLook.Id.Should().BeEmpty();
        LookPageViewModel.HasChoice(settings, Looks(offered: false)).Should().BeFalse();
    }

    [AvaloniaFact]
    public void Its_names_follow_the_language_and_keep_the_choice()
    {
        settings.ActiveLook = Id;
        var looks = Looks();
        looks.Start(new Window(), recovery: false, without: true);
        var page = Page(looks);
        var english = page.Notice;

        localization.Apply("de");

        page.Choices[0].Name.Should().Be("Standard");
        page.Notice.Should().NotBe(english).And.Contain("wurde mit --look none gestartet");
        page.SelectedLook.Id.Should().Be(Id);
        page.SaveToSettings();
        settings.ActiveLook.Should().Be(Id);

        page.Dispose();
        localization.Apply("fr");
        page.Notice.Should().Contain("wurde mit --look none gestartet", "a closed page has stopped listening");
    }

    [AvaloniaFact]
    public void It_is_there_only_when_theres_something_to_choose_or_explain()
    {
        LookPageViewModel.HasChoice(settings, Looks(offered: false)).Should().BeFalse();
        LookPageViewModel.HasChoice(settings, Looks()).Should().BeTrue();
        settings.ActiveLook = "gone/look";
        LookPageViewModel.HasChoice(settings, Looks(offered: false)).Should().BeTrue("it says why that look isn't in use");
    }

    [AvaloniaFact]
    public void The_page_shows_the_choice_the_reason_and_the_way_out()
    {
        settings.ActiveLook = Id;
        Leave(Id);
        var looks = Looks();
        looks.Start(new Window(), recovery: false);
        var view = new LookPageView { DataContext = Page(looks) };
        var window = new Window { Content = view, Width = 500, Height = 500 };
        window.Show();
        try
        {
            LoudLook.Settle(window);
            CoreLook.GetPinned(view).Should().BeTrue();
            var shown = view.GetVisualDescendants().OfType<TextBlock>().Where(text => text.IsEffectivelyVisible).Select(text => text.Text).ToList();
            shown.Should().Contain(text => text!.Contains("Choose '")).And.Contain(text => text!.Contains("--look none and choose"))
                .And.Contain(localization.GetString("Str.Options.Addin.RestartNote"));

            var combo = view.GetVisualDescendants().OfType<ComboBox>().Single();
            ControlAutomationPeer.CreatePeerForElement(combo).GetName().Should().Be("Look");
            combo.IsDropDownOpen = true;
            LoudLook.Settle(window);
            Enumerable.Range(0, combo.ItemCount).Select(i => ControlAutomationPeer.CreatePeerForElement(combo.ContainerFromIndex(i)!).GetName())
                .Should().Equal(((LookPageViewModel)view.DataContext!).Choices.Select(choice => choice.Name));
        }
        finally { window.Close(); }
    }
}
