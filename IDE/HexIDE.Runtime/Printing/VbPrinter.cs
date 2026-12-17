using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using HexIDE.Runtime.Interpreter;
using SkiaSharp;

namespace HexIDE.Runtime.Printing;

/// <summary>The PDF device's identity and the defaults measured on Microsoft Print to PDF (#7107, oracle PR #7240).</summary>
internal sealed class VbPrinter : ICSharpAsyncProxy, ICSharpPropertyBag
{
    private const double TwipsPerPixel = 2.4;
    private readonly bool metric;
    private readonly BasicInterpreter? program;
    private readonly PrinterFont font;
    private PrinterTextStyle style = PrinterTextStyle.Default;
    private PrintDocument? document;
    private int pageAfterEnd = 1;
    private long foreColor;
    private float? pendingX, pendingY;
    private int y;

    internal VbPrinter(bool metric, BasicInterpreter? program = null)
    {
        this.metric = metric;
        this.program = program;
        font = new PrinterFont(this);
    }

    private int Width => metric ? 11906 : 12240;
    private int Height => metric ? 16838 : 15840;
    private int PixelWidth => metric ? 4961 : 5100;
    private int PixelHeight => metric ? 7016 : 6600;
    private decimal SizeInPoints => style.Pixels * 72m / PrintDocument.Dpi;
    private IPrinterTextMetrics Metrics => program?.PrinterMetrics ?? PrinterTextMetrics.Instance;

    // Measured on Microsoft Print to PDF at every quarter point from 1 to 100, in Arial and Times New Roman alike (#7107's
    // third sitting). A size gets the nearest whole device pixel, except these 34, which got one pixel more. No rule found
    // explains which: they fall in bands that repeat every 18 points.
    private static readonly HashSet<decimal> OnePixelMore =
    [
        4.25m, 7m, 7.25m, 10m, 10.25m, 13m, 22.25m, 25m, 25.25m, 28m, 28.25m, 31m, 40.25m, 43m, 43.25m, 46m, 46.25m, 49m,
        58.25m, 61m, 61.25m, 64m, 64.25m, 67m, 76.25m, 79m, 79.25m, 82m, 82.25m, 85m, 94.25m, 97m, 97.25m, 100m,
    ];

    /// <summary>The device pixels a FontSize write sets, or null for a size not measured.</summary>
    internal static int? FontPixels(double requested)
    {
        if (!double.IsFinite(requested) || requested < 1 || requested > 100)
            return null;
        // Every measured size has two decimals at most. A Single read back from FontSize, such as 9.719999, is taken
        // as the size it rounds to.
        var size = Math.Round((decimal)requested, 2);
        if (Math.Abs((double)size - requested) > 1e-5 * requested)
            return null;
        // A size that is a whole number of device pixels gets that many, as every size FontSize reads back does: 54 of
        // 54 measured, from 3 to 99 points.
        if (size * 100 % 12 == 0)
            return (int)(size / 0.12m);
        if (size * 4 % 1 != 0)
            return null;
        var pixels = (int)Math.Floor(size * 600 / 72 + 0.5m);
        return OnePixelMore.Contains(size) ? pixels + 1 : pixels;
    }

    // After EndDoc, Page reads the finished document's last page + 1 until one of these is read, or a write succeeds.
    // Then it reads 1. Measured member by member in #7107's third sitting. Page, ForeColor, FillColor, the device's names
    // and its settings left Page as it was, as did a write refused with 383 and every member of a Font object held from
    // before EndDoc.
    private static readonly HashSet<string> ClearsPageAfterEnd = new(StringComparer.OrdinalIgnoreCase)
    {
        "CurrentX", "CurrentY", "Font", "FontName", "FontSize", "FontBold", "FontItalic", "FontUnderline", "FontStrikethru",
        "FontTransparent", "FillStyle", "DrawWidth", "DrawMode", "DrawStyle", "ScaleMode", "ScaleLeft", "ScaleTop",
        "ScaleWidth", "ScaleHeight", "Width", "Height", "TwipsPerPixelX", "TwipsPerPixelY", "hDC",
    };

    private static readonly Dictionary<string, string> ReadOnly = new(StringComparer.OrdinalIgnoreCase)
    {
        ["DeviceName"] = "DeviceName", ["DriverName"] = "DriverName", ["Port"] = "Port", ["Page"] = "Page",
        ["TwipsPerPixelX"] = "TwipsPerPixelX", ["TwipsPerPixelY"] = "TwipsPerPixelY", ["hDC"] = "hDC",
    };

    internal static NotImplementedException Refused(string member) => new($"Printer.{member} is not implemented (#7107)");

    void ICSharpProxy.Call(string method, List<Vb6Value> args) =>
        throw new InvalidOperationException("Printer calls must be awaited");

