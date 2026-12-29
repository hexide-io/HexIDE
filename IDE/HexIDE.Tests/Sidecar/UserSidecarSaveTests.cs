using HexIDE.Tests.Infrastructure;
using HexIDE.Runtime.Serialization;
using System.IO;
using System.Text.Json.Nodes;
using HexIDE.Bookmarks;
using HexIDE.Debugging;
using HexIDE.Sidecar;

namespace HexIDE.Tests.Sidecar;

/// <summary>
/// What a save writes into a project's sidecar, and when (hexide-io/HexIDE#466): it keeps what it does not
/// understand, creates nothing when there is nothing to record, and every project's last change reaches its own
/// file however the changes and the closing of projects interleave.
/// </summary>
/// <remarks>
/// The debounce is a <see cref="ManualDebounce"/>: a change waits until the test lets it through, so no test sleeps
/// and none can be overtaken by a save it did not ask for.
/// </remarks>
public sealed class UserSidecarSaveTests : IDisposable
{
    public static bool NotOnWindows => !OperatingSystem.IsWindows();

    [Theory(Skip = "Unix special files", SkipUnless = nameof(NotOnWindows))]
    [InlineData("load")]
    [InlineData("save")]
    public async Task Irregular5974_Unreadable_sidecar_is_left_alone(string route)
    {
        var project = Project();
        var bookmarks = new BookmarkService();
        var service = new UserSidecarService(bookmarks, new BreakpointService(), projectManager)
        {
            Debounce = debounce.Wait,
        };
        if (route != "load") await service.LoadAsync(project);
        var path = SidecarOf(project);
        await using var fifo = await UnixFifo.Create(path);
        await fifo.Run(async () =>
        {
            if (route == "load")
            {
                await service.LoadAsync(project);
                bookmarks.GetBookmarks(Form1(project)).Should().BeEmpty();
            }
            else await service.SaveAsync(project);
            HexIDE.IO.RegularFile.IsKnownIrregular(path).Should().BeTrue("a failed read must not replace the sidecar");
        });
    }

    [Vb6Format]
    [Fact]
    public async Task A_marked_brand_sidecar_is_loaded_and_saved_by_stock_without_a_second_file()
    {
        var project = Project();
        var path = SidecarOf(project).Replace(".user.hexproj", ".user.rdproj");
        File.WriteAllText(path, """{"kind":"hexide.user-sidecar","version":3,"codeBookmarks":{"Module1":[3]},"future":42}""");
        var bookmarks = new BookmarkService();
        var service = Service(bookmarks);
        await service.LoadAsync(project);
        bookmarks.GetBookmarks(Module1(project)).Should().Equal(4);
        bookmarks.SetBookmarks(Module1(project), [5]);
        await service.SaveAsync(project);
        File.Exists(SidecarOf(project)).Should().BeFalse();
        Read(path)["kind"]!.GetValue<string>().Should().Be("hexide.user-sidecar");
        Read(path)["future"]!.GetValue<int>().Should().Be(42);
        Lines(Read(path), "codeBookmarks", "Module1").Should().Equal(4);
    }

    [Vb6Format]
    [Fact]
    public async Task Saves_add_the_cross_distribution_marker_and_recovery_copies_remain_distinct()
    {
        var project = Project();
        var bookmarks = new BookmarkService();
        var service = Service(bookmarks);
        await service.LoadAsync(project);
        bookmarks.SetBookmarks(Module1(project), [3]);
        await service.SaveAsync(project);
        bookmarks.SetBookmarks(Module1(project), [4]);
        await service.SaveAsync(project);
        Read(SidecarOf(project))["kind"]!.GetValue<string>().Should().Be("hexide.user-sidecar");
        Directory.GetFiles(Path.GetDirectoryName(project.AbsolutePath)!, "*.recovery").Should().NotBeEmpty();
        var reopened = Service(new BookmarkService());
        await reopened.LoadAsync(project);
        await reopened.SaveAsync(project);
        Read(SidecarOf(project))["kind"]!.GetValue<string>().Should().Be("hexide.user-sidecar");
    }

    [Vb6Format]
    [Fact]
    public async Task A_brand_reuses_the_stock_sidecar_without_creating_its_own()
    {
        var project = Project();
        File.WriteAllText(SidecarOf(project), """{"version":3,"codeBookmarks":{"Module1":[3]}}""");
        var bookmarks = new BookmarkService();
        var service = new UserSidecarService(bookmarks, new BreakpointService(), projectManager)
        {
            Identity = new HexIDE.IDE.DistributionIdentity("rdcore", "RDCore") { UserSidecar = ".user.rdproj" },
            Debounce = debounce.Wait
        };
        await service.LoadAsync(project);
        bookmarks.GetBookmarks(Module1(project)).Should().Equal(4);
        bookmarks.SetBookmarks(Module1(project), [5]);
        await service.SaveAsync(project);
        Lines(Read(SidecarOf(project)), "codeBookmarks", "Module1").Should().Equal(4);
        File.Exists(SidecarOf(project).Replace(".user.hexproj", ".user.rdproj")).Should().BeFalse();
    }

    [Vb6Format]
    [Fact]
    public async Task Two_sidecars_load_and_write_nothing_until_the_session_choice_completes()
    {
        var project = Project();
        var stock = SidecarOf(project);
        var brand = stock.Replace(".user.hexproj", ".user.rdproj");
        const string json = """{"kind":"hexide.user-sidecar","version":3,"codeBookmarks":{"Module1":[3]}}""";
        File.WriteAllText(stock, json);
        File.WriteAllText(brand, json);
        var bookmarks = new BookmarkService();
        var answer = new TaskCompletionSource<string?>();
        var prompts = 0;
        var service = new UserSidecarService(bookmarks, new BreakpointService(), projectManager)
        {
            Debounce = debounce.Wait,
            Choose = paths =>
            {
                prompts++;
                paths.Should().BeEquivalentTo(stock, brand);
                return answer.Task;
            }
        };
        var loading = service.LoadAsync(project);
        bookmarks.GetBookmarks(Module1(project)).Should().BeEmpty();
        bookmarks.SetBookmarks(Module1(project), [5]);
        await service.SaveAsync(project);
        File.ReadAllText(stock).Should().Be(json);
        File.ReadAllText(brand).Should().Be(json);
        answer.SetResult(brand);
        await loading;
        await service.SaveAsync(project);
        File.ReadAllText(stock).Should().Be(json);
        File.ReadAllText(brand).Should().NotBe(json);
        Directory.GetFiles(Path.GetDirectoryName(stock)!, "*.user.*").Where(p => !p.EndsWith(".recovery", StringComparison.Ordinal))
            .Should().BeEquivalentTo(stock, brand);
        Close(project);
        await service.LoadAsync(project);
        prompts.Should().Be(1, "the choice lasts for the session, including reopening the project");
    }

    [Vb6Format]
    [Fact]
    public async Task An_adopted_sidecar_stays_the_destination_when_its_marker_is_removed_externally()
    {
        var project = Project();
        var brand = SidecarOf(project).Replace(".user.hexproj", ".user.rdproj");
        File.WriteAllText(brand, """{"kind":"hexide.user-sidecar","version":3}""");
        var bookmarks = new BookmarkService();
        var service = Service(bookmarks);
        await service.LoadAsync(project);
        File.WriteAllText(brand, """{"version":3,"future":42}""");
        bookmarks.SetBookmarks(Module1(project), [5]);
        await service.SaveAsync(project);
        File.Exists(SidecarOf(project)).Should().BeFalse();
        Read(brand)["future"]!.GetValue<int>().Should().Be(42);
        Read(brand)["kind"]!.GetValue<string>().Should().Be("hexide.user-sidecar");
    }

    [Vb6Format]
    [Fact]
    public async Task A_brand_creates_only_its_own_marked_sidecar_when_none_exists()
    {
        var project = Project();
        var bookmarks = new BookmarkService();
        var service = new UserSidecarService(bookmarks, new BreakpointService(), projectManager)
        {
            Identity = new HexIDE.IDE.DistributionIdentity("rdcore", "RDCore") { UserSidecar = ".user.rdproj" },
            Debounce = debounce.Wait
        };
        await service.LoadAsync(project);
        bookmarks.SetBookmarks(Module1(project), [5]);
        await service.SaveAsync(project);
        File.Exists(SidecarOf(project)).Should().BeFalse();
        var brand = SidecarOf(project).Replace(".user.hexproj", ".user.rdproj");
        Read(brand)["kind"]!.GetValue<string>().Should().Be("hexide.user-sidecar");
        Lines(Read(brand), "codeBookmarks", "Module1").Should().Equal(4);
    }

    [Fact]
    public async Task A_linked_sidecar_is_told_once_per_project_and_never_written_through()
    {
        // #5163: #5149 refuses a sidecar that is a link, so a cloned project can't make HexIDE write outside it. That
        // stays, but the person is told once, or every mark set in the project is lost with only a log line to say so.
        var project = Project();
        var link = SidecarOf(project);
        var outside = MakeLink(link);
        var told = new List<(string Project, string State)>();
        var bookmarks = new BookmarkService();
        var breakpoints = new BreakpointService();
        var service = new UserSidecarService(bookmarks, breakpoints, projectManager)
        {
            Debounce = debounce.Wait,
            Unavailable = (path, state) => told.Add((path, state))
        };

        await service.LoadAsync(project);
        told.Should().Equal([(project.AbsolutePath!, link)], "the load finds the link and tells the person");

        bookmarks.SetBookmarks(Module1(project), [5]);
        breakpoints.Toggle(Module1(project), 6);
        await service.SaveAsync(project);
        Close(project);
        await service.LoadAsync(project);
        await service.SaveAsync(project);
        told.Should().HaveCount(1, "the person is told once per project per session, saves and a reopen included");

        Directory.GetFileSystemEntries(Path.GetDirectoryName(link)!).Should().Equal([link], "nothing is written beside the link");
        Directory.GetFileSystemEntries(outside).Should().BeEmpty("nothing is written through the link");

        var other = Project("Q");
        await service.LoadAsync(other);
        told.Should().HaveCount(1, "a project whose sidecar is usable is not reported");
    }

