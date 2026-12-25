using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Avalonia.Input;
using Avalonia.Labs.Input;
using Avalonia.Platform;
using Avalonia.Threading;
using Serilog;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Profiles;

namespace HexIDE.Keymaps;

public sealed class KeymapService : IKeymapService
{
    // Commands are static, so menu observers follow changes from any service instance.
    internal static event Action? GesturesChanged;

    // Every other pack starts from the factory gestures, so a gesture there reaches all of them. These are Default's own,
    // and VB6.json lists them itself: a custom pack that gave Alt+F5 to another command keeps it for that command (#7635).
    private static readonly IReadOnlyDictionary<string, KeyGesture> OnlyInDefault = new Dictionary<string, KeyGesture>
    {
        [nameof(ApplicationCommands.OpenStartOnceWithCommand)] = new(Key.F5, KeyModifiers.Alt),
    };

    private readonly Dictionary<string, IReadOnlyList<KeyGesture>> _defaults;
    private readonly Dictionary<string, IReadOnlyList<KeyGesture>> _defaultKeymap;
    private readonly string _overridesPath;
    internal string OverridesPath => _overridesPath;
    private readonly bool _isWindows;
    private Dictionary<string, IReadOnlyList<KeyGesture>>? _activeBaseline;
    private IReadOnlyList<RetiredBinding> _baselineRetired = [];
    private IReadOnlyList<RetiredBinding> _effectiveRetired = [];
    private Action? _reportNextRetired;
    private bool _retiredNoticeShowing;

    private readonly Dictionary<string, string> _packPaths = new(StringComparer.OrdinalIgnoreCase);

    // A binding to a retired command (#7635). It is dropped, not moved: a shortcut carried into a submenu whose choices are
    // enabled when the retired command's weren't takes keys the retired command left to the editor. The status bar names it
    // once, with where its action lives now.
    private sealed record RetiredBinding(string Retired, KeyGesture Gesture)
    {
        public string Id => $"{Retired}:{Gesture}";
    }

    public string ActiveKeymap { get; private set; } = "Default";

    public bool HasProfileKeymap { get; private set; }

    public IReadOnlyList<string> AvailableKeymaps { get; }

    public KeymapService() : this(HexIDE.IDE.UserDataPath.For("keymaps")) { }

    internal KeymapService(string packDirectory) : this(packDirectory, OperatingSystem.IsWindows()) { }

