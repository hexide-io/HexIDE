using System;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using HexIDE.Desktop.Server;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Sidecar;
using HexIDE.Runtime.Making;

namespace HexIDE.Tests.Projects;

/// <summary>
/// A Make reports what it ended with, before any message box saying so, so invoke_menu_item can reply with the program
/// it wrote or why it wrote none (#2671). The menu command discards Make's task, and the reply used to say "Invoked".
/// </summary>
public class MakeOutcomesTests : IDisposable
{
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();
    private readonly IEventBus events = Substitute.For<IEventBus>();
    private readonly ILocalizationService localization = Substitute.For<ILocalizationService>();
    private readonly string ide = Directory.CreateTempSubdirectory("hexide-make-").FullName;
    // A box that is never answered: an outcome that waited on it would never arrive.
    private readonly TaskCompletionSource<MessageBoxResult> unanswered = new();

    public MakeOutcomesTests()
    {
        localization.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>());
        windows.MessageBox(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>())
            .ReturnsForAnyArgs(unanswered.Task);
        // Agree to replacing the program so a test reaches the behavior it checks (#4505). The files beside it are asked about apart.
        windows.MessageBox(Arg.Is<string>(text => text.StartsWith("Str.FilePicker.ReplaceExisting")), buttons: MessageBoxButtons.YesNo,
            icon: MessageBoxIcon.Warning, layout: MessageBoxLayout.SecondButtonDefault).Returns(MessageBoxResult.Yes);
    }

    public void Dispose() => Directory.Delete(ide, true);

    public static bool CanCreateSymbolicLinks => SymbolicLinks.RunTests;
    public static bool OnWindows => OperatingSystem.IsWindows();

    // A program or project reached through a link is measured as the file it leads to (#7550). FileInfo.Length gives the
    // link's own size, which is its target's name on Linux and zero on Windows.
    [Fact(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanCreateSymbolicLinks))]
    public async Task A_made_program_and_project_are_measured_through_links()
    {
        var folder = Directory.CreateTempSubdirectory("hexide-make-links-").FullName;
        try
        {
            var program = Path.Join(folder, "A.exe");
            var projectFile = Path.Join(folder, "S.vbp");
            File.WriteAllText(program, new string('p', 22));
            File.WriteAllText(projectFile, new string('s', 54));
            var programLink = Path.Join(folder, "Output.exe");
            var projectLink = Path.Join(folder, "Test.vbp");
            File.CreateSymbolicLink(programLink, program);
            File.CreateSymbolicLink(projectLink, projectFile);

            var make = MakeOutcomes.Begin();
            make.Made(programLink, projectLink, replaced: false, inPlace: true);

            var outcome = await make.Ended;
            (outcome.ProgramSize, outcome.ProjectSize).Should().Be((22L, 54L));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    private ProjectService Service(IProjectToolchain? toolchain = null) => new ProjectService(
        () => throw new InvalidOperationException(), windows, events, Substitute.For<IProjectManager>(),
        Substitute.For<IRecentProjectsService>(), Substitute.For<IReferenceLibraryService>(),
        Substitute.For<IUserSidecarService>(), new FileBaselineStore(), localization,
        Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create()).WithMaker(ide, toolchain);

    private void Runner(string content = "the runner")
    {
        Directory.CreateDirectory(Path.Join(ide, "standalone"));
        File.WriteAllText(Path.Join(ide, "standalone", Vb6ProjectMaker.StandaloneRunnerName()!), content);
    }

    private static Task Make(ProjectService service) =>
        service.MakeProject(new ProjectDefinition(VBProjectType.EXE, "Project1"));

    private static async Task<MakeOutcomes.Outcome> Ended(MakeOutcomes.Make make) =>
        await make.Ended.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

    [Vb6Format]
    [Theory]
    [InlineData(false, "Library builds a library or component. Nothing was made.")]
    [InlineData(true, "Library builds a library or component. Use File > Make With > Compiler (32-bit) to build it.")]
    public async Task A_library_is_refused_before_the_picker_and_writes_nothing(bool installed, string expected)
    {
        Runner();
        var destination = Path.Join(ide, "Made.exe");
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>()).Returns(destination);
        windows.MessageBox(Arg.Any<string>(), icon: MessageBoxIcon.Information).Returns(MessageBoxResult.Ok);
        localization.GetString("Str.MakeProject.NoProgram").Returns("{0} builds a library or component. Use {1} to build it.");
        localization.GetString("Str.MakeProject.NoProgramWithoutToolchain").Returns("{0} builds a library or component. Nothing was made.");
        localization.GetString("Str.Menu.File").Returns("_File");
        localization.GetString("Str.Menu.File.MakeWith").Returns("Make Wit_h");
        localization.GetString("Str.Menu.File.MakeWith.Bitness").Returns("{0} ({1})");
        localization.GetString("Str.Menu.File.MakeWith.Bits32").Returns("32-bit");
        localization.GetString(HexIDE.Runtime.Making.Vb6Toolchain.Caption).Returns("Compiler");
        var project = new ProjectDefinition(VBProjectType.OleDll, "Library");
        var toolchain = installed ? TestMakers.InstalledCompiler() : null;
        var service = Service(toolchain);

        Func<Task> make = () => service.MakeProject(project);
        await make.Should().ThrowAsync<OperationCanceledException>();

        var outcome = await Ended(MakeOutcomes.Latest!);
        outcome.ProgramPath.Should().BeNull();
        outcome.WhyNot.Should().Be("Library builds a library or component and produces no runnable program, so nothing was written");
        await windows.Received(1).MessageBox(expected, icon: MessageBoxIcon.Information);
        await windows.DidNotReceiveWithAnyArgs().SaveFilePickerAsync(default!);
        File.Exists(destination).Should().BeFalse();
        File.Exists(Path.ChangeExtension(destination, "dll")).Should().BeFalse();
        events.DidNotReceive().Publish(Arg.Any<HexIDE.Events.ApplyAllUnsavedChangesEvent>());
    }

    [Vb6Format]
    [Fact]
    public async Task A_made_program_is_reported_with_its_path_and_size_and_whether_it_wrote_over_one()
    {
        Runner("twelve bytes");
        var exe = Path.Join(ide, "Made.exe");
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>()).Returns(exe);

        await Make(Service());
        var first = await Ended(MakeOutcomes.Latest!);
        // The second Make finds the first's archive and asks before replacing it (#2504); answer Yes, as a user would.
        windows.MessageBox(Arg.Is<string>(text => text.StartsWith("Str.Tool.ProtocolInspector.ReplaceFiles")), Arg.Any<string?>(),
            MessageBoxButtons.YesNo, Arg.Any<MessageBoxIcon>(), layout: MessageBoxLayout.SecondButtonDefault).Returns(MessageBoxResult.Yes);
        await Make(Service());
        var second = await Ended(MakeOutcomes.Latest!);

        first.Should().Match<MakeOutcomes.Outcome>(o =>
            o.ProgramPath == exe && o.ProgramSize == 12 && !o.Replaced && o.WhyNot == null
            && o.ProjectPath == Path.Join(ide, "Made.dll") && o.ProjectSize > 0);
        second.Replaced.Should().BeTrue("the second Make wrote over the first's program");
        MakeReply.Describe(first).Should().Be($"Made {exe} (12 bytes). It is the standalone runner, which carries .NET, "
                                              + "and it runs the project zipped beside it in "
                                              + $"{Path.Join(ide, "Made.dll")} ({first.ProjectSize.ToString("N0", CultureInfo.InvariantCulture)} bytes).");
        MakeReply.Describe(second).Should().Contain("(12 bytes), writing over the file that was there. It is the standalone");
    }

    // Windows holds a running program's file as this stream does, for reading alone, and then says only "Access to the path is
    // denied" to whoever would replace it (#8772).
    [Vb6Format]
    [Theory(Skip = "Elsewhere an open file can be replaced", SkipUnless = nameof(OnWindows))]
    [InlineData("Made.exe")]
    [InlineData("Made.dll")]
    public async Task A_program_that_is_still_open_is_said_to_be_and_neither_file_changes(string open)
    {
        open = Path.Join(ide, open);
        Runner("the runner");
        var exe = Path.Join(ide, "Made.exe");
        var archive = Path.Join(ide, "Made.dll");
        File.WriteAllText(exe, "the old program");
        File.WriteAllText(archive, "the old archive");
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>()).Returns(exe);
        localization.GetString("Str.MakeProject.ProgramIsOpen").Returns("{0} is still open.");
        windows.MessageBox(Arg.Any<string>(), icon: MessageBoxIcon.Information).Returns(MessageBoxResult.Ok);

        windows.ClearReceivedCalls();

        Func<Task> make = () => Make(Service());
        using (new FileStream(open, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
            await make.Should().ThrowAsync<OperationCanceledException>();

        windows.ReceivedCalls().Where(call => call.GetMethodInfo().Name == nameof(IWindowManager.MessageBox))
            .Select(call => call.GetArguments()[0]).Should().Equal(["Str.FilePicker.ReplaceExisting", $"{open} is still open."],
                "the save dialog asks about the file that was picked, and nothing asks about the one beside it");
        (await Ended(MakeOutcomes.Latest!)).WhyNot.Should().Be($"{open} is still open, so it can't be replaced and nothing was written");
        (File.ReadAllText(exe), File.ReadAllText(archive)).Should().Be(("the old program", "the old archive"));
    }

    // The archive is the project's own, and it's as the last Make left it. One that something else wrote is still asked about.
    [Vb6Format]
    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 1)]
    public async Task Making_a_saved_project_again_asks_only_about_an_archive_that_isnt_its_own(bool changed, int questions)
    {
        Runner();
        var archive = Path.Join(ide, "Made.dll");
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>()).Returns(Path.Join(ide, "Made.exe"));
        windows.MessageBox(Arg.Is<string>(text => text.StartsWith("Str.Tool.ProtocolInspector.ReplaceFiles")), Arg.Any<string?>(),
            MessageBoxButtons.YesNo, Arg.Any<MessageBoxIcon>(), layout: MessageBoxLayout.SecondButtonDefault).Returns(MessageBoxResult.Yes);
        var service = Service();
        var project = new ProjectDefinition(VBProjectType.EXE, "Project1") { AbsolutePath = Path.Join(ide, "Project1.vbp") };
        await service.MakeProject(project);
        if (changed)
            File.WriteAllText(archive, "somebody else's");
        windows.ClearReceivedCalls();

        await service.MakeProject(project);

        await windows.Received(questions).MessageBox(Arg.Is<string>(text => text.StartsWith("Str.Tool.ProtocolInspector.ReplaceFiles")),
            Arg.Any<string?>(), MessageBoxButtons.YesNo, Arg.Any<MessageBoxIcon>(), layout: MessageBoxLayout.SecondButtonDefault);
        (await Ended(MakeOutcomes.Latest!)).Replaced.Should().BeTrue();
    }

    // The second Make finds the first's archive and asks before replacing it. A No is its own reason, not a cancelled save
    // dialog, which it used to be reported as (#2718).
    [Vb6Format]
    [Fact]
    public async Task A_No_to_replacing_the_archive_is_reported_as_that_with_no_box()
    {
        Runner();
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>()).Returns(Path.Join(ide, "Made.exe"));
        await Make(Service());
        await Ended(MakeOutcomes.Latest!);
        windows.MessageBox(Arg.Is<string>(text => text.StartsWith("Str.Tool.ProtocolInspector.ReplaceFiles")), Arg.Any<string?>(),
            MessageBoxButtons.YesNo, Arg.Any<MessageBoxIcon>(), layout: MessageBoxLayout.SecondButtonDefault).Returns(MessageBoxResult.No);

        Func<Task> second = () => Make(Service());
        await second.Should().ThrowAsync<OperationCanceledException>();
        var outcome = await Ended(MakeOutcomes.Latest!);

        var archive = Path.Join(ide, "Made.dll");
        outcome.Should().Match<MakeOutcomes.Outcome>(o =>
            o.WhyNot == $"replacing {archive}, which was already there, was declined, so nothing was written" && !o.BoxOpen);
        MakeReply.Describe(outcome).Should().Be(
            $"No program was made: replacing {archive}, which was already there, was declined, so nothing was written.");
    }

    // While the question is open the reply says Make waits on it, at once, rather than waiting out its limit and saying
    // Make is still writing (#2718).
    [Vb6Format]
    [Fact]
    public async Task A_replace_question_nobody_answers_is_reported_as_where_Make_waits()
    {
        Runner();
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>()).Returns(Path.Join(ide, "Made.exe"));
        await Make(Service());
        await Ended(MakeOutcomes.Latest!);

        _ = Make(Service());
        var make = MakeOutcomes.Latest!;
        var reply = await MakeReply.AwaitAsync(make, TestContext.Current.CancellationToken, TimeSpan.FromSeconds(10));

        make.Current.Should().Be(MakeOutcomes.Stage.Asking);
        reply.Should().Be(MakeReply.Asking(Path.Join(ide, "Made.dll")));
        (await MakeReply.AfterAnswerAsync(make, TestContext.Current.CancellationToken))
            .Should().BeNull("an action that didn't answer the box leaves Make asking, and has nothing to add");

        // An interact that answers it is told what Make did then.
        unanswered.SetResult(MessageBoxResult.Yes);
        (await MakeReply.AfterAnswerAsync(make, TestContext.Current.CancellationToken, TimeSpan.FromSeconds(10)))
            .Should().StartWith($"Made {Path.Join(ide, "Made.exe")} (").And.Contain("writing over the file that was there");
    }

    [Vb6Format]
    [Fact]
    public async Task A_missing_runner_is_reported_while_its_box_is_still_open()
    {
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>()).Returns(Path.Join(ide, "Made.exe"));

        _ = Make(Service());
        var outcome = await Ended(MakeOutcomes.Latest!);

        outcome.WhyNot.Should().Be($"the standalone runner, {Vb6ProjectMaker.StandaloneRunnerName()}, isn't in "
                                   + $"{Path.Join(ide, "standalone")}, so nothing was written to "
                                   + $"{Path.Join(ide, "Made.exe")}, which the save dialog gave");
        outcome.BoxOpen.Should().BeTrue();
        MakeReply.Describe(outcome).Should().EndWith(
            "which the save dialog gave. A message box saying so is open, and Make waits on it: answer it with interact.");
    }

    [Vb6Format]
    [Fact]
    public async Task A_cancelled_save_dialog_is_reported_with_no_box()
    {
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>()).Returns((string?)null);

        Func<Task> make = () => Make(Service());
        await make.Should().ThrowAsync<OperationCanceledException>();
        var outcome = await Ended(MakeOutcomes.Latest!);

        outcome.Should().Match<MakeOutcomes.Outcome>(o =>
            o.WhyNot == "the save dialog was cancelled, so nothing was written" && !o.BoxOpen);
    }

    [Fact]
    public async Task A_failure_is_reported_with_its_message_before_the_box_that_shows_it()
    {
        events.When(x => x.Publish(Arg.Any<HexIDE.Events.ApplyAllUnsavedChangesEvent>()))
            .Do(_ => throw new IOException("failure detail"));

        _ = Make(Service());
        var outcome = await Ended(MakeOutcomes.Latest!);

        outcome.Should().Match<MakeOutcomes.Outcome>(o => o.WhyNot == "Make failed: failure detail" && o.BoxOpen);
    }

    // A save dialog nothing answered stays open, and nothing in the tree reaches it, so the reply says so rather than
    // waiting out its limit.
    [Vb6Format]
    [Fact]
    public async Task A_save_dialog_nobody_answers_is_reported_as_where_Make_waits()
    {
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>()).Returns(new TaskCompletionSource<string?>().Task);

        _ = Make(Service());
        var make = MakeOutcomes.Latest!;
        var reply = await MakeReply.AwaitAsync(make, TestContext.Current.CancellationToken);

        make.Current.Should().Be(MakeOutcomes.Stage.AtPicker);
        reply.Should().Be(MakeReply.AtPicker);
    }

    [Fact]
    public async Task A_Make_still_checking_the_project_reports_where_it_waits()
    {
        var make = new MakeOutcomes.Make(1);
        var reply = await MakeReply.AwaitAsync(make, TestContext.Current.CancellationToken, TimeSpan.Zero);

        reply.Should().Be("Make hasn't finished after 0 s, and is still checking the project. "
                          + "A message box it opens appears in dump_visual_tree.");
    }

    [Vb6Format]
    [Fact]
    public async Task Each_Make_is_numbered_so_a_caller_can_tell_its_own_from_an_earlier_one()
    {
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>()).Returns((string?)null);
        var before = MakeOutcomes.Started;

        try { await Make(Service()); } catch (OperationCanceledException) { }

        MakeOutcomes.Latest!.Number.Should().BeGreaterThan(before);
    }
}
