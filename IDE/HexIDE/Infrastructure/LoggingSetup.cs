using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Serilog;
using Serilog.Events;
using Serilog.Extensions.Logging;

namespace HexIDE.Infrastructure;

/// <summary>
/// Centralized Serilog configuration for the HexIDE IDE process.
/// Log files are written to {LocalAppData}/HexIDE/logs/ide/.
/// </summary>
public static class LoggingSetup
{
    private const string OutputTemplate =
        "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {Message:lj}{NewLine}{Exception}";

    // Bound each session to 10 MB per part x 5 parts = 50 MB. Cross-session retention keeps
    // at least seven sessions and every session modified within seven days (#1307).
    // A part fills, the sink rolls to the next one, and Serilog drops the session's OLDEST part.
    // Without rolling a full part simply stops accepting events for the life of the process —
    // silently, with nothing in the file and nothing on Serilog's SelfLog — so the tail of the
    // session is lost, which is the end a post-mortem reader opens the file at (#357).
    private const long PartSizeLimitBytes = 10 * 1024 * 1024; // 10 MB
    private const int RetainedPartsPerSession = 5;            // => 50 MB per session
    private const int RetainedSessionCount = 7;               // minimum session count
    private const int RetainedSessionDays = 7;

    /// <summary>File name prefix shared by every IDE session log, including its rolled parts.</summary>
    private const string LogFilePrefix = "ide-";

    /// <summary>
    /// The <see cref="ILoggerFactory"/> backed by Serilog.
    /// Available after <see cref="Initialise"/> has been called.
    /// Used by Pure.DI to produce <see cref="ILogger{T}"/> instances.
    /// </summary>
    public static ILoggerFactory LoggerFactory { get; private set; } = NullLoggerFactory.Instance;

    /// <summary>
    /// Configures the global Serilog logger and the MEL <see cref="ILoggerFactory"/>.
    /// Call once at application startup, before DI initialisation.
    /// Each IDE session creates a new log file with a unique timestamp.
    /// </summary>
    public static void Initialise()
    {
        var logDir = GetLogDirectory("ide");
        var minLevel = GetMinimumLevel();
        var sessionStamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        var logPath = Path.Combine(logDir, $"{LogFilePrefix}{sessionStamp}.log");

        var serilogLogger = BuildConfiguration(logPath, minLevel).CreateLogger();

        // Set the static Serilog logger for use in static contexts (e.g. ListenErrors)
        Log.Logger = serilogLogger;

        // Create the MEL ILoggerFactory so Pure.DI can produce ILogger<T> instances
        LoggerFactory = new SerilogLoggerFactory(serilogLogger);

        // Prune stale sessions beyond the floor, each with all of its rolled parts
        PruneOldLogs(logDir, LogFilePrefix, RetainedSessionCount);
    }

    internal static void EnsureInitialised()
    {
        if (LoggerFactory == NullLoggerFactory.Instance)
            Initialise();
    }

    /// <summary>
    /// Builds the production file-sink configuration. Extracted so a test can drive the real shape
    /// with a small size limit instead of restating it; the defaults are the shipped values.
    /// </summary>
    internal static LoggerConfiguration BuildConfiguration(
        string logPath,
        LogEventLevel minimumLevel,
        long partSizeLimitBytes = PartSizeLimitBytes,
        int retainedPartsPerSession = RetainedPartsPerSession)
    {
        return new LoggerConfiguration()
            .MinimumLevel.Is(minimumLevel)
            .WriteTo.File(
                path: logPath,
                fileSizeLimitBytes: partSizeLimitBytes,
                rollOnFileSizeLimit: true,
                retainedFileCountLimit: retainedPartsPerSession,
                outputTemplate: OutputTemplate,
                shared: false);
    }

    private static readonly object TraceGate = new();

    /// <summary>Forwards process-wide Trace output to the current logger, leaving other listeners in place.</summary>
    internal static void ForwardTrace()
    {
        lock (TraceGate)
        {
            foreach (TraceListener listener in Trace.Listeners)
                if (listener is SerilogTraceListener) return;
            Trace.Listeners.Add(new SerilogTraceListener());
        }
    }

