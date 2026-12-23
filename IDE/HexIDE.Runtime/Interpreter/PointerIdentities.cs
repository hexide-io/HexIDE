using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;

namespace HexIDE.Runtime.Interpreter;

// Synthetic identities only: #2622, measured native/p-code in PRs #2624 and #2628.
internal sealed class PointerIdentities
{
    private sealed record Identity(long Number);
    private sealed class Temporaries(PointerIdentities pointers)
    {
        private readonly List<long> longs = new();
        private readonly Dictionary<object, List<object>> operandsByStatement = new(ReferenceEqualityComparer.Instance);

        internal readonly long Integer = pointers.Allocate();

        /// <summary>
        /// Two Long temporaries in one statement are alive at once, so each has its own storage. One in another statement
        /// takes the same storage again (oracle PRs #7682 and #7716).
        /// </summary>
        internal long Long(object statement, object operand)
        {
            if (!operandsByStatement.TryGetValue(statement, out var operands))
                operandsByStatement[statement] = operands = new();
            var position = operands.IndexOf(operand);
            if (position < 0)
            {
                position = operands.Count;
                operands.Add(operand);
            }
            while (longs.Count <= position)
                longs.Add(pointers.Allocate());
            return longs[position];
        }
    }

    private readonly ConditionalWeakTable<object, Identity> identities = new();
    private readonly ConditionalWeakTable<ExecutionEnvironment, Temporaries> temporaries = new();
    private readonly Lock rangeLock = new();
    private readonly List<(long Start, long End)> freeRanges = new();
    private long next = 1;

    internal long Allocate(long size = 1)
    {
        lock (rangeLock)
        {
            for (var i = 0; i < freeRanges.Count; i++)
            {
                var (start, end) = freeRanges[i];
                if (size > end - start)
                    continue;
                if (size == end - start)
                    freeRanges.RemoveAt(i);
                else
                    freeRanges[i] = (start + size, end);
                return start;
            }
            if (size > int.MaxValue + 1L - next)
                throw new NotImplementedException("Pointer identity space exhausted (#7708)");
            var identity = next;
            next += size;
            return identity;
        }
    }

    // Only a record whose slot has gone out of scope returns a range. Merge neighbouring ranges so the
    // available space can also be reused by records with a different layout.
    internal void FreeRecord(long start, int size)
    {
        lock (rangeLock)
        {
            var end = start + size;
            var i = 0;
            while (i < freeRanges.Count && freeRanges[i].Start < start)
                i++;
            if (i > 0 && freeRanges[i - 1].End == start)
            {
                start = freeRanges[--i].Start;
                freeRanges.RemoveAt(i);
            }
            if (i < freeRanges.Count && freeRanges[i].Start == end)
            {
                end = freeRanges[i].End;
                freeRanges.RemoveAt(i);
            }
            if (end == next)
                next = start;
            else
                freeRanges.Insert(i, (start, end));
        }
    }

    internal long Of(object? key) => key is null ? 0 : identities.GetValue(key, _ => new Identity(Allocate())).Number;

    // #7577, SP6 native and p-code: the two measured temporary shapes reuse storage within the activation.
    internal long IntegerTemporary(ExecutionEnvironment scope) =>
        temporaries.GetValue(scope, _ => new Temporaries(this)).Integer;

    internal long LongTemporary(ExecutionEnvironment scope, object statement, object operand) =>
        temporaries.GetValue(scope, _ => new Temporaries(this)).Long(statement, operand);

    internal static void CheckArgumentCount(int count)
    {
        if (count == 0)
            throw new VBRunTimeException(VBStandardError.ArgumentNotOptionalOrInvalidPropertyAssignment);
        if (count == 2)
            throw new VBRunTimeException(VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment);
        if (count != 1)
            throw new NotImplementedException("Unmeasured pointer argument count (#7708)");
    }

    internal long Target(IByRefTarget target)
    {
        if (target is SlotRef slot)
            return slot.State.VariableIdentity(slot.Location);
        if (target is UdtFieldRef field)
        {
            if (field.FixedStringWidth is not null)
                throw new NotImplementedException("VarPtr of a fixed-string Type field has no fixed offset (#7708)");
            if (field.PointerOwner is { } owner && VbUdtLayout.ScalarLayout(field.Bag, field.Name) is { } layout)
                return owner.State.VariableIdentity(owner.Location) + layout.Offset;
        }
        if (target is not ArrayElementRef element)
            throw new NotImplementedException("VarPtr of this target is unmeasured (#7708)");

        var array = element.Array;
        var type = array.ElementType ?? Vb6Value.ValueType.EmptyVariant;
        if (array.Rank > 1 && type != Vb6Value.ValueType.Long && type != Vb6Value.ValueType.Integer)
            throw new NotImplementedException("VarPtr of this multidimensional array is unmeasured (#7708)");
        var size = array.FixedStringWidth is { } width
            // 4 in native code and 8 as p-code, which HexIDE follows (oracle PR #7716).
            ? array.IsLocalFixedStringArray && width == 3 ? 8 : 0
            : type == Vb6Value.ValueType.UserDefinedType && element.Read().Value is VbUdt record
                ? VbUdtLayout.ScalarLayout(record)?.Size ?? 0
                : VBArray.Vb6ElementBytes(type, elementDefault: null);
        if (size == 0 || array.DeclaredClass is { } declared
            && !declared.Equals("Collection", StringComparison.OrdinalIgnoreCase)
            && !declared.Equals("Object", StringComparison.OrdinalIgnoreCase))
            throw new NotImplementedException("VarPtr array element width is unmeasured (#7708)");

        // #7577: the first subscript varies fastest. A ParamArray has its own Variant cells even when its values alias arguments.
        long offset = 0, length = 1;
        for (var dimension = 1; dimension <= array.Rank; dimension++)
        {
            var lower = array.LowerBound(dimension);
            offset += ((long)element.Index[dimension - 1] - lower) * length;
            length *= (long)array.UpperBound(dimension) - lower + 1;
        }
        var first = identities.GetValue(array.PointerStorage, _ => new Identity(Allocate(length * size))).Number;
        return first + offset * size;
    }
}
