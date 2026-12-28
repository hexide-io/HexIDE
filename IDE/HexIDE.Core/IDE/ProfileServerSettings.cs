using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace HexIDE.IDE;

/// <summary>
/// What a profile supplies for one contributed language server: the values the server's add-in names, and nothing else.
/// </summary>
/// <remarks>
/// The settings are built up from the named values, one at a time. The profile's object is never passed on with parts taken
/// out of it, so a name written twice, or in an odd way, leaves nothing behind.
/// </remarks>
public sealed class ProfileServerSettings
{
    private readonly List<(string[] Path, JsonNode? Value)> _values = [];

    private ProfileServerSettings() { }

    /// <summary>Whether they hold text that can't be read, such as half of a surrogate pair. Nothing in them is used then.</summary>
    public bool Unreadable { get; private init; }

    /// <summary>
    /// The values the profile holds that aren't taken, as JSON Pointers. The names are the profile's own text, so they're
    /// made fit for a log before they're written to one.
    /// </summary>
    public IReadOnlyList<string> LeftOut { get; private set; } = [];

    /// <summary>Takes the values at the <paramref name="named"/> JSON Pointers from a profile's settings for a server.</summary>
    /// <exception cref="ArgumentException">One of them isn't a JSON Pointer to a setting.</exception>
    public static ProfileServerSettings Take(JsonElement settings, IEnumerable<string> named)
    {
        var paths = named.Select(PathOf).ToList();
        var result = new ProfileServerSettings();
        try
        {
            var taken = new HashSet<string>(StringComparer.Ordinal);
            foreach (var path in paths)
            {
                if (Find(settings, path) is not { } value || !TryCopy(value, out var copy))
                    continue;
                if (taken.Add(PointerTo(path)))
                    result._values.Add((path, copy));
            }
            result.LeftOut = Values(settings, "").Where(pointer => !taken.Contains(pointer)).Distinct(StringComparer.Ordinal).ToList();
            return result;
        }
        catch (InvalidOperationException)
        {
            return new ProfileServerSettings { Unreadable = true };
        }
    }

    /// <summary>
    /// Puts the values taken into the add-in's own settings for its server. Where the add-in has an object and the profile a
    /// single value, or the other way round, the add-in's stays.
    /// </summary>
    public JsonElement? Over(JsonElement? own)
    {
        if (_values.Count == 0)
            return own?.Clone();
        var root = own is { ValueKind: JsonValueKind.Object } object_ ? (JsonObject)Copy(object_)! : new JsonObject();
        foreach (var (path, value) in _values)
        {
            var at = root;
            foreach (var name in path[..^1])
            {
                if (!at.TryGetPropertyValue(name, out var next))
                    at[name] = next = new JsonObject();
                at = next as JsonObject;
                if (at is null)
                    break;
            }
            if (at is not null && at[path[^1]] is not JsonObject)
                at[path[^1]] = value?.DeepClone();
        }
        using var document = JsonDocument.Parse(root.ToJsonString());
        return document.RootElement.Clone();
    }

    /// <summary>The names a JSON Pointer goes through, such as <c>myserver</c> and <c>hints</c> for <c>/myserver/hints</c>.</summary>
    /// <exception cref="ArgumentException">It isn't a JSON Pointer, or it names the whole object.</exception>
    public static string[] PathOf(string pointer)
    {
        if (pointer is not { Length: > 1 } || pointer[0] != '/')
            throw NotAPointer(pointer);
        return pointer[1..].Split('/').Select(Name).ToArray();

        string Name(string written)
        {
            var name = new StringBuilder(written.Length);
            for (var i = 0; i < written.Length; i++)
            {
                if (written[i] != '~')
                    name.Append(written[i]);
                else if (++i < written.Length && written[i] is '0' or '1')
                    name.Append(written[i] == '0' ? '~' : '/');
                else
                    throw NotAPointer(pointer);
            }
            return name.ToString();
        }
    }

    private static ArgumentException NotAPointer(string? pointer) =>
        new($"'{pointer}' is not a JSON Pointer to a setting, such as '/myserver/hints'.", nameof(pointer));

    private static string PointerTo(IEnumerable<string> path) => string.Concat(path.Select(Segment));

    private static string Segment(string name) => "/" + name.Replace("~", "~0").Replace("/", "~1");

    // Through objects only: a number names a member called that, never a place in a list.
    private static JsonElement? Find(JsonElement settings, string[] path)
    {
        foreach (var name in path)
        {
            if (settings.ValueKind != JsonValueKind.Object || !settings.TryGetProperty(name, out var next))
                return null;
            settings = next;
        }
        return settings;
    }

    // A single value, or a list of them. An object could hold settings that nobody named, in a list too.
    private static bool TryCopy(JsonElement value, out JsonNode? copy)
    {
        copy = null;
        if (value.ValueKind == JsonValueKind.Object || value.ValueKind == JsonValueKind.Array
            && value.EnumerateArray().Any(item => item.ValueKind is JsonValueKind.Object or JsonValueKind.Array))
            return false;
        copy = Copy(value);
        return true;
    }

    private static JsonNode? Copy(JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                var copy = new JsonObject();
                foreach (var property in value.EnumerateObject())
                    copy[property.Name] = Copy(property.Value);
                return copy;
            case JsonValueKind.Array:
                return new JsonArray(value.EnumerateArray().Select(Copy).ToArray());
            case JsonValueKind.String:
                return JsonValue.Create(value.GetString());
            default:
                return JsonNode.Parse(value.GetRawText());
        }
    }

    private static IEnumerable<string> Values(JsonElement value, string at) => value.ValueKind == JsonValueKind.Object
        ? value.EnumerateObject().SelectMany(property => Values(property.Value, at + Segment(property.Name)))
        : [at];
}
