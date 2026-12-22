using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Styling;
using HexIDE.Addins;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace HexIDE.Integration.Tests.Addins;

/// <summary>
/// Who may register a look, and what one may hold (#7491, <c>ide-looks</c>). Registering never changes what the IDE shows, so
/// each test also reads the application's own button theme afterwards.
/// </summary>
public class RegisterLookTests
{
    private const string Id = "a/look";
    private const string NameKey = "Str.Look.Test";

    private static readonly Assembly Tests = typeof(RegisterLookTests).Assembly;

    private static AddinLook Look(string dictionary, string id = Id, string nameKey = NameKey) =>
        new(id, nameKey, new Uri($"avares://HexIDE.Integration.Tests/Addins/Looks/{dictionary}.axaml"));

    private static AddinOrigin Owner(string id = "a") => new(id, "Owner " + id) { IsComposed = true };

    private static AddinLookService Service() => new()
    {
        Grants = [new RegistrationGrant("a", Composed: true) { Looks = [Id], LanguagePackKeys = [NameKey, "Str.PropDesc.*"] }],
    };

    private static object? AppButtonTheme() =>
        Application.Current!.TryGetResource(typeof(Button), ThemeVariant.Light, out var value) ? value : null;

    [AvaloniaFact]
    public void A_granted_owners_look_is_listed_and_changes_nothing_until_it_is_selected()
    {
        var before = AppButtonTheme();
        var service = Service();

        var registration = service.Register(Look("Sound"), Owner(), Tests);

        var look = service.Looks.Should().ContainSingle().Subject;
        look.Id.Should().Be(Id);
        look.NameKey.Should().Be(NameKey);
        look.Themes.Keys.Should().BeEquivalentTo([typeof(Button), typeof(CheckBox), typeof(Menu)], "a merged dictionary's themes count too");
        AppButtonTheme().Should().BeSameAs(before);

        registration.Dispose();
        service.Looks.Should().BeEmpty();
    }

    [AvaloniaFact]
    public void A_theme_may_be_based_on_the_cores_own_for_its_type()
    {
        var service = Service();

        using var registration = service.Register(Look("BasedOnTheCores"), Owner(), Tests);

        var themes = service.Looks.Should().ContainSingle().Subject.Themes;
        themes.Keys.Should().BeEquivalentTo([typeof(Button), typeof(Menu), typeof(RadioButton), typeof(ScrollBar)],
            "the core's scroll bar has a template for each direction and none of its own, which is still one");
        themes[typeof(Button)].BasedOn.Should().BeSameAs(AppButtonTheme());
        // A theme the core's Menu hands its items is the core's own too, though the application holds it under no type.
        var core = LookRules.CoreThemes();
        var handedOut = ((ControlTheme)Application.Current!.FindResource(typeof(Menu))!).Setters.OfType<Setter>()
            .Single(setter => setter.Property == ItemsControl.ItemContainerThemeProperty).Value;
        core.Should().Contain((ControlTheme)handedOut!);
    }

