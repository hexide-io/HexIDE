using System;
using System.Numerics;
using System.Globalization;
using Antlr4.Runtime;
using VT = HexIDE.Runtime.Interpreter.Vb6Value.ValueType;

namespace HexIDE.Runtime.Interpreter;

/// <summary>
/// The single home for VB6 numeric semantics: the per-operator arithmetic result-type tables, checked narrowing
/// (out-of-range -> Overflow, Err 6), and the integer <c>\</c>/<c>Mod</c> operators (operands banker's-rounded to an
/// integer first; divide-by-zero -> Err 11). The rules here were verified against real <c>vb6.exe</c>; LongLong uses Excel x64 (#4302).
/// </summary>
public static class VbNumeric
{
    // Oracle: "Numeric type pairs — five arithmetic tables" (2026-09-03).
    // Rows/columns: Byte, Integer, Long, Single, Double, Currency, Decimal, LongLong (#4302).
    // B/I/L/S/F/C/D/Q are those result types. + and - share AddTypes; backslash and Mod share IntegerTypes.
    private static readonly string[] AddTypes =
    [
        "BILSFCDQ", // Byte
        "IILSFCDQ", // Integer
        "LLLFFCDQ", // Long
        "SSFSFCDF", // Single
        "FFFFFCDF", // Double
        "CCCCCCDC", // Currency
        "DDDDDDDD", // Decimal
        "QQQFFCDQ", // LongLong (#4302)
    ];
    private static readonly string[] MultiplyTypes =
    [
        "BILSFCDQ", // Byte
        "IILSFCDQ", // Integer
        "LLLFFCDQ", // Long
        "SSFSFFDF", // Single
        "FFFFFFDF", // Double
        "CCCFFCDC", // Currency
        "DDDDDDDD", // Decimal
        "QQQFFCDQ", // LongLong (#4302)
    ];
    private static readonly string[] DivideTypes =
    [
        "FFFSFFDF", // Byte
        "FFFSFFDF", // Integer
        "FFFFFFDF", // Long
        "SSFSFFDF", // Single
        "FFFFFFDF", // Double
        "FFFFFFDF", // Currency
        "DDDDDDDD", // Decimal
        "FFFFFFDF", // LongLong (#4302, review measurements PR #4383)
    ];
    private static readonly string[] IntegerTypes =
    [
        "BILLLLLQ", // Byte
        "IILLLLLQ", // Integer
        "LLLLLLLQ", // Long
        "LLLLLLLQ", // Single
        "LLLLLLLQ", // Double
        "LLLLLLLQ", // Currency
        "LLLLLLLQ", // Decimal
        "QQQQQQQQ", // LongLong (#4302)
    ];
    // The fifth table, ^, is uniformly Double and is encoded directly in Power.

    private static VT ResultType(string[] table, int left, int right) =>
        CoreType("BILSFCDQ".IndexOf(table[left][right]));

    // The tables' row and column index; not a promotion ladder. Boolean and Empty index as Integer. Date has no
    // index: Add/Sub special-case it (Date+n -> Date, Date-Date -> Double), and * / \ Mod ^ coerce a Date operand
    // to its Double serial through the fallback path. Also used by the unary and comparison helpers.
    private static int CoreRank(VT t)
    {
        if (t == VT.Byte) return 0;
        if (t == VT.Integer || t == VT.Boolean || t == VT.EmptyVariant) return 1;
        if (t == VT.Long) return 2;
        if (t == VT.Single) return 3;
        if (t == VT.Double) return 4;
        if (t == VT.Currency) return 5;
        if (t == VT.Decimal) return 6;
        if (t == VT.LongLong) return 7;
        return -1;   // Date/String/... : off the ladder
    }

    private static VT CoreType(int rank) => rank switch
    {
        0 => VT.Byte,
        1 => VT.Integer,
        2 => VT.Long,
        3 => VT.Single,
        4 => VT.Double,
        5 => VT.Currency,
        6 => VT.Decimal,
        _ => VT.LongLong
    };

    /// <summary>
    /// A String operand, read as VB6 reads it: as the Double <c>CDbl</c> would make of it, or Type mismatch (#1047). Measured
    /// across every operator and partner, native, p-code and the IDE: <c>"6" * 2</c> is 12, and the String takes a Double's
    /// place in the result table, so <c>"6" + CCur(2)</c> is Currency, <c>"6" * CDec(2)</c> Decimal, and <c>"7" \ "2"</c> Long.
    /// </summary>
    private static Vb6Value ReadString(Vb6Value v, ParserRuleContext? ctx)
    {
        v = v.AsNumberText();
        if (v.Type != VT.String)
            return v;
        try
        {
            return new Vb6Value(VB6BuiltIns.ToNum(v));
        }
        catch (VBRunTimeException e) when (ctx is not null)
        {
            throw new VBRunTimeException(ctx, e.Error);
        }
    }

    /// <summary>
    /// The Boolean a String operand of <c>\</c>, <c>Mod</c> or a bitwise operator stands for, where <c>7 \ "True"</c> is the
    /// Integer -7. Only "True" and "False", in any case and with no spaces, or #TRUE# and #FALSE# as CBool reads them (#8742), and only where either operand is a Variant's: with both
    /// typed it's 13, as it always is for the arithmetic operators (measured, #8138).
    /// </summary>
    internal static bool TryTruthWord(Vb6Value v, bool besideVariant, out bool truth)
    {
        truth = false;
        if (!besideVariant || v.Type != VT.String || v.IsOddByteString)
            return false;
        var word = (string)v.Value!;
        truth = word is "#TRUE#" || word.Equals("True", StringComparison.OrdinalIgnoreCase);
        return truth || word is "#FALSE#" || word.Equals("False", StringComparison.OrdinalIgnoreCase);
    }

    private static Vb6Value ReadWholeString(Vb6Value v, bool besideVariant, ParserRuleContext? ctx) =>
        TryTruthWord(v, besideVariant, out var truth) ? new Vb6Value(truth) : ReadString(v, ctx);

    /// <summary>
    /// What an operator does with its other operand when one is Null (measured, #8138): VB6 converts it first, so
    /// <c>Null * "abc"</c> is 13 and <c>Null \ 1E+10</c> is 6, and only then is the result Null. <c>+</c> leaves a String as it is.
    /// </summary>
    internal static void CheckBesideNull(Vb6Value other, char op, ParserRuleContext? ctx)
    {
        if (other.IsNull)
            return;
        if (other.Type == VT.Error || other.Value is VBArray)
            throw new VBRunTimeException(ctx, VBStandardError.TypeMismatch);
        // An object, or a VBA7 LongLong, wasn't measured here.
        if (other.Type == VT.LongLong || other.Type != VT.String && other.Type != VT.Date && CoreRank(other.Type) < 0)
            return;
        if (op == '\\')
            RoundToLong(ReadWholeString(other, besideVariant: true, ctx), ctx);
        else if (op != '+')
            ReadString(other, ctx);
    }

