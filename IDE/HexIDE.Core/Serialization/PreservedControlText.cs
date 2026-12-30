using System.Text.RegularExpressions;
using HexIDE.Language;

namespace HexIDE.Runtime.Serialization;

/// <summary>
/// What the designer needs to know of a control HexIDE does not model, read from the text it is carried as
/// (<c>ComponentInstance.PreservedChildSubtrees</c>). In Core (#5633), since the designer and the VB6 form
/// reader both read it, and it reads only the text.
/// </summary>
public static class PreservedControlText
{
    private static readonly Regex TabIndexLine = new(@"^TabIndex\s*=\s*(\d+)", RegexOptions.IgnoreCase);

    /// <summary>
    /// A designer file's text as a project named <paramref name="now"/> has it, where it was written in one named
    /// <paramref name="was"/>: each of the project's own UserControls is named there by its project as well (#9259).
    /// </summary>
    /// <param name="controls">What those UserControls are called. A project can have the name of a library, whose controls stay that one's.</param>
    internal static string OfProject(string text, string was, string now, IReadOnlySet<string> controls)
    {
        if (was == now)
            return text;
        // The code below can call a Sub of that name.
        var code = Regex.Match(text, @"^Attribute[ \t]", RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.CultureInvariant);
        var designer = code.Success ? code.Index : text.Length;
        return Regex.Replace(text[..designer], @"^([ \t]*Begin[ \t]+)" + Regex.Escape(was) + @"(?=\.(\w+)[ \t]+\w+[ \t]*\r?$)",
            begin => controls.Contains(begin.Groups[2].Value) ? begin.Groups[1].Value + now : begin.Value,
            RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.CultureInvariant) + text[designer..];
    }

    /// <summary>The deepest control in a carried block, counting the block's own control as level 1.</summary>
    internal static int NestingDepth(string text)
    {
        var depth = 0;
        var maxDepth = 0;
        for (var start = 0; start < text.Length;)
        {
            var (end, next) = SourceLines.LineAt(text, start);
            var line = text.AsSpan(start, end - start).Trim();
            if (line.StartsWith("Begin ", StringComparison.OrdinalIgnoreCase))
            {
                depth++;
                maxDepth = Math.Max(maxDepth, depth);
            }
            else if (line.Equals("End", StringComparison.OrdinalIgnoreCase))
                depth--;
            start = next;
        }
        return maxDepth;
    }

    /// <summary>
    /// The TabIndex of each control in a preserved block, its own and those nested in it. Such a control keeps its
    /// place in the tab order, so a new control must not take its number (#925). A line inside a
    /// <c>BeginProperty</c> block is a property's, not a control's. Lines end as <see cref="SourceLines"/> ends them,
    /// so a block read from a file whose lines end with a lone CR is read line by line too.
    /// </summary>
    public static IEnumerable<int> TabIndexes(string text)
    {
        foreach (var number in TabIndexNumbers(text))
            yield return int.Parse(text.AsSpan(number.Start, number.Length), System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// <paramref name="text"/> with the TabIndex of its <paramref name="ordinal"/>th control, in the order
    /// <see cref="TabIndexes"/> reads them, set to <paramref name="value"/>, and nothing else changed.
    /// </summary>
    public static string WithTabIndex(string text, int ordinal, int value)
    {
        var number = TabIndexNumbers(text).ElementAt(ordinal);
        return text.Remove(number.Start, number.Length).Insert(number.Start,
            value.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    private static IEnumerable<(int Start, int Length)> TabIndexNumbers(string text)
    {
        var propertyDepth = 0;
        for (var start = 0; start < text.Length;)
        {
            var (end, next) = SourceLines.LineAt(text, start);
            var raw = text[start..end];
            var line = raw.Trim();
            if (line.StartsWith("BeginProperty", StringComparison.OrdinalIgnoreCase))
                propertyDepth++;
            else if (line.Equals("EndProperty", StringComparison.OrdinalIgnoreCase))
                propertyDepth--;
            else if (propertyDepth == 0 && TabIndexLine.Match(line) is { Success: true } match
                     && int.TryParse(match.Groups[1].Value, out _))
                yield return (start + raw.Length - raw.TrimStart().Length + match.Groups[1].Index,
                    match.Groups[1].Length);
            start = next;
        }
    }
}
