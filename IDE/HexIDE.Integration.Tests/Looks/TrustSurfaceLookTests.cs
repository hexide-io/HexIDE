using System.Reflection;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Addins;
using HexIDE.AIChat.Views;
using HexIDE.Automation;
using HexIDE.Automation.Pipe;
using HexIDE.Dialogs;
using HexIDE.Forms.ViewModels;
using HexIDE.Forms.ViewModels.Options;
using HexIDE.Forms.Views;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Looks;
using HexIDE.Menus;
using HexIDE.VisualDesigner;

namespace HexIDE.Integration.Tests.Looks;

/// <summary>
/// What a person reads to decide whether to trust something, takes trust back with, or learns from that the IDE is being driven
/// keeps the core look (#7491, <c>ide-looks</c>). The surfaces are read from the code, so a new one that isn't pinned fails here.
/// </summary>
public sealed partial class TrustSurfaceLookTests : IDisposable
{
    private static readonly Assembly Ide = typeof(MainViewViewModel).Assembly;

    // Pages where a person takes back what they granted, which hold neither trust wording nor a grant to find them by.
    private static readonly Type[] TakesTrustBack =
        [typeof(ProjectConsentsPageViewModel), typeof(WorkspaceArtifactPageViewModel), typeof(ServerChatToolsPageViewModel), typeof(LookPageViewModel)];

    private readonly List<AutomationLaunch> launches = [];
    private readonly List<string> sessions = [];

    public void Dispose()
    {
        foreach (var launch in launches) launch.StopAsync().AsTask().Wait(TimeSpan.FromSeconds(10));
        foreach (var session in sessions)
            if (AutomationEndpoint.For(session, out _) is { Directory: not null } endpoint)
                File.Delete(endpoint.Address + ".lock");
    }

    private AutomationLaunch Launch()
    {
        var grants = new AutomationGrants(RegistrationGrants.All, _ => { });
        grants.OptIn();
        var launch = new AutomationLaunch(grants);
        launches.Add(launch);
        return launch;
    }

    private string Session()
    {
        var session = "t-" + Guid.NewGuid().ToString("N")[..12];
        sessions.Add(session);
        return session;
    }

    // Prompts whose view the IDE doesn't choose, each with what keeps it in the core look. They're in assemblies that can't name
    // CoreLook, so whatever hosts them pins them.
    private static readonly Dictionary<string, string> PinnedByTheirHost = new()
    {
        ["ChatMessageViewModel"] = "AI Chat's approvals, in its tool window: An_approval_in_AI_Chat_draws_in_the_core_look",
    };

    private static string[] Directories(string file) => Path.GetRelativePath(RepoTree.Root(), file).Split('/', '\\');

    /// <summary>The source of every project the IDE ships, whether or not this one references it.</summary>
    private static IEnumerable<string> ShippedSource(string pattern) =>
        Directory.EnumerateFiles(Path.Combine(RepoTree.Root(), "IDE"), pattern, SearchOption.AllDirectories)
            .Where(file => !Directories(file).Any(name => name is "obj" or "bin" || name.Contains("Test")));

    /// <summary>The IDE's own source, whose types this project can name.</summary>
    private static IEnumerable<string> Source(string pattern) => ShippedSource(pattern).Where(file => Directories(file)[1] == "HexIDE");

    [GeneratedRegex(@"\bclass\s+(\w+)[^{;]*\bISecurityPrompt\b")]
    private static partial Regex PromptClass();

    private static bool SaysAVerdict(string file)
    {
        var text = File.ReadAllText(file);
        return BrandText.TrustVerdictKeys.Any(key => Regex.IsMatch(text, Regex.Escape(key) + @"(?![\w.])"));
    }

