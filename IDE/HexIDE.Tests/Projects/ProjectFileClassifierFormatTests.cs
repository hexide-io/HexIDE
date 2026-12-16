using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Tests.Projects;

public class ProjectFileClassifierFormatTests
{
    [Theory]
    [InlineData("C.xcls", ProjectFileKind.ClassModule)]
    [InlineData("C.XCLS", ProjectFileKind.ClassModule)]
    [InlineData("F.xfrm", ProjectFileKind.Form)]
    [InlineData("F.XFRM", ProjectFileKind.Form)]
    [InlineData("notes.md", ProjectFileKind.RelatedDocument)]
    [InlineData("LICENSE", ProjectFileKind.RelatedDocument)]
    [InlineData("C.cls", ProjectFileKind.RelatedDocument)]
    [InlineData("F.frm", ProjectFileKind.RelatedDocument)]
    public void Classification_uses_the_formats_extensions(string path, ProjectFileKind expected)
    {
        var format = new StandInFormat { FormExtension = "xfrm", ClassExtension = "xcls" };

        ProjectFileClassifier.Classify(path, format).Should().Be(expected);
    }
}
