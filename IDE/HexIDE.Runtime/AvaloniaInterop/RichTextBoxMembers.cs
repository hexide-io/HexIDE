using System.Globalization;
using Avalonia.Controls;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.RichText;

namespace HexIDE.Runtime.AvaloniaInterop;

internal static class RichTextBoxMembers
{
    private static readonly HashSet<string> Shared = new(StringComparer.OrdinalIgnoreCase)
    {
        "Name", "Index", "Left", "Top", "Width", "Height", "Visible", "Tag", "Container", "Parent", "Object",
        "Move", "ZOrder"
    };

    internal static bool TryGet(Control control, string name, out Vb6Value value)
    {
        value = default;
        if (control is not VBRichTextBox box || Shared.Contains(name)) return false;
        value = name.ToLowerInvariant() switch
        {
            "enabled" => new(box.IsEnabled),
            "locked" => new(box.InputLocked),
            "maxlength" => new((long)box.InputMaxLength),
            "multiline" => new(box.MultiLine),
            "scrollbars" => new(box.ScrollBars),
            "selprotected" => Mixed(box, r => new Vb6Value(r.Format.Protected)),
            "appearance" => new(box.Appearance),
            "borderstyle" => new(box.BorderStyle),
            "text" => new(box.Document.Text),
            "textrtf" => new(box.WriteRtf()),
            "selstart" => new((long)box.Start),
            "sellength" => new((long)box.Length),
            "seltext" => new(box.Document.Text.Substring(box.Start, Math.Min(box.Length, box.Document.Text.Length - box.Start))),
            "selrtf" => new(box.Document.WriteSelection(box.Start, Math.Min(box.Length, box.Document.Text.Length - box.Start))),
            "selbold" => Mixed(box, r => new Vb6Value(r.Format.Bold)),
            "selitalic" => Mixed(box, r => new Vb6Value(r.Format.Italic)),
            "selunderline" => Mixed(box, r => new Vb6Value(r.Format.Underline)),
            "selstrikethru" => Mixed(box, r => new Vb6Value(r.Format.StrikeThrough)),
            "selfontname" => Mixed(box, r => new Vb6Value(r.Format.FontName)),
            "selfontsize" => Mixed(box, r => new Vb6Value(r.Format.PointSize)),
            "selcolor" => Color(box),
            "selalignment" => Mixed(box, r => new Vb6Value(r.Paragraph.Alignment switch { "qr" => 1, "qc" => 2, _ => 0 })),
            _ => throw Unsupported(name)
        };
        if (name.StartsWith("Sel", StringComparison.OrdinalIgnoreCase)
            && name.ToLowerInvariant() is not ("selstart" or "sellength" or "seltext" or "selrtf"))
            value = value.AsVariant();
        return true;
    }

