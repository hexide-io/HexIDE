using System.Diagnostics;
using Avalonia.Threading;
using HexIDE.Profiles;
using HexIDE.Tests.Infrastructure;
using DesktopProgram = HexIDE.Desktop.Program;

namespace HexIDE.Tests.Profiles;

/// <summary>
/// A profile is read on the program's first thread, and the window has a thread of its own (#3228). Whatever reading it builds of
/// Avalonia's gives the dispatcher to the first thread, and the start ends there (#8818). A suite has one thread for everything, so
/// these use another thread and another process.
/// </summary>
public sealed class ProfileStartTests : IDisposable
{
    private readonly string root = ResolvedTemp.CreateDirectory("hexide-profile-start-");

    public void Dispose() => Directory.Delete(root, true);

    public static bool IsWindows => OperatingSystem.IsWindows();

    // One of everything a profile can bring.
    private string Profile()
    {
        var profile = Path.Combine(root, "everything");
        Directory.CreateDirectory(profile);
        File.WriteAllText(Path.Combine(profile, "profile.json"), """
            {"schemaVersion":1,"id":"everything","theme":"theme.json","keymap":"keymap.json","languageOverrides":{"en":"en.json"},
             "settingsDefaults":"settings.json"}
            """);
        File.WriteAllText(Path.Combine(profile, "theme.json"), """
            {"name":"Mine","themeVariant":"Dark","placeholderOpacity":0.5,"tabSelectionBorderThickness":2,"chromeBorderThickness":1,
             "colors":{"Window":"#FFFFF0"}}
            """);
        File.WriteAllText(Path.Combine(profile, "keymap.json"), """{"name":"Mine","bindings":{"SaveCommand":"Ctrl+Shift+S"}}""");
        File.WriteAllText(Path.Combine(profile, "en.json"), """{"name":"English","strings":{"Str.Menu.File":"_File!"}}""");
        File.WriteAllText(Path.Combine(profile, "settings.json"), """{"tabWidth":3}""");
        return profile;
    }

    [Fact]
    public void Reading_a_profile_leaves_the_thread_without_a_dispatcher()
    {
        var profile = Profile();
        ProfileSnapshot? read = null;
        Dispatcher? dispatcher = null;
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                read = new ProfileResolver(Path.Combine(root, "user"), root).Resolve(profile);
                dispatcher = Dispatcher.FromThread(Thread.CurrentThread);
            }
            catch (Exception e) { failure = e; }
        });
        thread.Start();
        thread.Join();

        failure.Should().BeNull();
        read!.Theme.Should().NotBeNull();
        read.Keymap.Should().NotBeNull();
        read.LanguageOverrides.Should().ContainKey("en");
        dispatcher.Should().BeNull();
    }

    [Fact(Skip = "Avalonia's Win32 platform runs only on Windows", SkipUnless = nameof(IsWindows))]
    public async Task HexIDE_starts_with_a_profile_that_brings_one_of_everything()
    {
        var token = TestContext.Current.CancellationToken;
        var start = new ProcessStartInfo("dotnet")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in new[]
        {
            Path.Combine(Path.GetDirectoryName(typeof(DesktopProgram).Assembly.Location)!, "HexIDE.Desktop.dll"),
            "--profile", Profile(), "--user-data-dir", Path.Combine(root, "user"),
        })
            start.ArgumentList.Add(argument);
        start.Environment["HEXIDE_PROBE_PROFILE_START"] = "1";
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync(token);
        var stderr = process.StandardError.ReadToEndAsync(token);
        try
        {
            await process.WaitForExitAsync(token).WaitAsync(TimeSpan.FromSeconds(60), token);
            (await stdout).Should().Contain("platform started with profile 'everything'", await stderr);
            process.ExitCode.Should().Be(0);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill();
                await process.WaitForExitAsync(token);
            }
        }
    }
}
