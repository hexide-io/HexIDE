using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using HexIDE.Runtime.BuiltinTypes;

namespace HexIDE.Runtime.Serialization;

public class VbFrmFormatSerializer
{
    private readonly StringWriter builder = new StringWriter();
    private readonly Stack<string> elementStack = new Stack<string>();
    private readonly Stack<string> propertyStack = new();
    private readonly HashSet<int> quotedNulOffsets = [];
    private readonly int indentSize;
    private int indentLevel = 0;

    internal List<string>? UnwritableQuotedProperties { get; init; }
    internal IReadOnlySet<int> QuotedNulOffsets => quotedNulOffsets;

    /// <summary>
    /// VB6 writes the property name in a sixteen-character field, then <c>=</c>, then three spaces —
    /// measured across every designer property line in the Template tree, without exception.
    ///
    /// A name of sixteen characters or more gets no padding and the <c>=</c> follows immediately:
    /// <c>EditAtDesignTime=   -1  'True</c> is the corpus's worked example, and that is exactly what
    /// PadRight already does when the string is long enough.
    ///
    /// The field is relative to the indent, not to the margin — a control's properties three levels in
    /// are padded to sixteen from their own indent.
    /// </summary>
    private const int NameFieldWidth = 16;

    private static string NameField(string property) => property.PadRight(NameFieldWidth);

    /// <summary>
    /// A boolean's value sits in a two-character field before its comment, because the pair it belongs to
    /// is <c>0</c> and <c>-1</c> and VB6 aligns both comments: <c>0   'False</c> against <c>-1  'True</c>,
    /// each four wide. An enum has no such pair and takes its own width — <c>3  'Pixel</c> is three
    /// characters, <c>99  'Custom</c> is four.
    /// </summary>
    private const int BooleanValueWidth = 2;

    private const int EnumValueWidth = 1;

    /// <summary>
    /// The value and the <c>'Name</c> comment VB6 writes beside an enum or a boolean, two spaces after the
    /// value has been padded to its field. A null comment writes the bare value, which is what an enum
    /// HexIDE has no VB6 name for gets — no comment rather than a wrong one.
    /// </summary>
    private static string WithComment(string value, string? comment, int valueWidth) =>
        comment is null ? value : $"{value.PadRight(valueWidth)}  '{comment}";

    /// <summary>
    /// The properties of the component currently being written, held back so they can go out in VB6's
    /// order rather than in the order the writer happens to produce them.
    ///
    /// VB6 sorts a component's properties by name — ClientHeight, ClientLeft, ClientTop, ClientWidth,
    /// LinkTopic, ScaleHeight, ScaleWidth, StartUpPosition. HexIDE's order was the order of three
    /// unrelated things: the component class's own property list, then LockControls, then the form
    /// measurements. That is how every line of a file could match VB6's and the file still differ on
    /// every line, which is exactly where the corpus sat.
    ///
    /// Null when no component's property block is open, in which case writes go straight out.
    /// </summary>
    private List<(string Name, string Text, List<int>? QuotedNuls)>? pendingProperties;

    /// <summary>Where one property's text accumulates while it is being captured for the sort.</summary>
    private StringWriter? capture;
    private List<int>? capturedQuotedNuls;

    private StringWriter Sink => capture ?? builder;

    public VbFrmFormatSerializer(int indentSize = 3, bool includeVersionHeader = true)
    {
        builder.NewLine = "\r\n";
        this.indentSize = indentSize;
        if (includeVersionHeader)
        {
            builder.WriteLine("VERSION 5.00");
        }
    }

    public void WriteCode(string code)
    {
        builder.Write(code);
    }

    /// <summary>
    /// Opens a Begin block. Note the trailing space: VB6 puts one after the name on every <c>Begin</c> and
    /// <c>BeginProperty</c> line and on none of the <c>End</c>/<c>EndProperty</c> ones. It is not
    /// decoration — it is what VB6 writes, so omitting it differs from the original on the second line of
    /// every designer file and on every nested control after that.
    /// </summary>
    public void Begin(string type, string name) => Begin(type, name, null);

