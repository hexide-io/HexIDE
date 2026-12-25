using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;
using HexIDE.Addins;
using HexIDE.AIChat.Views;
using HexIDE.Automation;
using HexIDE.Automation.Pipe;
using HexIDE.Dap;
using HexIDE.Debugging;
using HexIDE.Dialogs;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Integration.Tests.Looks;
using HexIDE.Localization;
using HexIDE.Looks;
using HexIDE.Profiles;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Integration.Tests.Localization;

/// <summary>
/// HexIDE's own questions keep HexIDE's own words, whichever profile is chosen. These are the ones with a window of their own, the
/// settings beside them, what says that a tool is driving the IDE, and what every message box's buttons say. Each is drawn, and all the
/// text in it read. <c>QuestionBoxWordsTests</c> has the ones asked in a message box.
/// </summary>
public sealed partial class QuestionWordsTests : IDisposable
{
    private const string Mark = "changed: ";
    private readonly string root = ResolvedTemp.CreateDirectory("hexide-words-");
    private readonly List<AutomationLaunch> launches = [];
    private readonly List<string> sessions = [];

    public void Dispose()
    {
        new LocalizationService().Apply("en");
        foreach (var launch in launches) launch.StopAsync().AsTask().Wait(TimeSpan.FromSeconds(10));
        foreach (var session in sessions)
            if (AutomationEndpoint.For(session, out _) is { Directory: not null } endpoint)
                File.Delete(endpoint.Address + ".lock");
        try { Directory.Delete(root, recursive: true); } catch (IOException) { }
    }

    // Every question, by the class that asks it, in each form it takes.
    private static readonly Dictionary<string, Func<LocalizationService, string, IEnumerable<object>>> Questions = new()
    {
        [nameof(AddinConsentDialogViewModel)] = (words, _) =>
        [
            new AddinConsentDialogViewModel("Probe", "1.0", "Someone", verifiedPublisher: null, words),
            new AddinConsentDialogViewModel("", "1.0", "", verifiedPublisher: "Someone", words),
            new AddinConsentDialogViewModel("Probe", "1.0", "Someone", null, words, unrecognisedRootFingerprint: "AB:CD"),
            new AddinConsentDialogViewModel("Probe", "1.0", "Someone", null, words, unrecognisedRootFingerprint: "AB:CD", unrecognisedRootIsRetired: true),
        ],
        [nameof(AdapterLaunchViewModel)] = (words, _) => new[] { false, true }.Select(changed => new AdapterLaunchViewModel(
            AdapterCommand.Of("C:\\Project\\launch.json", new DapLaunchConfiguration
            {
                Executable = "\\\\203.0.113.9\\tools\\adapter.exe",
                Arguments = ["--option"],
                WorkingDirectory = "C:\\Project",
                Environment = new() { ["NAME"] = "value", ["GONE"] = null },
                AdapterId = "probe",
                Launch = JsonSerializer.SerializeToElement(new { }),
            }), changed, new CodeTrustQuestion("  • Module1.bas", true), words)),
        [nameof(LanguageServerLaunchViewModel)] = (words, _) => [new LanguageServerLaunchViewModel("probe", "Probe", "probe.exe --stdio", words)],
        [nameof(ProgramPlacesViewModel)] = (words, _) =>
        [
            new ProgramPlacesViewModel(["C:\\Elsewhere\\Setup.exe"], ["C:\\Project\\Sample.exe"], security: true, words),
            new ProgramPlacesViewModel([], ["C:\\Project\\Sample.exe"], security: true, words),
            ProgramPlacesViewModel.ForSwitches("Sample", ["/OUT:elsewhere.exe"], words),
        ],
        [nameof(WorkspaceArtifactConsentViewModel)] = (words, _) => [new WorkspaceArtifactConsentViewModel("Probe", "C:\\Project\\probe.json", words)],
        // Asked in the chat, so all of the chat is read.
        [nameof(ChatMessageViewModel)] = (words, folder) =>
        {
            var chat = new ChatView(Substitute.For<IHexIdeHost>(), folder);
            foreach (var message in new[]
            {
                new ChatMessageViewModel("assistant", string.Format(words.GetString("Str.AIChat.AllowReplace"), "Form1.frm"), isApproval: true),
                new ChatMessageViewModel("assistant", words.GetString("Str.AIChat.EgressConfirm"), isEgressConfirmation: true),
            })
                ((ChatViewModel)chat.DataContext!).Messages.Add(message);
            return [chat];
        },
    };

    [GeneratedRegex(@"\bclass\s+(\w+)[^{;]*\bISecurityPrompt\b")]
    private static partial Regex Asks();

