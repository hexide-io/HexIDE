using System.Diagnostics;
using Avalonia.Headless.XUnit;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Printing;

namespace HexIDE.Tests.Printing;

/// <summary>
/// The IDE's printed-documents bar (#7107, task 3.6): the folder it pins once a run, the reports it lists, and when it lets
/// the folder go. The documents folder is a temporary one, so nothing here touches the machine's own.
/// </summary>
public sealed class PrintedDocumentsViewModelTests : IDisposable
{
    private const string Payroll = "Payroll 2026-12-17 09-05-03.pdf";
    private const string Invoice = "Invoice 2026-12-17 09-06-10.pdf";
    private readonly string documents = Directory.CreateTempSubdirectory("hexide-documents-").FullName;
    private readonly IStatusBarService statusBar = Substitute.For<IStatusBarService>();
    private readonly ISettingsService settings = Substitute.For<ISettingsService>();
    private readonly List<ProcessStartInfo> started = [];
    private readonly PrintedDocumentsViewModel bar;
    private bool startSucceeds = true;

    public PrintedDocumentsViewModelTests()
    {
        var localization = Substitute.For<ILocalizationService>();
        localization.GetString(Arg.Any<string>()).Returns(call => Echo(call.Arg<string>()));
        bar = new PrintedDocumentsViewModel(localization, statusBar, settings)
        {
            DocumentsFolder = () => documents,
            // Windows' launch on every host, so what's handed over reads the same everywhere. PrintedDocumentListTests pins
            // each platform's own.
            MakeList = folder => new PrintedDocumentList(folder, _ => { })
            {
                Platform = DocumentLauncher.Platform.Windows,
                Start = info =>
                {
                    started.Add(info);
                    return startSucceeds;
                },
                ShowSelected = path =>
                {
                    started.Add(new ProcessStartInfo(path));
                    return startSucceeds;
                },
            },
        };
    }

    private string Printouts => Path.Join(documents, PrintedDocumentsViewModel.DefaultFolderName);

    public void Dispose()
    {
        // Ended first, so dismissing lets the folder go at once, whichever thread disposes.
        bar.RunEnded();
        bar.DismissAllCommand.Execute(null);
        try { Directory.Delete(documents, recursive: true); }
        catch (IOException) { }
    }

    [Fact]
    public void The_folder_has_the_name_made_programs_use() =>
        PrintedDocumentsViewModel.DefaultFolderName.Should().Be(HexIDE.Runtime.Printing.PrintedDocumentsFolder.DefaultName);

    [AvaloniaFact]
    public void A_run_that_never_prints_makes_and_holds_nothing()
    {
        bar.RunStarted();
        bar.RunEnded();

        Directory.Exists(Printouts).Should().BeFalse();
        bar.HoldsFolder.Should().BeFalse();
        bar.IsVisible.Should().BeFalse();
    }

    [AvaloniaFact]
    public void The_first_EndDoc_pins_Printouts_and_a_second_ask_in_the_run_gets_the_same_folder()
    {
        bar.RunStarted();

        var first = bar.FolderForRun();
        var second = bar.FolderForRun();

        first.Should().Be(Path.GetFullPath(Printouts));
        second.Should().Be(first);
        Directory.Exists(Printouts).Should().BeTrue();
        bar.HoldsFolder.Should().BeTrue();
        bar.Refusal.Should().BeNull();
    }

    [AvaloniaFact]
    public void A_reported_document_is_listed_latest_first_with_its_pages_and_copies()
    {
        bar.RunStarted();
        bar.FolderForRun();
        Print(Payroll);
        Print(Invoice);

        bar.Printed(new PrintedDocumentReport(Payroll, 2, 1));
        bar.Printed(new PrintedDocumentReport(Invoice, 1, 3));

        bar.Documents.Select(entry => (entry.Name, entry.Details)).Should().Equal(
            (Invoice, "Str.PrintedDocuments.PagesCopies 1|3"),
            (Payroll, "Str.PrintedDocuments.Pages 2"));
        bar.IsVisible.Should().BeTrue();
        statusBar.Received(1).SetTemporaryMessage("Str.StatusBar.DocumentPrinted " + Invoice, Arg.Any<TimeSpan>());
    }

