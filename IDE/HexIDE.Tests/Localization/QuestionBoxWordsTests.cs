using System.Text.Json;
using System.Text.RegularExpressions;
using HexIDE.Addins;
using HexIDE.Debugging;
using HexIDE.Events;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Profiles;
using HexIDE.Projects;
using HexIDE.Runtime.Making;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Sidecar;
using HexIDE.Tests.Infrastructure;
using HexIDE.Tests.Projects;

namespace HexIDE.Tests.Localization;

/// <summary>
/// HexIDE's own questions keep HexIDE's own words, whichever profile is chosen. These are the ones asked in a message box, each asked
/// by the code that asks it; <c>QuestionWordsTests</c> has the ones with a window of their own, and what every box's buttons say.
/// </summary>
public sealed class QuestionBoxWordsTests : IDisposable
{
    private readonly string root = ResolvedTemp.CreateDirectory("hexide-question-");
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();
    private readonly EventBus events = new();
    private readonly List<string> shown = [];
    private Func<MessageBoxResult> answer = () => MessageBoxResult.No;

    public QuestionBoxWordsTests()
    {
        windows.MessageBox(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>(),
            Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>()).Returns(call =>
        {
            if (!call.ArgAt<MessageBoxLayout>(5).HasFlag(MessageBoxLayout.SecurityPrompt))
                return MessageBoxResult.Ok;
            shown.Add(call.ArgAt<string>(0));
            shown.Add(call.ArgAt<string?>(1) ?? "");
            return answer();
        });
        windows.ShowDialog(Arg.Any<IDialog>()).Returns(true);
        // What it says when the answer is No.
        events.Subscribe<StatusMessageEvent>(e => shown.Add(e.Message));
    }

    public void Dispose()
    {
        try { Directory.Delete(root, recursive: true); } catch (IOException) { }
    }

    // Each question, and the file whose code asks it. A file has as many here as it asks.
    private static readonly Dictionary<string, string> Questions = new()
    {
        ["run or build"] = "IDE/HexIDE/IDE/CodeTrust.cs",
        ["read"] = "IDE/HexIDE/IDE/CodeTrust.cs",
        ["another computer's folder"] = "IDE/HexIDE/Projects/NetworkOutputConsent.cs",
        ["a file outside the project"] = "IDE/HexIDE/Projects/ProjectService.OutsideSaves.cs",
        ["a program to replace elsewhere"] = "IDE/HexIDE/IDE/Vb6ToolchainService.cs",
    };

    [Fact]
    public void Every_question_a_message_box_asks_is_here()
    {
        var asked = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(RepoTree.Root(), "IDE"), "*.cs", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(RepoTree.Root(), file).Replace('\\', '/');
            if (relative.Contains("Tests/", StringComparison.Ordinal) || relative.Contains("/obj/", StringComparison.Ordinal)
                || relative.Contains("/bin/", StringComparison.Ordinal))
                continue;
            // Where a box is asked for, and not where one's layout is read.
            asked.AddRange(Regex.Matches(File.ReadAllText(file), @"(?<!HasFlag\()MessageBoxLayout\.SecurityPrompt").Select(_ => relative));
        }