    internal KeymapService(string packDirectory, bool isWindows)
    {
        _isWindows = isWindows;
        _overridesPath = Path.Combine(packDirectory, "overrides", "bindings.json");
        var names = new List<string> { "Default", "VB6" };
        try
        {
            if (!Static.IsRecoveryMode && Directory.Exists(packDirectory))
            {
                foreach (var path in UserPackFiles.List(packDirectory))
                {
                    var name = Path.GetFileNameWithoutExtension(path);
                    if (names.Contains(name, StringComparer.OrdinalIgnoreCase))
                        continue;
                    _packPaths.Add(name, path);
                    names.Add(name);
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "KeymapService: Failed to discover keymaps in '{Directory}'", packDirectory);
        }
        AvailableKeymaps = names.AsReadOnly();

        // Snapshot factory defaults before any Apply() call.
        // Must happen before the first Apply(), guaranteed by DI construction order.
        _defaults = new Dictionary<string, IReadOnlyList<KeyGesture>>(CommandKeyMapping.Table.Count);
        foreach (var (name, cmd) in CommandKeyMapping.Table)
            _defaults[name] = name == nameof(ApplicationCommands.BreakProjectCommand)
                ? cmd.Gestures.Where(g => g.Key != Key.Cancel || !cmd.Gestures.Contains(
                    new KeyGesture(Key.Pause, g.KeyModifiers))).ToArray()
                : [..cmd.Gestures];
        _defaultKeymap = new(_defaults);
        foreach (var (name, gesture) in OnlyInDefault)
        {
            // The command declares none, but one another service has applied Default to is holding it by now.
            _defaults[name] = [];
            _defaultKeymap[name] = [gesture];
        }
    }

    internal void Apply(ProfileSnapshot profile, SettingsService settings)
    {
        if (profile.Keymap is not { } payload || settings.HasExplicitKeymapChoice)
        {
            Apply(settings.ActiveKeymap);
            return;
        }

        var retired = new List<RetiredBinding>();
        var (pack, bindings) = PrepareProfileKeymap(profile.Source, payload, retired);
        foreach (var (name, command) in CommandKeyMapping.Table)
        {
            command.Gestures.Clear();
            foreach (var gesture in bindings.TryGetValue(name, out var binding) ? binding : _defaults[name])
                command.Gestures.Add(gesture);
        }
        HasProfileKeymap = true;
        ActiveKeymap = pack.Name;
        CompleteApply(retired);
    }

    internal static (KeymapPackRecord Pack, Dictionary<string, IReadOnlyList<KeyGesture>> Bindings)
        PrepareProfileKeymap(string source, ProfilePayload payload) => PrepareProfileKeymap(source, payload, null);

    private static (KeymapPackRecord Pack, Dictionary<string, IReadOnlyList<KeyGesture>> Bindings)
        PrepareProfileKeymap(string source, ProfilePayload payload, List<RetiredBinding>? retired)
    {
        try
        {
            var pack = payload.Content.Deserialize(KeymapJsonContext.Default.KeymapPackRecord) ?? throw new JsonException();
            var bindings = ReadBindings(pack, retired, name =>
                Log.Warning("KeymapService: Unknown command '{Name}' in bundle '{Source}', file '{File}'",
                    name, source, payload.File));
            return (pack, bindings);
        }
        catch (Exception ex) when (ex is JsonException or FormatException or ArgumentException or InvalidOperationException)
        {
            throw new ProfileLoadException(source, payload.File, ProfileError.InvalidPayload, ex);
        }
    }

    public void Apply(string keymapName)
    {
        HasProfileKeymap = false;
        ActiveKeymap = keymapName;

        // Step 1: Reset all commands to factory defaults, or to Default's own bindings.
        var starting = keymapName == "Default" ? _defaultKeymap : _defaults;
        foreach (var (name, cmd) in CommandKeyMapping.Table)
        {
            cmd.Gestures.Clear();
            foreach (var g in starting[name])
                cmd.Gestures.Add(g);
        }

        var retired = new List<RetiredBinding>();
        if (keymapName == "Default")
        {
            Log.Debug("KeymapService: Applied Default keymap (factory gestures restored)");
            CompleteApply(retired);
            return;
        }

        try
        {
            using var stream = _packPaths.TryGetValue(keymapName, out var path)
                ? UserPackFiles.OpenRead(path)
                : keymapName == "VB6"
                    ? AssetLoader.Open(new Uri("avares://HexIDE/Keymaps/Packs/VB6.json"))
                    : throw new InvalidOperationException($"Unknown keymap '{keymapName}'.");
            var pack = JsonSerializer.Deserialize(stream, KeymapJsonContext.Default.KeymapPackRecord)
                       ?? throw new InvalidOperationException($"Keymap pack '{keymapName}' deserialized to null.");

            var bindings = ReadBindings(pack, retired, name =>
                Log.Warning("KeymapService: Unknown command '{Name}' in pack '{Pack}'", name, keymapName));
            ApplyBindings(bindings);

            // Step 2: Conflict scan — warn if any gesture is claimed by more than one command.
            var conflicts = CommandKeyMapping.Table
                .Where(kvp => kvp.Value.Gestures.Count > 0)
                .SelectMany(kvp => kvp.Value.Gestures.Select(g => (Gesture: g.ToString(), Command: kvp.Key)))
                .GroupBy(x => x.Gesture)
                .Where(g => g.Count() > 1);

            foreach (var conflict in conflicts)
                Log.Warning("KeymapService: Gesture '{Gesture}' is bound to multiple commands: {Commands}",
                    conflict.Key, string.Join(", ", conflict.Select(x => x.Command)));

            Log.Debug("KeymapService: Applied keymap '{Name}'", keymapName);
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "KeymapService: Failed to apply keymap '{Name}', reverting to Default", keymapName);
            ActiveKeymap = "Default";
            Apply("Default");
            return;
        }

        CompleteApply(retired);
    }

