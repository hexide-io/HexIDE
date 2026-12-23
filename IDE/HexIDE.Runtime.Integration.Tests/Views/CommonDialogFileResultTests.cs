using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.IDE;
using System;
using System.IO;
using System.Threading.Tasks;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Integration.Tests.Views;

// VB6 SP6 native and p-code: oracle "In-box controls: the CommonDialog", dialog results (#1084).
// Refusals cite the remaining work in #4148, as requested there; their behavior is unchanged.
// These run on the headless session, like every test that builds a control. Built on one of xunit's own threads,
// a VBCommonDialog gave that thread a dispatcher of its own while the session was resetting the UI dispatcher for
// another test, and so took the UI thread; the session's setup then threw and the run hung (#2530).
public class CommonDialogFileResultTests
{
    private static VBCommonDialog Dialog(VbFileDialogAnswer? answer)
    {
        var host = Substitute.For<IBasicStandardLibrary>();
        host.ShowFileDialog(Arg.Any<VbFileDialogRequest>()).Returns(Task.FromResult(answer));
        return new VBCommonDialog(host);
    }

    private static Vb6Value Read(VBCommonDialog dialog, string name)
    {
        dialog.TryGetProperty(name, out var value).Should().BeTrue();
        return value;
    }

    // Measured on vb6.exe SP6, native and p-code (oracle "In-box controls: the CommonDialog", "ShowOpen and ShowSave").
    // The Save rows and several files are reasoned: it is the same Windows dialog.
    [AvaloniaTheory]
    [InlineData("ShowOpen", 0, false, true)]
    [InlineData("ShowSave", 0, false, true)]
    [InlineData("ShowOpen", 0x80200, true, true)]
    [InlineData("ShowOpen", 0x8, false, false)]
    [InlineData("ShowSave", 0x8, false, false)]
    public async Task An_accepted_dialog_moves_the_current_folder_to_the_files(string method, int flags, bool several, bool moves)
    {
        var root = Directory.CreateTempSubdirectory("hexide-dlg");
        try
        {
            var before = root.CreateSubdirectory("before").FullName;
            var picked = root.CreateSubdirectory("picked").FullName;
            var files = new VbFiles();
            files.ChangeDirectory(before);
            var dialog = Dialog(new VbFileDialogAnswer(Path.Combine(picked, "a.txt"), null,
                several ? [Path.Combine(picked, "b.txt")] : null));
            dialog.Files = files;
            dialog.TrySetProperty("Flags", new Vb6Value((long)flags));

            await dialog.CallAsync(method, []);

            files.CurDir().Should().Be(moves ? picked : before);
            files.FullPath("a.txt").Should().Be(Path.Combine(moves ? picked : before, "a.txt"));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [AvaloniaTheory]
    [InlineData("dlg")]
    [InlineData("many(1)")]   // an element loaded at run time
    public async Task A_program_writes_FileTitle_into_the_folder_picked(string dialog)
    {
        var root = Directory.CreateTempSubdirectory("hexide-dlg");
        try
        {
            using var run = new UserControlKeyTests.Run("", blocks: "Begin MSComDlg.CommonDialog dlg\nLeft = 0\nTop = 0\nEnd\n"
                + "Begin MSComDlg.CommonDialog many\nIndex = 0\nLeft = 0\nTop = 0\nEnd\n");
            run.Lib.FileAnswer = new VbFileDialogAnswer(Path.Combine(root.FullName, "out.txt"), null);
            await run.Code($"""
                Load many(1)
                {dialog}.ShowSave
                Open {dialog}.FileTitle For Output As #1
                Print #1, "written"
                Close #1
                """);
            File.ReadAllText(Path.Combine(root.FullName, "out.txt")).TrimEnd().Should().Be("written");
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task A_cancelled_dialog_or_a_missing_folder_leaves_the_current_folder()
    {
        var root = Directory.CreateTempSubdirectory("hexide-dlg");
        try
        {
            var files = new VbFiles();
            files.ChangeDirectory(root.FullName);
            foreach (var answer in new[] { null, new VbFileDialogAnswer(Path.Combine(root.FullName, "gone", "a.txt"), null) })
            {
                var dialog = Dialog(answer);
                dialog.Files = files;
                await dialog.CallAsync("ShowOpen", []);
                files.CurDir().Should().Be(root.FullName);
            }
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    // The same page, "The filters". One filter with FilterIndex left alone is the `Odd|` row.
    [AvaloniaTheory]
    [InlineData("", 1, 0)]
    [InlineData("Odd|", 0, 1)]
    [InlineData("Text (*.txt)|*.txt", 0, 1)]
    [InlineData("Text (*.txt)|*.txt", 5, 1)]
    public async Task FilterIndex_comes_back_as_the_filter_in_use(string filter, int before, int after)
    {
        var dialog = Dialog(new VbFileDialogAnswer(@"C:\hexoracle-cdfiles\a.txt", null));
        dialog.TrySetProperty("Filter", new Vb6Value(filter));
        dialog.TrySetProperty("FilterIndex", new Vb6Value((long)before));
        await dialog.CallAsync("ShowOpen", []);
        Read(dialog, "FilterIndex").Should().Be(new Vb6Value(after));
    }

    [AvaloniaTheory]
    [InlineData(0x80200, "C:\\hexoracle-cdfiles\0a.txt\0b.txt")]
    [InlineData(0x200, @"C:\hexoracle-cdfiles\ a.txt b.txt")]
    public async Task Multiple_picks_use_the_measured_separator_and_folder_suffix(int flags, string expected)
    {
        var host = Substitute.For<IBasicStandardLibrary>();
        host.ShowFileDialog(Arg.Any<VbFileDialogRequest>()).Returns(Task.FromResult<VbFileDialogAnswer?>(
            new VbFileDialogAnswer(@"C:\hexoracle-cdfiles\a.txt", null, [@"C:\hexoracle-cdfiles\b.txt"])));
        var dialog = new VBCommonDialog(host);
        dialog.TrySetProperty("Flags", new Vb6Value((long)flags));
        await dialog.CallAsync("ShowOpen", []);
        Read(dialog, "FileName").Should().Be(new Vb6Value(expected));
        Read(dialog, "FileTitle").Should().Be(new Vb6Value(""));
        await host.Received(1).ShowFileDialog(Arg.Is<VbFileDialogRequest>(r =>
            r.AllowMultiple && VbFileDialogOptions.Open(r, null).AllowMultiple));
    }

    [AvaloniaTheory]
    [InlineData(@"C:\other\b.txt", 0x80200)]
    [InlineData(@"C:\hexoracle-cdfiles\long name.txt", 0x200)]
    public async Task Unmeasured_multiple_pick_shapes_are_refused(string second, int flags)
    {
        var dialog = Dialog(new VbFileDialogAnswer(@"C:\hexoracle-cdfiles\a.txt", null, [second]));
        dialog.TrySetProperty("Flags", new Vb6Value((long)flags));
        Func<Task> show = async () => await dialog.CallAsync("ShowOpen", []);
        await show.Should().ThrowAsync<NotImplementedException>().WithMessage("*multi-select* (#4148)");
        Read(dialog, "FileName").Should().Be(new Vb6Value(""));
    }

    [AvaloniaFact]
    public async Task Explorer_multiselect_with_one_pick_keeps_plain_path_title_and_flags()
    {
        var dialog = Dialog(new VbFileDialogAnswer(@"C:\hexoracle-cdfiles\a.txt", null));
        dialog.TrySetProperty("Flags", new Vb6Value(0x80200L));
        await dialog.CallAsync("ShowOpen", []);
        Read(dialog, "FileName").Should().Be(new Vb6Value(@"C:\hexoracle-cdfiles\a.txt"));
        Read(dialog, "FileTitle").Should().Be(new Vb6Value("a.txt"));
        Read(dialog, "Flags").Should().Be(new Vb6Value(0x80600L));
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cancel_writes_implied_flags_before_returning_or_raising(bool cancelError)
    {
        var dialog = Dialog(null);
        dialog.TrySetProperty("Flags", new Vb6Value(0x1000L));
        dialog.TrySetProperty("FileName", new Vb6Value("keep.txt"));
        dialog.TrySetProperty("CancelError", new Vb6Value(cancelError));
        Func<Task> show = async () => await dialog.CallAsync("ShowOpen", []);
        if (cancelError)
            (await show.Should().ThrowAsync<VBRunTimeException>()).Which.Error.ErrNo.Should().Be(32755);
        else
            await show();
        Read(dialog, "Flags").Should().Be(new Vb6Value(0x1800L));
        Read(dialog, "FileName").Should().Be(new Vb6Value("keep.txt"));
        Read(dialog, "FileTitle").Should().Be(new Vb6Value(""));
    }

    [AvaloniaTheory]
    [InlineData("ShowOpen", "", "a.txt", "a.txt", 0x400)]
    [InlineData("ShowOpen", "txt", "c", "c.txt", 0)]
    [InlineData("ShowOpen", "txt", "c.bas", "c.bas", 0x400)]
    [InlineData("ShowSave", "", "e", "e.txt", 0x400)]
    [InlineData("ShowSave", "txt", "d", "d.txt", 0)]
    public async Task Picks_complete_extensions_and_report_ExtensionDifferent(
        string method, string extension, string picked, string expected, int flags)
    {
        var dialog = Dialog(new VbFileDialogAnswer(@"C:\hexoracle-cdfiles\" + picked, 1));
        dialog.TrySetProperty("Filter", new Vb6Value("Text (*.txt)|*.txt"));
        dialog.TrySetProperty("DefaultExt", new Vb6Value(extension));
        await dialog.CallAsync(method, []);
        Read(dialog, "FileName").Should().Be(new Vb6Value(@"C:\hexoracle-cdfiles\" + expected));
        Read(dialog, "FileTitle").Should().Be(new Vb6Value(expected));
        Read(dialog, "Flags").Should().Be(new Vb6Value((long)flags));
    }

    [AvaloniaTheory]
    [InlineData("Text (*.txt)|*.txt|Basic (*.bas)|*.bas")]
    [InlineData("Mixed|*.txt;*.bas")]
    public async Task Save_without_extension_refuses_an_unknown_or_unmeasured_filter(string filter)
    {
        var dialog = Dialog(new VbFileDialogAnswer(@"C:\hexoracle-cdfiles\e", null));
        dialog.TrySetProperty("Filter", new Vb6Value(filter));
        Func<Task> show = async () => await dialog.CallAsync("ShowSave", []);
        await show.Should().ThrowAsync<NotImplementedException>().WithMessage("*extension*filter* (#4148)");
    }

    [AvaloniaFact]
    public async Task Too_small_file_buffer_raises_20476()
    {
        var dialog = Dialog(new VbFileDialogAnswer(@"C:\hexoracle-cdfiles\a.txt", 1));
        dialog.TrySetProperty("MaxFileSize", new Vb6Value(10));
        Func<Task> show = async () => await dialog.CallAsync("ShowOpen", []);
        var error = (await show.Should().ThrowAsync<VBRunTimeException>()).Which.Error;
        error.ErrNo.Should().Be(20476);
    }

    [AvaloniaFact]
    public async Task Font_with_zero_flags_opens_and_cancel_raises_32755()
    {
        var host = Substitute.For<IBasicStandardLibrary>();
        host.ShowFontDialog(Arg.Any<VbFontChoice>()).Returns(Task.FromResult<VbFontChoice?>(null));
        var dialog = new VBCommonDialog(host);
        dialog.TrySetProperty("CancelError", new Vb6Value(true));
        Func<Task> show = async () => await dialog.CallAsync("ShowFont", []);
        (await show.Should().ThrowAsync<VBRunTimeException>()).Which.Error.ErrNo.Should().Be(32755);
        await host.Received(1).ShowFontDialog(new VbFontChoice("", 8, false, false));
    }
}
