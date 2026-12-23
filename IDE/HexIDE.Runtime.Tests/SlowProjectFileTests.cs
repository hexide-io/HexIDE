using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using HexIDE.Runtime.Making;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// Unusual project files whose reading took minutes (#7933, #7934). What's pinned is the work done, never the time it takes,
/// which depends on the machine. The toolbars of #7932 are in <see cref="ToolbarSerializationTests"/>.
/// </summary>
public class SlowProjectFileTests
{
    // Copying each block's lines into the one around it allocated 97 MB here, and four times that for twice the depth.
    [Fact]
    public void Nested_property_blocks_keep_every_line_once_and_are_not_copied_at_each_level()
    {
        const int depth = 2000;
        var lines = Enumerable.Repeat("      BeginProperty P", depth).Append("         Leaf = 1").Concat(Enumerable.Repeat("      EndProperty", depth)).ToArray();
        var text = "VERSION 5.00\r\nBegin VB.Form Form1\r\n" + string.Join("\r\n", lines) + "\r\nEnd\r\n";
        new VbFrmFormatDeserializer().Deserialize("VERSION 5.00\r\nBegin VB.Form Form1\r\nEnd\r\n");

        var before = GC.GetAllocatedBytesForCurrentThread();
        var (root, _) = new VbFrmFormatDeserializer().Deserialize(text);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        var block = root.OrderedRawProperties.Should().ContainSingle().Which;
        block.Name.Should().Be("P");
        block.RawLines.Should().Equal(lines);
        allocated.Should().BeLessThan(8 << 20);
    }

    [Fact]
    public void Blocks_beside_and_inside_each_other_keep_their_own_fields_and_the_outer_one_every_line()
    {
        const string text = """
            VERSION 5.00
            Begin VB.Form Form1
               BeginProperty Outer
                  A = 1
                  BeginProperty First
                     B = 2
                  EndProperty
                  BeginProperty Second
                     C = 3
                  EndProperty
                  D = 4
               EndProperty
               BeginProperty Next
                  E = 5
               EndProperty
            End
            """;

        var (root, _) = new VbFrmFormatDeserializer().Deserialize(text);

        root.OrderedRawProperties.Select(property => (property.Name, property.RawLines.Count)).Should().Equal(("Outer", 10), ("Next", 3));
        root.OrderedRawProperties[0].RawLines.Select(line => line.Trim()).Should().Equal("BeginProperty Outer", "A = 1",
            "BeginProperty First", "B = 2", "EndProperty", "BeginProperty Second", "C = 3", "EndProperty", "D = 4", "EndProperty");
        var outer = (Dictionary<string, object>)root.Properties["Outer"];
        outer.Keys.Should().Equal("A", "First", "Second", "D");
        ((Dictionary<string, object>)outer["First"]).Keys.Should().Equal("B");
        ((Dictionary<string, object>)outer["Second"]).Keys.Should().Equal("C");
    }

    [Fact]
    public void The_output_s_name_is_read_without_an_expression() =>
        typeof(ProjectOutputPath).GetFields(BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
            .Should().NotContain(field => field.FieldType == typeof(Regex));

    // Every line of up to seven of these parts after the key, read as the expression it replaces read one line.
    [Fact]
    public void An_ExeName32_line_gives_the_name_the_expression_gave()
    {
        var expression = new Regex(@"^\s*ExeName32\s*=\s*""?([^""\r\n]+?)""?\s*$", RegexOptions.IgnoreCase);
        string[] parts = ["\"", " ", "a", "=", "."];
        foreach (var key in new[] { "ExeName32=", " exename32 =", "ExeName32", "ExeName3=", "XExeName32=" })
            for (var length = 0; length <= 7; length++)
                foreach (var line in Lines(key, length))
                {
                    var match = expression.Match(line);
                    var expected = match.Success && match.Groups[1].Value.Trim() is { Length: > 0 } name ? name : null;
                    if (ProjectOutputPath.ExeName32Of(line) != expected)
                        ProjectOutputPath.ExeName32Of(line).Should().Be(expected, "the line is <{0}>", line);
                }

        IEnumerable<string> Lines(string start, int length) =>
            length == 0 ? [start] : parts.SelectMany(part => Lines(start + part, length - 1));
    }
}
