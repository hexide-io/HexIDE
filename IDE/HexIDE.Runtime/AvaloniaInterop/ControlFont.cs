using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.AvaloniaInterop;

// A reference shared by Set, separate from the value descriptor used by the designer and .frm writer (#934).
internal sealed class ControlFont : ICSharpProxy, ICSharpPropertyBag
{
    internal static readonly AttachedProperty<bool> NotImplementedProperty =
        AvaloniaProperty.RegisterAttached<ControlFont, Control, bool>("FontNotImplemented");
    private static readonly ConditionalWeakTable<Control, ControlFont> fonts = new();
    private readonly List<WeakReference<Control>> owners = new();
    private VBFont font;
    private bool hasRealizedWeight;
    private bool standalone;
    private bool ofUserControl;
    private bool fromSavedBlock;
    private bool propertiesRead;
    private PropertyBagFont? requested = PropertyBagFont.Fresh;

    internal PropertyBagFont Persistence => standalone && !fromSavedBlock
        ? propertiesRead ? PropertyBagFont.FromDescriptor(font) : requested ?? throw PropertyBagFont.Unmeasured()
        : throw PropertyBagFont.Unmeasured();

    internal static ControlFont FromPersistence(PropertyBagFont stream) =>
        new(stream.Realized()) { standalone = true, requested = stream };

    // Writing a Font from a saved UserControl block into a standalone bag is unmeasured (#5533).
    internal static ControlFont FromSavedBlock(VBFont font) =>
        new(FontMembers.Snapped(font)) { standalone = true, fromSavedBlock = true, requested = null };

    internal ControlFont CopyForPropertyBag() => FromPersistence(Persistence);

    internal ControlFont CopyForUserControlLoad() => new(font) { standalone = true, requested = null };

    private ControlFont(VBFont font, bool intrinsic = false)
    {
        this.font = font;
        IsIntrinsicFont = intrinsic;
    }

    internal bool IsIntrinsicFont { get; }

    // Initial values measured on VB6 SP6, native and p-code (#4781).
    internal static ControlFont CreateStandalone() => new(FontMembers.Snapped(
        new VBFont("MS Sans Serif", 8.25, charset: 0, weight: VBFont.NormalWeight))) { standalone = true };

    internal static bool AppliesTo(Control control) => IsIntrinsicOwner(control)
        || IsAbsent(control) || control.GetValue(NotImplementedProperty);

    private static bool IsIntrinsicOwner(Control control) => FormRoot.View(control) is not null
        || control is VBLabel or VBTextBox or VBCommandButton or VBCheckBox or VBOptionButton
            or VBComboBox or VBListBox or VBFrame or VBPictureBox or VBMSFlexGrid;

    internal static ControlFont Get(Control control)
    {
        RefuseAbsent(control);
        if (fonts.TryGetValue(control, out var existing))
            return existing;
        // Filesystem lists derive from ComboBox and ListBox. Keep their earlier Font member support (#7585).
        var result = new ControlFont(FontMembers.Snapped(AttachedProperties.GetFont(control) ?? VBFont.Default),
            intrinsic: IsIntrinsicOwner(control) && !FileSystemListMembers.IsFileSystemList(control))
        {
            standalone = control is VBUserControl,
            ofUserControl = control is VBUserControl,
        };
        result.Attach(control, notify: false);
        return result;
    }

    /// <summary>The controls VB6 gives no Font at all, so reading or writing one raises 438 (#934).</summary>
    internal static bool IsAbsent(Control control) => control is VBScrollBar or VBTimer or VBShape or VBLine or VBImage;

    private static void RefuseAbsent(Control control)
    {
        if (control.GetValue(NotImplementedProperty))
            throw new NotImplementedException("Font on this placeholder control is not implemented (#7585)");
        if (IsAbsent(control))
            throw new VBRunTimeException(VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
        if (AttachedProperties.GetFont(control) is null)
            throw new NotImplementedException("Font on this control is not implemented (#7585)");
    }

    internal static bool HandlesFormSet(Vb6Value value) => value.Value is ControlFont
        or VbObject { ClassDef.Kind: InterpreterModuleKind.Form } || value == Vb6Value.Nothing;

    internal static void Set(Control control, Vb6Value value)
    {
        VBProps.RefuseIfRemoved(control);
        RefuseAbsent(control);
        if (value.Type == Vb6Value.ValueType.Object && value.Value is null)
            throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);
        if (FormRoot.View(control) is not null && value.Value is VbObject { ClassDef.Kind: InterpreterModuleKind.Form })
            throw new VBRunTimeException(VBStandardError.TypeMismatch);
        if (value.Value is not ControlFont shared)
            throw new NotImplementedException("Set Font from this object is not implemented (#7585)");
        shared.Attach(control);
    }