    private sealed class SerilogTraceListener : TraceListener
    {
        private readonly StringBuilder pending = new();

        public override void Write(string? message)
        {
            try { pending.Append(message); }
            catch { /* Diagnostics must never fail the caller. */ }
        }

        public override void WriteLine(string? message)
        {
            try
            {
                pending.Append(message);
                var line = pending.ToString();
                pending.Clear();
                Record(TraceEventType.Verbose, line);
            }
            catch { /* Diagnostics must never fail the caller. */ }
        }

        public override void TraceEvent(TraceEventCache? eventCache, string source, TraceEventType eventType,
            int id, string? message) => Record(eventType, message);

        public override void TraceEvent(TraceEventCache? eventCache, string source, TraceEventType eventType,
            int id, string? format, params object?[]? args)
        {
            try
            {
                Record(eventType, args == null ? format : string.Format(CultureInfo.InvariantCulture, format ?? "", args));
            }
            catch { /* A malformed format string must not fail the caller either. */ }
        }

        private static void Record(TraceEventType eventType, string? message)
        {
            try
            {
                var logger = Log.Logger;
                if (eventType is TraceEventType.Critical or TraceEventType.Error or TraceEventType.Warning)
                {
                    var assembly = WriterAssembly();
                    if (assembly != null)
                        logger.Warning("[{TraceSource:l}] {TraceMessage:l}", assembly, message);
                    else
                        logger.Warning("{TraceMessage:l}", message);
                }
                else
                    logger.Debug("{TraceMessage:l}", message);
            }
            catch { /* A logging failure must not escape into the code that traced. */ }
        }

        private static string? WriterAssembly()
        {
            foreach (var frame in new StackTrace().GetFrames())
            {
                var type = frame.GetMethod()?.DeclaringType;
                if (type == null || type == typeof(SerilogTraceListener)
                    || type.Namespace == "System.Diagnostics"
                    || type.Namespace?.StartsWith("System.Diagnostics.", StringComparison.Ordinal) == true)
                    continue;
                return type.Assembly.GetName().Name;
            }
            return null;
        }
    }

    private static int s_observingCrashes;

    /// <summary>
    /// Writes an exception nothing caught into the log, and flushes it before the process ends.
    /// Call once, after <see cref="Initialise"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Before this, a crash left the log ending cleanly: the only record of the exception was the Windows
    /// Application event log, and there is none on Linux or macOS. An automation caller saw only "Unable to
    /// connect" (#643).
    /// </para>
    /// <para>
    /// <b>This observes and never handles.</b> A crash still crashes exactly as before: nothing here marks an
    /// exception handled or a task exception observed, because an IDE kept alive in an unknown state is worse
    /// than one that stopped. It cannot catch what never reaches managed code. The render-thread
    /// <c>MissingMethodException</c> recorded in CLAUDE.md, which killed the process on paint, reached nothing
    /// Serilog could write.
    /// </para>
    /// </remarks>
    public static void ObserveCrashes()
    {
        if (Interlocked.Exchange(ref s_observingCrashes, 1) == 1) return;
        AppDomain.CurrentDomain.UnhandledException += (_, e) => RecordUnhandled(e.ExceptionObject, e.IsTerminating);
        TaskScheduler.UnobservedTaskException += (_, e) => RecordUnobserved(e.Exception);
    }

    /// <summary>Logs an exception nothing caught, with its full detail, flushing when the process is ending.</summary>
    internal static void RecordUnhandled(object? exceptionObject, bool isTerminating)
    {
        try
        {
            Log.Fatal(exceptionObject as Exception,
                "Unhandled exception ({ExceptionType}){Ending}",
                exceptionObject?.GetType().FullName ?? "null",
                isTerminating ? "; the process is ending" : "");
            // The process ends when this handler returns, so the file sink's buffer must be written now.
            if (isTerminating) Log.CloseAndFlush();
        }
        catch
        {
            // A handler that throws while the process is dying hides the exception it was called for.
        }
    }

    /// <summary>The message <see cref="RecordUnobserved"/> logs, which a test's captured log tells apart by it (#4809).</summary>
    internal const string UnobservedTaskMessage = "A task faulted and nothing observed its exception";

