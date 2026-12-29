using System.IO;
using System.Text;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using HexIDE.Debugging;
using HexIDE.IDE;
using HexIDE.IO;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Sidecar;

namespace HexIDE.Tests.IDE;

/// <summary>
/// A downloaded file keeps its mark through a save until its code is allowed to run, and a Yes to running it removes the
/// mark from the files the question named (#7511, the decision recorded on the Team Desk). Every case reads and writes the
/// real mark: a stand-in for it would pass whatever the save did to the file.
/// </summary>
public sealed class MarkThroughSaveTests : IDisposable
{
    private const string Zone = "[ZoneTransfer]\r\nZoneId=3\r\nHostUrl=https://example.invalid/probe.zip\r\n";

    private readonly string directory = Path.Combine(Path.GetTempPath(), "hexide-7511-" + Guid.NewGuid().ToString("N"));
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();
    private readonly ILocalizationService localization = Substitute.For<ILocalizationService>();
    private readonly FileBaselineStore baselines = new();
    private readonly List<string> asked = [];
    private Task<MessageBoxResult> answer = Task.FromResult(MessageBoxResult.Ok);

    public MarkThroughSaveTests()
    {
        Directory.CreateDirectory(directory);
        localization.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>() switch
        {
            "Str.CodeTrust.Prompt" => "Run {0}? {1} {2}",
            "Str.CodeTrust.Downloaded" => "{0} (downloaded)",
            "Str.CodeTrust.Office" => "{0} (Office)",
            "Str.CodeTrust.RemovesMark" => "UNBLOCKS",
            var key => key,
        });
        windows.MessageBox(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>(),
                Arg.Any<Window?>(), Arg.Any<MessageBoxLayout>())
            .Returns(call =>
            {
                asked.Add(call.ArgAt<string>(0));
                return answer;
            });
    }

    public void Dispose()
    {
        try { Directory.Delete(directory, true); } catch (IOException) { }
    }

    public static bool OnWindows => OperatingSystem.IsWindows();
    public static bool OnMac => OperatingSystem.IsMacOS();
    public static bool OnLinux => OperatingSystem.IsLinux();

    private const string NeedsStreams = "The Mark of the Web is an NTFS stream.";

    private string Module1 => Path.Combine(directory, "Module1.bas");

    private string Vbp => Path.Combine(directory, "Probe.vbp");

    // Module1 is marked; the project file too when asked, and Module2, written when asked, never is.
    private string WriteProject(bool markProject = false, bool withModule2 = false)
    {
        File.WriteAllText(Vbp, "Type=Exe\r\nModule=Module1; Module1.bas\r\n" + (withModule2 ? "Module=Module2; Module2.bas\r\n" : "")
            + "Name=\"Probe\"\r\n");
        File.WriteAllText(Module1, "Attribute VB_Name = \"Module1\"\r\nSub Main()\r\nEnd Sub\r\n");
        File.WriteAllText(Module1 + ":Zone.Identifier", Zone);
        if (withModule2)
            File.WriteAllText(Path.Combine(directory, "Module2.bas"), "Attribute VB_Name = \"Module2\"\r\n");
        if (markProject)
            File.WriteAllText(Vbp + ":Zone.Identifier", Zone);
        return Vbp;
    }

    private CodeTrust Trust() => new(windows, localization, baselines: baselines);

    private static string? MarkOn(string path) =>
        DownloadMark.Read(path) is { } mark ? Encoding.UTF8.GetString(mark) : null;

    private static void Edit(ModuleDefinition module) =>
        module.UpdateCode(module.Code.Replace("End Sub", "    Debug.Print 1\r\nEnd Sub"));

    // --- A save keeps the mark ---

    [AvaloniaFact(Skip = NeedsStreams, SkipUnless = nameof(OnWindows))]
    public async Task A_save_keeps_the_mark_it_read_so_the_next_session_still_asks()
    {
        var trust = Trust();
        var (service, opened) = Service(trust);
        await service.OpenProject(WriteProject());
        var module = opened()!.Modules.Single();

        Edit(module);
        (await service.SaveModule(module, saveAs: false, interactive: false)).Should().BeTrue();

        File.ReadAllText(Module1).Should().Contain("Debug.Print 1");
        MarkOn(Module1).Should().Be(Zone, "the save writes the mark it read, as it read it");
        new CodeTrust(windows, localization).Unapproved(opened()!).Select(file => Path.GetFileName(file.Path))
            .Should().Equal(["Module1.bas"], "a later session reads the saved file and asks");
    }

    [AvaloniaFact(Skip = NeedsStreams, SkipUnless = nameof(OnWindows))]
    public async Task Saving_a_project_to_another_folder_carries_each_files_mark_and_marks_nothing_else()
    {
        var (service, opened) = Service(Trust());
        await service.OpenProject(WriteProject(markProject: true, withModule2: true));
        var copy = Directory.CreateDirectory(Path.Combine(directory, "Copy")).FullName;

        await service.SaveProjectToDirectory(opened()!, copy);

        MarkOn(Path.Combine(copy, "Module1.bas")).Should().Be(Zone);
        MarkOn(Path.Combine(copy, "Probe.vbp")).Should().Be(Zone, "the project file is code trust's too");
        MarkOn(Path.Combine(copy, "Module2.bas")).Should().BeNull("it came with no mark");

        // The module now lives in the copy, and its next save there writes the mark it came with, not a stand-in.
        var module = opened()!.Modules.Single(m => m.Name == "Module1");
        module.AbsolutePath.Should().StartWith(copy);
        Edit(module);
        (await service.SaveModule(module, saveAs: false, interactive: false)).Should().BeTrue();
        MarkOn(Path.Combine(copy, "Module1.bas")).Should().Be(Zone);
    }

    [AvaloniaFact(Skip = NeedsStreams, SkipUnless = nameof(OnWindows))]
    public async Task A_forms_save_keeps_its_mark()
    {
        File.WriteAllText(Vbp, "Type=Exe\r\nForm=Form1.frm\r\nName=\"Probe\"\r\n");
        var frm = Path.Combine(directory, "Form1.frm");
        File.WriteAllText(frm, string.Join("\r\n", "VERSION 5.00", "Begin VB.Form Form1 ", "   Caption         =   \"Form1\"",
            "   ClientHeight    =   3000", "   ClientWidth     =   4000", "End", "Attribute VB_Name = \"Form1\"",
            "Attribute VB_GlobalNameSpace = False", "Attribute VB_Creatable = False", "Attribute VB_PredeclaredId = True",
            "Attribute VB_Exposed = False", "Private Sub Form_Load()", "End Sub") + "\r\n");
        File.WriteAllText(frm + ":Zone.Identifier", Zone);
        var (service, opened) = Service(Trust());
        await service.OpenProject(Vbp);
        var form = opened()!.Forms.Single();

        form.UpdateCode(form.Code.Replace("End Sub", "    Debug.Print 1\r\nEnd Sub"));
        (await service.SaveForm(form, saveAs: false, interactive: false)).Should().BeTrue();

        File.ReadAllText(frm).Should().Contain("Debug.Print 1");
        MarkOn(frm).Should().Be(Zone);
    }

    [AvaloniaFact(Skip = NeedsStreams, SkipUnless = nameof(OnWindows))]
    public async Task An_edit_to_the_project_files_text_keeps_its_mark()
    {
        var (service, opened) = Service(Trust());
        await service.OpenProject(WriteProject(markProject: true));
        var read = File.ReadAllBytes(Vbp);

        (await service.ApplyProjectFileText(opened()!, File.ReadAllText(Vbp) + "Title=\"Edited\"\r\n", read,
            () => Task.FromResult(true))).Should().BeTrue();

        File.ReadAllText(Vbp).Should().Contain("Edited");
        MarkOn(Vbp).Should().Be(Zone);
    }

    // --- A run Yes removes the marks it named ---

    [AvaloniaFact(Skip = NeedsStreams, SkipUnless = nameof(OnWindows))]
    public async Task A_run_Yes_removes_the_mark_from_each_file_it_named_and_says_it_will()
    {
        var trust = Trust();
        var (service, opened) = Service(trust);
        await service.OpenProject(WriteProject());
        answer = Task.FromResult(MessageBoxResult.Yes);

        (await trust.AskAsync("Probe", trust.Unapproved(opened()!))).Should().BeTrue();

        asked.Should().ContainSingle().Which.Should().Contain("UNBLOCKS");
        MarkOn(Module1).Should().BeNull();
        new CodeTrust(windows, localization).Unapproved(opened()!).Should().BeEmpty("the Yes is kept in the file");

        // A save after the Yes writes no mark back.
        var module = opened()!.Modules.Single();
        Edit(module);
        (await service.SaveModule(module, saveAs: false, interactive: false)).Should().BeTrue();
        MarkOn(Module1).Should().BeNull();
    }

    [AvaloniaFact(Skip = NeedsStreams, SkipUnless = nameof(OnWindows))]
    public async Task A_mark_a_Yes_couldnt_remove_is_kept_by_a_later_save_so_the_next_session_asks()
    {
        var trust = new CodeTrust(windows, localization, baselines: baselines) { RemoveMark = _ => false };
        var (service, opened) = Service(trust);
        await service.OpenProject(WriteProject());
        answer = Task.FromResult(MessageBoxResult.Yes);
        (await trust.AskAsync("Probe", trust.Unapproved(opened()!))).Should().BeTrue();
        MarkOn(Module1).Should().Be(Zone, "the removal failed");

        var module = opened()!.Modules.Single();
        Edit(module);
        (await service.SaveModule(module, saveAs: false, interactive: false)).Should().BeTrue();

        File.ReadAllText(Module1).Should().Contain("Debug.Print 1");
        MarkOn(Module1).Should().Be(Zone, "a mark the Yes didn't remove isn't dropped by a save either");
        new CodeTrust(windows, localization).Unapproved(opened()!).Should().ContainSingle("the next session asks");
    }

    [AvaloniaFact(Skip = NeedsStreams, SkipUnless = nameof(OnWindows))]
    public async Task A_No_and_a_language_server_Yes_each_leave_the_mark()
    {
        var trust = Trust();
        var (service, opened) = Service(trust);
        await service.OpenProject(WriteProject());

        answer = Task.FromResult(MessageBoxResult.No);
        (await trust.AskAsync("Probe", trust.Unapproved(opened()!))).Should().BeFalse();
        MarkOn(Module1).Should().Be(Zone, "a No leaves the mark");

        answer = Task.FromResult(MessageBoxResult.Yes);
        (await trust.AskBeforeTellingAsync("Some Server", "Probe", trust.ReachEvidence(opened()!))).Should().BeTrue();
        MarkOn(Module1).Should().Be(Zone, "a Yes to a reader is no Yes to running the code (#7484)");
    }

    [AvaloniaFact(Skip = NeedsStreams, SkipUnless = nameof(OnWindows))]
    public async Task A_file_that_changed_on_disk_since_HexIDE_read_it_keeps_its_mark_and_the_question_says_nothing_of_removing_it()
    {
        var trust = Trust();
        var (service, opened) = Service(trust);
        await service.OpenProject(WriteProject());
        File.WriteAllText(Module1, "Attribute VB_Name = \"Module1\"\r\nSub Main()\r\n    Shell \"x\"\r\nEnd Sub\r\n");
        File.WriteAllText(Module1 + ":Zone.Identifier", Zone);
        answer = Task.FromResult(MessageBoxResult.Yes);

        (await trust.AskAsync("Probe", trust.Unapproved(opened()!))).Should().BeTrue();

        asked.Single().Should().NotContain("UNBLOCKS");
        MarkOn(Module1).Should().Be(Zone, "the Yes was about the code HexIDE read, not what is on disk now");
    }

    [Fact(Skip = NeedsStreams, SkipUnless = nameof(OnWindows))]
    public async Task An_Office_documents_mark_stays_after_a_Yes()
    {
        var book = Path.Combine(directory, "Book1.xlsm");
        File.WriteAllBytes(book, [1, 2, 3]);
        File.WriteAllText(book + ":Zone.Identifier", Zone);
        baselines.Record(book, File.ReadAllBytes(book));
        var trust = Trust();
        trust.Observe(book);
        answer = Task.FromResult(MessageBoxResult.Yes);

        (await trust.AskAsync("Book1", [new UntrustedFile(LocalPath.Comparable(book), CodeOrigin.OfficeDocument)])).Should().BeTrue();

        asked.Single().Should().NotContain("UNBLOCKS");
        MarkOn(book).Should().Be(Zone, "an Office document's mark is Office's own macro gate");
        // HexIDE writes no Office document itself, but a writer that did would be handed the mark to keep.
        trust.MarkToKeep(book).Should().Equal(Encoding.UTF8.GetBytes(Zone));
    }

    [Fact(Skip = NeedsStreams, SkipUnless = nameof(OnWindows))]
    public async Task A_debug_launch_files_mark_stays_after_a_Yes()
    {
        var launch = Path.Combine(directory, "launch.json");
        File.WriteAllText(launch, "{}");
        File.WriteAllText(launch + ":Zone.Identifier", Zone);
        var trust = Trust();
        answer = Task.FromResult(MessageBoxResult.Yes);

        (await trust.AskAsync("launch", [trust.Unapproved(launch)!])).Should().BeTrue();

        MarkOn(launch).Should().Be(Zone, "HexIDE holds none of its bytes to say the Yes was about it");
    }

    // --- A mark that can't be kept ---

    [AvaloniaFact(Skip = NeedsStreams, SkipUnless = nameof(OnWindows))]
    public async Task A_mark_that_cant_be_kept_refuses_the_save_and_leaves_the_file_and_the_edit_as_they_were()
    {
        var trust = new CodeTrust(windows, localization, baselines: baselines)
        {
            WriteMark = (_, _) => throw new IOException("refused for the test"),
        };
        var (service, opened) = Service(trust);
        await service.OpenProject(WriteProject());
        var before = File.ReadAllBytes(Module1);
        var module = opened()!.Modules.Single();
        Edit(module);

        var save = () => service.SaveModule(module, saveAs: false, interactive: true);

        await save.Should().ThrowAsync<InvalidOperationException>();
        File.ReadAllBytes(Module1).Should().Equal(before);
        MarkOn(Module1).Should().Be(Zone);
        Directory.GetFiles(directory, "*.tmp").Should().BeEmpty();
        module.Code.Should().Contain("Debug.Print 1", "the edit is still there to save elsewhere");
        baselines.Matches(Module1, before).Should().BeTrue("so the module still shows as unsaved");
        asked.Should().ContainSingle().Which.Should().Be("Str.Dialog.Save.MarkRefused");
    }

    [AvaloniaFact(Skip = NeedsStreams, SkipUnless = nameof(OnWindows))]
    public async Task A_volume_that_cant_hold_a_mark_takes_the_save_without_one()
    {
        var trust = new CodeTrust(windows, localization, baselines: baselines) { WriteMark = (_, _) => false };
        var (service, opened) = Service(trust);
        await service.OpenProject(WriteProject());
        var module = opened()!.Modules.Single();
        Edit(module);

        (await service.SaveModule(module, saveAs: false, interactive: false)).Should().BeTrue();

        File.ReadAllText(Module1).Should().Contain("Debug.Print 1");
        MarkOn(Module1).Should().BeNull();
    }

    // --- The platform's mark ---

    [Fact(Skip = NeedsStreams, SkipUnless = nameof(OnWindows))]
    public void Windows_reads_writes_and_removes_the_stream_as_it_is()
    {
        var file = Path.Combine(directory, "a.bas");
        File.WriteAllText(file, "x");
        DownloadMark.Read(file).Should().BeNull();
        DownloadMark.Remove(file).Should().BeTrue("there was none to remove");

        DownloadMark.Write(file, Encoding.UTF8.GetBytes(Zone)).Should().BeTrue();
        MarkOn(file).Should().Be(Zone);
        DownloadMark.IsDownloaded(file).Should().BeTrue();

        DownloadMark.Remove(file).Should().BeTrue();
        DownloadMark.IsDownloaded(file).Should().BeFalse();

        File.WriteAllText(file + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=0\r\n");
        DownloadMark.Read(file).Should().BeNull("zone 0 is this computer");
    }

    [Fact(Skip = "The quarantine attribute is macOS's.", SkipUnless = nameof(OnMac))]
    public void macOS_reads_writes_and_removes_the_quarantine_attribute()
    {
        var file = Path.Combine(directory, "a.bas");
        File.WriteAllText(file, "x");
        const string value = "0081;676a1b2c;Safari;";
        DownloadMark.Read(file).Should().BeNull();

        DownloadMark.Write(file, Encoding.UTF8.GetBytes(value)).Should().BeTrue();
        MarkOn(file).Should().Be(value);
        DownloadMark.IsDownloaded(file).Should().BeTrue();

        DownloadMark.Remove(file).Should().BeTrue();
        DownloadMark.IsDownloaded(file).Should().BeFalse();
        DownloadMark.Remove(file).Should().BeTrue("there was none to remove");
    }

    [Fact(Skip = "Linux has no mark.", SkipUnless = nameof(OnLinux))]
    public void Linux_has_no_mark_to_read_write_or_remove()
    {
        var file = Path.Combine(directory, "a.bas");
        File.WriteAllText(file, "x");

        DownloadMark.Read(file).Should().BeNull();
        DownloadMark.Write(file, Encoding.UTF8.GetBytes(Zone)).Should().BeFalse();
        DownloadMark.Remove(file).Should().BeTrue();
    }

    [Fact]
    public void A_write_whose_temporary_file_cant_be_prepared_leaves_the_file_as_it_was()
    {
        var file = Path.Combine(directory, "a.bas");
        File.WriteAllText(file, "old");
        string? prepared = null;

        var write = () => AtomicFileWriter.WriteAllBytes(file, Encoding.UTF8.GetBytes("new"), temporary =>
        {
            prepared = File.ReadAllText(temporary);
            throw new IOException("refused for the test");
        });

        write.Should().Throw<IOException>();
        prepared.Should().Be("new", "the hook is given the temporary file, written and closed");
        File.ReadAllText(file).Should().Be("old");
        Directory.GetFiles(directory, "*.tmp").Should().BeEmpty();
    }

    private (ProjectService Service, Func<ProjectDefinition?> Opened) Service(CodeTrust trust)
    {
        var projects = Substitute.For<IProjectManager>();
        ProjectDefinition? opened = null, loaded = null;
        projects.LoadedProjects.Returns(_ => loaded is null ? [] : [loaded]);
        projects.When(manager => manager.AddProject(Arg.Any<ProjectDefinition>())).Do(call => opened = loaded = call.Arg<ProjectDefinition>());
        projects.When(manager => manager.UnloadProject(Arg.Any<ProjectDefinition>())).Do(_ => loaded = null);
        var sidecar = Substitute.For<IUserSidecarService>();
        sidecar.LoadAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        var dock = Substitute.For<IDocumentDockService>();
        dock.OpenDocuments.Returns(new List<HexIDE.Forms.ViewModels.BaseEditorWindowViewModel>());
        var service = new ProjectService(() => throw new InvalidOperationException("no new-project dialog"),
            windows, Substitute.For<IEventBus>(), projects, Substitute.For<IRecentProjectsService>(),
            Substitute.For<IReferenceLibraryService>(), sidecar, baselines, localization,
            new HeaderRefresher(new EventBus(), dock, new BreakpointService(), new HexIDE.Bookmarks.BookmarkService()),
            InBoxRegistry.Create(), trust: trust);
        return (service, () => opened);
    }
}
