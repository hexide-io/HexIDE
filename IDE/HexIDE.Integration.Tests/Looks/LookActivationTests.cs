using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using HexIDE.Addins;
using HexIDE.Dialogs;
using HexIDE.Forms.ViewModels;
using HexIDE.Forms.Views;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Looks;
using HexIDE.Themes;

namespace HexIDE.Integration.Tests.Looks;

/// <summary>Applying the chosen look at start-up, and every reason not to (#7491, <c>ide-looks</c>).</summary>
public sealed class LookActivationTests : IDisposable
{
    private const string Id = "a/look";

    private readonly string directory = Directory.CreateTempSubdirectory("hexide-look-").FullName;

    public void Dispose() => Directory.Delete(directory, recursive: true);

    private LookStartMark Mark() => new(() => Path.Combine(directory, "look-starts"));

    private static AddinLookService Offering(bool offered = true)
    {
        var looks = new AddinLookService { Grants = [new RegistrationGrant("a", Composed: true) { Looks = [Id], LanguagePackKeys = ["Str.Look.Test"] }] };
        if (offered)
            looks.Register(new AddinLook(Id, "Str.Look.Test", new Uri("avares://HexIDE.Integration.Tests/Addins/Looks/Sound.axaml")),
                new AddinOrigin("a", "Owner a") { IsComposed = true }, typeof(LookActivationTests).Assembly);
        return looks;
    }

    private static ISettingsService Choosing(string look)
    {
        var settings = Substitute.For<ISettingsService>();
        settings.ActiveLook.Returns(look);
        return settings;
    }

    private static IThemeService Theme(string name = "Classic")
    {
        var themes = Substitute.For<IThemeService>();
        themes.ActiveTheme.Returns(name);
        return themes;
    }

    private LookService Service(string chosen = Id, bool offered = true, string theme = "Classic", LookStartMark? mark = null) =>
        new(Choosing(chosen), Offering(offered), Theme(theme), mark ?? Mark(), new DockFactoryReference());

    private static bool Looked(Window window) => window.GetValue(LookScope.RootProperty) is not null;

    private int MarksLeft() => Directory.Exists(Path.Combine(directory, "look-starts")) ? Directory.GetFiles(Path.Combine(directory, "look-starts")).Length : 0;

