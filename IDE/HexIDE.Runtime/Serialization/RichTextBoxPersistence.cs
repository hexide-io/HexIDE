using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Components.InBox;
using HexIDE.Runtime.RichText;

namespace HexIDE.Runtime.Serialization;

public static class RichTextBoxPersistence
{
    private static readonly Encoding Ansi = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;
    private static readonly PropertyClass<string?> SeedRtf = new("(RichTextRTF)", "", PropertyCategory.Internal);
    // Rebuilding a loaded box as a new instance, as paste does, drops this entry. The new box then saves
    // VB6 SP6's default Enabled = -1 'True' when the source had no line, which agrees with the value an omitted
    // line loads as (#6384). If the source carried True, the new box omits the line (#6582).
    private static readonly ConditionalWeakTable<ComponentInstance, LoadedState> LoadedBoxes = new();
    private static readonly HashSet<string> BooleanProperties = new(StringComparer.OrdinalIgnoreCase)
    {
        "Enabled", "HideSelection", "MultiLine", "ReadOnly", "DisableNoScroll", "AutoVerbMenu"
    };
    private static readonly string[] OwnOrder =
    [
        "BackColor", "BorderStyle", "Enabled", "HideSelection", "MultiLine", "ReadOnly", "ScrollBars", "MousePointer",
        "DisableNoScroll", "MaxLength", "BulletIndent", "Appearance", "RightMargin", "AutoVerbMenu", "OLEDragMode",
        "OLEDropMode", "FileName", "TextRTF", "MouseIcon", "Font"
    ];

    // Saved own properties are carried, not offered as editable designer properties until modelled faithfully.
    internal static bool IsOwnProperty(string name) => OwnOrder.Contains(name, StringComparer.OrdinalIgnoreCase)
        || name.Equals("Locked", StringComparison.OrdinalIgnoreCase);

    public static void Seed(ComponentInstance instance, string text) => instance.SetProperty(SeedRtf, RtfDocument.FromText(text).Write());

    internal static void MarkLoaded(ComponentInstance instance, bool hasEnabledLine) =>
        LoadedBoxes.Add(instance, new LoadedState(hasEnabledLine));

    private static ComponentInstance.UnknownRawProperty? Raw(ComponentInstance instance, string name) =>
        instance.UnknownRawProperties.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is
            { Name: not null } raw ? raw : null;

    internal static bool HasText(ComponentInstance instance) => instance.GetPropertyOrDefault(SeedRtf) is not null || Raw(instance, "TextRTF") is not null;

    private static string Source(ComponentInstance instance)
    {
        if (instance.GetPropertyOrDefault(SeedRtf) is { } seed) return seed;
        if (Raw(instance, "TextRTF") is not { } raw)
        {
            // A font whose name RTF can't spell is no reason to refuse a box without a text.
            var font = RichTextBoxComponentClass.ReadFont(instance);
            return (RtfDocument.CanName(font.Font) ? RtfDocument.EmptyIn(font) : RtfDocument.Empty).Write();
        }
        var line = raw.Lines.Single();
        if (FrxDeserializer.CitationInDesignerLine(line) is { } citation)
        {
            if (raw.Records is null || !raw.Records.TryGetValue(citation.Offset, out var bytes)
                || bytes.Length < 4 || BinaryPrimitives.ReadInt32LittleEndian(bytes) != bytes.Length - 4)
                throw new NotImplementedException("RichTextBox TextRTF record framing is not implemented (#1100)");
            return Ansi.GetString(bytes, 4, bytes.Length - 4);
        }
        var value = line[(line.IndexOf('=') + 1)..].Trim();
        if (value.Length < 2 || value[0] != '"' || value[^1] != '"')
            throw new NotImplementedException("RichTextBox TextRTF saved value is not implemented (#1100)");
        return value[1..^1].Replace("\"\"", "\"");
    }

    internal static RtfDocument ReadDocument(ComponentInstance instance)
    {
        var document = Read(instance, Source(instance));
        return VBLoader.RawDouble(instance, "MultiLine") is 0 ? FirstParagraph(document) : document;
    }

    // A text that names no fonts is in the box's own (measured, #9004).
    private static RtfDocument Read(ComponentInstance instance, string source) =>
        RtfDocument.Read(source, RichTextBoxComponentClass.ReadFont(instance), saved: true);

    internal static RtfDocument FirstParagraph(RtfDocument document)
    {
        var end = document.Text.IndexOfAny(['\r', '\n']);
        if (end < 0) return document;
        var first = document.WithRuns(document.Slice(0, end));
        // An empty first line has the look of its own end.
        return first.EndingIn((end == 0 ? document : first).Slice(Math.Max(end - 1, 0), 1).First().Format);
    }

    /// <summary>
    /// The text as it was read, whatever is in it and whatever the box shows of it. VB6 writes the text anew at every save and drops what the box doesn't hold, which nobody has
    /// asked for (#9089). The designer has no way to change the text yet.
    /// </summary>
    internal static string RtfToWrite(ComponentInstance instance)
    {
        var source = Source(instance);
        // One that stands in the form itself, which VB6 never writes, can have letters that a record can't hold.
        return Ansi.GetString(Ansi.GetBytes(source)) == source ? source : throw new NotImplementedException("RichTextBox TextRTF letters of another code page is not implemented (#9072)");
    }

