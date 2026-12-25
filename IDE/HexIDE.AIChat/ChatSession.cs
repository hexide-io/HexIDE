using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace HexIDE.AIChat;

/// <summary>
/// Holds the full persistent conversation log and builds the API message list
/// with sliding-window compaction.
/// </summary>
public sealed class ChatSession
{
    private readonly List<ConversationMessage> _log = [];
    private readonly List<ConversationMessage> _window = [];
    private string? _compactionSummary;

    public IReadOnlyList<ConversationMessage> Log => _log;

    /// <summary>
    /// The service the conversation was last held with, as <c>ChatViewModel.ServiceOf</c> names it. Null when that isn't
    /// known: nothing was sent yet, or the history is from before this was kept.
    /// </summary>
    public string? Service { get; set; }

    /// <summary>True when nothing was said, and there's no summary of anything said.</summary>
    public bool IsEmpty => _log.Count == 0 && _compactionSummary is null;

    public void Add(ConversationMessage message)
    {
        _log.Add(message);
        _window.Add(message);
    }

    /// <summary>
    /// Takes back <paramref name="message"/> if it's still the last one, so that sending it again doesn't say it twice.
    /// </summary>
    public bool TakeBack(ConversationMessage message)
    {
        if (_log.Count == 0 || !ReferenceEquals(_log[^1], message) || _window.Count == 0 || !ReferenceEquals(_window[^1], message))
            return false;
        _log.RemoveAt(_log.Count - 1);
        _window.RemoveAt(_window.Count - 1);
        return true;
    }

    public bool NeedsCompaction(int threshold) =>
        _window.Count(m => m.Role is "user" or "assistant") >= threshold;

    /// <summary>
    /// Removes the oldest messages from the API window, returning them for summarisation.
    /// The split point is advanced forward past any leading <c>tool</c> messages so the
    /// kept tail never begins with a tool result orphaned from its assistant/tool_calls
    /// parent — which the OpenAI API rejects.
    /// </summary>
    public IReadOnlyList<ConversationMessage> DrainForCompaction(int keepTailCount)
    {
        var boundary = Math.Max(0, _window.Count - keepTailCount);
        while (boundary < _window.Count && _window[boundary].Role == "tool")
            boundary++;

        var toSummarise = _window.Take(boundary).ToList();
        _window.RemoveRange(0, boundary);
        foreach (var message in _window) StripThinking(message.NativeContent);
        return toSummarise;
    }

    public void SetCompactionSummary(string summary) =>
        _compactionSummary = _compactionSummary is null
            ? summary
            : $"{_compactionSummary}\n\n{summary}";

    public IReadOnlyList<JsonObject> BuildApiMessages(string systemPrompt)
    {
        // Fold any compaction summary into the single system message rather than
        // injecting a synthetic user/assistant turn pair — that keeps the role
        // sequence clean regardless of what role the window starts with.
        var system = _compactionSummary is null
            ? systemPrompt
            : $"{systemPrompt}\n\n[Summary of earlier conversation]\n{_compactionSummary}";

        var messages = new List<JsonObject>
        {
            new() { ["role"] = "system", ["content"] = system }
        };

        var latestDeveloper = _window.FindLastIndex(m => m.Role == "user" && !m.FromIde);
        for (var i = 0; i < _window.Count; i++)
        {
            var message = _window[i].ToApiJson();
            if (i < latestDeveloper) StripThinking(message["anthropic_content"] as JsonArray);
            messages.Add(message);
        }
        return messages;
    }

    private static void StripThinking(JsonArray? content)
    {
        if (content is null) return;
        for (var i = content.Count - 1; i >= 0; i--)
            if (content[i]?["type"]?.GetValue<string>() is "thinking" or "redacted_thinking")
                content.RemoveAt(i);
    }

    // ── persistence ──────────────────────────────────────────────────────────

    private static readonly JsonSerializerOptions s_json = new()
    {
        WriteIndented = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public void SaveTo(string path)
    {
        try
        {
            var payload = new PersistedSession
            {
                CompactionSummary = _compactionSummary,
                Service = Service,
                Log = _log.Select(m => new PersistedMessage
                {
                    NativeContent = m.NativeContent,
                    Role = m.Role,
                    Content = m.Content,
                    ToolCallId = m.ToolCallId,
                    ToolName = m.ToolName,
                    FromIde = m.FromIde ? true : null,
                    ToolCalls = m.ToolCalls?.Select(tc => new PersistedToolCall
                    {
                        Id = tc.Id,
                        Name = tc.Name,
                        ArgumentsJson = tc.ArgumentsJson,
                    }).ToList(),
                }).ToList(),
            };
            HexIDE.IDE.AtomicFileWriter.WriteRecoverableText(path, JsonSerializer.Serialize(payload, s_json));
        }
        catch { /* best-effort */ }
    }

    public static ChatSession LoadFrom(string path)
    {
        var session = new ChatSession();
        if (!File.Exists(path)) return session;
        try
        {
            var data = JsonSerializer.Deserialize<PersistedSession>(File.ReadAllText(path), s_json);
            if (data is null) return session;

            session._compactionSummary = data.CompactionSummary;
            session.Service = data.Service;

            foreach (var entry in data.Log)
            {
                IReadOnlyList<ToolCall>? toolCalls = entry.ToolCalls?
                    .Select(t => new ToolCall(t.Id, t.Name, t.ArgumentsJson))
                    .ToList();

                var msg = new ConversationMessage(
                    entry.Role, entry.Content, toolCalls, entry.ToolCallId, entry.ToolName, entry.FromIde == true);
                msg.NativeContent = entry.NativeContent;
                session._log.Add(msg);
                session._window.Add(msg);
            }
        }
        catch { /* corrupt history — start fresh */ }
        return session;
    }

    // ── persistence DTOs (symmetric round-trip) ────────────────────────────────

    private sealed class PersistedSession
    {
        [JsonPropertyName("compactionSummary")] public string? CompactionSummary { get; set; }
        [JsonPropertyName("service")] public string? Service { get; set; }
        [JsonPropertyName("log")] public List<PersistedMessage> Log { get; set; } = [];
    }

    private sealed class PersistedMessage
    {
        [JsonPropertyName("nativeContent")] public JsonArray? NativeContent { get; set; }
        [JsonPropertyName("role")] public string Role { get; set; } = "user";
        [JsonPropertyName("content")] public string Content { get; set; } = "";
        [JsonPropertyName("toolCallId")] public string? ToolCallId { get; set; }
        [JsonPropertyName("toolName")] public string? ToolName { get; set; }
        // Null rather than false when unset, so a history without IDE notes is written exactly as before.
        [JsonPropertyName("fromIde")] public bool? FromIde { get; set; }
        [JsonPropertyName("toolCalls")] public List<PersistedToolCall>? ToolCalls { get; set; }
    }

    private sealed class PersistedToolCall
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("name")] public string Name { get; set; } = "";
        [JsonPropertyName("argumentsJson")] public string ArgumentsJson { get; set; } = "";
    }
}
