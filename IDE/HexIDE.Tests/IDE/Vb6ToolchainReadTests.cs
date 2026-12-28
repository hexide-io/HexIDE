using HexIDE.Desktop.Server;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Projects;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.IDE;

// The files a build would open on another computer are agreed to before it, and code there isn't built (#7806). Nothing here can be
// contacted: the computer named can't exist.
public sealed partial class Vb6ToolchainReplacementTests
{
    private const string AwayDoc = @"\\other.invalid\share\notes.txt";
    private const string AwayRes = @"\\other.invalid\share\p.res";
    private const string AwayCode = @"\\other.invalid\share\M.bas";
    private readonly List<ProgramPlacesViewModel> readQuestions = [];

    private static string Host(string path) => Vb6ProjectPaths.ToHostPath(path);

    private void Lines(params string[] lines) =>
        File.WriteAllText(project.AbsolutePath!, "Type=Exe\r\nExeName32=\"Output.exe\"\r\n" + string.Join("\r\n", lines) + "\r\n");

    private void AnswerReads(bool answer, Action? before = null) =>
        windows.ShowDialog(Arg.Any<ProgramPlacesViewModel>()).Returns(call =>
        {
            readQuestions.Add(call.Arg<ProgramPlacesViewModel>());
            before?.Invoke();
            return answer;
        });

    [Fact]
    public async Task Files_on_another_computer_are_listed_in_one_security_prompt_and_a_No_builds_nothing()
    {
        Lines("RelatedDoc=" + AwayDoc, "ResFile32=\"" + AwayRes + "\"");
        MakeOutcomes.Stage? stage = null;
        AnswerReads(false, () => stage = MakeOutcomes.Latest!.Current);

        (await build.MakeWithVb6Async(project)).Should().BeFalse();

        var question = readQuestions.Should().ContainSingle().Subject;
        ((ISecurityPrompt)question).IsSecurityPrompt.Should().BeTrue();
        question.Sections.Should().ContainSingle().Which.Paths.Should().Equal(Host(AwayDoc), Host(AwayRes));
        question.Question.Should().Be("Str.Dialog.BuildReads.Question");
        stage.Should().Be(MakeOutcomes.Stage.AskingReads);
        MakeOutcomes.Latest!.AskedReads.Should().Equal(Host(AwayDoc), Host(AwayRes));
        (await MakeOutcomes.Latest!.Ended).WhyNot.Should().Be("permission to open files on another computer for the build was declined");
        build.Builds.Should().Be(0);
        events.DidNotReceive().Publish(Arg.Any<ApplyAllUnsavedChangesEvent>());
        File.Exists(ExePath).Should().BeFalse();
    }

