using Avalonia.Headless.XUnit;
using Avalonia.Input;
using HexIDE.IDE;
using HexIDE.Keymaps;
using HexIDE.Profiles;
using HexIDE.Tests.Infrastructure;
using HexIDE.Tests.Sidecar;

namespace HexIDE.Tests.Profiles;

public sealed class ProfileKeymapTests : IDisposable
{
    private readonly string root = ResolvedTemp.CreateDirectory("hexide-profile-keymap-");
    private readonly Dictionary<string, KeyGesture[]> gestures = CommandKeyMapping.Table
        .ToDictionary(pair => pair.Key, pair => pair.Value.Gestures.ToArray());
    private string SettingsPath => Path.Combine(root, "user-settings.json");

    private ProfileSnapshot Profile(string bindings = "\"CopyCommand\":\"Shift+F12\",\"CutCommand\":\"\"")
    {
        File.WriteAllText(Path.Combine(root, "profile.json"),
            """{"schemaVersion":1,"id":"custom","keymap":"keymap.json","settingsDefaults":"defaults.json"}""");
        File.WriteAllText(Path.Combine(root, "defaults.json"), """{"activeKeymap":"VB6"}""");
        File.WriteAllText(Path.Combine(root, "keymap.json"),
            $$$"""{"name":"Custom","bindings":{ {{{bindings}}} }}""");
        return new ProfileResolver(root, root).Resolve(root)!;
    }

    [AvaloniaFact]
    public void PayloadUsesSnapshotAndOverridesDefaultWithoutSavingIt()
    {
        var profile = Profile();
        File.WriteAllText(Path.Combine(root, "keymap.json"), "{}");
        var settings = new SettingsService(SettingsPath, profile);
        var keymaps = new KeymapService(root);
        keymaps.Apply(profile, settings);
        keymaps.ActiveKeymap.Should().Be("Custom");
        ApplicationCommands.CopyCommand.Gestures.Should().Equal(KeyGesture.Parse("Shift+F12"));
        ApplicationCommands.CutCommand.Gestures.Should().BeEmpty();
        ApplicationCommands.PasteCommand.Gestures.Should().Equal(gestures["PasteCommand"]);
        settings.Save();
        File.Exists(SettingsPath).Should().BeFalse();
        settings.ActiveKeymap = "Default";
        keymaps.Apply(profile, settings);
        keymaps.ActiveKeymap.Should().Be("Default");
        settings.Save();
        keymaps.Apply(profile, settings);
        keymaps.ActiveKeymap.Should().Be("Default");
        ApplicationCommands.CopyCommand.Gestures.Should().Equal(gestures["CopyCommand"]);
    }

    [AvaloniaFact]
    public void UserOverridesTakePrecedenceOverProfilePayload()
    {
        var profile = Profile();
        Directory.CreateDirectory(Path.Combine(root, "overrides"));
        File.WriteAllText(Path.Combine(root, "overrides", "bindings.json"),
            """{"bindings":{"CopyCommand":"Shift+F11","CutCommand":"Shift+F10"}}""");
        var keymaps = new KeymapService(root);
        keymaps.Apply(profile, new SettingsService(SettingsPath, profile));

        keymaps.ActiveKeymap.Should().Be("Custom");
        ApplicationCommands.CopyCommand.Gestures.Should().Equal(KeyGesture.Parse("Shift+F11"));
        ApplicationCommands.CutCommand.Gestures.Should().Equal(KeyGesture.Parse("Shift+F10"));
        ApplicationCommands.PasteCommand.Gestures.Should().Equal(gestures["PasteCommand"]);
    }

    // A profile's binding to a retired command is dropped and named once, as a pack's or an override's is (#7635).
    [AvaloniaFact]
    public void RetiredProfileBindingIsDroppedAndNamedOnce()
    {
        var profile = Profile("\"RunWithVb6Command\":\"Alt+F8\"");
        var keymaps = new KeymapService(root);
        var localization = Substitute.For<HexIDE.Localization.ILocalizationService>();
        localization.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>());
        localization.GetString("Str.StatusBar.KeyBindingRetired").Returns("Shortcut {0} was retired. Use {1}.");
        var status = Substitute.For<HexIDE.IDE.IStatusBarService>();
        keymaps.Apply(profile, new SettingsService(SettingsPath, profile));
        keymaps.ReportMigrationNoticesTo(new SettingsService(SettingsPath, profile), status, localization);

