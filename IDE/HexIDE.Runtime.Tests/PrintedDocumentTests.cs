using System.Diagnostics;
using System.Runtime.InteropServices;
using HexIDE.IDE;
using HexIDE.Pdf;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.Printing;
using Microsoft.Win32.SafeHandles;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// Where a printed document is saved and under which name (#7107, the Printer design's decision 2). Slice 2a's
/// <c>KillDoc_discards_the_page_and_keeps_the_pixel_position</c> shows that <c>KillDoc</c> never reaches the output, so it
/// never reaches this folder either.
/// </summary>
public sealed partial class PrintedDocumentTests : IDisposable
{
    private static readonly DateTime At = new(2026, 12, 17, 9, 5, 3);
    private const string Payroll = "Payroll 2026-12-17 09-05-03.pdf";
    private static readonly PdfPage[] OnePage = [new PdfPage(595.32f, 841.92f, [])];
    private readonly string folder = Directory.CreateTempSubdirectory("hexide-printed-").FullName;
    private readonly string outside = Directory.CreateTempSubdirectory("hexide-outside-").FullName;

    public void Dispose()
    {
        foreach (var path in new[] { folder, outside })
            try { Directory.Delete(path, recursive: true); }
            catch (IOException) { }
    }

    [Theory]
    [InlineData("Payroll", "Payroll")]
    [InlineData(@"..\..\Windows\System32\evil", "WindowsSystem32evil")]
    [InlineData("../../etc/passwd", "etcpasswd")]
    [InlineData(@"C:\temp\x", "Ctempx")]
    [InlineData("CON", "CON")]
    [InlineData("a/b:c*d?e\"f<g>h|i", "abcdefghi")]
    [InlineData("  example / title  ", "example  title")]
    [InlineData("tab\there\r\nnew", "tabherenew")]
    [InlineData("Été 2026 ünïcode", "t 2026 ncode")]
    [InlineData("x.y.pdf", "xypdf")]
    [InlineData("日本語", "Document")]
    [InlineData("", "Document")]
    [InlineData("   ", "Document")]
    [InlineData(null, "Document")]
    [InlineData("xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx", "xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx")]
    // Cut to 40, then trimmed: the 40th character is the space before "b".
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa b", "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public void A_title_reaches_the_name_only_through_the_allowlist(string? title, string stem)
    {
        var name = PrintedDocumentName.From(title, At);

        name.Should().Be($"{stem} 2026-12-17 09-05-03.pdf");
        PrintedDocumentName.Pattern().IsMatch(name).Should().BeTrue();
    }

    [Theory]
    [InlineData(2, "Payroll 2026-12-17 09-05-03 (2).pdf")]
    [InlineData(999, "Payroll 2026-12-17 09-05-03 (999).pdf")]
    public void A_numbered_name_still_matches_the_pattern(int number, string expected)
    {
        var name = PrintedDocumentName.Numbered(Payroll, number);

        name.Should().Be(expected);
        PrintedDocumentName.Pattern().IsMatch(name).Should().BeTrue();
    }

    [Theory]
    [InlineData("~hexide-print-0123456789abcdef0123456789abcdef.tmp")]
    [InlineData("Payroll 2026-12-17 09-05-03.pdf.lnk")]
    [InlineData(@"..\Payroll 2026-12-17 09-05-03.pdf")]
    [InlineData("Payroll 2026-12-17 09-05-03 (1000).pdf")]
    [InlineData("Payroll 2026-12-17 09-05-03.pdf\n")]
    public void The_pattern_refuses_anything_the_writer_never_makes(string name) =>
        PrintedDocumentName.Pattern().IsMatch(name).Should().BeFalse();

    [Fact]
    public void A_document_is_saved_under_its_name_and_nothing_else_is_left()
    {
        var printed = new List<string>();

        Output(printed).Deliver("Payroll", OnePage);

        Entries().Should().Equal(Payroll);
        File.ReadAllBytes(Path.Combine(folder, Payroll)).Take(5).Should().Equal("%PDF-"u8.ToArray());
        printed.Should().Equal(Payroll);
    }

    [Fact]
    public void A_saved_document_is_reported_with_its_name_pages_and_copies()
    {
        var reports = new List<PrintedDocumentReport>();
        var output = new FolderPrinterOutput(folder, reports.Add) { Now = () => At };

        output.Deliver("Payroll", [OnePage[0], OnePage[0]], copies: 3);

        reports.Should().Equal(new PrintedDocumentReport(Payroll, 2, 3));
    }

