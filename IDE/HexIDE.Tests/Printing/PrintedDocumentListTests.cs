using System.Diagnostics;
using System.Runtime.InteropServices;
using HexIDE.IO;
using HexIDE.Printing;

namespace HexIDE.Tests.Printing;

/// <summary>
/// The IDE's check of a document an engine says it printed (#7107, the Printer design's decision 3). The engine sends a
/// name and nothing else; the IDE takes it only for a regular file with one link in the folder it pinned at the run's
/// start, opened without following a link, and hands the handler only the path it rebuilt.
/// </summary>
public sealed class PrintedDocumentListTests : IDisposable
{
    private const string Payroll = "Payroll 2026-12-17 09-05-03.pdf";
    private readonly string root = Directory.CreateTempSubdirectory("hexide-printed-").FullName;
    private readonly List<string> logged = [];
    private readonly List<ProcessStartInfo> started = [];
    private readonly List<string> selected = [];
    private PrintedDocumentList? list;

    private string Folder => Path.Combine(root, "Printouts");

    public void Dispose()
    {
        list?.Dispose();
        try { Directory.Delete(root, recursive: true); }
        catch (IOException) { }
    }

    [Fact]
    public void A_regular_file_with_a_printed_name_is_listed_under_the_rebuilt_path()
    {
        var documents = List();
        Printed();

        var document = documents.Accept(Payroll);

        document.Should().NotBeNull();
        document!.FullPath.Should().Be(Path.Join(Path.GetFullPath(Folder), Payroll));
        documents.Documents.Should().Equal(document);
        logged.Should().BeEmpty();
    }

    [Theory]
    [InlineData("Payroll 2026-12-17 09-05-03.txt")]
    [InlineData("Payroll 2026-12-17 09-05-03.pdf\n")]
    [InlineData("Payroll 2026-12-17 09-05-03.pdf.lnk")]
    [InlineData("sub/Payroll 2026-12-17 09-05-03.pdf")]
    [InlineData(@"sub\Payroll 2026-12-17 09-05-03.pdf")]
    [InlineData("../Payroll 2026-12-17 09-05-03.pdf")]
    [InlineData("~hexide-print-0123456789abcdef0123456789abcdef.tmp")]
    [InlineData("Payroll 2026-12-17 09-05-03 (1000).pdf")]
    [InlineData("Payroll 2026-12-17 09-05-03.pdf:stream")]
    [InlineData("Pay\0roll 2026-12-17 09-05-03.pdf")]
    [InlineData("")]
    [InlineData(null)]
    public void A_name_the_printer_never_makes_is_ignored_and_logged(string? name)
    {
        var documents = List();
        Directory.CreateDirectory(Path.Combine(Folder, "sub"));
        Printed();
        Printed(Path.Combine("sub", Payroll));
        Directory.CreateDirectory(Path.Combine(root, "x"));
        File.WriteAllText(Path.Combine(root, Payroll), "outside");
        if (name is not null && name.IndexOfAny(['\0', '\n', ':', '/', '\\']) < 0 && name.Length > 0)
            Printed(name);

        documents.Accept(name).Should().BeNull();

        documents.Documents.Should().BeEmpty();
        logged.Should().ContainSingle().Which.Should().Contain("not a name the printer makes");
    }

