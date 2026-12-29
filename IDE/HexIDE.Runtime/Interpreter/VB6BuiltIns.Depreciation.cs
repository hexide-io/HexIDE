using System;
using System.Collections.Generic;
using System.Numerics;

namespace HexIDE.Runtime.Interpreter;

public partial class VB6BuiltIns
{
    private static void RegisterDepreciation(Dictionary<string, BuiltinFn> d)
    {
        d["DDB"] = (_, a, _) =>
        {
            FinancialArguments(a, 4, 5);
            var v = new double[5];
            v[4] = 2;
            FinancialValues(a, 4, v);
            var cost = FinancialNumber.FromDouble(v[0]);
            var salvage = FinancialNumber.FromDouble(v[1]);
            double life = v[2], period = v[3], factor = v[4];
            // A salvage or a factor below 0 is 5, a period within the first is the first, and a cost of 0 or less gives 0 (measured, #8138).
            if (v[1] < 0 || factor < 0 || life == 0 || period <= 0 || period > life || factor == 0 || !double.IsFinite((cost - salvage).ToDouble())) throw InvalidCall();
            if (v[0] <= 0) return new Vb6Value(0.0);
            period = Math.Max(1, period);
            var rate = FinancialNumber.FromDouble(factor) / FinancialNumber.FromDouble(life);
            // #2524's approved closest model spills only the base to Double.
            var basis = FinancialNumber.FromDouble((1 - rate).ToDouble());
            double exponent = period - 1;
            double baseValue = basis.ToDouble();
            FinancialNumber power;
            if (baseValue <= 0)
            {
                // #4883 measured a zero or negative base through period 2 only. Past it, a negative base's even powers
                // turn on the power's precision, which its one such row, DDB(1000, 100, 3, 3, 4), can't settle.
                if (exponent > 1)
                    throw new NotImplementedException("DDB with a zero or negative base past period 2 is unmeasured (#4883)");
                if (baseValue < 0 && exponent != Math.Truncate(exponent)) throw new VBRunTimeException(VBStandardError.Overflow);
                power = exponent == 0 ? 1 : basis;
            }
            else power = basis.Pow(exponent);
            var book = cost * power;
            var amount = book * rate;
            double depreciation = Math.Min(amount.ToDouble(), (book - salvage).ToDouble());
            // Past period 1 it's never below 0, however large the salvage (measured, #4883 and #8138). DDB(2400, 3000, 10, 1) is
            // -600, so period 1 isn't floored.
            if (exponent > 0) depreciation = Math.Max(0, depreciation);
            return Finite(depreciation);
        };
        d["SLN"] = (_, a, _) =>
        {
            FinancialArguments(a, 3, 3);
            var v = new double[3];
            FinancialValues(a, 3, v);
            var cost = DepreciationNumber.From(v[0]);
            var salvage = DepreciationNumber.From(v[1]);
            var life = v[2];
            if (life == 0) throw InvalidCall();
            return Finite(((cost - salvage) / DepreciationNumber.From(life)).ToDouble());
        };
        d["SYD"] = (_, a, _) =>
        {
            FinancialArguments(a, 4, 4);
            var v = new double[4];
            FinancialValues(a, 4, v);
            var cost = DepreciationNumber.From(v[0]);
            var salvage = DepreciationNumber.From(v[1]);
            double life = v[2], period = v[3];
            // A salvage below 0 is 5, and a period may be a part of the first (measured, #8138).
            if (v[1] < 0 || period <= 0 || period > life || !double.IsFinite((cost - salvage).ToDouble())) throw InvalidCall();
            var n = DepreciationNumber.From(life);
            var remaining = n - DepreciationNumber.From(period) + DepreciationNumber.From(1);
            return Finite(((cost - salvage) * remaining * DepreciationNumber.From(2)
                / (n * (n + DepreciationNumber.From(1)))).ToDouble());
        };
    }

    // #2524's measured SLN/SYD rows match exact arithmetic with no Double spills before the result.
    // Preserve the input Double's binary value, rather than converting it to decimal or rounding each operation.
    private readonly record struct DepreciationNumber
    {
        private readonly BigInteger numerator;
        private readonly BigInteger denominator;

        private DepreciationNumber(BigInteger numerator, BigInteger denominator)
        {
            var divisor = BigInteger.GreatestCommonDivisor(numerator, denominator) * denominator.Sign;
            this.numerator = numerator / divisor;
            this.denominator = denominator / divisor;
        }

        public static DepreciationNumber From(double value)
        {
            // Non-finite inputs require API construction in VB6; deliberately left refused (#4883).
            if (!double.IsFinite(value))
                throw new NotImplementedException("Non-finite depreciation arguments are not measured (#4883)");
            var bits = BitConverter.DoubleToUInt64Bits(value);
            var biased = (int)((bits >> 52) & 0x7FF);
            BigInteger mantissa = bits & 0xF_FFFF_FFFF_FFFF;
            if (biased != 0) mantissa += BigInteger.One << 52;
            if ((bits >> 63) != 0) mantissa = -mantissa;
            var exponent = biased == 0 ? -1074 : biased - 1075;
            return exponent >= 0 ? new(mantissa << exponent, BigInteger.One)
                : new(mantissa, BigInteger.One << -exponent);
        }

        public static DepreciationNumber operator +(DepreciationNumber a, DepreciationNumber b)
            => new(a.numerator * b.denominator + b.numerator * a.denominator, a.denominator * b.denominator);
        public static DepreciationNumber operator -(DepreciationNumber a, DepreciationNumber b)
            => new(a.numerator * b.denominator - b.numerator * a.denominator, a.denominator * b.denominator);
        public static DepreciationNumber operator *(DepreciationNumber a, DepreciationNumber b)
            => new(a.numerator * b.numerator, a.denominator * b.denominator);
        public static DepreciationNumber operator /(DepreciationNumber a, DepreciationNumber b)
            => new(a.numerator * b.denominator, a.denominator * b.numerator);

        public double ToDouble()
        {
            if (numerator.IsZero) return 0;
            var magnitude = BigInteger.Abs(numerator);
            var exponent = (int)(magnitude.GetBitLength() - denominator.GetBitLength());
            if (exponent >= 0 ? magnitude < (denominator << exponent) : (magnitude << -exponent) < denominator)
                exponent--;
            var shift = Math.Max(exponent - 52, -1074);
            var scaledNumerator = shift < 0 ? magnitude << -shift : magnitude;
            var scaledDenominator = shift > 0 ? denominator << shift : denominator;
            var significand = BigInteger.DivRem(scaledNumerator, scaledDenominator, out var remainder);
            var comparison = (remainder * 2).CompareTo(scaledDenominator);
            if (comparison > 0 || (comparison == 0 && !significand.IsEven)) significand++;
            var result = Math.ScaleB((double)significand, shift);
            return numerator.Sign < 0 ? -result : result;
        }
    }
}
