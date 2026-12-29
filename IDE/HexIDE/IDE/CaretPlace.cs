using System;

namespace HexIDE.IDE;

/// <summary>Where a caret belongs once another version of its text has taken the text's place (#8586).</summary>
internal static class CaretPlace
{
    /// <summary>
    /// The offset in <paramref name="after"/> of the place at <paramref name="offset"/> in <paramref name="before"/>. Lines above
    /// the first difference keep their number, and lines below the last one move with their text. In between, the line's number
    /// stays, as far as the changed part goes. The column stays unless the line is too short for it.
    /// </summary>
    public static int In(string before, string after, int offset)
    {
        offset = Math.Clamp(offset, 0, before.Length);
        if (before == after)
            return offset;
        var (old, now) = (before.Split('\n'), after.Split('\n'));
        var (line, start) = (0, 0);
        while (start + old[line].Length < offset)
            start += old[line++].Length + 1;

        var most = Math.Min(old.Length, now.Length);
        var same = 0;
        while (same < most && old[same] == now[same])
            same++;
        var below = 0;
        while (below < most - same && old[^(below + 1)] == now[^(below + 1)])
            below++;

        var there = line < same ? line
            : line >= old.Length - below ? line + now.Length - old.Length
            : Math.Min(line, Math.Max(same, now.Length - below - 1));
        there = Math.Clamp(there, 0, now.Length - 1);
        var result = 0;
        for (var i = 0; i < there; i++)
            result += now[i].Length + 1;
        return result + Math.Min(offset - start, now[there].TrimEnd('\r').Length);
    }
}