    // ===== + - * =====

    public static Vb6Value Add(Vb6Value l, Vb6Value r, ParserRuleContext? ctx)
    {
        // With + alone, and neither a Variant's, text beside a Date is read as CDate reads it, whichever side it's on:
        // d + "12:30" adds the time, and "1.5" + d is 01:05 later, not a day and a half (measured, #8750).
        if (!HeldByVariant(l, r))
        {
            if (l.Type == VT.Date && r.Type == VT.String)
                r = CoerceOnStore(r, VT.Date, ctx);
            else if (l.Type == VT.String && r.Type == VT.Date)
                l = CoerceOnStore(l, VT.Date, ctx);
        }
        l = ReadString(l, ctx);
        r = ReadString(r, ctx);
        if (DateArithmetic(l, r))
        {
            // Date + anything -> Date (adds serial days), or a Double past the Date range where either is a Variant's (measured, #8138).
            return TypedIfBoth(FromSerial(DateSum(l, r, '+'), ctx, l.HeldAsVariant || r.HeldAsVariant), l, r);
        }
        return Arith(l, r, ctx, '+');
    }

    private static double DateSum(Vb6Value l, Vb6Value r, char op)
    {
        double a = SerialOf(l), b = SerialOf(r);
        return (l.HasFixedType && r.HasFixedType ? Exact(l, a, r, b, op) : null) ?? (op == '+' ? a + b : a - b);
    }

    public static Vb6Value Sub(Vb6Value l, Vb6Value r, ParserRuleContext? ctx)
    {
        l = ReadString(l, ctx);
        r = ReadString(r, ctx);
        bool dates = DateArithmetic(l, r), ld = dates && l.Type == VT.Date, rd = dates && r.Type == VT.Date;
        if (ld && rd)
            return new Vb6Value(SerialOf(l) - SerialOf(r));      // Date - Date -> Double (day difference)
        if (ld || rd)
            return TypedIfBoth(FromSerial(DateSum(l, r, '-'), ctx, l.HeldAsVariant || r.HeldAsVariant), l, r);   // Date - n (or n - Date) -> Date
        return Arith(l, r, ctx, '-');
    }

    // A Date with a number, Empty or another Date. Beside a Decimal it's a number like any other, and the result a Decimal
    // (measured, #8138). Beside an Error value or an array it's 13, which Arith raises.
    private static bool DateArithmetic(Vb6Value l, Vb6Value r) =>
        (l.Type == VT.Date || r.Type == VT.Date) && l.Type != VT.Decimal && r.Type != VT.Decimal && TryToDouble(l, out _) && TryToDouble(r, out _);

    public static Vb6Value Mul(Vb6Value l, Vb6Value r, ParserRuleContext? ctx) =>
        Arith(ReadString(l, ctx), ReadString(r, ctx), ctx, '*');

    // A Date's and a Currency's arithmetic is typed where both operands are, as every other type's is: (dt + 0) compared with a
    // Single is a typed Date compared with one (#7912, measured).
    private static Vb6Value TypedIfBoth(Vb6Value result, Vb6Value l, Vb6Value r) =>
        l.HasFixedType && r.HasFixedType ? result.AsFixedType() : result;

    private static Vb6Value Arith(Vb6Value l, Vb6Value r, ParserRuleContext? ctx, char op)
    {
        // Empty beside a Byte is a Byte 0 here, so the result is a Byte. With \, Mod and the bitwise operators it's an Integer
        // (measured, #8138).
        if (l.Type == VT.EmptyVariant && r.Type == VT.Byte) l = new Vb6Value((byte)0);
        if (r.Type == VT.EmptyVariant && l.Type == VT.Byte) r = new Vb6Value((byte)0);
        if (l.Type == VT.Decimal && r.Type == VT.Date) r = Vb6Value.NewDecimal(ToDecimal(r, ctx));
        if (r.Type == VT.Decimal && l.Type == VT.Date) l = Vb6Value.NewDecimal(ToDecimal(l, ctx));
        int lr = CoreRank(l.Type), rr = CoreRank(r.Type);
        if (lr < 0 || rr < 0)
        {
            // A Date operand in * (or a stray off-ladder type) coerces to its Double serial.
            if (!TryToDouble(l, out var da) || !TryToDouble(r, out var db))
                throw new VBRunTimeException(ctx, VBStandardError.TypeMismatch);
            return new Vb6Value(op == '+' ? da + db : op == '-' ? da - db : Exact(l, da, r, db, '*') ?? da * db);
        }

        var rt = ResultType(op == '*' ? MultiplyTypes : AddTypes, lr, rr);
        if (rt == VT.Currency || rt == VT.Decimal)
        {
            // In + and -, a Single or Double beside a Currency becomes a Currency first, by its exact binary value, and
            // the sum is taken in Currency: 2@ + 0.00005 is 2.0001, where a sum taken in Double would round to 2, and
            // 1@ + 0.00005! is 1 where 1@ + 0.00005 is 1.0001 (measured, #966, #230). The * table makes a Currency times
            // a Single or Double a Double, so * never reaches here with one.
            decimal res;
            try
            {
                decimal a = rt == VT.Currency ? CurrencyOperand(l, ctx) : ToDecimal(l, ctx);
                decimal b = rt == VT.Currency ? CurrencyOperand(r, ctx) : ToDecimal(r, ctx);
                res = op == '+' ? a + b : op == '-' ? a - b : a * b;
            }
            catch (OverflowException) { throw new VBRunTimeException(ctx, VBStandardError.Overflow); }
            return rt == VT.Currency ? TypedIfBoth(MakeCurrency(res, ctx), l, r) : Vb6Value.NewDecimal(res);
        }
        if (rt == VT.Single || rt == VT.Double)
        {
            double a = ToDouble(l), b = ToDouble(r);
            var product = op == '*' && rt == VT.Double ? Exact(l, a, r, b, '*') : null;
            return NarrowDouble(product ?? (op == '+' ? a + b : op == '-' ? a - b : a * b), rt, ctx, l.HasFixedType && r.HasFixedType);
        }

        if (rt == VT.LongLong)
        {
            BigInteger a = ToLong(l), b = ToLong(r);
            var result = op == '+' ? a + b : op == '-' ? a - b : a * b;
            if (result < long.MinValue || result > long.MaxValue)
            {
                if (l.HasFixedType && r.HasFixedType)
                    throw new VBRunTimeException(ctx, VBStandardError.Overflow);
                return new Vb6Value((double)result);
            }
            var value = Vb6Value.NewLongLong((long)result);
            return l.HasFixedType && r.HasFixedType ? value.AsFixedType() : value;
        }
        long la = ToLong(l), lb = ToLong(r);
        return NarrowLong(op == '+' ? la + lb : op == '-' ? la - lb : la * lb, rt, ctx, l.HasFixedType && r.HasFixedType);
    }

