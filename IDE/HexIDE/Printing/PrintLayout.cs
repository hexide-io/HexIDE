using System.Collections.Immutable;
using System.Globalization;
using System.Text;

namespace HexIDE.Printing;

internal readonly record struct PrintBounds(double X, double Y, double Width, double Height);
internal readonly record struct PrintMargins(double Left, double Top, double Right, double Bottom)
{
    // 12.7 mm is half an inch, or 36 points (#45).
    public static PrintMargins Default => new(36, 36, 36, 36);
}

internal sealed record PrintLayoutSettings(double PaperWidth, double PaperHeight, PrintBounds Hardware,
    PrintMargins Margins, double FontSize, int TabWidth, bool LineNumbers = false);
internal sealed record PrintRow(string Text, double X, double Baseline, int? OriginalLine = null);
internal sealed record PrintPage(PrintBounds Body, ImmutableArray<PrintRow> Rows);

internal interface IPrintTextMetrics
{
    (double Ascent, double Height) LineMetrics(double size);
    double Width(string text, double size);
}

internal static class PrintLayout
{
    public static PrintBounds Body(PrintLayoutSettings settings)
    {
        var h = settings.Hardware;
        var m = settings.Margins;
        double[] values = [settings.PaperWidth, settings.PaperHeight, h.X, h.Y, h.Width, h.Height,
            m.Left, m.Top, m.Right, m.Bottom, settings.FontSize];
        if (values.Any(value => !double.IsFinite(value) || value < 0 || value > float.MaxValue)
            || (float)settings.FontSize == 0 || settings.TabWidth is < 1 or > 32
            || h.X + h.Width > settings.PaperWidth || h.Y + h.Height > settings.PaperHeight)
            throw new ArgumentException(null, nameof(settings));

        var left = Math.Max(h.X, m.Left);
        var top = Math.Max(h.Y, m.Top);
        var right = Math.Min(h.X + h.Width, settings.PaperWidth - m.Right);
        var bottom = Math.Min(h.Y + h.Height, settings.PaperHeight - m.Bottom);
        if ((float)right <= (float)left || (float)bottom <= (float)top)
            throw new ArgumentException(null, nameof(settings));

        return new PrintBounds(left, top, right - left, bottom - top);
    }

    public static IEnumerable<PrintPage> Pages(PrintSnapshot snapshot, PrintLayoutSettings settings,
        IPrintTextMetrics metrics)
    {
        var body = Body(settings);
        var (ascent, height) = metrics.LineMetrics(settings.FontSize);
        if (!double.IsFinite(height) || height <= 0 || height > body.Height
            || !double.IsFinite(ascent) || ascent < 0 || ascent > height)
            throw new ArgumentException(null, nameof(metrics));

        foreach (var module in snapshot.Modules)
        {
            var gutter = settings.LineNumbers && !module.Lines.IsEmpty
                ? module.Lines.Max(line => Measure(NumberText(line.OriginalLine) + "  ")) : 0;
            var codeWidth = body.Width - gutter;
            if (codeWidth <= 0)
                throw new ArgumentException(null, nameof(settings));

            var rows = ImmutableArray.CreateBuilder<PrintRow>();
            foreach (var (text, x, number) in ModuleRows(module, body.Width, gutter, codeWidth))
            {
                if ((rows.Count + 1) * height > body.Height)
                {
                    yield return new PrintPage(body, rows.ToImmutable());
                    rows.Clear();
                }
                rows.Add(new PrintRow(text, body.X + x, body.Y + rows.Count * height + ascent, number));
            }
            yield return new PrintPage(body, rows.ToImmutable());
        }

        IEnumerable<(string Text, double X, int? Number)> ModuleRows(PrintModuleSnapshot module,
            double pageWidth, double gutter, double codeWidth)
        {
            foreach (var (title, _) in Wrap(ExpandTabs(module.Name, "", settings.TabWidth), pageWidth, Measure))
                yield return (title, 0, null);

            foreach (var line in module.Lines)
            {
                var text = ExpandTabs(line.Text, line.BeforeSelection, settings.TabWidth);
                var number = settings.LineNumbers ? (int?)line.OriginalLine : null;
                foreach (var (part, indent) in Wrap(text, codeWidth, Measure))
                {
                    yield return (part, gutter + indent, number);
                    number = null;
                }
            }
        }

        double Measure(string text)
        {
            var width = metrics.Width(text, settings.FontSize);
            if (!double.IsFinite(width) || width < 0)
                throw new ArgumentException(null, nameof(metrics));
            return width;
        }
    }

    public static string NumberText(int number) => number.ToString(CultureInfo.InvariantCulture);

    private static IEnumerable<(string Text, double Indent)> Wrap(string text, double width, Func<string, double> measure)
    {
        if (text.Length == 0)
        {
            yield return ("", 0);
            yield break;
        }

        var indentLength = text.Length - text.TrimStart(' ').Length;
        var continuationIndent = indentLength == text.Length ? 0 : measure(text[..indentLength]);
        var start = 0;
        while (start < text.Length)
        {
            var next = start + StringInfo.GetNextTextElementLength(text.AsSpan(start));
            var firstWidth = measure(text[start..next]);
            if (firstWidth > width)
                throw new ArgumentException(null, nameof(width));

            // A deep indent may take all the room on a continuation. Keep the text when it does.
            var indent = start >= indentLength && start != 0 && continuationIndent + firstWidth <= width
                ? continuationIndent : 0;
            var end = next;
            while (end < text.Length)
            {
                next = end + StringInfo.GetNextTextElementLength(text.AsSpan(end));
                if (measure(text[start..next]) + indent > width)
                    break;
                end = next;
            }
            yield return (text[start..end], indent);
            start = end;
        }
    }

    private static string ExpandTabs(string text, string beforeSelection, int tabWidth)
    {
        if (!text.Contains('\t'))
            return text;
        var column = 0;
        var prefix = StringInfo.GetTextElementEnumerator(beforeSelection);
        while (prefix.MoveNext())
            column = NextColumn(prefix.GetTextElement(), column);

        var result = new StringBuilder(text.Length);
        var elements = StringInfo.GetTextElementEnumerator(text);
        while (elements.MoveNext())
        {
            var element = elements.GetTextElement();
            var next = NextColumn(element, column);
            if (element == "\t")
                result.Append(' ', next - column);
            else
                result.Append(element);
            column = next;
        }
        return result.ToString();

        int NextColumn(string element, int position) =>
            position + (element == "\t" ? tabWidth - position % tabWidth : 1);
    }
}
