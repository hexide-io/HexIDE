using System.IO;
using HexIDE.IDE;
using HexIDE.IO;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.IDE;

public class AtomicFileWriterTests
{
    private static readonly string Dir = Path.Combine(Path.GetTempPath(), "hexide-atomic-tests");

    private static string FreshPath()
    {
        Directory.CreateDirectory(Dir);
        var p = Path.Combine(Dir, Path.GetRandomFileName() + ".json");
        if (File.Exists(p)) File.Delete(p);
        return p;
    }

    public static bool NotOnWindows => !OperatingSystem.IsWindows();

    [Theory(Skip = "Unix special files", SkipUnless = nameof(NotOnWindows))]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WriteRecoverableBytes_RefusesFifoWithoutReplacingItOrCreatingRecovery(bool empty)
    {
        var root = Directory.CreateTempSubdirectory("hexide-atomic-");
        var target = Path.Combine(root.FullName, "state.json");
        byte[] bytes = empty ? [] : [1, 2, 3];
        try
        {
            await using var fifo = await UnixFifo.Create(target);
            var write = () => fifo.Run(() =>
            {
                AtomicFileWriter.WriteRecoverableBytes(target, bytes);
                return Task.CompletedTask;
            });

            (await write.Should().ThrowExactlyAsync<NotARegularFileException>()).Which.Message.Should().Be(target);
            RegularFile.IsKnownIrregular(target).Should().BeTrue();
            root.GetFiles("*.recovery").Should().BeEmpty();
        }
        finally { root.Delete(recursive: true); }
    }

    // What this process' umask is while a test runs, and as it was afterwards.
    private sealed class Umask : IDisposable
    {
        private readonly uint before;

        public Umask(string octal) => before = Set(Convert.ToUInt32(octal, 8));

        public void Dispose() => Set(before);

        // mode_t has 16 bits on macOS and 32 on Linux: only the lower nine mean anything here.
        private static uint Set(uint mask) => umask(mask) & 0b111_111_111;

        [System.Runtime.InteropServices.DllImport("libc", EntryPoint = "umask")]
        private static extern uint umask(uint mask);
    }

    // A save replaces the file, so the new one is made with the old one's permissions, less the umask's.
    [Theory(Skip = "Windows files take their folder's rights", SkipUnless = nameof(NotOnWindows))]
    [InlineData("022", "600", "600")]
    [InlineData("022", "640", "640")]
    [InlineData("022", "664", "644")]
    [InlineData("022", "777", "755")]
    [InlineData("022", "444", "444")]
    [InlineData("022", "466", "444")]
    [InlineData("002", "600", "600")]
    [InlineData("002", "640", "640")]
    [InlineData("002", "664", "664")]
    [InlineData("002", "777", "775")]
    [InlineData("002", "444", "444")]
    [InlineData("002", "466", "464")]
    [InlineData("077", "664", "600")]
    [InlineData("077", "444", "400")]
    public void A_replaced_file_keeps_its_permissions(string umask, string octal, string after)
    {
        var path = FreshPath();
        File.WriteAllText(path, "old");
        SetMode(path, Mode(octal));
        UnixFileMode? whileWriting = null;
        using var _ = new Umask(umask);
        try
        {
            AtomicFileWriter.Write(path, stream =>
            {
                whileWriting = ModeOf(((FileStream)stream).Name);
                stream.Write("new"u8);
            });

            whileWriting.Should().Be(Mode(after), "it has them before anything is written");
            ModeOf(path).Should().Be(Mode(after));
            (ModeOf(path) & ~Mode(octal)).Should().Be(UnixFileMode.None, "it has none the old file didn't have");
            File.ReadAllText(path).Should().Be("new");
        }
        finally { File.Delete(path); }
    }

    // A save puts a file's download mark on the new one before it replaces the old (#7511). macOS puts none on a file its owner
    // can't write, so the save of a read-only one would be refused. Only the owner's own right changes for that.
    [Theory(Skip = "Windows files take their folder's rights", SkipUnless = nameof(NotOnWindows))]
    [InlineData("022", "444", "644", "444")]
    [InlineData("022", "400", "600", "400")]
    [InlineData("022", "464", "644", "444")]
    [InlineData("022", "466", "644", "444")]
    [InlineData("022", "640", "640", "640")]
    [InlineData("002", "444", "644", "444")]
    [InlineData("002", "466", "664", "464")]
    public void What_a_save_puts_on_the_new_file_can_be_put_on_a_read_only_one(string umask, string octal, string before, string after)
    {
        var path = FreshPath();
        File.WriteAllText(path, "old");
        SetMode(path, Mode(octal));
        using var _ = new Umask(umask);
        try
        {
            AtomicFileWriter.WriteAllBytes(path, "new"u8.ToArray(), temporary =>
            {
                ModeOf(temporary).Should().Be(Mode(before));
                using var opened = File.OpenWrite(temporary);
            });

            ModeOf(path).Should().Be(Mode(after));
            (ModeOf(path) & ~Mode(octal)).Should().Be(UnixFileMode.None, "it has none the old file didn't have");
            File.ReadAllText(path).Should().Be("new");
        }
        finally { File.Delete(path); }
    }