    internal void Begin(string type, string name, string? addressedName)
    {
        WriteIndent();
        builder.WriteLine($"Begin {type} {name} ");
        elementStack.Push(addressedName ?? name);
        indentLevel++;
    }

    public void End()
    {
        if (elementStack.Count > 0)
        {
            indentLevel--;
            WriteIndent();
            builder.WriteLine("End");
            elementStack.Pop();
        }
        else
        {
            throw new InvalidOperationException("No open elements to close.");
        }
    }

    /// <summary>
    /// Starts collecting this component's properties instead of writing them out. Everything written
    /// between here and <see cref="EndSortedProperties"/> is held with its name and emitted in name order.
    /// </summary>
    public void BeginSortedProperties()
    {
        if (pendingProperties is not null)
            throw new InvalidOperationException("A property block is already open — they do not nest.");
        pendingProperties = [];
    }

    /// <summary>
    /// Emits the collected properties in name order, ignoring case as VB6 does for MaxButton and
    /// MDIChild (#6859). Ordinal comparison keeps the order the same on every machine that saves the file.
    /// </summary>
    public void EndSortedProperties()
    {
        if (pendingProperties is null)
            throw new InvalidOperationException("No property block is open.");

        foreach (var (_, text, quotedNuls) in pendingProperties.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase))
        {
            if (quotedNuls is not null)
            {
                var start = builder.GetStringBuilder().Length;
                foreach (var offset in quotedNuls)
                    quotedNulOffsets.Add(start + offset);
            }
            builder.Write(text);
        }

