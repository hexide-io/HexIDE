using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Interpreter;
using SkiaSharp;

namespace HexIDE.Runtime.Printing;

/// <summary>The PDF device's identity and the defaults measured on Microsoft Print to PDF (#7107, oracle PR #7240).</summary>
internal sealed class VbPrinter : ICSharpAsyncProxy, ICSharpPropertyBag
{
    private const double TwipsPerPixel = 2.4;
    private readonly int defaultPaperSize;
    private readonly BasicInterpreter? program;
    private readonly PrinterFont font;
    private readonly RuntimeScale? scale;
    private readonly DrawingState? drawing;
    private PrinterTextStyle style = PrinterTextStyle.Default;
    private PrintDocument? document;
    private int pageAfterEnd = 1;
    private int orientation, paperSize, copies, duplex, paperBin;
    private bool trackDefault = true;
    private long foreColor;
    // Set by EndDoc and KillDoc: ForeColor reads what it was until the printer's device context is next used (#7107's fifth
    // sitting, oracle PR #7328), and 0 from then on.
    private bool foreColorEnded;
    private int? pendingX, pendingY;
    private int y;

    internal VbPrinter(bool metric, BasicInterpreter? program = null)
    {
        defaultPaperSize = metric ? 9 : 1;
        this.program = program;
        font = new PrinterFont(this);
        ResetDeviceSettings();
        if (program is not null)
        {
            // #7107, oracle PR #7374: the device pixel and the user scale's units are Singles.
            scale = RuntimeScale.Create(this, vertical => vertical ? Height : Width, (float)TwipsPerPixel, singleUnits: true);
            drawing = new DrawingState(this, 1, 0, 13, 1, VBColor.FromOle(0), true);
        }
    }

    // Portrait device pixels derived from the twips measured for each size in #7107 (oracle PR #7299).
    private static readonly Dictionary<int, (int Width, int Height)> PaperSizes = new()
    {
        [1] = (5100, 6600), [3] = (6600, 10200), [5] = (5100, 8400), [6] = (3300, 5100),
        [7] = (4350, 6300), [8] = (7016, 9921), [9] = (4961, 7016), [11] = (3496, 4961),
        [12] = (6071, 8598), [13] = (4299, 6071),
    };

    private (int Width, int Height) PageSize
    {
        get
        {
            var (width, height) = PaperSizes[paperSize];
            return orientation == 2 ? (height, width) : (width, height);
        }
    }

    private float Width => ToTwips(PageSize.Width);
    private float Height => ToTwips(PageSize.Height);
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
    // before EndDoc. The same uses set ForeColor to 0 after EndDoc or KillDoc (the fifth sitting): see UseDeviceContext.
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

    private static readonly Dictionary<string, string> PageSettings = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Orientation"] = "Orientation", ["PaperSize"] = "PaperSize", ["Copies"] = "Copies", ["Duplex"] = "Duplex",
        ["PaperBin"] = "PaperBin", ["PrintQuality"] = "PrintQuality", ["ColorMode"] = "ColorMode", ["Zoom"] = "Zoom",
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
            // Neither EndDoc nor KillDoc changes the page or position on an empty document (measured, #7107).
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
            UseDeviceContext();
        if (RuntimeScale.TryGet(this, name, out var value))
            return value;
        if (name is "drawwidth" or "drawstyle" or "drawmode" or "fillstyle" or "fillcolor"
            && drawing is not null && drawing.TryGet(name, out value))
            return value;