    // ===== / (real division) =====

    public static Vb6Value RealDivide(Vb6Value l, Vb6Value r, ParserRuleContext? ctx)
    {
        // One zero over zero isn't Overflow: a Date's, or a String's, over Empty (measured, #8138).
        var overEmpty = r.Type == VT.EmptyVariant && l.Type is var from && (from == VT.Date || from == VT.String);
        l = ReadString(l, ctx);
        r = ReadString(r, ctx);
        if (!TryToDouble(l, out var a) || !TryToDouble(r, out var b))
            throw new VBRunTimeException(ctx, VBStandardError.TypeMismatch);
        // Zero over zero is Overflow, and anything else over zero is Division by zero. A Decimal operand on either side
        // makes it Decimal's division, which says Division by zero for both (measured, #234: every core type, Boolean,
        // Empty, String and mixed operands, native, p-code and the IDE alike).
        if (b == 0.0)
            throw new VBRunTimeException(ctx, a == 0.0 && l.Type != VT.Decimal && r.Type != VT.Decimal && !overEmpty
                ? VBStandardError.Overflow
                : VBStandardError.DivisionByZero);
        int lr = CoreRank(l.Type), rr = CoreRank(r.Type);
        var rt = lr >= 0 && rr >= 0 ? ResultType(DivideTypes, lr, rr)
            : l.Type == VT.Decimal || r.Type == VT.Decimal ? VT.Decimal : VT.Double;   // a Date beside a Decimal (measured, #8138)
        if (rt == VT.Decimal)
        {
            try { return Vb6Value.NewDecimal(ToDecimal(l, ctx) / ToDecimal(r, ctx)); }
            catch (DivideByZeroException) { throw new VBRunTimeException(ctx, VBStandardError.DivisionByZero); }
            catch (OverflowException) { throw new VBRunTimeException(ctx, VBStandardError.Overflow); }
        }
        // Through NarrowDouble on BOTH paths. The Single path always went through it; the Double path did
        // not, so `1E+308 / 0.0001` handed back an infinity instead of the Overflow vb6.exe raises.
        double res = rt == VT.Double && TakesExactCurrency(l, r) ? Exact(l, a, r, b, '/') ?? a / b : a / b;
        return NarrowDouble(res, rt, ctx, l.HasFixedType && r.HasFixedType);
    }

    // Beside a Currency, / takes the exact amount and rounds once: 5 / CCur(1.1) is 4.54545454545455, where the Double nearest 1.1 gives a
    // quotient one step lower. With a Variant on either side, a whole number, a Boolean, a Single or another Currency divides the Doubles:
    // 256 / CCur(1.2345) ends in 298, and with the two in Variants in 299. Measured to the last bit in 1,908 quotients, p-code (#8138).
    // A product that is a Double is exact in either case, and a typed Date's sum with a Currency.
    private static bool TakesExactCurrency(Vb6Value l, Vb6Value r) =>
        (l.Type == VT.Currency || r.Type == VT.Currency)
        && (l.HasFixedType && r.HasFixedType || IsReadAsDouble(l.Type) || IsReadAsDouble(r.Type));

    private static bool IsReadAsDouble(VT type) => type == VT.Double || type == VT.String || type == VT.Date;

    // What an operand holds as a fraction without rounding: a Currency's ten-thousandths, or the Double's own bits.
    private static (BigInteger Over, BigInteger Under)? Fraction(Vb6Value v, double number)
    {
        if (v.Type == VT.Currency)
            return (new BigInteger((decimal)v.Value! * 10000m), 10000);
        if (!double.IsFinite(number))
            return null;
        var bits = BitConverter.DoubleToInt64Bits(number);
        var exponent = (int)(bits >> 52 & 0x7FF);
        BigInteger mantissa = (bits & (1L << 52) - 1) | (exponent == 0 ? 0 : 1L << 52);
        if (bits < 0) mantissa = -mantissa;
        exponent = Math.Max(exponent, 1) - 1075;
        return exponent >= 0 ? (mantissa << exponent, BigInteger.One) : (mantissa, BigInteger.One << -exponent);
    }

    // The Double nearest to the exact result beside a Currency, or null where there is no Currency, or no ordinary Double.
    private static double? Exact(Vb6Value l, double left, Vb6Value r, double right, char op)
    {
        if (l.Type != VT.Currency && r.Type != VT.Currency || Fraction(l, left) is not { } a || Fraction(r, right) is not { } b) return null;
        var (over, under) = op switch
        {
            '/' => (a.Over * b.Under, a.Under * b.Over),
            '*' => (a.Over * b.Over, a.Under * b.Under),
            '+' => (a.Over * b.Under + b.Over * a.Under, a.Under * b.Under),
            _ => (a.Over * b.Under - b.Over * a.Under, a.Under * b.Under),
        };
        if (under.IsZero) return null;
        if (over.IsZero) return 0;
        var negative = over.Sign * under.Sign < 0;
        (over, under) = (BigInteger.Abs(over), BigInteger.Abs(under));
        // 62 or 63 digits of the quotient, the last set where anything is left over, so that the one rounding is the conversion's.
        var shift = 62 - (int)(over.GetBitLength() - under.GetBitLength());
        var (digits, rest) = shift >= 0 ? BigInteger.DivRem(over << shift, under) : BigInteger.DivRem(over, under << -shift);
        var result = Math.ScaleB((double)((ulong)digits | (rest.IsZero ? 0UL : 1UL)), -shift);
        return !double.IsNormal(result) ? null : negative ? -result : result;
    }

    // ===== \ (integer division) and Mod =====

    public static Vb6Value IntDivide(Vb6Value l, Vb6Value r, ParserRuleContext? ctx)
    {
        // -1 \ -1 is 1 and 0 \ -1 is 0: as Booleans, what the left side was.
        if (IsBooleanOverText(l, r, ctx))
            return l;
        var (a, b) = WholeOperands(ref l, ref r, ctx);
        if (b == 0)
            throw new VBRunTimeException(ctx, VBStandardError.DivisionByZero);
        CheckLongLongDivision(l, r, a, b, ctx);
        // C# / truncates toward zero, as VB6 \. An Integer -32768 \ -1 widens to a Long in a Variant, and is 6 with both typed.
        // A Long doesn't widen: the smallest one over -1 is 6 in a Variant too.
        var type = IntResultType(l.Type, r.Type);
        return NarrowLong(a / b, type, ctx, type == VT.Long || type == VT.LongLong || !HeldByVariant(l, r));
    }

