using System;
using System.Collections.Generic;

namespace HexIDE.Runtime.BuiltinControls;

/// <summary>
/// Puts a caption that's wider than its button on several lines, as VB6 SP6 does (#8893):
/// docs/vb6-fidelity-oracle/pictures-and-long-captions-on-buttons.md.
/// </summary>
internal static class CaptionBreaks
{
    /// <summary>
    /// <paramref name="caption"/> with a line feed at each break. Its own line breaks count, and it breaks between words. A word that's too
    /// long by itself is broken too, unless <paramref name="wholeWords"/>, as on a button with <c>Style</c> 1.
    /// </summary>
    internal static string Apply(string caption, double room, Func<string, double> width, bool wholeWords) => Apply(caption, room, width, wholeWords, out _);

    /// <param name="widest">How wide the widest line is, with the space it's broken at where that still fits (measured, #9009).</param>
    internal static string Apply(string caption, double room, Func<string, double> width, bool wholeWords, out double widest)
    {
        widest = 0;
        double Shown(string text) => width(VBCaption.Parse(text).Shown);
        var lines = new List<string>();
        foreach (var line in caption.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            if (Shown(line) <= room)
            {
                lines.Add(line);
                widest = Math.Max(widest, Shown(line));
                continue;
            }
            string? current = null;
            foreach (var word in line.Split(' '))
            {
                if (current is not null && Shown(current + " " + word) <= room)
                {
                    current += " " + word;
                    continue;
                }
                if (current is not null)
                {
                    lines.Add(current);
                    widest = Math.Max(widest, Shown(current + " ") is var spaced && spaced <= room ? spaced : Shown(current));
                }
                current = word;
                while (!wholeWords && Shown(current) > room && Fitting(current, room, Shown) is var length && length < current.Length)
                {
                    lines.Add(current[..length]);
                    widest = Math.Max(widest, Shown(current[..length]));
                    current = current[length..];
                }
            }
            lines.Add(current ?? "");
            widest = Math.Max(widest, Shown(current ?? ""));
        }
        return string.Join('\n', lines);
    }

    // How much of a word fits, one character at least. An & stays with the character it marks.
    private static int Fitting(string word, double room, Func<string, double> shown)
    {
        var length = 0;
        while (length < word.Length)
        {
            var next = length + (word[length] == '&' || char.IsHighSurrogate(word[length]) ? 2 : 1);
            if (next > word.Length || length > 0 && shown(word[..next]) > room)
                return length == 0 ? word.Length : length;
            length = next;
        }
        return length;
    }
}