    private void Attach(Control control, bool notify = true)
    {
        // Whether a control realizes a StdFont it shares, or a change made through the control, is unmeasured, so
        // an unread font stops being written from its request once it is shared (#4741's review).
        if (standalone && !propertiesRead)
            requested = null;
        if (fonts.TryGetValue(control, out var previous))
        {
            if (ReferenceEquals(previous, this))
            {
                if (notify)
                    Publish();
                return;
            }
            previous.owners.RemoveAll(owner => !owner.TryGetTarget(out var target) || ReferenceEquals(target, control));
            fonts.Remove(control);
        }
        fonts.Add(control, this);
        owners.Add(new WeakReference<Control>(control));
        Publish(notify);
    }

    internal static bool DescriptorChanged(Control control, VBFont descriptor)
    {
        if (fonts.TryGetValue(control, out var reference))
        {
            if (reference.font.Weight != descriptor.Weight || reference.font.FontFamilyName != descriptor.FontFamilyName)
                reference.hasRealizedWeight = false;
            reference.font = descriptor;
            reference.askedSize = null;
            reference.Publish();
            return true;
        }
        return false;
    }

    internal static bool TryDescriptor(Control control, out VBFont descriptor)
    {
        if (fonts.TryGetValue(control, out var reference))
        {
            descriptor = reference.font;
            return true;
        }
        descriptor = default;
        return false;
    }

    private void Publish(bool notify = true)
    {
        owners.RemoveAll(owner => !owner.TryGetTarget(out _));
        var targets = new List<Control>();
        foreach (var owner in owners)
            if (owner.TryGetTarget(out var control))
                targets.Add(control);
        var changedLabels = new List<VBLabel>();
        foreach (var control in targets)
        {
            if (control is VBLabel label && AttachedProperties.GetFont(label) != font)
                changedLabels.Add(label);
            control.SetValue(AttachedProperties.FontProperty, font);
            ControlPositions.FitToRows(control);
        }
        // Publish every owner's descriptor before calling code which may itself change the shared font.
        if (notify)
        {
            foreach (var label in changedLabels)
                LabelAutoSize.Resize(label);
            foreach (var control in targets)
                FormAmbients.Changed(control, "Font");
        }
    }

    internal Vb6Value DefaultValue
    {
        get
        {
            propertiesRead = true;
            return new(font.FontFamilyName);
        }
    }

    public bool TryGetProperty(string name, out Vb6Value value)
    {
        propertiesRead = true;
        value = name.ToLowerInvariant() switch
        {
            "name" => DefaultValue,
            "size" => Vb6Value.NewCurrency((decimal)font.Size),
            "bold" => new Vb6Value(font.Weight > 550),
            "italic" => new Vb6Value(font.Italic),
            "weight" => new Vb6Value(hasRealizedWeight || standalone && font.Weight is 350 or 500
                ? font.Weight : font.Weight > 550 ? 700 : 400),
            "charset" => new Vb6Value(font.Charset),
            "underline" when standalone || IsIntrinsicFont || HasListViewOwner => new Vb6Value(font.Underline),
            "strikethrough" when standalone || IsIntrinsicFont || HasListViewOwner => new Vb6Value(font.Strikethrough),
            _ => throw new NotImplementedException($"Font.{name} is not implemented (#7585)"),
        };
        return true;
    }

    private bool HasListViewOwner => owners.Exists(owner => owner.TryGetTarget(out var control) && control is VBListView);