    private static bool IsDefault(ComponentInstance.UnknownRawProperty raw)
    {
        if (raw.Name.Equals("Font", StringComparison.OrdinalIgnoreCase))
        {
            var fontDefaults = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["Name"] = "\"MS Sans Serif\"", ["Size"] = "8.25", ["Charset"] = "0", ["Weight"] = "400",
                ["Underline"] = "0", ["Italic"] = "0", ["Strikethrough"] = "0"
            };
            foreach (var line in raw.Lines.Skip(1).SkipLast(1))
            {
                var equals = line.IndexOf('=');
                if (equals < 0 || !fontDefaults.TryGetValue(line[..equals].Trim(), out var expectedFontValue)
                    || line[(equals + 1)..].Split('\'')[0].Trim() != expectedFontValue) return false;
            }
            return true;
        }
        if (raw.Lines.Count != 1) return false;
        var value = raw.Lines[0][(raw.Lines[0].IndexOf('=') + 1)..].Split('\'')[0].Trim();
        if (raw.Name.Equals("BackColor", StringComparison.OrdinalIgnoreCase))
            return VBColor.TryParse(value, out var color) && color == VBColor.FromSystemColor(VbSystemColor.Window);
        var defaults = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
        {
            ["BorderStyle"] = 1, ["HideSelection"] = -1, ["MultiLine"] = -1, ["ReadOnly"] = 0,
            ["ScrollBars"] = 0, ["MousePointer"] = 0, ["DisableNoScroll"] = 0, ["MaxLength"] = 0,
            ["BulletIndent"] = 0, ["Appearance"] = 1, ["RightMargin"] = 0, ["AutoVerbMenu"] = 0,
            ["OLEDragMode"] = 1, ["OLEDropMode"] = 2
        };
        return defaults.TryGetValue(raw.Name, out var expected)
            && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && number == expected;
    }

    // A one-line property's value, before any comment, when the whole of it is a number: as IsDefault reads it.
    private static double? WholeNumber(ComponentInstance.UnknownRawProperty raw) =>
        raw.Lines.Count == 1 && double.TryParse(raw.Lines[0][(raw.Lines[0].IndexOf('=') + 1)..].Split('\'')[0].Trim(),
            NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            ? number
            : null;

    internal static void Write(VbFrmFormatSerializer vb, ComponentInstance instance, CompanionCitations citations)
    {
        LoadedBoxes.TryGetValue(instance, out var loaded);
        vb.WriteProperty("_ExtentX", typeof(int), InBoxComponentClass.Extent((int)Math.Round(instance.GetPropertyOrDefault(VBProperties.WidthProperty))));
        vb.WriteProperty("_ExtentY", typeof(int), InBoxComponentClass.Extent((int)Math.Round(instance.GetPropertyOrDefault(VBProperties.HeightProperty))));
        vb.WriteProperty("_Version", typeof(int), 393217);
        foreach (var name in OwnOrder)
        {
            if (name == "TextRTF")
            {
                var source = RtfToWrite(instance);
                if (Raw(instance, name) is { } saved && FrxDeserializer.CitationInDesignerLine(saved.Lines[0]) is { } citation
                    && saved.Records is not null && saved.Records.TryGetValue(citation.Offset, out var original)
                    && source == Source(instance))
                {
                    vb.WriteRawProperty(name, "$" + citations.Cite(original));
                    continue;
                }
                var payload = Ansi.GetBytes(source);
                var record = new byte[payload.Length + 4];
                BinaryPrimitives.WriteInt32LittleEndian(record, payload.Length);
                payload.CopyTo(record, 4);
                vb.WriteRawProperty(name, "$" + citations.Cite(record));
            }
            else if (Raw(instance, name) is { } raw && !IsDefault(raw))
            {
                // Rendered from the value IsDefault read, the whole of it, or else carried as it was read. Rendering the
                // number that starts a damaged value wrote `HideSelection = -1   529992` as the default it then dropped,
                // and a Font block whose first line held an `=` as `Font = 3` (#4096).
                if (WholeNumber(raw) is { } number && double.IsFinite(number)
                    && (!BooleanProperties.Contains(name) || number is 0 or -1))
                {
                    if (name == "Enabled" && loaded is null && number == -1)
                        continue;
                    if (BooleanProperties.Contains(name))
                        vb.WriteProperty(name, typeof(bool), number != 0, VbFrmFormatDeserializer.ReadPropertyComment(raw.Lines[0]));
                    else
                    {
                        var margin = (float)number;
                        // RightMargin saves as a Single (#6570, oracle PR #6576). Preserve the old write
                        // if narrowing a finite, nonzero value would turn it into infinity or zero.
                        if (name == "RightMargin" && float.IsFinite(margin) && margin != 0)
                            vb.WriteProperty(name, typeof(float), margin);
                        else vb.WriteProperty(name, typeof(double), number);
                    }
                }
                else vb.WriteVerbatimProperty(name, raw.Lines.Select(line => citations.Cite(line, raw.Records)).ToList());
            }
            else if (name == "Enabled" && loaded?.HasEnabledLine != false)
                vb.WriteProperty(name, typeof(bool), true);
        }
    }

    private sealed record LoadedState(bool HasEnabledLine);
}