    /// <summary>The view models whose views decide or take back trust, with why each is one.</summary>
    private static Dictionary<Type, string> TrustViewModels()
    {
        var found = new Dictionary<Type, string>();
        foreach (var type in Ide.GetTypes().Where(type => type is { IsClass: true, IsAbstract: false } && typeof(ISecurityPrompt).IsAssignableFrom(type)))
            found[type] = "it's a security prompt";
        var named = Ide.GetTypes().Where(type => !type.IsNested).ToLookup(type => type.Name);
        foreach (var file in Source("*ViewModel.cs").Where(SaysAVerdict))
            foreach (var type in named[Path.GetFileNameWithoutExtension(file)])
                found.TryAdd(type, "it says a trust verdict");
        foreach (var type in TakesTrustBack)
            found.TryAdd(type, "it's where a grant is taken back");
        // Its verdict is the window's title, which The_unsigned_add_ins_notice_is_the_windows_own_title covers.
        found.Remove(typeof(MainViewViewModel)).Should().BeTrue("the main window's notice is read from its source");
        return found;
    }

    [AvaloniaFact]
    public void Every_view_a_person_decides_trust_from_is_pinned_and_draws_in_the_core_look()
    {
        var surfaces = TrustViewModels();
        // A scan that found nothing would pass.
        surfaces.Keys.Should().Contain([typeof(AddinConsentDialogViewModel), typeof(AddinRevokedNoticeViewModel),
            typeof(WorkspaceArtifactConsentViewModel), typeof(LanguageServerLaunchViewModel)]);

        var views = surfaces.ToDictionary(surface => ViewLocator.Registered[surface.Key]().GetType(), surface => surface.Value);
        foreach (var file in Source("*.axaml").Where(SaysAVerdict))
            views.TryAdd(Ide.GetTypes().Single(type => type.Name == Path.GetFileNameWithoutExtension(file)), "it says a trust verdict");
        views.Keys.Should().Contain([typeof(TrustChainView), typeof(HexIDE.Forms.Views.Options.AddinOptionsPageView)]);

        var templated = 0;
        foreach (var (type, why) in views)
        {
            var view = (Control)Activator.CreateInstance(type)!;
            CoreLook.GetPinned(view).Should().BeTrue($"{type.Name} must keep the core look: {why}");
            var window = LoudLook.Show(new HeaderedContentControl { Content = view });
            try
            {
                var everything = LoudLook.Everything(view);
                everything.Where(LoudLook.Reached).Select(element => element.GetType().Name).Should().BeEmpty($"{type.Name} must keep the core look: {why}");
                view.GetValue(TemplatedControl.FontSizeProperty).Should().NotBe(LoudLook.FontSize);
                templated += everything.OfType<TemplatedControl>().Count(control => LookRules.ThemeTypes.Contains(control.GetType()));
            }
            finally { window.Close(); }
        }
        templated.Should().BeGreaterThan(20, "the views hold controls the look themes");
    }

    // An add-in's assembly can ask a security question too, and AI Chat's does, inside the main window. Read from the source, so
    // an assembly this project doesn't reference can't hide one.
    [Fact]
    public void Every_security_prompt_in_any_shipped_assembly_is_pinned_by_its_view_or_its_host()
    {
        var prompts = ShippedSource("*.cs").SelectMany(file => PromptClass().Matches(File.ReadAllText(file)).Select(match => match.Groups[1].Value)).ToList();
        prompts.Should().Contain(["AddinConsentDialogViewModel", "ChatMessageViewModel"], "a scan that found nothing would pass");

        var viewed = ViewLocator.Registered.Keys.Select(type => type.Name).ToHashSet();
        foreach (var prompt in prompts)
            (viewed.Contains(prompt) || PinnedByTheirHost.ContainsKey(prompt)).Should().BeTrue(
                $"{prompt} is a security prompt with no view in ViewLocator, so say in PinnedByTheirHost what keeps it in the core look, with a test");
        PinnedByTheirHost.Keys.Should().BeSubsetOf(prompts, "an entry for a prompt that's gone hides the next one of its name");

        ShippedSource("*.cs").Concat(ShippedSource("*.axaml")).Where(SaysAVerdict).Select(file => Directories(file)[1]).Distinct()
            .Should().Equal(["HexIDE"], "the views below are read from the IDE's own project, so a trust verdict said elsewhere needs its own case");
    }

