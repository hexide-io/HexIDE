using System;
using System.Collections.Generic;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Printing;

/// <summary>What a <c>Print</c> writes on: the Printer's page, or the surface of a form or a PictureBox. All of it is in the device's
/// pixels.</summary>
internal interface IPrintedTextDevice
{
    int X { get; set; }

    /// <summary>Where a line starts: 0 in the program's own units, which the columns, zones and tabs count from.</summary>
    int Start { get; }

    IPrinterFontMetrics OpenFont();
    void EndLine(IPrinterFontMetrics font);

    /// <summary>Raises the error that drawing this line would, before any of it is drawn.</summary>
    void Check(string[] parts, IPrinterFontMetrics font);

    /// <summary>Draws a text at <see cref="X"/>, and moves it past the text.</summary>
    void Draw(string text, IPrinterFontMetrics font);

    /// <summary>Goes on to <paramref name="x"/> for a tab inside a text.</summary>
    void Skip(int x, IPrinterFontMetrics font);
}

/// <summary>
/// Where a <c>Print</c> puts its items, and how wide and high a text is, for the Printer (#7107, oracle PRs #7240 and #7271) and for a form
/// and a PictureBox (#989): docs/vb6-fidelity-oracle/print-on-a-form-zones-columns-currentx-and-textwidth.md. A column is the font's average
/// character, a zone 14 columns, and a tab inside a text goes to the next stop, one every eight columns.
/// </summary>
internal static class PrintedTextLayout
{
    private const int TabColumns = 8;

    internal static string[] Lines(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');

    // Counted from the line's start, and short of it too: from -100 pixels the next stop is -40, not 0 (measured on a form).
    private static int NextTabStop(int x, IPrinterFontMetrics font)
    {
        var step = TabColumns * font.ColumnWidth;
        return (x / step + 1) * step;
    }

    // The columns that are used up at x. A started one counts whole, and short of the start there are none (measured on a form).
    private static int Columns(int x, IPrinterFontMetrics font) => x <= 0 ? 0 : (x + font.ColumnWidth - 1) / font.ColumnWidth;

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

    internal sealed class Target(IPrintedTextDevice device) : VbPrint.ITarget
    {
        public int Column => device.X;

        public void NextZone()
        {
            using var font = device.OpenFont();
            device.X = device.Start + (Columns(device.X - device.Start, font) / VbPrint.Zone + 1) * VbPrint.Zone * font.ColumnWidth;
        }

        public void Spc(int count)
        {
            // Spc(-1) went as Spc(0) (#7107's third sitting).
            count = Math.Max(0, count);
            using var font = device.OpenFont();
            device.X = device.Start + (Columns(device.X - device.Start, font) + count) * font.ColumnWidth;
        }

        public void Tab(int column)
        {
            // Tab(0) and Tab(-3) went as Tab(1), to the next line when behind it (#7107's third sitting).
            column = Math.Max(1, column);
            using var font = device.OpenFont();
            var x = (column - 1) * font.ColumnWidth;
            if (x < device.X - device.Start)
                device.EndLine(font);
            device.X = device.Start + x;
        }

        public void EndLine()
        {
            using var font = device.OpenFont();
            device.EndLine(font);
        }

        public void Write(string text)
        {
            if (text.Length == 0)
                return;
            // A line break goes on at the start of the next line, and a tab to the line's next 8-column stop, wherever the
            // text starts (#7107's second and third sittings).
            using var font = device.OpenFont();
            var lines = Array.ConvertAll(Lines(text), line => line.Split('\t'));
            // All of it before any of it, so text that can't be printed opens no page and leaves no half of itself (#8551).
            foreach (var line in lines)
                device.Check(line, font);
            for (var row = 0; row < lines.Length; row++)
            {
                if (row != 0)
                    device.EndLine(font);
                var parts = lines[row];
                for (var index = 0; index < parts.Length; index++)
                {
                    if (index != 0)
                        device.Skip(device.Start + NextTabStop(device.X - device.Start, font), font);
                    if (parts[index].Length != 0)
                        device.Draw(parts[index], font);
                }
            }
        }
    }

    /// <summary>Keeps a list's items until all of them have been read, since an error in one leaves a form as it was (measured, #989).</summary>
    internal sealed class Whole : VbPrint.ITarget
    {
        private readonly List<Action<VbPrint.ITarget>> steps = [];

        public int Column => 0;
        public void Write(string text) => steps.Add(target => target.Write(text));
        public void NextZone() => steps.Add(target => target.NextZone());
        public void Spc(int count) => steps.Add(target => target.Spc(count));
        public void Tab(int column) => steps.Add(target => target.Tab(column));
        public void BareTab() => steps.Add(target => target.BareTab());
        public void EndLine() => steps.Add(target => target.EndLine());

        internal void PrintOn(VbPrint.ITarget target)
        {
            foreach (var step in steps)
                step(target);
        }
    }
}
