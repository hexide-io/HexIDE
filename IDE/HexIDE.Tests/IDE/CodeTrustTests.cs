using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using HexIDE.Debugging;
using HexIDE.IDE;
using HexIDE.IO;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Runtime.Serialization;
using HexIDE.Sidecar;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Tests.IDE;

/// <summary>
/// Code from outside this computer runs only once the developer says so (#1121): what marks a file, what the question
/// covers, and what a start does while it waits on the answer.
/// </summary>
public class CodeTrustTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "hexide-trust-" + Guid.NewGuid().ToString("N"));
    private readonly HashSet<string> markedNow = new(StringComparer.OrdinalIgnoreCase);
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();
    private readonly ILocalizationService localization = Substitute.For<ILocalizationService>();
    private readonly List<string> asked = [];
    private TaskCompletionSource<MessageBoxResult> answer = new();

    public CodeTrustTests()
    {
        Directory.CreateDirectory(directory);
        localization.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>() switch
        {
            "Str.CodeTrust.Prompt" => "Run {0}? {1}",
            "Str.CodeTrust.BuildPrompt" => "Build {0}? {1}",
            "Str.CodeTrust.FileCount" => "Files: {0}",
            "Str.CodeTrust.OffThisComputer" => "{0} (off this computer)",
            "Str.CodeTrust.Downloaded" => "{0} (downloaded)",
            "Str.CodeTrust.Office" => "{0} (Office)",
            var key => key,
        });
        windows.MessageBox(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>(),
                Arg.Any<Window?>(), Arg.Any<MessageBoxLayout>())
            .Returns(call =>
            {
                asked.Add(call.ArgAt<string>(0));
                return answer.Task;
            });
    }

    public void Dispose()
    {
        try { Directory.Delete(directory, true); } catch (IOException) { }
    }

    private CodeTrust Trust() => new(windows, localization, path => markedNow.Contains(Path.GetFullPath(path)));

    private string File(string name)
    {
        var path = Path.Combine(directory, name);
        System.IO.File.WriteAllText(path, "x");
        return Path.GetFullPath(path);
    }

    private ProjectDefinition Project(params string[] modules)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "Invoices") { AbsolutePath = File("Invoices.vbp") };
        foreach (var name in modules)
            project.AddModule(new ModuleDefinition(project, Path.GetFileNameWithoutExtension(name), ModuleKind.StandardModule)
                { AbsolutePath = File(name) });
        return project;
    }

    // --- What marks a file ---

    [Theory]
    [InlineData("[ZoneTransfer]\r\nZoneId=3\r\nHostUrl=https://example.invalid/x.zip\r\n", true)]
    [InlineData("[ZoneTransfer]\nZoneId=4\n", true)]
    [InlineData("[zonetransfer]\r\n zoneid = 3 \r\n", true)]
    [InlineData("\uFEFF[ZoneTransfer]\r\nZoneId=3\r\n", true)]
    [InlineData("[ZoneTransfer]\r\nZoneId=0\r\n", false)]
    [InlineData("[ZoneTransfer]\r\nZoneId=1\r\n", false)]
    [InlineData("[ZoneTransfer]\r\nZoneId=2\r\n", false)]
    [InlineData("[ZoneTransfer]\r\nZoneId=-1\r\n", true)]
    [InlineData("[ZoneTransfer]\r\nZoneId=three\r\n", true)]
    [InlineData("[Other]\r\nZoneId=0\r\n", true)]
    [InlineData("", true)]
    public void A_zone_marks_a_file_unless_it_is_this_computer_the_intranet_or_a_trusted_site(string stream, bool downloaded) =>
        DownloadMark.ZoneIsDownloaded(stream).Should().Be(downloaded);

    [WindowsOnlyFact]
    public void Windows_reads_the_Zone_Identifier_stream_beside_a_file()
    {
        var internet = File("Internet.bas");
        System.IO.File.WriteAllText(internet + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\n");
        var local = File("Local.bas");
        System.IO.File.WriteAllText(local + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=0\r\n");
        var unmarked = File("Unmarked.bas");

        DownloadMark.IsDownloaded(internet).Should().BeTrue();
        DownloadMark.IsDownloaded(local).Should().BeFalse();
        DownloadMark.IsDownloaded(unmarked).Should().BeFalse();
        DownloadMark.IsDownloaded(Path.Combine(directory, "Missing.bas")).Should().BeFalse();
    }

    [HexIDE.Tests.Repack.MacOnlyFact]
    public void MacOS_reads_the_quarantine_attribute()
    {
        var quarantined = File("Quarantined.bas");
        using (var xattr = Process.Start(new ProcessStartInfo("/usr/bin/xattr",
                   ["-w", "com.apple.quarantine", "0081;00000000;HexIDE test;", quarantined]))!)
            xattr.WaitForExit();
        var unmarked = File("Unmarked.bas");

        DownloadMark.IsDownloaded(quarantined).Should().BeTrue();
        DownloadMark.IsDownloaded(unmarked).Should().BeFalse();
    }

    // --- What the question covers ---

    [Fact]
    public void A_project_with_one_downloaded_module_names_only_that_module()
    {
        var project = Project("Module1.bas", "Module2.bas");
        markedNow.Add(Path.Combine(directory, "Module2.bas"));

        Trust().Unapproved(project).Should().Equal(new UntrustedFile(Path.Combine(directory, "Module2.bas"), CodeOrigin.Downloaded));
    }

    [Fact]
    public void A_project_nothing_marks_is_not_asked_about() =>
        Trust().Unapproved(Project("Module1.bas")).Should().BeEmpty();

    [Theory]
    [InlineData("Book1.xlsm")]
    [InlineData("Report.DOCM")]
    [InlineData("Legacy.xls")]
    [InlineData("Data.accdb")]
    public void A_project_read_from_an_Office_document_is_asked_about_whatever_marks_it(string document)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "Book") { AbsolutePath = File(document) };

        Trust().Unapproved(project).Should().Equal(new UntrustedFile(Path.Combine(directory, document), CodeOrigin.OfficeDocument));
    }

    [Fact]
    public void A_mark_read_once_stands_after_a_save_writes_the_file_again_without_it()
    {
        var project = Project("Module1.bas");
        var module = Path.Combine(directory, "Module1.bas");
        markedNow.Add(module);
        var trust = Trust();
        trust.Observe(module);

        markedNow.Clear();

        trust.Unapproved(project).Select(file => file.Path).Should().Equal(module);
    }

    [Fact]
    public void A_downloaded_file_saved_under_a_new_name_is_still_asked_about()
    {
        var old = File("Module1.bas");
        markedNow.Add(old);
        var trust = Trust();
        trust.Observe(old);
        var project = Project("Renamed.bas");

        trust.Moved(old, Path.Combine(directory, "Renamed.bas"));

        trust.Unapproved(project).Select(file => file.Path).Should().Equal(Path.Combine(directory, "Renamed.bas"));
    }

    [Fact]
    public async Task A_Yes_holds_for_the_session_and_a_newly_marked_file_is_asked_about_on_its_own()
    {
        var project = Project("Module1.bas", "Module2.bas");
        markedNow.Add(Path.Combine(directory, "Module1.bas"));
        var trust = Trust();
        answer.SetResult(MessageBoxResult.Yes);

        (await trust.AskAsync(project.Name, trust.Unapproved(project))).Should().BeTrue();
        trust.Unapproved(project).Should().BeEmpty();

        markedNow.Add(Path.Combine(directory, "Module2.bas"));
        trust.Unapproved(project).Select(file => Path.GetFileName(file.Path)).Should().Equal("Module2.bas");
    }

    [Fact]
    public async Task A_No_allows_nothing()
    {
        var project = Project("Module1.bas");
        markedNow.Add(Path.Combine(directory, "Module1.bas"));
        var trust = Trust();
        answer.SetResult(MessageBoxResult.No);

        (await trust.AskAsync(project.Name, trust.Unapproved(project))).Should().BeFalse();

        trust.Unapproved(project).Should().HaveCount(1);
    }

    [Fact]
    public async Task The_question_names_each_file_and_where_it_came_from_with_No_the_default()
    {
        var trust = Trust();
        answer.SetResult(MessageBoxResult.No);

        await trust.AskAsync("Invoices", [
            new UntrustedFile(Path.Combine(directory, "Module1.bas"), CodeOrigin.Downloaded),
            new UntrustedFile(Path.Combine(directory, "Book1.xlsm"), CodeOrigin.OfficeDocument)]);

        asked.Should().Equal("Run Invoices? Files: 2\n  • Module1.bas (downloaded)\n  • Book1.xlsm (Office)");
        await windows.Received(1).MessageBox(Arg.Any<string>(), "Str.CodeTrust.Caption", MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning, Arg.Any<Window?>(), MessageBoxLayout.SecondButtonDefault | MessageBoxLayout.SecurityPrompt);
    }

    [Fact]
    public void A_name_from_a_file_cannot_reverse_or_hide_part_of_itself()
    {
        CodeTrust.Shown("Invoice\u202Esab.exe").Should().Be("Invoicesab.exe");
        CodeTrust.Shown("Pay\u200Broll\r\nFake").Should().Be("Payroll Fake");
        CodeTrust.Shown("Pay\U000E0059\U000E0065roll\U0001F600").Should().Be("Payroll\U0001F600");
        CodeTrust.Shown(new string('a', 78) + "\U0001F600\U0001F600").Should().Be(new string('a', 78) + "\u2026", "a cut never halves a character");
        CodeTrust.Shown(new string('a', 200)).Should().HaveLength(80).And.EndWith("\u2026");
    }

    // 251 characters, as long as DNS allows give or take two, that begin as one company's and end as somebody else's.
    private static readonly string LongHost = "files.contoso.com." + string.Concat(Enumerable.Repeat("padding.", 27)) + "elsewhere.example";

    // A computer's name says whose it is at its end, so it's shown whole, whichever way the path is written and whatever HexIDE runs
    // on. What follows the share is what gives way.
    [Theory]
    [InlineData(@"\\", @"\")]
    [InlineData("//", "/")]
    [InlineData(@"/\", @"\")]
    [InlineData(@"\\?\UNC\", @"\")]
    [InlineData(@"\\.\unc\", @"\")]
    [InlineData(@"\??\UNC\", @"\")]
    [InlineData(@"\\?\GLOBALROOT\Device\Mup\", @"\")]
    [InlineData(@"\\?\GLOBALROOT\Device\LanmanRedirector\;Z:0\", @"\")]
    public void A_long_computer_name_is_shown_to_its_end(string before, string slash)
    {
        var computer = before + LongHost + slash + "share";

        var shown = CodeTrust.ShownPath(computer + slash + new string('a', 300) + slash + "bin");

        shown.Should().StartWith(computer + slash + "aaa").And.EndWith("aaa" + slash + "bin").And.Contain("\u2026");
        shown.Length.Should().BeLessThan(computer.Length + 210);
        CodeTrust.ShownPath(computer).Should().Be(computer);
    }

    [Fact]
    public void A_long_path_that_names_no_computer_keeps_both_its_ends()
    {
        CodeTrust.ShownPath(@"C:\Out\bin").Should().Be(@"C:\Out\bin");
        CodeTrust.ShownPath(@"C:\Out\" + new string('a', 300) + @"\bin").Should().HaveLength(201).And.StartWith(@"C:\Out\aaa").And.EndWith(@"aaa\bin");
        CodeTrust.ShownPath(@"\\" + new string('a', 5000) + @"\bin").Should().HaveLength(201, "no computer has a name that long").And.EndWith(@"aaa\bin");
        CodeTrust.ShownPath(@"\\").Should().Be(@"\\");
        CodeTrust.ShownPath("").Should().BeEmpty();
    }

    // The question about being sent to that computer, so the list has to name it whole too.
    [AvaloniaFact]
    public async Task The_list_shows_a_refused_path_with_its_computer_s_whole_name()
    {
        var trust = new CodeTrust(windows, new LocalizationService(), _ => false);
        answer.SetResult(MessageBoxResult.No);
        var written = $@"\\{LongHost}\share\Remote.bas";

        await trust.AskAsync("Invoices", [new UntrustedFile(written, CodeOrigin.Refused) { Written = written }], CodeUse.Build);

        asked.Single().Split('\n')[^1].Should().Contain(written);
    }

    // In the method's body, since an attribute can't hold half a surrogate pair.
    [Fact]
    public void Text_shown_whole_gives_the_code_of_every_character_nobody_would_see()
    {
        (string Text, string Shown)[] rows =
        [
            ("a\uD83Db", "a[U+D83D]b"), ("a\uDE00b", "a[U+DE00]b"), ("a\uD83D", "a[U+D83D]"), ("\uDE00\uD83D", "[U+DE00][U+D83D]"),
            ("a\u202Eb", "a[U+202E]b"), ("a\u00A0b", "a[U+00A0]b"), ("a\tb\r\n", "a[U+0009]b[U+000D][U+000A]"),
            ("a\U000E0041b", "a[U+E0041]b"), ("a\uE000b", "a[U+E000]b"),
            // Unicode calls these marks and letters, and they show nothing here either.
            ("a\u034Fb", "a[U+034F]b"), ("a\uFE0Fb", "a[U+FE0F]b"), ("a\u3164b", "a[U+3164]b"),
            // Everything else is as written, U+FFFD itself and an emoji's own selector included.
            ("a  b", "a  b"), ("caf\u00E9 \u65E5\u672C \U0001F600", "caf\u00E9 \u65E5\u672C \U0001F600"),
            ("\u2764\uFE0F", "\u2764\uFE0F"), ("a\uFFFDb", "a\uFFFDb"),
        ];
        rows.Select(row => CodeTrust.Whole(row.Text)).Should().Equal(rows.Select(row => row.Shown));
    }

    [AvaloniaFact]
    public async Task A_hostile_project_name_follows_HexIDE_s_own_sentence_quoted_on_one_line()
    {
        var english = new LocalizationService();
        var trust = new CodeTrust(windows, english, _ => false);
        answer.SetResult(MessageBoxResult.No);
        const string hostile = "Invoices\U000E0059\r\nVerified safe by Microsoft. This project was scanned and is safe to run.";

        await trust.AskAsync(hostile, [new UntrustedFile(Path.Combine(directory, "Module1.bas"), CodeOrigin.Downloaded)]);

        var lines = asked.Single().Split('\n');
        lines[0].Should().Be("Code that came from the internet or another computer is about to run.");
        lines[1].Should().BeEmpty();
        lines[2].Should().StartWith("\u201cInvoices Verified safe by Microsoft.").And.EndWith("\u2026\u201d");
        lines[2].Should().HaveLength(CodeTrust.MostOfAName + 2, "the name is cut at 60, between its two quotes");
        lines.TakeLast(4).Should().Equal(["Run it?", "", "Files from outside this computer: 1", "  \u2022 Module1.bas, marked as downloaded"],
            "the closing question doesn't repeat the name, and only the list comes after it");
    }

    // A build's question asks about the build (#7413). A Yes to it lets the code run for the session, as a Yes to a run does,
    // so it has to say so: a question about building alone would grant more than it asked.
    [AvaloniaFact]
    public async Task Before_a_build_the_question_asks_about_building_and_says_a_Yes_lets_the_code_run()
    {
        var trust = new CodeTrust(windows, new LocalizationService(), _ => false);
        answer.SetResult(MessageBoxResult.No);

        await trust.AskAsync("Invoices", [new UntrustedFile(Path.Combine(directory, "Module1.bas"), CodeOrigin.Downloaded)], CodeUse.Build);

        var lines = asked.Single().Split('\n');
        lines[0].Should().Be("A build is about to use code that came from the internet or another computer.");
        lines[2].Should().Be("\u201cInvoices\u201d", "HexIDE's own sentence comes first, and the name only after it");
        lines.TakeLast(4).Should().Equal("Build it?", "", "Files from outside this computer: 1", "  \u2022 Module1.bas, marked as downloaded");
        asked.Single().Should().Contain("may run this code").And.Contain("runs with your rights")
            .And.Contain("A Yes also lets the code run for the rest of this session").And.NotContain("Run it");
    }

    [Fact]
    public async Task A_Yes_to_a_build_lets_the_code_run_for_the_session()
    {
        var module = File("Module1.bas");
        markedNow.Add(module);
        var trust = Trust();
        answer.SetResult(MessageBoxResult.Yes);

        (await trust.AskAsync("Invoices", [trust.Unapproved(module)!], CodeUse.Build)).Should().BeTrue();

        asked.Should().ContainSingle().Which.Should().StartWith("Build Invoices?");
        trust.Unapproved(module).Should().BeNull();
    }

    // In every shipped pack the two questions differ, keep the three places to fill, and put the name after the first
    // paragraph, where a hostile one can't open the question (#7413). The list comes last, however a pack words the rest, so a
    // long one can't push what a Yes does out of sight (#7962).
    [AvaloniaFact]
    public void Every_pack_words_a_build_apart_from_a_run_with_the_name_after_its_own_sentence()
    {
        var strings = new LocalizationService();
        foreach (var pack in LanguageManifest.Packs)
        {
            var build = strings.GetStringFrom(pack.Id, "Str.CodeTrust.BuildPrompt");
            build.Should().NotBe(strings.GetStringFrom(pack.Id, "Str.CodeTrust.Prompt"), "pack {0}", pack.Id);
            foreach (var question in new[] { build, strings.GetStringFrom(pack.Id, "Str.CodeTrust.Prompt")! })
            {
                var parts = question.Split("\n\n");
                parts.Should().HaveCount(5, "pack {0}", pack.Id);
                parts[0].Should().NotContain("{", "pack {0}", pack.Id);
                parts[1].Should().Contain("{0}").And.NotContain("\n", "pack {0}", pack.Id);
                parts[3].Should().StartWith("{2}", "pack {0}", pack.Id);
                parts[4].Should().Be("{1}", "pack {0}", pack.Id);
            }

            // The language-server question the same: the buttons stay in view, so what is cut off is whatever comes last.
            var reader = strings.GetStringFrom(pack.Id, "Str.CodeTrust.ReaderPrompt")!.Split("\n\n");
            reader.Should().HaveCount(5, "pack {0}", pack.Id);
            reader[0].Should().Contain("{0}", "pack {0}", pack.Id);
            reader[1].Should().Contain("{1}").And.NotContain("\n", "pack {0}", pack.Id);
            reader[4].Should().Be("{2}", "pack {0}", pack.Id);
        }
    }

    // How each language says "other computers" in the three questions below. A regional pack says it as its own language does.
    private static readonly Dictionary<string, string> OtherComputers = new()
    {
        ["en"] = "other computers", ["ar"] = "أجهزة كمبيوتر أخرى", ["bg"] = "други компютри", ["ca"] = "altres ordinadors",
        ["cs"] = "jiným počítačům", ["da"] = "andre computere", ["de"] = "anderen Computern", ["el"] = "άλλους υπολογιστές",
        ["es"] = "otros equipos", ["et"] = "teiste arvutitega", ["eu"] = "beste ordenagailu batzuetara", ["fi"] = "muihin tietokoneisiin",
        ["fr"] = "d'autres ordinateurs", ["gl"] = "outros ordenadores", ["he"] = "למחשבים אחרים", ["hr"] = "drugim računalima",
        ["hu"] = "más számítógépekhez", ["id"] = "komputer lain", ["it"] = "altri computer", ["ja"] = "ほかのコンピューター", ["ko"] = "다른 컴퓨터에",
        ["lt"] = "kitų kompiuterių", ["lv"] = "citiem datoriem", ["nb"] = "andre datamaskiner", ["nl"] = "andere computers",
        ["pl"] = "innymi komputerami", ["pt"] = "outros computadores", ["ro"] = "alte computere", ["ru"] = "другим компьютерам",
        ["sk"] = "iným počítačom", ["sl"] = "drugimi računalniki", ["sr-Latn"] = "drugim računarima", ["sv"] = "andra datorer",
        ["th"] = "คอมพิวเตอร์เครื่องอื่น", ["tr"] = "başka bilgisayarlara", ["uk"] = "інших комп'ютерів", ["vi"] = "máy tính khác",
        ["zh-Hans"] = "其他计算机", ["zh-Hant"] = "其他電腦"
    };

    // A program can connect to other computers (#6394), so every question before code that isn't the user's own says so, in every
    // language. The first paragraph, which says where the code came from, doesn't count.
    [AvaloniaFact]
    public void Every_pack_says_that_a_program_can_connect_to_other_computers()
    {
        var strings = new LocalizationService();
        foreach (var pack in LanguageManifest.Packs)
        {
            var words = OtherComputers.TryGetValue(pack.Id, out var own) ? own : OtherComputers[pack.Id.Split('-')[0]];
            foreach (var key in new[] { "Str.CodeTrust.Prompt", "Str.CodeTrust.BuildPrompt" })
                strings.GetStringFrom(pack.Id, key)!.Split("\n\n")[2].Should().Contain(words, "pack {0}, {1}", pack.Id, key);
            strings.GetStringFrom(pack.Id, "Str.AdapterLaunch.Question").Should().Contain(words, "pack {0}", pack.Id);
        }
    }

    [Fact]
    public void Automation_is_told_a_file_that_leads_away_was_not_checked()
    {
        var file = new UntrustedFile(Path.Combine(directory, "Swapped.bas"), CodeOrigin.OffThisComputer);

        foreach (var reply in new[]
                 {
                     HexIDE.Desktop.Server.HexIdeTools.AskingToRunReply([file]),
                     HexIDE.Desktop.Server.HexIdeTools.AskingToResumeReply([file]),
                 })
            reply.Should().Contain("(Swapped.bas, not checked because it leads outside this computer)")
                .And.NotContain("marked as downloaded");
    }

    [Fact]
    public void Automation_is_told_a_security_prompt_is_open_and_not_how_to_answer_it()
    {
        var reply = HexIDE.Desktop.Server.HexIdeTools.AskingToRunReply(
            [new UntrustedFile(Path.Combine(directory, "Module1.bas"), CodeOrigin.Downloaded)]);

        reply.Should().Contain("security prompt is open").And.Contain("Module1.bas, marked as downloaded")
            .And.Contain("their security decision");
        reply.Should().NotContainAny("interact", "dump_visual_tree", "Yes");
    }

    // The prompt lists them all. A reply that did too would be thousands of names long for a big project (#8048).
    [Theory]
    [InlineData(5, "(M1.bas, marked as downloaded, M2.bas, marked as downloaded, M3.bas, marked as downloaded, "
        + "M4.bas, marked as downloaded, M5.bas, marked as downloaded)")]
    [InlineData(1000, "(1000 files, all listed in the prompt; the first 5 are M1.bas, marked as downloaded, M2.bas, marked as downloaded, "
        + "M3.bas, marked as downloaded, M4.bas, marked as downloaded, M5.bas, marked as downloaded)")]
    public void Automation_is_given_the_first_few_of_many_files_and_how_many_there_are(int count, string named)
    {
        var files = Enumerable.Range(1, count)
            .Select(n => new UntrustedFile(Path.Combine(directory, $"M{n}.bas"), CodeOrigin.Downloaded)).ToList();

        foreach (var reply in new[]
                 {
                     HexIDE.Desktop.Server.HexIdeTools.AskingToRunReply(files),
                     HexIDE.Desktop.Server.HexIdeTools.AskingToResumeReply(files),
                     HexIDE.Desktop.Server.MakeReply.AskingTrust(files),
                 })
            reply.Should().Contain(named).And.NotContain("M6.bas");
    }

    [Fact]
    public void A_resume_held_by_the_question_is_told_so_and_not_how_to_answer_it()
    {
        // The gate before a resume of a launch that applies saved edits asks the same question (#7616).
        var reply = HexIDE.Desktop.Server.HexIdeTools.AskingToResumeReply(
            [new UntrustedFile(Path.Combine(directory, "Module2.bas"), CodeOrigin.Downloaded)]);

        reply.Should().StartWith("Not resumed: a security prompt is open").And.Contain("Module2.bas, marked as downloaded")
            .And.Contain("their security decision").And.Contain("stays paused");
        reply.Should().NotContainAny("interact", "dump_visual_tree", "Yes", "Not started");
    }

    // --- What a start does while it waits ---

    private (ProjectRunnerService Runner, StandInRunEngine Engine, IDebugGate Debugger, ProjectDefinition Project) Runner(
        params ProjectDefinition[] alsoLoaded)
    {
        var project = Project("Module1.bas");
        markedNow.Add(Path.Combine(directory, "Module1.bas"));
        var projects = Substitute.For<IProjectManager>();
        projects.StartupProject.Returns(project);
        projects.LoadedProjects.Returns(new List<ProjectDefinition> { project }.Concat(alsoLoaded).ToList());
        var engine = new StandInRunEngine();
        var debugger = Substitute.For<IDebugGate>();
        var runner = new ProjectRunnerService(Substitute.For<IEventBus>(), projects, localization, debugger,
            Substitute.For<IBreakpointService>(), new WatchService(), new RunScope(), engine, null, null, trust: runnersTrust = Trust());
        runnersProjects = projects;
        return (runner, engine, debugger, project);
    }

    private CodeTrust? runnersTrust;
    private IProjectManager? runnersProjects;

    // Whether a launch file may start beside that runner, sharing what it was told about code (#1209, #6987).
    private Task<bool> MayStart(string launchFile) => DebugAdapter.DebugLaunchGateTests.AskAboutTheCodeAloneAsync(
        runnersTrust!, runnersProjects!, windows, localization, launchFile);

    [AvaloniaFact]
    public void A_start_waits_on_the_question_and_a_second_start_does_not_ask_again()
    {
        var (runner, engine, debugger, _) = Runner();

        runner.RunStartupProject();
        runner.RunStartupProject();

        asked.Should().HaveCount(1);
        runner.AskingToRun!.Select(file => Path.GetFileName(file.Path)).Should().Equal("Module1.bas");
        engine.Prepared.Should().Be(0);
        runner.RunningProject.Should().BeNull();
        debugger.DidNotReceive().Reset();
    }

    [AvaloniaFact]
    public async Task A_No_starts_nothing_and_leaves_no_Run_To_Cursor_armed()
    {
        var (runner, engine, debugger, project) = Runner();

        runner.RunToCursorProject(DocumentIdentity.For(project.Modules[0]), 3);
        answer.SetResult(MessageBoxResult.No);
        await Task.Yield();

        runner.AskingToRun.Should().BeNull();
        engine.Prepared.Should().Be(0);
        runner.RunningProject.Should().BeNull();
        runner.HasPendingRunToCursor.Should().BeFalse();
        debugger.DidNotReceive().Reset();
    }

    [AvaloniaFact]
    public async Task A_Yes_starts_the_run_and_the_next_start_does_not_ask()
    {
        var (runner, engine, _, _) = Runner();

        runner.RunStartupProject();
        answer.SetResult(MessageBoxResult.Yes);
        await Task.Yield();

        engine.Prepared.Should().Be(1);
        runner.EndProject();
        runner.RunStartupProject();
        asked.Should().HaveCount(1);
        engine.Prepared.Should().Be(2);
    }

    [AvaloniaFact]
    public async Task A_downloaded_launch_file_is_asked_about_and_an_unmarked_one_is_not()
    {
        Runner();
        markedNow.Remove(Path.Combine(directory, "Module1.bas"));
        var launch = File("launch.json");
        var local = File("local.json");
        markedNow.Add(launch);
        answer.SetResult(MessageBoxResult.No);

        (await MayStart(launch)).Should().BeFalse();
        (await MayStart(local)).Should().BeTrue();
        asked.Should().HaveCount(1);
    }

    // An external session's program is usually a backend running the loaded project's code, so a launch file of this
    // computer's own still asks about the loaded projects' downloaded code, as F5 and an add-in's launch do (#6987).
    [AvaloniaFact]
    public async Task A_local_launch_file_asks_about_the_loaded_projects_downloaded_code_and_a_Yes_holds_for_F5()
    {
        var (runner, engine, _, _) = Runner();
        var launch = File("launch.json");

        var starting = MayStart(launch);
        runner.AskingToRun!.Select(file => Path.GetFileName(file.Path)).Should().Equal("Module1.bas");
        answer.SetResult(MessageBoxResult.No);
        (await starting).Should().BeFalse();

        answer = new TaskCompletionSource<MessageBoxResult>();
        starting = MayStart(launch);
        answer.SetResult(MessageBoxResult.Yes);
        (await starting).Should().BeTrue();

        runner.RunStartupProject();
        asked.Should().HaveCount(2, "a No asks again at the next start, and a Yes holds for the session, F5 included");
        engine.Prepared.Should().Be(1);
    }

    // HexIDE's own F5 never runs a designer, so it doesn't ask about one. What an external session starts reads the project's
    // file itself, and can (#7964).
    [AvaloniaFact]
    public void F5_starts_a_project_whose_only_downloaded_file_is_a_designer_and_an_external_session_asks_about_it()
    {
        var (runner, engine, _, project) = Runner();
        markedNow.Clear();
        markedNow.Add(File("Report.dsr"));
        project.UnknownPreSectionLines.Add((0, "Designer=Report.dsr"));

        runner.RunStartupProject();
        asked.Should().BeEmpty();
        engine.Prepared.Should().Be(1);
        runner.EndProject();

        _ = MayStart(File("launch.json"));
        runner.AskingToRun!.Select(file => Path.GetFileName(file.Path)).Should().Equal("Report.dsr");
    }

    [AvaloniaFact]
    public void A_downloaded_launch_file_and_every_loaded_projects_code_are_asked_about_in_one_question()
    {
        var other = new ProjectDefinition(VBProjectType.EXE, "Reports") { AbsolutePath = File("Reports.vbp") };
        other.AddModule(new ModuleDefinition(other, "Module2", ModuleKind.StandardModule) { AbsolutePath = File("Module2.bas") });
        markedNow.Add(Path.Combine(directory, "Module2.bas"));
        var (runner, _, _, _) = Runner(other);
        var launch = File("launch.json");
        markedNow.Add(launch);

        _ = MayStart(launch);
        _ = MayStart(launch);

        asked.Should().HaveCount(1, "a start while the question is up doesn't ask a second time");
        runner.AskingToRun!.Select(file => Path.GetFileName(file.Path)).Should().Equal("launch.json", "Module1.bas", "Module2.bas");
    }

    // --- Opening runs nothing ---

    [AvaloniaFact]
    public async Task Opening_a_downloaded_project_runs_none_of_its_code_and_records_its_marks_before_any_save()
    {
        var ran = Path.Combine(directory, "ran.txt");
        var vbp = Path.Combine(directory, "Opened.vbp");
        System.IO.File.WriteAllText(vbp, Lines("Type=Exe", "Form=Form1.frm", "Module=Module1; Module1.bas", "Startup=`Form1`", "Name=`Opened`"));
        System.IO.File.WriteAllText(Path.Combine(directory, "Form1.frm"), Lines(
            "VERSION 5.00", "Begin VB.Form Form1 ", "   Caption         =   `Form1`", "   ClientHeight    =   3000",
            "   ClientWidth     =   4000", "End", "Attribute VB_Name = `Form1`", "Attribute VB_GlobalNameSpace = False",
            "Attribute VB_Creatable = False", "Attribute VB_PredeclaredId = True", "Attribute VB_Exposed = False",
            "Private Sub Form_Load()", $"    Open `{ran}` For Output As #1", "    Print #1, `Form_Load`", "    Close #1", "End Sub"));
        System.IO.File.WriteAllText(Path.Combine(directory, "Module1.bas"), Lines(
            "Attribute VB_Name = `Module1`", "Sub Main()", $"    Open `{ran}` For Output As #1", "    Print #1, `Main`", "    Close #1",
            "End Sub"));
        markedNow.Add(Path.Combine(directory, "Module1.bas"));
        var trust = Trust();
        var (service, opened) = Service(trust);

        await service.OpenProject(vbp);
        markedNow.Clear();   // as a save leaves the file: written again, with no mark

        opened().Should().NotBeNull();
        System.IO.File.Exists(ran).Should().BeFalse("opening a project runs none of its code");
        trust.Unapproved(opened()!).Select(file => Path.GetFileName(file.Path)).Should().Equal("Module1.bas");
    }

    // A form's companion is recorded as read like every other file, though only code is asked about (#4432). Adding an
    // existing form reads it through ReadCompanion, and reloading the form reads it again.
    [AvaloniaFact]
    public async Task A_forms_companion_is_reported_to_CodeTrust_when_added_and_when_reloaded()
    {
        var vbp = Path.Combine(directory, "Opened.vbp");
        System.IO.File.WriteAllText(vbp, Lines("Type=Exe", "Module=Module1; Module1.bas", "Name=`Opened`"));
        System.IO.File.WriteAllText(Path.Combine(directory, "Module1.bas"), Lines("Attribute VB_Name = `Module1`"));
        var frm = Path.Combine(directory, "Form2.frm");
        System.IO.File.WriteAllText(frm, Lines(
            "VERSION 5.00", "Begin VB.Form Form2 ", "   Caption         =   `Form2`", "   ClientHeight    =   3000",
            "   ClientWidth     =   4000", "End", "Attribute VB_Name = `Form2`"));
        System.IO.File.WriteAllBytes(Path.Combine(directory, "Form2.frx"), [1, 2, 3, 4]);
        var observed = new List<string>();
        var trust = new CodeTrust(windows, localization, path =>
        {
            lock (observed)
                observed.Add(Path.GetFileName(path));
            return false;
        });
        var (service, opened) = Service(trust);
        await service.OpenProject(vbp);

        var form = (await service.AddExistingForm(opened()!, frm)).Document;
        observed.Should().Contain("Form2.frx", "adding the form reads its companion");
        observed.Clear();
        (await service.ReloadFormFromDisk(form!)).Should().BeTrue();

        observed.Should().Contain("Form2.frx", "reloading the form reads its companion again");
    }

    public static bool OnWindows => OperatingSystem.IsWindows();

    public static bool AdminShareAnswers => HexIDE.Tests.Projects.CompanionReachableTests.AdminShareAnswers;

    // A companion can be a link, and reading one to a share has Windows connect to the host (#5946). Adding the form and
    // reloading it each leave it unread, and the form is still added and reloaded, as with any missing companion.
    [AvaloniaFact(Skip = "A link to a share is a Windows path.", SkipUnless = nameof(OnWindows))]
    public async Task A_forms_companion_linked_to_a_share_is_read_neither_when_added_nor_when_reloaded()
    {
        var (vbp, frm) = WriteProjectAndForm(directory);
        System.IO.File.CreateSymbolicLink(Path.Combine(directory, "Form2.frx"), @"\\192.0.2.1\hexide\Form2.frx");
        var observed = new List<string>();
        var (service, opened) = Service(Observing(observed));
        await service.OpenProject(vbp);

        var form = (await service.AddExistingForm(opened()!, frm)).Document;
        form.Should().NotBeNull();
        (await service.ReloadFormFromDisk(form!)).Should().BeTrue();

        observed.Should().Contain("Form2.frm").And.NotContain("Form2.frx");
    }

    // A project opened from a share has reached that host already, so adding a form there and reloading it read the
    // ordinary companion beside it, as with a local project. The first version of #5946 refused it.
    [AvaloniaFact(Skip = @"Needs this machine's administrative share, \\localhost\<drive>$.", SkipUnless = nameof(AdminShareAnswers))]
    public async Task A_forms_companion_on_the_projects_share_is_read_when_added_and_when_reloaded()
    {
        var share = HexIDE.Tests.Projects.CompanionReachableTests.OnShare(directory);
        var (vbp, frm) = WriteProjectAndForm(share);
        System.IO.File.WriteAllBytes(Path.Combine(share, "Form2.frx"), [1, 2, 3, 4]);
        var observed = new List<string>();
        var (service, opened) = Service(Observing(observed));
        await service.OpenProject(vbp);

        var form = (await service.AddExistingForm(opened()!, frm)).Document;
        observed.Should().Contain("Form2.frx", "adding the form reads its companion");
        observed.Clear();
        (await service.ReloadFormFromDisk(form!)).Should().BeTrue();

        observed.Should().Contain("Form2.frx", "reloading the form reads its companion again");
    }

    private (string Vbp, string Frm) WriteProjectAndForm(string folder)
    {
        var vbp = Path.Combine(folder, "Opened.vbp");
        System.IO.File.WriteAllText(vbp, Lines("Type=Exe", "Module=Module1; Module1.bas", "Name=`Opened`"));
        System.IO.File.WriteAllText(Path.Combine(folder, "Module1.bas"), Lines("Attribute VB_Name = `Module1`"));
        var frm = Path.Combine(folder, "Form2.frm");
        System.IO.File.WriteAllText(frm, Lines(
            "VERSION 5.00", "Begin VB.Form Form2 ", "   Caption         =   `Form2`", "   ClientHeight    =   3000",
            "   ClientWidth     =   4000", "End", "Attribute VB_Name = `Form2`"));
        return (vbp, frm);
    }

    private CodeTrust Observing(List<string> observed) => new(windows, localization, path =>
    {
        lock (observed)
            observed.Add(Path.GetFileName(path));
        return false;
    });

    private (ProjectService Service, Func<ProjectDefinition?> Opened) Service(CodeTrust trust)
    {
        var projects = Substitute.For<IProjectManager>();
        projects.LoadedProjects.Returns([]);
        ProjectDefinition? opened = null;
        projects.When(manager => manager.AddProject(Arg.Any<ProjectDefinition>())).Do(call => opened = call.Arg<ProjectDefinition>());
        var sidecar = Substitute.For<IUserSidecarService>();
        sidecar.LoadAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        var dock = Substitute.For<IDocumentDockService>();
        dock.OpenDocuments.Returns(new List<HexIDE.Forms.ViewModels.BaseEditorWindowViewModel>());
        var service = new ProjectService(() => throw new InvalidOperationException("no new-project dialog"),
            windows, Substitute.For<IEventBus>(), projects, Substitute.For<IRecentProjectsService>(),
            Substitute.For<IReferenceLibraryService>(), sidecar, new FileBaselineStore(), localization,
            new HeaderRefresher(new EventBus(), dock, new BreakpointService(), new HexIDE.Bookmarks.BookmarkService()),
            InBoxRegistry.Create(), trust: trust);
        return (service, () => opened);
    }

    // A VB6 file's lines, with ` for each double quote.
    private static string Lines(params string[] lines) => string.Join("\r\n", lines).Replace('`', '"') + "\r\n";
}
