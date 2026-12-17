using Avalonia.Platform.Storage;
using HexIDE.Forms.ViewModels.Options;
using HexIDE.IDE;
using HexIDE.Localization;

namespace HexIDE.Tests.ViewModels;

/// <summary>
/// Options' printed-documents folder (#7107, task 3.6b): a folder the picker returns is taken only if it's on this computer's
/// own drives, asked of its path alone, and the setting is written when Options is applied.
/// </summary>
public class EnvironmentGeneralPrintedDocumentsTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("hexide-printouts-").FullName;
    private readonly ISettingsService settings = Substitute.For<ISettingsService>();
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();
    private readonly EnvironmentGeneralPageViewModel page;

    public EnvironmentGeneralPrintedDocumentsTests()
    {
        var localization = Substitute.For<ILocalizationService>();
        localization.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>() + " {0}");
        page = new EnvironmentGeneralPageViewModel(settings, windows, localization);
    }

    public void Dispose() => Directory.Delete(folder);

    [Fact]
    public async Task A_local_folder_the_picker_returns_is_taken_and_saved()
    {
        windows.OpenFolderPickerAsync(Arg.Any<FolderPickerOpenOptions>()).Returns(folder);

        await page.BrowsePrintedDocumentsFolderCommand.ExecuteAsync(null);
        page.SaveToSettings();

        page.PrintedDocumentsFolder.Should().Be(folder);
        page.UsesDefaultPrintedDocumentsFolder.Should().BeFalse();
        page.PrintedDocumentsFolderRefusal.Should().BeNull();
        settings.Received().PrintedDocumentsFolder = folder;
        await windows.Received(1).OpenFolderPickerAsync(Arg.Is<FolderPickerOpenOptions>(options => !options.AllowMultiple));
    }

    [Theory]
    [InlineData(@"\\host\share\Printouts")]
    [InlineData("//host/share/Printouts")]
    [InlineData("relative")]
    public async Task A_folder_off_this_computers_drives_is_refused_and_the_setting_is_kept(string picked)
    {
        settings.PrintedDocumentsFolder.Returns(folder);
        page.LoadFromSettings();
        windows.OpenFolderPickerAsync(Arg.Any<FolderPickerOpenOptions>()).Returns(picked);

        await page.BrowsePrintedDocumentsFolderCommand.ExecuteAsync(null);

        page.PrintedDocumentsFolder.Should().Be(folder);
        page.PrintedDocumentsFolderRefusal.Should().Be("Str.Options.Environment.PrintedDocuments.NotLocal " + picked);
    }

    [Fact]
    public async Task A_cancelled_picker_changes_nothing()
    {
        windows.OpenFolderPickerAsync(Arg.Any<FolderPickerOpenOptions>()).Returns((string?)null);

        await page.BrowsePrintedDocumentsFolderCommand.ExecuteAsync(null);

        page.PrintedDocumentsFolder.Should().BeNull();
        page.PrintedDocumentsFolderRefusal.Should().BeNull();
    }

    [Fact]
    public void Use_default_and_Restore_defaults_go_back_to_Printouts_in_Documents()
    {
        settings.PrintedDocumentsFolder.Returns(folder);
        page.LoadFromSettings();

        page.UseDefaultPrintedDocumentsFolderCommand.Execute(null);
        page.PrintedDocumentsFolder.Should().BeNull();
        page.UsesDefaultPrintedDocumentsFolder.Should().BeTrue();

        page.LoadFromSettings();
        page.RestoreDefaults();
        page.PrintedDocumentsFolder.Should().BeNull();
    }
}