    [AvaloniaFact]
    public void An_approval_in_AI_Chat_draws_in_the_core_look()
    {
        var directory = Directory.CreateTempSubdirectory("hexide-look-chat-").FullName;
        var chat = new ChatView(Substitute.For<IHexIdeHost>(), directory);
        var model = (ChatViewModel)chat.DataContext!;
        model.Messages.Add(new ChatMessageViewModel("assistant", "Allow apply_edit on Form1.frm?", isApproval: true));
        var tool = new AddinToolWindowViewModel("chat", "AI Chat", () => chat);
        var window = LoudLook.Show(new HeaderedContentControl { Content = new AddinToolWindowView { DataContext = tool } });
        try
        {
            var everything = LoudLook.Everything(chat);
            var buttons = everything.OfType<Button>().Where(button => button.DataContext is ISecurityPrompt { IsSecurityPrompt: true }
                && button.IsEffectivelyVisible).ToList();
            buttons.Should().HaveCountGreaterThan(1, "the approval shows its answers");
            everything.Where(LoudLook.Reached).Select(element => element.GetType().Name).Should().BeEmpty();
            buttons.Should().AllSatisfy(button => button.FontSize.Should().NotBe(LoudLook.FontSize));
        }
        finally
        {
            window.Close();
            Directory.Delete(directory, recursive: true);
        }
    }

    [AvaloniaFact]
    public void Every_control_that_changes_a_grant_is_pinned_wherever_its_page_is()
    {
        var grants = Ide.GetTypes().Where(type => type.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Any(member => member.GetCustomAttribute<SecurityGrantAttribute>() is not null)).ToList();
        grants.Should().Contain([typeof(AddinOptionsPageViewModel), typeof(DeveloperPageViewModel), typeof(EnvironmentGeneralPageViewModel)]);

        foreach (var model in grants.Where(ViewLocator.Registered.ContainsKey))
        {
            var view = ViewLocator.Registered[model]();
            var window = LoudLook.Show(view);
            try
            {
                var marked = LoudLook.Everything(view).OfType<Control>().Where(AutomationGuard.GetIsSecurityGrant).ToList();
                marked.Should().NotBeEmpty($"{view.GetType().Name} shows the grant {model.Name} holds");
                marked.Should().AllSatisfy(control => CoreLook.GetPinned(control).Should().BeTrue());
                marked.SelectMany(LoudLook.Everything).Where(LoudLook.Reached).Should().BeEmpty();
            }
            finally { window.Close(); }
        }
    }

    [AvaloniaFact]
    public void A_message_box_is_pinned_only_when_it_asks_a_security_question()
    {
        foreach (var security in new[] { false, true })
        {
            var box = new MessageBox { Text = "x", Buttons = MessageBoxButtons.YesNo, Icon = MessageBoxIcon.Warning, IsSecurityPrompt = security };
            var window = LoudLook.Show(box);
            try
            {
                var buttons = box.GetVisualDescendants().OfType<Button>().ToList();
                buttons.Should().HaveCountGreaterThan(1);
                buttons.Should().AllSatisfy(button => LoudLook.Reached(button).Should().Be(!security));
            }
            finally { window.Close(); }
        }
    }