    [Fact]
    public void An_ignored_name_is_logged_escaped_and_cut()
    {
        var documents = List();
        var name = "evil\r\n[ERR] a forged log line \"quoted\" \\ é" + new string('x', 200);

        documents.Accept(name);

        var line = logged.Should().ContainSingle().Which;
        line.Should().NotContain("\r").And.NotContain("\n").And.NotContain("é").And.NotContain(new string('x', 100));
        line.Should().Contain(@"evil\u000d\u000a[ERR] a forged log line \""quoted\"" \\ \u00e9").And.Contain("(cut from 242 characters)");
    }

    [Fact]
    public void A_name_with_no_file_is_ignored()
    {
        var documents = List();

        documents.Accept(Payroll).Should().BeNull();

        logged.Should().ContainSingle().Which.Should().Contain(Payroll);
    }

    [Fact]
    public void A_link_with_a_printed_name_is_ignored_and_never_followed()
    {
        var documents = List();
        var target = Path.Combine(root, "target.pdf");
        File.WriteAllText(target, "theirs");
        MakeFileLink(Path.Combine(Folder, Payroll), target);

        documents.Accept(Payroll).Should().BeNull();

        logged.Should().ContainSingle().Which.Should().Contain("link");
        File.ReadAllText(target).Should().Be("theirs");
    }

    [Fact]
    public void A_link_to_a_file_in_the_same_folder_is_ignored_too()
    {
        var documents = List();
        Printed("Other 2026-12-17 09-05-03.pdf");
        MakeFileLink(Path.Combine(Folder, Payroll), Path.Combine(Folder, "Other 2026-12-17 09-05-03.pdf"));

        documents.Accept(Payroll).Should().BeNull();

        logged.Should().ContainSingle().Which.Should().Contain("link");
    }

    [Fact]
    public void A_dangling_link_with_a_printed_name_is_ignored()
    {
        var documents = List();
        MakeFileLink(Path.Combine(Folder, Payroll), Path.Combine(root, "absent.pdf"));

        documents.Accept(Payroll).Should().BeNull();

        logged.Should().ContainSingle().Which.Should().Contain("link");
        File.Exists(Path.Combine(root, "absent.pdf")).Should().BeFalse();
    }

    [Fact]
    public async Task A_hard_link_with_a_printed_name_is_ignored()
    {
        var documents = List();
        var target = Path.Combine(root, "target.pdf");
        File.WriteAllText(target, "theirs");
        await MakeHardLink(Path.Combine(Folder, Payroll), target);

        documents.Accept(Payroll).Should().BeNull();

        logged.Should().ContainSingle().Which.Should().Contain("2 links");
    }

    [Fact]
    public void A_folder_with_a_printed_name_is_ignored()
    {
        var documents = List();
        Directory.CreateDirectory(Path.Combine(Folder, Payroll));

        documents.Accept(Payroll).Should().BeNull();

        logged.Should().ContainSingle().Which.Should().ContainAny("it's a folder", "isn't a regular file");
    }

    [Fact]
    public async Task A_FIFO_with_a_printed_name_is_ignored_without_blocking()
    {
        if (OperatingSystem.IsWindows())
            throw Xunit.Sdk.SkipException.ForSkip("Windows has no FIFOs in the filesystem.");
        var documents = List();
        await Run("mkfifo", Path.Combine(Folder, Payroll));

        var accept = Task.Run(() => documents.Accept(Payroll));

        (await accept.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken)).Should().BeNull();
        logged.Should().ContainSingle().Which.Should().Contain("regular file");
    }

    [Fact]
    public void A_name_already_listed_is_ignored()
    {
        var documents = List();
        Printed();
        var first = documents.Accept(Payroll)!;

        documents.Accept(Payroll).Should().BeNull();

        documents.Documents.Should().Equal(first);
    }

    [Fact]
    public void Past_1000_documents_later_ones_are_counted_and_logged()
    {
        var documents = List();
        var names = Enumerable.Range(0, PrintedDocumentList.MostListed + 2)
            .Select(i => $"Doc 2026-12-17 {i / 3600:00}-{i / 60 % 60:00}-{i % 60:00}.pdf").ToArray();
        foreach (var name in names)
            Printed(name);

        foreach (var name in names)
            documents.Accept(name);

        documents.Documents.Should().HaveCount(PrintedDocumentList.MostListed);
        documents.Unlisted.Should().Be(2);
        logged.Should().HaveCount(2).And.OnlyContain(line => line.Contains("already lists 1000"));
    }

