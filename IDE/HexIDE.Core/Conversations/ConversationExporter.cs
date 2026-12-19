using System.Text;
using System.Text.Json;
using HexIDE.Redaction;

namespace HexIDE.Conversations;

/// <summary>What an export produced, ready for a caller to write wherever it writes things.</summary>
/// <param name="Manifest">The description of the capture: limits, losses, and the envelope table.</param>
/// <param name="Messages">One line per frame, in the order they happened.</param>
/// <param name="Lines">
/// How many lines <paramref name="Messages"/> holds. One per frame — which is one per envelope, plus one
/// for each answer, since a response is half of an entry rather than an entry and still crossed the wire.
/// </param>
/// <param name="BodiesPresent">Lines that are a real protocol message.</param>
/// <param name="BodiesAbsent">Lines standing in for an envelope whose body was never kept or has gone.</param>
/// <param name="BodiesReserialized">
/// Whole bodies that had to be compacted onto one line, so a reader knows those are not byte-exact.
/// </param>
/// <param name="NamesReplaced">
/// How many distinct real values were given pseudonyms.
///
/// <para>
/// Carried here as well as in the manifest so that anything shown to the reader before the file is written
/// — a preview, a disclosure — states the same number the file will, from the same place. Two counts
/// derived separately are two counts that can disagree, and the one on screen is the one a decision is
/// made on.
/// </para>
/// </param>
/// <param name="Pseudonymised">
/// Whether the redaction was applied at all. Stated rather than assumed, because an export that does not
/// say is worse than one that never redacted: the reader cannot tell which they are holding.
/// </param>
public sealed record ConversationExport(
    string Manifest,
    string Messages,
    int Lines,
    int BodiesPresent,
    int BodiesAbsent,
    int BodiesReserialized,
    long NamesReplaced = 0,
    bool Pseudonymised = false);

/// <summary>
/// Writes a capture out as protocol JSON, one message per line, plus a manifest.
/// </summary>
/// <remarks>
/// <b>Why this format and not a richer one.</b> It needs no decoder, it greps and it pipes, it survives a
/// message this client could not decode — which is exactly when an export matters — and it replays straight
/// into this project's own pipe-pair tests. The archived Microsoft LSP Inspector's envelope was considered
/// and rejected: the viewer no longer exists, and its published format and its reference implementation
/// disagree about the message-type strings, so adopting it would inherit an inconsistency that later reads
/// as a HexIDE defect. A SQLite schema whose own authors decline to stabilise it was rejected too.
///
/// <para>
/// <b>Two files rather than one, because a message alone is not the finding.</b> Latency, size, direction
/// and outcome live in the envelope, and for a server author latency is the difference between a bug report
/// and an anecdote. Folding that metadata into each line would stop the lines being protocol messages,
/// which is the one property that makes this format worth choosing. So the manifest carries the envelope
/// table and each row names the <em>line number</em> its body is on — exact, and greppable with
/// <c>sed -n '42p'</c>.
/// </para>
///
/// <para>
/// <b>Every envelope gets a line, including the ones with nothing to show.</b> A file that silently omitted
/// them would read exactly like a conversation that never contained them, which is the failure this design
/// refuses everywhere else. Those lines are valid JSON under a <c>hexide</c> key rather than a
/// <c>jsonrpc</c> one, so a replayer can tell them apart with a single field test and the counts in the
/// manifest say how many there were.
/// </para>
///
/// <para>
/// <b>And so does every answer, which is a line per FRAME rather than per envelope.</b> A response
/// completes its request instead of becoming an entry — that is right for a timeline read in order, and it
/// was wrong here: a file claiming to be the conversation, offered for replay, contained not one reply. So
/// an answer gets its own line and its own manifest row, marked <c>answerTo</c>, carrying the request's
/// method and id because on the wire a response has neither.
/// </para>
/// </remarks>
public static class ConversationExporter
{
    /// <summary>The format's own version, so a reader can tell what it is holding.</summary>
    public const int FormatVersion = 1;

