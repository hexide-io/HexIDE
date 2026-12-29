using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.VisualTree;
using HexIDE.Addins;
using HexIDE.AIChat.Views;
using HexIDE.Automation;
using HexIDE.Automation.Pipe;
using HexIDE.Dap;
using HexIDE.Debugging;
using HexIDE.Dialogs;
using HexIDE.Forms.ViewModels;
using HexIDE.Forms.Views;
using HexIDE.Forms.Views.Options;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Looks;
using HexIDE.Themes;

namespace HexIDE.Integration.Tests.Looks;

/// <summary>
/// No theme HexIDE didn't ship can change what a person sees when they're deciding whether to trust something (#7825). Each surface
/// is drawn under a hostile theme and under HexIDE's own, and the two pictures must be the same, pixel for pixel. So nothing here
/// depends on which colours a surface happens to use.
/// </summary>
public sealed class TrustColourTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("hexide-trust-colour-").FullName;
    private readonly ThemeVariant? variant = Application.Current!.RequestedThemeVariant;
    private ThemeService themes;
    private readonly List<AutomationLaunch> launches = [];
    private readonly List<string> sessions = [];

    public TrustColourTests()
    {
        new LocalizationService().Apply("en");
        // The four keys #7825 was reproduced with, and every key there is, in one colour. Neither can be read anywhere.
        string[] four = ["WarningBannerBackground", "WarningBannerBorder", "WarningBannerForeground", "ThemeForegroundBrush"];
        foreach (var dark in new[] { false, true })
        {
            Write("Four" + dark, dark, four, 0);
            Write("Every" + dark, dark, ColorKeyMapping.Table.Keys, 8);
        }
        themes = new ThemeService(directory);

        void Write(string id, bool dark, IEnumerable<string> keys, double borders) => File.WriteAllText(Path.Combine(directory, id + ".json"),
            JsonSerializer.Serialize(new
            {
                name = id,
                themeVariant = dark ? "Dark" : "Light",
                colors = keys.ToDictionary(key => key, _ => dark ? "#252526" : "#F0F0F0"),
                placeholderOpacity = 0,
                tabSelectionBorderThickness = borders,
                chromeBorderThickness = borders,
            }));
    }

    public void Dispose()
    {
        themes.Apply("Classic");
        Application.Current!.RequestedThemeVariant = variant;
        foreach (var launch in launches) launch.StopAsync().AsTask().Wait(TimeSpan.FromSeconds(10));
        foreach (var session in sessions)
            if (AutomationEndpoint.For(session, out _) is { Directory: not null } endpoint)
                File.Delete(endpoint.Address + ".lock");
        Directory.Delete(directory, recursive: true);
    }

    private Control Surface(string name)
    {
        switch (name)
        {
            case "consent":
                return new AddinConsentDialog
                {
                    DataContext = new AddinConsentDialogViewModel("Probe", "1.0", "Someone", verifiedPublisher: null, new LocalizationService()),
                };
            case "message box":
                return new MessageBox { Text = "Run code from another computer?", Buttons = MessageBoxButtons.YesNo, Icon = MessageBoxIcon.Warning, IsSecurityPrompt = true };
            // Too long for the window, so it's drawn with a scroll bar (#7962).
            case "long message box":
                return new MessageBox
                {
                    Text = string.Join("\n", Enumerable.Range(1, 100).Select(i => $"Module{i}.bas")),
                    Buttons = MessageBoxButtons.YesNo, Icon = MessageBoxIcon.Warning, IsSecurityPrompt = true,
                };
            case "chat approval":
                var chat = new ChatView(Substitute.For<IHexIdeHost>(), directory);
                ((ChatViewModel)chat.DataContext!).Messages.Add(new ChatMessageViewModel("assistant", "Allow apply_edit on Form1.frm?", isApproval: true));
                return new AddinToolWindowView { DataContext = new AddinToolWindowViewModel("chat", "AI Chat", () => chat) };
            case "automation":
                var grants = new AutomationGrants(RegistrationGrants.All, _ => { });
                grants.OptIn();
                var launch = new AutomationLaunch(grants);
                launches.Add(launch);
                // The same name each time, so the pictures differ only by the theme.
                launch.Start(Session("t-trust-colours"), AutomationRoute.CommandLine);
                return new AutomationPipeSection(launch) { HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
            case "stop automation":
                // As the Tools menu's item is drawn, in place of a menu a headless window can't picture.
                var stop = new MenuItem { Header = "_Stop Automation" };
                CoreLook.SetIndicator(stop);
                return stop;
            case nameof(ProgramPlacesView):
                return new ProgramPlacesView
                {
                    DataContext = new ProgramPlacesViewModel(["C:\\Elsewhere\\Setup.exe"], ["C:\\Project\\Sample.exe"], security: true, new LocalizationService()),
                };
            // With their questions, since a button with no command is disabled and can't take the focus.
            case nameof(LanguageServerLaunchView):
                return new LanguageServerLaunchView { DataContext = new LanguageServerLaunchViewModel("probe", "Probe", "probe.exe --stdio", new LocalizationService()) };
            case nameof(AdapterLaunchView):
                // Long enough to scroll, so its scroll bar is in the picture.
                return new AdapterLaunchView
                {
                    DataContext = new AdapterLaunchViewModel(AdapterCommand.Of("C:\\Project\\launch.json", new DapLaunchConfiguration
                    {
                        Executable = "C:\\Tools\\adapter.exe",
                        Arguments = [.. Enumerable.Range(1, 40).Select(i => $"--option-{i}")],
                        WorkingDirectory = "C:\\Project",
                        Environment = new() { ["NAME"] = "value" },
                        AdapterId = "probe",
                        Launch = JsonSerializer.SerializeToElement(new { }),
                    }), changed: false, new CodeTrustQuestion("  • Module1.bas, marked as downloaded", true), new LocalizationService()),
                };
            case "about's signing keys":
                // On its own, since the rest of the dialog is the theme's to colour.
                var about = new AboutDialog { DataContext = new AboutDialogViewModel(new AboutDialogOptions(), new LocalizationService()) };
                var keys = about.FindControl<StackPanel>("SigningKeys")!;
                ((ContentControl)keys.Parent!).Content = null;
                keys.DataContext = about.DataContext;
                return keys;
            case nameof(AddinRevokedNotice):
                return new AddinRevokedNotice { DataContext = new AddinRevokedNoticeViewModel(["Probe"], new LocalizationService()) };
            case nameof(AddinNotLoadedNotice):
                // Enough of them to scroll, so its scroll bar is in the picture.
                return new AddinNotLoadedNotice
                {
                    DataContext = new AddinNotLoadedNoticeViewModel([.. Enumerable.Range(1, 9).Select(i =>
                        (new AddinInfo("C:\\addins\\probe" + i, "Probe " + i, "", "1", ""), AddinStatus.Untrusted))], new LocalizationService()),
                };
            case nameof(WorkspaceArtifactConsentView):
                return new WorkspaceArtifactConsentView { DataContext = new WorkspaceArtifactConsentViewModel("Probe", "C:\\Project\\probe.json", new LocalizationService()) };
            default:
                return (Control)Activator.CreateInstance(typeof(MainWindow).Assembly.GetTypes().Single(type => type.Name == name))!;
        }
    }

    private string Session(string name)
    {
        sessions.Add(name);
        return name;
    }

    private (PixelSize Size, byte[] Pixels) Draw(string surface, string theme, string? thenTo = null)
    {
        themes.Apply(theme);
        var window = new Window { Width = 620, Height = 700, Content = Surface(surface) };
        window.Show();
        try
        {
            LoudLook.Settle(window);
            // As someone answering by keyboard sees it, with a ring round the button Enter presses.
            ((Control)window.Content!).GetVisualDescendants().OfType<Button>()
                .FirstOrDefault(button => button is { Focusable: true, IsEffectivelyEnabled: true, IsEffectivelyVisible: true })?.Focus(NavigationMethod.Tab);
            LoudLook.Settle(window);
            if (thenTo is not null)
            {
                themes.Apply(thenTo);
                LoudLook.Settle(window);
            }
            using var frame = window.CaptureRenderedFrame()!;
            return Pixels(frame, (Control)window.Content!);
        }
        finally
        {
            window.Close();
            foreach (var launch in launches) launch.StopAsync().AsTask().Wait(TimeSpan.FromSeconds(10));
            launches.Clear();
        }
    }

    // What the surface covers. The window round it is the theme's to colour.
    private static (PixelSize, byte[]) Pixels(WriteableBitmap frame, Control surface)
    {
        var origin = surface.TranslatePoint(default, TopLevel.GetTopLevel(surface)!)!.Value;
        var area = new PixelRect((int)Math.Ceiling(origin.X), (int)Math.Ceiling(origin.Y), (int)surface.Bounds.Width, (int)surface.Bounds.Height);
        return (area.Size, LoudLook.Pixels(frame, area));
    }

    private static int Colours(byte[] pixels) => MemoryMarshal.Cast<byte, uint>(pixels).ToArray().Distinct().Count();

    public static TheoryData<string> Surfaces =>
    [
        "consent", "message box", "long message box", "chat approval", "automation", "stop automation",
        nameof(AddinConsentDialog), nameof(AddinRevokedNotice), nameof(AddinNotLoadedNotice), nameof(TrustChainView), nameof(WorkspaceArtifactConsentView),
        nameof(LanguageServerLaunchView), nameof(AddinOptionsPageView), nameof(AddinsOverviewPageView), nameof(DeveloperPageView),
        nameof(ServerChatToolsPageView), nameof(ProjectConsentsPageView), nameof(WorkspaceArtifactPageView), nameof(LookPageView),
        nameof(ProgramPlacesView), nameof(AdapterLaunchView), "about's signing keys",
    ];

    // The list above is kept by hand, and TrustSurfaceLookTests finds the views from the code and has each one pinned.
    [AvaloniaFact]
    public void Every_pinned_view_is_in_the_list() =>
        ViewLocator.Registered.Values.Select(make => make()).Where(CoreLook.GetPinned).Select(view => view.GetType().Name).Distinct()
            // Drawn as the chat approval, which is what it holds.
            .Except([nameof(AddinToolWindowView)])
            .Should().NotBeEmpty().And.BeSubsetOf(Surfaces.Select(row => row.Data));

    // Or its row here would compare the same picture as the short one.
    [AvaloniaFact]
    public void The_long_message_box_is_drawn_with_a_scroll_bar()
    {
        var window = new Window { Width = 620, Height = 700, Content = Surface("long message box") };
        window.Show();
        try
        {
            LoudLook.Settle(window);
            window.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ScrollBar>()
                .Should().ContainSingle(bar => bar.IsEffectivelyVisible && bar.Bounds.Width > 0 && bar.Bounds.Height > 300);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory, MemberData(nameof(Surfaces))]
    public void No_theme_from_anyone_else_changes_a_pixel_of_a_trust_surface(string surface)
    {
        using var assertions = new AwesomeAssertions.Execution.AssertionScope();
        foreach (var (dark, own) in new[] { (false, "Classic"), (true, "Dark") })
        {
            var (size, expected) = Draw(surface, own);
            size.Width.Should().BePositive();
            size.Height.Should().BePositive();
            Colours(expected).Should().BeGreaterThan(1, "there's something to read");
            foreach (var theme in new[] { "Four", "Every" })
            {
                var drawn = Draw(surface, theme + dark);
                Compare($"{surface} under {theme}, dark: {dark}", (size, expected), drawn);
                Compare($"{surface} when the theme becomes {theme} while it's open, dark: {dark}", (size, expected), Draw(surface, own, theme + dark));
                Compare($"{surface} when {theme} goes back to HexIDE's own, dark: {dark}", (size, expected), Draw(surface, theme + dark, own));
                Compare($"{surface} when {theme} the other way goes back to HexIDE's own, dark: {dark}", (size, expected), Draw(surface, theme + !dark, own));
            }
        }
    }

    // Each question's buttons, opened as its window opens it, under themes that draw the ring in the button's own colour.
    [AvaloniaTheory]
    [InlineData("consent")]
    [InlineData("message box")]
    [InlineData("long message box")]
    [InlineData(nameof(ProgramPlacesView))]
    [InlineData(nameof(LanguageServerLaunchView))]
    [InlineData(nameof(AdapterLaunchView))]
    [InlineData(nameof(AddinRevokedNotice))]
    [InlineData(nameof(AddinNotLoadedNotice))]
    [InlineData(nameof(WorkspaceArtifactConsentView))]
    public void No_theme_hides_which_button_of_a_question_has_the_focus(string surface)
    {
        using var assertions = new AwesomeAssertions.Execution.AssertionScope();
        foreach (var (dark, own) in new[] { (false, "Classic"), (true, "Dark") })
        {
            var expected = Focused(surface, own);
            expected.OnDefault.Pixels.Should().NotEqual(expected.OnAnother.Pixels, "the ring shows where the focus is");
            // One for each ring a theme can bring: its own, with a border width, and HexIDE's in the theme's colours, without.
            foreach (var borders in new[] { 0, 1, 8 })
            {
                var theme = $"Ring{borders}{dark}";
                File.WriteAllText(Path.Combine(directory, theme + ".json"), JsonSerializer.Serialize(new
                {
                    name = theme,
                    themeVariant = dark ? "Dark" : "Light",
                    colors = new Dictionary<string, string> { ["ThemeForegroundBrush"] = expected.Face, ["ControlText"] = expected.Face },
                    chromeBorderThickness = borders,
                }));
                // It lists the folder's themes once.
                themes.Apply(own);
                themes = new ThemeService(directory);
                var drawn = Focused(surface, theme);
                Compare($"{surface} under {theme}, focus on the default button", expected.OnDefault, drawn.OnDefault);
                Compare($"{surface} under {theme}, focus on another button", expected.OnAnother, drawn.OnAnother);
                Compare($"{surface} under {theme}, back in front with the default button focused", expected.BackInFront, drawn.BackInFront);
                // Or the theme hides no ring, and the three above say nothing.
                HidesTheRing(theme).Should().BeTrue($"{theme} hides a ring on a button that isn't in a trust question");
            }
        }
    }

    private sealed record FocusPictures(string Face, (PixelSize Size, byte[] Pixels) OnDefault, (PixelSize Size, byte[] Pixels) OnAnother,
        (PixelSize Size, byte[] Pixels) BackInFront);

    private FocusPictures Focused(string surface, string theme)
    {
        themes.Apply(theme);
        var window = new Window { Width = 620, Height = 700, Content = Surface(surface) };
        IdeDialogChrome.Apply(window);
        var other = new Window { Width = 100, Height = 100, Content = new Button() };
        window.Show();
        try
        {
            LoudLook.Settle(window);
            var content = (Control)window.Content!;
            var first = window.FocusManager!.GetFocusedElement().Should().BeAssignableTo<Button>("the question opens with a button focused").Subject;
            if (content.GetVisualDescendants().OfType<Button>().FirstOrDefault(button => button.IsDefault) is { } enter)
                first.Should().BeSameAs(enter);
            // A message box posts its focus without a ring, which the dialog's chrome leaves alone. Tab and back draws one.
            Tab(until: button => button != first);
            Tab(until: button => button == first);
            var onDefault = Picture();
            Tab(until: button => button != first);
            var onAnother = Picture();
            Tab(until: button => button == first);

            Activate(window, false);
            other.Show();
            Activate(other, true);
            LoudLook.Settle(window);
            window.IsActive.Should().BeFalse();
            Activate(other, false);
            Activate(window, true);
            LoudLook.Settle(window);
            window.IsActive.Should().BeTrue();
            window.FocusManager.GetFocusedElement().Should().BeSameAs(first);
            var face = ((ISolidColorBrush)first.Background!).Color;
            return new FocusPictures($"#{face.R:X2}{face.G:X2}{face.B:X2}", onDefault, onAnother, Picture());

            void Tab(Func<Button, bool> until)
            {
                for (var i = 0; i < 20; i++)
                {
                    window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
                    window.KeyReleaseQwerty(PhysicalKey.Tab, RawInputModifiers.None);
                    LoudLook.Settle(window);
                    if (window.FocusManager.GetFocusedElement() is Button button && until(button)) return;
                }
                throw new InvalidOperationException($"Tab never got there in {surface}.");
            }

            (PixelSize, byte[]) Picture()
            {
                using var frame = window.CaptureRenderedFrame()!;
                return Pixels(frame, content);
            }
        }
        finally
        {
            other.Close();
            window.Close();
        }

        static void Activate(Window window, bool active)
        {
            typeof(WindowBase).GetMethod(active ? "HandleActivated" : "HandleDeactivated", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, null);
            LoudLook.Settle(window);
        }
    }

    private bool HidesTheRing(string theme)
    {
        themes.Apply(theme);
        var button = new Button { Content = "", Width = 100, Height = 40, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
        var window = new Window { Width = 200, Height = 100, Content = new Border { Background = button.Background, Child = button } };
        IdeDialogChrome.Apply(window);
        window.Show();
        try
        {
            LoudLook.Settle(window);
            button.Focus(NavigationMethod.Tab);
            LoudLook.Settle(window);
            button.IsFocused.Should().BeTrue();
            return Avalonia.Controls.Primitives.AdornerLayer.GetAdornerLayer(button)!.Children.OfType<Avalonia.Controls.Shapes.Shape>()
                .Single().Stroke is ISolidColorBrush ring && ring.Color == ((ISolidColorBrush)button.Background!).Color;
        }
        finally
        {
            window.Close();
        }
    }

    private static void Compare(string what, (PixelSize Size, byte[] Pixels) expected, (PixelSize Size, byte[] Pixels) drawn)
    {
        drawn.Size.Should().Be(expected.Size, what);
        if (drawn.Size != expected.Size) return;
        if (what.Contains("automation"))
        {
            // The bar or menu it's in shows through its one-pixel edge, and a theme with borders of its own takes that edge away, so
            // the words move by a pixel. Inside the edge it's the same pixels, wherever they are.
            Inside(drawn).Should().Equal(Inside(expected), what);
            return;
        }
        var differ = Enumerable.Range(0, expected.Pixels.Length / 4)
            .Where(i => !expected.Pixels.AsSpan(i * 4, 4).SequenceEqual(drawn.Pixels.AsSpan(i * 4, 4))).ToList();
        differ.Should().BeEmpty($"{what}: {differ.Count} pixels differ, the first at "
            + (differ.Count == 0 ? "" : $"{differ[0] % expected.Size.Width},{differ[0] / expected.Size.Width}"));
    }

    private static List<uint> Inside((PixelSize Size, byte[] Pixels) picture)
    {
        var pixels = MemoryMarshal.Cast<byte, uint>(picture.Pixels).ToArray();
        return Enumerable.Range(1, picture.Size.Height - 2).SelectMany(y => pixels.Skip(y * picture.Size.Width + 1).Take(picture.Size.Width - 2)).Order().ToList();
    }

    // Without this, a hostile theme that did nothing would pass everything above.
    [AvaloniaFact]
    public void The_hostile_themes_do_hide_what_isnt_a_trust_surface()
    {
        Colours(Draw(nameof(ThemePageView), "Classic").Pixels).Should().BeGreaterThan(10);
        Colours(Draw(nameof(ThemePageView), "EveryFalse").Pixels).Should().BeLessThan(8, "every word on an ordinary page is the colour of the page");
        Colours(Draw(nameof(ThemePageView), "EveryTrue").Pixels).Should().BeLessThan(8);
    }

    [AvaloniaFact]
    public void A_theme_HexIDE_ships_is_used_as_it_is_and_only_a_file_isnt_one()
    {
        object? Own() => Application.Current!.TryGetResource(TrustColours.Key, null, out var found) ? found : null;
        // A file can't take a shipped theme's name.
        File.WriteAllText(Path.Combine(directory, "Dark.json"), """{"themeVariant":"Dark","colors":{"ThemeForegroundBrush":"#252526"}}""");
        var service = new ThemeService(directory);
        foreach (var shipped in new[] { "Classic", "Classic 2000", "Classic 95", "Dark", "Abyss", "HighContrastLight", "HighContrastDark" })
        {
            service.Apply(shipped);
            Own().Should().BeNull(shipped);
        }
        service.Apply("FourFalse");
        Own().Should().BeOfType<TrustColours>();
        service.Apply("Classic");
        Own().Should().BeNull();
    }

    // A pinned control with nowhere to paint its background would have HexIDE's text on the theme's.
    [AvaloniaFact]
    public void Every_control_that_changes_a_grant_sits_on_a_background_of_HexIDEs_own()
    {
        foreach (var page in new Control[] { new EnvironmentGeneralPageView(), new DeveloperPageView(), new AddinOptionsPageView() })
        {
            var marked = page.GetLogicalDescendants().OfType<Control>().Where(AutomationGuard.GetIsSecurityGrant).ToList();
            marked.Should().NotBeEmpty(page.GetType().Name);
            marked.Should().AllSatisfy(control => control.GetSelfAndLogicalAncestors().OfType<StyledElement>()
                .Any(each => CoreLook.GetPinned(each) && CoreLook.CanPaint(each)).Should().BeTrue($"{control.GetType().Name} in {page.GetType().Name}"));
        }
        typeof(MainWindow).Assembly.GetTypes().Where(type => type.Name.EndsWith("PageView", StringComparison.Ordinal) && typeof(Control).IsAssignableFrom(type))
            .Select(type => (Control)Activator.CreateInstance(type)!)
            .Where(page => page.GetLogicalDescendants().OfType<Control>().Any(AutomationGuard.GetIsSecurityGrant)).Select(page => page.GetType())
            .Should().BeSubsetOf([typeof(EnvironmentGeneralPageView), typeof(DeveloperPageView), typeof(AddinOptionsPageView), typeof(ServerChatToolsPageView)]);
    }

    [AvaloniaFact]
    public void The_form_design_surface_alone_keeps_the_themes_colours()
    {
        var surface = new HexIDE.VisualDesigner.FormEditView().GetLogicalDescendants().OfType<ThemeVariantScope>().Single();
        CoreLook.GetFollowsTheme(surface).Should().BeTrue();
        Directory.EnumerateFiles(Path.Combine(RepoTree.Root(), "IDE", "HexIDE"), "*.*", SearchOption.AllDirectories)
            .Where(file => file.EndsWith(".axaml", StringComparison.Ordinal) || file.EndsWith(".cs", StringComparison.Ordinal))
            .Where(file => File.ReadAllText(file) is var text && (text.Contains("CoreLook.FollowsTheme=") || text.Contains("SetFollowsTheme(")))
            .Select(Path.GetFileName).Should().BeEquivalentTo(["FormEditView.axaml", "CoreLook.cs"], "nothing a person decides trust from may opt out");
    }

    [AvaloniaTheory]
    [InlineData("chromeBorderThickness")]
    [InlineData("tabSelectionBorderThickness")]
    public void A_border_wide_enough_to_push_things_out_of_the_window_is_refused(string field)
    {
        ReadPack(8).Should().NotThrow();
        ReadPack(9).Should().Throw<HexIDE.Profiles.ProfileLoadException>();

        Action ReadPack(double thickness) => () => ThemeService.PrepareProfileTheme("profile",
            new HexIDE.Profiles.ProfilePayload("theme.json", JsonDocument.Parse($$"""{"colors":{},"{{field}}":{{thickness}}}""").RootElement));
    }
}