    [WindowsOnlyFact]
    public void On_Windows_a_listed_file_can_be_read_but_not_written_renamed_or_deleted_until_dismissed()
    {
        var documents = List();
        var path = Printed();
        var document = documents.Accept(Payroll)!;

        File.ReadAllText(path).Should().Be("%PDF-");
        ((Action)(() => File.OpenWrite(path).Dispose())).Should().Throw<IOException>();
        ((Action)(() => File.Move(path, path + ".moved"))).Should().Throw<IOException>();
        ((Action)(() => File.Delete(path))).Should().Throw<IOException>();

        documents.Dismiss(document);

        File.Delete(path);
        File.Exists(path).Should().BeFalse();
        documents.Documents.Should().BeEmpty();
    }

    [WindowsOnlyFact]
    public void On_Windows_the_held_folder_cant_be_renamed_but_documents_are_still_written_in_it()
    {
        var documents = List();
        var temporary = Path.Combine(Folder, "~hexide-print-0123456789abcdef0123456789abcdef.tmp");

        // Before any document is listed, so it's the folder's own handle that refuses, not a held file inside it.
        ((Action)(() => Directory.Move(Folder, Folder + "-moved"))).Should().Throw<IOException>();
        File.WriteAllText(temporary, "%PDF-");
        File.Move(temporary, Path.Combine(Folder, Payroll));

        documents.Accept(Payroll).Should().NotBeNull();
        documents.Dispose();
        Directory.Move(Folder, Folder + "-moved");
    }

    [Fact]
    public async Task A_link_above_a_chosen_folder_retargeted_mid_run_doesnt_let_another_folder_stand_in()
    {
        var real = Path.Combine(root, "real");
        var fake = Path.Combine(root, "fake");
        var link = Path.Combine(root, "link");
        Directory.CreateDirectory(Path.Combine(real, "docs"));
        Directory.CreateDirectory(Path.Combine(fake, "docs"));
        File.WriteAllText(Path.Combine(real, "docs", Payroll), "%PDF-");
        File.WriteAllText(Path.Combine(fake, "docs", "Other 2026-12-17 09-05-03.pdf"), "theirs");
        await MakeFolderLink(link, real);
        list = new PrintedDocumentList(PinnedFolder.Pin(Path.Combine(link, "docs"), refuseLink: false), logged.Add)
        {
            Start = Record, ShowSelected = RecordSelected,
        };
        list.Accept(Payroll).Should().NotBeNull();

        // A junction or link is replaced, not renamed: nothing the held folder's handle refuses.
        if (OperatingSystem.IsWindows())
            Directory.Delete(link);
        else
            File.Delete(link);
        await MakeFolderLink(link, fake);

        list.Accept("Other 2026-12-17 09-05-03.pdf").Should().BeNull();
        logged.Should().ContainSingle().Which.Should().ContainAny("isn't in the printed-documents folder held",
            "no such file in the printed-documents folder");
    }

    [Fact]
    public void A_file_swapped_after_it_was_listed_is_neither_opened_nor_shown()
    {
        if (OperatingSystem.IsWindows())
            throw Xunit.Sdk.SkipException.ForSkip("On Windows the held handle stops the swap; the test above shows that.");
        var documents = List();
        var path = Printed();
        var document = documents.Accept(Payroll)!;
        var swap = Path.Combine(Folder, "swap");
        File.WriteAllText(swap, "theirs");

        File.Move(swap, path, overwrite: true);

        documents.Open(document).Should().BeFalse();
        documents.ShowInFolder(document).Should().BeFalse();
        started.Should().BeEmpty();
        selected.Should().BeEmpty();
        logged.Should().HaveCount(2).And.OnlyContain(line => line.Contains("replaced"));
    }

    [Fact]
    public void A_file_deleted_after_it_was_listed_isnt_opened()
    {
        if (OperatingSystem.IsWindows())
            throw Xunit.Sdk.SkipException.ForSkip("On Windows the held handle stops the delete; the test above shows that.");
        var documents = List();
        var path = Printed();
        var document = documents.Accept(Payroll)!;

        File.Delete(path);

        documents.Open(document).Should().BeFalse();
        started.Should().BeEmpty();
    }