    [Fact]
    public void A_name_taken_by_a_file_gets_a_number_and_the_file_is_untouched()
    {
        File.WriteAllText(Path.Combine(folder, Payroll), "theirs");

        Output().Deliver("Payroll", OnePage);

        File.ReadAllText(Path.Combine(folder, Payroll)).Should().Be("theirs");
        Entries().Should().BeEquivalentTo(Payroll, "Payroll 2026-12-17 09-05-03 (2).pdf");
    }

    [Fact]
    public void A_name_taken_by_a_link_is_never_followed()
    {
        var target = Path.Combine(outside, "target.pdf");
        File.WriteAllText(target, "theirs");
        var link = Path.Combine(folder, Payroll);
        MakeFileLink(link, target);

        Output().Deliver("Payroll", OnePage);

        File.ReadAllText(target).Should().Be("theirs");
        new FileInfo(link).LinkTarget.Should().Be(target);
        Entries().Should().BeEquivalentTo(Payroll, "Payroll 2026-12-17 09-05-03 (2).pdf");
    }

    [Fact]
    public void A_name_taken_by_a_dangling_link_is_never_followed()
    {
        var target = Path.Combine(outside, "absent.pdf");
        MakeFileLink(Path.Combine(folder, Payroll), target);

        Output().Deliver("Payroll", OnePage);

        File.Exists(target).Should().BeFalse();
        Entries().Should().BeEquivalentTo(Payroll, "Payroll 2026-12-17 09-05-03 (2).pdf");
    }

    [Fact]
    public void Past_999_taken_names_the_document_is_refused_and_nothing_is_left()
    {
        var tried = new List<string>();
        var output = new FolderPrinterOutput(folder) { Now = () => At, Move = (_, to) => { tried.Add(to); return false; } };

        var deliver = () => output.Deliver("Payroll", OnePage);

        deliver.Should().Throw<VBRunTimeException>().WithMessage("*482*(999)*");
        tried.Should().HaveCount(999);
        Path.GetFileName(tried[^1]).Should().Be("Payroll 2026-12-17 09-05-03 (999).pdf");
        Entries().Should().BeEmpty();
    }

    // A program can trap 482 and keep what it has. Anything else ended it (#8551).
    [Fact]
    public void A_document_that_can_t_be_written_is_a_printer_error()
    {
        var output = new FolderPrinterOutput(Path.Combine(folder, "not made")) { Now = () => At };

        var deliver = () => output.Deliver("Payroll", OnePage);

        deliver.Should().Throw<VBRunTimeException>().Which.Error.Should().Be(VBStandardError.PrinterError);
    }

    [Fact]
    public void A_printouts_folder_that_can_t_be_made_is_a_printer_error()
    {
        File.WriteAllText(Path.Combine(folder, "Printouts"), "a file of that name");

        var resolve = () => PrintedDocumentsFolder.Default(folder);

        resolve.Should().Throw<VBRunTimeException>().Which.Error.Should().Be(VBStandardError.PrinterError);
    }

    [Fact]
    public void A_filesystem_with_no_rename_that_refuses_to_replace_refuses_the_document()
    {
        var output = new FolderPrinterOutput(folder)
        {
            Now = () => At, Move = (_, to) => throw new NoReplaceRenameUnavailableException(to),
        };

        var deliver = () => output.Deliver("Payroll", OnePage);

        deliver.Should().Throw<VBRunTimeException>().WithMessage("*482*can't rename without replacing*");
        Entries().Should().BeEmpty();
    }

    [Fact]
    public void The_rename_gives_a_free_name()
    {
        var source = Path.Combine(folder, "a.tmp");
        File.WriteAllText(source, "mine");

        NoReplaceRename.TryMove(source, Path.Combine(folder, "b.pdf")).Should().BeTrue();

        File.Exists(source).Should().BeFalse();
        File.ReadAllText(Path.Combine(folder, "b.pdf")).Should().Be("mine");
    }

    [Fact]
    public void The_rename_never_replaces_a_file()
    {
        var source = Path.Combine(folder, "a.tmp");
        File.WriteAllText(source, "mine");
        File.WriteAllText(Path.Combine(folder, "b.pdf"), "theirs");

        NoReplaceRename.TryMove(source, Path.Combine(folder, "b.pdf")).Should().BeFalse();

        File.ReadAllText(source).Should().Be("mine");
        File.ReadAllText(Path.Combine(folder, "b.pdf")).Should().Be("theirs");
    }

    [Fact]
    public void The_rename_never_replaces_or_follows_a_link()
    {
        var source = Path.Combine(folder, "a.tmp");
        File.WriteAllText(source, "mine");
        var target = Path.Combine(outside, "target.pdf");
        File.WriteAllText(target, "theirs");
        var link = Path.Combine(folder, "b.pdf");
        MakeFileLink(link, target);

        NoReplaceRename.TryMove(source, link).Should().BeFalse();

        File.ReadAllText(source).Should().Be("mine");
        File.ReadAllText(target).Should().Be("theirs");
        new FileInfo(link).LinkTarget.Should().Be(target);
    }