    [Fact]
    public async Task A_Yes_is_kept_for_each_file_and_only_a_new_one_is_asked_about()
    {
        Lines("RelatedDoc=" + AwayDoc);
        AnswerReads(true);

        (await build.MakeWithVb6Async(project)).Should().BeTrue();
        (await build.MakeWithVb6Async(project)).Should().BeTrue();
        readQuestions.Should().ContainSingle();

        Lines("RelatedDoc=" + AwayDoc, "ResFile32=\"" + AwayRes + "\"");
        (await build.MakeWithVb6Async(project)).Should().BeTrue();

        readQuestions.Should().HaveCount(2);
        readQuestions[1].Sections[0].Paths.Should().Equal(Host(AwayRes));
        build.Builds.Should().Be(3);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Start_with_VB6_asks_about_the_files_too(bool answer)
    {
        Lines("RelatedDoc=" + AwayDoc);
        AnswerReads(answer);

        await build.RunWithVb6Async(project);

        readQuestions.Should().ContainSingle();
        build.Builds.Should().Be(answer ? 1 : 0);
        build.Starts.Should().Be(answer ? 1 : 0);
    }

    [Fact]
    public async Task Code_on_another_computer_refuses_the_build_with_nothing_asked()
    {
        strings.GetString("Str.Dialog.BuildReads.Refused").Returns("{0} | {1}");
        Lines("Module=M; " + AwayCode, "RelatedDoc=" + AwayDoc, "[VBCompiler]", Out);
        AnswerReads(true);

        (await build.MakeWithVb6Async(project)).Should().BeFalse();
        await build.RunWithVb6Async(project);

        readQuestions.Should().BeEmpty();
        build.Builds.Should().Be(0);
        build.Starts.Should().Be(0);
        await windows.Received(2).MessageBox(Arg.Is<string>(text => text.EndsWith(" |   • " + Host(AwayCode))), Arg.Any<string?>(),
            MessageBoxButtons.Ok, MessageBoxIcon.Warning, Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>());
        (await MakeOutcomes.Latest!.Ended).WhyNot.Should().Contain(Host(AwayCode)).And.Contain("nothing was built");
    }

    [Theory]
    [InlineData("RelatedDoc=" + AwayRes)]
    [InlineData("Module=M; " + AwayCode)]
    public async Task A_file_that_comes_after_the_answer_builds_nothing(string later)
    {
        Lines("RelatedDoc=" + AwayDoc);
        AnswerReads(true);
        events.When(bus => bus.Publish(Arg.Any<ApplyAllUnsavedChangesEvent>())).Do(_ => Lines("RelatedDoc=" + AwayDoc, later));

        (await build.MakeWithVb6Async(project)).Should().BeFalse();

        build.Builds.Should().Be(0);
        (await MakeOutcomes.Latest!.Ended).BoxOpen.Should().BeTrue("a message says nothing was built");
    }

    public static bool CanLinkToAnotherComputer => OperatingSystem.IsWindows() && SymbolicLinks.RunTests;

    // The link is asked about by where it leads, so one pointed at another place is asked about again, and one that is pointed there
    // after the answer builds nothing. Making and deleting a link touches nothing it leads to.
    [Fact(Skip = "Needs symbolic links, and only Windows reads a share as one", SkipUnless = nameof(CanLinkToAnotherComputer))]
    public async Task A_link_is_asked_about_by_where_it_leads()
    {
        var link = Path.Combine(directory, "L");
        void Point(string share)
        {
            if (new DirectoryInfo(directory).EnumerateFileSystemInfos("L").Any())
                Directory.Delete(link);
            Directory.CreateSymbolicLink(link, @"\\other.invalid\" + share);
        }
        Point("one");
        Lines(@"RelatedDoc=L\notes.txt");
        AnswerReads(true);

        (await build.MakeWithVb6Async(project)).Should().BeTrue();
        (await build.MakeWithVb6Async(project)).Should().BeTrue();
        Point("two");
        (await build.MakeWithVb6Async(project)).Should().BeTrue();

        readQuestions.Select(question => question.Sections[0].Paths.Should().ContainSingle().Subject)
            .Should().Equal(@"\\other.invalid\one\notes.txt", @"\\other.invalid\two\notes.txt");

        events.When(bus => bus.Publish(Arg.Any<ApplyAllUnsavedChangesEvent>())).Do(_ => Point("three"));
        (await build.MakeWithVb6Async(project)).Should().BeFalse();
        build.Builds.Should().Be(3);
        Directory.Delete(link);
    }

    [Fact]
    public void Automation_is_told_a_person_has_to_answer_about_the_files()
    {
        MakeReply.AskingReads([Host(AwayDoc)]).Should().Contain("a security prompt is open").And.Contain(Host(AwayDoc))
            .And.Contain("their security decision").And.NotContain("interact").And.NotContain("more)");
        MakeReply.AskingReads([.. Enumerable.Range(0, 12).Select(i => "f" + i)]).Should().Contain("f9, and 2 more").And.NotContain("f10");
    }

    [Fact]
    public void An_agreed_file_is_listed_in_Options_on_its_own_and_can_be_forgotten()
    {
        var store = Path.Combine(profile, "network-output-consent.json");
        NetworkOutputConsent Consent() => new(() => new HexIDE.Addins.ConsentStore(store));
        var consent = Consent();
        var folder = Path.GetDirectoryName(Host(AwayDoc))!;
        consent.GrantRead(project.AbsolutePath!, Host(AwayDoc));
        consent.Grant(project.AbsolutePath!, folder, NetworkOutputUse.Make);

        consent.AllowsRead(project.AbsolutePath!, Host(AwayDoc)).Should().BeTrue();
        consent.AllowsRead(project.AbsolutePath!, Host(AwayRes)).Should().BeFalse();
        consent.AllowsRead(Path.Combine(directory, "Other.vbp"), Host(AwayDoc)).Should().BeFalse("it was agreed for one project");
        consent.AllowsRead(project.AbsolutePath!, folder).Should().BeFalse("making the program there isn't opening files from there");
        consent.Allows(project.AbsolutePath!, Host(AwayDoc), NetworkOutputUse.Make).Should().BeFalse();

        var page = new HexIDE.Forms.ViewModels.Options.ProjectConsentsPageViewModel(new OutsideSaveConsent(() => new HexIDE.Addins.ConsentStore(
            Path.Combine(profile, "saves.json"))), Consent());
        var row = page.Grants.Should().ContainSingle(grant => grant.Kind == KeptConsentKind.Read).Subject;
        row.Use.Should().Be("A build may open this file");
        row.Target.Should().Be(HexIDE.IO.LocalPath.FullPath(Host(AwayDoc)), "it is kept as the host spells it");
        page.Grants.Should().HaveCount(2);
        page.ForgetCommand.Execute(row);
        page.SaveToSettings();

        Consent().AllowsRead(project.AbsolutePath!, Host(AwayDoc)).Should().BeFalse();
        Consent().Allows(project.AbsolutePath!, folder, NetworkOutputUse.Make).Should().BeTrue();
    }
}