    public IReadOnlyDictionary<string, IReadOnlyList<KeyGesture>> GetPackBindings(string keymapName)
    {
        if (keymapName == ActiveKeymap && _activeBaseline is not null)
            return new Dictionary<string, IReadOnlyList<KeyGesture>>(_activeBaseline);
        if (keymapName == "Default") return new Dictionary<string, IReadOnlyList<KeyGesture>>(_defaultKeymap);
        var result = new Dictionary<string, IReadOnlyList<KeyGesture>>(_defaults);
        using var stream = _packPaths.TryGetValue(keymapName, out var path)
            ? UserPackFiles.OpenRead(path)
            : keymapName == "VB6"
                ? AssetLoader.Open(new Uri("avares://HexIDE/Keymaps/Packs/VB6.json"))
                : throw new InvalidOperationException($"Unknown keymap '{keymapName}'.");
        var pack = JsonSerializer.Deserialize(stream, KeymapJsonContext.Default.KeymapPackRecord)
                   ?? throw new JsonException();
        foreach (var (name, gestures) in ReadBindings(pack))
            result[name] = gestures;
        return result;
    }

    public IReadOnlyDictionary<string, string> LoadOverrides()
    {
        if (Static.IsRecoveryMode || !File.Exists(_overridesPath)) return new Dictionary<string, string>();
        try { return ParseOverrides(File.ReadAllText(_overridesPath)); }
        catch (Exception ex)
        {
            Log.Warning(ex, "KeymapService: Failed to read overrides '{Path}'", _overridesPath);
            return new Dictionary<string, string>();
        }
    }

    /// <param name="keepRetiredNames">
    /// Keeps a binding to a retired command under its own name, for an import: the overrides file then holds it, and the next
    /// apply drops it and names it once in the status bar, as for any other (#7635). Otherwise it is left out.
    /// </param>
    internal static Dictionary<string, string> ParseOverrides(string json, bool keepRetiredNames = false)
    {
        var pack = JsonSerializer.Deserialize(json, KeymapJsonContext.Default.KeymapPackRecord)
                   ?? throw new JsonException();
        if (pack.Bindings is null) throw new JsonException();
        // A retired name's gesture is parsed all the same, so a file with a malformed one is refused as a whole.
        return ReadBindings(pack, keepRetiredNames: keepRetiredNames).ToDictionary(pair => pair.Key,
            pair => pair.Value.Count == 0 ? "" : pair.Value[0].ToString());
    }