    // The new file belongs to the account's own group, which the old one's permissions weren't given to.
    [Theory(Skip = "Windows files take their folder's rights", SkipUnless = nameof(NotOnWindows))]
    [InlineData("660", "640", false)]
    [InlineData("460", "440", false)]
    [InlineData("460", "440", true)]
    public void A_file_of_another_group_isnt_opened_to_the_accounts_own(string octal, string after, bool marked)
    {
        if (OtherGroup() is not { } group)
        {
            TestContext.Current.TestOutputHelper?.WriteLine("This account has no second group to give a file to.");
            return;
        }
        var path = FreshPath();
        File.WriteAllText(path, "old");
        Output("chgrp", group, path);
        SetMode(path, Mode(octal));
        using var _ = new Umask("022");
        try
        {
            AtomicFileWriter.WriteAllBytes(path, "new"u8.ToArray(), marked ? _ => { } : null);

            ModeOf(path).Should().Be(Mode(after));
        }
        finally { File.Delete(path); }
    }

    private static string? OtherGroup() =>
        Output("id", "-G").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(g => g != Output("id", "-g").Trim());

    private static string Output(string program, params string[] arguments)
    {
        using var process = System.Diagnostics.Process.Start(
            new System.Diagnostics.ProcessStartInfo(program, arguments) { RedirectStandardOutput = true })!;
        var text = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        process.ExitCode.Should().Be(0, program);
        return text;
    }

    public static bool OnMac => OperatingSystem.IsMacOS();

    [Theory(Skip = "macOS' mark", SkipUnless = nameof(OnMac))]
    [InlineData("444")]
    [InlineData("600")]
    public void A_downloaded_file_keeps_its_mark_and_its_permissions(string octal)
    {
        var mode = Mode(octal);
        var path = FreshPath();
        File.WriteAllText(path, "old");
        DownloadMark.Write(path, DownloadMark.Fallback).Should().BeTrue();
        SetMode(path, mode);
        var mark = DownloadMark.Read(path)!;
        try
        {
            AtomicFileWriter.WriteAllBytes(path, "new"u8.ToArray(), temporary => DownloadMark.Write(temporary, mark).Should().BeTrue());

            DownloadMark.IsDownloaded(path).Should().BeTrue();
            ModeOf(path).Should().Be(mode);
            File.ReadAllText(path).Should().Be("new");
        }
        finally { File.Delete(path); }
    }

    [Fact(Skip = "Windows files take their folder's rights", SkipUnless = nameof(NotOnWindows))]
    public void A_new_file_has_the_accounts_own_defaults()
    {
        var (path, plain) = (FreshPath(), FreshPath());
        try
        {
            File.WriteAllText(plain, "x");
            AtomicFileWriter.WriteAllText(path, "x");

            ModeOf(path).Should().Be(ModeOf(plain));
        }
        finally { File.Delete(path); File.Delete(plain); }
    }

    [Theory(Skip = "Windows files take their folder's rights", SkipUnless = nameof(NotOnWindows))]
    [InlineData("022", "600", "600")]
    [InlineData("022", "664", "644")]
    [InlineData("022", "444", "444")]
    [InlineData("002", "664", "664")]
    public void A_recovery_copy_has_the_permissions_of_the_file_it_copies(string umask, string octal, string after)
    {
        using var _ = new Umask(umask);
        var root = Directory.CreateTempSubdirectory("hexide-atomic-");
        var path = Path.Combine(root.FullName, "state.json");
        File.WriteAllText(path, "old");
        SetMode(path, Mode(octal));
        try
        {
            AtomicFileWriter.WriteRecoverableText(path, "new");

            ModeOf(root.GetFiles("*.recovery").Single().FullName).Should().Be(Mode(after));
            ModeOf(path).Should().Be(Mode(after));
        }
        finally { root.Delete(recursive: true); }
    }

    [Fact(Skip = "Windows files take their folder's rights", SkipUnless = nameof(NotOnWindows))]
    public void A_copy_has_its_sources_permissions_and_not_those_of_the_file_it_replaces()
    {
        var (source, path) = (FreshPath(), FreshPath());
        File.WriteAllText(source, "runner");
        SetMode(source, Mode("755"));
        File.WriteAllText(path, "old");
        SetMode(path, Mode("600"));
        try
        {
            AtomicFileWriter.Copy(source, path);

            ModeOf(path).Should().Be(ModeOf(source));
        }
        finally { File.Delete(source); File.Delete(path); }
    }

    private static UnixFileMode Mode(string octal) => (UnixFileMode)Convert.ToInt32(octal, 8);

    private static UnixFileMode ModeOf(string path) =>
        OperatingSystem.IsWindows() ? throw new PlatformNotSupportedException() : File.GetUnixFileMode(path);

    private static void SetMode(string path, UnixFileMode mode)
    {
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(path, mode);
    }