    /// <summary>Logs a faulted task nobody observed. It is left unobserved, so nothing changes but the log.</summary>
    internal static void RecordUnobserved(AggregateException exception)
    {
        try
        {
            Log.Error(exception, UnobservedTaskMessage);
        }
        catch
        {
            // As above: logging must not add a failure of its own.
        }
    }

    /// <summary>
    /// Flushes and closes the Serilog pipeline. Call on application shutdown.
    /// </summary>
    public static void Shutdown()
    {
        Log.CloseAndFlush();
        (LoggerFactory as IDisposable)?.Dispose();
        LoggerFactory = NullLoggerFactory.Instance;
    }

    /// <summary>
    /// Returns the cross-platform log directory for the given subsystem.
    /// Creates the directory if it does not exist.
    /// </summary>
    public static string GetLogDirectory(string subsystem)
    {
        var logDir = Path.Combine(HexIDE.IDE.Distribution.LogsDirectory, subsystem);
        Directory.CreateDirectory(logDir);
        return logDir;
    }

    /// <summary>
    /// Reads HEXIDE_LOG_LEVEL environment variable to override the default log level.
    /// Supported values: Verbose, Debug, Information (default), Warning, Error, Fatal.
    /// </summary>
    private static LogEventLevel GetMinimumLevel()
    {
        var envLevel = Environment.GetEnvironmentVariable("HEXIDE_LOG_LEVEL");
        if (!string.IsNullOrWhiteSpace(envLevel) &&
            Enum.TryParse<LogEventLevel>(envLevel, ignoreCase: true, out var parsed))
        {
            return parsed;
        }
        return LogEventLevel.Information;
    }

    /// <summary>
    /// Deletes old log files in the directory, keeping the most recent
    /// <paramref name="keepSessions"/> <em>sessions</em> — every rolled part of a retained session
    /// is kept. A session is deleted only when its newest part is older than seven days.
    /// </summary>
    /// <remarks>
    /// Counting files here rather than sessions is what makes rolling and retention collide: one
    /// busy session produces several parts, which a file count reads as several sessions, so the
    /// next startup deletes that session's own opening part while claiming to have kept seven
    /// sessions' worth of history.
    /// </remarks>
    internal static void PruneOldLogs(string directory, string prefix, int keepSessions)
    {
        try
        {
            var cutoff = DateTime.UtcNow.AddDays(-RetainedSessionDays);
            var staleSessions = new DirectoryInfo(directory)
                .GetFiles(prefix + "*.log")
                .GroupBy(f => SessionKeyOf(f.Name, prefix), StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(g => g.Key, StringComparer.OrdinalIgnoreCase)
                .Skip(keepSessions)
                .Where(g => g.All(f => f.LastWriteTimeUtc < cutoff));

            foreach (var session in staleSessions)
            {
                foreach (var file in session)
                {
                    try { file.Delete(); }
                    catch { /* best effort */ }
                }
            }
        }
        catch
        {
            // Don't let log cleanup prevent app startup
        }
    }

    /// <summary>
    /// Reduces a log file name to the session it belongs to. Serilog's roller appends
    /// <c>_001</c>, <c>_002</c>… to the configured name, so <c>ide-20260911-120000.log</c> and
    /// <c>ide-20260911-120000_003.log</c> are two parts of one session and share a key.
    /// </summary>
    /// <remarks>
    /// The key is the session's own timestamp, which sorts chronologically as text, so pruning does
    /// not depend on <c>CreationTimeUtc</c> — a value Windows will happily copy from a deleted file
    /// of the same name onto its replacement.
    /// </remarks>
    internal static string SessionKeyOf(string fileName, string prefix)
    {
        var stem = Path.GetFileNameWithoutExtension(fileName);
        if (stem.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            stem = stem[prefix.Length..];
        }

        var underscore = stem.LastIndexOf('_');
        if (underscore <= 0 || underscore == stem.Length - 1)
        {
            return stem;
        }

        foreach (var c in stem.AsSpan(underscore + 1))
        {
            if (!char.IsAsciiDigit(c))
            {
                return stem;
            }
        }

        return stem[..underscore];
    }
}