    [Fact]
    public void A_folder_swapped_for_a_link_mid_run_is_caught_at_Open()
    {
        if (OperatingSystem.IsWindows())
            throw Xunit.Sdk.SkipException.ForSkip("On Windows the held folder can't be renamed; the test above shows that.");
        var documents = List();
        Printed();
        var document = documents.Accept(Payroll)!;
        var decoy = Path.Combine(root, "decoy");
        Directory.CreateDirectory(decoy);
        File.WriteAllText(Path.Combine(decoy, Payroll), "theirs");

        Directory.Move(Folder, Folder + "-moved");
        Directory.CreateSymbolicLink(Folder, decoy);

        documents.Open(document).Should().BeFalse();
        started.Should().BeEmpty();
        logged.Should().ContainSingle().Which.Should().Contain("no longer leads to the folder held");
    }

    [WindowsOnlyFact]
    public void On_Windows_a_folder_above_the_held_folder_cant_be_renamed()
    {
        var parent = Path.Combine(root, "parent");
        list = new PrintedDocumentList(PinnedFolder.Pin(Path.Combine(parent, "Printouts"), refuseLink: true), logged.Add);

        ((Action)(() => Directory.Move(parent, parent + "-moved"))).Should().Throw<IOException>();
    }

    [Fact]
    public void A_folder_renamed_above_the_held_folder_doesnt_let_another_folder_stand_in()
    {
        if (OperatingSystem.IsWindows())
            throw Xunit.Sdk.SkipException.ForSkip("On Windows the folder above can't be renamed; the test above shows that.");
        var parent = Path.Combine(root, "parent");
        var folder = Path.Combine(parent, "Printouts");
        list = new PrintedDocumentList(PinnedFolder.Pin(folder, refuseLink: true), logged.Add) { Start = Record };
        File.WriteAllText(Path.Combine(folder, Payroll), "%PDF-");
        var document = list.Accept(Payroll)!;

        Directory.Move(parent, parent + "-moved");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "Other 2026-12-17 09-05-03.pdf"), "theirs");

        list.Accept("Other 2026-12-17 09-05-03.pdf").Should().BeNull();
        list.Open(document).Should().BeFalse();
        started.Should().BeEmpty();
        logged.Last().Should().Contain("no longer leads to the folder held");
    }

    [Fact]
    public void Open_and_Show_in_folder_hand_the_handler_only_the_rebuilt_path()
    {
        var documents = List();
        Printed();
        var document = documents.Accept(Payroll)!;

        documents.Open(document).Should().BeTrue();
        documents.ShowInFolder(document).Should().BeTrue();

        var expected = DocumentLauncher.StartInfo(document.FullPath, show: false, DocumentLauncher.Current)!;
        var open = started.First();
        open.FileName.Should().Be(expected.FileName);
        open.ArgumentList.Should().Equal(expected.ArgumentList);
        open.Arguments.Should().BeEmpty();
        if (OperatingSystem.IsWindows())
            selected.Should().Equal(document.FullPath);
        else
            started.Should().HaveCount(2);
    }

    public static TheoryData<string, bool, string, string[], bool> Launches
    {
        get
        {
            var path = Path.Combine(Path.GetTempPath(), "-x Printouts", Payroll);
            var folder = Path.GetDirectoryName(path)!;
            return new()
            {
                { "Windows", false, path, [], true },
                { "MacOS", false, "/usr/bin/open", [path], false },
                { "MacOS", true, "/usr/bin/open", ["-R", path], false },
                { "Linux", false, DocumentLauncher.XdgOpen(), [path], false },
                { "Linux", true, DocumentLauncher.XdgOpen(), [folder], false },
            };
        }
    }

    [Theory]
    [MemberData(nameof(Launches))]
    public void Each_platform_starts_its_handler_with_the_path_as_one_argument(string platform, bool show,
        string fileName, string[] arguments, bool shellExecute)
    {
        var path = Path.Combine(Path.GetTempPath(), "-x Printouts", Payroll);

        var info = DocumentLauncher.StartInfo(path, show, Enum.Parse<DocumentLauncher.Platform>(platform))!;

        info.FileName.Should().Be(fileName);
        info.ArgumentList.Should().Equal(arguments);
        info.Arguments.Should().BeEmpty();
        info.UseShellExecute.Should().Be(shellExecute);
    }

    [Fact]
    public void Xdg_open_is_found_only_in_an_absolute_folder_on_PATH()
    {
        if (OperatingSystem.IsWindows())
            throw Xunit.Sdk.SkipException.ForSkip("PATH separates folders with : only off Windows, where xdg-open runs.");
        var planted = Path.Combine(root, "planted");
        var installed = Path.Combine(root, "installed");
        Directory.CreateDirectory(planted);
        Directory.CreateDirectory(installed);
        File.WriteAllText(Path.Combine(planted, "xdg-open"), "");
        File.WriteAllText(Path.Combine(installed, "xdg-open"), "");
        var relative = Path.GetRelativePath(Directory.GetCurrentDirectory(), planted);

        DocumentLauncher.XdgOpen($"{relative}:.:{installed}").Should().Be(Path.Join(installed, "xdg-open"));
        DocumentLauncher.XdgOpen($"{relative}:.").Should().Be("/usr/bin/xdg-open");
    }

    [WindowsOnlyFact]
    public void One_file_reported_under_two_spellings_is_listed_once()
    {
        var documents = List();
        Printed();
        documents.Accept(Payroll);

        documents.Accept("payroll 2026-12-17 09-05-03.pdf").Should().BeNull();

        documents.Documents.Should().ContainSingle().Which.Name.Should().Be(Payroll);
        logged.Should().BeEmpty();
    }

    [Fact]
    public void Showing_a_file_on_Windows_selects_it_rather_than_starting_a_process() =>
        DocumentLauncher.StartInfo(Path.Combine(root, Payroll), show: true, DocumentLauncher.Platform.Windows).Should().BeNull();

    [Fact]
    public void A_dismissed_document_is_neither_listed_nor_opened()
    {
        var documents = List();
        Printed();
        var document = documents.Accept(Payroll)!;

        documents.Dismiss(document);

        documents.Documents.Should().BeEmpty();
        documents.Open(document).Should().BeFalse();
        started.Should().BeEmpty();
    }

    [Fact]
    public void The_default_folder_is_made_on_first_use()
    {
        using var folder = PinnedFolder.Pin(Folder, refuseLink: true);

        Directory.Exists(Folder).Should().BeTrue();
        folder.FullPath.Should().Be(Path.GetFullPath(Folder));
    }

    [Fact]
    public async Task A_default_folder_that_is_a_link_is_refused()
    {
        var outside = Path.Combine(root, "outside");
        Directory.CreateDirectory(outside);
        await MakeFolderLink(Folder, outside);

        var pin = () => PinnedFolder.Pin(Folder, refuseLink: true);

        pin.Should().Throw<PrintedDocumentsFolderException>().WithMessage("*is a link*");
    }

    [Fact]
    public async Task A_folder_the_person_chose_is_used_as_they_chose_it_even_as_a_link()
    {
        var outside = Path.Combine(root, "outside");
        Directory.CreateDirectory(outside);
        await MakeFolderLink(Folder, outside);
        File.WriteAllText(Path.Combine(outside, Payroll), "%PDF-");
        list = new PrintedDocumentList(PinnedFolder.Pin(Folder, refuseLink: false), logged.Add) { Start = Record };

        list.Accept(Payroll).Should().NotBeNull();
    }

    [WindowsOnlyFact]
    public void On_Windows_only_a_name_surrogate_reparse_point_is_a_link()
    {
        // An App Execution Alias is a reparse point whose tag (0x8000001B) isn't a name surrogate, as a cloud placeholder's
        // isn't: the entry itself, not a link.
        var aliases = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft",
            "WindowsApps");
        var alias = Directory.Exists(aliases)
            ? Directory.EnumerateFiles(aliases, "*.exe").FirstOrDefault(file =>
                File.GetAttributes(file).HasFlag(FileAttributes.ReparsePoint))
            : null;
        if (alias is null)
            throw Xunit.Sdk.SkipException.ForSkip("No App Execution Alias to read a reparse point that isn't a link from.");
        var file = Path.Combine(root, "file.pdf");
        File.WriteAllText(file, "%PDF-");
        MakeFileLink(Path.Combine(root, "link.pdf"), file);

        Links.IsLink(alias).Should().BeFalse();
        Links.IsLink(file).Should().BeFalse();
        Links.IsLink(Path.Combine(root, "link.pdf")).Should().BeTrue();
        Links.IsLink(Path.Combine(root, "absent.pdf")).Should().BeFalse();
    }

    [Fact]
    public async Task A_junction_or_folder_link_is_a_link()
    {
        var outside = Path.Combine(root, "outside");
        Directory.CreateDirectory(outside);
        await MakeFolderLink(Folder, outside);

        Links.IsLink(Folder).Should().BeTrue();
        Links.IsLink(outside).Should().BeFalse();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task A_link_named_with_a_separator_at_its_end_is_still_a_link(int separators)
    {
        // Off Windows a name ending in a separator names what the link leads to, and reading it walks through the link
        // (#7189, measured), so the link is read by its name without one.
        var end = new string(Path.DirectorySeparatorChar, separators);
        var outside = Path.Combine(root, "outside");
        var elsewhere = Path.Combine(root, "elsewhere");
        Directory.CreateDirectory(outside);
        Directory.CreateDirectory(elsewhere);
        await MakeFolderLink(Folder, outside);
        var chosen = Path.Combine(root, "chosen");
        var atStart = PinnedFolder.Identify(chosen + end);
        await MakeFolderLink(chosen, elsewhere);

        Links.IsLink(Folder + end).Should().BeTrue();
        var pin = () => PinnedFolder.Pin(Folder + end, refuseLink: true);
        pin.Should().Throw<PrintedDocumentsFolderException>().WithMessage("*is a link*");
        var pinChosen = () => PinnedFolder.PinChosen(chosen + end, atStart);
        pinChosen.Should().Throw<PrintedDocumentsFolderException>().WithMessage("*is a link*");
    }

    [Fact]
    public void A_folder_chosen_in_Options_is_read_at_the_start_and_neither_made_nor_held()
    {
        var chosen = Path.Combine(root, "chosen");

        PinnedFolder.Identify(chosen).Should().BeNull();
        Directory.Exists(chosen).Should().BeFalse();
        Directory.CreateDirectory(chosen);
        var atStart = PinnedFolder.Identify(chosen);
        atStart.Should().NotBeNull();
        Directory.Move(chosen, chosen + "-renamed");
        Directory.Move(chosen + "-renamed", chosen);

        using var pinned = PinnedFolder.PinChosen(chosen, atStart);
        pinned.FullPath.Should().Be(Path.GetFullPath(chosen));
    }

    [Fact]
    public void A_folder_chosen_in_Options_and_replaced_before_the_first_EndDoc_is_refused()
    {
        var chosen = Path.Combine(root, "chosen");
        Directory.CreateDirectory(chosen);
        var atStart = PinnedFolder.Identify(chosen);

        Directory.Move(chosen, chosen + "-old");
        Directory.CreateDirectory(chosen);

        var pin = () => PinnedFolder.PinChosen(chosen, atStart);
        pin.Should().Throw<PrintedDocumentsFolderException>().WithMessage("*isn't the folder it was when the run started*");
    }

    [Fact]
    public async Task A_folder_chosen_in_Options_and_swapped_for_a_link_before_the_first_EndDoc_is_refused()
    {
        var chosen = Path.Combine(root, "chosen");
        var elsewhere = Path.Combine(root, "elsewhere");
        Directory.CreateDirectory(chosen);
        Directory.CreateDirectory(elsewhere);
        var atStart = PinnedFolder.Identify(chosen);

        Directory.Delete(chosen);
        await MakeFolderLink(chosen, elsewhere);

        var pin = () => PinnedFolder.PinChosen(chosen, atStart);
        pin.Should().Throw<PrintedDocumentsFolderException>().WithMessage("*isn't the folder it was when the run started*");
    }

    [Fact]
    public async Task A_folder_chosen_in_Options_that_was_a_link_at_the_start_is_used_as_chosen()
    {
        var chosen = Path.Combine(root, "chosen");
        var target = Path.Combine(root, "target");
        Directory.CreateDirectory(target);
        await MakeFolderLink(chosen, target);
        var atStart = PinnedFolder.Identify(chosen);

        using var pinned = PinnedFolder.PinChosen(chosen, atStart);

        pinned.FullPath.Should().Be(Path.GetFullPath(chosen));
    }

    [Fact]
    public async Task A_folder_chosen_in_Options_that_didnt_exist_at_the_start_mustnt_be_a_link_at_the_first_EndDoc()
    {
        var chosen = Path.Combine(root, "chosen");
        var elsewhere = Path.Combine(root, "elsewhere");
        Directory.CreateDirectory(elsewhere);
        var atStart = PinnedFolder.Identify(chosen);

        await MakeFolderLink(chosen, elsewhere);

        var pin = () => PinnedFolder.PinChosen(chosen, atStart);
        pin.Should().Throw<PrintedDocumentsFolderException>().WithMessage("*is a link*");
    }

    [Theory]
    [InlineData(true, false, Architecture.X64, 0x10000, 0x20000)]
    [InlineData(true, false, Architecture.Arm64, 0x4000, 0x8000)]
    [InlineData(false, true, Architecture.Arm64, 0x100000, 0x100)]
    [InlineData(false, true, Architecture.X64, 0x100000, 0x100)]
    public void The_open_flags_are_the_platform_headers_values(bool linux, bool macOS, Architecture architecture,
        int directory, int noFollow)
    {
        var flags = PinnedFolder.FlagsFor(linux, macOS, architecture);

        flags.Should().NotBeNull();
        flags!.Value.Directory.Should().Be(directory);
        flags.Value.NoFollow.Should().Be(noFollow);
    }

    [Theory]
    [InlineData(true, false, Architecture.RiscV64)]
    [InlineData(true, false, Architecture.Ppc64le)]
    [InlineData(true, false, Architecture.X86)]
    [InlineData(true, false, Architecture.Arm)]
    [InlineData(false, false, Architecture.X64)]
    public void A_platform_whose_open_flags_werent_read_holds_no_folder(bool linux, bool macOS, Architecture architecture) =>
        PinnedFolder.FlagsFor(linux, macOS, architecture).Should().BeNull();

    private PrintedDocumentList List() =>
        list = new PrintedDocumentList(PinnedFolder.Pin(Folder, refuseLink: true), logged.Add)
        {
            Start = Record, ShowSelected = RecordSelected,
        };

    private bool Record(ProcessStartInfo info)
    {
        started.Add(info);
        return true;
    }

    private bool RecordSelected(string path)
    {
        selected.Add(path);
        return true;
    }

    private string Printed(string name = Payroll)
    {
        var path = Path.Combine(Folder, name);
        File.WriteAllText(path, "%PDF-");
        return path;
    }

    private static void MakeFileLink(string link, string target)
    {
        try { File.CreateSymbolicLink(link, target); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            throw Xunit.Sdk.SkipException.ForSkip("Cannot create a file symbolic link: " + ex.Message);
        }
    }

    // A junction on Windows, which needs no privilege.
    private static async Task MakeFolderLink(string link, string target)
    {
        if (OperatingSystem.IsWindows())
            await Run("cmd.exe", "/d", "/c", "mklink", "/J", link, target);
        else
            Directory.CreateSymbolicLink(link, target);
    }

    private static Task MakeHardLink(string link, string target) => OperatingSystem.IsWindows()
        ? Run("cmd.exe", "/d", "/c", "mklink", "/H", link, target)
        : Run("ln", target, link);

    private static async Task Run(string program, params string[] arguments)
    {
        var info = new ProcessStartInfo(program)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
        };
        foreach (var argument in arguments)
            info.ArgumentList.Add(argument);
        using var process = Process.Start(info)!;
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        if (process.ExitCode != 0)
            throw Xunit.Sdk.SkipException.ForSkip($"{program} failed: " + await process.StandardError.ReadToEndAsync());
    }
}