    [Theory]
    [InlineData("hexide.basic/retro", true)]
    [InlineData("a/look-2", true)]
    [InlineData("a/look\n", false)]
    [InlineData("a/b/c", false)]
    [InlineData("a/", false)]
    [InlineData("/look", false)]
    [InlineData("a..b/look", false)]
    [InlineData("A/look", false)]
    [InlineData("a/a look", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void An_id_is_an_owners_and_a_name(string? id, bool one) => LookRules.IsLookId(id).Should().Be(one);

    [AvaloniaFact]
    public void A_look_registers_only_under_an_id_and_HexIDEs_own_grants_name_only_those()
    {
        var service = new AddinLookService { Grants = [new RegistrationGrant("a", Composed: true) { Looks = ["a/A look"], LanguagePackKeys = [NameKey] }] };
        FluentActions.Invoking(() => service.Register(Look("Sound", "a/A look"), Owner(), Tests))
            .Should().Throw<InvalidOperationException>().Which.Message.Should().Contain("an id is its owner's and a name");
        LookRules.IsLookId("a/" + new string('b', 127)).Should().BeFalse("129 characters");
        RegistrationGrants.All.SelectMany(grant => grant.Looks).Should().NotBeEmpty().And.OnlyContain(id => LookRules.IsLookId(id));
    }

    // It draws itself, so it needs no template, and its frames hold the status bar, so its theme may set only its edges' colours.
    // A button's template may still use one as it likes.
    [AvaloniaFact]
    public void A_theme_for_the_bevel_gives_its_edges_colours_and_a_template_may_use_one_freely()
    {
        var service = Service();

        using var registration = service.Register(Look("Bevels"), Owner(), Tests);

        service.Looks.Should().ContainSingle().Which.Themes.Keys.Should().BeEquivalentTo([typeof(HexIDE.Chrome.Bevel), typeof(Button)]);
    }

    // Each faulty dictionary holds one fault and a sound theme beside it, so a refusal is the fault's, and of the whole look.
    [AvaloniaTheory]
    [InlineData("SetsCommand", "Button: sets Command, which a look may not")]
    [InlineData("HidesOnHover", ":pointerover: sets IsVisible, which a look may not")]
    [InlineData("HidesATemplatePart", "PART_ContentPresenter: sets IsVisible, which a look may not")]
    [InlineData("HidesInATheme_ItIsBasedOn", "Button (based on): sets Opacity, which a look may not")]
    [InlineData("BasedOnTheCoresForAnotherType", "ToggleButton: based on the core's theme for Button")]
    [InlineData("HidesOverTheCores", "Button ^:pointerover: sets IsVisible, which a look may not")]
    [InlineData("HidesItems", "Menu ItemContainerTheme: sets IsEnabled, which a look may not")]
    [InlineData("BlankItems", "Menu ItemContainerTheme: no template, so the control would draw nothing")]
    [InlineData("OtherItems", "sets ItemContainerTheme to a theme for Avalonia.Controls.TextBlock, which a look may not restyle")]
    [InlineData("NoTemplate", "Button: no template, so the control would draw nothing")]
    [InlineData("TemplateOnlyOnHover", "Button: no template, so the control would draw nothing")]
    [InlineData("NullTemplate", "Button: sets Template to nothing")]
    [InlineData("ColourForATemplate", "Button: sets Template to the resource")]
    [InlineData("TransparentText", "Button: sets Foreground to nothing, which would hide text")]
    [InlineData("NoTextColour", ":disabled: sets Foreground to nothing, which would hide text")]
    [InlineData("HidesInAMergedDictionary", "Button: sets IsVisible, which a look may not")]
    [InlineData("IncludesInCode", "Button: sets IsVisible, which a look may not")]
    [InlineData("Binds", "sets Padding to a ")]
    [InlineData("BindsAColour", "sets Background to a ")]
    [InlineData("OwnColour", "sets Background to a colour of its own")]
    [InlineData("OtherResource", "sets Background to the resource RegisterLookTests.NotAColourKey, which isn't a colour theme key")]
    [InlineData("SizeFromAResource", "sets FontSize to the resource Str.Dialog.AddinConsent.Allow, where only a constant may be")]
    [InlineData("Animates", "Button: an animation")]
    [InlineData("OwnResources", "Button: resources of its own")]
    [InlineData("TextKey", "the key \"Str.Dialog.AddinConsent.Allow\"")]
    [InlineData("OtherType", "a theme for Avalonia.Controls.TextBlock, which a look may not restyle")]
    [InlineData("OtherTarget", "Button: a theme for CheckBox")]
    [InlineData("OneVariant", "a dictionary for one theme variant")]
    [InlineData("Empty", "it holds no control theme")]
    [InlineData("BevelThickness", "Bevel: sets BorderThickness, which a look may not")]
    [InlineData("BevelPadding", "Bevel: sets Padding, which a look may not")]
    [InlineData("BevelShape", "Bevel: sets Shape, which a look may not")]
    [InlineData("BevelLeastHeight", "Bevel: sets MinHeight, which a look may not")]
    [InlineData("BevelLeastWidth", "Bevel: sets MinWidth, which a look may not")]
    [InlineData("BevelBackground", "Bevel: sets Background, which a look may not")]
    [InlineData("BevelOnHover", ":pointerover: sets BorderThickness, which a look may not")]
    [InlineData("BevelBasedOn", "Bevel (based on): sets BorderThickness, which a look may not")]
    [InlineData("BevelColour", "Bevel: sets Highlight to a colour of its own")]
    public void One_fault_refuses_the_whole_look_and_is_logged(string dictionary, string fault)
    {
        var before = AppButtonTheme();
        var service = Service();
        using var log = new CapturedLog();

        FluentActions.Invoking(() => service.Register(Look(dictionary), Owner(), Tests))
            .Should().Throw<InvalidOperationException>().Which.Message.Should().Contain(fault);

        service.Looks.Should().BeEmpty();
        AppButtonTheme().Should().BeSameAs(before);
        log.Events.Where(e => e.Level == LogEventLevel.Warning && Property(e, "Refusal").Contains(fault) && Property(e, "Look") == Id)
            .Should().NotBeEmpty();

        static string Property(LogEvent e, string name) =>
            e.Properties.TryGetValue(name, out var value) && value is ScalarValue { Value: string text } ? text : "";
    }

    [AvaloniaTheory]
    [InlineData("another owner HexIDE composes")]
    [InlineData("a package with its id")]
    [InlineData("a package with its id that HexIDE signed")]
    [InlineData("a developer build with its id")]
    public void An_owner_without_the_grant_registers_nothing(string owner)
    {
        var origin = owner switch
        {
            "another owner HexIDE composes" => Owner("b"),
            "a package with its id" => Owner() with { IsComposed = false },
            "a package with its id that HexIDE signed" => Owner() with { IsComposed = false, IsFirstParty = true },
            _ => Owner() with { IsDeveloperUnsigned = true },
        };
        var before = AppButtonTheme();
        var service = Service();

        FluentActions.Invoking(() => service.Register(Look("Sound"), origin, Tests))
            .Should().Throw<InvalidOperationException>().WithMessage($"{origin.Title} isn't one HexIDE lets register the look*");

        service.Looks.Should().BeEmpty();
        AppButtonTheme().Should().BeSameAs(before);
    }

    [AvaloniaFact]
    public void An_id_the_grant_doesnt_name_one_already_taken_and_anothers_text_are_refused()
    {
        var service = Service();
        FluentActions.Invoking(() => service.Register(Look("Sound", id: "a/other"), Owner(), Tests)).Should().Throw<InvalidOperationException>();
        foreach (var name in new[] { "Str.Dialog.AddinConsent.Allow", "Str.Look.", "Str.Look.AnotherLook", "Str.PropDesc.Name" })
        {
            FluentActions.Invoking(() => service.Register(Look("Sound", nameKey: name), Owner(), Tests))
                .Should().Throw<InvalidOperationException>().WithMessage("*it isn't a Str.Look.* key its grant names*");
        }

        using var first = service.Register(Look("Sound"), Owner(), Tests);
        FluentActions.Invoking(() => service.Register(Look("Sound"), Owner(), Tests))
            .Should().Throw<InvalidOperationException>().WithMessage("*already registered by Owner a*");
        service.Looks.Should().ContainSingle();
    }

    [AvaloniaTheory]
    [InlineData("avares://HexIDE/Themes/ToolChrome.axaml")]
    [InlineData("https://example.com/look.axaml")]
    [InlineData("avares://HexIDE.Integration.Tests/Addins/Looks/Missing.axaml")]
    public void A_look_comes_only_from_its_owners_own_assembly(string address)
    {
        var service = Service();
        FluentActions.Invoking(() => service.Register(new AddinLook(Id, NameKey, new Uri(address)), Owner(), Tests))
            .Should().Throw<ArgumentException>();
        service.Looks.Should().BeEmpty();
    }

    [AvaloniaFact]
    public async Task Only_the_host_the_composed_provider_is_given_lists_its_look()
    {
        await using var real = new RealComposition();
        var host = (HexIdeHost)real.Composition.HexIdeHost;
        var tools = (AddinToolWindowService)host.ToolWindows;
        var provider = HexIDE.Desktop.BasicProviderComposition.Origin;
        var retro = Look("Sound", "hexide.basic/retro", "Str.Look.Retro");
        AddinOwnedHost Given(AddinOrigin origin) => new(host, tools.ForOwner(origin), origin);

        FluentActions.Invoking(() => host.RegisterLook(retro))
            .Should().Throw<InvalidOperationException>().WithMessage("*only through the host an add-in is given*");
        // Packages that name themselves after the provider, the second signed with HexIDE's own key.
        foreach (var package in new[] { new AddinOrigin(provider.Id, "Not it"), new AddinOrigin(provider.Id, "Not it", IsFirstParty: true) })
        {
            FluentActions.Invoking(() => Given(package).RegisterLook(retro))
                .Should().Throw<InvalidOperationException>().WithMessage("*isn't one HexIDE lets register the look*");
        }
        // Called from this assembly, so a look of another's isn't this caller's to name.
        FluentActions.Invoking(() => Given(provider).RegisterLook(retro with { Dictionary = new Uri("avares://HexIDE/Themes/ToolChrome.axaml") }))
            .Should().Throw<ArgumentException>().WithMessage("*only from its own assembly*HexIDE.Integration.Tests*");
        host.Looks.Looks.Should().BeEmpty();

        var registration = Given(provider).RegisterLook(retro);
        host.Looks.Looks.Should().ContainSingle().Which.Origin.Should().Be(provider);
        registration.Dispose();
        host.Looks.Looks.Should().BeEmpty();
    }

    // The properties that would hide, disable or retarget a control, or replace what it says. Named here so that adding one to
    // the allowlist fails a test, not only a review.
    [Fact]
    public void The_setter_allowlist_holds_nothing_that_can_hide_disable_or_retarget_a_control()
    {
        AvaloniaProperty[] never =
        [
            Visual.IsVisibleProperty, Visual.OpacityProperty, Visual.OpacityMaskProperty, Visual.RenderTransformProperty, Visual.ClipProperty,
            Visual.ZIndexProperty, Avalonia.Input.InputElement.IsEnabledProperty, Avalonia.Input.InputElement.IsHitTestVisibleProperty,
            Avalonia.Input.InputElement.FocusableProperty, StyledElement.DataContextProperty, StyledElement.ThemeProperty,
            Avalonia.Layout.Layoutable.WidthProperty, Avalonia.Layout.Layoutable.HeightProperty, Avalonia.Layout.Layoutable.MaxWidthProperty,
            Avalonia.Layout.Layoutable.MaxHeightProperty, Avalonia.Layout.Layoutable.MarginProperty, Control.ContextMenuProperty, ToolTip.TipProperty,
            ContentControl.ContentProperty, ContentControl.ContentTemplateProperty, Button.CommandProperty, Button.CommandParameterProperty,
            MenuItem.CommandProperty, ItemsControl.ItemsSourceProperty, ItemsControl.ItemTemplateProperty, TextBox.TextProperty,
        ];
        LookRules.SetterProperties.Should().NotContain(never);
    }

    private sealed class CapturedLog : ILogEventSink, IDisposable
    {
        private readonly ILogger previous = Log.Logger;

        public CapturedLog() => Log.Logger = new LoggerConfiguration().WriteTo.Sink(this).CreateLogger();

        public List<LogEvent> Events { get; } = [];

        public void Emit(LogEvent logEvent)
        {
            lock (Events) Events.Add(logEvent);
        }

        public void Dispose() => Log.Logger = previous;
    }
}
