using AvaloniaEdit.Document;
using HexIDE.Utils;

namespace HexIDE.Tests.Utils;

/// <summary>What a carried file indents with, as its own lines show it (#8327).</summary>
public class TextIndentationTests
{
    private static TextIndentation? Of(string text) => TextIndentation.Of(new StringTextSource(text), 4);

    [Theory]
    [InlineData("")]
    [InlineData("a\nb\n")]
    [InlineData("a\n\n   \n\t\nb\n")]
    [InlineData("/*\n * one\n * two\n */\n")]
    [InlineData("name\tage\nAnn\t41\n")]
    public void Nothing_says(string text) => Of(text).Should().BeNull();

    [Theory]
    [InlineData("a:\n  b:\n    c: 1\n", 2)]
    [InlineData("def f():\n    if x:\n        a\n    b\n", 4)]
    [InlineData("f(a,\n  b)\nclass C:\n   def f():\n      x\n   def g():\n      y\n", 3)]
    [InlineData("a\n        b\n", 8)]
    // Back out by two levels at once: the step seen most is still one level.
    [InlineData("a {\n  b {\n    c\n  }\n}\nd {\n  e {\n    f\n}}\n", 2)]
    // Every step is wider than any indent: the tab width.
    [InlineData("a\n            b\n", 4)]
    [InlineData("{\r\n  \"a\": 1\r\n}\r\n", 2)]
    public void Spaces(string text, int size) => Of(text).Should().Be(new TextIndentation(true, size));

    [Theory]
    [InlineData("all:\n\tcc a.c\n")]
    [InlineData("a\n\tb\n\t\tc\n  d\n")]
    public void Tabs(string text) => Of(text).Should().Be(new TextIndentation(false, 4));

    [Fact]
    public void As_many_lines_with_spaces_as_with_tabs_is_spaces() =>
        Of("a\n\tb\n  c\n").Should().Be(new TextIndentation(true, 2));
}
