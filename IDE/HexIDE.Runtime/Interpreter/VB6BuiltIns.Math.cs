using System;
using System.Collections.Generic;
using HexIDE.Runtime.ProjectElements;
using VT = HexIDE.Runtime.Interpreter.Vb6Value.ValueType;

namespace HexIDE.Runtime.Interpreter;

// Phase 3 — Math intrinsics. Abs/Int/Fix preserve the operand type; Sgn -> Integer; Sqr/trig/Exp/Log -> Double
// (all verified against vb6.exe). Rnd reproduces VB6's exact 24-bit LCG so the sequence is bit-identical.
public partial class VB6BuiltIns
{
    // Per-run RNG state. Seed 0x50000 and LCG verified against vb6.exe: LCG(0x50000)=11837123 -> 0.7055475.
    private uint rndSeed = 0x50000;

    private static void RegisterMath(Dictionary<string, BuiltinFn> d)
    {
        d["Abs"]   = (_, a, _) => Abs(a[0]);
        d["Int"]   = (_, a, _) => Whole(a[0], truncate: false);   // floor toward -inf
        d["Fix"]   = (_, a, _) => Whole(a[0], truncate: true);    // truncate toward zero
        d["Sgn"]   = (_, a, _) => new Vb6Value(Math.Sign(AsDouble(a[0])));
        d["Sqr"]   = (self, a, _) =>
        {
            var x = AsDouble(a[0]);
            if (x < 0) throw InvalidCall();
            return new Vb6Value(self.UsesX87Math(x) ? X87Math.Sqrt(x) : Math.Sqrt(x));
        };
        d["Sin"]   = (self, a, _) => self.Trig(a[0], X87Math.Sin, Math.Sin, limited: true);
        d["Cos"]   = (self, a, _) => self.Trig(a[0], X87Math.Cos, Math.Cos, limited: true);
        d["Tan"]   = (self, a, _) =>
        {
            var x = AsDouble(a[0]);
            self.RefusePastTrigLimit(x);
            if (self.UsesX87Math(x))
                return new Vb6Value(X87Math.Tan(x));
            if (!self.RDCoreAdditions && self.VbaBitness == VbaBitness.Bit64 && Math.Abs(x) < X87Math.ArgumentLimit)
                return new Vb6Value(Math.Sin(x) / Math.Cos(x));
            return new Vb6Value(Math.Tan(x));
        };
        d["Atn"]   = (self, a, _) => self.Trig(a[0], X87Math.Atan, Math.Atan);
        // Exp is the one intrinsic here that can overflow a Double from an ordinary-looking argument —
        // Exp(1000) is Err 6, measured. Sqr and Log already guard their domains; Sin/Cos/Atn cannot leave
        // their range, and Tan's asymptote is unreachable in binary floating point.
        d["Exp"]   = (_, a, _) => Finite(Math.Exp(AsDouble(a[0])));
        d["Log"]   = (_, a, _) => { var x = AsDouble(a[0]); if (x <= 0) throw InvalidCall(); return new Vb6Value(Math.Log(x)); };
        d["Round"] = (_, a, _) => Round(a[0], !Supplied(a, 1) || a[1].Type == VT.EmptyVariant ? 0
            : a[1].IsNull ? throw InvalidUseOfNull() : AsInt(a[1]));
        d["Rnd"]   = (self, a, _) => new Vb6Value(self.Rnd(Supplied(a, 0) ? (float)NumericArgument(a[0], VT.Single).Value! : 1f));
    }

    private bool UsesX87Math(double x) =>
        !RDCoreAdditions && VbaBitness is VbaBitness.None or VbaBitness.Bit32 &&
        Math.Abs(x) < X87Math.ArgumentLimit;

    // The x87 instructions behind VB6's Sin, Cos and Tan take nothing from 2^63 up, and VB6 raises 5 there. It asks of the number as a
    // Single, so 9.223372E+18, which rounds to 2^63, is 5 as well, and 9.22337E+18 isn't (measured at 25 numbers, #8138).
    private void RefusePastTrigLimit(double x)
    {
        if (!RDCoreAdditions && VbaBitness == VbaBitness.None && Math.Abs((float)x) >= X87Math.ArgumentLimit)
            throw InvalidCall();
    }