    public bool TrySetProperty(string name, Vb6Value value)
    {
        // A ListView's Name and Size, the two values measured in #2895 (oracle PR #5240, Times New Roman 18). Others stay
        // refused beyond the existing fallback below (#7585): a size VB6 would snap isn't guessed.
        if (HasListViewOwner)
        {
            if (name.Equals("Name", StringComparison.OrdinalIgnoreCase)
                && value.Type == Vb6Value.ValueType.String && value.Value is "Times New Roman")
            {
                font = new VBFont("Times New Roman", font.Size, italic: font.Italic, charset: 0,
                    underline: font.Underline, strikethrough: font.Strikethrough, weight: font.Weight);
                Publish();
                return true;
            }
            if (name.Equals("Size", StringComparison.OrdinalIgnoreCase)
                && value.Type == Vb6Value.ValueType.Integer && value.Value is 18)
            {
                font = FontMembers.With(font, size: 18);
                Publish();
                return true;
            }
        }
        if (standalone && TrySetStandalone(name, value))
        {
            if (!propertiesRead) requested = requested?.Assigned(name, value);
            Publish();
            return true;
        }
        if (!standalone && name.Equals("Name", StringComparison.OrdinalIgnoreCase))
        {
            // #6873: Null and Error raise 13; the measured scalars use the same text as CStr.
            if (value.IsNull || value.Type == Vb6Value.ValueType.Error)
                throw new VBRunTimeException(VBStandardError.TypeMismatch);
            var family = value.Type switch
            {
                var type when type == Vb6Value.ValueType.String => value.Value as string ?? throw UnimplementedName(),
                var type when type == Vb6Value.ValueType.EmptyVariant || type is not null && VbNumeric.IsDeclarableScalar(type) =>
                    VbDisplay.ToText(value),
                _ => throw UnimplementedName(),
            };
            if (OperatingSystem.IsWindows())
            {
                font = WindowsFontMapper.Realize(font, family);
                // Font.Name can realize an exact weight such as Arial Black's 900 (#6816).
                hasRealizedWeight = true;
            }
            else
            {
                var installed = FontManager.Current.SystemFonts.FirstOrDefault(f =>
                    f.Name.Equals(family, StringComparison.OrdinalIgnoreCase));
                if (installed is null)
                    throw UnimplementedName();
                font = new VBFont(installed.Name, font.Size, italic: font.Italic, charset: font.Charset,
                    underline: font.Underline, strikethrough: font.Strikethrough, weight: font.Weight);
            }
            askedSize = null;
            Publish();
            return true;
        }
        // #4448 measured Bold = True, including a StdFont shared with Set Font.
        if (name.Equals("Bold", StringComparison.OrdinalIgnoreCase)
            && value.Type == Vb6Value.ValueType.Boolean && value.Value is true)
        {
            font = new VBFont(font.FontFamilyName, font.Size, italic: font.Italic, charset: font.Charset,
                underline: font.Underline, strikethrough: font.Strikethrough, weight: VBFont.BoldWeight);
            askedSize = null;
            Publish();
            return true;
        }
        // Three sizes that every control's Font takes, a filesystem list's included. Each is rounded to a size the font has, as
        // FontSize rounds it: 9 was measured on Arial only, and MS Sans Serif, which has no 9, reads 8.25 (#7585).
        if (name.Equals("Size", StringComparison.OrdinalIgnoreCase)
            && value.Type == Vb6Value.ValueType.Integer && value.Value is int size
            && (size is 9 or 12 || size == 14 && font.FontFamilyName == "Arial"))
        {
            font = FontMembers.Snapped(FontMembers.With(font, size: size));
            askedSize = size;
            Publish();
            return true;
        }
        if (IsIntrinsicFont && !HasListViewOwner && IntrinsicAssignment(name.ToLowerInvariant(), value) is { } assigned)
        {
            font = assigned;
            // Every other part takes the size as it is (measured with Bold and Name, #9046).
            askedSize = name.Equals("Size", StringComparison.OrdinalIgnoreCase) ? InBoxValues.Double(value) : null;
            Publish();
            return true;
        }
        throw new NotImplementedException(standalone
            ? $"Assigning this value to StdFont.{name} is not implemented (#4926)"
            : $"Assigning this value to Font.{name} is not implemented (#7585)");
    }

