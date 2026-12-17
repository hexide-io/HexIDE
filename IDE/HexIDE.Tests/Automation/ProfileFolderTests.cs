using HexIDE.IDE;

namespace HexIDE.Tests.Automation;

/// <summary>
/// The profile-folder rule, moved out of the DEBUG-only dialog seam so a shipped build enforces it for the printed-documents
/// folder too (#7107, task 3.6b). <see cref="ProfileAnswerRefusalTests"/> still runs against it, unchanged, through
/// <see cref="ScriptedFileDialogs"/>; these are the wording each use gives.
/// </summary>
public class ProfileFolderTests
{
    [Fact]
    public void An_answer_to_a_file_dialog_is_refused_in_the_words_it_always_was()
    {
        ProfileFolder.Refusal(Path.Combine(UserDataPath.Directory, "settings.json")).Should()
            .Contain("is in HexIDE's profile folder").And.EndWith("so no tool answers a file dialog there. Choose a path outside it");
        ScriptedFileDialogs.ProfileRefusal(Path.Combine(UserDataPath.Directory, "settings.json"))
            .Should().Be(ProfileFolder.Refusal(Path.Combine(UserDataPath.Directory, "settings.json")));
    }

    [Fact]
    public void A_printed_documents_folder_is_refused_in_its_own_words()
    {
        ProfileFolder.Refusal(Path.Combine(UserDataPath.Directory, "Printouts"), ProfileFolder.PrintedDocuments).Should()
            .Contain("is in HexIDE's profile folder").And.Contain("so no printed document is saved there");
    }

    [Fact]
    public void A_path_that_cant_be_resolved_says_what_wasnt_done_in_each_use_words()
    {
        static string Unresolvable(string path) => throw new IOException("it leads through more than 40 links");

        ProfileFolder.Refusal("x", ["y"], Unresolvable).Should().Contain("so it isn't armed.");
        ProfileFolder.Refusal("x", ["y"], Unresolvable, ProfileFolder.PrintedDocuments)
            .Should().Contain("so nothing is saved there.");
    }

    [Fact]
    public void A_folder_outside_the_profile_is_not_refused() =>
        ProfileFolder.Refusal(Path.Combine(Path.GetTempPath(), "hexide-7107-printouts"), ProfileFolder.PrintedDocuments)
            .Should().BeNull();
}