    internal static string SerializeOverrides(IReadOnlyDictionary<string, string> bindings) =>
        JsonSerializer.Serialize(new KeymapPackRecord("Overrides", null, new(bindings)),
            new KeymapJsonContext(new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }).KeymapPackRecord);

    public void SaveOverrides(IReadOnlyDictionary<string, string> bindings)
    {
        if (!Static.IsRecoveryMode)
            AtomicFileWriter.WriteRecoverableText(_overridesPath, SerializeOverrides(bindings));
    }

    public void RefreshOverrides()
    {
        if (_activeBaseline is not null)
            foreach (var (name, gestures) in _activeBaseline)
            {
                var command = CommandKeyMapping.Table[name];
                command.Gestures.Clear();
                foreach (var gesture in gestures) command.Gestures.Add(gesture);
            }
        CompleteApply(_baselineRetired);
    }

    private void CompleteApply(IReadOnlyList<RetiredBinding> retired)
    {
        _baselineRetired = retired;
        LeaveKeyWhereItIsTaken(ApplicationCommands.QuickFixCommand);
        _activeBaseline = CommandKeyMapping.Table.ToDictionary(p => p.Key,
            p => (IReadOnlyList<KeyGesture>)p.Value.Gestures.ToArray());
        _effectiveRetired = ApplyUserOverrides(retired);
        foreach (var binding in _effectiveRetired)
            Log.Information("KeymapService: Dropped retired shortcut {Gesture} for {Retired}", binding.Gesture.ToString(),
                binding.Retired);
        // Windows sends VK_CANCEL for Ctrl+Break; keep this derived alias out of the editable baseline.
        var gestures = ApplicationCommands.BreakProjectCommand.Gestures;
        var cancel = new KeyGesture(Key.Cancel, KeyModifiers.Control);
        if (_isWindows && gestures.Contains(new KeyGesture(Key.Pause, KeyModifiers.Control)) && !gestures.Contains(cancel))
            gestures.Add(cancel);
        _reportNextRetired?.Invoke();
        GesturesChanged?.Invoke();
    }

    // For a command that got its key after people had made their own keymaps: one who had given that key to another command keeps
    // it there (#8899).
    private static void LeaveKeyWhereItIsTaken(RoutedCommand command)
    {
        foreach (var gesture in command.Gestures.Where(gesture => CommandKeyMapping.Table.Values
                     .Any(other => !ReferenceEquals(other, command) && other.Gestures.Contains(gesture))).ToArray())
            command.Gestures.Remove(gesture);
    }

    private IReadOnlyList<RetiredBinding> ApplyUserOverrides(IReadOnlyList<RetiredBinding> retired)
    {
        if (Static.IsRecoveryMode || !File.Exists(_overridesPath))
            return retired;

        try
        {
            using var stream = File.OpenRead(_overridesPath);
            var pack = JsonSerializer.Deserialize(stream, KeymapJsonContext.Default.KeymapPackRecord)
                       ?? throw new JsonException();
            var overrideRetired = new List<RetiredBinding>();
            var bindings = ReadBindings(pack, overrideRetired, name =>
                Log.Warning("KeymapService: Unknown command '{Name}' in overrides '{Path}'", name, _overridesPath));
            // Validate every binding before changing any command.
            ApplyBindings(bindings);
            // A key they gave it themselves stays, also where another command has it.
            if (!bindings.ContainsKey(nameof(ApplicationCommands.QuickFixCommand))) LeaveKeyWhereItIsTaken(ApplicationCommands.QuickFixCommand);
            return [..retired, ..overrideRetired.Where(binding => retired.All(other => other.Id != binding.Id))];
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "KeymapService: Failed to apply user overrides '{Path}', keeping selected pack", _overridesPath);
            return retired;
        }
    }

    private static Dictionary<string, IReadOnlyList<KeyGesture>> ReadBindings(KeymapPackRecord pack,
        List<RetiredBinding>? retired = null, Action<string>? unknown = null, bool keepRetiredNames = false)
    {
        var result = new Dictionary<string, IReadOnlyList<KeyGesture>>();
        if (pack.Bindings is null) return result;
        foreach (var (name, value) in pack.Bindings)
        {
            var isRetired = CommandKeyMapping.RetiredNames.ContainsKey(name);
            if (!isRetired && !CommandKeyMapping.Table.ContainsKey(name))
            {
                unknown?.Invoke(name);
                continue;
            }
            // Parsed for a retired name too, so a malformed gesture refuses the whole file, as for any command.
            var gesture = string.IsNullOrEmpty(value) ? null : KeyGesture.Parse(value);
            if (isRetired)
            {
                if (gesture is not null) retired?.Add(new RetiredBinding(name, gesture));
                if (keepRetiredNames) result[name] = gesture is null ? [] : [gesture];
                continue;
            }
            result[name] = gesture is null ? [] : [gesture];
        }
        return result;
    }

    private static void ApplyBindings(Dictionary<string, IReadOnlyList<KeyGesture>> bindings)
    {
        foreach (var (name, gestures) in bindings)
        {
            var command = CommandKeyMapping.Table[name];
            command.Gestures.Clear();
            foreach (var gesture in gestures) command.Gestures.Add(gesture);
        }
    }

    internal void ReportMigrationNoticesTo(SettingsService settings, IStatusBarService status, ILocalizationService localization)
    {
        _reportNextRetired = () =>
        {
            if (_retiredNoticeShowing ||
                _effectiveRetired.FirstOrDefault(binding => !settings.HasKeymapMigrationNotice(binding.Id)) is not { } binding)
                return;
            var where = CommandDisplayNames.MenuLocation(CommandKeyMapping.RetiredNames[binding.Retired], localization.GetString);
            var message = string.Format(localization.GetString("Str.StatusBar.KeyBindingRetired"), binding.Gesture, where);
            var dwell = TimeSpan.FromSeconds(10);
            _retiredNoticeShowing = true;
            status.SetTemporaryMessage(message, dwell);
            DispatcherTimer.RunOnce(() =>
            {
                _retiredNoticeShowing = false;
                _reportNextRetired?.Invoke();
            }, dwell);
            Log.Information("KeymapService: Announced the retired shortcut {Gesture} for {Retired}, now under {Location}",
                binding.Gesture.ToString(), binding.Retired, where);
            settings.RecordKeymapMigrationNotices([binding.Id]);
        };
        _reportNextRetired();
    }
}
