using System.Xml.Linq;

namespace HexIDE.Tests.Themes;

public sealed class DisabledCaptionIncludeTests
{
    private static string Root()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "IDE", "HexIDE", "App.axaml"))) return dir.FullName;
        throw new DirectoryNotFoundException();
    }

    [Fact]
    public void AppIncludesDisabledCaptionStyles()
    {
        var app = File.ReadAllText(Path.Combine(Root(), "IDE", "HexIDE", "App.axaml"));
        XNamespace avalonia = "https://github.com/avaloniaui";
        var styles = XDocument.Parse(app).Root!.Element(avalonia + "Application.Styles")!;
        styles.Elements(avalonia + "StyleInclude").Should().Contain(style =>
            (string?)style.Attribute("Source") == "avares://HexIDE/Themes/DisabledCaptions.axaml");
    }
}