        pendingProperties = null;
    }

    /// <summary>Captures whatever <paramref name="write"/> emits, filed under <paramref name="name"/>.</summary>
    private void Collect(string name, Action write)
    {
        if (pendingProperties is null)
        {
            write();
            return;
        }

        capture = new StringWriter { NewLine = "\r\n" };
        try
        {
            write();
            pendingProperties.Add((name, capture.ToString(), capturedQuotedNuls));
        }
        finally
        {
            capture = null;
            capturedQuotedNuls = null;
        }
    }

    private static string FormatSingle(float value)
    {
        if (value == 0)
            return "0";

        var culture = CultureInfo.InvariantCulture;
        // Negative and non-finite values keep their previous formatting in invariant culture. VB6's is unmeasured.
        if (value < 0 || !float.IsFinite(value))
            return value.ToString(culture);

        // The six-significant-digit rounding and the rounded exponent at the lower cutoff follow #5838.
        // VB6's choice on a carry there is unmeasured. #6570 (oracle PR #6576) measured exponent form
        // above 99999, including the upper carry. Keep every digit when shifting fixed output.
        var scientific = value.ToString("e5", culture);
        var separator = scientific.IndexOf('e');
        var exponent = int.Parse(scientific.AsSpan(separator + 1), culture);
        if (exponent is >= -3 and < 6)
        {
            var fixedText = value.ToString("G6", culture);
            if (value <= 99999)
                return fixedText;

            var point = fixedText.IndexOf('.');
            var digits = point < 0 ? fixedText : fixedText.Remove(point, 1);
            return $"{digits.Insert(1, ".")}e{exponent.ToString(culture)}";
        }

        var mantissa = scientific[..separator].TrimEnd('0').TrimEnd('.');
        return $"{mantissa}e{exponent.ToString(culture)}";
    }

    // Font Size reads fixed-point text. Expand the invariant exponent without rounding away any digits.
    private static string FormatFontSize(double size)
    {
        var culture = CultureInfo.InvariantCulture;
        var text = size == 0 ? "0" : size.ToString(culture);
        var exponentStart = text.IndexOf('E');
        if (exponentStart < 0)
            return text;

        var exponent = int.Parse(text.AsSpan(exponentStart + 1), culture);
        var negative = text[0] == '-';
        var mantissa = text[(negative ? 1 : 0)..exponentStart];
        var point = mantissa.IndexOf('.');
        var digits = point < 0 ? mantissa : mantissa.Remove(point, 1);
        var decimalPosition = (point < 0 ? mantissa.Length : point) + exponent;
        var magnitude = decimalPosition <= 0 ? "0." + new string('0', -decimalPosition) + digits
            : decimalPosition >= digits.Length ? digits.PadRight(decimalPosition, '0')
            : digits.Insert(decimalPosition, ".");
        return negative ? "-" + magnitude : magnitude;
    }

    private void WriteSimpleType(string property, Type type, object value, string? comment = null)
    {
        // A Variant-typed property (Tag) carries whatever the file had. Re-dispatch on the value's runtime
        // type before anything is written, so a string comes back quoted and a number bare. Doing this
        // first rather than inside the switch keeps the indent from being written twice.
        if (type == typeof(object))
        {
            WriteSimpleType(property, value.GetType(), value, comment);
            return;
        }

        WriteIndent();
        var field = NameField(property);
        if (type == typeof(VBColor))
        {
            Sink.WriteLine($"{field}=   {(VBColor)value}");
        }
        else
        {
            switch (Type.GetTypeCode(type))
            {
                case TypeCode.String:
                    // A quote inside the string is written doubled, as VB6 writes it. Written single, it ends the
                    // string early, and vb6.exe refuses the whole form (#218, measured).
                    var text = (string)value;
                    var line = $"{field}=   \"{text.Replace("\"", "\"\"")}\"";
                    if (UnwritableQuotedProperties is { } places && text.AsSpan().IndexOfAny('\r', '\n', '\0') >= 0)
                    {
                        var owner = elementStack.Count == 1 ? elementStack.Peek() : $"{elementStack.Last()}.{elementStack.Peek()}";
                        var member = property.TrimEnd();
                        if (propertyStack.Count > 0)
                            member = string.Join(".", propertyStack.Reverse()) + "." + member;
                        places.Add($"{owner}.{member}");
                    }

                    // Offsets in a captured property move with it when the sorted block is written.
                    for (var nul = line.IndexOf('\0', field.Length + "=   \"".Length); nul >= 0; nul = line.IndexOf('\0', nul + 1))
                    {
                        var offset = Sink.GetStringBuilder().Length + nul;
                        if (capture is null)
                            quotedNulOffsets.Add(offset);
                        else
                            (capturedQuotedNuls ??= []).Add(offset);
                    }
                    Sink.WriteLine(line);
                    break;
                case TypeCode.Int32:
                    if (type.IsEnum)
                        Sink.WriteLine($"{field}=   {WithComment(((int)value).ToString(CultureInfo.InvariantCulture), comment, EnumValueWidth)}");
                    else
                        Sink.WriteLine(FormattableString.Invariant($"{field}=   {value}"));
                    break;
                case TypeCode.Double:
                    // Never -0. A stray minus, as in `ClientHeight = 0-`, read as negative zero, and the -0 written
                    // for it read back as 0, so the next save changed the file again (#1222).
                    Sink.WriteLine(FormattableString.Invariant($"{field}=   {(Convert.ToDouble(value, CultureInfo.InvariantCulture) == 0 ? 0 : value)}"));
                    break;
                case TypeCode.Single:
                    Sink.WriteLine($"{field}=   {FormatSingle((float)value)}");
                    break;
                case TypeCode.Boolean:
                    var boolVal = (bool)value ? -1 : 0;
                    Sink.WriteLine(
                        $"{field}=   {WithComment(boolVal.ToString(CultureInfo.InvariantCulture), comment ?? ((bool)value ? "True" : "False"), BooleanValueWidth)}");
                    break;
                default:
                    if (type.IsEnum)
                    {
                        Sink.WriteLine($"{field}=   {WithComment(((int)value).ToString(CultureInfo.InvariantCulture), comment, EnumValueWidth)}");
                    }
                    else
                    {
                        throw new Exception("Property type not supported: " + type);
                    }
                    break;
            }
        }
    }

    public void WriteProperty(string property, Type type, object? value, string? comment = null)
    {
        if (value == null)
            throw new NotImplementedException("I don't know if VB has a concept of null, please confirm");

        if (type == typeof(VBFont))
        {
            WriteFontProperty(property, (VBFont)value, null);
            return;
        }

        Collect(property, () => WriteSimpleType(property, type, value, comment));
    }

    internal void WriteFontProperty(string property, VBFont font, string? guid) =>
        Collect(property, () =>
        {
            if (guid is null)
            {
                WriteIndent();
                Sink.WriteLine($"BeginProperty {property} ");
                propertyStack.Push(property);
                indentLevel++;
            }
            else
                BeginProperty(property, guid);

            // NOT alphabetical, and not an oversight: VB6 writes a Font block's members in this fixed
            // order, unchanged in every one of them across the corpus. Only the block itself takes its
            // place in the enclosing component's name order, under "Font".
            // Every value comes from the font now. Charset was a hardcoded 2, Underline and
            // Strikethrough hardcoded false, and Weight derived from a bool — so a save rewrote three
            // fields it had never read and rounded a fourth.
            WriteSimpleType("Name", typeof(string), font.FontFamilyName);
            WriteIndent();
            Sink.WriteLine($"{NameField("Size")}=   {FormatFontSize(font.Size)}");
            WriteSimpleType("Charset", typeof(int), font.Charset);
            WriteSimpleType("Weight", typeof(int), font.Weight);
            WriteSimpleType("Underline", typeof(bool), font.Underline);
            WriteSimpleType("Italic", typeof(bool), font.Italic);
            WriteSimpleType("Strikethrough", typeof(bool), font.Strikethrough);
            EndProperty();
        });

    internal void WriteEnumProperty(string property, int value, string? comment) =>
        WriteRawProperty(property, WithComment(value.ToString(CultureInfo.InvariantCulture), comment, EnumValueWidth));

    public void WriteRawProperty(string property, string rawValue) =>
        Collect(property, () =>
        {
            WriteIndent();
            Sink.WriteLine($"{NameField(property)}=   {rawValue}");
        });

    /// <summary>
    /// A property HexIDE does not model, replayed exactly as it was read but taking its place in the name
    /// order like any other. Reindent moves the block to the current depth, retaining inner indentation.
    /// </summary>
    public void WriteVerbatimProperty(string property, IReadOnlyList<string> lines, bool reindent = false) =>
        Collect(property, () =>
        {
            var originalIndent = lines.Count == 0 ? 0 : lines[0].Length - lines[0].TrimStart().Length;
            foreach (var line in lines)
            {
                if (reindent)
                {
                    WriteIndent();
                    Sink.WriteLine(line[Math.Min(originalIndent, line.Length)..]);
                }
                else
                    Sink.WriteLine(line);
            }
        });

    public void BeginProperty(string name, string guid)
    {
        WriteIndent();
        Sink.WriteLine($"BeginProperty {name} {guid} ");
        propertyStack.Push(name);
        indentLevel++;
    }

    public void EndProperty()
    {
        propertyStack.Pop();
        indentLevel--;
        WriteIndent();
        Sink.WriteLine("EndProperty");
    }

    public void WriteVerbatimLine(string line)
    {
        Sink.WriteLine(line);
    }

    public string GetOutput()
    {
        if (elementStack.Count > 0)
        {
            throw new InvalidOperationException("Not all elements have been closed.");
        }
        if (pendingProperties is not null)
        {
            throw new InvalidOperationException(
                "A component's property block was left open — its properties would be silently dropped.");
        }

        return builder.ToString();
    }

    private void WriteIndent()
    {
        Sink.Write(new string(' ', indentLevel * indentSize));
    }
}
