using System;
using System.Globalization;
using System.Collections.Generic;
using Antlr4.Runtime;
using VT = HexIDE.Runtime.Interpreter.Vb6Value.ValueType;

namespace HexIDE.Runtime.Interpreter;

// Phase 3 — Conversion intrinsics. The numeric conversions delegate to VbNumeric.Narrow (banker's rounding +
// range-check -> Overflow, Err 6). Every rule here was verified against vb6.exe (Hex/Oct width, CStr/CBool/CDate).
public partial class VB6BuiltIns
{
    internal static bool IsLongLongConversion(string name) =>
        name.Equals("CLngLng", StringComparison.OrdinalIgnoreCase) || name.Equals("CLngPtr", StringComparison.OrdinalIgnoreCase);

    private static void RegisterConversion(Dictionary<string, BuiltinFn> d)
    {
        d["CByte"] = (_, a, _) => NarrowNum(a[0], VT.Byte);
        d["CInt"]  = (_, a, _) => NarrowNum(a[0], VT.Integer);
        d["CLngLng"] = (_, a, _) => VbNumeric.ToLongLong(a[0], null);
        d["CLngPtr"] = (self, a, _) => self.VbaBitness == VbaBitness.Bit32
            ? NarrowNum(a[0], VT.Long) : VbNumeric.ToLongLong(a[0], null);
        d["CLng"]  = (_, a, _) => NarrowNum(a[0], VT.Long);
        d["CSng"]  = (_, a, _) => NarrowNum(a[0], VT.Single);
        d["CDbl"]  = (_, a, _) => NarrowNum(a[0], VT.Double);
        d["CCur"]  = (_, a, _) => NarrowNum(a[0], VT.Currency);
        d["CDec"]  = (_, a, _) => NarrowNum(a[0], VT.Decimal);
        d["CBool"] = (_, a, _) => CBool(a[0]);
        d["CStr"]  = (_, a, _) => a[0].IsNull ? throw InvalidUseOfNull()
            : a[0].IsOddByteString ? a[0]
            : a[0].Type.IsArray ? VbNumeric.CoerceOnStore(a[0], VT.String, null)   // a Byte array's text (measured, #8828)
            : new Vb6Value(a[0].Type == VT.Error
                ? "Error " + ((ushort)a[0].Value!).ToString(CultureInfo.InvariantCulture) : AsStr(a[0]));   // no leading space
        d["CDate"] = (_, a, _) => CDate(a[0]);
        // CDate under its older name, and the same answer (measured: CVDate("36526") is 01/01/2000, CVDate("1.5") 01:05).
        d["CVDate"] = d["CDate"];
        // Its argument as a Variant, keeping the argument's own type: Integer for 5, Null for Null, the array or the object
        // itself (measured, #1466). ExpressionExecutor reads the result as a Variant's, so CVar(5) * 7000 widens to a Long.
        d["CVar"]  = (_, a, _) => a[0];
        d["CVErr"] = (_, a, _) =>
        {
            var number = (long)NarrowNum(a[0], VT.Long).Value!;
            if (number is < 0 or > 65535) throw InvalidCall();
            return Vb6Value.NewError((ushort)number).AsVariant();
        };
        d["Hex"]   = (_, a, _) => a[0].IsNull ? Vb6Value.Null : new Vb6Value(RadixStr(a[0], 16));
        d["Oct"]   = (_, a, _) => a[0].IsNull ? Vb6Value.Null : new Vb6Value(RadixStr(a[0], 8));
    }

    private static VBRunTimeException InvalidUseOfNull() => new(VBStandardError.InvalidUseOfNull);

    // Coerce (parsing strings, mapping bools/dates) then narrow to the target numeric subtype.
    /// <summary>
    /// An argument whose parameter has a numeric type, converted as <see cref="NarrowNum"/> converts it but for an Error
    /// value. CInt takes the number out of one, and passing it to a typed parameter is 13 (measured, #7992, #7827).
    /// </summary>
    internal static Vb6Value NumericArgument(Vb6Value v, VT target) =>
        v.Type == VT.Error ? throw new VBRunTimeException(VBStandardError.TypeMismatch) : NarrowNum(v, target);

