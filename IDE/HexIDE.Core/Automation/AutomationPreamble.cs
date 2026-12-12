using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace HexIDE.Automation;

/// <summary>
/// The one line a client sends when it opens the automation pipe, and the one line the IDE answers, before any MCP
/// message (#6843). The client asks either to <see cref="PreambleKind.Connect"/>, after which the connection carries
/// MCP to the automation add-in, or for <see cref="PreambleKind.Health"/>, which the IDE answers itself before closing.
/// Each line is a JSON object ending in a newline, at most <see cref="MaxBytes"/> bytes, and the IDE waits at most
/// <see cref="Timeout"/> for it, so a client that stops halfway stalls only its own connection.
/// </summary>
internal static class AutomationPreamble
{
    internal const string Protocol = "hexide-automation/1";
    internal const int MaxBytes = 512;
    internal static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);

    internal enum PreambleKind { Connect, Health }

    internal sealed record Request(PreambleKind Kind, string Session);

    /// <param name="ProcessId">The IDE's process ID.</param>
    /// <param name="Session">The session the IDE serves.</param>
    /// <param name="Serving">Whether the automation add-in takes the connection.</param>
    /// <param name="Refusal">Why the IDE won't take it, in words a client can show; <see langword="null"/> when it will.</param>
    internal sealed record Reply(int ProcessId, string Session, bool Serving, string? Refusal);

    internal static byte[] Format(Request request) => Line(writer =>
    {
        writer.WriteString("protocol", Protocol);
        writer.WriteString("kind", request.Kind == PreambleKind.Connect ? "connect" : "health");
        writer.WriteString("session", request.Session);
    });

    internal static byte[] Format(Reply reply) => Line(writer =>
    {
        writer.WriteString("protocol", Protocol);
        writer.WriteNumber("pid", reply.ProcessId);
        writer.WriteString("session", reply.Session);
        writer.WriteBoolean("serving", reply.Serving);
        if (reply.Refusal is not null)
            writer.WriteString("refusal", reply.Refusal);
    });

    /// <summary>
    /// The request in <paramref name="line"/>, or <see langword="null"/> for anything else: another protocol, an unknown
    /// kind, an invalid session, a missing or extra property, or text that isn't one JSON object.
    /// </summary>
    internal static Request? ParseRequest(ReadOnlySpan<byte> line)
    {
        if (Parse(line) is not { } root)
            return null;
        using (root)
        {
            var element = root.RootElement;
            if (!HasExactly(element, "protocol", "kind", "session")
                || Text(element, "protocol") != Protocol
                || Text(element, "session") is not { } session || !AutomationEndpoint.IsValidSession(session))
                return null;
            return Text(element, "kind") switch
            {
                "connect" => new Request(PreambleKind.Connect, session),
                "health" => new Request(PreambleKind.Health, session),
                _ => null,
            };
        }
    }

    /// <summary>The reply in <paramref name="line"/>, or <see langword="null"/> if it isn't one.</summary>
    internal static Reply? ParseReply(ReadOnlySpan<byte> line)
    {
        if (Parse(line) is not { } root)
            return null;
        using (root)
        {
            var element = root.RootElement;
            if (Text(element, "protocol") != Protocol
                || !element.TryGetProperty("pid", out var pid) || pid.ValueKind != JsonValueKind.Number || !pid.TryGetInt32(out var processId)
                || Text(element, "session") is not { } session
                || !element.TryGetProperty("serving", out var serving) || serving.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                return null;
            return new Reply(processId, session, serving.GetBoolean(), Text(element, "refusal"));
        }
    }

    /// <summary>
    /// Reads one line, without the newline, a byte at a time so that nothing after it is consumed. Returns
    /// <see langword="null"/> when the stream ends first, the line passes <paramref name="maxBytes"/>, or
    /// <paramref name="timeout"/> elapses.
    /// </summary>
    internal static async Task<byte[]?> ReadLineAsync(Stream stream, CancellationToken cancellation, int maxBytes = MaxBytes,
        TimeSpan? timeout = null)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        deadline.CancelAfter(timeout ?? Timeout);
        var line = new MemoryStream();
        var one = new byte[1];
        try
        {
            while (true)
            {
                if (await stream.ReadAsync(one, deadline.Token).ConfigureAwait(false) == 0)
                    return null;
                if (one[0] == (byte)'\n')
                    return line.ToArray();
                if (line.Length == maxBytes)
                    return null;
                line.WriteByte(one[0]);
            }
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            return null;
        }
    }

    private static byte[] Line(Action<Utf8JsonWriter> write)
    {
        var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            write(writer);
            writer.WriteEndObject();
        }
        buffer.WriteByte((byte)'\n');
        return buffer.ToArray();
    }

    private static JsonDocument? Parse(ReadOnlySpan<byte> line)
    {
        if (line.Length is 0 or > MaxBytes)
            return null;
        try
        {
            var document = JsonDocument.Parse(line.ToArray());
            if (document.RootElement.ValueKind == JsonValueKind.Object)
                return document;
            document.Dispose();
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool HasExactly(JsonElement element, params string[] names)
    {
        var count = 0;
        foreach (var property in element.EnumerateObject())
        {
            if (Array.IndexOf(names, property.Name) < 0)
                return false;
            count++;
        }
        return count == names.Length;
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    internal static string Describe(Reply reply) => Encoding.UTF8.GetString(Format(reply)).TrimEnd('\n');
}
