using HexIDE.Runtime.Dialogs;
using HexIDE.Standalone;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Runtime.Integration.Tests.Standalone;

/// <summary>
/// A made program is two files, where VB6's was one, so people copy the .exe alone (#8319). It then says which file is missing,
/// in a box named for the program. It used to say only "Couldn't find any project in" and a path, in a box titled "Window".
/// </summary>
public sealed class MadeProgramMissingArchiveTests : IDisposable
{
    private readonly string directory = ResolvedTemp.CreateDirectory("hexide-made-missing-");

    // The name it looks for is always the program's own, so a renamed program names the file it now needs.
    [Theory]
    [InlineData("Book.exe", "Book.dll")]
    [InlineData("My.App.exe", "My.App.dll")]
    [InlineData("Book", "Book.dll")]
    public void A_made_program_without_its_other_file_says_which_one(string program, string missing) =>
        LoadMade(program).Should().Be($"{program} can't start because {missing} isn't beside it. " +
            "Keep the program's two files together, with the names they were made with.");

    [Fact]
    public void A_renamed_program_names_the_file_it_now_looks_for()
    {
        File.WriteAllText(Path.Combine(directory, "Book.dll"), "");

        LoadMade("Club.exe").Should().StartWith("Club.exe can't start because Club.dll isn't beside it.");
    }

    // Anyone can rename a program. U+202E turns the text after it round, and U+200B shows nothing.
    [Fact]
    public void A_name_cannot_turn_the_message_round_or_break_its_line() =>
        LoadMade("Bo\u202Eok\u200B\nOK.exe").Should().StartWith("Book OK.exe can't start because Book OK.dll isn't beside it.");

    // Somebody named these, so the path they gave is what helps. The runner itself has no other file to miss.
    [Theory]
    [InlineData("Gone.vbp", false)]
    [InlineData("Gone.dll", false)]
    [InlineData("Gone.vbp", true)]
    [InlineData(null, true)]
    public void A_project_that_was_named_and_the_runner_itself_say_what_they_did(string? given, bool runner)
    {
        var program = Path.Combine(directory, runner ? "HexIDE.Standalone.exe" : "Book.exe");
        var path = given is null ? Path.ChangeExtension(program, "dll") : Path.Combine(directory, given);

        var (project, error) = Program.Load(given is null ? null : path, allowDownloaded: true, program, runner: runner);

        project.Should().BeNull();
        error.Should().Be($"Couldn't find any project in {path}");
    }

    [AvaloniaTheory]
    [InlineData("Book.exe", "Book")]
    [InlineData("My.App.exe", "My.App")]
    [InlineData("My.App", "My.App")]
    [InlineData("Bo\u202Eok.exe", "Book")]
    [InlineData(null, "")]
    public void The_box_is_named_for_the_program(string? program, string title)
    {
        var window = App.StartErrorWindow("Why it didn't start.", program is null ? null : Path.Combine(directory, program));
        window.Show();
        try
        {
            window.Title.Should().Be(title);
            window.Content.Should().BeOfType<MessageBox>().Which.Text.Should().Be("Why it didn't start.");
        }
        finally
        {
            window.Close();
        }
    }

    private string? LoadMade(string program)
    {
        var (project, error) = Program.Load(given: null, allowDownloaded: false, Path.Combine(directory, program),
            path => throw new InvalidOperationException("asked about " + path));
        project.Should().BeNull();
        return error;
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);
}
