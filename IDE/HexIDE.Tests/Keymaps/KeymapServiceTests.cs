using System.Reflection;
using System.Text.Json;
using Avalonia.Labs.Input;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Platform;
using AwesomeAssertions.Execution;
using HexIDE.Forms.ViewModels.Options;
using HexIDE.IDE;
using HexIDE.Keymaps;
using HexIDE.Localization;
using HexIDE.Tests.Sidecar;

namespace HexIDE.Tests.Keymaps;

public sealed class KeymapServiceTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "HexIDE-keymaps-" + Guid.NewGuid());
    private readonly Dictionary<string, KeyGesture[]> _gestures = CommandKeyMapping.Table
        .ToDictionary(pair => pair.Key, pair => pair.Value.Gestures.ToArray());

    public KeymapServiceTests() => Directory.CreateDirectory(_directory);

    [AvaloniaFact]
    public void SavingRetainsPreviousKeymapBytesForRecovery()
    {
        WriteOverrides("\"CopyCommand\":\"F12\"");
        var path = Path.Combine(_directory, "overrides", "bindings.json");
        var original = File.ReadAllBytes(path);
        new KeymapService(_directory).SaveOverrides(new Dictionary<string, string>());
        var recovery = Directory.GetFiles(Path.GetDirectoryName(path)!, "*.recovery").Should().ContainSingle().Subject;
        File.ReadAllBytes(recovery).Should().Equal(original);
        JsonDocument.Parse(File.ReadAllText(path)).RootElement.GetProperty("bindings").EnumerateObject().Should().BeEmpty();
    }

    [Fact]
    public void IndentDefaultsToPlainTab()
    {
        // VB6 SP6 measurement: docs/vb6-fidelity-oracle/indent-outdent-and-ctrl-tab-in-the-code-window.md.
        ApplicationCommands.IndentCommand.Gestures.Should().Equal(new KeyGesture(Key.Tab, KeyModifiers.None));
    }

    [AvaloniaFact]
    public void DefaultPackDocumentsEveryDeclaredBinding()
    {
        using var stream = AssetLoader.Open(new Uri("avares://HexIDE/Keymaps/Packs/Default.json"));
        var pack = JsonSerializer.Deserialize(stream, KeymapJsonContext.Default.KeymapPackRecord)!;
        pack.Bindings.Should().NotBeNull().And.NotBeEmpty();
        // The keymap's bindings, not the commands' factory gestures: Alt+F5 is Default's own (#7635).
        var applied = new KeymapService(_directory).GetPackBindings("Default");
        using var scope = new AssertionScope();
        foreach (var (name, text) in pack.Bindings!)
        {
            applied.Should().ContainKey(name);
            var expected = string.IsNullOrEmpty(text) ? [] : new[] { KeyGesture.Parse(text) };
            // These two are Ctrl on macOS as well: it keeps Cmd+Space and Cmd+. for itself.
            if (OperatingSystem.IsMacOS()
                && name is not (nameof(ApplicationCommands.CompleteWordCommand) or nameof(ApplicationCommands.QuickFixCommand)))
            {
                expected = expected.Select(gesture => new KeyGesture(gesture.Key,
                    gesture.KeyModifiers.HasFlag(KeyModifiers.Control)
                        ? (gesture.KeyModifiers & ~KeyModifiers.Control) | KeyModifiers.Meta
                        : gesture.KeyModifiers)).ToArray();
                if (name == nameof(ApplicationCommands.ReplaceCommand))
                    expected = [new KeyGesture(Key.F, KeyModifiers.Meta | KeyModifiers.Alt)];
                if (name == nameof(ApplicationCommands.ToggleFoldCommand))
                    expected = [];
            }
            applied[name].Where(g => name != nameof(ApplicationCommands.BreakProjectCommand)
                || g.Key != Key.Cancel).Should().Equal(expected, "{0} must match Default.json", name);
        }
    }

    [Fact]
    public void CommandTableMatchesEveryRoutedCommandByNameAndInstance()
    {
        var commands = typeof(ApplicationCommands).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.FieldType == typeof(RoutedCommand))
            .ToDictionary(field => field.Name, field => (RoutedCommand)field.GetValue(null)!);

        CommandKeyMapping.Table.Keys.Should().BeEquivalentTo(commands.Keys);
        foreach (var (name, command) in commands)
            CommandKeyMapping.Table[name].Should().BeSameAs(command);
    }

    // Guard rows, with main's column measured: under each built-in keymap, Alt+F5 starts with VB6 on main and opens Start Once
    // With here, and nothing else has it (#7635). A built-in pack added later joins these rows.
    [AvaloniaTheory]
    [InlineData("Default")]
    [InlineData("VB6")]
    public void EachBuiltInKeymapOpensStartOnceWithOnAltF5(string keymap)
    {
        var service = new KeymapService(_directory);
        var gesture = new KeyGesture(Key.F5, KeyModifiers.Alt);

        service.Apply(keymap);

        service.ActiveKeymap.Should().Be(keymap);
        service.AvailableKeymaps.Should().Equal("Default", "VB6");
        CommandKeyMapping.Table.Where(pair => pair.Value.Gestures.Contains(gesture))
            .Select(pair => pair.Key).Should().Equal(nameof(ApplicationCommands.OpenStartOnceWithCommand));
    }

    // The key for the quick fixes came after people had made their own keymaps (#8899).
    [AvaloniaTheory]
    [InlineData("Default", "", "QuickFixCommand")]
    [InlineData("VB6", "", "QuickFixCommand")]
    [InlineData("Custom", "", "SelectAllCommand")]
    [InlineData("Default", "\"ExpandSelectionCommand\":\"KEY\"", "ExpandSelectionCommand")]
    [InlineData("VB6", "\"ExpandSelectionCommand\":\"KEY\"", "ExpandSelectionCommand")]
    [InlineData("Default", "\"QuickFixCommand\":\"\"", "")]
    public void QuickFixesGetTheirKeyUnlessItWasGivenToAnotherCommand(string keymap, string overrides, string expected)
    {
        var gesture = _gestures["QuickFixCommand"].Single();
        overrides = overrides.Replace("KEY", gesture.ToString());
        File.WriteAllText(Path.Combine(_directory, "Custom.json"),
            """{"name":"Custom","bindings":{"SelectAllCommand":"KEY"}}""".Replace("KEY", gesture.ToString()));
        if (overrides.Length > 0) WriteOverrides(overrides);
        var service = new KeymapService(_directory);
        string[] Bound() => CommandKeyMapping.Table.Where(pair => pair.Value.Gestures.Contains(gesture)).Select(pair => pair.Key).ToArray();

        service.Apply(keymap);
        Bound().Should().Equal(expected.Length == 0 ? [] : [expected]);
        service.RefreshOverrides();
        Bound().Should().Equal(expected.Length == 0 ? [] : [expected]);

        // And back with the next keymap that leaves it free.
        if (overrides.Length > 0) File.Delete(service.OverridesPath);
        service.Apply("Default");
        Bound().Should().Equal("QuickFixCommand");
    }

    // Options asks whether to keep a shortcut that another command has, and somebody said Yes (#8899).
    [AvaloniaFact]
    public void QuickFixesKeepAKeyTheUserGaveThemThoughAnotherCommandHasIt()
    {
        var gesture = new KeyGesture(Key.F12);
        WriteOverrides("\"QuickFixCommand\":\"F12\"");
        var service = new KeymapService(_directory);

        service.Apply("Default");
        service.RefreshOverrides();

        ApplicationCommands.QuickFixCommand.Gestures.Should().Equal(gesture);
        ApplicationCommands.GoToDefinitionCommand.Gestures.Should().Contain(gesture);
    }

    // The built-in keymaps bind Alt+F5 themselves: a custom pack starts without it, one that can't be read falls back to
    // Default with it, and the baseline Options shows agrees with what is applied (#7635).
    [AvaloniaFact]
    public void ACustomPackStartsWithoutTheBuiltInKeymapsAltF5()
    {
        File.WriteAllText(Path.Combine(_directory, "Custom.json"),
            """{"name":"Custom","bindings":{"RunWithVb6Command":"","SelectAllCommand":"Alt+F5"}}""");
        File.WriteAllText(Path.Combine(_directory, "Broken.json"), "{");
        var gesture = new KeyGesture(Key.F5, KeyModifiers.Alt);
        const string open = nameof(ApplicationCommands.OpenStartOnceWithCommand);
        var service = new KeymapService(_directory);
        string[] Bound() => CommandKeyMapping.Table.Where(pair => pair.Value.Gestures.Contains(gesture))
            .Select(pair => pair.Key).ToArray();

        service.GetPackBindings("Default")[open].Should().Equal(gesture);
        service.GetPackBindings("Custom")[open].Should().BeEmpty();

        service.Apply("Custom");
        Bound().Should().Equal(nameof(ApplicationCommands.SelectAllCommand));
        service.Apply("Broken");
        service.ActiveKeymap.Should().Be("Default");
        Bound().Should().Equal(open);
        new KeymapService(_directory).GetPackBindings("Custom")[open].Should().BeEmpty(
            "a service made while Default is applied doesn't take its Alt+F5 for a factory gesture");
    }

    // A retired command's binding is dropped, not moved (#7635): the shortcut goes back to what it means without the binding,
    // and the status bar names it once with where the action lives now.
    [AvaloniaTheory]
    [InlineData("RunWithVb6Command", "OpenStartOnceWithCommand", "Run ▸ Start Once With")]
    [InlineData("MakeWithVb6Command", "OpenMakeWithCommand", "File ▸ Make With")]
    public void RetiredOverrideIsDroppedAndNamedOnce(string retired, string replacement, string where)
    {
        var gesture = new KeyGesture(Key.M, ApplicationCommands.CopyCommand.Gestures.Single().KeyModifiers | KeyModifiers.Shift);
        WriteOverrides($"\"{retired}\":\"{gesture}\"");
        var service = new KeymapService(_directory);
        using var log = new CapturedLog();
        service.Apply("Default");

        CommandKeyMapping.Table.Where(pair => pair.Value.Gestures.Contains(gesture)).Should().BeEmpty("the binding was dropped");
        CommandKeyMapping.Table[replacement].Gestures.Should().NotContain(gesture);
        service.LoadOverrides().Should().BeEmpty("Options doesn't carry a retired name, so its next save leaves it out");

        var status = Substitute.For<IStatusBarService>();
        var settingsPath = Path.Combine(_directory, "settings.json");
        service.ReportMigrationNoticesTo(new SettingsService(settingsPath), status, RetiredLocalization());
        status.Received(1).SetTemporaryMessage($"Shortcut {gesture} was retired. Use {where}.", Arg.Any<TimeSpan>());
        log.Messages.Should().Contain(message => message.Contains("Dropped retired shortcut", StringComparison.Ordinal)
            && message.Contains(retired, StringComparison.Ordinal) && message.Contains(gesture.ToString(), StringComparison.Ordinal));

        status.ClearReceivedCalls();
        var reopened = new KeymapService(_directory);
        reopened.Apply("Default");
        reopened.ReportMigrationNoticesTo(new SettingsService(settingsPath), status, RetiredLocalization());
        CommandKeyMapping.Table[replacement].Gestures.Should().NotContain(gesture);
        status.DidNotReceiveWithAnyArgs().SetTemporaryMessage(default!, default);
    }

    [AvaloniaFact]
    public void RetiredDiskPackBindingIsDroppedAndNamedOnce()
    {
        File.WriteAllText(Path.Combine(_directory, "Custom.json"),
            """{"name":"Custom","bindings":{"MakeWithVb6Command":"Shift+F12"}}""");
        var service = new KeymapService(_directory);
        service.GetPackBindings("Custom").Should().NotContainKey("MakeWithVb6Command")
            .And.ContainKey("OpenMakeWithCommand").WhoseValue.Should().BeEmpty("Make With has no default shortcut");

        service.Apply("Custom");
        CommandKeyMapping.Table["OpenMakeWithCommand"].Gestures.Should().BeEmpty();
        var status = Substitute.For<IStatusBarService>();
        service.ReportMigrationNoticesTo(new SettingsService(Path.Combine(_directory, "settings.json")), status,
            RetiredLocalization());
        status.Received(1).SetTemporaryMessage("Shortcut Shift+F12 was retired. Use File ▸ Make With.", Arg.Any<TimeSpan>());
    }

    // The same retired binding in a pack and in the overrides is named once.
    [AvaloniaFact]
    public void RetiredBindingInPackAndOverridesIsNamedOnce()
    {
        File.WriteAllText(Path.Combine(_directory, "Custom.json"),
            """{"name":"Custom","bindings":{"RunWithVb6Command":"Shift+F12"}}""");
        WriteOverrides("\"RunWithVb6Command\":\"Shift+F12\"");
        var service = new KeymapService(_directory);
        var status = Substitute.For<IStatusBarService>();

        service.Apply("Custom");
        service.ReportMigrationNoticesTo(new SettingsService(Path.Combine(_directory, "settings.json")), status,
            RetiredLocalization());

        status.Received(1).SetTemporaryMessage(Arg.Any<string>(), Arg.Any<TimeSpan>());
    }

    [AvaloniaFact]
    public async Task RetiredNoticesAreShownAndRecordedOneAtATime()
    {
        WriteOverrides("\"RunWithVb6Command\":\"Alt+F8\",\"MakeWithVb6Command\":\"Shift+F12\"");
        var settingsPath = Path.Combine(_directory, "settings.json");
        var settings = new SettingsService(settingsPath);
        var status = Substitute.For<IStatusBarService>();
        const string first = "Shortcut Alt+F8 was retired. Use Run ▸ Start Once With.";
        const string second = "Shortcut Shift+F12 was retired. Use File ▸ Make With.";
        var recordedBeforeDisplay = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        // Read what reached the status bar and verify settings at the point the second notice is shown.
        status.When(s => s.SetTemporaryMessage(second, Arg.Any<TimeSpan>())).Do(_ => recordedBeforeDisplay.SetResult(
            new SettingsService(settingsPath).HasKeymapMigrationNotice("MakeWithVb6Command:Shift+F12")));
        var service = new KeymapService(_directory);
        service.ReportMigrationNoticesTo(settings, status, RetiredLocalization());
        service.Apply("Default");

        status.Received(1).SetTemporaryMessage(first, Arg.Any<TimeSpan>());
        status.Received(1).SetTemporaryMessage(Arg.Any<string>(), Arg.Any<TimeSpan>());
        new SettingsService(settingsPath).HasKeymapMigrationNotice("RunWithVb6Command:Alt+F8").Should().BeTrue();
        new SettingsService(settingsPath).HasKeymapMigrationNotice("MakeWithVb6Command:Shift+F12").Should().BeFalse();

        (await recordedBeforeDisplay.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken)).Should().BeFalse();
        status.Received(1).SetTemporaryMessage(second, Arg.Any<TimeSpan>());
        status.Received(2).SetTemporaryMessage(Arg.Any<string>(), Arg.Any<TimeSpan>());
        new SettingsService(settingsPath).HasKeymapMigrationNotice("MakeWithVb6Command:Shift+F12").Should().BeTrue();
    }

    // A file naming a retired command with a malformed gesture is refused as a whole, as for any command.
    [Fact]
    public void ParseOverridesRefusesAMalformedRetiredGesture() =>
        FluentActions.Invoking(() => KeymapService.ParseOverrides(
                """{"bindings":{"RunWithVb6Command":"NotAKey","CopyCommand":"Ctrl+Q"}}"""))
            .Should().Throw<ArgumentException>();

    private static ILocalizationService RetiredLocalization()
    {
        var localization = Substitute.For<ILocalizationService>();
        localization.GetString("Str.StatusBar.KeyBindingRetired").Returns("Shortcut {0} was retired. Use {1}.");
        localization.GetString("Str.Menu.Run").Returns("_Run");
        localization.GetString("Str.Menu.Run.StartWith").Returns("Start Once _With");
        localization.GetString("Str.Menu.File").Returns("_File");
        localization.GetString("Str.Menu.File.MakeWith").Returns("Make _With");
        return localization;
    }

    [AvaloniaTheory]
    [InlineData("Default")]
    [InlineData("VB6")]
    public void EditWatchRetainsItsDefaultGesture(string keymap)
    {
        var service = new KeymapService(_directory);
        service.Apply(keymap);

        var gesture = new KeyGesture(Key.W, ApplicationCommands.CopyCommand.Gestures.Single().KeyModifiers);
        ApplicationCommands.EditWatchCommand.Gestures.Should().Equal(gesture);
        CommandKeyMapping.Table.Where(pair => pair.Value.Gestures.Contains(gesture))
            .Select(pair => pair.Key).Should().Equal(nameof(ApplicationCommands.EditWatchCommand));
    }

    [AvaloniaTheory]
    [InlineData(nameof(ApplicationCommands.OpenCallStackCommand))]
    [InlineData(nameof(ApplicationCommands.ResetWindowLayoutCommand))]
    [InlineData(nameof(ApplicationCommands.GoToDeclarationCommand))]
    public void DiskPackRebindsAndClearsPreviouslyMissingCommandAndDefaultRestoresIt(string name)
    {
        var command = (RoutedCommand)typeof(ApplicationCommands).GetField(name)!.GetValue(null)!;
        var original = command.Gestures.ToArray();
        File.WriteAllText(Path.Combine(_directory, "Custom.json"),
            $$$"""{"name":"Custom","bindings":{"{{{name}}}":"Shift+F12"}}""");
        var service = new KeymapService(_directory);

        service.Apply("Custom");
        command.Gestures.Should().Equal(KeyGesture.Parse("Shift+F12"));
        File.WriteAllText(Path.Combine(_directory, "Custom.json"),
            $$$"""{"name":"Custom","bindings":{"{{{name}}}":""}}""");
        service.Apply("Custom");
        command.Gestures.Should().BeEmpty();
        service.Apply("Default");
        command.Gestures.Should().Equal(original);
    }

    [AvaloniaFact]
    public void OptionsListsDiskPacksByFilenameWithoutReplacingBuiltins()
    {
        File.WriteAllText(Path.Combine(_directory, "Custom.json"), Pack);
        File.WriteAllText(Path.Combine(_directory, "VB6.json"), Pack);
        File.WriteAllText(Path.Combine(_directory, "default.json"), Pack);
        File.WriteAllText(Path.Combine(_directory, "Ignored.txt"), Pack);
        var service = new KeymapService(_directory);
        var settings = Substitute.For<ISettingsService>();
        settings.ActiveKeymap.Returns("Default");

        new KeymapPageViewModel(settings, service).AvailableKeymaps.Should().Equal("Default", "VB6", "Custom");
    }

    [AvaloniaFact]
    public void SavedSelectionLoadsDiskBindingsAndDefaultRestoresGestures()
    {
        File.WriteAllText(Path.Combine(_directory, "Custom.json"), Pack);
        var service = new KeymapService(_directory);
        var settings = Substitute.For<ISettingsService>();
        settings.ActiveKeymap.Returns("Custom");
        var page = new KeymapPageViewModel(settings, service);
        page.SaveToSettings();

        service.ActiveKeymap.Should().Be("Custom");
        ApplicationCommands.CopyCommand.Gestures.Should().Equal(KeyGesture.Parse("Shift+F12"));
        ApplicationCommands.CutCommand.Gestures.Should().BeEmpty();
        ApplicationCommands.PasteCommand.Gestures.Should().Equal(_gestures["PasteCommand"]);
        service.Apply("Default");
        ApplicationCommands.CopyCommand.Gestures.Should().Equal(_gestures["CopyCommand"]);
        ApplicationCommands.CutCommand.Gestures.Should().Equal(_gestures["CutCommand"]);
    }

    [AvaloniaFact]
    public void InvalidDiskGestureRestoresDefaultAfterPartialApplication()
    {
        File.WriteAllText(Path.Combine(_directory, "Custom.json"), Pack);
        var service = new KeymapService(_directory);
        service.Apply("Custom");
        service.ActiveKeymap.Should().Be("Custom");
        File.WriteAllText(Path.Combine(_directory, "Custom.json"),
            """{"name":"Custom","bindings":{"CopyCommand":"F11","CutCommand":"NotAKey"}}""");

        service.Apply("Custom");

        service.ActiveKeymap.Should().Be("Default");
        foreach (var (name, command) in CommandKeyMapping.Table)
        {
            // The factory gestures, and the one Default adds to them (#7635).
            var expected = name == nameof(ApplicationCommands.OpenStartOnceWithCommand)
                ? [new KeyGesture(Key.F5, KeyModifiers.Alt)]
                : _gestures[name].ToList();
            if (OperatingSystem.IsWindows() && name == nameof(ApplicationCommands.BreakProjectCommand)
                && !expected.Any(g => g.Key == Key.Cancel))
                expected.Add(new KeyGesture(Key.Cancel, expected.Single(g => g.Key == Key.Pause).KeyModifiers));
            command.Gestures.Should().Equal(expected);
        }
    }

    private void WriteOverrides(string bindings)
    {
        var directory = Path.Combine(_directory, "overrides");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "bindings.json"),
            "{\"bindings\":{" + bindings + "}}");
    }

    [AvaloniaFact]
    public void UserOverridesRebindClearAndAddWithoutChangingOtherCommands()
    {
        WriteOverrides("\"CopyCommand\":\"Shift+F12\",\"CutCommand\":\"\",\"ExpandSelectionCommand\":\"Shift+F11\"");
        var service = new KeymapService(_directory);
        service.Apply("Default");

        ApplicationCommands.CopyCommand.Gestures.Should().Equal(KeyGesture.Parse("Shift+F12"));
        ApplicationCommands.CutCommand.Gestures.Should().BeEmpty();
        ApplicationCommands.ExpandSelectionCommand.Gestures.Should().Equal(KeyGesture.Parse("Shift+F11"));
        ApplicationCommands.PasteCommand.Gestures.Should().Equal(_gestures["PasteCommand"]);
        service.AvailableKeymaps.Should().Equal("Default", "VB6");
    }

    [AvaloniaFact]
    public void UserOverridesSurvivePackSwitchUpdateAndServiceRecreation()
    {
        File.WriteAllText(Path.Combine(_directory, "Custom.json"), Pack);
        WriteOverrides("\"CopyCommand\":\"Shift+F11\"");
        var service = new KeymapService(_directory);
        foreach (var keymap in new[] { "Custom", "VB6", "Default" })
        {
            service.Apply(keymap);
            ApplicationCommands.CopyCommand.Gestures.Should().Equal(KeyGesture.Parse("Shift+F11"));
            service.ActiveKeymap.Should().Be(keymap);
        }
        File.WriteAllText(Path.Combine(_directory, "Custom.json"),
            """{"bindings":{"CopyCommand":"F12","PasteCommand":"Shift+F10"}}""");
        service.Apply("Custom");
        ApplicationCommands.CopyCommand.Gestures.Should().Equal(KeyGesture.Parse("Shift+F11"));
        ApplicationCommands.PasteCommand.Gestures.Should().Equal(KeyGesture.Parse("Shift+F10"));
        new KeymapService(_directory).Apply("Custom");
        ApplicationCommands.CopyCommand.Gestures.Should().Equal(KeyGesture.Parse("Shift+F11"));
    }

    [AvaloniaFact]
    public void RemovingOverrideRestoresSelectedPackBinding()
    {
        File.WriteAllText(Path.Combine(_directory, "Custom.json"), Pack);
        WriteOverrides("\"CopyCommand\":\"Shift+F11\"");
        var service = new KeymapService(_directory);
        service.Apply("Custom");
        ApplicationCommands.CopyCommand.Gestures.Should().Equal(KeyGesture.Parse("Shift+F11"));
        WriteOverrides("");
        service.Apply("Custom");
        ApplicationCommands.CopyCommand.Gestures.Should().Equal(KeyGesture.Parse("Shift+F12"));
    }

    [AvaloniaFact]
    public void UnknownOverrideCommandDoesNotDiscardKnownOverrides()
    {
        WriteOverrides("\"UnknownCommand\":\"NotAKey\",\"CopyCommand\":\"Shift+F11\"");
        new KeymapService(_directory).Apply("Default");
        ApplicationCommands.CopyCommand.Gestures.Should().Equal(KeyGesture.Parse("Shift+F11"));
    }

    [AvaloniaFact]
    public void InvalidOverridesAreRejectedAsAWholeWithoutDiscardingSelectedPack()
    {
        File.WriteAllText(Path.Combine(_directory, "Custom.json"), Pack);
        WriteOverrides("\"CopyCommand\":\"Shift+F11\"");
        var service = new KeymapService(_directory);
        service.Apply("Custom");
        ApplicationCommands.CopyCommand.Gestures.Should().Equal(KeyGesture.Parse("Shift+F11"));
        foreach (var content in new[]
                 {
                     """{"bindings":{"CopyCommand":"F11","CutCommand":"NotAKey"}}""",
                     "{",
                     "null",
                     """{"bindings":{"CopyCommand":42}}"""
                 })
        {
            File.WriteAllText(Path.Combine(_directory, "overrides", "bindings.json"), content);
            service.Apply("Custom");
            service.ActiveKeymap.Should().Be("Custom");
            ApplicationCommands.CopyCommand.Gestures.Should().Equal(KeyGesture.Parse("Shift+F12"));
            ApplicationCommands.CutCommand.Gestures.Should().BeEmpty();
        }
    }

    [AvaloniaFact]
    public void RecoveryBypassesUserOverrides()
    {
        WriteOverrides("\"CopyCommand\":\"Shift+F11\"");
        var service = new KeymapService(_directory);
        service.Apply("Default");
        ApplicationCommands.CopyCommand.Gestures.Should().Equal(KeyGesture.Parse("Shift+F11"));
        var previous = Static.IsRecoveryMode;
        try
        {
            Static.IsRecoveryMode = true;
            service.Apply("Default");
            ApplicationCommands.CopyCommand.Gestures.Should().Equal(_gestures["CopyCommand"]);
        }
        finally
        {
            Static.IsRecoveryMode = previous;
        }
    }

    [AvaloniaFact]
    public void BreakHasOneDisplayBindingAndWindowsAliasFollowsOverrides()
    {
        var service = new KeymapService(_directory, isWindows: true);
        service.Apply("Default");
        var pause = ApplicationCommands.BreakProjectCommand.Gestures[0];
        var expected = OperatingSystem.IsMacOS() ? new[] { pause }
            : new[] { pause, new KeyGesture(Key.Cancel, pause.KeyModifiers) };
        ApplicationCommands.BreakProjectCommand.Gestures.Should().Equal(expected);
        service.GetPackBindings("Default")["BreakProjectCommand"].Should().Equal(pause);
        var settings = Substitute.For<ISettingsService>();
        settings.ActiveKeymap.Returns("Default");
        new KeymapPageViewModel(settings, service).Commands.Single(c => c.Id == "BreakProjectCommand")
            .Gesture.Should().Be(new KeyGesture(Key.Cancel, pause.KeyModifiers).ToString().Replace("Cancel", "Break"));

        WriteOverrides("\"BreakProjectCommand\":\"F12\"");
        service.RefreshOverrides();
        ApplicationCommands.BreakProjectCommand.Gestures.Should().Equal(new KeyGesture(Key.F12));
        WriteOverrides("\"BreakProjectCommand\":\"\"");
        service.RefreshOverrides();
        ApplicationCommands.BreakProjectCommand.Gestures.Should().BeEmpty();
        WriteOverrides("");
        service.RefreshOverrides();
        ApplicationCommands.BreakProjectCommand.Gestures.Should().Equal(expected);
        var recreated = new KeymapService(_directory, isWindows: true);
        recreated.Apply("Default");
        recreated.GetPackBindings("Default")["BreakProjectCommand"].Should().Equal(pause);
        service.Apply("VB6");
        ApplicationCommands.BreakProjectCommand.Gestures.Should().Equal(expected);
    }

    [AvaloniaFact]
    public void OnlyThePauseKeyItself_IsShownAsBreak()
    {
        var service = new KeymapService(_directory, isWindows: true);
        WriteOverrides("\"BreakProjectCommand\":\"Ctrl+MediaPlayPause\"");
        service.Apply("Default");
        var settings = Substitute.For<ISettingsService>();
        settings.ActiveKeymap.Returns("Default");

        new KeymapPageViewModel(settings, service).Commands.Single(c => c.Id == "BreakProjectCommand")
            .Gesture.Should().Be("Ctrl+MediaPlayPause", "MediaPlayPause names another key, which isn't Break");
    }

    [AvaloniaFact]
    public void NonWindowsBreakRetainsOnlyPause()
    {
        var service = new KeymapService(_directory, isWindows: false);
        service.Apply("Default");
        ApplicationCommands.BreakProjectCommand.Gestures.Should().Equal(
            service.GetPackBindings("Default")["BreakProjectCommand"]);
    }

    private const string Pack = """
        {"name":"Display metadata","bindings":{"CopyCommand":"Shift+F12","CutCommand":"","UnknownCommand":"F11"}}
        """;

    public void Dispose()
    {
        foreach (var (name, command) in CommandKeyMapping.Table)
        {
            command.Gestures.Clear();
            foreach (var gesture in _gestures[name])
                command.Gestures.Add(gesture);
        }
        Directory.Delete(_directory, true);
    }
}