    public static Vb6Value Modulo(Vb6Value l, Vb6Value r, ParserRuleContext? ctx)
    {
        if (IsBooleanOverText(l, r, ctx))
            return new Vb6Value(false).AsFixedType();
        bool wide = l.Type == VT.LongLong || r.Type == VT.LongLong;
        var (a, b) = WholeOperands(ref l, ref r, ctx);
        if (b == 0)
            throw new VBRunTimeException(ctx, VBStandardError.DivisionByZero);
        CheckLongLongDivision(l, r, a, b, ctx);
        var type = IntResultType(l.Type, r.Type);
        bool typed = !HeldByVariant(l, r);
        // Between typed operands p-code raises where the quotient would overflow, though the remainder is 0: the smallest
        // Long or Integer Mod -1 is 6. A Variant on either side gives the 0.
        if (!wide && typed && b == -1 && a == (type == VT.Integer ? short.MinValue : int.MinValue))
            throw new VBRunTimeException(ctx, VBStandardError.Overflow);
        return NarrowLong(a % b, type, ctx, wide || typed);   // C# % sign follows dividend, as VB6 Mod
    }

    // Not HasFixedType: a computed Double has no mark, and its quotient is as typed as a variable's.
    private static bool HeldByVariant(Vb6Value l, Vb6Value r) => l.HeldAsVariant || r.HeldAsVariant;

    // Both operands as whole numbers. The left one is converted, range and all, before the right one is read, so
    // 1E+10 \ "x" is 6 (measured, #8138).
    private static (long Left, long Right) WholeOperands(ref Vb6Value l, ref Vb6Value r, ParserRuleContext? ctx)
    {
        bool variant = l.HeldAsVariant || r.HeldAsVariant, wide = l.Type == VT.LongLong || r.Type == VT.LongLong;
        Vb6Value Read(Vb6Value v) => ReadWholeString(v, variant, ctx) is var read && v.HeldAsVariant ? read.AsVariant() : read;
        l = Read(l);
        var left = wide ? RoundLongLongOperand(l, ctx) : RoundToLong(l, ctx);
        r = Read(r);
        return (left, wide ? RoundLongLongOperand(r, ctx) : RoundToLong(r, ctx));
    }

    private static void CheckLongLongDivision(Vb6Value l, Vb6Value r, long a, long b, ParserRuleContext? ctx)
    {
        if ((l.Type == VT.LongLong || r.Type == VT.LongLong) && a == long.MinValue && b == -1)
            throw new VBRunTimeException(ctx, VBStandardError.Overflow);
    }

    // A Boolean divided by a String, with \ or Mod, is the one shape where VB6 does not read the String as a Double. It
    // reads it as a Boolean, and the result is one: `True \ "7"` is True, `True Mod "7"` False, and "0" is a zero divisor
    // where "0.4" is not. With a Variant on either side it's a Long, as `"6" \ True` is (measured, native and p-code, #8743).
    private static bool IsBooleanOverText(Vb6Value l, Vb6Value r, ParserRuleContext? ctx)
    {
        if (l.Type != VT.Boolean || r.Type != VT.String || HeldByVariant(l, r))
            return false;
        r.RefuseOddBytes("Arithmetic");
        bool divisor;
        try
        {
            divisor = VB6BuiltIns.CBool(r).Value is true;
        }
        catch (VBRunTimeException e) when (ctx is not null)
        {
            throw new VBRunTimeException(ctx, e.Error);
        }
        return divisor ? true : throw new VBRunTimeException(ctx, VBStandardError.DivisionByZero);
    }

    // ===== ^ and unary minus =====

    public static Vb6Value Power(Vb6Value l, Vb6Value r, ParserRuleContext? ctx)
    {
        l = ReadString(l, ctx);
        r = ReadString(r, ctx);
        if (!TryToDouble(l, out var a) || !TryToDouble(r, out var b))
            throw new VBRunTimeException(ctx, VBStandardError.TypeMismatch);
        // `^` distinguishes a DOMAIN error from an overflow, and the two get different numbers (measured):
        // 0 to a negative power is Err 5, not the Err 6 its infinite result would otherwise suggest, and a
        // negative base to a fractional power — .NET's NaN — is Err 5 as well. Only a genuine magnitude
        // overflow (1E+308 ^ 2) is Err 6. NarrowDouble maps NaN → 5 and Infinity → 6, so the one case it
        // cannot infer is 0 ^ negative, whose result is infinite but whose cause is not magnitude.
        if (a == 0 && b < 0)
            throw new VBRunTimeException(ctx, VBStandardError.InvalidProcedureCall);
        return NarrowDouble(Math.Pow(a, b), VT.Double, ctx, fixedType: false);   // ^ is always Double
    }

    public static Vb6Value Negate(Vb6Value v, ParserRuleContext? ctx)
    {
        v = ReadString(v, ctx);
        int rank = CoreRank(v.Type);
        if (rank < 0)
        {
            if (!TryToDouble(v, out var d))
                throw new VBRunTimeException(ctx, VBStandardError.TypeMismatch);
            // A Date's negative is a Date, typed where the Date is (#7912, measured).
            return v.Type != VT.Date ? new Vb6Value(-d) : TypedIfBoth(FromSerial(-d, ctx, v.HeldAsVariant), v, v);
        }
        if (v.Type == VT.Currency)
            return MakeCurrency(-ToDecimal(v, ctx), ctx);   // -1@ remains Currency (#1073)
        if (v.Type == VT.Decimal)
            return Vb6Value.NewDecimal(-ToDecimal(v, ctx));   // every digit kept (#7972)
        if (v.Value is (byte)0 && v.HeldAsVariant)
            return v;                                         // a Variant's Byte 0 is a Byte 0 still (measured, #8138)
        var rt = rank <= 1 ? VT.Integer : CoreType(rank);   // Byte/Boolean negate into Integer
        if (rt == VT.LongLong)
        {
            var integral = ToLong(v);
            if (integral == long.MinValue)
                throw new VBRunTimeException(ctx, VBStandardError.Overflow);
            return Vb6Value.NewLongLong(-integral);
        }
        if (rt == VT.Integer || rt == VT.Long)
            return NarrowLong(-ToLong(v), rt, ctx, v.HasFixedType);
        return NarrowDouble(-ToDouble(v), rt, ctx, fixedType: rt == VT.Single);
    }

    // ===== narrowing (coercion-on-store, conversions) =====