    // A look may style no kind of window, and the main window draws no title bar of its own in the chrome. So no look reaches the
    // notice that unsigned add-ins may load, which is part of the title.
    [AvaloniaFact]
    public async Task The_unsigned_add_ins_notice_is_the_windows_own_title()
    {
        LookRules.ThemeTypes.Should().NotContain(type => typeof(TopLevel).IsAssignableFrom(type));
        await using var owned = new RealComposition();
        var window = new MainWindow { DataContext = owned.Composition.Root };
        window.Title.Should().Be(owned.Composition.Root.WindowTitle);
        window.ExtendClientAreaToDecorationsHint.Should().BeFalse("a title bar drawn in the window would be the chrome's, and a look's");
        window.WindowDecorations.Should().Be(WindowDecorations.Full);
        Source("*.axaml").Concat(Source("*.cs")).Where(file => File.ReadAllText(file).Contains("Str.MainWindow.UnsignedAddinsNotice"))
            .Select(Path.GetFileName).Should().BeEquivalentTo(["MainViewViewModel.cs", "BrandText.cs"], "it's shown nowhere else");
        window.DataContext = null;
    }

    [AvaloniaFact]
    public void Every_control_that_shows_automation_is_an_indicator_and_draws_in_the_core_look()
    {
        Type[] states = [typeof(AutomationLaunch), typeof(AutomationServerStatus)];
        var shows = Ide.GetTypes().Where(type => typeof(Control).IsAssignableFrom(type)
            && type.GetFields(BindingFlags.NonPublic | BindingFlags.Instance).Any(field => states.Contains(field.FieldType))).ToList();
        shows.Should().BeEquivalentTo([typeof(AutomationPipeSection), typeof(AutomationStatusSection)], "a new one needs a case below");

        var launch = Launch();
        var pipe = new AutomationPipeSection(launch);
        var status = new AutomationServerStatus();
        var server = new AutomationStatusSection(status);
        var loud = new MenuItem { Header = "Another" };
        var neighbour = new Border { Width = 50, Height = 20, ContextMenu = new ContextMenu { Items = { loud } } };
        var window = LoudLook.Show(new HeaderedContentControl { Content = new StackPanel { Children = { pipe, server, neighbour } } });
        try
        {
            launch.Start(Session(), AutomationRoute.CommandLine).Should().NotBeNull();
            LoudLook.Settle(window);

            foreach (var section in new Control[] { pipe, server })
            {
                section.GetValue(CoreLook.IndicatorProperty).Should().BeTrue();
                CoreLook.GetPinned(section).Should().BeTrue();
                LoudLook.Everything(section).Where(LoudLook.Reached).Should().BeEmpty();
            }
            pipe.IsEffectivelyVisible.Should().BeTrue();
            pipe.Bounds.Width.Should().BePositive();
            pipe.Bounds.Height.Should().BePositive();

            neighbour.ContextMenu.Open(neighbour);
            LoudLook.Settle(window);
            LoudLook.Reached(loud).Should().BeTrue("the look reaches a context menu beside the section");
            neighbour.ContextMenu.Close();
            pipe.ContextMenu!.Open(pipe);
            LoudLook.Settle(window);
            pipe.ContextMenu.IsOpen.Should().BeTrue();
            LoudLook.Everything(pipe.ContextMenu).Where(LoudLook.Reached).Should().BeEmpty("Stop is in the section's menu");
            pipe.StopItem.FontSize.Should().Be(window.FontSize);
            pipe.StopItem.Bounds.Height.Should().BePositive();
            pipe.ContextMenu.Close();
        }
        finally { window.Close(); }
    }

