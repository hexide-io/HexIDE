using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using StreamJsonRpc;
using StreamJsonRpc.Protocol;
using Xunit.v3;

namespace HexIDE.Tests.Infrastructure;

public class UnobservedTaskProbeTests
{
    [Fact]
    public void Probe_records_a_deliberately_unobserved_fault()
    {
        var recorded = RecordAround(Leak);
        recorded.Should().Contain("=== after deliberate probe leak\n");
        recorded.Should().Contain("InvalidOperationException: deliberate unobserved task for #4833");
    }

    // The StreamJsonRpc exclusion (#4833) must not hide the same exception on a task of HexIDE's own.
    [Theory]
    [InlineData("Task")]
    [InlineData("Task<int>")]
    [InlineData("Task<object>")]
    public void Probe_still_records_a_ConnectionLostException_on_any_other_task(string taskType)
    {
        var recorded = RecordAround(() => LeakConnectionLost(taskType));
        recorded.Should().Contain("=== after deliberate probe leak\n");
        recorded.Should().Contain("StreamJsonRpc.ConnectionLostException");
    }

    [Fact]
    public void The_exclusion_matches_only_the_measured_StreamJsonRpc_shape()
    {
        var version = UnobservedTaskProbe.StreamJsonRpcLeakVersion;
        var stackless = new AggregateException(new ConnectionLostException());
        var sdkTask = Task.FromException<JsonRpcMessage>(new ConnectionLostException());
        sdkTask.Exception.Should().NotBeNull();

        UnobservedTaskProbe.IsKnownStreamJsonRpcLeak(sdkTask, stackless, version).Should().BeTrue();

        UnobservedTaskProbe.IsKnownStreamJsonRpcLeak(Task.FromException<int>(new ConnectionLostException()), stackless, version)
            .Should().BeFalse("only the request's own Task<JsonRpcMessage> is StreamJsonRpc's");
        UnobservedTaskProbe.IsKnownStreamJsonRpcLeak(Task.FromException(new ConnectionLostException()), stackless, version)
            .Should().BeFalse();
        UnobservedTaskProbe.IsKnownStreamJsonRpcLeak(null, stackless, version).Should().BeFalse();
        UnobservedTaskProbe.IsKnownStreamJsonRpcLeak(sdkTask, new AggregateException(Thrown()), version)
            .Should().BeFalse("a thrown exception carries a stack, which the TaskCompletionSource's never does");
        UnobservedTaskProbe.IsKnownStreamJsonRpcLeak(sdkTask, new AggregateException(new InvalidOperationException()), version)
            .Should().BeFalse();
        UnobservedTaskProbe.IsKnownStreamJsonRpcLeak(sdkTask,
                new AggregateException(new ConnectionLostException(), new InvalidOperationException()), version)
            .Should().BeFalse("every inner exception must be the known one");
        UnobservedTaskProbe.IsKnownStreamJsonRpcLeak(sdkTask, stackless, "2.26.151")
            .Should().BeFalse("another release hasn't been measured");
        UnobservedTaskProbe.IsKnownStreamJsonRpcLeak(sdkTask, stackless, null).Should().BeFalse();

        static ConnectionLostException Thrown()
        {
            try { throw new ConnectionLostException(); }
            catch (ConnectionLostException ex) { return ex; }
        }
    }

    // A StreamJsonRpc bump fails here on purpose. If microsoft/vs-streamjsonrpc#1613 is fixed in the new release, delete
    // the exclusion; if not, reproduce it on the new release and move StreamJsonRpcLeakVersion (#4833).
    [Fact]
    public void The_exclusion_names_the_loaded_StreamJsonRpc() =>
        UnobservedTaskProbe.LoadedStreamJsonRpcVersion.Should().Be(UnobservedTaskProbe.StreamJsonRpcLeakVersion,
            "the StreamJsonRpc leak exclusion was measured on that release; check microsoft/vs-streamjsonrpc#1613");

    private static string RecordAround(Action leak)
    {
        var previous = Environment.GetEnvironmentVariable("HEXIDE_UNOBSERVED_PROBE");
        var path = Path.GetTempFileName();
        var probe = new UnobservedTaskProbe();
        var method = MethodBase.GetCurrentMethod() as MethodInfo;
        var test = Substitute.For<IXunitTest>();
        test.TestDisplayName.Returns("deliberate probe leak");
        try
        {
            Environment.SetEnvironmentVariable("HEXIDE_UNOBSERVED_PROBE", path);
            probe.Before(method!, test);
            leak();
            probe.After(method!, test);
            return File.ReadAllText(path).ReplaceLineEndings("\n");
        }
        finally
        {
            Environment.SetEnvironmentVariable("HEXIDE_UNOBSERVED_PROBE", previous);
            test.TestDisplayName.Returns(TestContext.Current.Test!.TestDisplayName);
            probe.Before(method!, test);
            File.Delete(path);
        }
    }