    internal static Vb6Value NarrowNum(Vb6Value v, VT target)
    {
        if (v.IsNull) throw InvalidUseOfNull();
        // An omitted Optional Variant is the error value VB6 passes for a missing argument, whose number is 448. Measured:
        // CLng and CInt of one are both 448, with no error. It read as 0.
        if (v.IsMissing)
            v = new Vb6Value(MissingArgumentNumber);
        if (v.Type == VT.Error)
        {
            if (target == VT.Decimal)
                throw new VBRunTimeException(VBStandardError.TypeMismatch);
            v = new Vb6Value((long)(ushort)v.Value!);
        }
        v = RefuseNonScalar(v);
        if (v.Type == VT.String && (target == VT.Currency || target == VT.Decimal))
            return NarrowDecimalString(v, target, null);
        var num = v.Type == VT.String ? new Vb6Value(ToNum(v, target)) : v;
        return VbNumeric.Narrow(num, target, null);
    }

    internal static Vb6Value NarrowDecimalString(Vb6Value v, VT target, ParserRuleContext? ctx)
    {
        // Preserve decimal digits and exact half-to-even rounding (measured, #1531).
        // Other accepted forms (hex, octal, exponents) retain the Double reader.
        try
        {
            var number = NumberInText(AsStr(v)) is { } digits
                && decimal.TryParse(digits, NumberStyle & ~NumberStyles.AllowExponent, VbLocale.Current, out var parsed)
                ? Vb6Value.NewDecimal(parsed)
                : new Vb6Value(ToNum(v));
            return VbNumeric.Narrow(number, target, ctx);
        }
        catch (OverflowException) { throw new VBRunTimeException(ctx, VBStandardError.Overflow); }
    }

