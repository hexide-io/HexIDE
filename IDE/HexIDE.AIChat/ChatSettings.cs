using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using HexIDE.Shared;

namespace HexIDE.AIChat;

public sealed class ChatSettings
{
    [JsonPropertyName("baseUrl")]
    public string BaseUrl { get; set; } = "https://api.anthropic.com/v1";

    /// <summary>The API key as stored in the settings file. Prefer an environment variable
    /// (see <see cref="ResolveApiKey"/>) so the key need not live in plaintext on disk at all.</summary>
    [JsonPropertyName("apiKey")]
    public string ApiKey { get; set; } = string.Empty;

    [JsonPropertyName("modelId")]
    public string ModelId { get; set; } = "claude-opus-5-5";

    [JsonPropertyName("maxTurnsBeforeCompaction")]
    public int MaxTurnsBeforeCompaction { get; set; } = 20;

    [JsonPropertyName("maxTokens")]
    public int MaxTokens { get; set; } = 64000;

    [JsonPropertyName("workspaceId")]
    public string? WorkspaceId { get; set; }

    [JsonPropertyName("thinking")]
    public JsonObject? Thinking { get; set; }

    [JsonPropertyName("effort")]
    public string? Effort { get; set; }

    /// <summary>
    /// The effective API key. An environment variable takes precedence over <see cref="ApiKey"/>, so the recommended
    /// setup keeps no key in the plaintext settings file at all. HEXIDE_AI_API_KEY comes first, and is for whichever
    /// service is set. ANTHROPIC_API_KEY and OPENAI_API_KEY are each for the service that issues them, and for no other.
    /// </summary>
    public string ResolveApiKey() => EnvironmentApiKey() ?? ApiKey;

    private string? EnvironmentApiKey() =>
        Read("HEXIDE_AI_API_KEY")
        ?? (IsServiceAt("api.anthropic.com") ? Read("ANTHROPIC_API_KEY") : null)
        ?? (IsServiceAt("api.openai.com") ? Read("OPENAI_API_KEY") : null);

    private static string? Read(string variable) =>
        Environment.GetEnvironmentVariable(variable) is { } value && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;

    /// <summary>Whether <see cref="BaseUrl"/> is https on exactly <paramref name="host"/>, at its usual port and with no user name.</summary>
    private bool IsServiceAt(string host) =>
        Uri.TryCreate(BaseUrl, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort
        && uri.UserInfo.Length == 0 && uri.IdnHost.Equals(host, StringComparison.OrdinalIgnoreCase);

    /// <summary>True when the key is coming from the plaintext settings file rather than an environment
    /// variable — used to surface a one-time "prefer the env var" hint.</summary>
    public bool ApiKeyIsFromPlaintextFile() => EnvironmentApiKey() is null && !string.IsNullOrEmpty(ApiKey);

    /// <summary>
    /// Why the settings file that is there can't be used, or null. Nothing is sent while this is set (#8344): the
    /// defaults name a service, and it needn't be the one the person meant.
    /// </summary>
    [JsonIgnore]
    public string? Problem { get; private init; }

    /// <summary>What the file holds under names that aren't settings.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Unknown { get; set; }

    /// <summary>The settings in <paramref name="settingsDir"/>'s file, or the defaults when there is no file.</summary>
    /// <remarks>
    /// A problem is told by its place, and never with the parser's own words: those can quote the text they stopped at,
    /// and the file may hold a key.
    /// </remarks>
    public static ChatSettings Load(string settingsDir)
    {
        var path = Path.Combine(settingsDir, "chat-settings.json");
        if (!File.Exists(path)) return new ChatSettings();
        try
        {
            var settings = JsonSerializer.Deserialize<ChatSettings>(File.ReadAllText(path));
            if (settings is null) return Unusable("it holds no settings");
            // A name starting with $, such as $schema, is for whoever edits the file.
            return settings.Unknown?.Keys.FirstOrDefault(name => !name.StartsWith('$')) is { } unknown
                ? Unusable($"it has a setting AI Chat doesn't know, '{HiddenText.Cut(unknown, 40)}'")
                : settings;
        }
        catch (JsonException ex)
        {
            return Unusable(ex.LineNumber is { } line ? $"there's a mistake at or just before line {line + 1}" : "it isn't valid JSON");
        }
        catch (Exception)
        {
            return Unusable("it can't be read");
        }

        static ChatSettings Unusable(string why) =>
            new() { Problem = $"Nothing was sent, because chat-settings.json can't be used: {why}." };
    }
}