    public Task<Vb6Value?> CallAsync(string method, List<Vb6Value> args)
    {
        var name = method.ToLowerInvariant();
        if (name is "textwidth" or "textheight" && args.Count == 1)
            return Task.FromResult<Vb6Value?>(Measure(name, args[0]));
        if (args.Count != 0)
            throw Refused(method);
        if (name is "newpage" or "enddoc" or "killdoc")
        {
            RequireOutputDevice();
            // Neither operation changes state on an empty document (measured, #7107).
            if (name == "newpage") NewPage();
            else if (name == "enddoc") EndDoc();
            else KillDoc();
            return Task.FromResult<Vb6Value?>(null);
        }
        return Task.FromResult<Vb6Value?>(Read(method));
    }

    private Vb6Value Read(string member)
    {
        var name = member.ToLowerInvariant();
        if (ClearsPageAfterEnd.Contains(name))
            pageAfterEnd = 1;

        return name switch
        {
            "devicename" => new("PDF"),
            "port" => new("PDF:"),
            "drivername" => new("winspool"),
            "scalemode" or "drawwidth" or "fillstyle" or "orientation" or "copies" => new(1),
            "page" => new(document?.Page ?? pageAfterEnd),
            "scaleleft" or "scaletop" => new(0f),
            "currentx" => new(pendingX ?? ToTwips(X)),
            "currenty" => new(pendingY ?? ToTwips(y)),
            "scalewidth" => new((float)Width),
            "scaleheight" => new((float)Height),
            "width" => new((long)Width),
            "height" => new((long)Height),
            "twipsperpixelx" or "twipsperpixely" => new((float)TwipsPerPixel),
            "fontname" => new(style.Family),
            // Single arithmetic: 81 pixels read 9.719999, while Font.Size, a Currency, read 9.72 (#7107's second sitting).
            "fontsize" => new(style.Pixels * 0.12f),
            "fontbold" => new(style.Bold),
            "fontitalic" => new(style.Italic),
            "fontunderline" or "fontstrikethru" => new(false),
            "font" => new(font),
            "forecolor" => new(foreColor),
            "fillcolor" or "zoom" => new(0L),
            "drawstyle" or "duplex" => new(0),
            "drawmode" => new(13),
            "fonttransparent" or "trackdefault" => new(true),
            "papersize" => new(metric ? 9 : 1),
            "colormode" => new(2),
            "printquality" => new(600),
            "paperbin" => new(15),
            "hdc" => throw new NotImplementedException("Printer.hDC is not implemented (#6383)"),
            _ => throw Refused(member),
        };
    }

    public bool TryGetProperty(string name, out Vb6Value value)
    {
        value = Read(name);
        return true;
    }

