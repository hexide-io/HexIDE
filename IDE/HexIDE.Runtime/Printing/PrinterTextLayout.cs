using System;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Printing;

// The text layout at the device's resolution (#7107, oracle PRs #7240 and #7271).
internal static class PrinterTextLayout
{
    private const int TabColumns = 8;

    internal static string[] Lines(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');

    internal static int NextTabStop(int x, IPrinterFontMetrics font) => NextStop(x, TabColumns * font.ColumnWidth);

    internal static int NextStop(int x, int step) => ((int)Math.Floor((double)x / step) + 1) * step;

    internal static int Width(string[] lines, IPrinterFontMetrics font)
    {
        var width = 0;
        foreach (var line in lines)
        {
            var x = 0;
            var parts = line.Split('\t');
            for (var index = 0; index < parts.Length; index++)
            {
                if (index != 0)
                    x = NextTabStop(x, font);
                x += font.Measure(parts[index]);
            }
            width = Math.Max(x, width);
        }
        return width;
    }

    internal sealed class Target(VbPrinter printer) : VbPrint.ITarget
    {
        public int Column => printer.X;

        public void NextZone()
        {
            using var font = printer.OpenFont();
            printer.X = NextStop(printer.X, VbPrint.Zone * font.ColumnWidth);
        }

        public void Spc(int count)
        {
            // Spc(-1) went as Spc(0) (#7107's third sitting).
            count = Math.Max(0, count);
            using var font = printer.OpenFont();
            var column = (int)Math.Ceiling((double)printer.X / font.ColumnWidth);
            printer.X = (column + count) * font.ColumnWidth;
        }

        public void Tab(int column)
        {
            // Tab(0) and Tab(-3) went as Tab(1), to the next line when behind it (#7107's third sitting).
            column = Math.Max(1, column);
            using var font = printer.OpenFont();
            var x = (column - 1) * font.ColumnWidth;
            if (x < printer.X)
                printer.EndLine(font);
            printer.X = x;
        }

        public void EndLine()
        {
            using var font = printer.OpenFont();
            printer.EndLine(font);
        }

        public void Write(string text)
        {
            if (text.Length == 0)
                return;
            // A line break goes on at x 0 of the next line, and a tab to the line's next 8-column stop, wherever the
            // text starts (#7107's second and third sittings).
            using var font = printer.OpenFont();
            var lines = Array.ConvertAll(Lines(text), line => line.Split('\t'));
            // All of it before any of it, so text that can't be printed opens no page and leaves no half of itself (#8551).
            foreach (var line in lines)
                printer.Check(line, font);
            for (var row = 0; row < lines.Length; row++)
            {
                if (row != 0)
                    printer.EndLine(font);
                var parts = lines[row];
                for (var index = 0; index < parts.Length; index++)
                {
                    if (index != 0)
                        printer.X = NextTabStop(printer.X, font);
                    if (parts[index].Length != 0)
                        printer.Draw(parts[index], font);
                }
            }
        }
    }
}
