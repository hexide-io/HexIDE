using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using HexIDE.IDE;

namespace HexIDE.Tests.Automation;

/// <summary>
/// answer_next_file_dialog arms no answer inside HexIDE's profile folder, which holds the settings and the consents the
/// person gave: a Save As or Export answered there would let a tool write a grant they never gave (#6996). A link, a
/// <c>..</c> or another case reaches it too, so each is refused.
/// </summary>
public class ProfileAnswerRefusalTests
{
    [Fact]
    public void A_path_in_the_profile_folder_is_refused()
    {
        var settings = Path.Combine(UserDataPath.Directory, "settings.json");

        ScriptedFileDialogs.ProfileRefusal(settings).Should().Contain("is in HexIDE's profile folder");
        ScriptedFileDialogs.ProfileRefusal(UserDataPath.Directory).Should().NotBeNull("the folder itself is in it");
        ScriptedFileDialogs.ProfileRefusal(Path.Combine(UserDataPath.Directory, "sub", "..", "settings.json"))
            .Should().NotBeNull("a .. spelling reaches the same file");
        ScriptedFileDialogs.ProfileRefusal(settings.ToUpperInvariant()).Should().NotBeNull("case doesn't change the folder on Windows or macOS");
    }

    [Fact]
    public void The_person_s_own_profile_is_refused_from_a_session_s_launch_too()
    {
        // This process isn't a session's, so the two folders are one here; the list says both are checked.
        ScriptedFileDialogs.ProfileRoots.Should().HaveCount(2).And.Contain([UserDataPath.Directory, UserDataPath.PlatformDefault]);
        ScriptedFileDialogs.ProfileRefusal(Path.Combine(UserDataPath.PlatformDefault, "settings.json"))
            .Should().Contain("is in HexIDE's profile folder");
    }

    [Fact]
    public void A_path_outside_it_is_answered_as_before()
    {
        ScriptedFileDialogs.ProfileRefusal(Path.Combine(Path.GetTempPath(), "HexIDE-6996", "Form1.frm")).Should().BeNull();
        ScriptedFileDialogs.ProfileRefusal(UserDataPath.Directory + "-sibling").Should().BeNull("a folder whose name starts the same is another folder");
        ScriptedFileDialogs.ProfileRefusal(null).Should().BeNull("a cancel names no path");
    }

    [Fact]
    public async Task A_link_to_the_profile_folder_is_followed_and_refused()
    {
        Directory.CreateDirectory(UserDataPath.Directory);
        var folder = Path.Combine(Path.GetTempPath(), "HexIDE-6996-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var link = Path.Combine(folder, "looks-harmless");
        try
        {
            await MakeLinkAsync(link, UserDataPath.Directory);

            ScriptedFileDialogs.ProfileRefusal(Path.Combine(link, "settings.json")).Should().Contain("is in HexIDE's profile folder");
        }
        finally
        {
            if (Directory.Exists(link))
                Directory.Delete(link);
            Directory.Delete(folder, recursive: true);
        }
    }

    // A junction on Windows, which needs no privilege; a symbolic link elsewhere. A machine that allows neither skips,
    // visibly.
    private static async Task MakeLinkAsync(string link, string target)
    {
        if (OperatingSystem.IsWindows())
        {
            using var process = Process.Start(new ProcessStartInfo("cmd.exe")
            {
                ArgumentList = { "/d", "/c", "mklink", "/J", link, target },
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            })!;
            await process.WaitForExitAsync();
            if (process.ExitCode != 0)
                throw Xunit.Sdk.SkipException.ForSkip("Cannot create a directory junction: " + await process.StandardError.ReadToEndAsync());
            return;
        }
        try { Directory.CreateSymbolicLink(link, target); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            throw Xunit.Sdk.SkipException.ForSkip("Cannot create a directory symbolic link: " + ex.Message);
        }
    }
}