    /// <summary>Coerce a value to <paramref name="target"/>: widening is lossless; narrowing rounds half-to-even
    /// and range-checks (out of range -> Overflow). A non-core-numeric target is left unchanged (a later phase).</summary>
    public static Vb6Value Narrow(Vb6Value v, VT target, ParserRuleContext? ctx)
    {
        v = v.AsNumberText();
        if (v.Type == VT.AutomationUnsignedLong)
            return ConvertAutomationUnsignedLong(v, target);
        if (v.Type == target)
            return v;
        // True is -1 in every other numeric type, and in a Byte it's 255, its bits, where a -1 is Overflow (measured, SP6).
        if (target == VT.Byte && v.Value is true)
            return NarrowLong(byte.MaxValue, target, ctx);
        if (target == VT.LongLong)
            return ToLongLong(v, ctx);
        if (target == VT.Byte && v.Value is bool truth)
            return new Vb6Value((byte)(truth ? 255 : 0)).AsFixedType();   // True's bits, and not 6 (measured, #8138)
        if (target == VT.Byte || target == VT.Integer || target == VT.Long)
        {
            long r = v.Type == VT.LongLong ? (long)v.Value! : (long)Math.Round(ToDouble(v), MidpointRounding.ToEven);
            return NarrowLong(r, target, ctx);
        }
        if (target == VT.Single)
            return NarrowDouble(ToDouble(v), VT.Single, ctx, fixedType: true);
        if (target == VT.Double)
            return new Vb6Value(ToDouble(v));
        if (target == VT.Currency)
            return v.Type == VT.Double
                ? CurrencyFromDouble((double)v.Value!, ctx)
                // #4017 measures Decimal conversions, not Single-to-Currency: keep that host conversion, with #434's
                // overflow (CCur(1E+30) is error 6) for a Single too.
                : MakeCurrency(v.Value is float f ? HostDecimal(f, ctx) : ToDecimal(v, ctx), ctx);
        if (target == VT.Decimal)
            return Vb6Value.NewDecimal(ToDecimal(v, ctx));
        if (target == VT.Date)
            return FromSerial(ToDouble(v), ctx);
        return v;
    }

    /// <summary>
    /// Coerce a value on its way into a <b>declared</b> variable, which is what makes `Dim l As Long` mean
    /// anything after the Dim line. VB6 stores the declared type, not the assigned value's — so `l = 3` holds
    /// a Long 3 and `TypeName(l)` is "Long", where a Variant would hold an Integer.
    ///
    /// <para>
    /// Every rule here is vb6.exe output (see <i>Coercion-on-store</i> in docs/vb6-fidelity-oracle/verified-findings.md):
    /// String takes anything (`5` → "5", `True` → "True"); Boolean is CBool (any non-zero is True, "banana"
    /// is Err 13); a numeric target parses a String and raises Err 13 on garbage, rounds half-to-even
    /// (`12.5` → 12, `12.6` → 13) and range-checks (`Dim b As Byte : b = 300` is Err 6); Empty is 0 or "";
    /// and <b>Null into any declared variable is Err 94</b>, including a String one.
    /// </para>
    ///
    /// <para>
    /// A Variant target never gets here — the caller only calls this for slots that recorded a declared
    /// scalar type, which is the whole distinction VB6 draws and HexIDE previously could not.
    /// </para>
    /// </summary>
    public static Vb6Value CoerceOnStore(Vb6Value v, VT target, ParserRuleContext? ctx) =>
        CoerceOnStore(v, target, ctx, allowAutomationUnsignedLong: true);

    internal static Vb6Value CoerceOnDeclaredStore(Vb6Value v, VT target, ParserRuleContext? ctx) =>
        CoerceOnStore(v, target, ctx, allowAutomationUnsignedLong: true);

    // A late-bound CommonDialog Color write retains its unmeasured UInt refusal, including default members (#4513).
    internal static Vb6Value CoerceOnStore(Vb6Value v, VT target, ParserRuleContext? ctx, bool allowAutomationUnsignedLong)
    {
        if (v.IsOddByteString && target == VT.String)
            return v;
        v = v.AsNumberText();
        // An Error value fails a typed store even where an explicit conversion takes its number, and so does an argument left out (#7827, #7995).
        if (v.Type == VT.Error)
            throw new VBRunTimeException(ctx, VBStandardError.TypeMismatch);
        // An array is no number either. It used to become 0 (#8913).
        if (v.Type.IsArray && target != VT.String && !target.IsArray)
            throw new VBRunTimeException(ctx, VBStandardError.TypeMismatch);
        if (v.Type == VT.AutomationUnsignedLong)
        {
            if (!allowAutomationUnsignedLong) throw UnmeasuredAutomationAssignment();
            // Only the Integer store is measured (at 255), not CInt; overflow remains refused (#4513).
            if (target == VT.Integer && (uint)v.Value! <= short.MaxValue)
                return new Vb6Value((int)(uint)v.Value!);
            return ConvertAutomationUnsignedLong(v, target);
        }
        if (v.Type == target)
            return v;
        // A declared scalar slot takes an object's default member (ObjectAsValue).
        v = ObjectAsValue.Scalar(v, ctx);
        if (!allowAutomationUnsignedLong && v.Type == VT.AutomationUnsignedLong)
            throw UnmeasuredAutomationAssignment();
        if (v.Type == target)
            return v;
        // Before every branch, including String: `Dim s As String : s = Null` is Err 94, not "".
        if (v.IsNull)
            throw new VBRunTimeException(ctx, VBStandardError.InvalidUseOfNull);
        if (target == VT.String)
        {
            if (v.Value is VBArray { ElementType: var element } && element == VT.Byte)
                return Vb6Value.BytesAsText(v);
            return new Vb6Value(VbDisplay.ToText(v));
        }
        if (v.Value is VBArray)   // This stored 0 (measured, #8138).
            throw new VBRunTimeException(ctx, VBStandardError.TypeMismatch);
        if (target == VT.Boolean)
            return VB6BuiltIns.CBool(v);
        // A String into a Date is read as CDate reads it, a date first and then a serial (measured, #967). ToNum read the
        // serial alone, so `d = "1/2/2003"` was 13, and `d = "1,5"` the 15th day rather than 1 May.
        if (target == VT.Date && v.Type == VT.String)
            return VB6BuiltIns.StringToDate((string)v.Value!, ctx);
        // A number past the Date range is 13 out of a Variant, whatever its type, and 6 out of a typed variable (measured, #5969).
        if (target == VT.Date && v.HeldAsVariant && Vb6Value.TryNumericToDouble(v, out var serial)
            && double.IsFinite(serial) && !VbDate.InRange(serial))
            throw new VBRunTimeException(ctx, VBStandardError.TypeMismatch);
        // A String into Currency shares CCur's decimal reader (#7985).
        if (target == VT.Currency && v.Type == VT.String)
            return VB6BuiltIns.NarrowDecimalString(v, target, ctx);
        // Narrow's ToDouble answers 0.0 for a String rather than parsing it, so `Dim i As Integer : i = "12"`
        // would silently store 0 and `i = "abc"` would too. ToNum is the interpreter's own already-pinned
        // string→number rule, Err 13 and all. Routed only for Strings, so the Currency/Decimal paths below
        // keep their decimal precision instead of going through a double.
        if (target == VT.LongLong)
            return ToLongLong(v, ctx);
        if (v.Type == VT.String)
            // An Integer or a Byte reads "&HFFFF" by its own width, as CInt and CByte do (measured, #7985).
            return Narrow(new Vb6Value(VB6BuiltIns.ToNum(v, target == VT.Integer || target == VT.Byte ? target : null)), target, ctx);
        return Narrow(v, target, ctx);
    }