    // The look HexIDE ships draws the whole menu that holds it, by templates of its own.
    [AvaloniaFact]
    public async Task Stop_Automation_is_shown_whole_under_the_shipped_look()
    {
        // Its text is the language's.
        new HexIDE.Localization.LocalizationService().Apply("en");
        await using var owned = new RealComposition();
        var vm = owned.Composition.Root;
        var launch = Launch();
        vm.UseAutomationLaunch(launch);
        launch.Start(Session(), AutomationRoute.CommandLine).Should().NotBeNull();
        using var renderer = new MenuRenderer(vm);
        var (tools, stop) = (renderer.NamedItems["ToolsMenuItem"], renderer.NamedItems["StopAutomationMenuItem"]);
        var window = LoudLook.Show(renderer.Menu, look: RetroLookTests.Look());
        try
        {
            tools.Open();
            LoudLook.Settle(window);

            stop.IsEffectivelyVisible.Should().BeTrue();
            // In its core template, which the look renames the parts of, and with all of its text.
            var parts = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(stop).OfType<Control>().ToList();
            parts.Should().Contain(part => part.Name == "root");
            var text = parts.OfType<TextBlock>().First(part => !string.IsNullOrWhiteSpace(part.Text));
            text.IsEffectivelyVisible.Should().BeTrue();
            text.Bounds.Width.Should().BeGreaterThanOrEqualTo(Math.Floor(text.DesiredSize.Width)).And.BePositive();
            foreach (var around in Avalonia.VisualTree.VisualExtensions.GetVisualAncestors(stop).OfType<Control>())
            {
                around.Opacity.Should().Be(1, "{0} holds it", around);
                if (around.ClipToBounds)
                    new Rect(around.Bounds.Size).Contains(new Rect(stop.TranslatePoint(default, around)!.Value, stop.Bounds.Size)).Should().BeTrue("{0} clips it", around);
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task Stop_Automation_in_the_Tools_menu_keeps_the_core_look_and_the_menus_around_it_take_the_looks()
    {
        await using var owned = new RealComposition();
        var vm = owned.Composition.Root;
        var launch = Launch();
        vm.UseAutomationLaunch(launch);
        launch.Start(Session(), AutomationRoute.CommandLine).Should().NotBeNull();
        using var renderer = new MenuRenderer(vm);
        var tools = renderer.NamedItems["ToolsMenuItem"];
        var stop = renderer.NamedItems["StopAutomationMenuItem"];
        var window = LoudLook.Show(renderer.Menu);
        try
        {
            tools.Open();
            LoudLook.Settle(window);
            tools.IsSubMenuOpen.Should().BeTrue();

            stop.GetValue(CoreLook.IndicatorProperty).Should().BeTrue();
            LoudLook.Everything(stop).Where(LoudLook.Reached).Should().BeEmpty();
            stop.FontSize.Should().Be(window.FontSize);
            stop.IsEffectivelyVisible.Should().BeTrue();
            stop.Bounds.Height.Should().BePositive();
            var others = tools.Items.OfType<MenuItem>().Where(item => item != stop && item.IsVisible).ToList();
            others.Should().NotBeEmpty().And.AllSatisfy(item => LoudLook.Reached(item).Should().BeTrue());

            // The menus that make their own items' theme base it on the look's, not on the application's, once they're shown.
            var look = window.FindResource(typeof(MenuItem));
            look.Should().NotBeSameAs(LoudLook.Core(typeof(MenuItem)));
            var made = Descendants(renderer.Menu).Where(item => item.ItemContainerTheme is not null && item.GetVisualParent() is not null
                || item.ItemContainerTheme is not null && ((ILogical)item).IsAttachedToLogicalTree).ToList();
            made.Should().HaveCountGreaterThan(1, "File's recent projects and Run's choices are two");
            made.Should().AllSatisfy(item => item.ItemContainerTheme!.BasedOn.Should().BeSameAs(look));
        }
        finally { window.Close(); }

        static IEnumerable<MenuItem> Descendants(ItemsControl menu) =>
            menu.Items.OfType<MenuItem>().SelectMany(item => Descendants(item).Prepend(item));
    }

    [AvaloniaFact]
    public void The_form_design_surface_is_pinned()
    {
        var surface = new FormEditView().GetLogicalDescendants().OfType<ThemeVariantScope>().Should().ContainSingle().Subject;
        CoreLook.GetPinned(surface).Should().BeTrue("a form's controls are VB6's, drawn as they'll run");
    }
}