    private Vb6Value Trig(Vb6Value argument, Func<double, double> x87, Func<double, double> ieee, bool limited = false)
    {
        var x = AsDouble(argument);
        if (limited) RefusePastTrigLimit(x);
        return new Vb6Value(UsesX87Math(x) ? x87(x) : ieee(x));
    }

    // What Round gives for 19 kinds of value with 26 numbers of digits (measured on SP6, native and p-code alike, #8754,
    // docs/vb6-fidelity-oracle/round-by-the-kind-of-value-and-the-digits.md):
    // - Fewer digits than 0 is 5, whatever the value. Null is then Null.
    // - A Double, a Single, a Date and text take 22 digits at most, and 23 is 5. The result is a Double, a Single, a Date and a Double.
    // - A Decimal and a Currency take any number of digits, keep their type, and round their exact value half to even:
    //   Round(CDec(2.345), 2) is 2.34, where the Double 2.345 gives 2.35 (#4085).
    // - A whole number stays as it is, in its own type. True is the Integer -1 and Empty the Integer 0.
    private static Vb6Value Round(Vb6Value v, int digits)
    {
        if (digits < 0) throw InvalidCall();
        if (v.IsNull) return Vb6Value.Null;
        if (v.Type == VT.EmptyVariant) return new Vb6Value(0);
        // No Decimal has more than 28 decimals, so more digits change nothing.
        const int DecimalDigits = 28;
        switch (v.Value)
        {
            case bool b: return new Vb6Value(b ? -1 : 0);
            case byte b: return new Vb6Value(b);
            case int i: return new Vb6Value(i);
            case long l when v.Type == VT.Long: return new Vb6Value(l);
            case decimal m:
                var rounded = Math.Round(m, Math.Min(digits, DecimalDigits), MidpointRounding.ToEven);
                return v.Type == VT.Currency ? VbNumeric.MakeCurrency(rounded, null) : Vb6Value.NewDecimal(rounded);
        }
        var x = AsDouble(v);
        if (digits > 22) throw InvalidCall();
        x = RoundHalfEven(x, digits);
        return v.Value switch
        {
            float => new Vb6Value((float)x),
            VbDate => new Vb6Value(new VbDate(x)),
            _ => new Vb6Value(x),
        };
    }

    private static Vb6Value Abs(Vb6Value v) => v.Value switch
    {
        _ when v.IsNull => Vb6Value.Null,
        _ when v.Type == VT.EmptyVariant => new Vb6Value(0),      // an Integer, as True's 1 is (measured, #7874)
        bool b => new Vb6Value(b ? 1 : 0),
        byte b => new Vb6Value(b),
        // A type's minimum has no positive in that type: a Variant widens and a typed one is 6 (measured, #7874). VB6 gives a
        // constant expression, Abs(-2147483647 - 1), back as it is, which this doesn't follow.
        int i when i == short.MinValue && !v.HeldAsVariant => throw new VBRunTimeException(VBStandardError.Overflow),
        int i => new Vb6Value(Math.Abs(i)),
        long l when v.Type == VT.LongLong => l == long.MinValue
            ? throw new VBRunTimeException(VBStandardError.Overflow)
            : Vb6Value.NewLongLong(Math.Abs(l)),
        long l when l == int.MinValue => v.HeldAsVariant ? new Vb6Value(-(double)l) : throw new VBRunTimeException(VBStandardError.Overflow),
        long l => new Vb6Value(Math.Abs(l)),
        float f => new Vb6Value(Math.Abs(f)),
        double d => new Vb6Value(Math.Abs(d)),
        decimal m => v.Type == VT.Currency ? Vb6Value.NewCurrency(Math.Abs(m)) : Vb6Value.NewDecimal(Math.Abs(m)),
        VbDate date => new Vb6Value(new VbDate(Math.Abs(date.Serial))),   // still a Date (#7912, measured)
        _ => new Vb6Value(Math.Abs(AsDouble(v)))
    };