    public static bool ProbeRequested =>
        !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("HEXIDE_UNOBSERVED_PROBE"));

    public static bool ForeignProbeRequested => ProbeRequested &&
        DebugAdapter.ForeignAdapterAcquisition.Resolve("netcoredbg").Options is not null;

    [Theory(Skip = "Set HEXIDE_UNOBSERVED_PROBE to run teardown diagnostics.", SkipUnless = nameof(ProbeRequested))]
    [InlineData("ShutdownWireShapeTests")]
    [InlineData("RenameWireShapeTests")]
    [InlineData("CancellationWireShapeTests")]
    [InlineData("TraceOnTheWireTests")]
    [InlineData("StdioProcessLspTransportTests")]
    [InlineData("WebSocketLspTransportTests")]
    [InlineData("AddinServerTrustTests")]
    public Task Teardown_leaves_no_unobserved_fault(string testClass) => CheckClassAsync(testClass);

    [Fact(Skip = "Set HEXIDE_UNOBSERVED_PROBE and provide netcoredbg to run adapter teardown diagnostics.",
        SkipUnless = nameof(ForeignProbeRequested))]
    public Task Foreign_adapter_teardown_leaves_no_unobserved_fault() => CheckClassAsync("ForeignAdapterTests");

    // A separate host keeps deliberately forced finalization from collecting another class's work.
    // Include the existing final collection as a sentinel: its hook collects the last fixture's faults too.
    private static async Task CheckClassAsync(string testClass)
    {
        var path = Path.GetTempFileName();
        var report = path + ".xml";
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        deadline.CancelAfter(TimeSpan.FromMinutes(5));
        var token = deadline.Token;
        try
        {
            var info = new ProcessStartInfo("dotnet")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = RepoTree.Root(),
            };
            foreach (var argument in new[] { "test", "--root-directory", AppContext.BaseDirectory,
                         "--test-modules", Path.GetFileName(typeof(UnobservedTaskProbeTests).Assembly.Location), "--",
                         "--filter-class", "*" + testClass, "*LspSessionLeakCheck", "--minimum-expected-tests", "1",
                         "--report-xunit", "--report-xunit-filename", Path.GetFileName(report),
                         "--results-directory", Path.GetDirectoryName(report)!, "--hangdump", "--hangdump-timeout", "4m" })
                info.ArgumentList.Add(argument);
            info.Environment["HEXIDE_UNOBSERVED_PROBE"] = path;
            using var process = Process.Start(info)!;
            var stdout = process.StandardOutput.ReadToEndAsync(token);
            var stderr = process.StandardError.ReadToEndAsync(token);
            try { await process.WaitForExitAsync(token); }
            finally
            {
                if (!process.HasExited) process.Kill(entireProcessTree: true);
            }
            var output = await stdout + await stderr;
            process.ExitCode.Should().Be(0, output);
            var assembly = XDocument.Load(report).Root!.Element("assembly")!;
            assembly.Attribute("total")!.Value.Should().NotBe("0", "the class must actually run");
            assembly.Attribute("errors")!.Value.Should().Be("0", output);
            assembly.Descendants("test").Should().Contain(test =>
                test.Attribute("type")!.Value.EndsWith("." + testClass, StringComparison.Ordinal),
                "the requested class must run as well as the final collection's sentinel");
            File.ReadAllText(path).Should().BeEmpty("{0} must finish and observe the work it starts", testClass);
        }
        finally
        {
            File.Delete(path);
            File.Delete(report);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Leak() => _ = Task.FromException(new InvalidOperationException("deliberate unobserved task for #4833"));

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void LeakConnectionLost(string taskType)
    {
        var lost = new ConnectionLostException();
        _ = taskType switch
        {
            "Task" => Task.FromException(lost),
            "Task<int>" => Task.FromException<int>(lost),
            "Task<object>" => Task.FromException<object>(lost),
            _ => throw new ArgumentOutOfRangeException(nameof(taskType)),
        };
    }
}
