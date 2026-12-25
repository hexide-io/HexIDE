using HexIDE.Pdf;
using HexIDE.Runtime.Printing;

namespace HexIDE.Runtime.Tests;

public class PrintDocumentPathTests
{
    [Fact]
    public void Paths_are_kept_on_the_open_page_in_order()
    {
        using var document = new PrintDocument(_ => throw new InvalidOperationException());
        var first = new PdfPath([new PdfMoveTo(1, 2), new PdfLineTo(3, 4)]);
        var second = new PdfPath([new PdfMoveTo(5, 6), new PdfLineTo(7, 8)]);

        document.BeginPage((4961, 7016));
        document.Draw(first);
        document.Draw(second);

        document.AllPages().Should().ContainSingle().Which.Items.Should().Equal(first, second);
    }

    [Fact]
    public void Drawing_a_path_requires_an_open_page()
    {
        using var document = new PrintDocument(_ => throw new InvalidOperationException());

        var draw = () => document.Draw(new PdfPath([]));

        draw.Should().ThrowExactly<InvalidOperationException>();
    }
}