        return name switch
        {
            "devicename" => new("PDF"),
            "port" => new("PDF:"),
            "drivername" => new("winspool"),
            "scalemode" or "drawwidth" or "fillstyle" => new(1),
            "orientation" => new(orientation),
            "copies" => new(copies),
            "page" => new(document?.Page ?? pageAfterEnd),
            "scaleleft" or "scaletop" => new(0f),
            "currentx" => new(drawing?.ReadPosition(pendingX ?? (int)ToTwips(X), false) ?? ToTwips(X)),
            "currenty" => new(drawing?.ReadPosition(pendingY ?? (int)ToTwips(y), true) ?? ToTwips(y)),
            "scalewidth" => new(Width),
            "scaleheight" => new(Height),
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
            "drawstyle" => new(0),
            "duplex" => new(duplex),
            "drawmode" => new(13),
            "fonttransparent" => new(true),
            "trackdefault" => new(trackDefault),
            "papersize" => new(paperSize),
            "colormode" => new(2),
            "printquality" => new(600),
            "paperbin" => new(paperBin),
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
        var property = name.ToLowerInvariant();
        switch (property)
        {
            case "currentx": pendingX = PositionTwips(Coordinate(value, name), false, name); break;
            case "currenty": pendingY = PositionTwips(Coordinate(value, name), true, name); break;
            case "forecolor":
                var color = (long)VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Long, null).Value!;
                if (color is < 0 or > 0xFFFFFF)
                    throw Refused("ForeColor outside RGB");
                // The write uses the device context first, so the value written stands.
                UseDeviceContext();
                foreColor = color;
                break;
            case "fontname": case "fontsize": case "fontbold": case "fontitalic":
                SetFont(name[4..], value, name);
                break;
            case "scalemode":
                var mode = (int)VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Integer, null).Value!;
                // The scale, DrawWidth and DrawMode use the context after conversion and before validation (#7374).
                UseDeviceContext();
                if (mode is < 0 or > 7)
                    throw Refused("ScaleMode outside 0 to 7");
                RuntimeScale.TrySet(this, name, new(mode));
                break;
            case "scaleleft": case "scaletop": case "scalewidth": case "scaleheight":
                var extent = (float)VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Single, null).Value!;
                UseDeviceContext();
                if (extent == 0 && property is "scalewidth" or "scaleheight")
                {
                    RuntimeScale.TrySet(this, "ScaleMode", 0);
                    throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);
                }
                RuntimeScale.TrySet(this, name, new(extent));
                break;
            case "drawwidth": case "drawmode":
                var number = (int)VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Integer, null).Value!;
                UseDeviceContext();
                if (property == "drawwidth" && drawing!.DrawStyle == 5)
                {
                    if (number < 1)
                        throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);
                }
                else
                    drawing!.TrySet(name, new(number));
                break;
            case "drawstyle":
                drawing!.TrySet(name, value);
                if (drawing.DrawStyle == 5)
                    drawing.TrySet("DrawWidth", 1);
                break;
            case "fillstyle": case "fillcolor":
                drawing!.TrySet(name, value);
                break;
            case "trackdefault":
                var tracksDefault = VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Boolean, null).Value is true;
                if (tracksDefault)
                {
                    // VB6 crashed when TrackDefault was set to True with a document open (#7107, oracle PR #7299).
                    if (HasDocument)
                        throw Refused("TrackDefault = True with a document open");
                    ResetDeviceSettings();
                }
                trackDefault = tracksDefault;
                break;
            default:
                if (!PageSettings.TryGetValue(name, out var setting))
                    throw Refused(name);
                SetPageSetting(setting, value);
                break;
        }
        UseDeviceContext();
        return true;
    }

    private void SetPageSetting(string member, Vb6Value value)
    {
        if (document?.HasPage == true)
            throw new VBRunTimeException(new VBStandardError(396, $"'{member}' property cannot be set within a page"));

        var number = member == "Zoom"
            ? (long)VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Long, null).Value!
            : (int)VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Integer, null).Value!;
        trackDefault = false;
        // #7107 / oracle PR #7299: Copies follows the measured class drivers. Duplex and PaperBin use the
        // documented vbPRDP* and vbPRBN* constants as the design's compatibility ranges.
        switch (member)
        {
            case "Orientation" when number is 1 or 2: orientation = (int)number; break;
            case "PaperSize" when PaperSizes.ContainsKey((int)number): paperSize = (int)number; break;
            case "Copies" when number is >= 1 and <= 999: copies = (int)number; break;
            case "Duplex" when number is >= 1 and <= 3: duplex = (int)number; break;
            case "PaperBin" when number is (>= 1 and <= 11) or 14: paperBin = (int)number; break;
            case "PrintQuality" when number is (>= -4 and <= -1) or > 0:
            case "ColorMode" when number is 1 or 2:
            case "Zoom" when number > 0:
                break;
            default: throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);
        }
    }

    private void ResetDeviceSettings()
    {
        orientation = 1;
        paperSize = defaultPaperSize;
        copies = 1;
        duplex = 0;
        paperBin = 15;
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

    private int PositionTwips(float units, bool vertical, string name)
    {
        var twips = (units - scale!.Origin(vertical)) * scale.TwipsPerUnit(vertical);
        if (!double.IsFinite(twips) || twips < int.MinValue || twips > int.MaxValue)
            throw Refused(name);
        return DrawingState.Whole(twips);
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
        var vertical = name == "textheight";
        var twips = ToTwips(vertical ? lines.Length * metrics.Height : PrinterTextLayout.Width(lines, metrics));
        var result = new Vb6Value((float)(twips / scale!.TwipsPerUnit(vertical)));
        UseDeviceContext();
        return result;
    }

    internal void Scale(IReadOnlyList<Vb6Value> points)
    {
        if (scale is null)
            throw Refused("Scale");
        UseDeviceContext();
        RuntimeScale.Statement(this, points);
    }

    private void RequireOutputDevice()
    {
        if (program is null)
            throw new VBRunTimeException(VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
    }

    internal VbPrint.ITarget BeginPrint()
    {
        RequireOutputDevice();
        if (scale!.Origin(false) != 0 || scale.TwipsPerUnit(false) < 0)
            throw Refused("Print with a ScaleLeft other than 0 or a negative ScaleWidth");
        BeginPage();
        return new PrinterTextLayout.Target(this);
    }

    private void BeginPage()
    {
        var left = pendingX is { } x ? ToPixels(x) : X;
        var top = pendingY is { } position ? ToPixels(position) : y;
        UseDeviceContext();
        document ??= new PrintDocument(program!.PrinterFontSource);
        document.BeginPage(PageSize);
        (X, y) = (left, top);
        pendingX = pendingY = null;
    }

    private void NewPage()
    {
        var zero = ZeroPosition();
        BeginPage();
        document!.EndPage();
        (X, y, pendingX, pendingY) = (0, 0, zero.X, zero.Y);
    }

    // NewPage and EndDoc set the position to 0 units, off the page with some origins (#7107's sixth sitting, oracle
    // PR #7374). A 0 more than 2^31 twips from the page wasn't measured, so it's refused before either changes anything:
    // an overflow, which a program can trap, would have come after EndDoc took the pages.
    private (int X, int Y) ZeroPosition() => (ZeroUnits(false), ZeroUnits(true));

    private int ZeroUnits(bool vertical)
    {
        var twips = -scale!.Origin(vertical) * scale.TwipsPerUnit(vertical);
        return twips is > int.MinValue and < int.MaxValue
            ? DrawingState.Whole(twips)
            : throw Refused("NewPage or EndDoc with the scale's 0 more than 2^31 twips from the page");
    }

    // A line that doesn't fit starts the next page at its top edge in every scale, and keeps CurrentX. NewPage's reset to
    // 0 units isn't used here: in a flipped scale that's the bottom edge (#7107's sixth sitting, oracle PR #7374).
    private void FitLine(IPrinterFontMetrics metrics)
    {
        BeginPage();
        if (y + metrics.Height > document!.PixelHeight)
        {
            document.EndPage();
            y = 0;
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
        // Reported with the document, as the program set it: EndDoc then restores the device settings.
        var copiesAtEnd = copies;
        var zero = document is null ? default : ZeroPosition();
        ResetDeviceSettings();
        if (document is not { } finished)
            return;
        using (finished)
        {
            var pages = finished.Complete();
            document = null;
            (X, y, pendingX, pendingY) = (0, 0, zero.X, zero.Y);
            foreColorEnded = true;
            pageAfterEnd = pages.Count + 1;

            program!.App.TryGetProperty("Title", out var title);
            program.PrinterOutput.Deliver((string)title.Value!, pages, copiesAtEnd);
        }
    }

    internal void KillDoc()
    {
        ResetDeviceSettings();
        if (document is not { } killed)
            return;
        document = null;
        pageAfterEnd = 1;
        foreColorEnded = true;
        killed.Dispose();
    }

    // After EndDoc or KillDoc, the first use of the printer's device context: a member that sets Page back to 1 after
    // EndDoc, a write that succeeds, text measured or output. ForeColor then reads 0 (#7107's fifth sitting, oracle
    // PR #7328: read after EndDoc, ForeColor kept its value until CurrentX or DrawWidth was read, or a member was written).
    private void UseDeviceContext()
    {
        pageAfterEnd = 1;
        if (!foreColorEnded)
            return;
        foreColor = 0;
        foreColorEnded = false;
    }

    internal void SelectDevice()
    {
        EndDoc();
        trackDefault = false;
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