    public bool TrySetProperty(string name, Vb6Value value)
    {
        if (ReadOnly.TryGetValue(name, out var member))
            throw new VBRunTimeException(new VBStandardError(VBStandardError.PropertySetCantBeUsedWithAReadOnlyProperty.ErrNo,
                $"'{member}' property is read-only"));
        // Writes through a Printers(i) object weren't measured, so they stay refused.
        if (program is null)
            throw Refused(name);
        switch (name.ToLowerInvariant())
        {
            case "currentx": pendingX = Coordinate(value, name); break;
            case "currenty": pendingY = Coordinate(value, name); break;
            case "forecolor":
                var color = (long)VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Long, null).Value!;
                if (color is < 0 or > 0xFFFFFF)
                    throw Refused("ForeColor outside RGB");
                foreColor = color;
                break;
            case "fontname": case "fontsize": case "fontbold": case "fontitalic":
                SetFont(name[4..], value, name);
                break;
            default: throw Refused(name);
        }
        pageAfterEnd = 1;
        return true;
    }

    private void SetFont(string name, Vb6Value value, string member)
    {
        if (program is null)
            throw Refused(member);
        switch (name.ToLowerInvariant())
        {
            case "name":
                // An installed face reads back in its own spelling: "arial" as "Arial". A missing one gives Arial (row 11).
                var family = VbDisplay.ToText(VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.String, null));
                style = style with { Family = Metrics.Family(family) ?? PrinterTextStyle.Default.Family };
                break;
            case "size":
                var size = (double)VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Double, null).Value!;
                style = style with { Pixels = FontPixels(size) ?? throw Refused($"{member} = {size}") };
                break;
            case "bold": style = style with { Bold = VB6BuiltIns.CBool(value).Value is true }; break;
            case "italic": style = style with { Italic = VB6BuiltIns.CBool(value).Value is true }; break;
            default: throw Refused(member);
        }
    }

    private static float Coordinate(Vb6Value value, string name)
    {
        var result = (float)VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Single, null).Value!;
        if (!float.IsFinite(result) || Math.Abs(result) > int.MaxValue)
            throw Refused(name);
        return result;
    }

    // At exactly half a pixel a position goes to the next pixel: CurrentX 30, 150 and 270 twips, 12.5, 62.5 and 112.5
    // pixels, printed from pixels 13, 63 and 113, and so did CurrentY (#7107's third sitting). Negative positions weren't
    // measured.
    private static int ToPixels(float twips) => twips < 0
        ? throw Refused("Print at a negative position")
        : (int)Math.Floor(twips * 5.0 / 12.0 + 0.5);
    private static float ToTwips(int pixels) => (float)Math.Round(pixels * TwipsPerPixel);

    internal int X { get; set; }
    internal bool HasDocument => document is not null;

    internal IPrinterFontMetrics OpenFont() => Metrics.Open(style);

    private Vb6Value Measure(string name, Vb6Value value)
    {
        // TextWidth and TextHeight through a Printers(i) object weren't measured.
        if (program is null)
            throw Refused(name == "textheight" ? "TextHeight" : "TextWidth");
        if (value.IsNull)
            throw new VBRunTimeException(VBStandardError.InvalidUseOfNull);
        var lines = PrinterTextLayout.Lines(VbDisplay.ToText(value));
        using var metrics = OpenFont();
        var result = new Vb6Value(ToTwips(name == "textheight" ? lines.Length * metrics.Height : PrinterTextLayout.Width(lines, metrics)));
        pageAfterEnd = 1;
        return result;
    }

    private void RequireOutputDevice()
    {
        if (program is null)
            throw new VBRunTimeException(VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
    }

    internal VbPrint.ITarget BeginPrint()
    {
        RequireOutputDevice();
        BeginPage();
        return new PrinterTextLayout.Target(this);
    }

    private void BeginPage()
    {
        var left = pendingX is { } x ? ToPixels(x) : X;
        var top = pendingY is { } position ? ToPixels(position) : y;
        pageAfterEnd = 1;
        document ??= new PrintDocument(PixelWidth, PixelHeight, program!.PrinterFontSource);
        document.BeginPage();
        (X, y) = (left, top);
        pendingX = pendingY = null;
    }

    private void NewPage()
    {
        BeginPage();
        document!.EndPage();
        X = y = 0;
    }

    private void FitLine(IPrinterFontMetrics metrics)
    {
        BeginPage();
        if (y + metrics.Height > PixelHeight)
        {
            NewPage();
            BeginPage();
        }
    }

    internal void EndLine(IPrinterFontMetrics metrics)
    {
        FitLine(metrics);
        X = 0;
        y += metrics.Height;
    }

    internal void Draw(string text, IPrinterFontMetrics metrics)
    {
        FitLine(metrics);
        var color = new SKColor((byte)foreColor, (byte)(foreColor >> 8), (byte)(foreColor >> 16));
        X += document!.Draw(text, X, y + metrics.Ascent, style, color, metrics);
    }

    internal void EndDoc()
    {
        if (document is not { } finished)
            return;
        using (finished)
        {
            var pages = finished.Complete();
            document = null;
            X = y = 0;
            pendingX = pendingY = null;
            foreColor = 0;
            pageAfterEnd = pages.Count + 1;

            program!.App.TryGetProperty("Title", out var title);
            program.PrinterOutput.Deliver((string)title.Value!, pages);
        }
    }

    internal void KillDoc()
    {
        if (document is not { } killed)
            return;
        document = null;
        pageAfterEnd = 1;
        foreColor = 0;
        killed.Dispose();
    }

    internal sealed class PrinterFont(VbPrinter owner) : ICSharpAsyncProxy, ICSharpPropertyBag
    {
        void ICSharpProxy.Call(string method, List<Vb6Value> args) =>
            throw new InvalidOperationException("Printer.Font calls must be awaited");

        public Task<Vb6Value?> CallAsync(string method, List<Vb6Value> args) =>
            Task.FromResult<Vb6Value?>(args.Count == 0 ? Read(method) : throw Refused($"Font.{method}"));

        // Reading Printer.Font clears the page after EndDoc; reading or writing a Font object held from before doesn't.
        private Vb6Value Read(string member) => member.ToLowerInvariant() switch
        {
            "name" => new(owner.style.Family),
            "size" => Vb6Value.NewCurrency(owner.SizeInPoints),
            "bold" => new(owner.style.Bold),
            "italic" => new(owner.style.Italic),
            "charset" => new(0),
            "weight" when !owner.style.Bold => new(400),
            _ => throw Refused($"Font.{member}"),
        };

        public bool TryGetProperty(string name, out Vb6Value value)
        {
            value = Read(name);
            return true;
        }

        public bool TrySetProperty(string name, Vb6Value value)
        {
            owner.SetFont(name, value, $"Font.{name}");
            return true;
        }
    }
}