    // #7585, a-controls-font-object.md, "Every member written": the control object shares the scalar rounding and
    // Boolean conversion. Its Null, extended Size, Weight and Charset follow the object's own measured rows.
    private VBFont? IntrinsicAssignment(string member, Vb6Value value)
    {
        if (member is not ("size" or "bold" or "italic" or "underline" or "strikethrough" or "weight" or "charset"))
            return null;
        var type = value.Type;
        if (value.IsNull || member is "size" or "bold" && (type.IsArray || type == Vb6Value.ValueType.Error
                || value.Value is VbObject { ClassDef.Kind: InterpreterModuleKind.Form }))
            throw new VBRunTimeException(VBStandardError.TypeMismatch);

        var common = type == Vb6Value.ValueType.EmptyVariant || type == Vb6Value.ValueType.Boolean
            || type == Vb6Value.ValueType.Integer || type == Vb6Value.ValueType.Long
            || type == Vb6Value.ValueType.Double || type == Vb6Value.ValueType.String;
        return member switch
        {
            "size" when common || type == Vb6Value.ValueType.Currency || type == Vb6Value.ValueType.Date => IntrinsicSize(value),
            "bold" when common => FontMembers.With(font, weight: FontMembers.Flag(value) ? VBFont.BoldWeight : VBFont.NormalWeight),
            "italic" when common => FontMembers.With(font, italic: FontMembers.Flag(value)),
            "underline" when common => FontMembers.With(font, underline: FontMembers.Flag(value)),
            "strikethrough" when common => FontMembers.With(font, strikethrough: FontMembers.Flag(value)),
            "weight" when common => IntrinsicWeight(value),
            "charset" when common => IntrinsicCharset(value),
            _ => null,
        };
    }

    private double? askedSize;

    /// <summary>The size a program gave the control's font last, where a font that comes in a few sizes has another.</summary>
    internal static double? AskedSize(Control control) => fonts.TryGetValue(control, out var reference) ? reference.askedSize : null;