    [Fact]
    public void The_default_folder_is_Printouts_in_the_documents_folder_made_on_first_use()
    {
        var made = PrintedDocumentsFolder.Default(folder);

        made.Should().Be(Path.Combine(folder, "Printouts"));
        Directory.Exists(made).Should().BeTrue();
        PrintedDocumentsFolder.Default(folder).Should().Be(made);
    }

    [Fact]
    public async Task A_default_folder_that_is_a_link_is_refused()
    {
        await MakeFolderLink(Path.Combine(folder, "Printouts"), outside);

        var resolve = () => PrintedDocumentsFolder.Default(folder);

        resolve.Should().Throw<VBRunTimeException>().WithMessage("*482*'Printouts'*is a link*");
        Directory.GetFileSystemEntries(outside).Should().BeEmpty();
    }

    [Fact]
    public async Task A_default_folder_that_is_a_dangling_link_is_refused()
    {
        var absent = Path.Combine(outside, "absent");
        await MakeFolderLink(Path.Combine(folder, "Printouts"), absent);

        var resolve = () => PrintedDocumentsFolder.Default(folder);

        resolve.Should().Throw<VBRunTimeException>().WithMessage("*482*'Printouts'*is a link*");
        Directory.Exists(absent).Should().BeFalse();
    }

    [WindowsOnlyFact]
    public void A_default_folder_that_is_a_cloud_placeholder_is_used()
    {
        // OneDrive makes a folder it syncs a cloud placeholder: a reparse point whose tag, IO_REPARSE_TAG_CLOUD, isn't a name
        // surrogate. It holds the folder's own content, so it isn't a link (HexIDE.IO.Links).
        var printouts = Path.Combine(folder, "Printouts");
        Directory.CreateDirectory(printouts);
        MarkAsCloudPlaceholder(printouts);
        File.GetAttributes(printouts).Should().HaveFlag(FileAttributes.ReparsePoint);

        PrintedDocumentsFolder.Default(folder).Should().Be(printouts);
    }

    private FolderPrinterOutput Output(List<string>? printed = null) =>
        new(folder, report => printed?.Add(report.Name)) { Now = () => At };

    private string?[] Entries() => Directory.GetFileSystemEntries(folder).Select(Path.GetFileName).ToArray();

    private static void MakeFileLink(string link, string target)
    {
        try { File.CreateSymbolicLink(link, target); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            throw Xunit.Sdk.SkipException.ForSkip("Cannot create a file symbolic link: " + ex.Message);
        }
    }

    // Gives an empty folder IO_REPARSE_TAG_CLOUD (0x9000001A) with FSCTL_SET_REPARSE_POINT, as the Cloud Files filter does
    // to a folder OneDrive syncs. Measured 2026-12-17 on Windows Server 2025, elevated: the folder then reads as a
    // directory and a reparse point, and files can still be written in it.
    private static void MarkAsCloudPlaceholder(string path)
    {
        using var entry = CreateFile(path, 0x40000000 /* GENERIC_WRITE */, 7 /* share all */, IntPtr.Zero, 3 /* OPEN_EXISTING */,
            0x02000000 | 0x00200000 /* backup semantics, open the reparse point */, IntPtr.Zero);
        if (entry.IsInvalid)
            throw Xunit.Sdk.SkipException.ForSkip("Cannot open the folder to mark it: " + Marshal.GetLastPInvokeError());
        // REPARSE_DATA_BUFFER: the tag, the data's length (8, zeros) and a reserved field.
        var buffer = new byte[16];
        BitConverter.GetBytes(0x9000001Au).CopyTo(buffer, 0);
        BitConverter.GetBytes((ushort)8).CopyTo(buffer, 4);
        if (!DeviceIoControl(entry, 0x000900A4 /* FSCTL_SET_REPARSE_POINT */, buffer, buffer.Length, IntPtr.Zero, 0, out _,
                IntPtr.Zero))
            throw Xunit.Sdk.SkipException.ForSkip("Cannot mark a folder as a cloud placeholder: error "
                + Marshal.GetLastPInvokeError());
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security, uint disposition,
        uint flags, IntPtr template);

    [LibraryImport("kernel32.dll", EntryPoint = "DeviceIoControl", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeviceIoControl(SafeFileHandle device, uint code, byte[] input, int inputLength, IntPtr output,
        int outputLength, out int returned, IntPtr overlapped);

    // A junction on Windows, which needs no privilege, as ArchiveProjectBrowsingTests makes one.
    private static async Task MakeFolderLink(string link, string target)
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