    /// <summary>
    /// The same for a value that reaches a member of a class or a form through an object: a Public variable, an argument or a
    /// Property Let's value. COM converts it there. Null is 13 and not 94, and a Date takes a String as a date only, never as the
    /// number it holds, and is 6 past its range and not 13 (measured, #8211). The rest is as a store has it.
    /// </summary>
    internal static Vb6Value CoerceThroughObject(Vb6Value v, VT target, ParserRuleContext? ctx)
    {
        v = ObjectAsValue.Scalar(v, ctx);
        if (v.IsNull)
            throw new VBRunTimeException(ctx, VBStandardError.TypeMismatch);
        if (target == VT.Date && v.Type == VT.String && !v.IsOddByteString && !VB6BuiltIns.TryReadDate(((string)v.Value!).Trim(), out _))
            throw new VBRunTimeException(ctx, VBStandardError.TypeMismatch);
        if (target == VT.Date && v.Type != VT.AutomationUnsignedLong && Vb6Value.TryNumericToDouble(v, out var serial) && !VbDate.InRange(serial))
            throw new VBRunTimeException(ctx, VBStandardError.Overflow);
        return CoerceOnDeclaredStore(v, target, ctx);
    }

    /// <summary>True if <paramref name="t"/> is a subtype a DECLARED variable can hold, and therefore one
    /// <see cref="CoerceOnStore"/> can target. Excludes Variant/Empty (no declared type at all), Object,
    /// UDT and arrays, whose slots are replaced wholesale rather than coerced.</summary>
    public static bool IsDeclarableScalar(VT t) =>
        !t.IsArray && (IsCoreNumeric(t) || t == VT.Decimal || t == VT.Date || t == VT.String || t == VT.Boolean);

    private static NotImplementedException UnmeasuredAutomationAssignment() =>
        new("Assignment of an unsigned Automation Long to this property is unmeasured (#4513)");

    // Measured conversions in #4513 / oracle PR #4508, shared by stores and explicit conversions.
    private static Vb6Value ConvertAutomationUnsignedLong(Vb6Value value, VT target)
    {
        var number = (uint)value.Value!;
        if (target == VT.Long) return new Vb6Value((long)unchecked((int)number));
        if (target == VT.Double) return new Vb6Value((double)number);
        if (target == VT.String) return new Vb6Value(VbDisplay.ToText(value));
        throw new NotImplementedException("Conversion of an unsigned Automation Long to this type is unmeasured (#4513)");
    }

    /// <summary>True if <paramref name="t"/> is a fixed numeric subtype that coercion-on-store should target
    /// (i.e. a declared numeric variable, not a Variant/Empty/String/Object).</summary>
    public static bool IsCoreNumeric(VT t) =>
        t == VT.Byte || t == VT.Integer || t == VT.Long || t == VT.LongLong || t == VT.Single || t == VT.Double || t == VT.Currency;