    /// <summary>A Double result, or the error VB6 raises rather than representing it. VB6 has no Infinity
    /// and no NaN: an infinite result is Err 6 and a NaN is Err 5 (measured — see VbNumeric.NarrowDouble,
    /// which applies the same rule to the operators).</summary>
    private static Vb6Value Finite(double d)
    {
        if (double.IsNaN(d)) throw InvalidCall();
        if (double.IsInfinity(d)) throw new VBRunTimeException(VBStandardError.Overflow);
        return new Vb6Value(d);
    }

    // VB6's Round scales by 10^digits in Double arithmetic, rounds that half to even, and scales back. Measured on vb6.exe
    // SP6: Round(2.675, 2) is 2.68 (267.5), Round(0.015, 2) is 0.02 (1.5) (PR #4017), and Round(2.345, 2) is 2.35
    // (234.50000000000003), where half to even on the 15-digit Decimal value would give 2.34. .NET 10's
    // Math.Round(double, digits) worked the same way; .NET 11's rounds the exact binary value, giving 2.67 and 0.01.
    // More than 15 digits, and values too big to have a fraction, keep the host's handling.
    private static readonly double[] PowersOfTen =
        [1e0, 1e1, 1e2, 1e3, 1e4, 1e5, 1e6, 1e7, 1e8, 1e9, 1e10, 1e11, 1e12, 1e13, 1e14, 1e15];

    private static double RoundHalfEven(double x, int digits)
    {
        // Nothing is left to round past 15 places, or in a number this large.
        if (digits > 15 || !double.IsFinite(x) || Math.Abs(x) >= 1e16)
            return x;
        var power = PowersOfTen[digits];
        return Math.Round(x * power, MidpointRounding.ToEven) / power;
    }

    private static Vb6Value Whole(Vb6Value v, bool truncate)
    {
        if (v.Value is int or long or byte || v.IsNull) return v;   // already integral, or Null
        if (v.Value is null or bool) return new Vb6Value(v.Value is true ? -1 : 0);      // an Integer (measured, #8138)
        if (v.Value is decimal m)
        {
            m = truncate ? Math.Truncate(m) : Math.Floor(m);
            return v.Type == VT.Currency ? Vb6Value.NewCurrency(m) : Vb6Value.NewDecimal(m);
        }
        double d = AsDouble(v);
        double r = truncate ? Math.Truncate(d) : Math.Floor(d);
        return v.Value switch
        {
            float => new Vb6Value((float)r),
            // A Date stays a Date, cut on its serial: Int and Fix of 1999-12-31 23:59:59.6 are both 31/12/1999, where
            // CStr of the date itself is 01/01/2000 (measured, #783). Only Int can leave the range, from a time on 1 January 100.
            VbDate when VbDate.InRange(r) => new Vb6Value(new VbDate(r)),
            VbDate => throw new NotImplementedException(
                "Int of a time on 1 January 100 is not implemented: the day before is outside the Date range, and what vb6.exe does was not measured (#783)"),
            _ => new Vb6Value(r)
        };
    }

    // VB6's Rnd: x>0 (or omitted) advances the LCG; x=0 returns the last value without advancing; x<0 reseeds
    // by folding the Single bits and high byte (measured, #2117). Returns Single.
    private float Rnd(float x)
    {
        if (x == 0f)
            return rndSeed / 16777216f;                 // last, no advance
        if (x < 0f)
        {
            uint bits = BitConverter.SingleToUInt32Bits(x);
            rndSeed = (bits + (bits >> 24)) & 0xFFFFFF;
        }
        rndSeed = (rndSeed * 0x43FD43FDu + 0xC39EC3u) & 0xFFFFFF;
        return rndSeed / 16777216f;
    }

    // An explicit Randomize seed folds the high Double bits, keeping the state's low byte (#2117).
    // The unmeasured argumentless clock seeding retains its existing behaviour.
    internal void Reseed(double? number)
    {
        if (number is { } n)
        {
            uint high = (uint)(BitConverter.DoubleToUInt64Bits(n) >> 32);
            rndSeed = (((high >> 16) ^ (high & 0xFFFF)) << 8) | (rndSeed & 0xFF);
        }
        else
        {
            long bits = DateTime.Now.Ticks;
            rndSeed = (uint)((bits ^ (bits >> 24)) & 0xFFFFFF);
        }
    }
}
