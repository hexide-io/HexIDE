using System;
using System.Collections.Generic;
using System.Globalization;

namespace HexIDE.Runtime.Interpreter;

// IIf and Choose (#1461, #1464): the two intrinsics that pick one of their arguments. Measured with vb6.exe under en-GB,
// native and p-code identical (the oracle's "IIf and Choose"). Each takes its choices as themselves, so an object comes
// back as the object (`Set o = IIf(True, c, Nothing)`), and reads only its first argument as a value.
public partial class VB6BuiltIns
{
    private static void RegisterChoice(Dictionary<string, BuiltinFn> d)
    {
        // #2526, SP6 native and p-code: CLng arguments, Null propagation, and fields as wide as the wider of Start - 1 and Stop + 1,
        // so Partition(0, 0, 3, 10) is " 0: 3" (#8138).
        d["Partition"] = (_, a, _) =>
        {
            // Null as any of the four is Null, before anything converts (measured, #2526 and #8138).
            if (a[0].IsNull || a[1].IsNull || a[2].IsNull || a[3].IsNull)
                return Vb6Value.Null;
            var number = (long)NumericArgument(a[0], Vb6Value.ValueType.Long).Value!;
            var start = (long)NumericArgument(a[1], Vb6Value.ValueType.Long).Value!;
            var stop = (long)NumericArgument(a[2], Vb6Value.ValueType.Long).Value!;
            var interval = (long)NumericArgument(a[3], Vb6Value.ValueType.Long).Value!;
            if (start < 0 || stop <= start || interval < 1)
                throw InvalidCall();
            var width = Math.Max((start - 1).ToString(CultureInfo.InvariantCulture).Length, (stop + 1).ToString(CultureInfo.InvariantCulture).Length);
            string Field(long value) => value.ToString(CultureInfo.InvariantCulture).PadLeft(width);
            var blank = new string(' ', width);
            if (number < start)
                return new Vb6Value(blank + ":" + Field(start - 1));
            if (number > stop)
                return new Vb6Value(Field(stop + 1) + ":" + blank);
            var lower = start + (number - start) / interval * interval;
            return new Vb6Value(Field(lower) + ":" + Field(Math.Min(stop, lower + interval - 1)));
        };
        // Both parts are evaluated before IIf is called, as every argument is, so `IIf(n <> 0, 1 / n, 0)` with n 0 raises
        // 11 (measured). The condition is read as CBool reads it, except that Null is False, with no error: `IIf("abc", …)`
        // is 13, `IIf("0", …)`, `IIf(Empty, …)` and `IIf(Null, …)` the false part, and `IIf(0.4, …)` the true part. The
        // part comes back as a Variant: `IIf(True, i, 6) * 7000`, with i an Integer 5, is 35000.
        d["IIf"] = (_, a, _) =>
        {
            if (a.Count < 3 || a is CallArgumentValues values && values.Omitted.Contains(1))
                throw new VBCompileErrorException("Argument not optional");
            if (a.Count > 3)
                throw new VBCompileErrorException("Wrong number of arguments or invalid property assignment");
            var condition = Holds(a[0]);
            return (condition ? a[1] : a[2]).FromVariant();
        };
        // The index is truncated, not rounded: `Choose(1.6, "a", "b", "c")` is "a" and `Choose(2.5, …)` "b". One outside
        // the choices is Null, with no error, however far outside (`Choose(0, …)`, `Choose(True, …)` with True -1, and
        // `Choose(1E+20, …)` are Null), and `Choose(1)`, with no choices at all, is Null too. The index is a Single, so one past
        // that is 6 (#8138). A Null index is 94, and one that is not a number 13. Every choice is evaluated, in order, before Choose is called (measured).
        d["Choose"] = (_, a, _) =>
        {
            if (a.Count == 0 || !Supplied(a, 0))
                throw new VBCompileErrorException("Argument not optional");
            var index = Math.Truncate((double)(float)NumericArgument(a[0], Vb6Value.ValueType.Single).Value!);
            return index >= 1 && index <= a.Count - 1 ? a[(int)index].FromVariant() : Vb6Value.Null;
        };
        // Switch(expr1, value1[, expr2, value2, ...]) is the value after the first expression that holds, or Null where none
        // does (#1560, measured). Every argument is evaluated before Switch is called, values as well as expressions. An odd
        // count is 5, one argument included. Each expression is read as CBool reads it, until one holds: "True", 2 and a Date
        // hold, "x" and an array are 13, and a Null or Empty one does not hold and raises nothing. One after the expression
        // that held is not read, so `Switch(True, 1, "x", 2)` is 1. The value comes back as itself, a Null included.
        d["Switch"] = (_, a, _) =>
        {
            if (a.Count == 0 || a.Count % 2 != 0)
                throw InvalidCall();
            for (var i = 0; i < a.Count; i += 2)
                if (Holds(a[i]))
                    return a[i + 1].FromVariant();
            return Vb6Value.Null;
        };
    }

    // IIf's and Switch's condition: as CBool reads it, except that Null doesn't hold and an Error value is 13 (measured, #8138).
    private static bool Holds(Vb6Value condition) =>
        condition.Type == Vb6Value.ValueType.Error ? throw new VBRunTimeException(VBStandardError.TypeMismatch)
        : !condition.IsNull && CBool(condition).Value is true;
}