    internal static bool TrySet(Control control, string name, Vb6Value value)
    {
        if (control is not VBRichTextBox box || Shared.Contains(name)) return false;
        switch (name.ToLowerInvariant())
        {
            case "enabled": box.IsEnabled = InBoxValues.Boolean(value); break;
            case "locked": box.InputLocked = InBoxValues.Boolean(value); break;
            case "maxlength":
            {
                var limit = (int)InBoxValues.Long(value);
                if (limit is not (0 or 5 or 20)) throw Unsupported("MaxLength outside the measured 0, 5 and 20 values");
                if (limit > 0 && box.Document.Text.Length > limit)
                    throw Unsupported("MaxLength reduction below existing text length");
                box.InputMaxLength = limit;
                break;
            }
            case "selprotected": box.FormatSelection(f => f with { Protected = Boolean(value) }); break;
            case "multiline":
            case "scrollbars":
            case "appearance":
            case "borderstyle":
                throw new VBRunTimeException(VBStandardError.PropertySetCantBeUsedWithAReadOnlyProperty);
            case "text": box.SetText(Text(value)); break;
            case "textrtf": box.SetDocument(RtfDocument.Read(Text(value)), false); break;
            case "selstart": box.Select((int)Math.Min(Position(value), box.Document.Text.Length), 0); break;
            case "sellength": box.Select(box.Start, (int)Math.Min(Position(value), box.Document.Text.Length + 2L - box.Start)); break;
            case "seltext": box.ReplaceSelection(RtfDocument.FromText(Text(value)), true); break;
            case "selrtf":
            {
                var replacement = RtfDocument.Read(Text(value));
                if (replacement.Text.Contains('\r') || replacement.Text.Contains('\n')
                    || replacement.Runs.Any(r => r.Paragraph.Controls.Length != 0))
                    throw Unsupported("paragraph SelRTF insertion and bullet font remapping");
                box.ReplaceSelection(replacement, false);
                break;
            }
            case "selbold": box.FormatSelection(f => f with { Bold = Boolean(value, measuredBold: true) }); break;
            case "selitalic": box.FormatSelection(f => f with { Italic = Boolean(value) }); break;
            case "selunderline": box.FormatSelection(f => f with { Underline = Boolean(value) }); break;
            case "selstrikethru": box.FormatSelection(f => f with { StrikeThrough = Boolean(value) }); break;
            case "selfontname":
            {
                // True is -1 here, as in an argument, and what's no text is 380 (measured, #8913).
                var face = value.Value is bool yes ? yes ? "-1" : "0" : InBoxValues.Shown(Taken(() => Text(value)));
                if (face.Length == 0) throw Unsupported("SelFontName empty-string restoration");
                box.FormatSelection(f => f with { FontName = face });
                break;
            }
            case "selfontsize":
            {
                var size = Taken(() => InBoxValues.Double(value));
                if (size <= 0) break;
                // Fractional point conversion beyond the recorded half-point sizes is not measured.
                if (size * 2 != Math.Truncate(size * 2)) throw Unsupported("SelFontSize fractional conversion");
                if (size == 2000)
                {
                    box.FormatSelection(f => f with { PointSize = 1638.35f });
                    break;
                }
                if (size > 1638) throw Unsupported("SelFontSize maximum conversion to RTF");
                box.FormatSelection(f => f with { HalfPoints = (int)(size * 2), PointSize = (float)size });
                break;
            }
            case "selcolor":
            {
                var color = (int)Taken(() => InBoxValues.Long(value));
                if (color < 0) color = 0;
                box.FormatSelection(f => f with { Color = color });
                break;
            }
            case "selalignment":
            {
                var alignment = Taken(() => InBoxValues.Long(value));
                if (alignment is < 0 or > 2) throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);
                box.Align(alignment switch { 1 => "qr", 2 => "qc", _ => "ql" });
                break;
            }
            default: throw Unsupported(name);
        }
        return true;
    }

    internal static void RefuseMethod(Control control, string name)
    {
        if (control is VBRichTextBox && !Shared.Contains(name)) throw Unsupported(name);
    }

    private static Vb6Value Color(VBRichTextBox box)
    {
        if (box.SelectedRuns.Select(r => r.Format.Color).Distinct().Take(2).Count() == 2)
            return Vb6Value.Null;
        throw Unsupported("SelColor scalar reads (Variant subtype 19)");
    }

    private static Vb6Value Mixed(VBRichTextBox box, Func<RtfRun, Vb6Value> read)
    {
        var values = box.SelectedRuns.Select(read).Distinct().ToArray();
        return values.Length == 1 ? values[0] : Vb6Value.Null;
    }

    // What the selection looks like is a Variant to VB6, and the control says 380 to whatever it can't turn (#8913). Null makes it bold: through
    // Object it does in VB6 too, while an early-bound assignment raises 380.
    private static bool Boolean(Vb6Value value, bool measuredBold = false) =>
        measuredBold && value.IsNull || Taken(() => InBoxValues.Boolean(value));

    private static T Taken<T>(Func<T> convert)
    {
        try
        {
            return convert();
        }
        catch (VBRunTimeException)
        {
            throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);
        }
    }

    private static long Position(Vb6Value value) =>
        InBoxValues.Long(value) is >= 0 and var position ? position : throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);

    private static string Text(Vb6Value value) => InBoxValues.Text(value);
    private static NotImplementedException Unsupported(string name) => new($"RichTextBox {name} is not implemented (#1100)");
}