        CommandKeyMapping.Table.Where(pair => pair.Value.Gestures.Contains(KeyGesture.Parse("Alt+F8"))).Should().BeEmpty();
        status.Received(1).SetTemporaryMessage(Arg.Is<string>(message => message.StartsWith("Shortcut Alt+F8 was retired.",
            StringComparison.Ordinal)), Arg.Any<TimeSpan>());

        status.ClearReceivedCalls();
        var reopened = new KeymapService(root);
        reopened.Apply(profile, new SettingsService(SettingsPath, profile));
        reopened.ReportMigrationNoticesTo(new SettingsService(SettingsPath, profile), status, localization);
        status.DidNotReceiveWithAnyArgs().SetTemporaryMessage(default!, default);
    }

    [AvaloniaTheory]
    [InlineData("Default")]
    [InlineData("VB6")]
    public void SavedChoiceWins(string choice)
    {
        File.WriteAllText(SettingsPath, $$"""{"activeKeymap":"{{choice}}"}""");
        var profile = Profile();
        var keymaps = new KeymapService(root);
        keymaps.Apply(profile, new SettingsService(SettingsPath, profile));
        keymaps.ActiveKeymap.Should().Be(choice);
    }

    [AvaloniaFact]
    public void UnrelatedSavedSettingDoesNotSuppressPayload()
    {
        File.WriteAllText(SettingsPath, """{"tabWidth":8}""");
        var profile = Profile();
        var keymaps = new KeymapService(root);
        keymaps.Apply(profile, new SettingsService(SettingsPath, profile));
        keymaps.ActiveKeymap.Should().Be("Custom");
    }

    [AvaloniaFact]
    public void UnknownCommandIsSkippedWithAttribution()
    {
        using var log = new CapturedLog();
        var profile = Profile("\"UnknownCommand\":\"NotAKey\",\"CopyCommand\":\"Shift+F12\"");
        var keymaps = new KeymapService(root);
        keymaps.Apply(profile, new SettingsService(SettingsPath, profile));
        ApplicationCommands.CopyCommand.Gestures.Should().Equal(KeyGesture.Parse("Shift+F12"));
        log.Messages.Should().Contain(message => message.Contains("UnknownCommand")
            && message.Contains(root) && message.Contains("keymap.json"));
    }

    [AvaloniaFact]
    public void InvalidKnownGestureRejectsBundleWithoutChangingCommands()
    {
        var keymaps = new KeymapService(root);
        var before = CommandKeyMapping.Table.ToDictionary(pair => pair.Key, pair => pair.Value.Gestures.ToArray());
        Action load = () => Profile("\"CopyCommand\":\"F11\",\"CutCommand\":\"NotAKey\"");
        var error = load.Should().Throw<ProfileLoadException>().Which;
        error.SourceId.Should().Be(root);
        error.File.Should().Be("keymap.json");
        error.Error.Should().Be(ProfileError.InvalidPayload);
        keymaps.ActiveKeymap.Should().Be("Default");
        foreach (var (name, command) in CommandKeyMapping.Table)
            command.Gestures.Should().Equal(before[name]);
    }

    [AvaloniaFact]
    public void MissingPayloadUsesProfileSettingsDefault()
    {
        var profile = Profile() with { Keymap = null };
        var keymaps = new KeymapService(root);
        keymaps.Apply(profile, new SettingsService(SettingsPath, profile));
        keymaps.ActiveKeymap.Should().Be("VB6");
    }

    public void Dispose()
    {
        foreach (var (name, command) in CommandKeyMapping.Table)
        {
            command.Gestures.Clear();
            foreach (var gesture in gestures[name])
                command.Gestures.Add(gesture);
        }
        Directory.Delete(root, true);
    }
}