    // From the source, so one in an assembly this project doesn't reference counts too.
    [Fact]
    public void Every_question_with_a_window_of_its_own_is_here() =>
        Directory.EnumerateFiles(Path.Combine(RepoTree.Root(), "IDE"), "*.cs", SearchOption.AllDirectories)
            .Where(file => !Path.GetRelativePath(RepoTree.Root(), file).Split('/', '\\').Any(name => name is "obj" or "bin" || name.Contains("Test")))
            .SelectMany(file => Asks().Matches(File.ReadAllText(file)).Select(match => match.Groups[1].Value))
            .Order(StringComparer.Ordinal).Should().Equal(Questions.Keys.Order(StringComparer.Ordinal),
                "a question only a person answers has its words checked here: add it to Questions, in each form it takes");

    public static TheoryData<string, string> EachQuestion() => InEachLanguage(Questions.Keys);

    private static TheoryData<string, string> InEachLanguage(IEnumerable<string> names)
    {
        var data = new TheoryData<string, string>();
        foreach (var name in names)
            foreach (var language in new[] { "en", "de", "fr-CA" })
                data.Add(name, language);
        return data;
    }

    [AvaloniaTheory]
    [MemberData(nameof(EachQuestion))]
    public void A_question_keeps_HexIDEs_words_whichever_profile_is_chosen(string question, string language) =>
        SameWords(language, words => Questions[question](words, root).Select(asked => asked is Control control ? control : Viewed(asked)));

    [AvaloniaTheory]
    [InlineData("en")]
    [InlineData("de")]
    [InlineData("fr-CA")]
    public void Every_message_boxs_buttons_keep_HexIDEs_words(string language) =>
        SameWords(language, _ => Enum.GetValues<MessageBoxButtons>().Select(buttons =>
            new MessageBox { Text = "Run it?", Buttons = buttons, Icon = MessageBoxIcon.Warning, IsSecurityPrompt = true }));

    // The settings that allow something: each control marked as one, with all that keeps the core look round it.
    [AvaloniaTheory]
    [InlineData("en")]
    [InlineData("de")]
    [InlineData("fr-CA")]
    public void A_setting_that_allows_something_keeps_HexIDEs_words(string language)
    {
        var marked = 0;
        SameWords(language, _ => ViewLocator.Registered.Values.Select(make => make()).Where(view => view is not HexIDE.VisualDesigner.FormEditView)
            .SelectMany(view => LoudLook.Everything(view).OfType<Control>().Where(AutomationGuard.GetIsSecurityGrant).Take(1).Select(_ => view)),
            view =>
            {
                var grants = LoudLook.Everything(view).OfType<Control>().Where(AutomationGuard.GetIsSecurityGrant).ToList();
                marked += grants.Count;
                return grants.Select(grant => (StyledElement)grant.GetSelfAndLogicalAncestors().OfType<Control>().Last(CoreLook.GetPinned)).Distinct();
            });
        marked.Should().BeGreaterThan(4, "the pages hold settings that are marked");
    }

    [AvaloniaTheory]
    [InlineData("en")]
    [InlineData("de")]
    [InlineData("fr-CA")]
    public void What_says_a_tool_is_driving_the_IDE_keeps_HexIDEs_words(string language)
    {
        var session = "t-words-" + Guid.NewGuid().ToString("N")[..8];
        sessions.Add(session);
        var grants = new AutomationGrants(RegistrationGrants.All, _ => { });
        grants.OptIn();
        var launch = new AutomationLaunch(grants);
        launches.Add(launch);
        launch.Start(session, AutomationRoute.CommandLine);

        SameWords(language, _ => [new AutomationPipeSection(launch)]);
    }

    // What HexIDE says when it won't do something, and what no window above shows in every state it has.
    [AvaloniaTheory]
    [InlineData("en")]
    [InlineData("de")]
    [InlineData("fr-CA")]
    public void Each_text_a_profile_may_not_change_is_HexIDEs_own(string language)
    {
        var (own, under) = (new LocalizationService(), new LocalizationService(EveryTextChanged()));
        own.Apply(language);
        under.Apply(language);

        var kept = English().Keys.Where(BrandText.KeptFromProfiles).ToList();
        foreach (var family in BrandText.QuestionFamilies)
            kept.Should().Contain(key => RegistrationGrant.Matches(family, key), $"{family} names no text HexIDE has");
        kept.Where(key => under.GetString(key) != own.GetString(key)).Should().BeEmpty();
        English().Keys.Except(kept).Except(BrandText.ProtectedKeys).Where(key => !under.GetString(key).StartsWith(Mark, StringComparison.Ordinal))
            .Should().BeEmpty("a profile still changes every other text");
    }

