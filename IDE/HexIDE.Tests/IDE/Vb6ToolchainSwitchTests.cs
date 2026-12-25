using HexIDE.Desktop.Server;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Projects;

namespace HexIDE.Tests.IDE;

// The switches a project file gives VB6's compiler are shown and agreed to before each build.
public sealed partial class Vb6ToolchainReplacementTests
{
    private const string Out = @"LinkSwitches=/OUT:C:\elsewhere\moved.exe";
    private readonly List<ProgramPlacesViewModel> switchQuestions = [];

    private void Switches(params string[] lines) =>
        File.WriteAllText(project.AbsolutePath!, "Type=Exe\r\nExeName32=\"Output.exe\"\r\n\r\n[VBCompiler]\r\n" + string.Join("\r\n", lines) + "\r\n");

    private void AnswerSwitches(bool answer, Action? before = null) =>
        windows.ShowDialog(Arg.Any<ProgramPlacesViewModel>()).Returns(call =>
        {
            switchQuestions.Add(call.Arg<ProgramPlacesViewModel>());
            before?.Invoke();
            return answer;
        });

    [Fact]
    public async Task Switches_that_name_no_file_build_without_a_question()
    {
        Switches("LinkSwitches=/LARGEADDRESSAWARE /SUBSYSTEM:CONSOLE");
        AnswerSwitches(false);

        (await build.MakeWithVb6Async(project)).Should().BeTrue();

        switchQuestions.Should().BeEmpty();
        build.Builds.Should().Be(1);
    }

    [Fact]
    public async Task Any_other_switch_is_shown_in_a_security_prompt_and_a_No_builds_nothing()
    {
        Switches("C2Switches=-Fathere.asm", Out);
        MakeOutcomes.Stage? stage = null;
        AnswerSwitches(false, () => stage = MakeOutcomes.Latest!.Current);

        (await build.MakeWithVb6Async(project)).Should().BeFalse();

        var question = switchQuestions.Should().ContainSingle().Subject;
        ((ISecurityPrompt)question).IsSecurityPrompt.Should().BeTrue();
        question.Sections.Should().ContainSingle().Which.Paths.Should().Equal("C2Switches=-Fathere.asm", Out);
        question.Question.Should().Be("Str.Dialog.BuildSwitches.Question");
        stage.Should().Be(MakeOutcomes.Stage.AskingSwitches);
        MakeOutcomes.Latest!.AskedSwitches.Should().Equal("C2Switches=-Fathere.asm", Out);
        (await MakeOutcomes.Latest!.Ended).WhyNot.Should().Be("permission to build with the project file's compiler switches was declined");
        build.Builds.Should().Be(0);
        events.DidNotReceive().Publish(Arg.Any<ApplyAllUnsavedChangesEvent>());
        File.Exists(ExePath).Should().BeFalse();
    }

    // Spaces, and what can't be seen, change what the compiler is given.
    [Fact]
    public async Task A_switch_is_shown_as_it_is_written()
    {
        File.WriteAllText(project.AbsolutePath!, "Type=Exe\r\nExeName32=\"Output.exe\"\r\n\r\n[VBCompiler]\r\n"
            + "LinkSwitches=/OUT:\"C:\\a  b\u00ADexe.txt\"\t/MAP\r\n", System.Text.Encoding.Latin1);
        AnswerSwitches(false);

        await build.MakeWithVb6Async(project);

        switchQuestions.Should().ContainSingle().Which.Sections[0].Paths.Should()
            .Equal("LinkSwitches=/OUT:\"C:\\a  b[U+00AD]exe.txt\"[U+0009]/MAP");
    }

    // Vb6ProjectLinesTests has the lines. One stops the build before any question about it.
    [Theory]
    [InlineData("ExeName32=\"other.exe\"", "line 3 of the project file is a second ExeName32 line")]
    [InlineData("[x\r\ny=1", "line 3 of the project file isn't a plain section heading")]
    public async Task A_project_file_that_can_not_be_read_for_certain_builds_nothing_and_says_which_line(string lines, string why)
    {
        strings.GetString("Str.Vb6Toolchain.CompilationFailed").Returns("{0}");
        File.WriteAllText(project.AbsolutePath!, "Type=Exe\r\nExeName32=\"Output.exe\"\r\n" + lines + "\r\n", System.Text.Encoding.Latin1);
        AnswerSwitches(true);

        (await build.MakeWithVb6Async(project)).Should().BeFalse();

        switchQuestions.Should().BeEmpty();
        build.Builds.Should().Be(0);
        await windows.Received(1).MessageBox(why + ", so nothing was built.", Arg.Any<string?>(), MessageBoxButtons.Ok,
            MessageBoxIcon.Error, Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>());
    }

    // The program was judged and asked about by the name the project had as it opened.
    [Fact]
    public async Task A_program_renamed_in_the_file_while_the_build_was_prepared_builds_nothing()
    {
        strings.GetString("Str.Vb6Toolchain.CompilationFailed").Returns("{0}");
        events.When(bus => bus.Publish(Arg.Any<ApplyAllUnsavedChangesEvent>())).Do(_ =>
            File.WriteAllText(project.AbsolutePath!, "Type=Exe\r\nExeName32=\"other.exe\"\r\n"));

        (await build.MakeWithVb6Async(project)).Should().BeFalse();

        build.Builds.Should().Be(0);
        await windows.Received(1).MessageBox("the project file names another program than the one HexIDE was about to make, so nothing was "
            + "built. Open the project again, and build it again.", Arg.Any<string?>(), MessageBoxButtons.Ok, MessageBoxIcon.Error,
            Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>());
    }