    [Fact]
    public async Task The_linked_sidecar_notice_names_the_project_and_the_refused_path()
    {
        var windows = Substitute.For<IWindowManager>();
        var localization = new HexIDE.Localization.LocalizationService();
        localization.Apply("en");
        var project = Path.Combine(_root, "Q", "Q.vbp");
        var state = Path.Combine(_root, "Q", "Q.user.hexproj");

        await ProjectLocalStateChoice.SidecarUnavailable(windows, localization, project, state);

        await windows.Received(1).MessageBox(
            "Bookmarks, breakpoints and other per-user settings for Q.vbp won't be loaded or saved in this session.\n\n"
            + state + " is a link or junction, or is no longer where it was found, so nothing is read from it or written to it.",
            Distribution.DisplayName, MessageBoxButtons.Ok, MessageBoxIcon.Warning, null, MessageBoxLayout.None);
    }

    private readonly string _root = Path.Combine(
        Path.GetTempPath(), "HexIDE.Tests.Sidecar", Guid.NewGuid().ToString("N"));

    private readonly IProjectManager projectManager = Substitute.For<IProjectManager>();
    private readonly ManualDebounce debounce = new();

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { /* best effort */ }
    }

    private static readonly string TwelveLines = string.Join("\n", Enumerable.Range(1, 12).Select(i => $"' line {i}"));

    /// <summary>
    /// A saved project called <paramref name="name"/> with a twelve-line form and module, alone in a directory of
    /// its own (<paramref name="folder"/>, or one named after it).
    /// </summary>
    private ProjectDefinition Project(string name = "P", string? folder = null)
    {
        var dir = Path.Combine(_root, folder ?? name);
        Directory.CreateDirectory(dir);
        var project = StandInForms.CreateProjectWithForm(name, "Form1");
        project.AddModule(new ModuleDefinition(project, "Module1", ModuleKind.StandardModule));
        project.Forms[0].UpdateCode(TwelveLines);
        project.Modules[0].UpdateCode(TwelveLines);
        project.AbsolutePath = Path.Combine(dir, name + ".vbp");
        return project;
    }

    private static string SidecarOf(ProjectDefinition project) =>
        Path.Combine(Path.GetDirectoryName(project.AbsolutePath)!,
            Path.GetFileNameWithoutExtension(project.AbsolutePath) + ".user.hexproj");

    private string Elsewhere(ProjectDefinition project)
    {
        var dir = Path.Combine(_root, "elsewhere");
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, Path.GetFileName(project.AbsolutePath)!);
    }

    private static DocumentIdentity Form1(ProjectDefinition p) => DocumentIdentity.For(p.Forms[0]);
    private static DocumentIdentity Module1(ProjectDefinition p) => DocumentIdentity.For(p.Modules[0]);

    private void Close(ProjectDefinition project) =>
        projectManager.ProjectUnloaded += Raise.Event<Action<ProjectDefinition>>(project);

    private UserSidecarService Service(BookmarkService bookmarks, BreakpointService? breakpoints = null,
        Func<string, Task<string>>? read = null) =>
        new(bookmarks, breakpoints ?? new BreakpointService(), projectManager)
        {
            Debounce = debounce.Wait,
            ReadText = read ?? (path => Task.FromResult(File.ReadAllText(path))),
        };

    /// <summary>
    /// Makes <paramref name="link"/> a link to an empty folder outside the project, and returns that folder. A
    /// directory junction on Windows, which needs no privilege; a symbolic link elsewhere. Either is a reparse point
    /// the sidecar service refuses (#5149).
    /// </summary>
    private string MakeLink(string link)
    {
        var outside = Path.Combine(_root, "outside");
        Directory.CreateDirectory(outside);
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateSymbolicLink(link, outside);
            return outside;
        }
        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe")
        {
            ArgumentList = { "/d", "/c", "mklink", "/J", link, outside },
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
        })!;
        process.WaitForExit();
        process.ExitCode.Should().Be(0, process.StandardError.ReadToEnd());
        return outside;
    }

    private static JsonObject Read(string path) => JsonNode.Parse(File.ReadAllText(path))!.AsObject();

    private static int[] Lines(JsonObject sidecar, string kind, string document) =>
        sidecar[kind]![document]!.AsArray().Select(n => n!.GetValue<int>()).ToArray();

    private static bool Same(JsonNode? actual, string expected) => JsonNode.DeepEquals(actual, JsonNode.Parse(expected));

    /// <summary>
    /// A debounce that elapses when the test says so, and is cancelled when the service cancels it.
    /// </summary>
    private sealed class ManualDebounce
    {
        private readonly List<TaskCompletionSource> waiting = [];

        public int Started { get; private set; }
        public int Cancelled { get; private set; }

        public Task Wait(CancellationToken token)
        {
            var delay = new TaskCompletionSource();
            Started++;
            token.Register(() =>
            {
                if (delay.TrySetCanceled(token)) Cancelled++;
            });
            waiting.Add(delay);
            return delay.Task;
        }

        /// <summary>Lets every waiting change through, then waits for the saves they start to finish.</summary>
        public async Task ElapseAsync(UserSidecarService service)
        {
            Elapse();
            await service.SettledAsync();
        }

        /// <summary>Lets every waiting change through, without waiting for anything they start.</summary>
        public void Elapse()
        {
            foreach (var delay in waiting) delay.TrySetResult();
            waiting.Clear();
        }
    }

    // ── A. A save rewrites the sidecar; it does not rebuild it ───────────────────────────────────────────

    [Vb6Format]
    [Fact]
    public async Task SavingRetainsPreviousSidecarBytesForRecovery()
    {
        var project = Project();
        var bookmarks = new BookmarkService();
        var sidecar = Service(bookmarks);
        await sidecar.LoadAsync(project);
        bookmarks.SetBookmarks(Form1(project), [1]);
        await sidecar.SaveAsync(project);
        var path = SidecarOf(project);
        var original = File.ReadAllBytes(path);
        bookmarks.SetBookmarks(Form1(project), [2]);
        await sidecar.SaveAsync(project);
        var recovery = Directory.GetFiles(Path.GetDirectoryName(path)!, "*.recovery").Should().ContainSingle().Subject;
        File.ReadAllBytes(recovery).Should().Equal(original);
        Lines(Read(path), "codeBookmarks", "Form1").Should().Equal(2);
    }

    [Vb6Format]
    [Fact]
    public async Task Earlier_versions_go_to_a_folder_of_HexIDEs_own_and_the_projects_stays_clean()
    {
        var own = Path.Combine(_root, "profile", "project-recovery");
        var project = Project();
        var twin = Project();
        twin.AbsolutePath = Elsewhere(project);
        var bookmarks = new BookmarkService();
        var sidecar = new UserSidecarService(bookmarks, new BreakpointService(), projectManager) { Debounce = debounce.Wait, RecoveryRoot = own };
        await sidecar.LoadAsync(project);
        await sidecar.LoadAsync(twin);
        byte[]? before = null;
        for (var line = 1; line <= 8; line++)
        {
            if (line == 8) before = File.ReadAllBytes(SidecarOf(project));
            bookmarks.SetBookmarks(Form1(project), [line]);
            await sidecar.SaveAsync(project);
        }
        bookmarks.SetBookmarks(Form1(twin), [1]);
        await sidecar.SaveAsync(twin);
        bookmarks.SetBookmarks(Form1(twin), [2]);
        await sidecar.SaveAsync(twin);

        Directory.GetFiles(Path.GetDirectoryName(project.AbsolutePath)!, "*.recovery").Should().BeEmpty();
        Directory.GetFiles(Path.GetDirectoryName(twin.AbsolutePath)!, "*.recovery").Should().BeEmpty();
        var kept = Directory.GetDirectories(own).Select(folder => Directory.GetFiles(folder, "*.user.hexproj.*.recovery")).OrderBy(files => files.Length).ToArray();
        kept.Select(files => files.Length).Should().Equal([1, 5], "each project has a folder, and the five newest versions stay");
        kept[1].Select(File.ReadAllBytes).Should().ContainEquivalentOf(before);
        Lines(Read(SidecarOf(project)), "codeBookmarks", "Form1").Should().Equal(8);
    }

    // Only the names a save gives are its to delete, and a clock set back mustn't make the newest copy the oldest.
    [Vb6Format]
    [Fact]
    public async Task Pruning_leaves_a_file_of_someone_elses_and_the_copy_just_made()
    {
        var own = Path.Combine(_root, "profile", "project-recovery");
        var project = Project();
        var bookmarks = new BookmarkService();
        var sidecar = new UserSidecarService(bookmarks, new BreakpointService(), projectManager) { Debounce = debounce.Wait, RecoveryRoot = own };
        await sidecar.LoadAsync(project);
        async Task Save(int line)
        {
            bookmarks.SetBookmarks(Form1(project), [line]);
            await sidecar.SaveAsync(project);
        }
        for (var line = 1; line <= 6; line++) await Save(line);
        var folder = Directory.GetDirectories(own).Single();
        string[] mine = [.. new[] { ".mine.recovery", ".recovery", "..recovery" }.Select(end => Path.Combine(folder, Path.GetFileName(SidecarOf(project)) + end))];
        foreach (var file in mine)
        {
            File.WriteAllText(file, "mine");
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddYears(-1));
        }
        foreach (var copy in Directory.GetFiles(folder).Except(mine))
            File.SetLastWriteTimeUtc(copy, DateTime.UtcNow.AddDays(1));
        var before = File.ReadAllBytes(SidecarOf(project));

        await Save(7);

        mine.Should().OnlyContain(file => File.Exists(file));
        Directory.GetFiles(folder).Select(File.ReadAllBytes).Should().ContainEquivalentOf(before);
    }

    [Vb6Format]
    [Fact]
    public async Task A_version_that_cannot_be_kept_there_leaves_the_sidecar_as_it_was()
    {
        // A file where the folder would go.
        var own = Path.Combine(_root, "not-a-folder");
        Directory.CreateDirectory(_root);
        File.WriteAllText(own, "");
        var project = Project();
        var bookmarks = new BookmarkService();
        var sidecar = new UserSidecarService(bookmarks, new BreakpointService(), projectManager) { Debounce = debounce.Wait, RecoveryRoot = own };
        await sidecar.LoadAsync(project);
        bookmarks.SetBookmarks(Form1(project), [1]);
        await sidecar.SaveAsync(project);
        var before = File.ReadAllBytes(SidecarOf(project));
        bookmarks.SetBookmarks(Form1(project), [2]);
        await sidecar.SaveAsync(project);

        File.ReadAllBytes(SidecarOf(project)).Should().Equal(before);
    }

    // What F5 runs is kept in the user's profile by the project file's path, never in the sidecar, which a download can
    // carry (#5922).
    private string Profile => Path.Combine(_root, "profile");

    private RunChoiceStore ChoicesInProfile() => new(new ProjectRunRecords(Profile));

    private UserSidecarService ServiceWith(IRunChoiceStore choices) =>
        new(new BookmarkService(), new BreakpointService(), projectManager, choices)
        {
            Debounce = debounce.Wait,
            ReadText = path => Task.FromResult(File.ReadAllText(path)),
        };

    [Fact]
    public async Task WhatF5RunsForAProject_IsKeptInTheProfile_NotTheSidecar_AndSurvivesAReopen()
    {
        var project = Project();
        var choices = ChoicesInProfile();
        var sidecar = ServiceWith(choices);
        await sidecar.LoadAsync(project);

        choices.Set(project, "RDCore for HexIDE/RDCore");
        await sidecar.SaveAsync(project);
        Close(project);

        File.Exists(SidecarOf(project)).Should().BeFalse("what F5 runs isn't kept beside the project, where a download can carry it");
        var reopened = Project();
        var again = ChoicesInProfile();
        await ServiceWith(again).LoadAsync(reopened);
        again.Get(reopened).Should().Be("RDCore for HexIDE/RDCore", "the user's own choice survives a reopen");
    }

    [Vb6Format]
    [Fact]
    public async Task AShippedSidecarsRunWithAndLastRunExe_AreLeftInPlace_Unread()
    {
        var project = Project();
        File.WriteAllText(SidecarOf(project), """
            { "version": 3, "runWith": "com.example.shipped/Shipped", "lastRunExe": { "fileName": "P.exe", "hash": "AB12" } }
            """);
        var choices = ChoicesInProfile();
        var bookmarks = new BookmarkService();
        var sidecar = new UserSidecarService(bookmarks, new BreakpointService(), projectManager, choices)
        {
            Debounce = debounce.Wait,
            ReadText = path => Task.FromResult(File.ReadAllText(path)),
        };
        await sidecar.LoadAsync(project);

        choices.HasChoice(project).Should().BeFalse("a file that came with the project chose nothing");
        bookmarks.SetBookmarks(Form1(project), [2]);
        await sidecar.SaveAsync(project);

        var saved = Read(SidecarOf(project));
        saved["runWith"]!.GetValue<string>().Should().Be("com.example.shipped/Shipped");
        saved["lastRunExe"]!["fileName"]!.GetValue<string>().Should().Be("P.exe");
        saved["lastRunExe"]!["hash"]!.GetValue<string>().Should().Be("AB12");
        Lines(saved, "codeBookmarks", "Form1").Should().Equal(2);
        Directory.Exists(Profile).Should().BeFalse("nothing of the shipped file reaches the profile");
    }

    [Fact]
    public async Task AnExplicitInterpreterChoice_IsKeptAndReadBack()
    {
        var project = Project();
        var choices = ChoicesInProfile();
        await ServiceWith(choices).LoadAsync(project);

        choices.Set(project, "RDCore for HexIDE/RDCore");
        choices.Set(project, null);
        Close(project);

        var reopened = Project();
        var again = ChoicesInProfile();
        await ServiceWith(again).LoadAsync(reopened);
        again.Get(reopened).Should().BeNull();
        again.HasChoice(reopened).Should().BeTrue();
    }

    [Fact]
    public async Task AChoiceMadeBeforeTheFirstSave_IsKeptAtThePathTheProjectIsSavedTo()
    {
        var project = Project();
        var path = project.AbsolutePath;
        project.AbsolutePath = null;
        var choices = ChoicesInProfile();
        var sidecar = ServiceWith(choices);

        choices.Set(project, "RDCore for HexIDE/RDCore");
        Directory.Exists(Profile).Should().BeFalse("a project never saved has nowhere to be kept yet");
        project.AbsolutePath = path;
        await sidecar.SaveAsync(project);
        Close(project);

        var reopened = Project();
        var again = ChoicesInProfile();
        await ServiceWith(again).LoadAsync(reopened);
        again.Get(reopened).Should().Be("RDCore for HexIDE/RDCore");
    }

    [Vb6Format]
    [Fact]
    public async Task SavingPreservesFileAtOldStagingName()
    {
        var project = Project();
        var bookmarks = new BookmarkService();
        var sidecar = Service(bookmarks);
        await sidecar.LoadAsync(project);
        bookmarks.SetBookmarks(Form1(project), [1]);
        File.WriteAllText(SidecarOf(project) + ".tmp", "user file");

        await sidecar.SaveAsync(project);

        Lines(Read(SidecarOf(project)), "codeBookmarks", "Form1").Should().Equal(1);
        File.ReadAllText(SidecarOf(project) + ".tmp").Should().Be("user file");
    }

    [Vb6Format]
    [Fact]
    public async Task ContentThisVersionDoesNotRecogniseSurvivesASave()
    {
        // The user-sidecar spec's scenario, exactly as #466 reports it: the watches key used to vanish. The file is
        // in the format before lines counted from the top of the file, so its bookmark comes back under the key
        // that format is written with now; Form1 has no header, so its line does not move.
        var project = Project();
        File.WriteAllText(SidecarOf(project),
            """{ "version": 1, "bookmarks": { "vb6://form/Form1": [1] }, "watches": ["x + 1"] }""");
        var bookmarks = new BookmarkService();
        var sidecar = Service(bookmarks);
        await sidecar.LoadAsync(project);

        bookmarks.SetBookmarks(Form1(project), [1, 3]);
        await sidecar.SaveAsync(project);

        var written = Read(SidecarOf(project));
        Same(written["watches"], """["x + 1"]""").Should().BeTrue(
            "the unrecognised key is still there with its value, whatever escaping the writer chose");
        Lines(written, "codeBookmarks", "Form1").Should().Equal(1, 3);
    }

    [Vb6Format]
    [Fact]
    public async Task ASidecarFromANewerVersionKeepsItsVersionAndItsContent()
    {
        // Keeping the content and stamping it with this build's version would misdescribe it: the newer build
        // would read its own keys as written by this one.
        var project = Project();
        File.WriteAllText(SidecarOf(project),
            """{ "version": 4, "codeBookmarks": { "Form1": [1] }, "marks": { "Form1": { "bookmarks": [9] } } }""");
        var bookmarks = new BookmarkService();
        var sidecar = Service(bookmarks);
        await sidecar.LoadAsync(project);

        bookmarks.SetBookmarks(Form1(project), [2]);
        await sidecar.SaveAsync(project);

        var written = Read(SidecarOf(project));
        written["version"]!.GetValue<int>().Should().Be(4);
        Same(written["marks"], """{"Form1":{"bookmarks":[9]}}""").Should().BeTrue();
        Lines(written, "codeBookmarks", "Form1").Should().Equal(2);
    }

    [Vb6Format]
    [Fact]
    public async Task ContentAnotherVersionWroteWhileTheProjectWasOpenSurvivesASave()
    {
        // What is kept is what the file holds when it is rewritten, not what it held when the project opened.
        var project = Project();
        File.WriteAllText(SidecarOf(project), """{ "version": 1, "bookmarks": { "Form1": [1] } }""");
        var bookmarks = new BookmarkService();
        var sidecar = Service(bookmarks);
        await sidecar.LoadAsync(project);

        File.WriteAllText(SidecarOf(project),
            """{ "version": 4, "codeBookmarks": { "Form1": [1] }, "marks": { "Form1": { "bookmarks": [9] } } }""");
        bookmarks.SetBookmarks(Form1(project), [1, 4]);
        await sidecar.SaveAsync(project);

        var written = Read(SidecarOf(project));
        written["version"]!.GetValue<int>().Should().Be(4);
        Same(written["marks"], """{"Form1":{"bookmarks":[9]}}""").Should().BeTrue();
        Lines(written, "codeBookmarks", "Form1").Should().Equal([1, 4], "for this build's own keys, this session wins");
    }

    [Vb6Format]
    [Fact]
    public async Task ASidecarThatAppearsWhileTheProjectIsOpenIsKeptAsTheProjectsOwn()
    {
        // Opened with no sidecar; one arrives, from a pull or another machine. It is this project's file.
        var project = Project();
        var bookmarks = new BookmarkService();
        var sidecar = Service(bookmarks);
        await sidecar.LoadAsync(project);

        File.WriteAllText(SidecarOf(project), """{ "version": 1, "watches": ["x"] }""");
        bookmarks.SetBookmarks(Form1(project), [2]);
        await sidecar.SaveAsync(project);

        var written = Read(SidecarOf(project));
        Same(written["watches"], """["x"]""").Should().BeTrue();
        Lines(written, "codeBookmarks", "Form1").Should().Equal(2);
    }

    // ── Two HexIDEs with one project open (#8733) ─────────────

    /// <summary>One HexIDE with the project open: its own marks, and its own view of the file.</summary>
    private sealed class Session(UserSidecarService service, BookmarkService bookmarks, BreakpointService breakpoints, ProjectDefinition project)
    {
        public ProjectDefinition Project => project;
        public BreakpointService Breakpoints => breakpoints;
        public BookmarkService Bookmarks => bookmarks;
        public DocumentIdentity Module => DocumentIdentity.For(project.Modules[0]);
        public DocumentIdentity Class => DocumentIdentity.For(project.Modules[1]);
        public Task Save() => service.SaveAsync(project);

        public async Task Break(params int[] lines)
        {
            breakpoints.SetDocument(Module, lines.Select(line => line + HeaderLines));
            await service.SaveAsync(project);
        }

        public async Task Mark(params int[] lines)
        {
            bookmarks.SetBookmarks(Module, [.. lines.Select(line => line + HeaderLines)]);
            await service.SaveAsync(project);
        }

        public async Task Condition(int line, string? expression)
        {
            breakpoints.SetCondition(Module, line + HeaderLines, expression);
            await service.SaveAsync(project);
        }

        public int[] Shown => [.. breakpoints.GetBreakpoints(Module).Select(line => line - HeaderLines)];
        private int HeaderLines => DocumentContent.TextOf(Module, null).HeaderLineCount;
    }

    private async Task<(Session First, Session Second)> OpenTwice(string? sidecar = null, Action<ModuleDefinition>? prepare = null)
    {
        if (sidecar is not null) File.WriteAllText(SidecarOf(Project()), sidecar);
        var sessions = new List<Session>();
        for (var i = 0; i < 2; i++)
        {
            var (bookmarks, breakpoints) = (new BookmarkService(), new BreakpointService());
            var (service, project) = (Service(bookmarks, breakpoints), Project());
            project.AddModule(new ModuleDefinition(project, "Class1", ModuleKind.ClassModule));
            prepare?.Invoke(project.Modules[0]);
            await service.LoadAsync(project);
            sessions.Add(new Session(service, bookmarks, breakpoints, project));
        }
        return (sessions[0], sessions[1]);
    }

    private int[] InFile(string kind = "codeBreakpoints") =>
        File.Exists(SidecarOf(Project())) && Read(SidecarOf(Project()))[kind]?["Module1"] is JsonArray lines
            ? [.. lines.Select(line => line!.GetValue<int>())] : [];

    [Vb6Format]
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EachOfTwoSessionsKeepsTheOthersMarks(bool startsWithSome)
    {
        var (first, second) = await OpenTwice(startsWithSome
            ? """{"kind":"hexide.user-sidecar","version":3,"codeBreakpoints":{"Module1":[2]},"codeBookmarks":{"Module1":[1]}}""" : null);
        int[] start = startsWithSome ? [2] : [];

        await first.Break([.. start, 6]);
        await second.Break([.. start, 7]);
        await first.Break([.. start, 4, 6]);
        await second.Mark([.. startsWithSome ? [1] : Array.Empty<int>(), 9]);

        InFile().Should().Equal([.. start, 4, 6, 7]);
        InFile("codeBookmarks").Should().Equal(startsWithSome ? [1, 9] : [9]);
        await first.Mark([.. startsWithSome ? [1] : Array.Empty<int>(), 3]);
        InFile("codeBookmarks").Should().Equal(startsWithSome ? [1, 3, 9] : [3, 9]);
        first.Shown.Should().Equal([.. start, 4, 6]);
        second.Shown.Should().Equal([.. start, 7]);
    }

    // What the other took away stays away, although this one still shows it.
    [Vb6Format]
    [Theory]
    [InlineData("Module1")]
    [InlineData("vb6://module/module1")] // as older files spell it
    public async Task AMarkRemovedInOneOfTwoSessionsIsNotBroughtBackByTheOther(string key)
    {
        var (first, second) = await OpenTwice($$$"""{"kind":"hexide.user-sidecar","version":3,"codeBreakpoints":{"{{{key}}}":[2,5]}}""");

        await first.Break(2);
        InFile().Should().Equal(2);
        await second.Break(2, 5, 8);
        InFile().Should().Equal(2, 8);
        await second.Break(2, 5, 8, 9);
        InFile().Should().Equal(2, 8, 9);

        // Set anew here, it's a change made here.
        await second.Break(2, 8, 9);
        await second.Break(2, 5, 8, 9);
        InFile().Should().Equal(2, 5, 8, 9);
    }

    [Vb6Format]
    [Fact]
    public async Task AMarkOfTheOtherSessionGoesOnceItWasSetAndRemovedHereToo()
    {
        var (first, second) = await OpenTwice();
        await first.Break(6);
        await second.Break(6);
        InFile().Should().Equal(6);

        await second.Break();

        InFile().Should().BeEmpty();
        await first.Break(6, 7);
        InFile().Should().Equal(7);
    }

    [Vb6Format]
    [Fact]
    public async Task ABreakpointsConditionGoesWithItAndTheOneChangedHereWins()
    {
        var (first, second) = await OpenTwice("""{"kind":"hexide.user-sidecar","version":3,"codeBreakpoints":{"Module1":[2,3]},"codeBreakpointConditions":{"Module1":{"2":"a","3":"b"}}}""");

        await first.Break(2, 3, 6);
        await first.Condition(6, "mine");
        await first.Condition(2, "changed in the first");
        await second.Condition(3, "changed in the second");

        InFile().Should().Equal(2, 3, 6);
        Same(Read(SidecarOf(first.Project))["codeBreakpointConditions"]!["Module1"],
            """{"2":"changed in the first","3":"changed in the second","6":"mine"}""").Should().BeTrue(File.ReadAllText(SidecarOf(first.Project)));

        await first.Condition(2, null);
        await second.Break(2, 3, 9);

        Same(Read(SidecarOf(first.Project))["codeBreakpointConditions"]!["Module1"],
            """{"3":"changed in the second","6":"mine"}""").Should().BeTrue(File.ReadAllText(SidecarOf(first.Project)));
    }

    // A class's header lines are counted in the file and kept under names of their own.
    [Vb6Format]
    [Fact]
    public async Task MarksInAClassesHeaderAreKeptAsThoseInItsCodeAre()
    {
        var (first, second) = await OpenTwice();
        DocumentContent.TextOf(first.Class, null).HeaderLineCount.Should().BeGreaterThan(4);
        first.Breakpoints.SetDocument(first.Class, [2]);
        first.Bookmarks.SetBookmarks(first.Class, [1]);
        first.Breakpoints.SetCondition(first.Class, 2, "mine");
        await first.Save();
        second.Breakpoints.SetDocument(second.Class, [3]);
        second.Bookmarks.SetBookmarks(second.Class, [2]);
        second.Breakpoints.SetCondition(second.Class, 3, "yours");
        await second.Save();
        first.Breakpoints.SetCondition(first.Class, 2, null);
        first.Breakpoints.SetDocument(first.Class, [2, 4]);
        await first.Save();

        var file = Read(SidecarOf(first.Project));
        Lines(file, "headerBreakpoints", "Class1").Should().Equal(2, 3, 4);
        Lines(file, "headerBookmarks", "Class1").Should().Equal(1, 2);
        Same(file["headerBreakpointConditions"]!["Class1"], """{"3":"yours"}""").Should().BeTrue(file.ToJsonString());
    }

    // A copy saved somewhere else holds the marks this window shows. The other window still has the project where it was.
    [Vb6Format]
    [Fact]
    public async Task ASaveSomewhereElseTakesThisSessionsMarksOnly()
    {
        var (first, second) = await OpenTwice("""{"kind":"hexide.user-sidecar","version":3,"codeBreakpoints":{"Module1":[2]},"codeBookmarks":{"Module1":[1]}}""");
        await second.Break(2, 7);
        await second.Mark(1, 8);
        await first.Break(2, 6);
        var before = File.ReadAllText(SidecarOf(first.Project));

        first.Project.AbsolutePath = Elsewhere(first.Project);
        await first.Save();

        var copy = Read(SidecarOf(first.Project));
        Lines(copy, "codeBreakpoints", "Module1").Should().Equal(2, 6);
        Lines(copy, "codeBookmarks", "Module1").Should().Equal(1);
        File.ReadAllText(SidecarOf(second.Project)).Should().Be(before);
        InFile().Should().Equal(2, 6, 7);
    }

    // An entry for a module the project doesn't have is carried as it was written, and only once.
    [Vb6Format]
    [Fact]
    public async Task AnEntryForAModuleThatIsNotThereKeepsItsOwnSpelling()
    {
        var (first, second) = await OpenTwice("""{"kind":"hexide.user-sidecar","version":3,"codeBreakpoints":{"vb6://module/Gone":[4]}}""");
        await first.Break(6);
        await second.Break(7);
        await first.Break(6, 8);

        Same(Read(SidecarOf(first.Project))["codeBreakpoints"], """{"vb6://module/Gone":[4],"Module1":[6,7,8]}""")
            .Should().BeTrue(File.ReadAllText(SidecarOf(first.Project)));
    }

    // The third line moved into the header on loading, so everything behind it has one less than an older build's numbers.
    private static void HeaderCollected(ModuleDefinition module) =>
        (module.LoadedLineMap, module.LoadedOldHeaderLines) = ([.. Enumerable.Range(0, 13).Select(line => line < 3 ? line : line - 1)], 1);

    [Vb6Format]
    [Fact]
    public async Task AModuleWhoseHeaderWasCollectedKeepsTheOthersMarksToo()
    {
        var (first, second) = await OpenTwice(prepare: HeaderCollected);
        await first.Break(6);
        await second.Break(7);
        await first.Break(4, 6);
        InFile().Should().Equal(4, 6, 7);
    }

    // Both read the older numbers, and the first has written the new ones since. What the second one sets must be there.
    [Vb6Format]
    [Fact]
    public async Task AMarkSetHereIsNotTakenForOneOfTheOlderNumbers()
    {
        var (_, second) = await OpenTwice("""{"kind":"hexide.user-sidecar","version":3,"codeBreakpoints":{"Module1":[6]}}""", HeaderCollected);
        var (first, _) = await OpenTwice(prepare: HeaderCollected);
        await first.Break(5, 9);
        second.Shown.Should().Equal(5);

        await second.Break(5, 6);

        InFile().Should().Contain([5, 6]);
    }

    // A HexIDE from before module headers were collected counts such a module's lines otherwise. Its numbers are moved on loading,
    // so they can't be compared with the ones here until this build has written the file.
    [Vb6Format]
    [Fact]
    public async Task LinesCountedTheOlderWayAreNotMixedWithThese()
    {
        var project = Project();
        HeaderCollected(project.Modules[0]);
        var older = """{"kind":"hexide.user-sidecar","version":3,"codeBreakpoints":{"Module1":[6]}}""";
        File.WriteAllText(SidecarOf(project), older);
        var (bookmarks, breakpoints) = (new BookmarkService(), new BreakpointService());
        var service = Service(bookmarks, breakpoints);
        await service.LoadAsync(project);
        var session = new Session(service, bookmarks, breakpoints, project);
        session.Shown.Should().Equal(5);

        await session.Break(5, 9);
        InFile().Should().Equal(5, 9);

        // From now on the file counts as this build does, and another session's marks are kept.
        var mine = Read(SidecarOf(project));
        mine["collectedModuleHeaders"]!.AsArray().Select(name => name!.GetValue<string>()).Should().Equal("Module1");
        mine["codeBreakpoints"]!["Module1"]!.AsArray().Add(11);
        File.WriteAllText(SidecarOf(project), mine.ToJsonString());
        await session.Break(5);
        InFile().Should().Equal(5, 11);

        // The older build writes it again: its numbers aren't these, so this session's marks stand.
        File.WriteAllText(SidecarOf(project), older);
        await session.Break(5, 10);
        InFile().Should().Equal(5, 10);
    }

    // Renamed here, this session's marks go under the new name. The other still has the module by its old one.
    [Vb6Format]
    [Fact]
    public async Task ARenameInOneOfTwoSessionsLeavesTheOthersMarksWhereItHasThem()
    {
        var (first, second) = await OpenTwice();
        await first.Break(6);
        await second.Break(7);

        first.Project.Modules[0].Name = "Renamed";
        await first.Break(6);

        InFile().Should().Equal(7);
        Lines(Read(SidecarOf(first.Project)), "codeBreakpoints", "Renamed").Should().Equal(6);
    }

    // The last mark and the last condition too, though this window still shows them and writes the file for another reason.
    [Vb6Format]
    [Fact]
    public async Task TheLastMarkAndConditionRemovedInOneAreNotBroughtBackByTheOther()
    {
        var (first, second) = await OpenTwice("""{"kind":"hexide.user-sidecar","version":3,"codeBreakpoints":{"Module1":[5]},"codeBreakpointConditions":{"Module1":{"5":"a"}}}""");

        await first.Condition(5, null);
        await second.Mark(3);
        Read(SidecarOf(first.Project)).ContainsKey("codeBreakpointConditions").Should().BeFalse(File.ReadAllText(SidecarOf(first.Project)));
        InFile().Should().Equal(5);

        await first.Break();
        await second.Mark(3, 4);
        InFile().Should().BeEmpty();
        InFile("codeBookmarks").Should().Equal(3, 4);
    }

    // A mark that couldn't be placed is still dropped from the file, as before (#574), and nobody else's is.
    [Vb6Format]
    [Fact]
    public async Task ALineTheDocumentDoesNotHaveStillLeavesTheFile()
    {
        var (first, second) = await OpenTwice("""{"kind":"hexide.user-sidecar","version":3,"codeBreakpoints":{"Module1":[2,900]}}""");
        await second.Break(2, 5);
        InFile().Should().Equal(2, 5);
        await first.Break(2, 6);
        InFile().Should().Equal(2, 5, 6);
    }

    [Vb6Format]
    [Fact]
    public async Task ASidecarWithNoVersionIsWrittenAsThisVersion()
    {
        var project = Project();
        File.WriteAllText(SidecarOf(project), """{ "bookmarks": { "Form1": [1] } }""");
        var bookmarks = new BookmarkService();
        var sidecar = Service(bookmarks);
        await sidecar.LoadAsync(project);

        bookmarks.SetBookmarks(Form1(project), [1, 2]);
        await sidecar.SaveAsync(project);

        Read(SidecarOf(project))["version"]!.GetValue<int>().Should().Be(3);
    }

    [Fact]
    public async Task SavingAProjectWithNothingToRecordCreatesNoSidecar()
    {
        var project = Project();
        var sidecar = Service(new BookmarkService());
        await sidecar.LoadAsync(project);

        await sidecar.SaveAsync(project);

        File.Exists(SidecarOf(project)).Should().BeFalse("the sidecar is created only when there is state to record");
    }

    [Vb6Format]
    [Fact]
    public async Task RemovingTheLastMarkRewritesTheSidecarRatherThanDeletingIt()
    {
        // It may hold what this build does not understand, and it is a file the user may have committed. An empty
        // kind is left out rather than written as null.
        var project = Project();
        File.WriteAllText(SidecarOf(project),
            """{ "version": 1, "bookmarks": { "Form1": [1] }, "watches": ["x"] }""");
        var bookmarks = new BookmarkService();
        var sidecar = Service(bookmarks);
        await sidecar.LoadAsync(project);

        bookmarks.SetBookmarks(Form1(project), []);
        await sidecar.SaveAsync(project);

        Read(SidecarOf(project)).Select(p => p.Key).Should().BeEquivalentTo("kind", "version", "watches");
    }

    [Vb6Format]
    [Fact]
    public async Task RemovingTheLastMarkFromASidecarHoldingNothingElseKeepsTheFile()
    {
        var project = Project();
        File.WriteAllText(SidecarOf(project), """{ "version": 1, "bookmarks": { "Form1": [1] } }""");
        var bookmarks = new BookmarkService();
        var sidecar = Service(bookmarks);
        await sidecar.LoadAsync(project);

        bookmarks.SetBookmarks(Form1(project), []);
        await sidecar.SaveAsync(project);

        Read(SidecarOf(project)).Select(p => p.Key).Should().BeEquivalentTo("kind", "version");
    }

    [Fact]
    public async Task ASidecarThatCannotBeReadIsNotRewritten_AndTheLogSaysSo()
    {
        // Everything in it is content this build does not understand, so rewriting it would lose all of it. The
        // paths that run in the IDE are the debounced save and the save on closing, so those are what is driven.
        var project = Project();
        const string damaged = """{ "version": 1, "bookmarks": { "Form1": [1] """;
        File.WriteAllText(SidecarOf(project), damaged);
        var bookmarks = new BookmarkService();
        var sidecar = Service(bookmarks);
        using var log = new CapturedLog();
        await sidecar.LoadAsync(project);

        bookmarks.SetBookmarks(Form1(project), [4]);
        await debounce.ElapseAsync(sidecar);
        bookmarks.SetBookmarks(Form1(project), [4, 5]);
        Close(project);

        File.ReadAllText(SidecarOf(project)).Should().Be(damaged);
        log.Messages.Count(m => m.Contains("is not rewritten")).Should().Be(1, "the refusal is logged once, not per change");
    }

    [Fact]
    public async Task ASidecarRepairedWhileTheProjectIsOpenIsStillNotRewrittenUntilItIsReopened()
    {
        // Its marks never reached the stores, so a save now would write the project's documents without them. The
        // refusal holds until the project is opened again and reads them.
        var project = Project();
        File.WriteAllText(SidecarOf(project), "not json");
        var bookmarks = new BookmarkService();
        var sidecar = Service(bookmarks);
        await sidecar.LoadAsync(project);

        const string repaired = """{ "version": 1, "breakpoints": { "Module1": [3] } }""";
        File.WriteAllText(SidecarOf(project), repaired);
        bookmarks.SetBookmarks(Form1(project), [2]);
        await debounce.ElapseAsync(sidecar);

        File.ReadAllText(SidecarOf(project)).Should().Be(repaired);
    }

    [Fact]
    public async Task ASidecarWhoseMarksCannotBeAppliedIsNotRewritten()
    {
        // It parses, but a document's lines are null: some marks may have reached the stores and some not, so a
        // rewrite would keep only those that did.
        var project = Project();
        const string odd = """{ "version": 1, "bookmarks": { "Form1": null }, "watches": ["x"] }""";
        File.WriteAllText(SidecarOf(project), odd);
        var bookmarks = new BookmarkService();
        var sidecar = Service(bookmarks);
        await sidecar.LoadAsync(project);

        bookmarks.SetBookmarks(Module1(project), [2]);
        await debounce.ElapseAsync(sidecar);

        File.ReadAllText(SidecarOf(project)).Should().Be(odd);
    }

    /// <summary>
    /// A null where an entry's lines belong fails the read in either format, before any of the file's marks reach
    /// the stores, and the file is then not rewritten (#273 task 3.17).
    /// </summary>
    /// <remarks>
    /// The good entry is one the read reaches before the null: the earlier format's keys are read before the new
    /// ones, and bookmarks before breakpoints. A read that placed each entry as it went would leave it in the store.
    /// </remarks>
    [Theory]
    [InlineData("""{ "version": 1, "breakpoints": { "Module1": [3] }, "fileBookmarks": { "Form1": null } }""")]
    [InlineData("""{ "version": 2, "fileBookmarks": { "Module1": [3] }, "fileBreakpoints": { "Form1": null } }""")]
    [InlineData("""{ "version": 3, "fileBreakpoints": { "Module1": [3] }, "codeBookmarks": { "Form1": null } }""")]
    [InlineData("""{ "version": 3, "codeBookmarks": { "Module1": [3] }, "codeBreakpoints": { "Form1": null } }""")]
    [InlineData("""{ "version": 3, "codeBookmarks": { "Module1": [3] }, "headerBookmarks": { "Form1": null } }""")]
    [InlineData("""{ "version": 3, "codeBookmarks": { "Module1": [3] }, "headerBreakpoints": { "Form1": null } }""")]
    public async Task ANullWhereAnEntrysLinesBelongFailsTheReadInAnyFormat(string odd)
    {
        var project = Project();
        File.WriteAllText(SidecarOf(project), odd);
        var bookmarks = new BookmarkService();
        var breakpoints = new BreakpointService();
        var sidecar = Service(bookmarks, breakpoints);
        using var log = new CapturedLog();

        await sidecar.LoadAsync(project);

        breakpoints.GetBreakpoints(Module1(project)).Should().BeEmpty("nothing of a sidecar that cannot be applied is");
        bookmarks.GetBookmarks(Module1(project)).Should().BeEmpty();
        log.Messages.Should().Contain(m => m.StartsWith("Failed to apply user sidecar"));

        bookmarks.SetBookmarks(Form1(project), [2]);
        await debounce.ElapseAsync(sidecar);

        File.ReadAllText(SidecarOf(project)).Should().Be(odd);
    }

    [Fact]
    public async Task ASidecarThatStopsBeingReadableWhileTheProjectIsOpenIsNotRewritten()
    {
        // A pull that leaves conflict markers in it, say. It is read again at the save, and refused then.
        var project = Project();
        File.WriteAllText(SidecarOf(project), """{ "version": 1, "bookmarks": { "Form1": [1] } }""");
        var bookmarks = new BookmarkService();
        var sidecar = Service(bookmarks);
        await sidecar.LoadAsync(project);

        const string conflicted = "<<<<<<< HEAD\n{ \"version\": 1 }\n=======\n{ \"version\": 2 }\n>>>>>>> theirs\n";
        File.WriteAllText(SidecarOf(project), conflicted);
        bookmarks.SetBookmarks(Form1(project), [1, 2]);
        await debounce.ElapseAsync(sidecar);

        File.ReadAllText(SidecarOf(project)).Should().Be(conflicted);
    }

    [Vb6Format]
    [Fact]
    public async Task ASidecarThatCanNoLongerBeReadIsReportedOnce()
    {
        var project = Project();
        File.WriteAllText(SidecarOf(project), """{ "version": 1, "bookmarks": { "Form1": [1] } }""");
        var bookmarks = new BookmarkService();
        var sidecar = Service(bookmarks);
        await sidecar.LoadAsync(project);
        File.WriteAllText(SidecarOf(project), "not json any more");
        using var log = new CapturedLog();

        bookmarks.SetBookmarks(Form1(project), [1, 2]);
        await debounce.ElapseAsync(sidecar);
        bookmarks.SetBookmarks(Form1(project), [1, 2, 3]);
        await debounce.ElapseAsync(sidecar);
        Close(project);

        log.Messages.Count(m => m.Contains("can no longer be read")).Should().Be(1);
    }

    [Vb6Format]
    [Fact]
    public async Task ASidecarDeletedWhileTheProjectIsOpenIsNotRecreatedWithWhatItHeld()
    {
        // Deleting it is how a developer discards what it held. The marks are this session's, so they are
        // written again; nothing else of it is.
        var project = Project();
        File.WriteAllText(SidecarOf(project),
            """{ "version": 4, "codeBookmarks": { "Form1": [1] }, "marks": { "Form1": { "bookmarks": [9] } } }""");
        var bookmarks = new BookmarkService();
        var sidecar = Service(bookmarks);
        await sidecar.LoadAsync(project);

        File.Delete(SidecarOf(project));
        bookmarks.SetBookmarks(Form1(project), [1, 2]);
        await sidecar.SaveAsync(project);

        var written = Read(SidecarOf(project));
        written.Select(p => p.Key).Should().BeEquivalentTo("kind", "version", "codeBookmarks");
        written["version"]!.GetValue<int>().Should().Be(3);
    }

    [Vb6Format]
    [Fact]
    public async Task TwoKeysNamingOneDocumentAreUnited()
    {
        // Both spellings, as a merge of two sidecars can leave them. Setting each in turn kept only the last.
        var project = Project();
        File.WriteAllText(SidecarOf(project),
            """{ "version": 1, "breakpoints": { "vb6://form/Form1": [3], "Form1": [5] } }""");
        var breakpoints = new BreakpointService();
        var sidecar = Service(new BookmarkService(), breakpoints);

        await sidecar.LoadAsync(project);

        breakpoints.GetBreakpoints(Form1(project)).Should().BeEquivalentTo([3, 5]);
    }

    // ── A project saved elsewhere ─────────────────────────────────────────────────────────────────────────

    [Vb6Format]
    [Fact]
    public async Task ASidecarsContentMovesWithAProjectSavedElsewhere()
    {
        var project = Project();
        File.WriteAllText(SidecarOf(project), """{ "version": 1, "bookmarks": { "Form1": [1] }, "watches": ["x"] }""");
        var sidecar = Service(new BookmarkService());
        await sidecar.LoadAsync(project);

        project.AbsolutePath = Elsewhere(project);
        await sidecar.SaveAsync(project);

        var written = Read(SidecarOf(project));
        Same(written["watches"], """["x"]""").Should().BeTrue();
        Lines(written, "codeBookmarks", "Form1").Should().Equal(1);
    }

    [Vb6Format]
    [Fact]
    public async Task ASidecarHoldingOnlyContentThisVersionDoesNotUnderstandMovesWithTheProjectToo()
    {
        // A newer build's marks under keys this one does not know count as something to record: the project has
        // no marks this build can see, and still takes them with it.
        var project = Project();
        File.WriteAllText(SidecarOf(project), """{ "version": 4, "marks": { "Form1": { "bookmarks": [9] } } }""");
        var sidecar = Service(new BookmarkService());
        await sidecar.LoadAsync(project);

        project.AbsolutePath = Elsewhere(project);
        await sidecar.SaveAsync(project);

        var written = Read(SidecarOf(project));
        written["version"]!.GetValue<int>().Should().Be(4);
        Same(written["marks"], """{"Form1":{"bookmarks":[9]}}""").Should().BeTrue();
    }

    [Vb6Format]
    [Fact]
    public async Task ASidecarAlreadyWhereAProjectIsSavedIsReplacedByTheProjectsOwn()
    {
        // As the project file beside it is. Its content belongs to whatever project was there before.
        var project = Project();
        File.WriteAllText(SidecarOf(project), """{ "version": 1, "bookmarks": { "Form1": [1] } }""");
        var sidecar = Service(new BookmarkService());
        await sidecar.LoadAsync(project);

        var destination = Elsewhere(project);
        File.WriteAllText(Path.ChangeExtension(destination, null) + ".user.hexproj",
            """{ "version": 4, "codeBookmarks": { "Form1": [11] }, "stale": true }""");
        project.AbsolutePath = destination;
        await sidecar.SaveAsync(project);

        var written = Read(SidecarOf(project));
        written.ContainsKey("stale").Should().BeFalse();
        written["version"]!.GetValue<int>().Should().Be(3, "the project's own sidecar was migrated as it opened");
        Lines(written, "codeBookmarks", "Form1").Should().Equal(1);
    }

    [Vb6Format]
    [Fact]
    public async Task ANewProjectsFirstSaveReplacesAStaleSidecarRatherThanTakingItsContent()
    {
        // A sidecar left beside where a deleted project was. Its marks and its keys are that project's: none of it
        // is grafted onto the new one, which would later show marks nobody set in it.
        var project = Project();
        File.WriteAllText(SidecarOf(project),
            """{ "version": 4, "codeBookmarks": { "Form1": [5] }, "bookmarks": { "Form1": [4] }, "marks": { "Form1": { "bookmarks": [9] } } }""");
        var bookmarks = new BookmarkService();
        var breakpoints = new BreakpointService();
        var sidecar = Service(bookmarks, breakpoints);

        breakpoints.SetDocument(Module1(project), [2]);
        await sidecar.SaveAsync(project);

        var written = Read(SidecarOf(project));
        written.Select(p => p.Key).Should().BeEquivalentTo("kind", "version", "codeBreakpoints");
        written["version"]!.GetValue<int>().Should().Be(3);
        Lines(written, "codeBreakpoints", "Module1").Should().Equal(1);
        bookmarks.GetBookmarks(Form1(project)).Should().BeEmpty();
    }

    [Vb6Format]
    [Fact]
    public async Task AWriteThatFailsAtANewPlaceDoesNotMakeItTheProjectsOwn()
    {
        // Otherwise the next save would read the sidecar lying there as the project's own and keep its content.
        var project = Project();
        File.WriteAllText(SidecarOf(project), """{ "version": 1, "bookmarks": { "Form1": [1] } }""");
        var sidecar = Service(new BookmarkService());
        await sidecar.LoadAsync(project);

        var destination = Elsewhere(project);
        var lyingThere = Path.ChangeExtension(destination, null) + ".user.hexproj";
        File.WriteAllText(lyingThere, """{ "version": 1, "stale": true }""");
        project.AbsolutePath = destination;
        Directory.CreateDirectory(lyingThere + ".tmp");
        await sidecar.SaveAsync(project);
        Directory.Delete(lyingThere + ".tmp");
        await sidecar.SaveAsync(project);

        var written = Read(lyingThere);
        written.ContainsKey("stale").Should().BeFalse();
        Lines(written, "codeBookmarks", "Form1").Should().Equal(1);
    }

    [Vb6Format]
    [Fact]
    public async Task AWriteThatFailsAtANewPlaceIsMadeAgainWhenTheProjectCloses()
    {
        // No mark changed, so nothing but the failed write itself says the sidecar is owed there.
        var project = Project();
        File.WriteAllText(SidecarOf(project), """{ "version": 1, "bookmarks": { "Form1": [1] }, "watches": ["x"] }""");
        var sidecar = Service(new BookmarkService());
        await sidecar.LoadAsync(project);

        project.AbsolutePath = Elsewhere(project);
        var blocker = SidecarOf(project);
        Directory.CreateDirectory(blocker);
        await sidecar.SaveAsync(project);
        Directory.Delete(blocker);
        Close(project);

        var written = Read(SidecarOf(project));
        Same(written["watches"], """["x"]""").Should().BeTrue();
        Lines(written, "codeBookmarks", "Form1").Should().Equal(1);
    }

    [Fact]
    public async Task ASidecarThatAppearsAfterASaveWithNothingToRecordIsKeptAsTheProjectsOwn()
    {
        // A new project saved with no marks writes nothing, and its place is its own from then on: a sidecar
        // another build writes there is kept, as it would be for a project opened there.
        var project = Project();
        var bookmarks = new BookmarkService();
        var sidecar = Service(bookmarks);
        await sidecar.SaveAsync(project);
        File.Exists(SidecarOf(project)).Should().BeFalse();

        File.WriteAllText(SidecarOf(project), """{ "version": 4, "marks": { "Form1": { "bookmarks": [9] } } }""");
        bookmarks.SetBookmarks(Form1(project), [2]);
        await debounce.ElapseAsync(sidecar);

        var written = Read(SidecarOf(project));
        written["version"]!.GetValue<int>().Should().Be(4);
        Same(written["marks"], """{"Form1":{"bookmarks":[9]}}""").Should().BeTrue();
    }

    [WindowsOnlyFact]
    public async Task TheProjectsOwnSidecarSpelledInAnotherCaseIsStillItsOwn()
    {
        // On Windows a path differing only in case names the same file. Saved under that spelling, the project is
        // still at its own place, so an unreadable sidecar there is still not rewritten.
        var project = Project("Payroll");
        const string damaged = "not json";
        File.WriteAllText(SidecarOf(project), damaged);
        var bookmarks = new BookmarkService();
        var sidecar = Service(bookmarks);
        await sidecar.LoadAsync(project);

        project.AbsolutePath = Path.Combine(Path.GetDirectoryName(project.AbsolutePath)!, "PAYROLL.vbp");
        bookmarks.SetBookmarks(Form1(project), [2]);
        await sidecar.SaveAsync(project);

        File.ReadAllText(SidecarOf(project)).Should().Be(damaged);
    }

    [Vb6Format]
    [Fact]
    public async Task AnUnreadableSidecarDoesNotStopAProjectSavedElsewhereFromWritingOne()
    {
        // The refusal protects that file. The new place has nothing to protect.
        var project = Project();
        File.WriteAllText(SidecarOf(project), "not json");
        var bookmarks = new BookmarkService();
        var sidecar = Service(bookmarks);
        await sidecar.LoadAsync(project);

        project.AbsolutePath = Elsewhere(project);
        bookmarks.SetBookmarks(Form1(project), [3]);
        await sidecar.SaveAsync(project);

        Lines(Read(SidecarOf(project)), "codeBookmarks", "Form1").Should().Equal(3);
    }

    // ── B. Every project's last change reaches its own file ──────────────────────────────────────────────

    [Vb6Format]
    [Fact]
    public async Task AChangeIsWrittenOnceTheDebounceElapses()
    {
        // The control for the cases below: the debounce itself works.
        var project = Project();
        var bookmarks = new BookmarkService();
        var sidecar = Service(bookmarks);

        bookmarks.SetBookmarks(Form1(project), [3]);
        File.Exists(SidecarOf(project)).Should().BeFalse("nothing is written while the change waits");
        await debounce.ElapseAsync(sidecar);

        Lines(Read(SidecarOf(project)), "codeBookmarks", "Form1").Should().Equal(3);
    }

    [Vb6Format]
    [Fact]
    public async Task ALaterChangeSupersedesTheWaitingOne_AndBothAreWritten()
    {
        var project = Project();
        var bookmarks = new BookmarkService();
        var sidecar = Service(bookmarks);

        bookmarks.SetBookmarks(Form1(project), [3]);
        bookmarks.SetBookmarks(Module1(project), [4]);
        debounce.Cancelled.Should().Be(1, "the first change's wait gave way to the second's");
        await debounce.ElapseAsync(sidecar);

        var written = Read(SidecarOf(project));
        Lines(written, "codeBookmarks", "Form1").Should().Equal(3);
        Lines(written, "codeBookmarks", "Module1").Should().Equal(3);
    }

    [Vb6Format]
    [Fact]
    public async Task AChangeInOneProjectDoesNotCancelAnothersWaitingSave()
    {
        // #466 case 4: one shared debounce wrote B's sidecar and never A's. The two projects have one name, as two
        // in a group can, so it is the instance that tells them apart.
        var a = Project("P", folder: "A");
        var b = Project("P", folder: "B");
        var bookmarks = new BookmarkService();
        var sidecar = Service(bookmarks);

        bookmarks.SetBookmarks(Form1(a), [1]);
        bookmarks.SetBookmarks(Form1(b), [2]);
        debounce.Cancelled.Should().Be(0);
        await debounce.ElapseAsync(sidecar);

        Lines(Read(SidecarOf(a)), "codeBookmarks", "Form1").Should().Equal(1);
        Lines(Read(SidecarOf(b)), "codeBookmarks", "Form1").Should().Equal(2);
    }

    [Vb6Format]
    [Fact]
    public async Task ClosingOneProjectDoesNotCancelAnothersWaitingSave()
    {
        var a = Project("P", folder: "A");
        var b = Project("P", folder: "B");
        var bookmarks = new BookmarkService();
        var sidecar = Service(bookmarks);

        bookmarks.SetBookmarks(Form1(a), [1]);
        Close(b);
        await debounce.ElapseAsync(sidecar);

        Lines(Read(SidecarOf(a)), "codeBookmarks", "Form1").Should().Equal(1);
        File.Exists(SidecarOf(b)).Should().BeFalse("B had nothing to record");
    }

    [Vb6Format]
    [Fact]
    public async Task ClosingAProjectStraightAfterAChangeWritesThatChange_ThenClearsIt()
    {
        // #466 case 5: closing used to cancel the waiting save, and the change was gone at the next launch. It is
        // written first, with the state as it stood, and only then cleared from memory, so the clearing is
        // never what gets written.
        var project = Project();
        var bookmarks = new BookmarkService();
        var breakpoints = new BreakpointService();
        var sidecar = Service(bookmarks, breakpoints);

        bookmarks.SetBookmarks(Form1(project), [3]);
        breakpoints.SetDocument(Module1(project), [5]);
        Close(project);

        bookmarks.GetBookmarks(Form1(project)).Should().BeEmpty("the project is cleared from memory");
        var written = Read(SidecarOf(project));
        Lines(written, "codeBookmarks", "Form1").Should().Equal(3);
        Lines(written, "codeBreakpoints", "Module1").Should().Equal(4);

        await debounce.ElapseAsync(sidecar);
        Lines(Read(SidecarOf(project)), "codeBookmarks", "Form1").Should().Equal(3);
    }

    [Vb6Format]
    [Fact]
    public async Task AWaitingSaveThatWakesAfterItsProjectClosedWritesNothing()
    {
        // In the IDE a debounced save resumes on the UI thread, so its delay can finish while the project is being
        // closed, and run afterwards. By then the stores are empty: writing them would erase every mark the close
        // had just written. Here the resumption is held in a queue until after the close, as the UI thread holds it.
        var project = Project();
        var bookmarks = new BookmarkService();
        var sidecar = Service(bookmarks);
        var uiThread = new QueuedContext();
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(uiThread);
        try
        {
            bookmarks.SetBookmarks(Form1(project), [3]);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        // Completed from outside the UI thread, as a timer does, so the resumption is posted to it rather than run
        // inline.
        debounce.Elapse();
        uiThread.Count.Should().Be(1, "the save has woken and waits to resume");

        Close(project);
        uiThread.Pump();
        await sidecar.SettledAsync();

        Lines(Read(SidecarOf(project)), "codeBookmarks", "Form1").Should().Equal(3);
    }

    /// <summary>Runs what is posted to it only when pumped, as a busy UI thread would.</summary>
    private sealed class QueuedContext : SynchronizationContext
    {
        private readonly Queue<(SendOrPostCallback Callback, object? State)> posted = new();

        public int Count => posted.Count;

        public override void Post(SendOrPostCallback d, object? state) => posted.Enqueue((d, state));

        public void Pump()
        {
            while (posted.TryDequeue(out var work)) work.Callback(work.State);
        }
    }

    [Vb6Format]
    [Fact]
    public async Task AWriteThatFailsIsMadeAgainWhenTheProjectCloses()
    {
        // Another program holding the file, say. The change stays owed rather than being dropped with the attempt.
        // Here the destination is a directory, which no write can replace, on any system.
        var project = Project();
        var bookmarks = new BookmarkService();
        var sidecar = Service(bookmarks);
        var blocker = SidecarOf(project);
        Directory.CreateDirectory(blocker);

        bookmarks.SetBookmarks(Form1(project), [3]);
        await debounce.ElapseAsync(sidecar);
        File.Exists(SidecarOf(project)).Should().BeFalse("the write could not be made");

        Directory.Delete(blocker);
        Close(project);

        Lines(Read(SidecarOf(project)), "codeBookmarks", "Form1").Should().Equal(3);
    }

    [Vb6Format]
    [Fact]
    public async Task ClosingTheIdeWithoutClosingItsProjectsWritesWhatIsOwed()
    {
        // A forced close does not close the projects, so the save on a project's close never runs. The IDE writes
        // what is owed as its window closes.
        var a = Project("A");
        var b = Project("B");
        var bookmarks = new BookmarkService();
        var sidecar = Service(bookmarks);

        bookmarks.SetBookmarks(Form1(a), [1]);
        bookmarks.SetBookmarks(Form1(b), [2]);
        sidecar.FlushAll();

        Lines(Read(SidecarOf(a)), "codeBookmarks", "Form1").Should().Equal(1);
        Lines(Read(SidecarOf(b)), "codeBookmarks", "Form1").Should().Equal(2);
        debounce.Cancelled.Should().Be(2, "the waiting saves were superseded by the flush");
        await sidecar.SettledAsync();
    }

    [Vb6Format]
    [Fact]
    public async Task AnExplicitSaveSupersedesTheWaitingOne()
    {
        var project = Project();
        var bookmarks = new BookmarkService();
        var sidecar = Service(bookmarks);

        bookmarks.SetBookmarks(Form1(project), [3]);
        await sidecar.SaveAsync(project);

        debounce.Cancelled.Should().Be(1);
        Lines(Read(SidecarOf(project)), "codeBookmarks", "Form1").Should().Equal(3);
    }

    [Fact]
    public async Task LoadingASidecarSchedulesNoSave()
    {
        // Its marks reach the stores by this service's own hand, and writing them straight back would only churn
        // the file. In this build's own format, because one in the earlier format is written once as it loads, to
        // migrate it (SidecarMigrationTests).
        var project = Project();
        const string sidecarText = """{ "version": 3, "codeBookmarks": { "Form1": [1] } }""";
        File.WriteAllText(SidecarOf(project), sidecarText);
        var sidecar = Service(new BookmarkService());

        await sidecar.LoadAsync(project);

        debounce.Started.Should().Be(0);
        File.ReadAllText(SidecarOf(project)).Should().Be(sidecarText);
    }

    [Vb6Format]
    [Fact]
    public async Task LoadingOneProjectDoesNotSilenceAnothersChanges()
    {
        // It used to be one flag for every project, raised across the file read.
        var a = Project("A");
        var b = Project("B");
        File.WriteAllText(SidecarOf(b), """{ "version": 1, "bookmarks": { "Form1": [1] } }""");
        var read = new TaskCompletionSource<string>();
        var bookmarks = new BookmarkService();
        var sidecar = Service(bookmarks, read: _ => read.Task);

        var loading = sidecar.LoadAsync(b);
        bookmarks.SetBookmarks(Form1(a), [4]);
        debounce.Started.Should().Be(1, "A's change is waiting to be written while B's sidecar is read");

        read.SetResult(File.ReadAllText(SidecarOf(b)));
        await loading;
        await debounce.ElapseAsync(sidecar);
        Lines(Read(SidecarOf(a)), "codeBookmarks", "Form1").Should().Equal(4);
    }

    [Vb6Format]
    [Fact]
    public async Task AChangeMadeWhileTheSidecarIsReadWaitsForIt()
    {
        // Written then, it would carry none of the file's marks, since the stores do not hold them yet, and they
        // would be gone from the file for good. The file is in the earlier format, so the write the load makes
        // also migrates it: one save, holding the change and the file's breakpoint, moved down by the Attribute
        // VB_Name line the code window now shows above Module1's code.
        var project = Project();
        const string sidecarText = """{ "version": 1, "breakpoints": { "Module1": [3] } }""";
        File.WriteAllText(SidecarOf(project), sidecarText);
        var read = new TaskCompletionSource<string>();
        var bookmarks = new BookmarkService();
        var sidecar = Service(bookmarks, read: _ => read.Task);

        var loading = sidecar.LoadAsync(project);
        bookmarks.SetBookmarks(Form1(project), [4]);
        await debounce.ElapseAsync(sidecar);
        File.ReadAllText(SidecarOf(project)).Should().Be(sidecarText, "nothing is written while the file is read");

        read.SetResult(sidecarText);
        await loading;

        var written = Read(SidecarOf(project));
        Lines(written, "codeBreakpoints", "Module1").Should().Equal(3);
        Lines(written, "codeBookmarks", "Form1").Should().Equal(4);
        written.ContainsKey("breakpoints").Should().BeFalse("the entry it migrated is not written back as it was");
    }

    [Vb6Format]
    [Fact]
    public async Task ClearAllBreakpointsWritesBothProjectsSidecarsAfterTheDebounce()
    {
        var p = Project("P");
        var q = Project("Q");
        const string sidecarText = """{ "version": 3, "codeBreakpoints": { "Module1": [3] } }""";
        File.WriteAllText(SidecarOf(p), sidecarText);
        File.WriteAllText(SidecarOf(q), sidecarText);
        var breakpoints = new BreakpointService();
        var sidecar = Service(new BookmarkService(), breakpoints);
        await sidecar.LoadAsync(p);
        await sidecar.LoadAsync(q);
        breakpoints.GetBreakpoints(Module1(p)).Should().Equal(4);
        breakpoints.GetBreakpoints(Module1(q)).Should().Equal(4);

        breakpoints.ClearAll();
        await debounce.ElapseAsync(sidecar);

        Read(SidecarOf(p))["codeBreakpoints"].Should().BeNull();
        Read(SidecarOf(q))["codeBreakpoints"].Should().BeNull();
    }

    [Fact]
    public async Task AProjectClosedWhileItsSidecarIsReadGetsNoneOfIt()
    {
        // The stores outlive the project. Marks put there for a closed project would stay, and the next change to
        // any of them, such as Clear All Breakpoints, would write that project's sidecar without them.
        var project = Project();
        const string sidecarText = """{ "version": 1, "breakpoints": { "Module1": [3] } }""";
        File.WriteAllText(SidecarOf(project), sidecarText);
        var read = new TaskCompletionSource<string>();
        var breakpoints = new BreakpointService();
        var sidecar = Service(new BookmarkService(), breakpoints, read: _ => read.Task);

        var loading = sidecar.LoadAsync(project);
        Close(project);
        read.SetResult(sidecarText);
        await loading;

        breakpoints.GetBreakpoints(Module1(project)).Should().BeEmpty();
        breakpoints.ClearAll();
        await debounce.ElapseAsync(sidecar);
        File.ReadAllText(SidecarOf(project)).Should().Be(sidecarText);
    }

    [Vb6Format]
    [Fact]
    public async Task AFormAndAModuleOfOneNameShareTheirEntry_AndTheSidecarIsStillWritten()
    {
        // A .vbp written elsewhere can hold both. A save unions their marks under the one name, so a load gives the
        // entry to each; refusing the sidecar instead would stop the project saving any mark at all. In this build's
        // own format: in the earlier one the form and the module would move by different amounts, their headers
        // being of different lengths, which is the migration's business rather than this test's.
        var project = Project();
        project.AddModule(new ModuleDefinition(project, "Form1", ModuleKind.StandardModule));
        project.Modules[1].UpdateCode(TwelveLines);
        File.WriteAllText(SidecarOf(project), """{ "version": 3, "codeBookmarks": { "Form1": [1] } }""");
        var bookmarks = new BookmarkService();
        var sidecar = Service(bookmarks);
        await sidecar.LoadAsync(project);

        bookmarks.GetBookmarks(Form1(project)).Should().Equal(1);
        bookmarks.GetBookmarks(DocumentIdentity.For(project.Modules[1])).Should().Equal(2);

        bookmarks.SetBookmarks(DocumentIdentity.For(project.Modules[1]), [1, 6]);
        await sidecar.SaveAsync(project);

        Lines(Read(SidecarOf(project)), "codeBookmarks", "Form1").Should().Equal(0, 1, 5);
    }

    [Vb6Format]
    [Fact]
    public async Task ASaveThatWouldChangeNothingLeavesTheFileAlone()
    {
        var project = Project();
        var bookmarks = new BookmarkService();
        var sidecar = Service(bookmarks);
        bookmarks.SetBookmarks(Form1(project), [3]);
        await sidecar.SaveAsync(project);
        var path = SidecarOf(project);
        var stamp = new DateTime(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(path, stamp);

        await sidecar.SaveAsync(project);

        File.GetLastWriteTimeUtc(path).Should().Be(stamp);
    }

    /// <summary>
    /// document-identity's scenario of that name (#273). Both stores key a mark by the document's identity, not by
    /// its name, so a rename moves nothing; the sidecar is written under the name the document has when it is
    /// saved. The next run is honoured by the same lookup: the runner reads each document's marks by identity and
    /// names them to the interpreter by the document's current name (<c>ProjectRunnerService</c>).
    /// </summary>
    [Vb6Format]
    [Fact]
    public async Task RenamingADocumentWithBreakpointsOnIt()
    {
        var project = Project();
        var bookmarks = new BookmarkService();
        var breakpoints = new BreakpointService();
        var sidecar = Service(bookmarks, breakpoints);
        await sidecar.LoadAsync(project);
        bookmarks.SetBookmarks(Module1(project), [4]);
        breakpoints.SetDocument(Module1(project), [7]);

        project.Modules[0].Name = "Utilities";

        bookmarks.GetBookmarks(Module1(project)).Should().Equal([4], "the same line, under the renamed document");
        breakpoints.GetBreakpoints(Module1(project)).Should().Equal([7], "the same line, under the renamed document");
        await sidecar.SaveAsync(project);
        var written = Read(SidecarOf(project));
        Lines(written, "codeBookmarks", "Utilities").Should().Equal(3);
        Lines(written, "codeBreakpoints", "Utilities").Should().Equal(6);
        written["codeBookmarks"]!.AsObject().ContainsKey("Module1").Should().BeFalse("the old name is not kept beside the new");
    }
}