    [AvaloniaFact]
    public void Asking_again_in_the_same_run_keeps_what_is_listed_and_held()
    {
        bar.RunStarted();
        bar.FolderForRun();
        Print(Payroll);
        bar.Printed(new PrintedDocumentReport(Payroll, 1, 1));

        bar.FolderForRun();

        bar.Documents.Select(entry => entry.Name).Should().Equal(Payroll);
        bar.Documents[0].OpenCommand.Execute(null);
        started.Should().ContainSingle("the document is still in the list that holds it");
    }

    [AvaloniaTheory]
    [InlineData("Payroll 2026-12-17 09-05-03.txt")]
    [InlineData("../Payroll 2026-12-17 09-05-03.pdf")]
    [InlineData("Missing 2026-12-17 09-05-03.pdf")]
    public void A_report_the_check_refuses_is_not_listed(string name)
    {
        bar.RunStarted();
        bar.FolderForRun();
        Print(Payroll);
        File.WriteAllText(Path.Join(Printouts, "Payroll 2026-12-17 09-05-03.txt"), "%PDF-");

        bar.Printed(new PrintedDocumentReport(name, 1, 1));

        bar.Documents.Should().BeEmpty();
        bar.IsVisible.Should().BeFalse();
    }

    [AvaloniaFact]
    public void A_report_with_no_folder_held_is_ignored()
    {
        bar.RunStarted();
        Directory.CreateDirectory(Printouts);
        Print(Payroll);

        bar.Printed(new PrintedDocumentReport(Payroll, 1, 1));

        bar.Documents.Should().BeEmpty();
        bar.HoldsFolder.Should().BeFalse();
    }

