using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using HexIDE.Pdf;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Interpreter;
using SkiaSharp;

namespace HexIDE.Runtime.Printing;

/// <summary>The PDF device's identity and the defaults measured on Microsoft Print to PDF (#7107, oracle PR #7240).</summary>
internal sealed class VbPrinter : ICSharpAsyncProxy, ICSharpPropertyBag, IPrintedTextDevice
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

    /// <summary>
    /// What this machine can't do for a program that asked for nothing unusual: a font it doesn't have, a folder it can't write in.
    /// It's VB6's 482, "Printer error", so the program's own handler runs. A refusal ends the program, and what it hadn't
    /// saved goes with it (#8551).
    /// </summary>
    internal static VBRunTimeException Failed(string why) => new PrinterFailure(why);

    /// <summary>A 482 with its reason kept apart from VB6's words, for the program's end, where it isn't the program's to trap.</summary>
    internal sealed class PrinterFailure(string why) : VBRunTimeException(VBStandardError.PrinterError, why)
    {
        internal string Why { get; } = why;
    }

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

    public int X { get; set; }
    int IPrintedTextDevice.Start => 0;
    internal bool HasDocument => document is not null;

    public IPrinterFontMetrics OpenFont() => Metrics.Open(style);

    private Vb6Value Measure(string name, Vb6Value value)
    {
        // TextWidth and TextHeight through a Printers(i) object weren't measured.
        if (program is null)
            throw Refused(name == "textheight" ? "TextHeight" : "TextWidth");
        if (value.IsNull)
            throw new VBRunTimeException(VBStandardError.InvalidUseOfNull);
        var lines = PrintedTextLayout.Lines(VbDisplay.ToText(value));
        using var metrics = OpenFont();
        var vertical = name == "textheight";
        var twips = ToTwips(vertical ? lines.Length * metrics.Height : PrintedTextLayout.Width(lines, metrics));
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

    // Rows 16 and 17 of the Printer oracle's fifth sitting (#7328) measured drawing.
    // At DrawWidth 1, lines and boxes use a stroke 0.5 units of 1/96 inch wide (oracle lines 874–886).
    private const float ThinStrokePoints = 0.375f;
    // The four dash arrays at DrawWidth 1, converted from 1/96 inch to points (oracle lines 887–910).
    private static readonly IReadOnlyList<float>[] ThinStrokeDashes =
        [[], [2.25f, 0.75f], [0.375f, 0.375f], [1.125f, 0.75f], [1.125f, 0.375f], [], []];

    internal void Line(IReadOnlyList<Vb6Value> args, bool firstStep, bool secondStep, bool shortLine, string? box)
    {
        RequireOutputDevice();
        CheckDrawingMode();
        var state = drawing!;
        var isBox = box is not null;
        var bf = string.Equals(box, "BF", StringComparison.OrdinalIgnoreCase);
        var fill = isBox && (bf || state.FillStyle == 0);
        var end = shortLine ? 0 : 2;
        SKColor? argumentColor = args.Count > end + 2 ? DrawingColor(args[end + 2]) : null;
        var first = shortLine ? DrawingPosition : DrawingPoint(args, 0, firstStep, DrawingPosition);
        var last = DrawingPoint(args, end, secondStep, first);
        var startPixel = (X: DrawingPixel(first.X), Y: DrawingPixel(first.Y));
        var endPixel = (X: DrawingPixel(last.X), Y: DrawingPixel(last.Y));
        var inset = isBox && state.DrawWidth == 10 && state.DrawStyle == 6 ? state.DrawWidth / 2 : 0;
        if (isBox)
            CheckBox(bf, fill, argumentColor.HasValue, inset, startPixel, endPixel);
        else if (startPixel == endPixel)
            throw Refused("A line of no length");

        // Even an invisible pen opens a page, following the measured blank Print (oracle lines 424–437).
        BeginDrawingPage();
        if (state.DrawStyle != 5)
        {
            // The omitted colour is black for a line and ForeColor for a box (oracle lines 926–953).
            var color = argumentColor ?? (isBox ? RgbColor(foreColor) : SKColors.Black);
            var stroke = DrawingStroke(color, isBox);
            if (isBox)
            {
                var (x1, y1) = startPixel;
                var (x2, y2) = endPixel;
                // Fill starts one pixel inside the first corner (oracle lines 955–961).
                if (fill)
                    document!.Draw(FilledRectangle(x1 + 1, y1 + 1, x2, y2, bf ? color : RgbColor(state.FillColor.ToOle())));
                // The outline starts at (x2, y1). Style 6 at width 10 insets it by half the pen (lines 902–920).
                x1 += inset;
                y1 += inset;
                x2 -= inset;
                y2 -= inset;
                document!.Draw(new PdfPath([MoveTo(x2, y1), LineTo(x1, y1), LineTo(x1, y2), LineTo(x2, y2), new PdfClose()])
                {
                    Stroke = stroke,
                });
            }
            else
                document!.Draw(new PdfPath([MoveTo(startPixel.X, startPixel.Y), LineTo(endPixel.X, endPixel.Y)]) { Stroke = stroke });
        }
        (pendingX, pendingY) = (last.X, last.Y);
    }

    internal void PSet(IReadOnlyList<Vb6Value> args, bool step)
    {
        RequireOutputDevice();
        CheckDrawingMode();
        if (args.Count > 2)
            throw Refused("PSet with a colour argument");
        var state = drawing!;
        if (state.DrawStyle != 0)
            throw Refused("PSet with DrawStyle other than 0");
        if (state.DrawWidth is not (1 or 10) && foreColor != 0)
            throw Refused("A thick PSet in a ForeColor other than black");

        var point = DrawingPoint(args, 0, step, DrawingPosition);
        var x = DrawingPixel(point.X);
        var top = DrawingPixel(point.Y);
        BeginDrawingPage();
        // A square at width 1, a round stroke one pixel long above that (oracle lines 874–886, 935–936).
        document!.Draw(state.DrawWidth == 1
            ? FilledRectangle(x, top, x + 1, top + 1, RgbColor(foreColor))
            : new PdfPath([MoveTo(x, top), LineTo(x, top + 1)]) { Stroke = DrawingStroke(SKColors.Black, box: false) });
        (pendingX, pendingY) = (point.X, point.Y);
    }

    private void CheckDrawingMode()
    {
        // Invert and Xor produced the same paths as Copy Pen (oracle lines 965–973).
        if (drawing!.DrawMode is not (6 or 7 or 13))
            throw Refused("Drawing with DrawMode other than 6, 7 or 13");
    }

    private void CheckBox(bool bf, bool fill, bool hasColor, int inset, (int X, int Y) first, (int X, int Y) last)
    {
        var state = drawing!;
        if (!bf && hasColor)
            throw Refused("A B box with a colour argument");
        if (state.DrawWidth is not (1 or 10))
            throw Refused("A box at DrawWidth other than 1 or 10");
        var dashed = state.DrawStyle is >= 1 and <= 4;
        if (state.DrawWidth == 10 && dashed)
            throw Refused("A dashed box above DrawWidth 1");
        if (state.DrawWidth == 10 && !hasColor && foreColor != 0)
            throw Refused("A box above DrawWidth 1 in a ForeColor other than black");
        if (bf && state.FillStyle != 1)
            throw Refused("BF with FillStyle other than 1");
        if (!bf && state.FillStyle > 1)
            throw Refused("Drawing with FillStyle 2 to 7");
        if (fill && (state.DrawWidth != 1 || state.DrawStyle != 0))
            throw Refused("A filled box above DrawWidth 1 or with DrawStyle");
        // Palette and system FillColor fills are unmeasured in the sixth sitting (oracle line 1285).
        if (fill && !bf && state.FillColor.Type != VBColor.ColorType.Raw)
            throw Refused("Drawing with this FillColor");
        if (first.X == last.X || first.Y == last.Y)
            throw Refused("An empty box");
        if ((fill || dashed || inset != 0) && (last.X < first.X || last.Y < first.Y))
            throw Refused("A box whose first point isn't its top left corner");
        // The measured inset box was 96 by 48 units. One no wider than the pen would turn its outline inside out, and what
        // VB6 draws there wasn't measured.
        if (inset != 0 && (last.X - first.X <= 2 * inset || last.Y - first.Y <= 2 * inset))
            throw Refused("A DrawStyle 6 box no wider than its pen");
    }

    private (int X, int Y) DrawingPosition => (pendingX ?? (int)ToTwips(X), pendingY ?? (int)ToTwips(y));

    private (int X, int Y) DrawingPoint(IReadOnlyList<Vb6Value> args, int index, bool step, (int X, int Y) from)
    {
        try
        {
            return (drawing!.Twips(args[index], false, step, from.X), drawing.Twips(args[index + 1], true, step, from.Y));
        }
        catch (VBRunTimeException error) when (error.Error.ErrNo == VBStandardError.Overflow.ErrNo)
        {
            throw Refused("Drawing more than 2^31 twips from the page");
        }
    }

    // Nearest pixel from whole twips (oracle lines 850–854). Half-up follows text's measured ties.
    // Negative half-pixel ties use the same rule by inference.
    private static int DrawingPixel(int twips) => (int)Math.Floor(twips * 5.0 / 12.0 + 0.5);

    private static SKColor DrawingColor(Vb6Value value)
    {
        long rgb;
        try
        {
            rgb = (long)VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Long, null).Value!;
        }
        catch (VBRunTimeException error) when (error.Error.ErrNo == VBStandardError.Overflow.ErrNo)
        {
            throw Refused("Drawing with this colour");
        }
        if (rgb is < 0 or > 0xFFFFFF)
            throw Refused("Drawing with this colour");
        return RgbColor(rgb);
    }

    private static SKColor RgbColor(long rgb) => new((byte)rgb, (byte)(rgb >> 8), (byte)(rgb >> 16));

    private PdfStroke DrawingStroke(SKColor color, bool box)
    {
        var state = drawing!;
        var thin = state.DrawWidth == 1;
        // The thicker pen's width is in device pixels. A width-10 box has mitred joins (oracle lines 876–883).
        return new PdfStroke(thin ? ThinStrokePoints : PrintDocument.Points(state.DrawWidth), color,
            SKStrokeCap.Round, box && !thin ? SKStrokeJoin.Miter : SKStrokeJoin.Round)
        {
            Dashes = thin ? ThinStrokeDashes[state.DrawStyle] : [],
        };
    }

    private static PdfMoveTo MoveTo(int x, int y) => new(PrintDocument.Points(x), PrintDocument.Points(y));
    private static PdfLineTo LineTo(int x, int y) => new(PrintDocument.Points(x), PrintDocument.Points(y));

    private static PdfPath FilledRectangle(int x1, int y1, int x2, int y2, SKColor color) =>
        new([MoveTo(x1, y1), LineTo(x2, y1), LineTo(x2, y2), LineTo(x1, y2), new PdfClose()])
        {
            Fill = new PdfFill(color, EvenOdd: false),
        };

    private void BeginDrawingPage()
    {
        // Drawing keeps the whole-twip position and permits points off the page (oracle lines 858–872).
        UseDeviceContext();
        document ??= new PrintDocument(program!.PrinterFontSource);
        document.BeginPage(PageSize);
    }

    internal VbPrint.ITarget BeginPrint()
    {
        RequireOutputDevice();
        if (scale!.Origin(false) != 0 || scale.TwipsPerUnit(false) < 0)
            throw Refused("Print with a ScaleLeft other than 0 or a negative ScaleWidth");
        UsePosition();
        return new PrintedTextLayout.Target(this);
    }

    /// <summary>A Print that raised nothing has a page, even one that drew nothing (measured, #7107's second sitting). One that
    /// failed before it drew has opened none, so there's nothing for EndDoc to save (#8551).</summary>
    internal void EndPrint() => BeginPage();

    // Print goes by whole pixels from where the program put the position.
    private void UsePosition()
    {
        var left = pendingX is { } x ? ToPixels(x) : X;
        var top = pendingY is { } position ? ToPixels(position) : y;
        UseDeviceContext();
        (X, y) = (left, top);
        pendingX = pendingY = null;
    }

    private void BeginPage()
    {
        UsePosition();
        document ??= new PrintDocument(program!.PrinterFontSource);
        document.BeginPage(PageSize);
    }

    /// <summary>Raises the printer error for text that no font here can print, before anything is drawn or opened.</summary>
    public void Check(string[] parts, IPrinterFontMetrics metrics)
    {
        // The document keeps the fonts it finds. One made only to look in goes again when it finds none.
        var looked = document ?? new PrintDocument(program!.PrinterFontSource);
        try
        {
            foreach (var part in parts)
                if (part.Length != 0)
                    looked.Check(part, style, metrics);
        }
        finally
        {
            if (document is null)
                looked.Dispose();
        }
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

    public void EndLine(IPrinterFontMetrics metrics)
    {
        FitLine(metrics);
        X = 0;
        y += metrics.Height;
    }

    void IPrintedTextDevice.Skip(int x, IPrinterFontMetrics metrics) => X = x;

    public void Draw(string text, IPrinterFontMetrics metrics)
    {
        FitLine(metrics);
        var color = new SKColor((byte)foreColor, (byte)(foreColor >> 8), (byte)(foreColor >> 16));
        X += document!.Draw(text, X, y + metrics.Ascent, style, color, metrics);
    }

    /// <summary>
    /// Saves the document. One that can't be saved stays as it is, its page, position and settings included, so a handler that
    /// tries again saves it or gets the error again, until KillDoc or the program's end. That's HexIDE's choice: what VB6 does
    /// after an EndDoc that fails wasn't measured (#8551).
    /// </summary>
    internal void EndDoc()
    {
        if (document is not { } finished)
        {
            ResetDeviceSettings();
            return;
        }
        var zero = ZeroPosition();
        var pages = finished.AllPages();
        program!.App.TryGetProperty("Title", out var title);
        try
        {
            // The copies are the program's own: they're reset below.
            program.PrinterOutput.Deliver((string)title.Value!, pages, copies);
        }
        catch (PrinterFailure)
        {
            finished.FailureReported = true;
            throw;
        }
        document = null;
        finished.Dispose();
        ResetDeviceSettings();
        (X, y, pendingX, pendingY) = (0, 0, zero.X, zero.Y);
        foreColorEnded = true;
        pageAfterEnd = pages.Count + 1;
    }

    /// <summary>
    /// The end of the program: its open document is saved, or given up. Returns why it couldn't be saved, or null. A document
    /// the program has had the error for isn't tried again: whoever was told it couldn't be printed would get it after all.
    /// </summary>
    internal PrinterFailure? Finish()
    {
        try
        {
            if (document?.FailureReported != true)
                EndDoc();
            return null;
        }
        catch (PrinterFailure failure)
        {
            return failure;
        }
        finally
        {
            KillDoc();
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
