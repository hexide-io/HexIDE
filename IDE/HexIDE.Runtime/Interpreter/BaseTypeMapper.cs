namespace HexIDE.Runtime.Interpreter;

/// <summary>
/// Single source of truth for mapping a VB6 <c>As &lt;baseType&gt;</c> clause to a runtime
/// <see cref="Vb6Value.ValueType"/>. Replaces three previously-duplicated copies (the PrePass Dim mapper, the
/// PrePass param/return mapper, and <c>VB6Visitor.ExtractType</c>) so a new keyword is wired in exactly once.
///
/// Returns null when the base type is absent or is not a supported scalar (Object/Collection, or Currency —
/// which has no grammar token until 2.5). Callers decide whether that is an error (a declared local) or an
/// untyped default (a parameter/return type).
/// </summary>
public static class BaseTypeMapper
{
    internal static Vb6Value.ValueType? VbaType(string? name, VbaBitness bitness) =>
        bitness == VbaBitness.Bit32 && string.Equals(name, "LongPtr", System.StringComparison.OrdinalIgnoreCase)
            ? Vb6Value.ValueType.Long
            : bitness == VbaBitness.Bit64 && (string.Equals(name, "LongLong", System.StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "LongPtr", System.StringComparison.OrdinalIgnoreCase)) ? Vb6Value.ValueType.LongLong : null;

    public static Vb6Value.ValueType? Map(VB6Parser.BaseTypeContext? baseType)
    {
        if (baseType == null) return null;
        if (baseType.STRING() != null) return Vb6Value.ValueType.String;
        if (baseType.INTEGER() != null) return Vb6Value.ValueType.Integer;
        if (baseType.LONG() != null) return Vb6Value.ValueType.Long;
        if (baseType.BYTE() != null) return Vb6Value.ValueType.Byte;
        if (baseType.SINGLE() != null) return Vb6Value.ValueType.Single;
        if (baseType.DOUBLE() != null) return Vb6Value.ValueType.Double;
        if (baseType.BOOLEAN() != null) return Vb6Value.ValueType.Boolean;
        if (baseType.CURRENCY() != null) return Vb6Value.ValueType.Currency;
        if (baseType.DATE() != null) return Vb6Value.ValueType.Date;
        if (baseType.VARIANT() != null) return Vb6Value.ValueType.EmptyVariant;
        return null;   // COLLECTION / OBJECT / CURRENCY (no token yet) / anything else -> caller decides
    }

    /// <summary>
    /// The type a type-declaration character declares, as the <c>As</c> clause it stands for would: <c>%</c> Integer,
    /// <c>&amp;</c> Long, <c>!</c> Single, <c>#</c> Double, <c>@</c> Currency and <c>$</c> String (measured for a Const, #1614).
    /// </summary>
    public static Vb6Value.ValueType Map(VB6Parser.TypeHintContext typeHint) =>
        typeHint.LONGLONGCHAR() != null ? Vb6Value.ValueType.LongLong
        : typeHint.Start.Text is { Length: 1 } text ? MapTypeCharacter(text[0]) ?? Vb6Value.ValueType.String
        : Vb6Value.ValueType.String;

    internal static Vb6Value.ValueType? MapTypeCharacter(char character) => character switch
    {
        '%' => Vb6Value.ValueType.Integer,
        '&' => Vb6Value.ValueType.Long,
        '!' => Vb6Value.ValueType.Single,
        '#' => Vb6Value.ValueType.Double,
        '@' => Vb6Value.ValueType.Currency,
        '$' => Vb6Value.ValueType.String,
        _ => null,
    };
}