    [AvaloniaFact]
    public void No_documents_folder_refuses_and_the_bar_says_so_until_it_is_dismissed()
    {
        var none = new PrintedDocumentsViewModel(Localized(), statusBar, settings) { DocumentsFolder = () => "" };
        none.RunStarted();

        none.FolderForRun().Should().BeNull();
        none.FolderForRun().Should().BeNull("a run is asked once, and keeps its answer");

        none.Refusal.Should().Be("Str.PrintedDocuments.FolderRefused Printouts");
        none.IsVisible.Should().BeTrue();
        none.HasDocuments.Should().BeFalse("the heading names saved documents, and there are none");
        none.DismissAllCommand.Execute(null);
        none.IsVisible.Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task A_Printouts_that_is_a_link_is_refused_and_nothing_is_written_through_it()
    {
        var elsewhere = Directory.CreateTempSubdirectory("hexide-elsewhere-").FullName;
        try
        {
            await MakeFolderLink(Printouts, elsewhere);
            bar.RunStarted();

            bar.FolderForRun().Should().BeNull();

            bar.Refusal.Should().Be($"Str.PrintedDocuments.FolderRefused {Printouts}");
            bar.HoldsFolder.Should().BeFalse();
            Directory.EnumerateFileSystemEntries(elsewhere).Should().BeEmpty();
        }
        finally
        {
            Directory.Delete(Printouts);
            Directory.Delete(elsewhere, recursive: true);
        }
    }

    [AvaloniaFact]
    public void The_next_run_that_prints_replaces_the_list_and_releases_the_last()
    {
        bar.RunStarted();
        bar.FolderForRun();
        Print(Payroll);
        bar.Printed(new PrintedDocumentReport(Payroll, 1, 1));
        bar.RunEnded();

        bar.RunStarted();
        bar.HoldsFolder.Should().BeTrue("the last run's list stays until this run prints");
        bar.Documents.Should().HaveCount(1);
        bar.FolderForRun();

        bar.Documents.Should().BeEmpty();
        File.Delete(Path.Join(Printouts, Payroll));   // released: on Windows the held file can't be deleted
    }

    [AvaloniaFact]
    public void Dismissing_the_last_entry_after_the_run_ends_lets_the_folder_go()
    {
        bar.RunStarted();
        bar.FolderForRun();
        Print(Payroll);
        bar.Printed(new PrintedDocumentReport(Payroll, 1, 1));
        bar.RunEnded();
        bar.HoldsFolder.Should().BeTrue("an entry is still listed");

        bar.Documents[0].DismissCommand.Execute(null);

        bar.HoldsFolder.Should().BeFalse();
        bar.IsVisible.Should().BeFalse();
        Directory.Move(Printouts, Printouts + " renamed");   // on Windows a held folder can't be renamed
    }

    [AvaloniaFact]
    public void Dismissing_everything_while_the_run_goes_on_keeps_the_folder_for_its_later_documents()
    {
        bar.RunStarted();
        bar.FolderForRun();
        Print(Payroll);
        bar.Printed(new PrintedDocumentReport(Payroll, 1, 1));

        bar.DismissAllCommand.Execute(null);
        bar.HoldsFolder.Should().BeTrue();
        Print(Invoice);
        bar.Printed(new PrintedDocumentReport(Invoice, 1, 1));
        bar.Documents.Select(entry => entry.Name).Should().Equal(Invoice);

        bar.DismissAllCommand.Execute(null);
        bar.RunEnded();
        bar.HoldsFolder.Should().BeFalse();
    }

    [AvaloniaFact]
    public void The_status_after_a_run_names_its_latest_document_until_the_next_run_starts()
    {
        bar.RunStarted();
        bar.StatusAfterRun.Should().BeNull();
        bar.FolderForRun();
        Print(Payroll);
        bar.Printed(new PrintedDocumentReport(Payroll, 1, 1));
        bar.RunEnded();

        bar.StatusAfterRun.Should().Be("Str.StatusBar.DocumentPrinted " + Payroll);
        bar.RunStarted();
        bar.StatusAfterRun.Should().BeNull();
    }

    [AvaloniaFact]
    public void Open_and_Show_in_folder_hand_over_the_rebuilt_path()
    {
        bar.RunStarted();
        bar.FolderForRun();
        Print(Payroll);
        bar.Printed(new PrintedDocumentReport(Payroll, 1, 1));
        var expected = Path.Join(Path.GetFullPath(Printouts), Payroll);

        bar.Documents[0].OpenCommand.Execute(null);
        bar.Documents[0].ShowInFolderCommand.Execute(null);

        started.Select(info => info.FileName).Should().Equal(expected, expected);
        statusBar.DidNotReceive().SetTemporaryMessage(Arg.Is<string>(text => text.StartsWith("Str.PrintedDocuments.Not")),
            Arg.Any<TimeSpan>());
    }

    [AvaloniaFact]
    public void A_hand_over_that_fails_says_so_on_the_status_bar()
    {
        bar.RunStarted();
        bar.FolderForRun();
        Print(Payroll);
        bar.Printed(new PrintedDocumentReport(Payroll, 1, 1));
        startSucceeds = false;

        bar.Documents[0].OpenCommand.Execute(null);
        bar.Documents[0].ShowInFolderCommand.Execute(null);

        statusBar.Received(1).SetTemporaryMessage("Str.PrintedDocuments.NotOpened " + Payroll, Arg.Any<TimeSpan>());
        statusBar.Received(1).SetTemporaryMessage("Str.PrintedDocuments.NotShown " + Payroll, Arg.Any<TimeSpan>());
    }

    // #7107, task 3.6b: a folder chosen in Options.
    [AvaloniaFact]
    public void A_folder_chosen_in_Options_is_used_and_Printouts_is_not_made()
    {
        var chosen = Directory.CreateTempSubdirectory("hexide-chosen-").FullName;
        try
        {
            settings.PrintedDocumentsFolder.Returns(chosen);
            bar.RunStarted();

            bar.FolderForRun().Should().Be(Path.GetFullPath(chosen));

            bar.HoldsFolder.Should().BeTrue();
            Directory.Exists(Printouts).Should().BeFalse();
            File.WriteAllText(Path.Join(chosen, Payroll), "%PDF-");
            bar.Printed(new PrintedDocumentReport(Payroll, 1, 1));
            bar.Documents.Select(entry => entry.Name).Should().Equal(Payroll);
        }
        finally
        {
            bar.RunEnded();
            bar.DismissAllCommand.Execute(null);
            Directory.Delete(chosen, recursive: true);
        }
    }

    // Nothing reads a chosen folder that isn't local, at the run's start or at the first EndDoc, so a run contacts no other
    // computer whatever a settings file names; a local one is read once, at the start.
    [AvaloniaTheory]
    [InlineData(@"\\host\share\Printouts", false)]
    [InlineData("//host/share/Printouts", false)]
    [InlineData("relative", false)]
    [InlineData(null, true)]
    public void Only_a_local_chosen_folder_is_read_at_the_runs_start(string? remote, bool local)
    {
        var chosen = local ? Directory.CreateTempSubdirectory("hexide-chosen-").FullName : remote!;
        var read = new List<string>();
        var watched = new PrintedDocumentsViewModel(Localized(), statusBar, settings)
        {
            DocumentsFolder = () => documents,
            IdentifyFolder = path =>
            {
                read.Add(path);
                return PinnedFolder.Identify(path);
            },
        };
        try
        {
            settings.PrintedDocumentsFolder.Returns(chosen);
            watched.RunStarted();
            watched.FolderForRun();

            read.Should().Equal(local ? new[] { chosen } : Array.Empty<string>());
        }
        finally
        {
            watched.RunEnded();
            watched.DismissAllCommand.Execute(null);
            if (local)
                Directory.Delete(chosen, recursive: true);
        }
    }

    [AvaloniaTheory]
    [InlineData(@"\\host\share\Printouts")]
    [InlineData("//host/share/Printouts")]
    [InlineData("relative")]
    public void A_chosen_folder_off_this_computers_drives_is_refused(string chosen)
    {
        settings.PrintedDocumentsFolder.Returns(chosen);
        bar.RunStarted();

        bar.FolderForRun().Should().BeNull();

        bar.Refusal.Should().Be("Str.PrintedDocuments.FolderNotLocal " + chosen);
        bar.HoldsFolder.Should().BeFalse();
        Directory.Exists(Printouts).Should().BeFalse("the default is not used instead");
    }

    // A local-looking path through a symbolic link to a share: LocalPath follows the link as text, so the share is never
    // asked (measured 2026-12-17 with a TCP watcher on the test-net address: no SYN, refused in 3 ms). Windows won't make a
    // junction to a share at all ("Local volumes are required"). Windows only: elsewhere "//host/s" is a local path.
    [AvaloniaFact(Skip = SymbolicLinks.SkipReason + ", on Windows", SkipUnless = nameof(LinksOnWindows))]
    public void A_chosen_folder_through_a_link_to_a_share_is_refused()
    {
        var parent = Directory.CreateTempSubdirectory("hexide-chosen-").FullName;
        var link = Path.Join(parent, "out");
        try
        {
            Directory.CreateSymbolicLink(link, @"\\203.0.113.43\s");
            var chosen = Path.Join(link, "Printouts");
            settings.PrintedDocumentsFolder.Returns(chosen);
            bar.RunStarted();

            bar.FolderForRun().Should().BeNull();

            bar.Refusal.Should().Be("Str.PrintedDocuments.FolderNotLocal " + chosen);
        }
        finally
        {
            if (new FileInfo(link).LinkTarget is not null)
                Directory.Delete(link);
            Directory.Delete(parent, recursive: true);
        }
    }

    // A folder above the chosen one swapped for a link to a share after the run started. The profile check walks the path,
    // and before #7357's fix it contacted the share at the first EndDoc (measured 2026-12-17: a SYN to 445 on the test-net
    // address, refused only after it). Locality is asked again first, of the path alone.
    [AvaloniaFact(Skip = SymbolicLinks.SkipReason + ", on Windows", SkipUnless = nameof(LinksOnWindows))]
    public void A_folder_above_the_chosen_one_swapped_for_a_link_to_a_share_is_refused_before_anything_walks_it()
    {
        var parent = Directory.CreateTempSubdirectory("hexide-chosen-").FullName;
        var above = Path.Join(parent, "a");
        var chosen = Path.Join(above, "out");
        Directory.CreateDirectory(chosen);
        try
        {
            settings.PrintedDocumentsFolder.Returns(chosen);
            bar.RunStarted();
            Directory.Move(above, above + " before");
            Directory.CreateSymbolicLink(above, @"\\203.0.113.49\s");

            bar.FolderForRun().Should().BeNull();

            bar.Refusal.Should().Be("Str.PrintedDocuments.FolderNotLocal " + chosen);
        }
        finally
        {
            if (new FileInfo(above).LinkTarget is not null)
                Directory.Delete(above);
            Directory.Delete(parent, recursive: true);
        }
    }

    public static bool LinksOnWindows => OperatingSystem.IsWindows() && SymbolicLinks.RunTests;

    [AvaloniaFact]
    public void A_chosen_folder_in_HexIDEs_profile_folder_is_refused_and_not_made()
    {
        var chosen = Path.Combine(UserDataPath.Directory, "hexide-7107-printouts");
        settings.PrintedDocumentsFolder.Returns(chosen);
        bar.RunStarted();

        bar.FolderForRun().Should().BeNull();

        bar.Refusal.Should().Be("Str.PrintedDocuments.FolderRefused " + chosen);
        Directory.Exists(chosen).Should().BeFalse();
    }

    [AvaloniaFact]
    public void A_chosen_folder_swapped_after_the_run_started_is_refused()
    {
        var parent = Directory.CreateTempSubdirectory("hexide-chosen-").FullName;
        var chosen = Path.Join(parent, "out");
        Directory.CreateDirectory(chosen);
        try
        {
            settings.PrintedDocumentsFolder.Returns(chosen);
            bar.RunStarted();
            // A rename leaves the first folder in place, so the new one can't take its identity.
            Directory.Move(chosen, chosen + " before");
            Directory.CreateDirectory(chosen);

            bar.FolderForRun().Should().BeNull();

            bar.Refusal.Should().Be("Str.PrintedDocuments.FolderRefused " + chosen);
        }
        finally
        {
            Directory.Delete(parent, recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task A_chosen_folder_missing_at_the_start_is_made_but_refused_if_a_link_appears_there()
    {
        var parent = Directory.CreateTempSubdirectory("hexide-chosen-").FullName;
        var elsewhere = Directory.CreateTempSubdirectory("hexide-elsewhere-").FullName;
        var chosen = Path.Join(parent, "out");
        try
        {
            settings.PrintedDocumentsFolder.Returns(chosen);
            bar.RunStarted();
            bar.FolderForRun().Should().Be(chosen, "a folder missing at the start is made at the first EndDoc");
            bar.RunEnded();
            bar.DismissAllCommand.Execute(null);
            Directory.Delete(chosen);

            bar.RunStarted();
            await MakeFolderLink(chosen, elsewhere);

            bar.FolderForRun().Should().BeNull("it wasn't there at the start, so the running program may have put it there");
            Directory.EnumerateFileSystemEntries(elsewhere).Should().BeEmpty();
        }
        finally
        {
            if (Directory.Exists(chosen))
                Directory.Delete(chosen);
            Directory.Delete(parent, recursive: true);
            Directory.Delete(elsewhere, recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task A_chosen_folder_that_is_a_link_at_the_start_is_used_as_chosen()
    {
        var parent = Directory.CreateTempSubdirectory("hexide-chosen-").FullName;
        var target = Directory.CreateTempSubdirectory("hexide-target-").FullName;
        var chosen = Path.Join(parent, "out");
        try
        {
            await MakeFolderLink(chosen, target);
            settings.PrintedDocumentsFolder.Returns(chosen);
            bar.RunStarted();

            bar.FolderForRun().Should().Be(chosen);
        }
        finally
        {
            bar.RunEnded();
            bar.DismissAllCommand.Execute(null);
            if (Directory.Exists(chosen))
                Directory.Delete(chosen);
            Directory.Delete(parent, recursive: true);
            Directory.Delete(target, recursive: true);
        }
    }

    private static ILocalizationService Localized()
    {
        var localization = Substitute.For<ILocalizationService>();
        localization.GetString(Arg.Any<string>()).Returns(call => Echo(call.Arg<string>()));
        return localization;
    }

    // A key's text is the key and its placeholders, so a test reads which key was used with which values.
    private static string Echo(string key) => key.EndsWith("PagesCopies", StringComparison.Ordinal) ? key + " {0}|{1}" : key + " {0}";

    private void Print(string name) => File.WriteAllText(Path.Join(Printouts, name), "%PDF-");

    // A junction on Windows, which needs no privilege.
    private static async Task MakeFolderLink(string link, string target)
    {
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateSymbolicLink(link, target);
            return;
        }
        var info = new ProcessStartInfo("cmd.exe")
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
        };
        foreach (var argument in new[] { "/d", "/c", "mklink", "/J", link, target })
            info.ArgumentList.Add(argument);
        using var process = Process.Start(info)!;
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        if (process.ExitCode != 0)
            throw Xunit.Sdk.SkipException.ForSkip("mklink failed: " + await process.StandardError.ReadToEndAsync());
    }
}