    /// <summary>
    /// Raises for an argument that is not a number, a string or a date, which <see cref="VbNumeric.Narrow"/> would
    /// otherwise read as 0. Measured on vb6.exe, through CInt, CLng, RGB, QBColor and MsgBox's style alike.
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item><c>Nothing</c> is 91. A literal <c>Nothing</c> is a compile error, "Invalid use of object", so this is
    /// the variable's case.</item>
    /// <item>An array is 13. A fixed array named directly is a compile-time "Type mismatch"; one in a Variant raises
    /// it at run time.</item>
    /// <item>A user-defined type does not compile (measured, "Type mismatch"), so it is 13 here, at run time.</item>
    /// <item>A class instance with no default member is 438.</item>
    /// <item>A class whose member carries <c>Attribute X.VB_UserMemId = 0</c>, or whose Public variable carries
    /// <c>VB_VarUserMemId = 0</c>, stands for that member: measured, <c>CInt(k)</c> is 42 where the member returns 42,
    /// including when the attribute sits in the Property Let rather than the Get, and 7 for a variable holding 7.
    /// HexIDE does not call a class's default member yet (#174),
    /// so it refuses, untrappably. A trappable 438 there would let <c>On Error Resume Next</c> carry on without the
    /// value VB6 gives.</item>
    /// <item>A control stands for its default member: <c>CInt(Text1)</c> is <c>CInt(Text1.Text)</c>. HexIDE has no
    /// default members for controls yet (#790), so it refuses, untrappably, as a Let of one does.</item>
    /// </list>
    /// </remarks>
    /// <returns>The value to convert: <paramref name="v"/> itself, or what an in-box object stands for (Err's Number).
    /// A caller converts this, never the argument it passed, or Err would reach the conversion as an object.</returns>
    internal static Vb6Value RefuseNonScalar(Vb6Value v)
    {
        v.RefuseOddBytes("Conversion");
        // An element of an array of a user-defined type that nothing has assigned holds no VbUdt yet, so the type
        // decides, not the value.
        if (v.Type.IsArray || v.Type == VT.UserDefinedType || v.Value is VbUdt)
            throw new VBRunTimeException(VBStandardError.TypeMismatch);
        if (v.Type != VT.Object && v.Type != VT.Control && v.Type != VT.CSharpProxyObject)
            return v;
        if (v.Value is null)
            throw new VBRunTimeException(VBStandardError.ObjectVariableOrWithBlockVariableNotSet);
        v = ObjectAsValue.Scalar(v, null);
        if (v.Type != VT.Object && v.Type != VT.Control && v.Type != VT.CSharpProxyObject)
            return v;
        if (v.Type == VT.Object)
            throw new VBRunTimeException(VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
        throw new NotImplementedException(
            "Converting a control or object to a number reads its default member, which is not implemented (#790). "
            + "Name the property instead.");
    }

    /// <summary>The number of the error value VB6 passes for an omitted argument (DISP_E_PARAMNOTFOUND): 448, "Named argument not found".</summary>
    private const long MissingArgumentNumber = 448;

    internal static double ToNum(Vb6Value v, VT? target = null)
    {
        if (v.IsNull) throw InvalidUseOfNull();
        if (v.Value is bool bo) return bo ? -1 : 0;
        if (v.Type == VT.String)
        {
            var s = UntilNul(AsStr(v)).Trim();
            // Hex/octal Strings use the value's width; a literal's trailing & is not accepted here (#788).
            if (s.Length > 2 && s[0] == '&' && (s[1] == 'H' || s[1] == 'h' || s[1] == 'O' || s[1] == 'o'))
            {
                var digits = s.Substring(2);
                try
                {
                    return RadixNumber(Convert.ToInt64(digits, s[1] is 'H' or 'h' ? 16 : 8), target);
                }
                catch (Exception e) when (e is FormatException or OverflowException or ArgumentException)
                {
                    throw new VBRunTimeException(VBStandardError.TypeMismatch);
                }
            }
            // In the program's locale, as CStr writes, so CDbl(CStr(x)) round-trips in any locale (#777). Measured on
            // vb6.exe under en-GB and de-DE (#770, #1047), CDbl and an arithmetic operand alike:
            // - the locale's thousands separator is skipped wherever it falls: "1,000" and "6,5" are 1000 and 65 under
            //   en-GB, and "1,000" is 1 and "6.5" is 65 under de-DE;
            // - a trailing sign and parentheses make a negative: "6-" and "(6)" are both -6;
            // - D marks an exponent as E does: "1D3" is 1000.
            // The UpDown buddy probe also measures "$3" as Long 3 on en-US (#1093), and every other type takes the symbol too (#8231).
            return TryReadNumber(s, out var sd) ? Finite(sd, s) : throw new VBRunTimeException(VBStandardError.TypeMismatch);
        }
        if (Vb6Value.TryNumericToDouble(v, out var d)) return d;   // numeric + Date (via OA serial)
        throw new VBRunTimeException(VBStandardError.TypeMismatch);
    }

    // SP6 native and p-code (#788): CInt/Val sign-extend 16 bits only while V fits;
    // above that use 32 bits, retaining the low bits for CInt/CByte/Val beyond a Long.
    private static double RadixNumber(long value, VT? target)
    {
        if (value >= 0 && value <= ushort.MaxValue && target == VT.Integer)
            return unchecked((short)value);
        if (value >= 0 && (value <= uint.MaxValue || target == VT.Integer || target == VT.Byte))
            return unchecked((int)value);
        return value;
    }

    private const NumberStyles NumberStyle = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent;

    /// <summary>
    /// The number in <paramref name="text"/>, its sign first and its thousands separators gone, or null when something else stands
    /// round it. Spaces may stand anywhere round it, and so may one sign or a pair of brackets, but not both. The regional settings'
    /// currency symbol, in either case, may come once before it, and any number of times after it. Measured for all 7,465 arrangements of up to five
    /// of those and a digit, where CCur, CDbl, a store and IsNumeric agree (#8231).
    /// </summary>
    private static string? NumberInText(string text)
    {
        text = UntilNul(text);
        var symbol = VbLocale.Current.NumberFormat.CurrencySymbol;
        int start = 0, end = text.Length;
        var sign = ' ';
        bool opened = false, closed = false, hasSymbol = false;
        for (; start < end; start++)
        {
            var c = text[start];
            if (symbol.Length > 0 && string.Compare(text, start, symbol, 0, symbol.Length, StringComparison.OrdinalIgnoreCase) == 0)
            {
                if (hasSymbol) return null;
                hasSymbol = true;
                start += symbol.Length - 1;
            }
            else if (c is '-' or '+' && sign == ' ') sign = c;
            else if (c == '(' && !opened) opened = true;
            else if (!char.IsWhiteSpace(c)) break;
        }
        for (; end > start; end--)
        {
            var c = text[end - 1];
            if (symbol.Length > 0 && end - start >= symbol.Length
                && string.Compare(text, end - symbol.Length, symbol, 0, symbol.Length, StringComparison.OrdinalIgnoreCase) == 0)
                end -= symbol.Length - 1;
            else if (c is '-' or '+' && sign == ' ') sign = c;
            else if (c == ')' && !closed) closed = true;
            else if (!char.IsWhiteSpace(c)) break;
        }
        // A sign still here is a second one.
        if (opened != closed || opened && sign != ' ' || start >= end || text[start] is '-' or '+') return null;
        return (opened || sign == '-' ? "-" : "") + WithNumberSeparators(text[start..end]);
    }

    /// <summary>
    /// The text up to its first NUL, which is all VB6 reads of one as a number, a date or a Boolean (measured, #8231). A
    /// fixed-length String that is part filled has them after its text.
    /// </summary>
    private static string UntilNul(string text)
    {
        var end = text.IndexOf('\0');
        return end < 0 ? text : text[..end];
    }

    /// <summary>
    /// Drops the thousands separators between the first digit and an exponent, and writes the decimal one as the settings' numbers have
    /// it. The settings hold a pair for numbers and a pair for money, and VB6 reads either, with a currency symbol or without: measured
    /// under fr-CH, whose money has a point where its numbers have a comma, and de-AT, whose money has a point for thousands. A
    /// character that's in both pairs with two meanings keeps the number's, so "£1,234" is 1.234 where only money has it for
    /// thousands (measured, #8231). .NET's own reading of a symbol gives money's meaning instead.
    /// </summary>
    private static string WithNumberSeparators(string number)
    {
        var format = VbLocale.Current.NumberFormat;
        var point = format.NumberDecimalSeparator;
        var firstDigit = number.AsSpan().IndexOfAnyInRange('0', '9');
        if (firstDigit < 0) return number;
        var exponent = number.AsSpan(firstDigit).IndexOfAny("eEdD");
        var end = exponent < 0 ? number.Length : firstDigit + exponent;
        var rest = WithoutSeparator(number[(firstDigit + 1)..end], format.NumberGroupSeparator);
        // A custom separator may be longer than a character: one that's part of another isn't one here.
        var (thousands, moneyThousands) = (format.NumberGroupSeparator, format.CurrencyGroupSeparator);
        if (moneyThousands != thousands && !point.Contains(moneyThousands, StringComparison.Ordinal))
            rest = WithoutSeparator(rest, moneyThousands);
        number = number[..(firstDigit + 1)] + rest + number[end..];
        var moneyPoint = format.CurrencyDecimalSeparator;
        return moneyPoint.Length == 0 || point.Contains(moneyPoint, StringComparison.Ordinal) || moneyPoint == thousands
            ? number : number.Replace(moneyPoint, point, StringComparison.Ordinal);
    }

    // Where the separator is a no-break space, an ordinary one is read as it too, but no tab or line break (measured, #8231).
    private static string WithoutSeparator(string text, string separator)
    {
        if (separator.Length == 0) return text;
        if (separator.Length > 1 || !char.IsWhiteSpace(separator[0]))
            return text.Replace(separator, "", StringComparison.Ordinal);
        if (text.AsSpan().IndexOfAny(' ', '\u00A0', separator[0]) < 0)
            return text;
        var kept = new System.Text.StringBuilder(text.Length);
        foreach (var c in text)
            if (c is not (' ' or '\u00A0') && c != separator[0]) kept.Append(c);
        return kept.ToString();
    }

    /// <summary>Reads text as CDbl does, hexadecimal and octal apart. A number too large for a Double reads as Infinity.</summary>
    private static bool TryReadNumber(string text, out double number)
    {
        number = 0;
        // D marks an exponent as E does: "1D3" is 1000. Only once the symbol has gone, since some have a D of their own.
        return NumberInText(text) is { } digits
            && double.TryParse(digits.Replace('d', 'e').Replace('D', 'E'), NumberStyle, VbLocale.Current, out number);
    }

    /// <summary>
    /// A number .NET parsed from <paramref name="text"/>, or the error VB6 raises for it. .NET reads "NaN",
    /// "Infinity" and "-Infinity" as numbers; VB6 has neither, and CDbl of each is 13 (measured). Digits too large
    /// for a Double are Infinity to .NET as well, and that one is Overflow: CDbl("1E+400") is 6 (measured).
    /// </summary>
    private static double Finite(double parsed, string text)
    {
        if (double.IsNaN(parsed))
            throw new VBRunTimeException(VBStandardError.TypeMismatch);
        if (double.IsInfinity(parsed))
            throw new VBRunTimeException(text.AsSpan().ContainsAnyInRange('0', '9')
                ? VBStandardError.Overflow
                : VBStandardError.TypeMismatch);
        return parsed;
    }

    internal static Vb6Value CBool(Vb6Value v)
    {
        if (v.Type == VT.Error) return new Vb6Value((ushort)v.Value! != 0);
        if (v.IsNull) throw InvalidUseOfNull();
        // An object, a control, an in-box object or Nothing, as for every other conversion. CBool was the one that never
        // asked, so each fell through ToNum to a trappable 13 (#847's review).
        v = RefuseNonScalar(v);
        if (v.Value is bool b) return new Vb6Value(b);
        // Measured: CBool(Empty) is False, as Empty is 0 to CLng and CDbl. `Enabled = Empty` takes this path.
        if (v.Type == VT.EmptyVariant) return new Vb6Value(false);
        if (v.Type == VT.String)
        {
            var s = UntilNul(AsStr(v)).Trim();
            if (bool.TryParse(s, out var bb)) return new Vb6Value(bb);
            // Otherwise the number CDbl reads, by the same parse and in the same locale (measured): "NaN" and
            // "Infinity" are 13, where `Enabled = "NaN"` used to be True; "1E+400" is 6; and "&H10" is True, which
            // this used to refuse.
            return new Vb6Value(ToNum(v) != 0);
        }
        return new Vb6Value(ToNum(v) != 0);
    }

    internal static Vb6Value CDate(Vb6Value v)
    {
        if (v.Type == VT.Error) throw new VBRunTimeException(VBStandardError.TypeMismatch);
        if (v.IsNull) throw InvalidUseOfNull();
        if (v.Value is VbDate) return v;
        if (v.Type == VT.String)
            // In the program's locale: `CDate("1/2/2003")` is 1 February under en-GB, and CDate(CStr(d)) is d (#777). A
            // serial is read too: `CDate("36526")` is 1 January 2000 (#967).
            return StringToDate(AsStr(v), null);
        // A serial outside the Date range, strictly between -657435 and 2958466, is a trappable error: Overflow (6) for a typed
        // number, and Type mismatch (13) for one in a Variant, as a store into a Date gives it (measured). Inside it the serial is
        // kept exactly, a fraction of a second included (measured, #783).
        var serial = ToNum(v);
        return VbDate.InRange(serial)
            ? new Vb6Value(new VbDate(serial))
            : throw new VBRunTimeException(v.HeldAsVariant ? VBStandardError.TypeMismatch : VBStandardError.Overflow);
    }

    // VB6 Hex/Oct: the WIDTH follows the operand's type (verified vs vb6.exe) — Byte/Integer -> 16-bit,
    // Long (or a larger value) -> 32-bit — and negatives are the two's-complement pattern at that width.
    private static string RadixStr(Vb6Value v, int radix)
    {
        if (v.Type == VT.Byte || v.Type == VT.Integer)
            return Width16((short)AsInt(v), radix);
        if (v.Type == VT.LongLong)
            return radix == 16 ? unchecked((ulong)(long)v.Value!).ToString("X") : Convert.ToString((long)v.Value!, 8);
        long l = (long)Math.Round(AsDouble(v), MidpointRounding.ToEven);
        if (v.Type != VT.Long && l >= short.MinValue && l <= short.MaxValue)
            return Width16((short)l, radix);
        uint u32 = (uint)(int)l;
        return radix == 16 ? u32.ToString("X") : Convert.ToString(u32, 8);
    }

    private static string Width16(short s, int radix)
    {
        ushort u = (ushort)s;
        return radix == 16 ? u.ToString("X") : Convert.ToString(u, 8);
    }
}
