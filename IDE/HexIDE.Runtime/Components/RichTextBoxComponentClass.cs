using System.Globalization;
using Avalonia.Controls;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Components.InBox;
using HexIDE.Runtime.RichText;
using HexIDE.Runtime.Serialization;
using static HexIDE.Runtime.Components.VBProperties;

namespace HexIDE.Runtime.Components;

public sealed class RichTextBoxComponentClass : InBoxComponentClass, IDesignerDrawnDefaults
{
    /// <summary>
    /// A drawn RichTextBox starts with its name as its text, held as the RTF its TextRTF saves (#5633), as
    /// VB6's designer starts it.
    /// </summary>
    public void Drawn(ComponentInstance instance, string name) => RichTextBoxPersistence.Seed(instance, name);

    private RichTextBoxComponentClass() : base([TabIndexProperty, TabStopProperty, ToolTipTextProperty], [],
        [TextBoxComponentClass.ChangeEvent, SelChangeEvent, KeyDownEvent, KeyPressEvent, KeyUpEvent,
            ClickEvent, DblClickEvent, MouseDownEvent, MouseMoveEvent, MouseUpEvent]) { }

    public override string Name => "RichTextBox";
    public override (int Width, int Height) AddedSize => (1500, 750);
    public override string ControlClassName => "RichTextBox";
    public override RuntimeLibrary Library => ControlLibraries.RichTextLib;
    public override IReadOnlyList<InBoxMember> Members => [];
    public override (int X, int Y) DefaultExtent =>
        throw new NotImplementedException("RichTextBox unsized default extents are not measured (#1100)");

    protected override Control InstantiateInternal(ComponentInstance instance)
    {
        var box = new VBRichTextBox
        {
            MultiLine = VBLoader.RawDouble(instance, "MultiLine") is not 0,
            InputLocked = VBLoader.RawDouble(instance, "ReadOnly") is { } readOnly && readOnly != 0,
            ScrollBars = VBLoader.RawNumber(instance, "ScrollBars") ?? 0,
            IsEnabled = VBLoader.RawDouble(instance, "Enabled") is not 0,
            Appearance = VBLoader.RawNumber(instance, "Appearance") ?? 1,
            BorderStyle = VBLoader.RawNumber(instance, "BorderStyle") ?? 1,
            SavedBackColor = ReadBackColor(instance),
            OwnFormat = ReadFont(instance)
        };
        if (RichTextBoxPersistence.HasText(instance)) box.SetRtf(RichTextBoxPersistence.ReadDocument(instance));
        box.InputMaxLength = (int)(VBLoader.RawDouble(instance, "MaxLength") ?? 0);
        return box;
    }

    // Its Font block, where the font isn't the usual one (#9004).
    internal static RtfCharacterFormat ReadFont(ComponentInstance instance)
    {
        var font = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var property in instance.UnknownRawProperties.Where(p => p.Name.Equals("Font", StringComparison.OrdinalIgnoreCase)))
            foreach (var line in property.Lines)
                if (line.IndexOf('=') is > 0 and var at)
                    font[line[..at].Trim()] = line[(at + 1)..].Trim() is ['"', ..] name ? name.Trim('"') : line[(at + 1)..].Split('\'')[0].Trim();
        double Number(string name, double usual) =>
            double.TryParse(font.GetValueOrDefault(name), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : usual;
        var usual = new RtfCharacterFormat();
        // Windows rounds it to whole pixels, so 10 is 9.75 (measured, #9004).
        var size = Math.Round(Number("Size", usual.PointSize) * 96 / 72, MidpointRounding.AwayFromZero) * 72 / 96;
        return usual with
        {
            FontName = font.GetValueOrDefault("Name", usual.FontName),
            PointSize = (float)size,
            HalfPoints = (int)Math.Round(size * 2, MidpointRounding.AwayFromZero),
            Bold = Number("Weight", 400) >= 700,
            Italic = Number("Italic", 0) != 0,
            Underline = Number("Underline", 0) != 0,
            StrikeThrough = Number("Strikethrough", 0) != 0,
            Charset = (int)Number("Charset", 0),
        };
    }

    private static VBColor ReadBackColor(ComponentInstance instance)
    {
        foreach (var property in instance.UnknownRawProperties)
        {
            if (!property.Name.Equals("BackColor", StringComparison.OrdinalIgnoreCase)) continue;
            if (property.Lines.Count > 0)
            {
                var line = property.Lines[0];
                var value = line[(line.IndexOf('=') + 1)..].Split('\'')[0].Trim();
                if (VBColor.TryParse(value, out var color)) return color;
                if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var ole)
                    && VBColor.TryParse($"&H{ole:X8}&", out color)) return color;
            }
            throw new NotImplementedException("RichTextBox saved BackColor conversion is not implemented (#1100)");
        }
        return VBColor.FromSystemColor(VbSystemColor.Window);
    }

    // The designer must still open a carried, unsupported RTF document.
    public override Control InstantiateForDesigner(ComponentInstance instance) =>
        PlaceholderComponentClass.ForType(VBTypeName).Instantiate(instance);

    public static readonly EventClass SelChangeEvent = new("SelChange");
    public static RichTextBoxComponentClass Instance { get; } = new();
}
