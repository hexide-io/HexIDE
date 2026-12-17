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

    [Fact]
    public async Task A_link_whose_target_passes_through_another_link_is_followed_and_refused()
    {
        // #7265. The second link's target is spelled through the first, as any macOS path through /var is spelled through a
        // link to /private/var, so the target's own links must be followed before it is compared with the folder.
        Directory.CreateDirectory(UserDataPath.Directory);
        var folder = Path.Combine(Path.GetTempPath(), "HexIDE-7265-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var hop = Path.Combine(folder, "hop");
        var link = Path.Combine(folder, "looks-harmless");
        try
        {
            await MakeLinkAsync(hop, Path.GetDirectoryName(UserDataPath.Directory)!);
            await MakeLinkAsync(link, Path.Combine(hop, Path.GetFileName(UserDataPath.Directory)));

            ScriptedFileDialogs.ProfileRefusal(Path.Combine(link, "settings.json")).Should().Contain("is in HexIDE's profile folder");
        }
        finally
        {
            RemoveLinks(folder, link, hop);
        }
    }

    [Fact]
    public void A_dot_dot_in_a_link_s_target_is_taken_from_where_the_link_before_it_leads()
    {
        // #7265. The file system takes "inner/.." in a link's target from where inner leads, the profile folder here, not by
        // dropping both from the text. A junction's target is stored as a full path, with no "..", so Windows has no case.
        if (OperatingSystem.IsWindows())
            throw Xunit.Sdk.SkipException.ForSkip("A junction's target can't hold '..'");
        var inside = Path.Combine(UserDataPath.Directory, "inner-7265-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(inside);
        var folder = Path.Combine(Path.GetTempPath(), "HexIDE-7265-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var inner = Path.Combine(folder, "inner");
        var link = Path.Combine(folder, "looks-harmless");
        try
        {
            Directory.CreateSymbolicLink(inner, inside);
            Directory.CreateSymbolicLink(link, Path.Combine("inner", ".."));

            ScriptedFileDialogs.ProfileRefusal(Path.Combine(link, "settings.json")).Should().Contain("is in HexIDE's profile folder");
        }
        finally
        {
            RemoveLinks(folder, link, inner);
            Directory.Delete(inside);
        }
    }

    [Fact]
    public async Task A_loop_of_links_is_refused_rather_than_followed_for_ever()
    {
        // #7265. Each link's target is walked in turn, so a loop would never end without a limit on how many are followed.
        // The refusal runs on its own thread and is given a bounded time, so a loop that never ends fails this test instead of
        // hanging the run: MTP's --timeout doesn't stop a test that never yields.
        if (OperatingSystem.IsWindows())
            throw Xunit.Sdk.SkipException.ForSkip("Windows resolves a link's final target itself");
        var folder = Path.Combine(Path.GetTempPath(), "HexIDE-7265-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var first = Path.Combine(folder, "first");
        var second = Path.Combine(folder, "second");
        try
        {
            File.CreateSymbolicLink(first, second);
            File.CreateSymbolicLink(second, first);

            var cancel = TestContext.Current.CancellationToken;
            var refusal = await Task.Run(() => ScriptedFileDialogs.ProfileRefusal(Path.Combine(first, "settings.json")), cancel)
                .WaitAsync(TimeSpan.FromSeconds(30), cancel);

            refusal.Should().Contain("couldn't be resolved");
        }
        finally
        {
            RemoveLinks(folder, first, second);
        }
    }

    [Fact]
    public void A_profile_folder_that_can_t_be_resolved_is_still_refused_by_its_own_spelling()
    {
        // #7265. Such a folder used to be skipped, so its refusal failed open. On a real file system a path under it can't
        // be resolved either, and is refused before the folders are compared, so this test's resolver fails the folder alone.
        // The folder hangs off the root, never created, so no link is on its way: macOS's temp folder is behind /var.
        var profile = Path.Combine(Path.GetPathRoot(Path.GetTempPath())!, "HexIDE-7265-" + Guid.NewGuid().ToString("N"), "HexIDE");
        string Resolve(string path) =>
            path == profile ? throw new IOException("it leads through more than 40 links") : ScriptedFileDialogs.RealPath(path);

        ScriptedFileDialogs.ProfileRefusal(Path.Combine(profile, "settings.json"), [profile], Resolve)
            .Should().Contain("is in HexIDE's profile folder");
        ScriptedFileDialogs.ProfileRefusal(profile + "-sibling", [profile], Resolve)
            .Should().BeNull("a folder whose name starts the same is another folder");
    }

    // Removes each link, never what it leads to, then the folder that held them.
    private static void RemoveLinks(string folder, params string[] links)
    {
        foreach (var link in links)
            if (Directory.Exists(link))
                Directory.Delete(link);
            else if (new FileInfo(link).LinkTarget is not null)
                File.Delete(link);
        Directory.Delete(folder, recursive: true);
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
