using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using HexIDE.IO;
using HexIDE.Runtime.Serialization;
using Microsoft.Win32.SafeHandles;

namespace HexIDE.Runtime.Tests;

// The Unix file types and load failures measured in https://github.com/hexide-io/HexIDE/issues/5964.
public sealed partial class IrregularProjectFileTests : IDisposable
{
    private readonly string dir = Path.Combine(Path.GetTempPath(), "hexide-irregular-" + Guid.NewGuid().ToString("N"));
    private const string ModuleLine = "Module=Module1; Module1.bas";
    private const string ModuleSource = "Attribute VB_Name = \"Module1\"\r\nPublic Counter As Long\r\n";

    public IrregularProjectFileTests() => Directory.CreateDirectory(dir);

    public void Dispose() => Directory.Delete(dir, recursive: true);

    public static bool NotOnWindows => !OperatingSystem.IsWindows();

    private sealed class Sink : IDeserializeErrorSink
    {
        public List<string> Errors { get; } = [];
        public List<(string Key, object[] Arguments)> Diagnostics { get; } = [];
        public void LogError(string error) => Errors.Add(error);
        public void LogError(string key, string fallback, params object[] arguments)
        {
            Diagnostics.Add((key, arguments));
            LogError(string.Format(fallback, arguments));
        }
    }

    private string WriteProject(string memberLine)
    {
        var path = Path.Combine(dir, "Test.vbp");
        File.WriteAllText(path, $"Type=Exe\r\n{memberLine}\r\nName=\"Test\"\r\n");
        return path;
    }

    private static async Task<ProjectLoader.Result> BoundedLoad(Task<ProjectLoader.Result> load)
    {
        // A blocked FIFO open is synchronous, so callers start the loader on a worker. The timeout must
        // survive test cancellation so that finally can release that worker even on a regression.
#pragma warning disable xUnit1051
        var winner = await Task.WhenAny(load, Task.Delay(TimeSpan.FromSeconds(10), CancellationToken.None));
#pragma warning restore xUnit1051
        winner.Should().BeSameAs(load, "project loading must not wait for a pipe or read a device indefinitely");
        return await load;
    }

