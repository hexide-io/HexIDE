using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using HexIDE.Language;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components.InBox;

namespace HexIDE.Runtime.Serialization;

public class VbFrmFormatDeserializer
{
    private readonly Stack<VBSerializedComponent> componentStack = new Stack<VBSerializedComponent>();

    /// <summary>Where the code body begins in the input, or -1 if the root <c>End</c> was never reached.</summary>
    private int _codeStart = -1;

    /// <summary>
    /// The open <c>BeginProperty</c> blocks, innermost last. A stack rather than three scalar fields
    /// because these nest: an ImageList persists <c>BeginProperty Images</c> containing a
    /// <c>BeginProperty ListImage1</c> per image. With scalars, the inner <c>EndProperty</c> cleared the
    /// shared state and the outer one dereferenced null, so every form hosting a control that uses a
    /// property bag failed to load.
    /// </summary>
    /// <param name="Lines">
    /// The verbatim lines of the outermost open block, which every block inside it adds to. Only the outermost's are kept, and
    /// copying each block's into the one around it made a deeply nested form slow to open (#7933).
    /// </param>
    private sealed record OpenBlock(string PropertyName, List<string> Lines, Dictionary<string, object> Fields, string? ParentName);

    private readonly Stack<OpenBlock> _openBlocks = new();

    // Marks a Font block that keeps its metrics while its open Name falls back to the default face (#7916).
    internal static readonly object UnreadableFontName = new();

    internal List<(string Property, string Block)> RecoveredBagTexts { get; } = [];
    internal List<(string Type, string Property, string Control, int Line, string? AfterText)> ProjectControlTexts { get; } = [];
    internal IReadOnlyDictionary<string, ComponentBaseClass>? ProjectControls { private get; init; }

    /// <summary>
    /// The code body: everything after the root <c>End</c>, <b>sliced from the input</b> rather than
    /// rebuilt.
    /// </summary>
    /// <remarks>
    /// <b>This used to be accumulated with <c>StringBuilder.AppendLine</c>, which re-terminated every line
    /// with <c>Environment.NewLine</c>.</b> On Windows that is indistinguishable from the CRLF the file
    /// already had; on Linux it silently rewrote a whole VB6-authored code body to LF, and the save path
    /// writes <c>Code</c> back byte-verbatim while the designer half is pinned to CRLF — so a form merely
    /// opened and saved on a Linux host came back with mixed terminators. `build-ide` runs on
    /// `ubuntu-latest`, and the round-trip corpus gate passes vacuously without
    /// <c>HEXIDE_ROUNDTRIP_CORPUS</c>, which is why it was never caught.
    ///
    /// <para>
    /// It also always ended in a newline, whether or not the file did, because every line was appended
    /// with one. Slicing preserves the file's own terminators and its own ending, which is what phase 3
    /// needs: the editor's buffer is about to become <see cref="DesignerText"/> + this, and that
    /// composition has to equal the file byte for byte or the invariant the whole phase rests on is false.
    /// </para>
    /// </remarks>
    public string Code { get; private set; } = "";

    /// <summary>
    /// The designer half, verbatim: the first line through the root <c>End</c> inclusive.
    /// </summary>
    /// <remarks>
    /// Kept as text as well as parsed into components, because the two answer different questions. The
    /// components are what the designer edits and what a save re-renders; this is what the file actually
    /// said, and it is what the code window puts in front of the developer until something changes it
    /// (hexide-io/HexIDE#273 task 3.1). The <c>VERSION</c> line and the block's own <c>Begin</c>/<c>End</c>
    /// are otherwise unrecoverable — the first is dropped at parse and regenerated from a literal, the
    /// second is rebuilt at a computed indent.
    /// </remarks>
    public string DesignerText { get; private set; } = "";

    /// <summary>
    /// Lines between the VERSION line and the root <c>Begin</c>, kept verbatim. Almost always OCX
    /// <c>Object =</c> declarations.
    /// </summary>
    public List<string> HeaderLines { get; } = new();