    private VBFont? IntrinsicSize(Vb6Value value)
    {
        var numeric = value.Value is VbDate date ? new Vb6Value(date.Serial) : value;
        var size = (decimal)VbNumeric.CoerceOnStore(numeric, Vb6Value.ValueType.Currency, null).Value!;
        if (size <= 0)
            throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);
        if (size == 70000)
            throw new VBRunTimeException(VBStandardError.Overflow);
        if (size > (decimal)VbFontSizes.Largest && !(size == 3000 && font.FontFamilyName == "Arial"))
            return null;
        return FontMembers.Snapped(FontMembers.With(font, size: (double)size));
    }

    private VBFont? IntrinsicWeight(Vb6Value value)
    {
        if (font.FontFamilyName != "Arial" && !(font.FontFamilyName == "MS Sans Serif"
                && value.Type == Vb6Value.ValueType.Integer && value.Value is 400 or 700))
            return null;
        var weight = (int)VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Integer, null).Value!;
        if (weight is < 0 or > 1000)
            throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);
        return FontMembers.With(font, weight: weight > 550 ? VBFont.BoldWeight : VBFont.NormalWeight);
    }

    private VBFont? IntrinsicCharset(Vb6Value value)
    {
        if (font.FontFamilyName != "Arial" && !(font.FontFamilyName == "MS Sans Serif"
                && value.Type == Vb6Value.ValueType.Integer && value.Value is 161))
            return null;
        var charset = (int)VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Integer, null).Value!;
        if (charset is -1 or 256)
            throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);
        var family = charset switch
        {
            2 => "Wingdings",
            128 => "MS PGothic",
            0 or 1 or 161 or 204 or 238 or 255 => "Arial",
            _ => null,
        };
        return family is null ? null : new VBFont(family, font.Size, italic: font.Italic, charset: charset == 1 ? 0 : charset,
            underline: font.Underline, strikethrough: font.Strikethrough, weight: font.Weight);
    }

    private static NotImplementedException UnimplementedName() =>
        new("Assigning this value to Font.Name is not implemented (#6873)");

    private bool TrySetStandalone(string name, Vb6Value value)
    {
        // Exact standalone assignment rows: VB6 SP6 native/p-code, #4807. Do not infer other substitutions.
        var member = name.ToLowerInvariant();
        if (value.IsNull && (member is "name" or "size" or "bold" || IsFresh
            && member is "italic" or "underline" or "strikethrough" or "weight" or "charset"))
            throw new VBRunTimeException(VBStandardError.TypeMismatch);
        if (IsFresh && TrySetFreshStandalone(member, value))
            return true;
        switch (member)
        {
            case "name" when value.Type == Vb6Value.ValueType.String && value.Value is string family:
                if (family is "No Such Font" or "")
                    return true;
                if (family is "Wingdings" or "Symbol" or "Verdana" or "Times New Roman")
                {
                    font = new VBFont(family, font.Size, italic: font.Italic,
                        charset: family is "Wingdings" or "Symbol" ? 2 : 0,
                        underline: font.Underline, strikethrough: font.Strikethrough, weight: font.Weight);
                    return true;
                }
                if (family is "Arial" or "Courier New" or "Tahoma" or "Courier")
                {
                    font = FontMembers.Named(font, value);
                    return true;
                }
                break;
            case "name" when value.Type == Vb6Value.ValueType.Integer && value.Value is int number && number == 5:
                return true;
            case "size":
                if (value.Type == Vb6Value.ValueType.String && value.Value is string text && text is "x" or "10" or "11"
                    || value.Type == Vb6Value.ValueType.Integer && value.Value is int size && size is -1 or 0 or 1 or 9 or 10 or 12 or 14 or 20 or 2048 or 2160 or 100000
                    || value.Type == Vb6Value.ValueType.Long && value.Value is long large && large == 100000
                    || value.Type == Vb6Value.ValueType.Integer && value.Value is int seven && seven == 7 && font.FontFamilyName == "Arial"
                    || value.Type == Vb6Value.ValueType.Double && value.Value is double fraction && fraction is 7.5 or 9.75 or 10.5)
                {
                    var sized = FontMembers.Sized(font, value);
                    var asked = Convert.ToDouble(value.Value, System.Globalization.CultureInfo.InvariantCulture);
                    if (font.FontFamilyName == "MS Sans Serif" && !ofUserControl)
                    {
                        // Each measured on a fresh font: 10.5 reads Arial 10.5, where FontMembers keeps the bitmap's 9.75.
                        if (asked is 1 or 9 or 10.5 or 11 or 14 or 20)
                            sized = new VBFont("Arial", asked == 1 ? 1.5 : asked is 9 or 10.5 ? asked : asked + .25,
                                italic: font.Italic, charset: 0, underline: font.Underline,
                                strikethrough: font.Strikethrough, weight: font.Weight);
                        else if (asked == 7.5)
                            sized = new VBFont("Small Fonts", 7.5, italic: font.Italic, charset: 0,
                                underline: font.Underline, strikethrough: font.Strikethrough, weight: font.Weight);
                    }
                    font = sized;
                    return true;
                }
                break;
            case "bold" when value.Type == Vb6Value.ValueType.Boolean
                || value.Type == Vb6Value.ValueType.Integer && value.Value is int bold && bold is -1 or 0 or 1
                || value.Type == Vb6Value.ValueType.String && value.Value is string flag && flag == "True":
                var enabled = VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Boolean, null).Value is true;
                font = FontMembers.With(font, weight: enabled ? VBFont.BoldWeight : VBFont.NormalWeight);
                // Bold sets Weight 700 or 400, and either makes MS Sans Serif read Arial: True, False, -1, 0 and 1 alike. A UserControl's own
                // Font keeps its name, and at 14 it reads 13.5 (measured, #7123).
                if (font.FontFamilyName == "MS Sans Serif" && !ofUserControl)
                    font = new VBFont("Arial", font.Size, italic: font.Italic, charset: 0,
                        underline: font.Underline, strikethrough: font.Strikethrough, weight: font.Weight);
                return true;
            case "weight" when value.Type == Vb6Value.ValueType.Integer && value.Value is int weight
                && weight is -1 or 0 or 100 or 400 or 550 or 551 or 600 or 700 or 900 or 1000 or 32767:
                if (weight is -1 or 32767)
                    throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);
                font = FontMembers.With(font, weight: weight > 550 ? VBFont.BoldWeight : VBFont.NormalWeight);
                // Exactly 400 or 700 makes MS Sans Serif read Arial; 0, 100, 550, 551, 600, 900 and 1000 keep it (measured).
                if (weight is 400 or 700 && font.FontFamilyName == "MS Sans Serif")
                    font = new VBFont("Arial", font.Size, italic: font.Italic, charset: 0,
                        underline: font.Underline, strikethrough: font.Strikethrough, weight: font.Weight);
                return true;
            case "italic" or "underline" or "strikethrough" when value.Type == Vb6Value.ValueType.Boolean && value.Value is bool set:
                font = FontMembers.With(font,
                    italic: member == "italic" ? set : null,
                    underline: member == "underline" ? set : null,
                    strikethrough: member == "strikethrough" ? set : null);
                return true;
            case "charset" when value.Type == Vb6Value.ValueType.Integer && value.Value is int charset
                && charset is -1 or 0 or 1 or 2 or 128 or 255 or 256:
                if (charset is -1 or 256)
                    throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);
                font = new VBFont(charset switch { 2 => "Wingdings", 128 => "MS PGothic", 255 => "Arial", _ => font.FontFamilyName },
                    font.Size, italic: font.Italic, charset: charset == 1 ? 0 : charset,
                    underline: font.Underline, strikethrough: font.Strikethrough, weight: font.Weight);
                return true;
        }
        return false;
    }

    private bool IsFresh => font.FontFamilyName == "MS Sans Serif" && font.Size == 8.25
        && font.Weight == 400 && font.Charset == 0 && !font.Italic && !font.Underline && !font.Strikethrough;

    private bool TrySetFreshStandalone(string member, Vb6Value value)
    {
        // Fresh-font rows only: oracle PR #4943, a-free-standing-stdfonts-values-of-every-type.md.
        // Share conversions only across the member types measured there; never infer a font substitution.
        var type = value.Type;
        var common = type == Vb6Value.ValueType.EmptyVariant || type == Vb6Value.ValueType.Boolean
            || type == Vb6Value.ValueType.Integer || type == Vb6Value.ValueType.Long
            || type == Vb6Value.ValueType.Double || type == Vb6Value.ValueType.String;
        switch (member)
        {
            case "bold" or "italic" or "underline" or "strikethrough"
                when common || type == Vb6Value.ValueType.Single || type == Vb6Value.ValueType.Byte || type == Vb6Value.ValueType.Currency:
                var flag = VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Boolean, null).Value is true;
                font = member == "bold"
                    ? new VBFont(ofUserControl ? "MS Sans Serif" : "Arial", 8.25, weight: flag ? 700 : 400)
                    : FontMembers.With(font, italic: member == "italic" ? flag : null,
                        underline: member == "underline" ? flag : null,
                        strikethrough: member == "strikethrough" ? flag : null);
                return true;
            case "weight" or "charset" when common || type == Vb6Value.ValueType.Byte || type == Vb6Value.ValueType.Currency:
                var integer = (int)VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Integer, null).Value!;
                if (integer < 0 || integer > (member == "weight" ? 1000 : 255))
                    throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);
                if (member == "weight")
                {
                    font = new VBFont(integer is 400 or 700 ? "Arial" : "MS Sans Serif", 8.25,
                        weight: integer > 550 ? 700 : 400);
                    return true;
                }
                var family = integer switch
                {
                    0 or 1 => "MS Sans Serif",
                    2 => "Wingdings",
                    128 => "MS PGothic",
                    129 or 136 => "Ebrima",
                    130 => "Nirmala UI Semilight",
                    134 => "SimSun",
                    222 => "Leelawadee UI",
                    3 or 4 or 77 or 86 or 161 or 162 or 163 or 177 or 178 or 186 or 204 or 238 or 254 or 255 => "Arial",
                    _ => null,
                };
                if (family is null)
                    return false;
                font = new VBFont(family, 8.25, charset: integer == 1 ? 0 : integer,
                    weight: integer == 130 ? 350 : 400);
                return true;
            case "size" when common || type == Vb6Value.ValueType.Single || type == Vb6Value.ValueType.Byte
                || type == Vb6Value.ValueType.Currency || type == Vb6Value.ValueType.Date:
                // CoerceOnStore's Currency path does not read a Date's serial; Size measured that conversion too.
                var numeric = type == Vb6Value.ValueType.Date ? new Vb6Value(((VbDate)value.Value!).Serial) : value;
                var size = (decimal)VbNumeric.CoerceOnStore(numeric, Vb6Value.ValueType.Currency, null).Value!;
                if (size <= 0)
                    throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);
                if (size >= 24576)
                    throw new VBRunTimeException(VBStandardError.Overflow);
                if (!FreshSizes.TryGetValue(size, out var sized))
                    return false;
                font = new VBFont(sized.Name, sized.Size, charset: 0, weight: 400);
                return true;
            case "name" when type == Vb6Value.ValueType.EmptyVariant || type == Vb6Value.ValueType.Boolean && value.Value is true
                || type == Vb6Value.ValueType.Double && value.Value is double number && number == 5.5
                || type == Vb6Value.ValueType.String:
                var asked = (string)VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.String, null).Value!;
                if (asked.Length > 31)
                    throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);
                if (type != Vb6Value.ValueType.String || asked is "" or "Arial " or " Arial" || asked == new string('A', 31))
                    return true;
                var named = asked switch
                {
                    "Arial" or "arial" or "ARIAL" => "Arial",
                    "MS Sans Serif" or "ms sans serif" => "MS Sans Serif",
                    _ => null,
                };
                // These names were measured with this spelling only.
                if (asked is "Microsoft Sans Serif" or "Segoe UI" or "Lucida Console" or "MS Serif" or "Small Fonts" or "Courier New" or "Tahoma")
                    named = asked;
                if (named is not null)
                {
                    font = new VBFont(named, 8.25, charset: 0, weight: 400);
                    return true;
                }
                if (asked is "System" or "Terminal" or "Fixedsys" or "Webdings" or "Marlett")
                {
                    font = new VBFont(asked, asked switch { "System" => 9.75, "Terminal" => 6, "Fixedsys" => 9, _ => 8.25 },
                        charset: asked switch { "Terminal" => 255, "Webdings" or "Marlett" => 2, _ => 0 },
                        weight: asked switch { "System" or "Terminal" => 700, "Marlett" => 500, _ => 400 });
                    return true;
                }
                break;
        }
        return false;
    }

    private static readonly Dictionary<decimal, (string Name, double Size)> FreshSizes = new()
    {
        [0.1m] = ("Arial", 1.5),
        [0.5m] = ("Arial", 1.5),
        [0.75m] = ("Arial", 1.5),
        [1m] = ("Arial", 1.5),
        [2m] = ("Small Fonts", 2.25),
        [3m] = ("Small Fonts", 3),
        [4m] = ("Small Fonts", 3.75),
        [5m] = ("Small Fonts", 5.25),
        [6m] = ("Small Fonts", 6),
        [7m] = ("Small Fonts", 6.75),
        [8m] = ("MS Sans Serif", 8.25),
        [8.25m] = ("MS Sans Serif", 8.25),
        [9m] = ("Arial", 9),
        [9.5m] = ("MS Sans Serif", 9.75),
        [10m] = ("MS Sans Serif", 9.75),
        [10.25m] = ("Arial", 10.5),
        [10.5m] = ("Arial", 10.5),
        [11m] = ("Arial", 11.25),
        [12m] = ("MS Sans Serif", 12),
        [12.3m] = ("MS Sans Serif", 12),
        [12.5m] = ("Arial", 12.75),
        [12.6m] = ("Arial", 12.75),
        [12.75m] = ("Arial", 12.75),
        [13m] = ("Arial", 12.75),
        [14m] = ("Arial", 14.25),
        [15m] = ("MS Sans Serif", 15),
        [16m] = ("Arial", 15.75),
        [17m] = ("MS Sans Serif", 17.25),
        [18m] = ("MS Sans Serif", 18),
        [19m] = ("Arial", 18.75),
        [20m] = ("Arial", 20.25),
        [21m] = ("Arial", 21),
        [22m] = ("Arial", 21.75),
        [23m] = ("Arial", 23.25),
        [24m] = ("MS Sans Serif", 24),
        [25m] = ("Arial", 24.75),
        [26m] = ("Arial", 26.25),
        [27m] = ("Arial", 27),
        [28m] = ("Arial", 27.75),
        [29m] = ("Arial", 29.25),
        [30m] = ("MS Sans Serif", 30),
        [31m] = ("Arial", 30.75),
        [32m] = ("Arial", 32.25),
        [33m] = ("Arial", 33),
        [34m] = ("Arial", 33.75),
        [35m] = ("Arial", 35.25),
        [36m] = ("Arial", 36),
        [37m] = ("Arial", 36.75),
        [38m] = ("Arial", 38.25),
        [39m] = ("Arial", 39),
        [40m] = ("Arial", 39.75),
        [48m] = ("Arial", 48),
        [72m] = ("Arial", 72),
        [96m] = ("Arial", 96),
        [144m] = ("Arial", 144),
        [500m] = ("Arial", 500.25),
        [1000m] = ("Arial", 999.75),
        [2000m] = ("Arial", 2000.25),
        [2159m] = ("Arial", 2159.25),
        [2161m] = ("Arial", 2160.75),
        [3000m] = ("Arial", 3000),
        [3001m] = ("Arial", 3000.75),
        [5000m] = ("Arial", 5000.25),
        [10000m] = ("Arial", 9999.75),
        [20000m] = ("Arial", 20000.25),
        [24575m] = ("Arial", 24575.25),
    };

    public void Call(string method, List<Vb6Value> args) =>
        throw new NotImplementedException($"Font.{method} is not implemented (#7585)");
}