    [Theory(Skip = "Unix special files", SkipUnless = nameof(NotOnWindows))]
    [InlineData("Module", "bas", "Module=Module1; Module1.bas")]
    [InlineData("Class", "cls", "Class=Module1; Module1.cls")]
    [InlineData("Form", "frm", "Form=Module1.frm")]
    [InlineData("UserControl", "ctl", "UserControl=Module1.ctl")]
    [InlineData("PropertyPage", "pag", "PropertyPage=Module1.pag")]
    public async Task A_member_linked_to_a_device_is_reported_and_its_line_is_kept(string kind, string extension, string line)
    {
        var member = $"Module1.{extension}";
        File.CreateSymbolicLink(Path.Combine(dir, member), "/dev/zero");
        var projectPath = WriteProject(line);
        var sink = new Sink();
        var watch = Stopwatch.StartNew();

        var result = await BoundedLoad(Task.Run(() => new ProjectLoader().LoadAsync(projectPath, sink), TestContext.Current.CancellationToken));

        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(5), kind);
        result.Project.Modules.Should().BeEmpty();
        result.Project.Forms.Should().BeEmpty();
        result.Project.PreservedItemLines.Should().Contain(line);
        sink.Diagnostics.Should().ContainSingle().Which.Should().BeEquivalentTo(
            (Key: "Str.ProjectLoad.NotARegularFile", Arguments: new object[] { member }));
        sink.Errors.Should().ContainSingle().Which.Should().Contain(member);
    }

    [Theory(Skip = "Unix special files", SkipUnless = nameof(NotOnWindows))]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_fifo_member_is_reported_and_its_line_is_kept(bool linked)
    {
        var memberPath = Path.Combine(dir, "Module1.bas");
        var fifo = linked ? Path.Combine(dir, "pipe") : memberPath;
        await MakeFifo(fifo);
        if (linked)
            File.CreateSymbolicLink(memberPath, fifo);
        var projectPath = WriteProject(ModuleLine);
        var sink = new Sink();
        var watch = Stopwatch.StartNew();
        var load = Task.Run(() => new ProjectLoader().LoadAsync(projectPath, sink), TestContext.Current.CancellationToken);
        try
        {
            var result = await BoundedLoad(load);

            watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(5));
            result.Project.Modules.Should().BeEmpty();
            result.Project.PreservedItemLines.Should().Contain(ModuleLine);
            sink.Diagnostics.Should().ContainSingle().Which.Should().BeEquivalentTo(
                (Key: "Str.ProjectLoad.NotARegularFile", Arguments: new object[] { "Module1.bas" }));
            sink.Errors.Should().ContainSingle().Which.Should().Contain("Module1.bas");
        }
        finally
        {
            ReleaseFifoReader(fifo);
            // Cleanup must observe the released load even when the test itself was cancelled.
#pragma warning disable xUnit1051
            await load.WaitAsync(TimeSpan.FromSeconds(10));
#pragma warning restore xUnit1051
        }
    }

    [Theory(Skip = "Unix special files", SkipUnless = nameof(NotOnWindows))]
    [InlineData("Form", "frm", "frx")]
    [InlineData("UserControl", "ctl", "ctx")]
    [InlineData("PropertyPage", "pag", "pgx")]
    public async Task A_device_companion_is_absent_and_its_designer_still_loads(string kind, string extension, string companionExtension)
    {
        var sourcePath = Path.Combine(dir, $"Form1.{extension}");
        File.WriteAllText(sourcePath, $"VERSION 5.00\r\nBegin VB.{kind} Form1\r\nEnd\r\nAttribute VB_Name = \"Form1\"\r\n");
        var companionPath = Path.Combine(dir, $"Form1.{companionExtension}");
        File.CreateSymbolicLink(companionPath, "/dev/zero");
        var projectPath = WriteProject($"{kind}=Form1.{extension}");
        var sink = new Sink();
        var read = new List<string>();
        var watch = Stopwatch.StartNew();

        var result = await BoundedLoad(Task.Run(() => new ProjectLoader { FileRead = (path, _) => read.Add(path) }
            .LoadAsync(projectPath, sink), TestContext.Current.CancellationToken));

        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(5));
        sink.Errors.Should().BeEmpty();
        var form = kind == "Form" ? result.Project.Forms.Should().ContainSingle().Subject
            : result.Project.Modules.Should().ContainSingle().Subject.FormPart;
        form.Should().NotBeNull();
        form!.Name.Should().Be("Form1");
        read.Should().Equal(sourcePath);
    }

    [Fact]
    public async Task A_regular_member_still_loads() => await RegularMemberLoads(linked: false);

    [Fact(Skip = "Unix symbolic links", SkipUnless = nameof(NotOnWindows))]
    public async Task A_link_to_a_regular_member_still_loads() => await RegularMemberLoads(linked: true);

    [Fact]
    public async Task An_invalid_path_keeps_the_managed_read_error()
    {
        foreach (var path in new string?[] { "/dev/zero\0ignored", null })
        {
            var read = () => HexIDE.IDE.Vb6TextFile.ReadDocumentAsync(path!);

            await read.Should().ThrowAsync<ArgumentException>();
        }
    }

    private async Task RegularMemberLoads(bool linked)
    {
        var memberPath = Path.Combine(dir, "Module1.bas");
        var target = linked ? Path.Combine(dir, "source.bas") : memberPath;
        File.WriteAllText(target, ModuleSource);
        if (linked)
            File.CreateSymbolicLink(memberPath, target);
        var projectPath = WriteProject(ModuleLine);
        var sink = new Sink();

        var result = await BoundedLoad(Task.Run(() => new ProjectLoader().LoadAsync(projectPath, sink), TestContext.Current.CancellationToken));

        sink.Errors.Should().BeEmpty();
        result.Project.Modules.Should().ContainSingle().Which.Name.Should().Be("Module1");
        result.Project.Modules[0].Code.Should().Be("Public Counter As Long\r\n");
        result.Project.PreservedItemLines.Should().BeEmpty();
    }

    private static async Task MakeFifo(string path)
    {
        using var process = Process.Start("mkfifo", [path])!;
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        process.ExitCode.Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Regular_files_and_missing_paths_are_not_flagged(bool missing)
    {
        var path = Path.Combine(dir, "ordinary.bas");
        if (!missing)
            File.WriteAllText(path, ModuleSource);

        RegularFile.IsKnownIrregular(path).Should().BeFalse();
    }

    [Fact(Skip = "Unix special files", SkipUnless = nameof(NotOnWindows))]
    public void A_device_is_flagged() => RegularFile.IsKnownIrregular("/dev/zero").Should().BeTrue();

    [Fact(Skip = "Unix special files", SkipUnless = nameof(NotOnWindows))]
    public async Task A_fifo_is_flagged()
    {
        var fifo = Path.Combine(dir, "pipe");
        await MakeFifo(fifo);
        try
        {
            RegularFile.IsKnownIrregular(fifo).Should().BeTrue();
        }
        finally
        {
            ReleaseFifoReader(fifo);
        }
    }

    private static void ReleaseFifoReader(string path)
    {
        // O_WRONLY | O_NONBLOCK: open for writing only if a reader is waiting, then close for EOF.
        // No reader is the successful-fix case; a blocking writer would hang that cleanup instead.
        using var writer = OpenWriter(path, 1 | (OperatingSystem.IsMacOS() ? 4 : 2048));
    }

    [LibraryImport("libc", EntryPoint = "open", StringMarshalling = StringMarshalling.Utf8)]
    private static partial SafeFileHandle OpenWriter(string path, int flags);
}