    /// <param name="log">The capture. Drained first, so an export never races the pump.</param>
    /// <param name="redactor">
    /// Applied to every body and every URI on the way out. Its state is recorded in the manifest, because
    /// an export that does not say whether it was redacted is worse than one that never was: the reader
    /// cannot tell which they are holding.
    /// </param>
    /// <param name="connectionId">One connection, or null for the whole interleaved timeline.</param>
    /// <param name="unobservable">
    /// Per connection, what its transport cannot show — a named pipe HexIDE did not spawn has no process
    /// or standard error, a WebSocket has no stream at all. Carried here because the capture does not hold
    /// it and an export without it invites a reader to conclude nothing happened.
    /// </param>
    public static async Task<ConversationExport> ExportAsync(
        ConversationLog log,
        ConversationRedactor redactor,
        string? connectionId = null,
        IReadOnlyDictionary<string, string?>? unobservable = null,
        TimeProvider? clock = null)
    {
        await log.DrainAsync().ConfigureAwait(false);

        var envelopes = log.Snapshot(connectionId);
        var messages = new StringBuilder();
        var rows = new List<Row>(envelopes.Count);

        var present = 0;
        var absent = 0;
        var reserialized = 0;

        // Read against its own method, or for a reply, the request's. A reply names none of its own, and the
        // client's reply to workspace/configuration is one of the places a server's settings go (#7114). A debug
        // session's launch configuration rides in a request, under arguments (#7118).
        string LineFor(StoredBody? body, string? method, bool isAnswer)
        {
            if (body is null)
            {
                absent++;
                return """{"hexide":"no-body"}""";
            }

            var halves = redactor.Message(
                Encoding.UTF8.GetString(body.Head),
                body.Tail is null ? null : Encoding.UTF8.GetString(body.Tail),
                method, isAnswer);

            if (halves is not { } shared)
            {
                // Configuration a user wrote that can't be read whole doesn't leave at all: a token in it would
                // pass the text rule untouched. Counted as absent, as a truncated body is.
                absent++;
                return ConversationRedactor.WithheldBody;
            }

            if (body.IsTruncated)
            {
                // A truncated body is not a protocol message and must not pretend to be one. Joining the
                // head to the tail would produce something that parses and is a lie about what crossed the
                // wire; stating both halves and the true length is the honest shape, and it is the
                // precedent the automation driver already sets for truncated output.
                absent++;
                return Truncated(body, shared.Head, shared.Tail!);
            }

            var text = shared.Head;
            if (text.AsSpan().IndexOfAny('\n', '\r') >= 0)
            {
                // A newline outside a string is insignificant whitespace in JSON, so compacting is
                // lossless as far as the message is concerned — but it is no longer the exact bytes,
                // and the manifest says so rather than letting a reader assume otherwise.
                text = Compacted(text);
                reserialized++;
            }

            present++;
            return text;
        }

        foreach (var envelope in envelopes)
        {
            messages.Append(LineFor(log.Body(envelope.ConnectionId, envelope.Sequence), envelope.Method, isAnswer: false))
                .Append('\n');
            rows.Add(new Row(envelope, rows.Count + 1, IsAnswer: false));

            // A RESPONSE GETS ITS OWN LINE even though it has no envelope of its own, and it has to.
            // This format's whole claim is that it replays into a client, and a conversation with every
            // reply missing replays into nothing — the requests would hang. The envelope table stays one
            // row per line, so the answer's row names the request it belongs to rather than pretending
            // to be an entry in the timeline.
            if (envelope.AnswerSequence is not { } answer) continue;

            messages.Append(LineFor(log.Body(envelope.ConnectionId, answer), envelope.Method, isAnswer: true)).Append('\n');
            rows.Add(new Row(envelope, rows.Count + 1, IsAnswer: true));
        }

        return new ConversationExport(
            Manifest: WriteManifest(log, redactor, rows, unobservable, clock ?? TimeProvider.System,
                                    present, absent, reserialized),
            Messages: messages.ToString(),
            Lines: rows.Count,
            BodiesPresent: present,
            BodiesAbsent: absent,
            BodiesReserialized: reserialized,
            // Read AFTER the walk, not before: a pseudonym is assigned the first time its value is seen,
            // so the count only means anything once every body has been through the redactor.
            NamesReplaced: redactor.NamedValues,
            Pseudonymised: redactor.IsPseudonymising);
    }

