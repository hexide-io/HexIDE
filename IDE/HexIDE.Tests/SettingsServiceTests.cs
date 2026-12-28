using System.IO;
using System.Text.Json;
using HexIDE.IDE;
using HexIDE.Tests.Sidecar;

namespace HexIDE.Tests;

public class SettingsServiceTests : IDisposable
{
    private readonly string _tempDir;

    public SettingsServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "HexIDE_SettingsTest_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, true);
    }

    private string SettingsPath => Path.Combine(_tempDir, "settings.json");

    private SettingsService CreateSut()
    {
        // Use a temp path so the test is isolated from any real settings file.
        return new SettingsService(SettingsPath);
    }

    [Theory]
    [InlineData(HexIDE.Runtime.Debugging.ErrorTrapping.BreakOnAllErrors)]
    [InlineData(HexIDE.Runtime.Debugging.ErrorTrapping.BreakInClassModule)]
    [InlineData(HexIDE.Runtime.Debugging.ErrorTrapping.BreakOnUnhandledErrors)]
    public void ErrorTrappingDefaultsAndPersists(HexIDE.Runtime.Debugging.ErrorTrapping mode)
    {
        SettingsDefaults.ErrorTrapping.Should().Be(HexIDE.Runtime.Debugging.ErrorTrapping.BreakInClassModule);
        CreateSut().ErrorTrapping.Should().Be(SettingsDefaults.ErrorTrapping);
        File.WriteAllText(SettingsPath, "{}");
        CreateSut().ErrorTrapping.Should().Be(SettingsDefaults.ErrorTrapping);
        var settings = CreateSut();
        settings.ErrorTrapping = mode;
        settings.Save();
        CreateSut().ErrorTrapping.Should().Be(mode);
    }

    [Fact]
    public void MissingErrorTrappingUsesTheDefaultAndStaysUnwritten()
    {
        File.WriteAllText(SettingsPath, "{}");
        var settings = CreateSut();
        settings.ErrorTrapping.Should().Be(HexIDE.Runtime.Debugging.ErrorTrapping.BreakInClassModule);
        settings.TabWidth = 6;
        settings.Save();
        using var saved = JsonDocument.Parse(File.ReadAllText(SettingsPath));
        saved.RootElement.TryGetProperty("errorTrapping", out _).Should().BeFalse();
        saved.RootElement.GetProperty("tabWidth").GetInt32().Should().Be(6);
    }

    [Fact]
    public void StoredUnhandledErrorsSurvivesSavingAnotherProperty()
    {
        File.WriteAllText(SettingsPath, "{\"errorTrapping\":2}");
        var settings = CreateSut();
        settings.ErrorTrapping.Should().Be(HexIDE.Runtime.Debugging.ErrorTrapping.BreakOnUnhandledErrors);
        settings.TabWidth = 6;
        settings.Save();
        using var saved = JsonDocument.Parse(File.ReadAllText(SettingsPath));
        saved.RootElement.GetProperty("errorTrapping").GetInt32().Should().Be(2);
        CreateSut().ErrorTrapping.Should().Be(HexIDE.Runtime.Debugging.ErrorTrapping.BreakOnUnhandledErrors);
    }

    [Fact]
    public void MigrationNoticesSurviveSavesFromTwoOpenSettingsInstances()
    {
        const string run = "RunWithVb6Command:F9";
        const string make = "MakeWithVb6Command:Shift+F12";
        var first = CreateSut();
        var second = CreateSut();

        first.RecordKeymapMigrationNotices([run]);
        second.RecordKeymapMigrationNotices([make]);

        var reloaded = CreateSut();
        reloaded.HasKeymapMigrationNotice(run).Should().BeTrue("the second IDE must preserve the first IDE's notice");
        reloaded.HasKeymapMigrationNotice(make).Should().BeTrue();
    }

    // Nothing the notice list holds costs another setting (#7635): an unreadable list is dropped and logged once, which costs
    // a notice shown again. A number fails the kind check; a lone surrogate passes it and fails as it is decoded. Guard rows:
    // main keeps de, VB6 and 7 for both.
    [Theory]
    [InlineData("""["RunWithVb6Command:Alt+F8",1]""")]
    [InlineData("""["RunWithVb6Command:Alt+F8","\uD800"]""")]
    [InlineData("""{"RunWithVb6Command:Alt+F8":true}""")]
    public void AnUnreadableNoticeListCostsNoOtherSetting(string notices)
    {
        File.WriteAllText(SettingsPath,
            $$"""{"activeLanguage":"de","activeKeymap":"VB6","tabWidth":7,"keymapMigrationNotices":{{notices}}}""");
        using var log = new CapturedLog();

        var settings = CreateSut();

        settings.ActiveLanguage.Should().Be("de");
        settings.ActiveKeymap.Should().Be("VB6");
        settings.TabWidth.Should().Be(7);
        settings.HasKeymapMigrationNotice("RunWithVb6Command:Alt+F8").Should().BeFalse("the unreadable list is dropped");
        log.Messages.Should().ContainSingle(message => message.Contains("unreadable keymap notice history",
            StringComparison.Ordinal));
    }

    // Guard row: main keeps de, VB6 and 7 (#7635). Reading the rest from a copy with the list taken out refused the file.
    [Fact]
    public void ANoticeListWrittenTwiceCostsNoOtherSetting()
    {
        File.WriteAllText(SettingsPath,
            """{"activeLanguage":"de","keymapMigrationNotices":[],"activeKeymap":"VB6","tabWidth":7,"keymapMigrationNotices":["RunWithVb6Command:F9"]}""");

        var settings = CreateSut();

        settings.ActiveLanguage.Should().Be("de");
        settings.ActiveKeymap.Should().Be("VB6");
        settings.TabWidth.Should().Be(7);
    }

    [Theory]
    [InlineData("""["RunWithVb6Command:Alt+F8",1]""")]
    [InlineData("""["RunWithVb6Command:Alt+F8","\uD800"]""")]
    public void ANoticeSavedOverAnUnreadableListIsKeptWithTheOtherSettings(string notices)
    {
        File.WriteAllText(SettingsPath,
            $$"""{"activeLanguage":"de","activeKeymap":"VB6","tabWidth":7,"keymapMigrationNotices":{{notices}}}""");
        var settings = CreateSut();

        // The save merges the list on disk, which can't be read: this instance's list replaces it, and the rest is saved.
        settings.RecordKeymapMigrationNotices(["MakeWithVb6Command:Shift+F12"]);

        var reloaded = CreateSut();
        reloaded.HasKeymapMigrationNotice("MakeWithVb6Command:Shift+F12").Should().BeTrue();
        reloaded.ActiveLanguage.Should().Be("de");
        reloaded.TabWidth.Should().Be(7);
    }

    [Fact]
    public void LinkedEditingDefaultsOffAndRoundTrips()
    {
        var settings = CreateSut();
        settings.LinkedEditing.Should().BeFalse();
        File.WriteAllText(SettingsPath, "{}");
        CreateSut().LinkedEditing.Should().BeFalse();
        settings.LinkedEditing = true;
        settings.Save();
        using var saved = JsonDocument.Parse(File.ReadAllText(SettingsPath));
        saved.RootElement.GetProperty("linkedEditing").GetBoolean().Should().BeTrue();
        CreateSut().LinkedEditing.Should().BeTrue();
        settings.LinkedEditing = false;
        settings.Save();
        CreateSut().LinkedEditing.Should().BeFalse();
    }

    [Fact]
    public void ListMembersAsYouTypeDefaultsAndRoundTrips()
    {
        var settings = CreateSut();
        settings.ListMembersAsYouType.Should().BeTrue();
        File.WriteAllText(SettingsPath, "{}");
        CreateSut().ListMembersAsYouType.Should().BeTrue();
        settings.ListMembersAsYouType = false;
        settings.Save();
        using var saved = JsonDocument.Parse(File.ReadAllText(SettingsPath));
        saved.RootElement.GetProperty("listMembersAsYouType").GetBoolean().Should().BeFalse();
        CreateSut().ListMembersAsYouType.Should().BeFalse();
        settings.ListMembersAsYouType = true;
        settings.Save();
        CreateSut().ListMembersAsYouType.Should().BeTrue();
    }

    [Fact]
    public void RevocationUrlDefaultsWhenUnsetButPreservesExplicitEmpty()
    {
        CreateSut().RevocationListUrl.Should().Be("https://hexide.io/revocations.json");
        File.WriteAllText(SettingsPath, "{}");
        CreateSut().RevocationListUrl.Should().Be("https://hexide.io/revocations.json");
        File.WriteAllText(SettingsPath, "{\"RevocationListUrl\":null}");
        CreateSut().RevocationListUrl.Should().Be("https://hexide.io/revocations.json");
        var settings = CreateSut();
        settings.RevocationListUrl = "";
        settings.Save();
        CreateSut().RevocationListUrl.Should().BeEmpty();
        settings.RevocationListUrl = "https://example.invalid/custom";
        settings.Save();
        CreateSut().RevocationListUrl.Should().Be("https://example.invalid/custom");
    }

    [Fact]
    public void SavingRetainsPreviousDiskBytesForRecovery()
    {
        var settings = CreateSut();
        settings.TabWidth = 6;
        settings.Save();
        var original = File.ReadAllBytes(SettingsPath);
        settings.TabWidth = 8;
        settings.Save();
        Directory.GetFiles(_tempDir, "settings.json.*.recovery")
            .Select(File.ReadAllBytes).Should().Contain(bytes => bytes.SequenceEqual(original));
        CreateSut().TabWidth.Should().Be(8);
    }

    // Installation scope and persistence decided in #5036.
    [Fact]
    public void RDCoreWin64SettingIsStagedPersistedAndRestored()
    {
        var setting = typeof(SettingsService).GetProperty("RDCoreWin64OnlySetOnWindows");
        var option = typeof(HexIDE.Forms.ViewModels.Options.EnvironmentGeneralPageViewModel).GetProperty("RDCoreWin64OnlySetOnWindows");
        setting.Should().NotBeNull();
        option.Should().NotBeNull();
        var settings = CreateSut();
        setting!.GetValue(settings).Should().Be(false);
        var page = new HexIDE.Forms.ViewModels.Options.EnvironmentGeneralPageViewModel(settings);
        option!.GetValue(page).Should().Be(false);
        setting.SetValue(settings, true);
        page.LoadFromSettings();
        option.GetValue(page).Should().Be(true);
        option.SetValue(page, false);
        setting.GetValue(settings).Should().Be(true);
        page.SaveToSettings();
        setting.GetValue(CreateSut()).Should().Be(false);
        option.SetValue(page, true);
        page.SaveToSettings();
        using (var saved = JsonDocument.Parse(File.ReadAllText(SettingsPath)))
            saved.RootElement.GetProperty("rdcoreWin64OnlySetOnWindows").GetBoolean().Should().BeTrue();
        setting.GetValue(CreateSut()).Should().Be(true);
        page.RestoreDefaults();
        option.GetValue(page).Should().Be(false);
        page.SaveToSettings();
        setting.GetValue(CreateSut()).Should().Be(false);
    }

    [Fact]
    public void InlineValuesToggleIsStagedPersistedAndRestored()
    {
        var settings = CreateSut();
        settings.ShowInlineValues.Should().BeTrue();
        File.WriteAllText(SettingsPath, "{}");
        CreateSut().ShowInlineValues.Should().BeTrue();
        var page = new HexIDE.Forms.ViewModels.Options.EditorGeneralPageViewModel(settings);
        page.ShowInlineValues.Should().BeTrue();
        page.ShowInlineValues = false;
        settings.ShowInlineValues.Should().BeTrue();
        page.SaveToSettings();
        settings.ShowInlineValues.Should().BeFalse();
        CreateSut().ShowInlineValues.Should().BeFalse();
        using var saved = JsonDocument.Parse(File.ReadAllText(SettingsPath));
        saved.RootElement.GetProperty("showInlineValues").GetBoolean().Should().BeFalse();
        page.RestoreDefaults();
        page.ShowInlineValues.Should().BeTrue();
        page.SaveToSettings();
        CreateSut().ShowInlineValues.Should().BeTrue();
    }

    [Fact]
    public void InlayHintsToggleIsStagedPersistedAndRestored()
    {
        var settings = CreateSut();
        settings.ShowInlayHints.Should().BeTrue();
        var page = new HexIDE.Forms.ViewModels.Options.EditorGeneralPageViewModel(settings);
        page.ShowInlayHints.Should().BeTrue();
        page.ShowInlayHints = false;
        settings.ShowInlayHints.Should().BeTrue();
        page.SaveToSettings();
        settings.ShowInlayHints.Should().BeFalse();
        CreateSut().ShowInlayHints.Should().BeFalse();
        page.RestoreDefaults();
        page.ShowInlayHints.Should().BeTrue();
        page.SaveToSettings();
        CreateSut().ShowInlayHints.Should().BeTrue();
    }

    [Fact]
    public void CodeLensesToggleIsStagedPersistedAndRestored()
    {
        var setting = typeof(SettingsService).GetProperty("ShowCodeLenses");
        var option = typeof(HexIDE.Forms.ViewModels.Options.EditorGeneralPageViewModel).GetProperty("ShowCodeLenses");
        setting.Should().NotBeNull();
        option.Should().NotBeNull();
        var settings = CreateSut();
        setting!.GetValue(settings).Should().Be(true);
        var page = new HexIDE.Forms.ViewModels.Options.EditorGeneralPageViewModel(settings);
        option!.SetValue(page, false);
        setting.GetValue(settings).Should().Be(true);
        page.SaveToSettings();
        setting.GetValue(CreateSut()).Should().Be(false);
        page.RestoreDefaults();
        page.SaveToSettings();
        setting.GetValue(CreateSut()).Should().Be(true);
    }

    [Fact]
    public void SavingPreservesFileAtOldStagingName()
    {
        var settings = CreateSut();
        File.WriteAllText(SettingsPath + ".tmp", "user file");
        settings.TabWidth = 8;
        settings.Save();
        CreateSut().TabWidth.Should().Be(8);
        File.ReadAllText(SettingsPath + ".tmp").Should().Be("user file");
    }

    [Theory]
    [InlineData(nameof(SettingsService.RequireVariableDeclaration), true)]
    [InlineData(nameof(SettingsService.AutoListMembers), false)]
    [InlineData(nameof(SettingsService.ListMembersAsYouType), false)]
    [InlineData(nameof(SettingsService.AutoQuickInfo), false)]
    [InlineData(nameof(SettingsService.AutoIndent), false)]
    [InlineData(nameof(SettingsService.TabWidth), 8)]
    [InlineData(nameof(SettingsService.FormatOnSave), true)]
    [InlineData(nameof(SettingsService.ShowGrid), false)]
    [InlineData(nameof(SettingsService.GridWidth), 16)]
    [InlineData(nameof(SettingsService.GridHeight), 16)]
    [InlineData(nameof(SettingsService.AlignToGrid), false)]
    [InlineData(nameof(SettingsService.PromptForProjectOnStartup), false)]
    [InlineData(nameof(SettingsService.StartAutomation), true)]
    [InlineData(nameof(SettingsService.ActiveTheme), "Dark")]
    [InlineData(nameof(SettingsService.ActiveKeymap), "VB6")]
    [InlineData(nameof(SettingsService.ActiveLanguage), "de")]
    [InlineData(nameof(SettingsService.LoadUnsignedAddins), true)]
    [InlineData(nameof(SettingsService.ReloadFilesChangedOutsideIde), false)]
    [InlineData(nameof(SettingsService.RevocationListUrl), "https://example.invalid/revocations.json")]
    [InlineData(nameof(SettingsService.IsStandardToolbarVisible), false)]
    [InlineData(nameof(SettingsService.IsEditToolbarVisible), true)]
    [InlineData(nameof(SettingsService.IsDebugToolbarVisible), true)]
    [InlineData(nameof(SettingsService.IsFormEditorToolbarVisible), true)]
    [InlineData(nameof(SettingsService.IsMinimapVisible), false)]
    [InlineData(nameof(SettingsService.ColorBracketsByDepth), false)]
    [InlineData(nameof(SettingsService.ShowQuickFixBulb), false)]
    [InlineData("IsStickyScrollEnabled", false)]
    [InlineData("StickyScrollDepth", 5)]
    public void Save_PreservesOtherInstancesChanges(string propertyName, object value)
    {
        var first = CreateSut();
        var second = CreateSut();
        var property = typeof(SettingsService).GetProperty(propertyName)!;
        property.SetValue(first, value);
        first.Save();

        second.Window = new WindowData("Normal", 20, 30, 900, 600);

        var reloaded = CreateSut();
        property.GetValue(reloaded).Should().Be(value);
        reloaded.Window.Should().Be(second.Window);
    }

    [Fact]
    public void QuickFixBulb_OptionsLoadSaveAndRestoreDefaults()
    {
        var settings = CreateSut();
        settings.ShowQuickFixBulb.Should().BeTrue();
        settings.ShowQuickFixBulb = false;
        var page = new HexIDE.Forms.ViewModels.Options.EditorGeneralPageViewModel(settings);
        page.ShowQuickFixBulb.Should().BeFalse();
        page.RestoreDefaults();
        page.ShowQuickFixBulb.Should().BeTrue();
        settings.ShowQuickFixBulb.Should().BeFalse("reset previews until Apply");
        page.SaveToSettings();
        CreateSut().ShowQuickFixBulb.Should().BeTrue();
    }

    [Fact]
    public void StickyScroll_OptionsLoadSaveAndRestoreDefaults()
    {
        var settings = CreateSut();
        var enabled = typeof(SettingsService).GetProperty("IsStickyScrollEnabled");
        var depth = typeof(SettingsService).GetProperty("StickyScrollDepth");
        enabled.Should().NotBeNull();
        depth.Should().NotBeNull();
        enabled!.GetValue(settings).Should().Be(true);
        depth!.GetValue(settings).Should().Be(3);
        enabled.SetValue(settings, false);
        depth.SetValue(settings, 7);
        var page = new HexIDE.Forms.ViewModels.Options.EditorGeneralPageViewModel(settings);
        var pageEnabled = page.GetType().GetProperty("IsStickyScrollEnabled")!;
        var pageDepth = page.GetType().GetProperty("StickyScrollDepth")!;
        pageEnabled.GetValue(page).Should().Be(false);
        pageDepth.GetValue(page).Should().Be(7);
        page.RestoreDefaults();
        enabled.GetValue(settings).Should().Be(false, "reset previews until Apply");
        depth.GetValue(settings).Should().Be(7);
        pageEnabled.GetValue(page).Should().Be(true);
        pageDepth.GetValue(page).Should().Be(3);
        page.SaveToSettings();
        settings.Save();
        enabled.GetValue(CreateSut()).Should().Be(true);
        depth.GetValue(CreateSut()).Should().Be(3);
    }

    [Theory]
    [InlineData(-2, 1)]
    [InlineData(100, 10)]
    public void StickyScroll_DepthIsClampedWhenLoading(int input, int expected)
    {
        File.WriteAllText(SettingsPath, "{\"stickyScrollDepth\":" + input + "}");
        var settings = CreateSut();
        var depth = typeof(SettingsService).GetProperty("StickyScrollDepth");
        depth.Should().NotBeNull();
        depth!.GetValue(settings).Should().Be(expected);
    }

    [Fact]
    public void Save_PreservesHandEditsAndUnknownFields()
    {
        var sut = CreateSut();
        File.WriteAllText(SettingsPath,
            """{"revocationListUrl":"https://example.invalid/revocations.json","futureSetting":42}""");

        sut.Window = new WindowData("Normal", 20, 30, 900, 600);

        using var json = JsonDocument.Parse(File.ReadAllText(SettingsPath));
        json.RootElement.GetProperty("revocationListUrl").GetString().Should()
            .Be("https://example.invalid/revocations.json");
        json.RootElement.GetProperty("futureSetting").GetInt32().Should().Be(42);
    }

    [Fact]
    public void ServerChatTools_RoundTrips_AndIsADetachedCopy()
    {
        var sut = CreateSut();
        var chosen = new Dictionary<string, string> { ["rdcore"] = "ask", ["probe"] = "off" };
        sut.ServerChatTools = chosen;
        chosen["rdcore"] = "on";
        sut.ServerChatTools["probe"] = "on";
        sut.Save();

        CreateSut().ServerChatTools.Should().BeEquivalentTo(new Dictionary<string, string> { ["rdcore"] = "ask", ["probe"] = "off" },
            "the person's per-server choice for AI Chat tools persists, and only through the setter (#4257)");
    }

    [Fact]
    public void Load_DoesNotMarkLoadedValuesAsChanges()
    {
        File.WriteAllText(SettingsPath, """{"loadUnsignedAddins":true}""");
        var sut = CreateSut();
        File.WriteAllText(SettingsPath, """{"loadUnsignedAddins":false}""");

        sut.Window = new WindowData("Normal", 20, 30, 900, 600);

        CreateSut().LoadUnsignedAddins.Should().BeFalse();
    }

    [Fact]
    public void Save_DoesNotReplayPreviouslySavedChanges()
    {
        var sut = CreateSut();
        sut.LoadUnsignedAddins = true;
        sut.Save();
        var other = CreateSut();
        other.LoadUnsignedAddins = false;
        other.Save();

        sut.Window = new WindowData("Normal", 20, 30, 900, 600);

        CreateSut().LoadUnsignedAddins.Should().BeFalse();
    }

    [Fact]
    public void Save_WithNoChanges_LeavesFileUntouched()
    {
        var sut = CreateSut();
        const string json = "{ \"revocationListUrl\": \"https://example.invalid/revocations.json\" }";
        File.WriteAllText(SettingsPath, json);

        sut.Save();

        File.ReadAllText(SettingsPath).Should().Be(json);
    }

    [Fact]
    public void Save_CreatesMissingDirectoryAndReplacesFileAtomically()
    {
        var path = Path.Combine(_tempDir, "nested", "settings.json");
        var sut = new SettingsService(path);
        sut.TabWidth = 8;

        sut.Save();

        new SettingsService(path).TabWidth.Should().Be(8);
        File.Exists(path + ".tmp").Should().BeFalse();
    }

    [Fact]
    public void Save_InvalidFileIsPreservedAndPendingChangesCanBeRetried()
    {
        var sut = CreateSut();
        sut.TabWidth = 8;
        File.WriteAllText(SettingsPath, "invalid json");

        sut.Save();

        File.ReadAllText(SettingsPath).Should().Be("invalid json");
        File.WriteAllText(SettingsPath, """{"activeLanguage":"de"}""");
        sut.Save();
        var reloaded = CreateSut();
        reloaded.TabWidth.Should().Be(8);
        reloaded.ActiveLanguage.Should().Be("de");
    }

    [Fact]
    public void Save_PreservesOtherInstancesWindow()
    {
        var first = CreateSut();
        var second = CreateSut();
        first.Window = new WindowData("Normal", 20, 30, 900, 600);

        second.TabWidth = 8;
        second.Save();

        CreateSut().Window.Should().Be(first.Window);
    }

    // Windows refuses to replace a file another handle holds open, even one opened with FileShare.Delete, so the save
    // is a replace only where the platform allows it; there it must not write through the open handle.
    [Fact(Skip = "Windows refuses to replace a file that another handle holds open", SkipWhen = nameof(OnWindows))]
    public void Save_ReplacesFileRatherThanOverwritingOpenReaders()
    {
        const string original = """{"tabWidth":4}""";
        File.WriteAllText(SettingsPath, original);
        var sut = CreateSut();
        using var stream = new FileStream(SettingsPath, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete);
        sut.TabWidth = 8;

        sut.Save();

        using var reader = new StreamReader(stream);
        reader.ReadToEnd().Should().Be(original);
        CreateSut().TabWidth.Should().Be(8);
    }

    public static bool OnWindows => OperatingSystem.IsWindows();

    // ── Defaults ────────────────────────────────────────────────

    [Fact]
    public void Defaults_MatchSettingsDefaults()
    {
        var sut = CreateSut();

        sut.RequireVariableDeclaration.Should().Be(SettingsDefaults.RequireVariableDeclaration);
        sut.AutoListMembers.Should().Be(SettingsDefaults.AutoListMembers);
        sut.ListMembersAsYouType.Should().Be(SettingsDefaults.ListMembersAsYouType);
        sut.AutoQuickInfo.Should().Be(SettingsDefaults.AutoQuickInfo);
        sut.AutoIndent.Should().Be(SettingsDefaults.AutoIndent);
        sut.TabWidth.Should().Be(SettingsDefaults.TabWidth);
        sut.FormatOnSave.Should().Be(SettingsDefaults.FormatOnSave);
        sut.ShowGrid.Should().Be(SettingsDefaults.ShowGrid);
        sut.GridWidth.Should().Be(SettingsDefaults.GridWidth);
        sut.GridHeight.Should().Be(SettingsDefaults.GridHeight);
        sut.AlignToGrid.Should().Be(SettingsDefaults.AlignToGrid);
        sut.PromptForProjectOnStartup.Should().Be(SettingsDefaults.PromptForProjectOnStartup);
        sut.ActiveTheme.Should().Be(SettingsDefaults.ActiveTheme);
        sut.ActiveKeymap.Should().Be(SettingsDefaults.ActiveKeymap);
        sut.ActiveLanguage.Should().Be(SettingsDefaults.ActiveLanguage);
        sut.IsStandardToolbarVisible.Should().Be(SettingsDefaults.IsStandardToolbarVisible);
        sut.IsEditToolbarVisible.Should().Be(SettingsDefaults.IsEditToolbarVisible);
        sut.IsDebugToolbarVisible.Should().Be(SettingsDefaults.IsDebugToolbarVisible);
        sut.IsFormEditorToolbarVisible.Should().Be(SettingsDefaults.IsFormEditorToolbarVisible);
        sut.IsMinimapVisible.Should().Be(SettingsDefaults.IsMinimapVisible);
        sut.ReloadFilesChangedOutsideIde.Should().Be(SettingsDefaults.ReloadFilesChangedOutsideIde);
    }

    [Fact]
    public void Defaults_ReloadFilesChangedOutsideIde_IsTrue()
    {
        var sut = CreateSut();
        sut.ReloadFilesChangedOutsideIde.Should().BeTrue();
    }

    [Fact]
    public void ReloadFilesChangedOutsideIde_RoundTrips_ThroughSaveAndLoad()
    {
        var sut = CreateSut();
        sut.ReloadFilesChangedOutsideIde = false;
        sut.Save();

        var reloaded = CreateSut();
        reloaded.ReloadFilesChangedOutsideIde.Should().BeFalse();
    }

    [Fact]
    public void Defaults_RequireVariableDeclaration_IsFalse()
    {
        var sut = CreateSut();
        sut.RequireVariableDeclaration.Should().BeFalse();
    }

    [Fact]
    public void Defaults_AutoListMembers_IsTrue()
    {
        var sut = CreateSut();
        sut.AutoListMembers.Should().BeTrue();
    }

    [Fact]
    public void Defaults_AutoQuickInfo_IsTrue()
    {
        var sut = CreateSut();
        sut.AutoQuickInfo.Should().BeTrue();
    }

    [Fact]
    public void Defaults_AutoIndent_IsTrue()
    {
        var sut = CreateSut();
        sut.AutoIndent.Should().BeTrue();
    }

    [Fact]
    public void Defaults_TabWidth_Is4()
    {
        var sut = CreateSut();
        sut.TabWidth.Should().Be(4);
    }

    [Fact]
    public void Defaults_FormatOnSave_IsFalse()
    {
        // VB6 leaves the lines nobody touched alone, and formatting doesn't (#8260).
        var sut = CreateSut();
        sut.FormatOnSave.Should().BeFalse();
    }

    // A file written while it was on by default holds true whether or not anyone chose it, and keeps it (#8260).
    [Theory]
    [InlineData("""{"formatOnSave":true}""", true)]
    [InlineData("""{"formatOnSave":false}""", false)]
    [InlineData("""{"tabWidth":8}""", false)]
    public void FormatOnSave_KeepsWhatTheFileSays(string saved, bool expected)
    {
        File.WriteAllText(SettingsPath, saved);
        var settings = CreateSut();
        settings.FormatOnSave.Should().Be(expected);

        settings.GridWidth = 16;
        settings.Save();

        CreateSut().FormatOnSave.Should().Be(expected);
    }

    [Fact]
    public void FormatOnSave_OptionsTurnItOnAndResetTurnsItOff()
    {
        var settings = CreateSut();
        var page = new HexIDE.Forms.ViewModels.Options.EditorGeneralPageViewModel(settings);
        page.FormatOnSave.Should().BeFalse();

        page.FormatOnSave = true;
        page.SaveToSettings();
        settings.Save();
        CreateSut().FormatOnSave.Should().BeTrue();

        page.RestoreDefaults();
        page.FormatOnSave.Should().BeFalse();
        page.SaveToSettings();
        settings.Save();
        CreateSut().FormatOnSave.Should().BeFalse();
    }

    [Fact]
    public void Defaults_ShowGrid_IsTrue()
    {
        var sut = CreateSut();
        sut.ShowGrid.Should().BeTrue();
    }

    [Fact]
    public void Defaults_GridWidth_Is8()
    {
        var sut = CreateSut();
        sut.GridWidth.Should().Be(8);
    }

    [Fact]
    public void Defaults_GridHeight_Is8()
    {
        var sut = CreateSut();
        sut.GridHeight.Should().Be(8);
    }

    [Fact]
    public void Defaults_AlignToGrid_IsTrue()
    {
        var sut = CreateSut();
        sut.AlignToGrid.Should().BeTrue();
    }

    [Fact]
    public void Defaults_StartAutomation_IsOff()
    {
        var sut = CreateSut();
        sut.StartAutomation.Should().BeFalse("any program running as the user can turn it on, so it starts off (#6844)");
    }

    [Fact]
    public void Defaults_PromptForProjectOnStartup_IsTrue()
    {
        var sut = CreateSut();
        sut.PromptForProjectOnStartup.Should().BeTrue();
    }

    // ── Round-trip ──────────────────────────────────────────────

    [Fact]
    public void ActiveLanguage_RoundTrips_ThroughSaveAndLoad()
    {
        var sut = CreateSut();
        sut.ActiveLanguage = "de";
        sut.Save();

        var reloaded = CreateSut();
        reloaded.ActiveLanguage.Should().Be("de");
    }

    // ── Validation ──────────────────────────────────────────────

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-5, 1)]
    [InlineData(33, 32)]
    [InlineData(100, 32)]
    public void TabWidth_Clamps_OutOfRange(int input, int expected)
    {
        var sut = CreateSut();
        sut.TabWidth = input;
        sut.TabWidth.Should().Be(expected);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(4, 4)]
    [InlineData(32, 32)]
    public void TabWidth_Accepts_ValidRange(int input, int expected)
    {
        var sut = CreateSut();
        sut.TabWidth = input;
        sut.TabWidth.Should().Be(expected);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(65, 64)]
    public void GridWidth_Clamps_OutOfRange(int input, int expected)
    {
        var sut = CreateSut();
        sut.GridWidth = input;
        sut.GridWidth.Should().Be(expected);
    }

    // ── PropertyChanged ─────────────────────────────────────────

    [Fact]
    public void PropertyChanged_Fires_WhenSettingChanges()
    {
        var sut = CreateSut();
        using var monitor = sut.Monitor();

        sut.TabWidth = 8;

        monitor.Should().RaisePropertyChangeFor(s => s.TabWidth);
    }

    [Fact]
    public void PropertyChanged_DoesNotFire_WhenSameValue()
    {
        var sut = CreateSut();
        sut.AutoListMembers = true; // already true
        using var monitor = sut.Monitor();

        sut.AutoListMembers = true;

        monitor.Should().NotRaisePropertyChangeFor(s => s.AutoListMembers);
    }
}