    [AvaloniaFact]
    public void A_persons_own_translation_and_a_products_name_still_show_in_a_question()
    {
        const string key = "Str.AdapterLaunch.Question", untouched = "Str.Options.Environment.WhenStarts.StartAutomationRisk";
        var mine = Substitute.For<IUserTranslationsService>();
        mine.GetOverrides(Arg.Any<string>()).Returns(new Dictionary<string, string>());
        mine.GetOverrides("de").Returns(new Dictionary<string, string> { [key] = "Mit HexIDE starten?" });
        var product = new DistributionIdentity("acme", "Acme Studio");

        var words = new LocalizationService(EveryTextChanged(), mine, identity: product);

        words.GetStringFrom("de", key).Should().Be("Mit Acme Studio starten?");
        var shipped = new LocalizationService().GetStringFrom("de", untouched);
        words.GetStringFrom("de", untouched).Should().Be(shipped.Replace("HexIDE", "Acme Studio", StringComparison.Ordinal));
    }

    private static Control Viewed(object asked)
    {
        var view = ViewLocator.Registered[asked.GetType()]();
        view.DataContext = asked;
        return view;
    }

    /// <summary>
    /// Draws what <paramref name="make"/> makes with HexIDE's texts and again under the profile, and compares all it says. Once with
    /// room for it, and once in a window too low, where it scrolls whatever the machine's fonts.
    /// </summary>
    private void SameWords(string language, Func<LocalizationService, IEnumerable<Control>> make, Func<Control, IEnumerable<StyledElement>>? part = null)
    {
        foreach (var height in new[] { 700, 120 })
        {
            var own = Read(new LocalizationService(), height);
            var under = Read(new LocalizationService(EveryTextChanged()), height);

            own.Should().HaveCountGreaterThan(2, "there's something to read");
            under.Should().Equal(own);
        }

        List<string> Read(LocalizationService words, int height)
        {
            words.Apply(language);
            return [.. make(words).ToList().SelectMany(control => Drawn(control, height))];
        }

        List<string> Drawn(Control control, int height)
        {
            var window = new Window { Width = 620, Height = height, Content = control };
            window.Show();
            try
            {
                LoudLook.Settle(window);
                var said = (part?.Invoke(control) ?? [control]).SelectMany(LoudLook.Everything).SelectMany(Said);
                return [.. ((control.DataContext as IDialog)?.Title is { } title ? [title] : Array.Empty<string>()).Concat(said).Where(text => text.Length > 0)];
            }
            finally { window.Close(); }
        }
    }

    private static IEnumerable<string> Said(StyledElement element)
    {
        if (element is TextBlock text)
            yield return text.Inlines is { Count: > 0 } inlines ? string.Concat(inlines.OfType<Run>().Select(run => run.Text)) : text.Text ?? "";
        if (element is TextBox box)
        {
            yield return box.Text ?? "";
            yield return box.PlaceholderText ?? "";
        }
        if (element is ContentControl { Content: string content }) yield return content;
        if (element is HeaderedContentControl { Header: string header }) yield return header;
        if (element is HeaderedItemsControl { Header: string item }) yield return item;
        if (element is Control control)
        {
            if (ToolTip.GetTip(control) is string tip) yield return tip;
            yield return AutomationProperties.GetName(control) ?? "";
            yield return AutomationProperties.GetHelpText(control) ?? "";
            foreach (var menu in new[] { control.ContextMenu?.Items, (control.ContextFlyout as MenuFlyout)?.Items })
                foreach (var entry in menu?.OfType<MenuItem>() ?? [])
                    yield return entry.Header as string ?? "";
        }
    }

    private static Dictionary<string, string> English() => JsonSerializer.Deserialize(
        File.ReadAllText(Path.Combine(RepoTree.Root(), "IDE/HexIDE/Localization/Packs/en.json")), LocalizationJsonContext.Default.LanguagePackRecord)!.Strings!;

    /// <summary>A profile that changes every text HexIDE has, in each language these are drawn in.</summary>
    private ProfileSnapshot EveryTextChanged()
    {
        var folder = Directory.CreateDirectory(Path.Join(root, "custom")).FullName;
        var languages = new Dictionary<string, string>();
        foreach (var language in new[] { "en", "de", "fr" })
        {
            languages[language] = language + ".json";
            File.WriteAllText(Path.Join(folder, languages[language]), JsonSerializer.Serialize(new LanguagePackRecord(language, null,
                English().ToDictionary(text => text.Key, text => Mark + text.Value)), LocalizationJsonContext.Default.LanguagePackRecord));
        }
        File.WriteAllText(Path.Join(folder, "profile.json"),
            JsonSerializer.Serialize(new { schemaVersion = 1, id = "custom", languageOverrides = languages }));
        return new ProfileResolver(root, root).Resolve(folder)!;
    }
}
