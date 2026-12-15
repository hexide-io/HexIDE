using System.Xml.Linq;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.Pdf;

public class PdfProjectTests
{
    [Fact]
    public void PdfProjectHasNoHexIdeDependencies()
    {
        var path = Path.Combine(RepoTree.Root(), "IDE", "HexIDE.Pdf", "HexIDE.Pdf.csproj");
        var references = XDocument.Load(path).Descendants("ProjectReference")
            .Select(reference => (string?)reference.Attribute("Include"));

        references.Should().BeEmpty("the IDE and runtime must be able to use the PDF project independently");
    }
}