    /// <param name="IsAnswer">
    /// True when this row describes the reply half of <paramref name="Envelope"/> rather than the entry
    /// itself. The two share an envelope because a response never had one of its own.
    /// </param>
    private readonly record struct Row(ConversationEnvelope Envelope, int Line, bool IsAnswer);

    private static ConversationDirection Opposite(ConversationDirection direction) => direction switch
    {
        ConversationDirection.Sent => ConversationDirection.Received,
        ConversationDirection.Received => ConversationDirection.Sent,
        _ => direction,
    };

    /// <summary>What kind of frame the answer was, read back from how the request ended.</summary>
    private static ConversationEntryKind AnswerKind(ConversationEnvelope envelope) =>
        envelope.Outcome == ConversationOutcome.Failed
            ? ConversationEntryKind.ErrorResponse
            : ConversationEntryKind.Response;

    private static string Truncated(StoredBody body, string head, string tail)
    {
        var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("hexide", "truncated");
            writer.WriteNumber("trueLength", body.TrueLength);
            writer.WriteString("head", head);
            writer.WriteString("tail", tail);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    private static string Compacted(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var buffer = new MemoryStream();
            using (var writer = new Utf8JsonWriter(buffer)) document.WriteTo(writer);
            return Encoding.UTF8.GetString(buffer.ToArray());
        }
        catch (JsonException)
        {
            // A body this client could not decode is precisely when an export earns its keep, so it still
            // goes out — flattened rather than dropped, and still on one line.
            return json.Replace('\r', ' ').Replace('\n', ' ');
        }
    }

