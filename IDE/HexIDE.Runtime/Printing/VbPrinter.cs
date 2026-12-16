using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Printing;

/// <summary>The PDF device's identity and the defaults measured on Microsoft Print to PDF (#7107, oracle PR #7240).</summary>
internal sealed class VbPrinter(bool metric) : ICSharpAsyncProxy, ICSharpPropertyBag
{
    private const string FontFace = "Arial";
    private const decimal FontSize = 8.28m;
    private readonly PrinterFont font = new();
    private int Width => metric ? 11906 : 12240;
    private int Height => metric ? 16838 : 15840;

    private static readonly Dictionary<string, string> ReadOnly = new(StringComparer.OrdinalIgnoreCase)
    {
        ["DeviceName"] = "DeviceName", ["DriverName"] = "DriverName", ["Port"] = "Port", ["Page"] = "Page",
        ["TwipsPerPixelX"] = "TwipsPerPixelX", ["hDC"] = "hDC",
    };

    internal static NotImplementedException Refused(string member) => new($"Printer.{member} is not implemented (#7107)");

    void ICSharpProxy.Call(string method, List<Vb6Value> args) =>
        throw new InvalidOperationException("Printer calls must be awaited");

    public Task<Vb6Value?> CallAsync(string method, List<Vb6Value> args)
    {
        if (args.Count != 0)
            throw Refused(method);
        // Neither operation changes state on an empty document (measured, #7107). This slice cannot draw anything.
        var name = method.ToLowerInvariant();
        return Task.FromResult(name is "enddoc" or "killdoc" ? (Vb6Value?)null : Read(method));
    }

    private Vb6Value Read(string member) => member.ToLowerInvariant() switch
    {
        "devicename" => new("PDF"),
        "port" => new("PDF:"),
        "drivername" => new("winspool"),
        "scalemode" or "page" or "drawwidth" or "fillstyle" or "orientation" or "copies" => new(1),
        "scaleleft" or "scaletop" or "currentx" or "currenty" => new(0f),
        "scalewidth" => new((float)Width),
        "scaleheight" => new((float)Height),
        "width" => new((long)Width),
        "height" => new((long)Height),
        "twipsperpixelx" or "twipsperpixely" => new(2.4f),
        "fontname" => new(FontFace),
        "fontsize" => new((float)FontSize),
        "fontbold" or "fontitalic" or "fontunderline" or "fontstrikethru" => new(false),
        "font" => new(font),
        "forecolor" or "fillcolor" or "zoom" => new(0L),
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
        throw Refused(name);
    }

    internal sealed class PrinterFont : ICSharpAsyncProxy, ICSharpPropertyBag
    {
        void ICSharpProxy.Call(string method, List<Vb6Value> args) =>
            throw new InvalidOperationException("Printer.Font calls must be awaited");

        public Task<Vb6Value?> CallAsync(string method, List<Vb6Value> args) =>
            Task.FromResult<Vb6Value?>(args.Count == 0 ? Read(method) : throw Refused($"Font.{method}"));

        private static Vb6Value Read(string member) => member.ToLowerInvariant() switch
        {
            "name" => new(FontFace),
            "size" => Vb6Value.NewCurrency(FontSize),
            "bold" or "italic" => new(false),
            "charset" => new(0),
            "weight" => new(400),
            _ => throw Refused($"Font.{member}"),
        };

        public bool TryGetProperty(string name, out Vb6Value value)
        {
            value = Read(name);
            return true;
        }

        public bool TrySetProperty(string name, Vb6Value value) => throw Refused($"Font.{name}");
    }
}
