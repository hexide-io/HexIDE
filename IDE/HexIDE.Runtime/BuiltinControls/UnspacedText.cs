using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace HexIDE.Runtime.BuiltinControls;

/// <summary>Where a line can be broken inside a word, which is only in languages that write without spaces.</summary>
internal static class UnspacedText
{
    /// <summary>
    /// The pieces of <paramref name="word"/>. VB6 SP6 on a Japanese Windows breaks after every full-width letter, punctuation too, and not
    /// before one that comes after a Latin letter (measured, #5017). Windows knows Thai's words, and there's no list of them here, so a Thai
    /// line breaks between any two letters unless <paramref name="fullWidthOnly"/>.
    /// </summary>
    internal static IEnumerable<string> Pieces(string word, bool fullWidthOnly = false)
    {
        if (word.All(c => c < '\u0E00'))
            return [word];
        var pieces = new List<string>();
        var before = Kind.Other;
        var letters = StringInfo.GetTextElementEnumerator(word);
        while (letters.MoveNext())
        {
            var letter = letters.GetTextElement();
            // A VB6 String can hold half a character, which is read as U+FFFD here.
            _ = Rune.DecodeFromUtf16(letter, out var first, out _);
            var kind = KindOf(first.Value);
            if (fullWidthOnly && kind == Kind.Unspaced)
                kind = Kind.Other;
            if (pieces.Count == 0 || before == Kind.Wide || before == Kind.Unspaced && kind == Kind.Unspaced)
                pieces.Add(letter);
            else
                pieces[^1] += letter;
            before = kind;
        }
        return pieces;
    }

    private enum Kind { Other, Wide, Unspaced }

    private static Kind KindOf(int letter) => letter switch
    {
        // Thai, Lao, Myanmar and Khmer.
        >= 0x0E00 and <= 0x0EFF or >= 0x1000 and <= 0x109F or >= 0x1780 and <= 0x17FF => Kind.Unspaced,
        >= 0x1100 and <= 0x115F or >= 0x2E80 and <= 0xA4CF or >= 0xAC00 and <= 0xD7A3 or >= 0xF900 and <= 0xFAFF or >= 0xFE30 and <= 0xFE4F
            or >= 0xFF01 and <= 0xFF60 or >= 0xFFE0 and <= 0xFFE6 or >= 0x20000 and <= 0x3FFFD => Kind.Wide,
        _ => Kind.Other,
    };
}
