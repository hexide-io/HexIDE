using System.Text;
using HexIDE.Language;

namespace HexIDE.Runtime.Serialization;

internal static class Vb6LineEndings
{
    // Only VB6's physical terminators (#1020). Other characters, including Unicode separators in quoted text, are data.
    internal static string ToCrLf(string text)
    {
        StringBuilder? output = null;
        var copiedThrough = 0;
        for (var start = 0; start < text.Length;)
        {
            var (end, next) = SourceLines.LineAt(text, start);
            if (next - end == 1)
            {
                output ??= new StringBuilder(text.Length);
                output.Append(text.AsSpan(copiedThrough, end - copiedThrough)).Append("\r\n");
                copiedThrough = next;
            }
            start = next;
        }
        return output is null ? text : output.Append(text.AsSpan(copiedThrough)).ToString();
    }
}
