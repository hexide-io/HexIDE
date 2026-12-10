using HexIDE.Forms.ViewModels;
using HexIDE.Localization;

namespace HexIDE.Tests.ViewModels;

public sealed class FileBrowserViewModelTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("hexide-file-browser-");

    public FileBrowserViewModelTests()
    {
        _directory.CreateSubdirectory("subfolder");
        File.WriteAllText(Path.Combine(_directory.FullName, "a.vbp"), "");
    }

    private FileBrowserViewModel CreateSut() => new(Substitute.For<ILocalizationService>(), _directory.FullName);

    [Fact]
    public void ConstructionDoesNotListEntries()
    {
        var sut = CreateSut();

        sut.Entries.Should().BeEmpty();
    }

    [Fact]
    public void OfferingProjectsBeforeShowDoesNotListEntries()
    {
        var sut = CreateSut();
        var changes = 0;
        sut.Entries.CollectionChanged += (_, _) => changes++;

        sut.OfferProjects(["*.vbp"]);

        changes.Should().Be(0);
        sut.Entries.Should().BeEmpty();
    }

    [Fact]
    public void ChangingFilterBeforeShowDoesNotListEntries()
    {
        var sut = CreateSut();
        var changes = 0;
        sut.Entries.CollectionChanged += (_, _) => changes++;

        sut.SelectedFilterIndex = 1;

        changes.Should().Be(0);
        sut.Entries.Should().BeEmpty();
    }

    [Fact]
    public void ShowListsEntriesUsingTheOfferedPatterns()
    {
        File.WriteAllText(Path.Combine(_directory.FullName, "notes.txt"), "");
        var sut = CreateSut();
        sut.OfferProjects(["*.vbp"]);

        sut.Show();

        sut.Entries.Select(entry => entry.Name).Should().Equal("subfolder", "a.vbp");
    }

    [Fact]
    public void ShowingAgainDoesNotRefreshEntries()
    {
        var sut = CreateSut();
        sut.Show();
        var changes = 0;
        sut.Entries.CollectionChanged += (_, _) => changes++;

        sut.Show();

        changes.Should().Be(0);
    }

    [Fact]
    public void ProjectPatternsAndFilterRefreshTheShownBrowser()
    {
        File.WriteAllText(Path.Combine(_directory.FullName, "notes.txt"), "");
        var sut = CreateSut();
        sut.Show();

        sut.OfferProjects(["*.vbp"]);
        sut.Entries.Select(entry => entry.Name).Should().Equal("subfolder", "a.vbp");

        sut.SelectedFilterIndex = 1;
        sut.Entries.Select(entry => entry.Name).Should().Equal("subfolder", "a.vbp", "notes.txt");
    }

    public void Dispose() => _directory.Delete(recursive: true);
}
