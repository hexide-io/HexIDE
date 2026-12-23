namespace HexIDE.Tests.Infrastructure;

/// <summary>
/// The IDE's own frames are <c>HexIDE.Chrome</c>'s <c>Bevel</c> (#7491): it stays crisp at 125% and 150%, and it's the one an
/// add-in's look can theme. A <c>ClassicBorderDecorator</c> in a new view would draw nothing in either look, and nobody would notice.
/// </summary>
public class IdeFrameTests
{
    private static readonly string[] Kept =
    [
        // A form being designed, which no look may change.
        "VisualDesigner/Views/FormEditView.axaml",
        "Controls/MDI/MDIWindow.axaml",
        "Controls/MDI/MDIWindow.axaml.cs",
        // A selector left from the Classic theme's button.
        "Controls/Properties/PropertyBox.axaml",
        // Says who is driving the IDE, so no look may change it.
        "Automation/AutomationPipeSection.cs",
        "Automation/AutomationStatusSection.cs",
    ];

    [Fact]
    public void OnlyTheListedFilesUseClassicBorderDecorator()
    {
        var root = Path.Combine(RepoTree.Root(), "IDE", "HexIDE");
        var users = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Where(file => Path.GetExtension(file) is ".axaml" or ".cs")
            .Select(file => (File: file, Name: Path.GetRelativePath(root, file).Replace(Path.DirectorySeparatorChar, '/')))
            .Where(each => !each.Name.StartsWith("obj/", StringComparison.Ordinal) && !each.Name.StartsWith("bin/", StringComparison.Ordinal))
            .Where(each => File.ReadAllText(each.File).Contains("ClassicBorderDecorator", StringComparison.Ordinal))
            .Select(each => each.Name);

        users.Should().BeEquivalentTo(Kept, "a view of the IDE's own frames with chrome:Bevel");
    }
}
