using System.Reflection;
using StreamJsonRpc;
using StreamJsonRpc.Protocol;
using Xunit.v3;

[assembly: HexIDE.Tests.Infrastructure.UnobservedTaskProbe]

namespace HexIDE.Tests.Infrastructure;

/// <summary>
/// Set HEXIDE_UNOBSERVED_PROBE to a file to append unobserved task exceptions after each test.
/// Forces two collection/finalizer cycles; attribution can land one test late when work outlives its test.
/// Does nothing when the variable is unset. This diagnostic is opt-in, not a CI guard.
/// One StreamJsonRpc fault that no caller can observe is left out; see <see cref="IsKnownStreamJsonRpcLeak"/>.
/// </summary>
public sealed class UnobservedTaskProbe : BeforeAfterTestAttribute
{
    /// <summary>The StreamJsonRpc release whose leak <see cref="IsKnownStreamJsonRpcLeak"/> leaves out.</summary>
    internal const string StreamJsonRpcLeakVersion = "2.26.150";

    private static readonly object Gate = new();
    private static bool subscribed;
    private static string? output;
    private static string displayName = "";

    /// <summary>The loaded StreamJsonRpc's release, without its build metadata: "2.26.150" for "2.26.150+aac34050e5.RR".</summary>
    internal static string? LoadedStreamJsonRpcVersion { get; } =
        typeof(JsonRpc).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0];

    public override void Before(MethodInfo methodUnderTest, IXunitTest test)
    {
        lock (Gate)
        {
            output = Environment.GetEnvironmentVariable("HEXIDE_UNOBSERVED_PROBE");
            displayName = test.TestDisplayName;
            if (string.IsNullOrEmpty(output) || subscribed) return;
            TaskScheduler.UnobservedTaskException += Record;
            subscribed = true;
        }
    }

    public override void After(MethodInfo methodUnderTest, IXunitTest test)
    {
        if (string.IsNullOrEmpty(output)) return;
        for (var i = 0; i < 2; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
    }

    /// <summary>
    /// StreamJsonRpc 2.26.150 registers a request's TaskCompletionSource&lt;JsonRpcMessage&gt; before sending it. When
    /// the connection drops during the send, disconnecting faults that task with a ConnectionLostException it never
    /// throws, so the exception has no stack. The send then fails, and its catch rethrows without reading the task
    /// (JsonRpc.cs#L2381-L2390 at aac34050e5; microsoft/vs-streamjsonrpc#1613). A server process that exits while
    /// `initialize` is being written, as AddinServerTrustTests' does, leaves one, and no caller can observe it (#4833).
    /// Only that exact shape is left out: a ConnectionLostException on any other task, or one that was thrown, is still
    /// recorded. The match is tied to the release measured, so after a StreamJsonRpc bump it no longer applies and
    /// <c>The_exclusion_names_the_loaded_StreamJsonRpc</c> fails until that upstream issue has been checked.
    /// </summary>
    internal static bool IsKnownStreamJsonRpcLeak(object? sender, AggregateException exception, string? loadedVersion) =>
        loadedVersion == StreamJsonRpcLeakVersion
        && sender?.GetType() == typeof(Task<JsonRpcMessage>)
        && exception.InnerExceptions.Count > 0
        && exception.InnerExceptions.All(e => e.GetType() == typeof(ConnectionLostException) && e.StackTrace is null);

    private static void Record(object? sender, UnobservedTaskExceptionEventArgs args)
    {
        lock (Gate)
        {
            if (!string.IsNullOrEmpty(output) && !IsKnownStreamJsonRpcLeak(sender, args.Exception, LoadedStreamJsonRpcVersion))
                File.AppendAllText(output, $"=== after {displayName}{Environment.NewLine}{args.Exception}{Environment.NewLine}");
        }
    }
}