    public (VBSerializedComponent, string) Deserialize(string input)
    {
        {
            VBSerializedComponent? rootComponent = null;

            // Walked with offsets rather than a StringReader, so the boundary between the two halves is a
            // character position in the ORIGINAL text. Both halves are then slices of the input and every
            // terminator is the file's own. See the remarks on Code.
            var lineNumber = 0;
            foreach (var (rawLine, lineEnd) in LinesWithEnds(input))
            {
                lineNumber++;
                var line = rawLine.Trim();
                var begin = HasKeyword(line, "Begin");

                if (componentStack.Count == 0 && line.StartsWith("VERSION"))
                {
                    continue;
                }
                // Anything before the root Begin is a file header — in practice the OCX declarations a
                // form needs: Object = "{831FDD16-...}#2.0#0"; "mscomctl.ocx". These contain '=', so
                // without this they fell through to the scalar-property branch and Peek()'d an empty
                // stack, throwing "Stack empty" and taking out every form hosting an ActiveX control.
                // Captured verbatim and re-emitted on save: HexIDE cannot host the control, but it must
                // not corrupt the declaration of one. The .vbp side already works this way.
                else if (componentStack.Count == 0 && rootComponent == null && !begin)
                {
                    HeaderLines.Add(rawLine);
                    continue;
                }
                else if (HasKeyword(line, "BeginProperty"))
                {
                    var property = BeforeComment(line["BeginProperty".Length..]).Trim();
                    // Strip version GUID suffix if present (e.g. "Font {0BE35203-8F91-11CE-9DE3-00AA004BB851}")
                    var braceIdx = property.IndexOf('{');
                    if (braceIdx > 0)
                        property = property[..braceIdx].TrimEnd();

                    // Its fields in any case, as VB6 reads them: a Font block written `name = "Arial"` and
                    // `size = 12` loads as Arial 12 (measured, #819).
                    _openBlocks.TryPeek(out var outer);
                    var block = new OpenBlock(property, outer?.Lines ?? [],
                        new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase), outer?.PropertyName);
                    block.Lines.Add(rawLine);

                    // Nest into the enclosing bag when there is one, so an inner block does not overwrite
                    // its parent's entry on the component.
                    if (_openBlocks.Count > 0)
                        _openBlocks.Peek().Fields[property] = block.Fields;
                    else
                    {
                        componentStack.Peek().Properties[property] = block.Fields;
                        componentStack.Peek().PropertyAssignments.Add(new(property, block.Fields));
                        componentStack.Peek().PropertyValueTexts.Add(default);
                    }

                    _openBlocks.Push(block);
                }
                else if (HasKeyword(line, "EndProperty"))
                {
                    if (_openBlocks.Count == 0 || BeforeComment(line) != "EndProperty")
                        throw MissingEquals(line, _openBlocks.TryPeek(out var owner) ? owner.PropertyName : componentStack.Peek().Name, lineNumber);

                    var block = _openBlocks.Pop();
                    block.Lines.Add(rawLine);

                    // Verbatim text belongs to the enclosing block if there is one, so the parent's
                    // round-trip capture includes its children.
                    if (_openBlocks.Count == 0)
                        componentStack.Peek().OrderedRawProperties.Add((block.PropertyName, block.Lines));
                }
                else if (_openBlocks.Count > 0)
                {
                    // Inside a BeginProperty block — accumulate raw line and parse into the innermost bag
                    var current = _openBlocks.Peek();
                    current.Lines.Add(rawLine);
                    var component = componentStack.Peek();
                    var owner = IsTabBag(component.Type, current) ? current.PropertyName : component.Name;
                    if (ReadProperty(line, owner, lineNumber) is { } property && property.Text.Length > 0)
                    {
                        var value = ParseValue(property.Text, component, property.Name, lineNumber, current);
                        if (value is null)
                            current.Fields.Remove(property.Name);
                        else
                            current.Fields[property.Name] = value;
                    }
                }
                else if (begin)
                {
                    var component = ParseBegin(line);
                    component.BeginLine = lineNumber;
                    if (componentStack.Count == 0)
                        rootComponent = component;
                    else
                    {
                        var parent = componentStack.Peek();
                        if (parent.PropertiesEndLine == 0)
                            parent.PropertiesEndLine = lineNumber;
                        parent.SubComponents.Add(component);
                    }
                    componentStack.Push(component);
                }
                else if (HasKeyword(line, "End"))
                {
                    if (BeforeComment(line) != "End")
                        throw MissingEquals(line, componentStack.Peek().Name, lineNumber);
                    var component = componentStack.Pop();
                    if (component.PropertiesEndLine == 0)
                        component.PropertiesEndLine = lineNumber;
                    component.EndLine = lineNumber;
                    if (componentStack.Count == 0)
                    {
                        // The root End closes the designer half. Everything from here is the code body, so
                        // there is nothing left to scan — the two slices are taken below.
                        _codeStart = lineEnd;
                        break;
                    }
                }
                else
                {
                    ParseProperty(line, rawLine, componentStack.Peek(), lineNumber);
                }
            }

            // A file whose root End is never reached is all designer and no code, which is what the
            // old accumulator produced too (it never flipped, so nothing was appended).
            DesignerText = _codeStart >= 0 ? input[.._codeStart] : input;
            Code = _codeStart >= 0 ? input[_codeStart..] : "";

            return (rootComponent ?? throw new InvalidOperationException("No root component found in input."), Code);
        }
    }

    /// <summary>
    /// Each line of <paramref name="input"/> with the offset just past its terminator.
    /// </summary>
    /// <remarks>
    /// Follows <see cref="System.IO.TextReader.ReadLine"/>'s rules exactly, because it replaces a
    /// <c>StringReader</c> and any divergence would change which text is parsed: <c>\r\n</c> is one
    /// terminator, and a lone <c>\r</c> or a lone <c>\n</c> is one. A final line with no terminator is
    /// yielded, and its end is the end of the input. That is <see cref="SourceLines"/>' rule, which every other
    /// reader of a module's or a form's lines follows too.
    /// </remarks>
    private static IEnumerable<(string Line, int End)> LinesWithEnds(string input)
    {
        for (var start = 0; start < input.Length;)
        {
            var (textEnd, next) = SourceLines.LineAt(input, start);
            yield return (input[start..textEnd], next);
            start = next;
        }
    }

    private VBSerializedComponent ParseBegin(string line)
    {
        var tokens = BeforeComment(line).Split((char[]?)null, 3, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (tokens.Length < 3)
            throw new FormatException("Invalid Begin line format.");

        return new VBSerializedComponent
        {
            Type = tokens[1],
            Name = tokens[2]
        };
    }

    private static bool HasKeyword(string line, string word) => line.StartsWith(word, StringComparison.Ordinal)
        && (line.Length == word.Length || char.IsWhiteSpace(line[word.Length]) || line[word.Length] == '\'');

    private static string BeforeComment(string line)
    {
        var apostrophe = line.IndexOf('\'');
        return apostrophe >= 0 ? line[..apostrophe].TrimEnd() : line;
    }

    private static (string Name, string Text)? ReadProperty(string line, string owner, int lineNumber)
    {
        if (line.Length == 0 || line[0] == '\'')
            return null;
        var equals = line.IndexOf('=');
        if (equals < 0 || HasKeyword(line, "End"))
            throw MissingEquals(line, owner, lineNumber);

        var name = line[..equals].TrimEnd();
        var text = line[(equals + 1)..].TrimStart();
        if (name.Length == 0)
            throw CouldNotLoad(FirstWord(text.AsSpan()), owner, lineNumber);
        return (name, text);
    }

    private static FormatException MissingEquals(ReadOnlySpan<char> text, string owner, int lineNumber) =>
        new($"Line {lineNumber}: Syntax error: property {FirstWord(text)} in {owner} was missing an '='.");

    private static FormatException CouldNotLoad(string property, string owner, int lineNumber) =>
        new($"Line {lineNumber}: Property {property} in {owner} could not be loaded.");

    private static string FirstWord(ReadOnlySpan<char> text)
    {
        var length = 0;
        while (length < text.Length && !char.IsWhiteSpace(text[length]))
            length++;
        return text[..length].ToString();
    }

    private void ParseProperty(string line, string rawLine, VBSerializedComponent serializedComponent, int lineNumber)
    {
        if (ReadProperty(line, serializedComponent.Name, lineNumber) is not { } property)
            return;

        var (propertyName, valueText) = property;
        // Scalar property — record raw line before parsing
        serializedComponent.OrderedRawProperties.Add((propertyName, new List<string> { rawLine }));
        if (valueText.Length == 0)
            return;

        var value = ParseValue(valueText, serializedComponent, propertyName, lineNumber)!;
        serializedComponent.Properties[propertyName] = value;
        serializedComponent.PropertyAssignments.Add(new(propertyName, value));
        serializedComponent.PropertyValueTexts.Add((valueText, rawLine));
    }

    internal static string? ReadPropertyComment(string? sourceLine)
    {
        var equals = sourceLine?.IndexOf('=') ?? -1;
        if (equals < 0)
            return null;

        var value = sourceLine.AsSpan(equals + 1).TrimStart();
        if (value.IsEmpty || value[0] == '"')
            return null;
        var apostrophe = value.IndexOf('\'');
        return apostrophe >= 0 ? value[(apostrophe + 1)..].ToString() : null;
    }

    internal static string WithoutPropertyComment(string line)
    {
        if (!line.Contains('\''))
            return line;
        if (line.AsSpan().TrimStart().StartsWith("'"))
            return "";
        var start = line.IndexOf('=') + 1;
        if (start == 0)
            return line;
        while (start < line.Length && char.IsWhiteSpace(line[start]))
            start++;
        var value = StripValueComment(line[start..], out _, out _);
        return line[..(start + value.Length)];
    }

    internal static string StripValueComment(string valueText, out int textEnd, out bool citation)
    {
        textEnd = -1;
        citation = false;
        var openingQuote = valueText.StartsWith('"') ? 0 : valueText.StartsWith("$\"", StringComparison.Ordinal) ? 1 : -1;
        if (openingQuote < 0)
            return BeforeComment(valueText);
        for (var i = openingQuote + 1; i < valueText.Length; i++)
        {
            if (valueText[i] != '"')
                continue;
            if (i + 1 < valueText.Length && valueText[i + 1] == '"')
            {
                i++;
                continue;
            }
            var end = i + 1;
            if (textEnd < 0)
            {
                var citationEnd = FrxDeserializer.CitationEnd(valueText, i);
                if (citationEnd >= 0)
                {
                    citation = true;
                    end = citationEnd;
                }
                textEnd = end;
            }
            if (valueText.AsSpan(end).TrimStart().StartsWith("'"))
                return valueText[..end];
        }
        return valueText;
    }

    private static PropertyClass? SavedProperty(string type, string name) =>
        FormDeserializer.TryGetComponentClass(type, out var component)
            ? component.PropertiesByName.GetValueOrDefault(name)
                ?? (component is MDIFormRootClass ? MDIFormRootClass.RuntimeProperties.GetValueOrDefault(name) : null)
            : null;

    private static bool IsNumberedName(ReadOnlySpan<char> name, string prefix) =>
        name.Length > prefix.Length && name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
        && name[prefix.Length..].IndexOfAnyExceptInRange('0', '9') < 0;

    private static bool IsItemBag(OpenBlock block, string parent, string prefix) =>
        block.ParentName?.Equals(parent, StringComparison.OrdinalIgnoreCase) == true
        && IsNumberedName(block.PropertyName, prefix);

    private static bool IsTabBag(string type, OpenBlock block) => IsItemBag(block, "Tabs", "Tab")
        && IsControl(type, TabStripComponentClass.Instance);

    private static bool IsControl(string type, InBoxComponentClass control) => control.Libraries.Any(library =>
        library.TypeName(control.ControlClassName).Equals(type, StringComparison.OrdinalIgnoreCase));

    // Apply the tab recovery to the other fields with text readers, as requested in #7916.
    private static bool IsBagText(string type, OpenBlock block, string property)
    {
        var name = property.ToUpperInvariant();
        if (IsTabBag(type, block))
            return name is "CAPTION" or "KEY" or "OBJECT.TAG" or "OBJECT.TOOLTIPTEXT" or "IMAGEKEY";
        if (IsItemBag(block, "Images", "ListImage") && IsControl(type, ImageListComponentClass.Instance))
            return name is "KEY" or "OBJECT.TAG";
        if (IsItemBag(block, "Panels", "Panel") && IsControl(type, StatusBarComponentClass.Instance))
            return name is "TEXT" or "OBJECT.TEXT" or "KEY" or "OBJECT.KEY" or "TAG" or "OBJECT.TAG" or "TOOLTIPTEXT" or "OBJECT.TOOLTIPTEXT";
        if (block.ParentName is null && block.PropertyName.EndsWith(')')
            && IsNumberedName(block.PropertyName.AsSpan(0, block.PropertyName.Length - 1), "ColumnHeader(")
            && IsControl(type, ListViewComponentClass.Instance))
            return name is "KEY" or "TEXT" or "TAG" or "OBJECT.TAG";
        var button = IsItemBag(block, "Buttons", "Button");
        if ((button || IsItemBag(block, "ButtonMenus", "ButtonMenu")) && IsControl(type, ToolbarComponentClass.Instance))
            return (button ? name == "CAPTION" : name == "TEXT")
                || name is "KEY" or "DESCRIPTION" or "OBJECT.DESCRIPTION" or "TOOLTIPTEXT" or "OBJECT.TOOLTIPTEXT" or "TAG" or "OBJECT.TAG";
        return false;
    }

    internal static FormatException? ProjectControlTextError(IReadOnlyDictionary<string, ComponentBaseClass>? controls,
        (string Type, string Property, string Control, int Line, string? AfterText) text)
    {
        if (controls?.GetValueOrDefault(text.Type) is not UserControlComponentClass control)
            return null;
        if (text.AfterText is null)
            return CouldNotLoad(text.Property, text.Control, text.Line);
        return IsTextProperty(control.PropertiesByName.GetValueOrDefault(text.Property))
            || text.Property.Equals("ToolTipText", StringComparison.OrdinalIgnoreCase)
            ? MissingEquals(text.AfterText.AsSpan(), text.Control, text.Line) : null;
    }

    private static bool IsTextProperty(PropertyClass? property) => property?.PropertyType == typeof(string) || property == VBProperties.TagProperty;

    private object? ParseValue(string valueText, VBSerializedComponent component, string propertyName, int lineNumber,
        OpenBlock? block = null)
    {
        // Strip VB6 inline comments (e.g. "0  'Flat") — but not inside strings.
        var quoted = valueText.StartsWith('"');
        valueText = StripValueComment(valueText, out var textEnd, out var citation);
        // Accept older files with embedded quotes written singly. A text with both delimiters
        // still loads as before, and saving it doubles the embedded quotes (#7916).
        var hasQuotes = valueText.Length > 1 && valueText.StartsWith('"') && valueText.EndsWith('"');
        if ((quoted || citation) && (!hasQuotes || citation) && FormDeserializer.WholeCompanionCitation(valueText) is null)
        {
            var afterText = textEnd < 0 ? null : valueText[textEnd..].TrimStart();
            if (block is null)
            {
                if (IsTextProperty(SavedProperty(component.Type, propertyName)))
                    throw afterText is null ? CouldNotLoad(propertyName, component.Name, lineNumber)
                        : MissingEquals(afterText.AsSpan(), component.Name, lineNumber);
                if (!FormDeserializer.TryGetComponentClass(component.Type, out _))
                {
                    var text = (component.Type, propertyName, component.Name, lineNumber, afterText);
                    if (ProjectControls is null)
                        ProjectControlTexts.Add(text);
                    else if (ProjectControlTextError(ProjectControls, text) is { } error)
                        throw error;
                }
            }
            else
            {
                var isRootName = block.ParentName is null && propertyName.Equals("Name", StringComparison.OrdinalIgnoreCase);
                var fontName = isRootName && SavedProperty(component.Type, block.PropertyName)?.PropertyType == typeof(VBFont);
                var runtimeFontName = isRootName && block.PropertyName.Equals("Font", StringComparison.OrdinalIgnoreCase)
                    && (IsControl(component.Type, ListViewComponentClass.Instance)
                        || component.Type.Equals("MSComctlLib.ImageCombo", StringComparison.OrdinalIgnoreCase));
                if (fontName || runtimeFontName || IsBagText(component.Type, block, propertyName))
                {
                    if (afterText is not null)
                        throw MissingEquals(afterText.AsSpan(), block.PropertyName, lineNumber);
                    if (fontName)
                        return UnreadableFontName;
                    RecoveredBagTexts.Add((propertyName, block.PropertyName));
                    if (runtimeFontName)
                        return VBFont.Default.FontFamilyName;
                    return propertyName.Equals("ImageKey", StringComparison.OrdinalIgnoreCase) ? "" : null;
                }
            }
        }

        if (VBColor.TryParse(valueText, out var vbColor))
        {
            return vbColor;
        }
        else if (hasQuotes)
        {
            // VB6 writes a quote inside a string doubled, and reads "" back as one (#218, measured): the caption
            // "He said ""hi""" is He said "hi". Every string property comes through here, a font's name included.
            return valueText.Substring(1, valueText.Length - 2).Replace("\"\"", "\"");
        }
        else if (valueText.Equals("True", StringComparison.OrdinalIgnoreCase))
        {
            return -1; // VB6 True = -1
        }
        else if (valueText.Equals("False", StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }
        else
        {
            // Strip VB6 Long type suffix (e.g. "12345&")
            var numText = valueText.EndsWith("&") ? valueText[..^1] : valueText;

            if (int.TryParse(numText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var intValue))
                return intValue;
            // Keep the existing invariant exponent path for saved measurements such as Left and ProgressBar Max.
            var fontSize = block is not null && FrmNumber.IsFontSize(component.Type, block.PropertyName, propertyName);
            var lineCoordinate = block is null && FrmNumber.IsLineCoordinate(component.Type, propertyName);
            var parsed = fontSize || lineCoordinate
                ? FrmNumber.TryRead(numText, out var doubleValue, allowInvariantExponent: lineCoordinate)
                : double.TryParse(numText, NumberStyles.Float, CultureInfo.InvariantCulture, out doubleValue)
                    && double.IsFinite(doubleValue);
            if (parsed)
                return doubleValue;
        }

        // Return raw string for anything we don't recognize (named constants, etc.)
        // rather than crashing the entire form load.
        return valueText;
    }
}