    [AvaloniaFact]
    public async Task A_chosen_look_is_applied_and_its_start_counts_once_the_window_is_drawn()
    {
        var service = Service();
        var button = new Button { Content = "x" };
        var window = new Window { Content = button };

        service.Start(window, recovery: false);

        service.Active!.Id.Should().Be(Id);
        service.Fallback.Should().BeNull();
        Looked(window).Should().BeTrue();
        MarksLeft().Should().Be(1, "nothing is drawn yet, so a crash now must be remembered");
        window.Show();
        try
        {
            for (var i = 0; i < 100 && MarksLeft() > 0; i++)
            {
                LoudLook.Settle(window);
                Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                await Task.Delay(10, TestContext.Current.CancellationToken);
            }
            MarksLeft().Should().Be(0, "the window was drawn");
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData("none chosen", null)]
    [InlineData("recovery", nameof(LookFallback.Recovery))]
    [InlineData("not offered", nameof(LookFallback.NotOffered))]
    [InlineData("another chosen", nameof(LookFallback.NotOffered))]
    [InlineData("failed last start", nameof(LookFallback.FailedLastStart))]
    [InlineData("high contrast, light", nameof(LookFallback.HighContrast))]
    [InlineData("high contrast, dark", nameof(LookFallback.HighContrast))]
    [InlineData("a start that can't be marked", nameof(LookFallback.NotGuarded))]
    [InlineData("one window", nameof(LookFallback.SingleWindow))]
    public void Anything_in_doubt_keeps_the_core_look_and_says_why(string why, string? reason)
    {
        if (why == "failed last start")
            Leave(Id);
        if (why == "a start that can't be marked")
            File.WriteAllText(Path.Combine(directory, "look-starts"), "a file where the folder goes");
        var service = why switch
        {
            "none chosen" => Service(chosen: ""),
            "not offered" => Service(offered: false),
            "another chosen" => Service(chosen: "a/other"),
            "high contrast, light" => Service(theme: "HighContrastLight"),
            "high contrast, dark" => Service(theme: "HighContrastDark"),
            _ => Service(),
        };
        var window = new Window { Content = new Button() };

        var single = Static.SingleView;
        Static.SingleView = why == "one window";
        try { service.Start(window, recovery: why == "recovery"); }
        finally { Static.SingleView = single; }

        service.Active.Should().BeNull();
        service.Fallback?.Reason.ToString().Should().Be(reason);
        if (reason is null)
            service.Fallback.Should().BeNull();
        Looked(window).Should().BeFalse();
        window.Content.Should().BeOfType<Button>();
        var dialog = new Window { Content = new MessageBox() };
        service.Dress(dialog);
        Looked(dialog).Should().BeFalse("no dialog has a look the main window doesn't");
    }

    // The first is what a folder that can't be listed throws. The second stands for whatever nobody thought of.
    [AvaloniaTheory]
    [InlineData(typeof(UnauthorizedAccessException))]
    [InlineData(typeof(BadImageFormatException))]
    public void A_check_that_throws_keeps_the_core_look_and_lets_the_IDE_start(Type thrown)
    {
        var service = Service(mark: new LookStartMark(() => throw (Exception)Activator.CreateInstance(thrown, "no")!));
        var window = new Window();

        FluentActions.Invoking(() => service.Start(window, recovery: false)).Should().NotThrow();

        Looked(window).Should().BeFalse();
        service.Active.Should().BeNull();
        service.Fallback.Should().Be((Id, LookFallback.CheckFailed, "no"));
        FluentActions.Invoking(service.End).Should().NotThrow();
    }

    [AvaloniaFact]
    public void A_look_changed_since_it_was_checked_isnt_applied()
    {
        var offered = Offering();
        offered.Looks[0].Themes[typeof(Button)].Setters.Add(new Avalonia.Styling.Setter(Visual.IsVisibleProperty, false));
        var service = new LookService(Choosing(Id), offered, Theme(), Mark(), new DockFactoryReference());
        var window = new Window { Content = new Button() };

        service.Start(window, recovery: false);

        service.Fallback!.Value.Detail.Should().Be("Button: sets IsVisible, which a look may not");
        Looked(window).Should().BeFalse();
        MarksLeft().Should().Be(0);
    }

    // A start that ended before anything was drawn: its file is left, and nobody holds it.
    private void Leave(string look)
    {
        Directory.CreateDirectory(Path.Combine(directory, "look-starts"));
        File.WriteAllText(Path.Combine(directory, "look-starts", "left.look"), look);
    }

    [Fact]
    public void A_start_is_remembered_only_when_it_ended_before_drawing_and_only_for_its_own_look()
    {
        Mark().Failed(Id).Should().BeFalse("nothing has started yet");
        var starting = Mark();
        starting.Begin(Id);
        Mark().Failed(Id).Should().BeFalse("another IDE on this profile is still starting");
        starting.End();
        Mark().Failed(Id).Should().BeFalse("it drew, or it closed as asked");
        MarksLeft().Should().Be(0);

        Leave(Id);
        Mark().Failed(Id).Should().BeTrue();
        Mark().Failed(Id).Should().BeTrue("until a look is chosen again, not for one start");
        Mark().Failed("a/other").Should().BeFalse();
        Mark().Forget();
        Mark().Failed(Id).Should().BeFalse();
    }

    [AvaloniaFact]
    public void Closing_the_IDE_before_it_drew_is_no_failure_of_the_looks()
    {
        var service = Service();
        service.Start(new Window(), recovery: false);
        MarksLeft().Should().Be(1);

        service.End();

        Mark().Failed(Id).Should().BeFalse();
    }

    [Theory]
    [InlineData("Avalonia.Base", "12.1.6.0", null)]
    [InlineData("Avalonia.Base", "12.0.1.0", null)]
    [InlineData("Classic.Avalonia.Theme", "12.0.1.0", null)]
    [InlineData("Avalonia.Base", "11.3.0.0", "was built for Avalonia.Base 11.3.0.0, and this HexIDE runs 12.1.6.0")]
    [InlineData("Avalonia.Base", "13.0.0.0", "was built for Avalonia.Base 13.0.0.0")]
    [InlineData("Avalonia.Base", "12.2.0.0", "was built for Avalonia.Base 12.2.0.0")]
    [InlineData("Classic.Avalonia.Theme", "11.3.0.3", "was built for Classic.Avalonia.Theme 11.3.0.3")]
    [InlineData("Avalonia.Extras", "12.0.0.0", "needs Avalonia.Extras, which this HexIDE doesn't have")]
    [InlineData("Newtonsoft.Json", "99.0.0.0", null)]
    public void A_look_built_for_another_or_a_newer_framework_is_refused(string reference, string version, string? refusal)
    {
        Version? Host(string name) => name switch
        {
            "Avalonia.Base" => new Version(12, 1, 6, 0),
            "Classic.Avalonia.Theme" => new Version(12, 0, 1, 0),
            _ => null,
        };
        var reason = LookCompatibility.Refusal("Its.Look", [new AssemblyName(reference) { Version = new Version(version) }], Host);
        if (refusal is null) reason.Should().BeNull();
        else reason.Should().StartWith("Its.Look " + refusal);
    }

    [Fact]
    public void A_package_with_its_own_copy_of_a_shared_theme_package_is_refused_and_the_IDEs_own_look_code_is_not()
    {
        LookCompatibility.CarriedCopy(["Its.Look", "Classic.Avalonia.Theme"]).Should().Be("its package carries its own copy of Classic.Avalonia.Theme");
        LookCompatibility.CarriedCopy(["Its.Look", "Other.Library"]).Should().BeNull();
        // Against the versions really loaded: this assembly and the IDE's reference both.
        LookCompatibility.Refusal(typeof(LookActivationTests).Assembly).Should().BeNull();
        LookCompatibility.Refusal(typeof(MainWindow).Assembly).Should().BeNull();
        typeof(MainWindow).Assembly.GetReferencedAssemblies().Should().Contain(name => name.Name == "Classic.Avalonia.Theme", "or the check above read nothing");
    }

    [AvaloniaFact]
    public void A_dialog_takes_the_look_unless_it_asks_a_security_question_or_isnt_on_the_list()
    {
        var service = Service();
        service.Start(new Window(), recovery: false);
        var windows = new WindowManager(new LocalizationService()) { Looks = service };
        try
        {
            Looked(windows.MakeDialogWindow("About", new MessageBox { Text = "x" })).Should().BeTrue();
            Looked(windows.MakeDialogWindow("Trust", new MessageBox { Text = "x", IsSecurityPrompt = true })).Should().BeFalse();
            Looked(windows.MakeDialogWindow("Font", new FontDialog())).Should().BeTrue("the Properties window's");
            Looked(windows.MakeDialogWindow("Font", new FontDialog(), isProgramDialog: true)).Should().BeFalse("a running program's");
            Looked(windows.MakeDialogWindow("Colour", new ColorDialog(0))).Should().BeFalse("only a running program opens it");
            Looked(windows.MakeDialogWindow("Unknown", new Border())).Should().BeFalse("one nobody decided on keeps the core look");
            var box = new MessageBox { Text = "a program's MsgBox" };
            ProgramBoxes.Record(box, HexIDE.IDE.ProgramBox.Message);
            Looked(windows.MakeDialogWindow("Project1", box)).Should().BeFalse();
        }
        finally { service.End(); }
    }

    // Everything real but the look's dictionary: the grant, the provider's host, the composition's own service and dock.
    [AvaloniaFact]
    public async Task The_providers_look_reaches_the_main_window_a_dialog_and_a_tool_floated_out()
    {
        await using var owned = new RealComposition();
        var composition = owned.Composition;
        var host = (HexIdeHost)composition.HexIdeHost;
        var provider = HexIDE.Desktop.BasicProviderComposition.Origin;
        using var registered = new AddinOwnedHost(host, ((AddinToolWindowService)host.ToolWindows).ForOwner(provider), provider)
            .RegisterLook(new AddinLook("hexide.basic/retro", "Str.Look.Retro", new Uri("avares://HexIDE.Integration.Tests/Addins/Looks/Sound.axaml")));
        var chosen = composition.SettingsService.ActiveLook;
        composition.SettingsService.ActiveLook = "hexide.basic/retro";
        var root = composition.Root;
        root.ResetWindowLayout();
        var window = new MainWindow { DataContext = root, Width = 1000, Height = 700 };
        try
        {
            composition.LookService.Start(window, recovery: false);
            composition.LookService.Fallback.Should().BeNull();
            Looked(window).Should().BeTrue();
            window.Show();
            LoudLook.Settle(window);

            Looked(((WindowManager)root.WindowManager).MakeDialogWindow("About", new MessageBox { Text = "x" })).Should().BeTrue();

            root.OpenImmediateTool();
            var factory = (MainViewViewModel.DockFactory)root.Layout.Factory!;
            factory.FloatDockable(root.Immediate);
            LoudLook.Settle(window);
            var floating = window.OwnedWindows.OfType<Dock.Avalonia.Controls.HostWindow>().Should().ContainSingle().Subject;
            Looked(floating).Should().BeTrue();
        }
        finally
        {
            // Docked again, so no later test's window restores the floating one.
            root.ResetWindowLayout();
            composition.LookService.End();
            composition.SettingsService.ActiveLook = chosen;
            window.Close();
        }
    }

    // A new dialog keeps the core look until someone says otherwise here or in LookService.
    [Fact]
    public void Every_dialog_is_decided_and_none_that_asks_a_security_question_may_take_a_look()
    {
        Type[] core = [typeof(AddinNotLoadedNoticeViewModel), typeof(AddinRevokedNoticeViewModel), typeof(TrustChainViewModel)];
        var dialogs = typeof(MainWindow).Assembly.GetTypes().Where(type => type is { IsClass: true, IsAbstract: false } && typeof(IDialog).IsAssignableFrom(type)).ToList();
        dialogs.Should().HaveCountGreaterThan(20);
        foreach (var dialog in dialogs)
        {
            var asks = typeof(ISecurityPrompt).IsAssignableFrom(dialog) || core.Contains(dialog);
            LookService.MayDress(dialog).Should().Be(!asks, asks
                ? $"{dialog.Name} is about trust, so it keeps the core look"
                : $"{dialog.Name} is a new dialog: add it to LookService's list, or to this test's with its reason");
        }
    }

    /// <summary>The controls a look themes that didn't take it, outside every pin.</summary>
    private static List<string> Missed(StyledElement root) => LoudLook.Everything(root).OfType<Control>()
        .Where(control => LookRules.ThemeTypes.Contains(control.GetType()) && !LoudLook.Reached(control) && control.Theme is null
            && !control.GetSelfAndVisualAncestors().OfType<StyledElement>().Concat(control.GetLogicalAncestors().OfType<StyledElement>()).Any(CoreLook.GetPinned))
        .Select(control => $"{control.GetType().Name} {control.Name} in {control.GetLogicalAncestors().OfType<UserControl>().FirstOrDefault()?.GetType().Name}").ToList();

    [AvaloniaFact]
    public async Task The_main_window_takes_a_look_that_registers_after_its_content_was_made()
    {
        await using var owned = new RealComposition();
        var window = new MainWindow { DataContext = owned.Composition.Root };
        var changes = 0;
        window.MainView.DataContextChanged += (_, _) => changes++;

        LookScope.Give(window, LoudLook.Create());
        window.Show();
        try
        {
            LoudLook.Settle(window);
            changes.Should().Be(0, "the shell's view model never left it, so nothing bound to it was built twice");
            window.MainView.DataContext.Should().BeSameAs(owned.Composition.Root);
            window.MainView.IsSet(StyledElement.DataContextProperty).Should().BeFalse("it's the window's again, as before");
            LoudLook.Everything(window.MainView).Count(LoudLook.Reached).Should().BeGreaterThan(50);
            Missed(window.MainView).Should().BeEmpty();
        }
        finally { window.Close(); }
    }
}
