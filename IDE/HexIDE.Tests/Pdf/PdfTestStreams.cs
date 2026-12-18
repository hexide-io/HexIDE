using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace HexIDE.Tests.Pdf;

internal static class PdfTestStreams
{
    internal static IEnumerable<byte[]> Read(byte[] pdf)
    {
        var source = Encoding.Latin1.GetString(pdf);
        foreach (Match stream in Regex.Matches(source, @"(?s)<<((?:(?!<<).)*?)>>\s*stream\r?\n"))
        {
            var dictionary = stream.Groups[1].Value;
            var length = Regex.Match(dictionary, @"/Length (\d+)");
            if (!length.Success)
                continue;
            using var input = new MemoryStream(pdf, stream.Index + stream.Length,
                int.Parse(length.Groups[1].Value, CultureInfo.InvariantCulture));
            using var expanded = new MemoryStream();
            if (dictionary.Contains("/FlateDecode"))
            {
                using var inflater = new ZLibStream(input, CompressionMode.Decompress);
                inflater.CopyTo(expanded);
            }
            else
                input.CopyTo(expanded);

            yield return expanded.ToArray();
        }
    }
}
