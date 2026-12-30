using System;
using AvaloniaEdit.Document;

namespace HexIDE.Language;

/// <summary>
/// Places in a text that the server was never sent (#9334). It has read the file itself, maybe in another encoding, and then one letter to it can be two here, or two
/// one. Its columns are for another text after such a letter, and nothing in its answer says so.
/// </summary>
internal static class UnsentText
{
    /// <summary>Whether <paramref name="change"/> can be meant for another place than the one it has here.</summary>
    /// <param name="oldName">The name that a rename changes, or empty for any other edit.</param>
    public static bool CanBeMeantForAnotherPlace(IDocument text, TextChange change, string oldName)
    {
        var there = text.GetText(change.Offset, change.Length);
        if (oldName.Length == 0 || there.Length == 0)
            return HasLetterBeyondAsciiBefore(change.Offset) || HasLetterBeyondAsciiBefore(change.Offset + change.Length);

        // It holds the name, whole. The person can also have asked on Command1_Click or IShape_Draw, and the server changes a part of that, or the other way round. A shifted
        // place starts or ends inside a name, or holds another one.
        return IsInsideAName(change.Offset) || IsInsideAName(change.Offset + change.Length)
            || !there.Contains(oldName, StringComparison.OrdinalIgnoreCase) && !oldName.Contains(there, StringComparison.OrdinalIgnoreCase);

        bool HasLetterBeyondAsciiBefore(int offset)
        {
            for (var at = text.GetLineByOffset(offset).Offset; at < offset; at++)
                if (!char.IsAscii(text.GetCharAt(at))) return true;
            return false;
        }

        bool IsInsideAName(int offset) => offset > 0 && offset < text.TextLength
            && char.IsLetterOrDigit(text.GetCharAt(offset - 1)) && char.IsLetterOrDigit(text.GetCharAt(offset));
    }
}