        asked.Order().Should().Equal(Questions.Values.Order(), "a question only a person answers has its words checked here: add it to Questions");
    }

    public static TheoryData<string, string> EachQuestion()
    {
        var data = new TheoryData<string, string>();
        foreach (var question in Questions.Keys)
        {
            // A \\host\share folder names another computer only on Windows.
            if (question == "another computer's folder" && !OperatingSystem.IsWindows())
                continue;
            foreach (var language in new[] { "en", "de", "fr-CA" })
                data.Add(question, language);
        }
        return data;
    }

    [Vb6Format]
    [Theory]
    [MemberData(nameof(EachQuestion))]
    public async Task A_question_keeps_HexIDEs_words_whichever_profile_is_chosen(string question, string language)
    {
        var own = await Shown(question, new LocalizationService(), language, "own");
        var under = await Shown(question, new LocalizationService(EveryTextChanged()), language, "under");

        own.Should().Contain(text => text.Length > 40, "the question was asked");
        under.Should().Equal(own);
    }

    private async Task<List<string>> Shown(string question, LocalizationService words, string language, string folder)
    {
        words.Apply(language);
        words.GetString("Str.Menu.File").StartsWith(Mark, StringComparison.Ordinal).Should().Be(folder == "under", "the profile changes what it may");
        shown.Clear();
        // The same names both times: the folder each is asked in is taken out of what's compared.
        var place = Directory.CreateDirectory(Path.Join(root, folder)).FullName;
        await Ask(question, words, place);
        return [.. shown.Select(text => text.Replace(place, "<folder>", StringComparison.Ordinal))];
    }

    private async Task Ask(string question, LocalizationService words, string place)
    {
        var trust = new CodeTrust(windows, words, _ => false);
        UntrustedFile[] files = [.. Enum.GetValues<CodeOrigin>().Select(origin => new UntrustedFile(Path.Join(place, origin + ".bas"), origin))];
        switch (question)
        {
            case "run or build":
                foreach (var use in Enum.GetValues<CodeUse>())
                    await trust.AskAsync("Invoices", files, use);
                break;
            case "read":
                await trust.AskBeforeTellingAsync("A server", "Invoices", files);
                break;
            case "another computer's folder":
                foreach (var use in Enum.GetValues<NetworkOutputUse>())
                    await Consent(place).MayUseAsync(windows, words, "Invoices", Path.Join(place, "P.vbp"), @"\\203.0.113.9\made\P.exe", use, null);
                break;
            case "a file outside the project":
                await SaveOutside(words, place);
                break;
            case "a program to replace elsewhere":
                await ReplaceElsewhere(words, place);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(question), question, "a question with no case");
        }
    }

    private static NetworkOutputConsent Consent(string place) => new(() => new ConsentStore(Path.Join(place, "profile", "output.json")));

    private async Task SaveOutside(LocalizationService words, string place)
    {
        var project = Directory.CreateDirectory(Path.Join(place, "P")).FullName;
        var common = Directory.CreateDirectory(Path.Join(place, "Common")).FullName;
        // More than the question lists, so it says how many more there are.
        var names = Enumerable.Range(1, 12).Select(i => "Util" + i).ToList();
        File.WriteAllText(Path.Join(project, "P.vbp"), "Type=Exe\r\n"
            + string.Concat(names.Select(name => $"Module={name}; ..\\Common\\{name}.bas\r\n")) + "Name=\"P\"\r\n");
        foreach (var name in names)
            File.WriteAllText(Path.Join(common, name + ".bas"), $"Attribute VB_Name = \"{name}\"\r\n'util\r\n");

        var loaded = new List<ProjectDefinition>();
        var projects = Substitute.For<IProjectManager>();
        projects.LoadedProjects.Returns(_ => loaded);
        projects.When(manager => manager.AddProject(Arg.Any<ProjectDefinition>())).Do(call => loaded.Add(call.Arg<ProjectDefinition>()));
        var service = new ProjectService(() => throw new InvalidOperationException(), windows, events, projects,
            Substitute.For<IRecentProjectsService>(), Substitute.For<IReferenceLibraryService>(), Substitute.For<IUserSidecarService>(),
            new FileBaselineStore(), words, Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create(),
            outsideSaves: new OutsideSaveConsent(() => new ConsentStore(Path.Join(place, "profile", "save.json"))));
        await service.OpenProject(Path.Join(project, "P.vbp"));
        foreach (var module in loaded.Single().Modules)
            module.UpdateCode(module.Code + "'edited\r\n");
        await service.SaveProject(loaded.Single(), false);
    }

    private async Task ReplaceElsewhere(LocalizationService words, string place)
    {
        var elsewhere = Directory.CreateDirectory(Path.Join(place, "elsewhere")).FullName;
        var folder = Directory.CreateDirectory(Path.Join(place, "work", "P")).FullName;
        var project = new ProjectDefinition(VBProjectType.EXE, "P") { AbsolutePath = Path.Join(folder, "P.vbp") };
        File.WriteAllText(project.AbsolutePath, "Type=Exe\r\n");
        project.UnknownPreSectionLines.Add((0, "ExeName32=\"Made.exe\""));
        project.UnknownPreSectionLines.Add((1, "Path32=\"..\\..\\elsewhere\""));
        File.WriteAllText(Path.Join(elsewhere, "Made.exe"), "somebody's");
        // Agreed to before, so what's left to ask is whether to replace the program there.
        var consent = Consent(place);
        consent.GrantOutside(project.AbsolutePath, elsewhere);
        var service = new Vb6ToolchainService(Substitute.For<ILspClient>(), events, windows, words, new CodeTrust(windows, words, _ => false),
            new ProjectRunRecords(Path.Join(place, "profile", "records")), TestMakers.Vb6WithMaker(Path.GetTempPath(), TestMakers.InstalledCompiler()),
            consent, new BuildGuard(), Substitute.For<IProjectManager>(), TestMakers.OwnFiles);
        (await service.MakeWithVb6Async(project)).Should().BeFalse();
    }

    private const string Mark = "changed: ";

    /// <summary>A profile that changes every text HexIDE has, in each language these are asked in.</summary>
    private ProfileSnapshot EveryTextChanged()
    {
        var english = JsonSerializer.Deserialize(File.ReadAllText(Path.Combine(RepoTree.Root(), "IDE/HexIDE/Localization/Packs/en.json")),
            LocalizationJsonContext.Default.LanguagePackRecord)!.Strings!;
        var folder = Directory.CreateDirectory(Path.Join(root, "custom")).FullName;
        var languages = new Dictionary<string, string>();
        foreach (var language in new[] { "en", "de", "fr" })
        {
            languages[language] = language + ".json";
            File.WriteAllText(Path.Join(folder, languages[language]), JsonSerializer.Serialize(new LanguagePackRecord(language, null,
                english.ToDictionary(text => text.Key, text => Mark + text.Value)), LocalizationJsonContext.Default.LanguagePackRecord));
        }
        File.WriteAllText(Path.Join(folder, "profile.json"),
            JsonSerializer.Serialize(new { schemaVersion = 1, id = "custom", languageOverrides = languages }));
        return new ProfileResolver(root, root).Resolve(folder)!;
    }
}