    [Fact]
    public void WriteAllText_WritesContent()
    {
        var p = FreshPath();
        AtomicFileWriter.WriteAllText(p, "hello");
        File.ReadAllText(p).Should().Be("hello");
        File.Delete(p);
    }

    [Fact]
    public void WriteAllText_OverwritesExistingFile()
    {
        var p = FreshPath();
        AtomicFileWriter.WriteAllText(p, "first");
        AtomicFileWriter.WriteAllText(p, "second");
        File.ReadAllText(p).Should().Be("second");
        File.Delete(p);
    }

    [Fact]
    public void WriteAllText_LeavesNoTempFileBehind()
    {
        var p = FreshPath();
        AtomicFileWriter.WriteAllText(p, "x");
        File.Exists(p + ".tmp").Should().BeFalse();
        File.Delete(p);
    }

    [Fact]
    public void WriteAllText_CreatesMissingDirectory()
    {
        var root = Path.Combine(Dir, Path.GetRandomFileName());
        var nested = Path.Combine(root, "sub", "layout.json");
        AtomicFileWriter.WriteAllText(nested, "y");
        File.ReadAllText(nested).Should().Be("y");
        Directory.Delete(root, recursive: true);
    }
    [Fact]
    public void WriteAllText_RefusedReplacementCleansTemporaryFile()
    {
        var target = FreshPath();
        Directory.CreateDirectory(target);
        var existing = Path.Combine(target, "existing.bin");
        File.WriteAllBytes(existing, [1, 2, 3]);
        try
        {
            var write = () => AtomicFileWriter.WriteAllText(target, "replacement");
            write.Should().Throw<Exception>().Where(e => e is IOException || e is UnauthorizedAccessException);
            Directory.Exists(target).Should().BeTrue();
            File.ReadAllBytes(existing).Should().Equal(1, 2, 3);
            Directory.GetFiles(Dir, Path.GetFileName(target) + "*").Should().BeEmpty();
        }
        finally
        {
            Directory.Delete(target, recursive: true);
            File.Delete(target + ".tmp");
        }
    }

    [Fact]
    public void PartialWriteFailurePreservesTargetAndCleansTemporaryFile()
    {
        var target = FreshPath();
        File.WriteAllBytes(target, [1, 2, 3]);
        try
        {
            var write = () => AtomicFileWriter.Write(target, stream =>
            {
                new FailingStream(stream).Write([4, 5, 6], 0, 3);
            });
            write.Should().Throw<IOException>().WithMessage("Disk full");
            File.ReadAllBytes(target).Should().Equal(1, 2, 3);
            Directory.GetFiles(Dir, Path.GetFileName(target) + "*").Should().Equal(target);
        }
        finally { File.Delete(target); }
    }

    [Fact]
    public void FlushFailurePreservesTargetAndCleansTemporaryFile()
    {
        var target = FreshPath();
        File.WriteAllBytes(target, [1, 2, 3]);
        try
        {
            var write = () => AtomicFileWriter.Write(target, stream => stream.WriteByte(4),
                path => new FlushFailureStream(path));
            write.Should().Throw<IOException>().WithMessage("Flush refused");
            File.ReadAllBytes(target).Should().Equal(1, 2, 3);
            Directory.GetFiles(Dir, Path.GetFileName(target) + "*").Should().Equal(target);
        }
        finally { File.Delete(target); }
    }

    [Fact]
    public void WriteAllText_DoesNotOverwriteAnotherTemporaryFile()
    {
        var target = FreshPath();
        File.WriteAllText(target + ".tmp", "other save");
        try
        {
            AtomicFileWriter.WriteAllText(target, "new save");
            File.ReadAllText(target + ".tmp").Should().Be("other save");
            File.ReadAllText(target).Should().Be("new save");
        }
        finally
        {
            File.Delete(target);
            File.Delete(target + ".tmp");
        }
    }

    [Fact]
    public void LayoutSavePreservesFileAtOldStagingName()
    {
        var target = FreshPath();
        var service = new WindowStateService(Substitute.For<ISettingsService>());
        // Keep this command's output in the test directory without redirecting the process-wide user profile.
        typeof(WindowStateService).GetField("_dockLayoutPath",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(service, target);
        File.WriteAllText(target + ".tmp", "user file");
        try
        {
            service.SaveLayoutManifestJson("{}");
            File.ReadAllText(target).Should().Be("{}");
            File.ReadAllText(target + ".tmp").Should().Be("user file");
        }
        finally
        {
            File.Delete(target);
            File.Delete(target + ".tmp");
        }
    }

    private sealed class FlushFailureStream(string path)
        : FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None)
    {
        public override void Flush(bool flushToDisk)
        {
            flushToDisk.Should().BeTrue();
            throw new IOException("Flush refused");
        }
    }

    private sealed class FailingStream(Stream output) : Stream
    {
        public override void Write(byte[] buffer, int offset, int count)
        {
            output.Write(buffer, offset, 1);
            throw new IOException("Disk full");
        }
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => output.Flush();
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }
}