    [Fact]
    public async Task A_Yes_builds_once_and_the_next_build_asks_again()
    {
        Switches(Out);
        AnswerSwitches(true);

        (await build.MakeWithVb6Async(project)).Should().BeTrue();
        (await build.MakeWithVb6Async(project)).Should().BeTrue();

        switchQuestions.Should().HaveCount(2);
        build.Builds.Should().Be(2);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Start_with_VB6_asks_too(bool answer)
    {
        Switches(Out);
        AnswerSwitches(answer);

        await build.RunWithVb6Async(project);

        switchQuestions.Should().ContainSingle();
        build.Builds.Should().Be(answer ? 1 : 0);
        build.Starts.Should().Be(answer ? 1 : 0);
    }

    // The save just before the build, or anything else, can change the file after the answer.
    [Theory]
    [InlineData(@"LinkSwitches=/OUT:C:\elsewhere\other.exe")]
    [InlineData("LinkSwitches=/FIXED")]
    public async Task Switches_that_change_after_the_answer_build_nothing(string later)
    {
        Switches(Out);
        AnswerSwitches(true);
        events.When(bus => bus.Publish(Arg.Any<ApplyAllUnsavedChangesEvent>())).Do(_ => Switches(later));

        (await build.MakeWithVb6Async(project)).Should().BeFalse();

        build.Builds.Should().Be(0);
        (await MakeOutcomes.Latest!.Ended).BoxOpen.Should().BeTrue("a message says nothing was built");
    }

    [Fact]
    public async Task Switches_that_come_after_a_build_with_none_began_build_nothing()
    {
        AnswerSwitches(true);
        events.When(bus => bus.Publish(Arg.Any<ApplyAllUnsavedChangesEvent>())).Do(_ => Switches(Out));

        (await build.MakeWithVb6Async(project)).Should().BeFalse();

        switchQuestions.Should().BeEmpty();
        build.Builds.Should().Be(0);
    }

    [Fact]
    public async Task More_than_can_be_shown_is_refused_and_never_cut()
    {
        Switches("LinkSwitches=/OPT:REF " + new string('x', 4096) + " /OUT:there.exe");
        AnswerSwitches(true);

        (await build.MakeWithVb6Async(project)).Should().BeFalse();

        switchQuestions.Should().BeEmpty();
        build.Builds.Should().Be(0);
        await windows.Received(1).MessageBox("Str.Dialog.BuildSwitches.TooLong", Arg.Any<string?>(), MessageBoxButtons.Ok,
            MessageBoxIcon.Warning, Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>());
    }

    [Fact]
    public async Task A_project_file_that_can_not_be_read_builds_nothing()
    {
        File.Delete(project.AbsolutePath!);

        (await build.MakeWithVb6Async(project)).Should().BeFalse();

        build.Builds.Should().Be(0);
    }

    [Fact]
    public void Automation_is_told_a_person_has_to_answer()
    {
        MakeReply.AskingSwitches([Out]).Should().Contain("a security prompt is open").And.Contain(Out)
            .And.Contain("their security decision").And.NotContain("interact");
    }

    [Theory]
    [InlineData("Sample", "Sample")]
    [InlineData("A name with more words in it than the question has any room to show",
        "A name with more words in it than the question has any room\u2026")]
    [InlineData("Two\tparts", "Two parts")]
    public void The_question_names_the_project_on_a_line_of_its_own(string name, string shown)
    {
        ProgramPlacesViewModel.ForSwitches(name, [Out], new LocalizationService()).Sections.Should().ContainSingle()
            .Which.Heading.Should().Be($"Compiler and linker switches in the project file: 1\n\n\u201C{shown}\u201D");
    }

    // The lines are shown whole and can be long, so the count above them says how much there is to read.
    [Theory]
    [InlineData(1, "LinkSwitches=/OUT:there.exe")]
    [InlineData(3, "LinkSwitches=/OPT:REF  /RELEASE\t/OUT:there.exe ")]
    [InlineData(2, "LinkSwitches=/OUT:\"C:\\Some folder\\there.exe\" /RELEASE")]
    [InlineData(3, "C2Switches=-Fathere.asm", "LinkSwitches=/DEF:a=b.def /MAP")]
    [InlineData(1, "[VBCompiler]LinkSwitches=/OUT:there.exe")]
    [InlineData(201, "many")]
    public void The_question_counts_the_switches(int expected, params string[] lines)
    {
        if (lines[0] == "many")
            lines = ["LinkSwitches=" + string.Concat(Enumerable.Repeat("/OPT:REF ", 200)) + "/OUT:there.exe"];

        ProgramPlacesViewModel.ForSwitches("P", lines, new LocalizationService()).Sections[0].Heading.Should()
            .StartWith($"Compiler and linker switches in the project file: {expected}\n");
    }
}
