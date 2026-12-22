using System.Collections.Concurrent;
using System.Text.Json;
using HexIDE.Lsp;
using HexIDE.Lsp.Messages;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace HexIDE.Tests.LspClient;

public sealed class WatchedFileBatchTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
    private readonly ConcurrentQueue<DidChangeWatchedFilesParams> _sent = new();
    private readonly WatchedFileRegistrations _watcher;
    private readonly string _path;

    public WatchedFileBatchTests()
    {
        Directory.CreateDirectory(_root);
        _path = Path.Combine(_root, "file.txt");
        File.WriteAllText(_path, "old");
        _watcher = CreateWatcher(true);
    }

    private WatchedFileRegistrations CreateWatcher(bool correction) => new(() => [_root],
        p => { _sent.Enqueue(p); return Task.CompletedTask; }, NullLogger.Instance, correction);

    private void Register(int kind = 7) => _watcher.Register(JsonSerializer.SerializeToElement(new
    {
        registrations = new[] { new { id = "test", method = "workspace/didChangeWatchedFiles",
            registerOptions = new { watchers = new[] { new { globPattern = "*.txt", kind } } } } }
    }));

    // The events the disk watcher reports, injected as FSEvents delivers them on macOS (#3650: every write reports Changed,
    // then Created). Register also starts a real watcher, whose events for the same path merge with these in the batch.
    private void Disk(int type, WatchedFileRegistrations? watcher = null) => (watcher ?? _watcher).NotifyFromDisk(_path, type, _root);

    // What the next flush sent. The flush comes 150 ms after the first queued event, so this waits for it rather than a
    // fixed time, and then a little longer, so an event from the real watcher that lands just after joins this batch.
    private async Task<int[]> Batch()
    {
        SpinWait.SpinUntil(() => !_sent.IsEmpty, 5000);
        await Task.Delay(250, TestContext.Current.CancellationToken);
        return Drain();
    }

    // Nothing is sent: wait well past the 150 ms flush, then read.
    private async Task<int[]> NoBatch()
    {
        await Task.Delay(600, TestContext.Current.CancellationToken);
        return Drain();
    }

    private int[] Drain()
    {
        var events = new List<DidChangeWatchedFilesParams>();
        while (_sent.TryDequeue(out var sent)) events.Add(sent);
        return events.SelectMany(p => p.Changes).Select(e => e.Type).ToArray();
    }

    // macOS delivers a write made just before a watch starts to that watch about 10 ms later, and nothing written 100 ms or
    // more before it (#3650). Register only once the file has settled, so the real watcher adds no stale event to a batch.
    private static Task Settle() => Task.Delay(500, TestContext.Current.CancellationToken);

    [Fact]
    public async Task ExistingFileEditIsChanged()
    {
        await Settle();
        Register();
        Disk(2); Disk(1);
        (await Batch()).Should().Equal(2);
    }

    [Fact]
    public async Task NewFileThenEditThenRecreation()
    {
        File.Delete(_path);
        await Settle();
        Register();
        await Task.Delay(50, TestContext.Current.CancellationToken);
        File.WriteAllText(_path, "new");
        // NTFS gives a file made under a just-deleted file's name that file's creation time ("tunnelling"). Measured on
        // NTFS on 2026-11-18: recreated at once, and 2 s after the delete, the old time was kept; 17 s after, a new one.
        // APFS gives a new file a new birth time (measured on macOS 27.2.1, #3650), so set one as macOS would.
        File.SetCreationTimeUtc(_path, DateTime.UtcNow);
        Disk(2); Disk(1);
        (await Batch()).Should().Equal(1);
        Disk(2); Disk(1);
        (await Batch()).Should().Equal(2);
        File.Delete(_path);
        Disk(3);
        (await Batch()).Should().Equal(3);
        File.WriteAllText(_path, "recreated");
        File.SetCreationTimeUtc(_path, DateTime.UtcNow);
        Disk(2); Disk(1);
        (await Batch()).Should().Equal(1);
    }

    [Fact]
    public async Task CreatedOnlyDoesNotReceiveAnEdit()
    {
        await Settle();
        Register(1);
        Disk(2); Disk(1);
        (await NoBatch()).Should().BeEmpty();
    }

    [Fact]
    public async Task IdeCreatedRemainsCreated()
    {
        await Settle();
        Register();
        _watcher.Notify(_path, 1);
        (await Batch()).Should().Equal(1);
    }

    [Fact]
    public async Task IdeReportIsNotCorrectedByTheDisksEventsForTheSameWrite()
    {
        // The file predates the watch, so the disk's own Changed and Created would be corrected to Changed. Arriving in
        // the same batch as the IDE's report, they leave it as the IDE said it.
        await Settle();
        Register();
        _watcher.Notify(_path, 1);
        Disk(2); Disk(1);
        (await Batch()).Should().Equal(1);
    }

    [Fact]
    public async Task CorrectionOffRetainsLastCreated()
    {
        using var watcher = CreateWatcher(false);
        await Settle();
        watcher.Register(JsonSerializer.SerializeToElement(new { registrations = new[] { new { id = "off",
            method = "workspace/didChangeWatchedFiles", registerOptions = new { watchers = new[] { new { globPattern = "*.txt" } } } } } }));
        Disk(2, watcher); Disk(1, watcher);
        (await Batch()).Should().Equal(1);
    }

    // #6131: a server chooses the folder it asks to have watched, and asking whether one on another computer exists
    // contacts that computer. The stand-in folder is there, so main watches it.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ABaseOnAnotherComputerIsRefused(bool relativePattern)
    {
        using var away = new AwayFolder();
        away.Leave();

        var register = () => RegisterGlob(_watcher, relativePattern
            ? new { baseUri = new Uri(away.Path).AbsoluteUri, pattern = "*.txt" }
            : Path.Combine(away.Path, "*.txt"));

        register.Should().Throw<StreamJsonRpc.LocalRpcException>().WithMessage("*another computer*");
    }

    [Fact]
    public async Task AWorkspaceFolderOnAnotherComputerIsLeftOutAndTheOthersAreWatched()
    {
        using var away = new AwayFolder();
        var log = new RecordingLogger();
        using var watcher = new WatchedFileRegistrations(() => [away.Path, _root],
            p => { _sent.Enqueue(p); return Task.CompletedTask; }, log, correctDiskCreates: false);
        away.Leave();
        RegisterGlob(watcher, "*.txt");
        RegisterGlob(watcher, "*.txt");
        watcher.UpdateWorkspaceFolders();
        log.Warnings.Should().ContainSingle("the folder is named once for the connection, however often the folders are read")
            .Which.Should().Contain(away.Path);

        watcher.Notify(Path.Combine(away.Path, "far.txt"), 2);
        watcher.Notify(_path, 2);

        (await Uris()).Should().Equal(new Uri(Path.GetFullPath(_path)).AbsoluteUri);
    }

    private sealed class RecordingLogger : ILogger
    {
        public ConcurrentQueue<string> Warnings { get; } = new();
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (logLevel >= LogLevel.Warning) Warnings.Enqueue(formatter(state, exception));
        }
    }

    public static bool OnWindows => OperatingSystem.IsWindows();

    // A project opened from a share has reached it already, so a base there is allowed, and stays allowed when that project
    // closes: refusing it then would keep the next workspace's folders from being watched. The drive reads as a network one.
    [Fact(Skip = "Network drives are a Windows idea", SkipUnless = nameof(OnWindows))]
    public void ABaseOnAWorkspaceFoldersShareIsAllowedAndStaysSo()
    {
        var driveTypeOf = HexIDE.IO.LocalPath.DriveTypeOf;
        string[] roots = [];
        HexIDE.IO.LocalPath.DriveTypeOf = _ => DriveType.Network;
        try
        {
            using var watcher = new WatchedFileRegistrations(() => roots,
                p => { _sent.Enqueue(p); return Task.CompletedTask; }, NullLogger.Instance);
            var register = () => RegisterGlob(watcher, new { baseUri = new Uri(_root).AbsoluteUri, pattern = "*.txt" });
            register.Should().Throw<StreamJsonRpc.LocalRpcException>("no workspace folder is on that share");

            roots = [_root];
            register.Should().NotThrow();
            roots = [];
            register.Should().NotThrow("the share was reached while its project was open");
        }
        finally { HexIDE.IO.LocalPath.DriveTypeOf = driveTypeOf; }
    }

    public static bool CanStandIn => HexIDE.Tests.Projects.PostLoadLinkReachTests.CanStandIn;

    // A saved member's folder can have become a link to another computer. The stand-in is #6906's: a link to C:\ whose
    // C:\PROGRA~1 the walk can't read. Main expands the short name through the link and reports Program Files.
    [Fact(Skip = @"Needs symbolic links on Windows and C:\PROGRA~1 as a short name", SkipUnless = nameof(CanStandIn))]
    public async Task AnEventThroughALinkOffThisComputerKeepsItsShortName()
    {
        var attributesOf = HexIDE.IO.LocalPath.Attributes;
        var root = Path.GetFullPath(_root);
        var link = Path.Combine(root, "L");
        Directory.CreateSymbolicLink(link, @"C:\");
        try
        {
            using var watcher = new WatchedFileRegistrations(() => [root],
                p => { _sent.Enqueue(p); return Task.CompletedTask; }, NullLogger.Instance);
            RegisterGlob(watcher, "**/*.bas");
            HexIDE.IO.LocalPath.Attributes = path => path.StartsWith(@"C:\PROGRA~1", StringComparison.OrdinalIgnoreCase)
                ? throw new IOException("stands in for a computer the walk won't contact")
                : attributesOf(path);
            var member = Path.Combine(link, @"PROGRA~1\HexIDE-6131\Swapped.bas");

            watcher.Notify(member, 2);

            (await Uris()).Should().Equal(new Uri(member).AbsoluteUri);
        }
        finally
        {
            HexIDE.IO.LocalPath.Attributes = attributesOf;
            Directory.Delete(link);
        }
    }

    private static void RegisterGlob(WatchedFileRegistrations watcher, object globPattern) =>
        watcher.Register(JsonSerializer.SerializeToElement(new { registrations = new[] { new { id = "glob",
            method = "workspace/didChangeWatchedFiles", registerOptions = new { watchers = new[] { new { globPattern } } } } } }));

    [Fact]
    public async Task AnEventHeldBackIsSentNothingOfAndNotCountedAsReported()
    {
        // #7632: a path the server may not be told about is dropped as its batch is sent. Once it may be told, a file made
        // after the watch began is still reported Created: the held event wasn't counted as one the server had heard.
        var mayTell = false;
        using var watcher = new WatchedFileRegistrations(() => [_root], p => { _sent.Enqueue(p); return Task.CompletedTask; },
            NullLogger.Instance, correctDiskCreates: true, mayTell: path => mayTell || path != Path.GetFullPath(_path));
        File.Delete(_path);
        await Settle();
        watcher.Register(JsonSerializer.SerializeToElement(new { registrations = new[] { new { id = "held",
            method = "workspace/didChangeWatchedFiles", registerOptions = new { watchers = new[] { new { globPattern = "*.txt" } } } } } }));
        await Task.Delay(50, TestContext.Current.CancellationToken);
        File.WriteAllText(_path, "new");
        File.SetCreationTimeUtc(_path, DateTime.UtcNow);
        Disk(1, watcher);
        watcher.Notify(_path, 1);
        (await NoBatch()).Should().BeEmpty("nothing about a held path is sent, the disk's event or HexIDE's");

        mayTell = true;
        Disk(2, watcher); Disk(1, watcher);
        (await Batch()).Should().Equal(1);
    }

    [Fact]
    public async Task A_held_check_that_throws_holds_back_that_event_alone_and_later_events_still_flow()
    {
        // #7632: the check runs on the timer's thread and may read the projects while they change. A throw is a No for that
        // event: the rest of its batch is sent, and the connection's later events aren't stuck behind it.
        var other = Path.Combine(_root, "other.txt");
        File.WriteAllText(other, "x");
        var throws = true;
        using var watcher = new WatchedFileRegistrations(() => [_root], p => { _sent.Enqueue(p); return Task.CompletedTask; },
            NullLogger.Instance, correctDiskCreates: false,
            mayTell: path => throws && path == Path.GetFullPath(_path) ? throw new InvalidOperationException("Collection was modified") : true);
        await Settle();
        watcher.Register(JsonSerializer.SerializeToElement(new { registrations = new[] { new { id = "throws",
            method = "workspace/didChangeWatchedFiles", registerOptions = new { watchers = new[] { new { globPattern = "*.txt" } } } } } }));

        watcher.Notify(_path, 2);
        watcher.Notify(other, 2);
        (await Uris()).Should().Equal(new Uri(other).AbsoluteUri);

        throws = false;
        watcher.Notify(_path, 2);
        (await Uris()).Should().Equal(new Uri(_path).AbsoluteUri);
    }

    private async Task<string[]> Uris()
    {
        SpinWait.SpinUntil(() => !_sent.IsEmpty, 5000);
        await Task.Delay(250, TestContext.Current.CancellationToken);
        var uris = new List<string>();
        while (_sent.TryDequeue(out var sent)) uris.AddRange(sent.Changes.Select(change => change.Uri));
        return uris.ToArray();
    }

    [Fact]
    public async Task MissingFileRetainsReportedType()
    {
        File.Delete(_path);
        await Settle();
        Register();
        Disk(2); Disk(1);
        (await Batch()).Should().Equal(1);
    }

    public void Dispose()
    {
        _watcher.Dispose();
        Directory.Delete(_root, true);
    }
}