    private static string WriteManifest(
        ConversationLog log,
        ConversationRedactor redactor,
        List<Row> rows,
        IReadOnlyDictionary<string, string?>? unobservable,
        TimeProvider clock,
        int present,
        int absent,
        int reserialized)
    {
        var buffer = new MemoryStream();
        var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true });

        writer.WriteStartObject();

        writer.WriteStartObject("hexide");
        writer.WriteString("export", "language-server-conversation");
        writer.WriteNumber("formatVersion", FormatVersion);
        writer.WriteString("exportedAt", clock.GetUtcNow().ToString("O"));
        writer.WriteEndObject();

        writer.WriteStartObject("redaction");
        writer.WriteBoolean("pseudonymised", redactor.IsPseudonymising);
        writer.WriteNumber("distinctValuesNamed", redactor.NamedValues);
        writer.WriteString("note", redactor.IsPseudonymising
            ? "Document URIs and complete JSON path fields have been replaced "
            + "with stable session pseudonyms, segment by segment, so the shape of a path survives. File "
            + "extensions and Windows drive letters are kept: routing is by extension, and a drive "
            + "letter's case is diagnostic. A document with no file on disk is named "
            + "untitled:<project>/<document>, and both of those segments are replaced too. Two names "
            + "differing only in capitalisation were two different strings and have two different "
            + "pseudonyms. Arbitrary launch fields, variable values, expressions, source text and free-form "
            + "output or diagnostics may still contain identifying content. This is not full anonymisation."
            : "NOT REDACTED. Real document names, real paths and real server launch configuration are "
            + "present, including anything a command-line argument carried.");
        writer.WriteEndObject();

        writer.WriteStartObject("limits");
        writer.WriteNumber("envelopeEntries", log.Limits.EnvelopeEntries);
        writer.WriteNumber("prologueEntries", log.Limits.PrologueEntries);
        writer.WriteNumber("payloadBytesPerConnection", log.Limits.PayloadBytesPerConnection);
        writer.WriteNumber("globalPayloadBytes", log.Limits.GlobalPayloadBytes);
        writer.WriteNumber("frameBytes", log.Limits.FrameBytes);
        writer.WriteEndObject();

        writer.WriteStartObject("messages");
        writer.WriteNumber("lines", rows.Count);
        writer.WriteNumber("bodiesPresent", present);
        writer.WriteNumber("bodiesAbsent", absent);
        writer.WriteNumber("bodiesReserialized", reserialized);
        writer.WriteEndObject();

        // Losses, stated rather than left to be inferred from a short file. Per connection, because one
        // number across several servers reports a loss nobody can attribute.
        writer.WriteStartArray("connections");
        foreach (var id in rows.Select(r => r.Envelope.ConnectionId).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            var (droppedEnvelopes, droppedBodies, refusedBodies) = log.Losses(id);

            var limits = log.LimitsFor(id);

            writer.WriteStartObject();
            writer.WriteString("id", id);

            // Per connection, because a server may have its own budget. A reader looking at a short
            // timeline cannot otherwise tell whether little happened or the budget was small.
            writer.WriteStartObject("limits");
            writer.WriteNumber("envelopeEntries", limits.EnvelopeEntries);
            writer.WriteNumber("prologueEntries", limits.PrologueEntries);
            writer.WriteNumber("payloadBytes", limits.PayloadBytesPerConnection);
            writer.WriteNumber("frameBytes", limits.FrameBytes);
            writer.WriteEndObject();

            writer.WriteNumber("envelopesDropped", droppedEnvelopes);
            writer.WriteNumber("bodiesEvicted", droppedBodies);
            writer.WriteNumber("bodiesRefused", refusedBodies);

            if (unobservable is not null && unobservable.TryGetValue(id, out var note) && note is not null)
                writer.WriteString("unobservable", note);

            writer.WriteEndObject();
        }

        writer.WriteEndArray();

        writer.WriteNumber("framesTheCaptureCouldNotKeepUpWith", log.QueueDropped);

        // Per-row attribution of a missing body is not available yet: the capture knows how many bodies
        // were evicted and how many were refused for want of room, but not which happened to any one
        // envelope, and an unarmed frame isn't counted at all. Said here rather than guessed, and it is one of the open questions the design
        // record names.
        writer.WriteString("missingBodyAttribution",
            "Aggregate only. A line reading no-body was not armed for, was refused for want of room, or has "
          + "since been evicted; the counts above say how many were refused and evicted, not which.");

        writer.WriteStartArray("envelopes");
        foreach (var (envelope, line, isAnswer) in rows)
        {
            writer.WriteStartObject();

            // An answer borrows almost everything from the request: it has no method of its own on the
            // wire, only an id, and the pairing is the whole of what identifies it. What it does NOT
            // borrow is direction — a reply travels the other way — and stating that wrongly would make
            // the file lie about who said what.
            writer.WriteNumber("sequence", isAnswer ? envelope.AnswerSequence!.Value : envelope.Sequence);
            writer.WriteNumber("line", line);
            writer.WriteString("connection", envelope.ConnectionId);
            writer.WriteString("at", envelope.Timestamp.ToString("O"));
            writer.WriteString("direction", (isAnswer ? Opposite(envelope.Direction) : envelope.Direction).ToString());
            writer.WriteString("kind", (isAnswer ? AnswerKind(envelope) : envelope.Kind).ToString());

            if (envelope.Method is { } method) writer.WriteString("method", method);
            if (envelope.CorrelationId is { } id) writer.WriteString("id", id);

            if (isAnswer)
            {
                writer.WriteNumber("answerTo", envelope.Sequence);
                writer.WriteNumber("bytes", envelope.AnswerSizeBytes ?? 0);
                writer.WriteEndObject();
                continue;
            }

            writer.WriteNumber("bytes", envelope.SizeBytes);

            if (envelope.Outcome != ConversationOutcome.None)
                writer.WriteString("outcome", envelope.Outcome.ToString());

            if (envelope.Elapsed is { } elapsed)
                writer.WriteNumber("elapsedMs", elapsed.TotalMilliseconds);

            if (envelope.AnswerSequence is { } answer) writer.WriteNumber("answerSequence", answer);
            if (envelope.AnswerSizeBytes is { } answerBytes) writer.WriteNumber("answerBytes", answerBytes);

            // A detail is a short human-readable note: an exit code, a capability name, a line of
            // standard error. The redactor catches a `file:` URI in it and nothing else — a bare path in a
            // crash stack is not recognised, because recognising one would mean the content-agnostic sweep
            // this design rejects. A real limit, and the preview is what is meant to catch it.
            if (envelope.Fault) writer.WriteBoolean("fault", true);

            if (envelope.Detail is { } detail) writer.WriteString("detail", redactor.Body(detail));

            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
        writer.Flush();

        return Encoding.UTF8.GetString(buffer.ToArray());
    }
}