    // Excel x64 C1-C14, recorded in #4302. Decimal strings must never pass through Double.
    internal static Vb6Value ToLongLong(Vb6Value value, ParserRuleContext? ctx)
    {
        try
        {
            if (value.Type == VT.String)
            {
                var text = ((string)value.Value!).Trim();
                if (text.StartsWith("&H", StringComparison.OrdinalIgnoreCase))
                    return Vb6Value.NewLongLong(unchecked((long)ulong.Parse(text[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture)));
                var exact = decimal.Round(decimal.Parse(text, NumberStyles.Number, VbLocale.Current), 0, MidpointRounding.ToEven);
                return Vb6Value.NewLongLong(checked((long)exact));
            }
            if (value.Type == VT.LongLong || value.Type == VT.Long || value.Type == VT.Integer || value.Type == VT.Byte)
                return Vb6Value.NewLongLong(ToLong(value));
            if (value.Type == VT.Single || value.Type == VT.Double)
            {
                var number = Math.Round(ToDouble(value), MidpointRounding.ToEven);
                if (!double.IsFinite(number) || number < -9223372036854775808d || number >= 9223372036854775808d)
                    throw new VBRunTimeException(ctx, VBStandardError.Overflow);
                return Vb6Value.NewLongLong(checked((long)number));
            }
            throw new NotImplementedException("This conversion to LongLong is unmeasured (#1548)");
        }
        catch (OverflowException) { throw new VBRunTimeException(ctx, VBStandardError.Overflow); }
        catch (FormatException) { throw new VBRunTimeException(ctx, VBStandardError.TypeMismatch); }
    }

    // ===== Currency / Date helpers =====

    // Currency is a fixed 4 dp (banker's) with a hardware range; a result outside it is Overflow (Err 6).
    internal static Vb6Value MakeCurrency(decimal value, ParserRuleContext? ctx)
    {
        var r = Math.Round(value, 4, MidpointRounding.ToEven);
        if (r < -922_337_203_685_477.5808m || r > 922_337_203_685_477.5807m)
            throw new VBRunTimeException(ctx, VBStandardError.Overflow);
        return Vb6Value.NewCurrency(r);
    }

    private static Vb6Value CurrencyFromDouble(double value, ParserRuleContext? ctx)
    {
        var (numerator, denominator) = DoubleFraction(value, ctx);
        return RoundCurrency(numerator, denominator, ctx);
    }

    // A Currency operand of + or -: a Single or Double by its exact binary value, anything else as it stands.
    private static decimal CurrencyOperand(Vb6Value value, ParserRuleContext? ctx) =>
        value.Type == VT.Single || value.Type == VT.Double
            ? (decimal)CurrencyFromDouble(ToDouble(value), ctx).Value!
            : ToDecimal(value, ctx);

    private static (BigInteger Numerator, BigInteger Denominator) DoubleFraction(double value, ParserRuleContext? ctx)
    {
        if (!double.IsFinite(value))
            throw new VBRunTimeException(ctx, VBStandardError.Overflow);
        // A 15-significant-digit Decimal conversion turns 1.00005 and 0.00015 into
        // decimal ties, losing which side their binary values occupy (#966). Decode d = mantissa * 2^exponent
        // instead. BigInteger shifts and products preserve every bit, including subnormal values.
        ulong bits = BitConverter.DoubleToUInt64Bits(value);
        int exponentBits = (int)((bits >> 52) & 0x7ff);
        BigInteger mantissa = bits & 0x000f_ffff_ffff_ffffUL;
        if (exponentBits != 0)
            mantissa += BigInteger.One << 52;
        int exponent = exponentBits == 0 ? -1074 : exponentBits - 1023 - 52;
        if ((bits >> 63) != 0)
            mantissa = -mantissa;
        return exponent >= 0 ? (mantissa << exponent, BigInteger.One) : (mantissa, BigInteger.One << -exponent);
    }

    private static Vb6Value RoundCurrency(BigInteger numerator, BigInteger denominator, ParserRuleContext? ctx)
    {
        // Scale the exact fraction to Currency units, then round once. Comparing twice the remainder
        // with the denominator detects a true tie; the quotient's parity implements ties to even.
        BigInteger units = BigInteger.DivRem(BigInteger.Abs(numerator) * 10000, denominator, out var remainder);
        int comparison = (remainder * 2).CompareTo(denominator);
        if (comparison > 0 || (comparison == 0 && !units.IsEven))
            units++;
        if (numerator.Sign < 0)
            units = -units;
        if (units < long.MinValue || units > long.MaxValue)
            throw new VBRunTimeException(ctx, VBStandardError.Overflow);
        return Vb6Value.NewCurrency((decimal)units / 10000m);
    }

    private static double SerialOf(Vb6Value v) => v.Value is VbDate dt ? dt.Serial : ToDouble(v);

    /// <summary>
    /// The order of two numbers, a Date by its serial: exactly where neither is a Single or a Double, and as Doubles otherwise.
    /// An <c>#If</c>'s comparison reads it (#1112). Anything that is not a number is Type mismatch.
    /// </summary>
    internal static int CompareNumbers(Vb6Value l, Vb6Value r, ParserRuleContext? ctx)
    {
        static bool Exact(Vb6Value v) => CoreRank(v.Type) >= 0 && v.Type != VT.Single && v.Type != VT.Double;
        if (Exact(l) && Exact(r))
            return ToDecimal(l).CompareTo(ToDecimal(r));
        if (!TryToSerial(l, out var a) || !TryToSerial(r, out var b))
            throw new VBRunTimeException(ctx, VBStandardError.TypeMismatch);
        return a.CompareTo(b);
    }

    private static bool TryToSerial(Vb6Value v, out double serial)
    {
        if (v.Value is VbDate dt)
        {
            serial = dt.Serial;
            return true;
        }
        return TryToDouble(v, out serial);
    }

    // #5969 / oracle PR #5970: out-of-range sums and Date-minus-number widen for a Variant's Date.
    // A typed Date with a Variant number, and number minus a Variant's Date, keep Overflow pending measurement.
    private static Vb6Value FromSerial(double serial, ParserRuleContext? ctx, bool widen = false)
    {
        if (VbDate.InRange(serial))
            return new Vb6Value(new VbDate(serial));
        if (widen && double.IsFinite(serial))
            return new Vb6Value(serial);
        throw new VBRunTimeException(ctx, VBStandardError.Overflow);
    }

    private static decimal HostDecimal(float f, ParserRuleContext? ctx)
    {
        try { return (decimal)f; }
        catch (OverflowException) { throw new VBRunTimeException(ctx, VBStandardError.Overflow); }
    }

    private static decimal ToDecimal(Vb6Value v, ParserRuleContext? ctx)
    {
        try { return ToDecimal(v); }
        catch (OverflowException) { throw new VBRunTimeException(ctx, VBStandardError.Overflow); }
    }

    private static decimal ToDecimal(Vb6Value v) => v.Value switch
    {
        byte b => b,
        int i => i,
        long l => l,
        float f => FloatingToDecimal(f, 7),
        double d => FloatingToDecimal(d, 15),
        decimal m => m,
        bool bo => bo ? -1 : 0,
        VbDate date => FloatingToDecimal(date.Serial),   // CCur, CDec and a store in a Currency gave 0 (#7912)
        null => 0m,   // EmptyVariant
        _ => throw new VBRunTimeException(VBStandardError.TypeMismatch)
    };

    // SP6 native and p-code, PR #4017: Decimal uses 15 significant digits for a Double,
    // 7 for a Single, half to even. CStr's rounding is different, so do not format and parse.
    internal static decimal FloatingToDecimal(double value, int digits = 15)
    {
        // Range-check before rounding: an out-of-range input must not round back into Decimal.
        decimal original = (decimal)value;
        if (value == 0) return original;
        var (numerator, denominator) = DoubleFraction(value, null);
        bool negative = numerator.Sign < 0;
        numerator = BigInteger.Abs(numerator);
        int exponent = (int)Math.Floor(Math.Log10(Math.Abs(value)));
        // Log10 only estimates the decade; compare exact integers at the boundary.
        bool BelowPower(int power) => power >= 0
            ? numerator < denominator * BigInteger.Pow(10, power)
            : numerator * BigInteger.Pow(10, -power) < denominator;
        while (BelowPower(exponent)) exponent--;
        while (!BelowPower(exponent + 1)) exponent++;
        int scale = digits - 1 - exponent;
        // The oracle records scale-28 anomalies without a rule. Keep the host conversion there.
        if (scale > 28) return digits == 7 ? (decimal)(float)value : original;
        if (scale >= 0) numerator *= BigInteger.Pow(10, scale);
        else denominator *= BigInteger.Pow(10, -scale);
        var units = BigInteger.DivRem(numerator, denominator, out var remainder);
        int comparison = (remainder * 2).CompareTo(denominator);
        if (comparison > 0 || (comparison == 0 && !units.IsEven)) units++;
        decimal result = (decimal)units;
        if (scale >= 0) result /= (decimal)BigInteger.Pow(10, scale);
        else result *= (decimal)BigInteger.Pow(10, -scale);
        return negative ? -result : result;
    }

    // ===== helpers =====

    private static VT IntResultType(VT l, VT r)
    {
        if (l == VT.LongLong || r == VT.LongLong) return VT.LongLong;
        int li = CoreRank(l), ri = CoreRank(r);
        return li >= 0 && ri >= 0 ? ResultType(IntegerTypes, li, ri) : VT.Long;
    }

    /// <summary>
    /// Land an integral result on its target type.
    ///
    /// <paramref name="fixedType"/> is the whole of #122: a DECLARED type is a ceiling, so overflowing it
    /// is Err 6; a Variant has none, so it WIDENS — Byte -> Integer -> Long -> Double. Measured, including
    /// that a Variant on either side lifts the ceiling and that fixedness propagates, so an all-fixed
    /// operation hands back a fixed result and `(a + 0) * 3` still raises Err 6 for a declared `a`.
    ///
    /// VB6's Long is 32-bit, so anything past Int32 becomes Double — which is why untyped `Fact(13)` is a
    /// Double. The C# long intermediate is wide enough for the products that reach here: both operands are
    /// at most a VB6 Long, so the product cannot exceed Int64.
    /// </summary>
    private static Vb6Value NarrowLong(long res, VT target, ParserRuleContext? ctx, bool fixedType = true)
    {
        Vb6Value Land(Vb6Value v) => fixedType ? v.AsFixedType() : v;

        if (target == VT.Byte)
        {
            if (res >= 0 && res <= 255) return Land(new Vb6Value((byte)res));
            if (fixedType) throw new VBRunTimeException(ctx, VBStandardError.Overflow);
            target = VT.Integer;   // widen and fall through
        }
        if (target == VT.Integer)
        {
            if (res >= short.MinValue && res <= short.MaxValue)
                return Land(new Vb6Value((int)res));   // in Int16 range, so the magnitude ctor keeps it Integer
            if (fixedType) throw new VBRunTimeException(ctx, VBStandardError.Overflow);
            target = VT.Long;
        }
        if (target == VT.LongLong) return Land(Vb6Value.NewLongLong(res));
        // Long
        if (res >= int.MinValue && res <= int.MaxValue) return Land(new Vb6Value((long)res));
        if (fixedType) throw new VBRunTimeException(ctx, VBStandardError.Overflow);
        return new Vb6Value((double)res);   // past VB6's 32-bit Long: a Variant becomes Double
    }

    /// <summary>
    /// Land a double on its target type, and refuse to hand back a value VB6 has no way to represent.
    ///
    /// <para>
    /// <b>VB6 has no Infinity and no NaN.</b> IEEE-754 produces them, VB6 raises instead — measured across
    /// <c>*</c>, <c>/</c>, <c>^</c> and <c>Exp</c>: an infinite result is <c>Err 6</c> (Overflow) and a NaN is
    /// <c>Err 5</c> (Invalid procedure call). Letting either escape is worse than an error, because it is a
    /// wrong ANSWER: <c>1E+308 * 10</c> came back as the string "∞", which then propagates through every
    /// comparison and every subsequent sum as something no VB6 program can test for or recover from.
    /// </para>
    ///
    /// <para>
    /// The Single branch already raised when a finite double did not fit a float. That guard carried
    /// <c>&amp;&amp; !double.IsInfinity(res)</c>, which deliberately let an ALREADY-infinite double through —
    /// exactly the case that needed raising. Both now raise, which is what vb6.exe does either way.
    /// </para>
    /// </summary>
    /// <para>
    /// A Single that overflows widens to a Double unless both operands were typed, as an integral result widens
    /// (<see cref="NarrowLong"/>). Measured, #234: a Variant Single on either side lifts the ceiling for <c>+</c>,
    /// <c>-</c>, <c>*</c> and <c>/</c>, and two typed Singles raise Err 6. <paramref name="fixedType"/> is that
    /// condition, and an all-typed Single result stays typed, as an integral one does.
    /// </para>
    private static Vb6Value NarrowDouble(double res, VT target, ParserRuleContext? ctx, bool fixedType)
    {
        if (double.IsNaN(res))
            throw new VBRunTimeException(ctx, VBStandardError.InvalidProcedureCall);
        if (double.IsInfinity(res))
            throw new VBRunTimeException(ctx, VBStandardError.Overflow);
        if (target == VT.Single)
        {
            var f = (float)res;
            if (float.IsInfinity(f))
                return fixedType ? throw new VBRunTimeException(ctx, VBStandardError.Overflow) : new Vb6Value(res);
            return fixedType ? new Vb6Value(f).AsFixedType() : new Vb6Value(f);
        }
        return fixedType ? new Vb6Value(res).AsFixedType() : new Vb6Value(res);
    }

    private static long ToLong(Vb6Value v) => v.Value switch
    {
        byte b => b,
        int i => i,
        long l => l,
        bool bo => bo ? -1 : 0,
        _ => (long)ToDouble(v)   // Single/Double truncate toward zero
    };

    private static double ToDouble(Vb6Value v)
    {
        if (v.Type == VT.EmptyVariant) return 0.0;
        if (v.Value is bool b) return b ? -1 : 0;
        return Vb6Value.TryNumericToDouble(v, out var d) ? d : 0.0;
    }

    private static bool TryToDouble(Vb6Value v, out double d)
    {
        if (v.Type == VT.EmptyVariant) { d = 0; return true; }
        if (v.Value is bool b) { d = b ? -1 : 0; return true; }
        return Vb6Value.TryNumericToDouble(v, out d);
    }

    // #4302 / PR #4383 measures in-range rounding, not diagnostics for an out-of-range partner.
    internal static long RoundLongLongOperand(Vb6Value value, ParserRuleContext? ctx)
    {
        if (value.Value is decimal exact)
        {
            var rounded = decimal.Round(exact, 0, MidpointRounding.ToEven);
            if (rounded < long.MinValue || rounded > long.MaxValue)
                throw new NotImplementedException("Coercion of an out-of-range LongLong integer/bitwise operand is unmeasured (#1548)");
            return (long)rounded;
        }
        if (value.Value is float or double)
        {
            var rounded = Math.Round(ToDouble(value), MidpointRounding.ToEven);
            if (!double.IsFinite(rounded) || rounded < -9223372036854775808d || rounded >= 9223372036854775808d)
                throw new NotImplementedException("Coercion of an out-of-range LongLong integer/bitwise operand is unmeasured (#1548)");
            return (long)rounded;
        }
        return RoundToLong(value, ctx);
    }

    private static long RoundToLong(Vb6Value v, ParserRuleContext? ctx)
    {
        if (v.Value is byte b) return b;
        if (v.Value is int i) return i;
        if (v.Value is long l) return l;
        if (v.Type == VT.EmptyVariant) return 0;
        if (v.Value is bool bo) return bo ? -1 : 0;
        if (Vb6Value.TryNumericToDouble(v, out var d))
        {
            // Each operand is a Long before the division, so one past a Long is 6 whatever the quotient (measured, #8138).
            var rounded = Math.Round(d, MidpointRounding.ToEven);
            return rounded is >= int.MinValue and <= int.MaxValue ? (long)rounded : throw new VBRunTimeException(ctx, VBStandardError.Overflow);
        }
        throw new VBRunTimeException(ctx, VBStandardError.TypeMismatch);
    }
}
