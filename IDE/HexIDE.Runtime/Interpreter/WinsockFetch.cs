using System;
using System.Collections.Generic;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Net;

namespace HexIDE.Runtime.Interpreter;

/// <summary>
/// A Winsock's <c>GetData</c> and <c>PeekData</c> (#6394): bytes into the variable, element or field they're given, by what that is declared as.
/// Only a Variant goes by the type the program names, and without one by what it holds. Measured on VB6 SP6 (the oracle's "In-box controls: the Winsock").
/// </summary>
internal static class WinsockFetch
{
    private static readonly VBStandardError Unsupported = new(40018, "Unsupported variant types"), InvalidArgument = new(10014, "Invalid argument");

    private static readonly Vb6Value.ValueType Bytes = new(Vb6Value.ValueType.Byte, true);

    internal static void Into(ExecutionState state, ProgramConnection from, IReadOnlyList<Vb6Value> arguments, bool keep)
    {
        var target = CallArgumentValues.ToIndexArgs(arguments)[0];
        var most = NumberIn(arguments, 2);
        var into = StatementExecutor.VariableOperandOf(state, target, objectRefused: null);
        var isVariable = into is not null && !(target.Location is { } constant && (state.IsConstant(constant) || state.IsReadOnly(constant)));
        // Anything else goes by the type it has, and what's fetched is lost: a literal, a Const, a property such as Text1.Text, a variable in parentheses.
        var type = !isVariable ? target.Value.Type
            : into is { Kind: RecordOperandKind.Typed, Type: { } declared } ? declared
            : into is { Kind: RecordOperandKind.Array } ? new Vb6Value.ValueType(ArrayIn(state, target)?.ElementType ?? Vb6Value.ValueType.EmptyVariant, true)
            : into is { Kind: RecordOperandKind.Variant } ? VariantType(NumberIn(arguments, 1), HeldIn(state, target)) : null;

        var fixedSize = type is null ? 0 : SizeOf(type);
        if (type is null || fixedSize == 0 && type != Vb6Value.ValueType.String && type != Bytes)
            throw VBWinsock.ErrorOf(Unsupported);
        if (most < 0)
        {
            if (isVariable && type == Vb6Value.ValueType.String)
                StatementExecutor.StoreInto(state, target, new Vb6Value(""));
            throw VBWinsock.ErrorOf(InvalidArgument);
        }
        var count = Math.Min(most ?? long.MaxValue, from.Waiting);
        // Too little for a number leaves it there and the variable as it was, without an error. A Variant has the type by then, and in VB6
        // an accidental number.
        if (count < fixedSize)
        {
            if (into is { Kind: RecordOperandKind.Variant })
                StatementExecutor.StoreInto(state, target, VbRecordFormat.ReadTyped(new Source(new byte[8]), type, prefixed: false));
            return;
        }
        // An array takes many times the memory of its bytes here. Out of memory is error 7, and the bytes stay.
        if (type == Bytes && isVariable)
            VBArray.EnsureAllocatable(Vb6Value.ValueType.Byte, null, count);
        var bytes = from.Peek(fixedSize > 0 ? fixedSize : count);
        // A fixed array stays as it was, though the bytes are gone.
        if (isVariable && !(type == Bytes && target.Location is { } location && state.IsFixedArray(location)))
            StatementExecutor.StoreInto(state, target, type == Vb6Value.ValueType.String ? new Vb6Value(VB6BuiltIns.TextInCodePage(bytes, keep ? "PeekData" : "GetData"))
                : type == Bytes ? VB6BuiltIns.ByteArray(bytes) : VbRecordFormat.ReadTyped(new Source(bytes), type, prefixed: false));
        // Only now, so that a store the variable refuses leaves them there.
        if (!keep)
            from.Drop(bytes.Length);
    }

    private static Vb6Value HeldIn(ExecutionState state, CallArg target) => target.Location is { } location ? state[location] : target.Ref!.Read();

    private static VBArray? ArrayIn(ExecutionState state, CallArg target) => HeldIn(state, target).Value as VBArray;

    private static long? NumberIn(IReadOnlyList<Vb6Value> arguments, int at) => arguments.Count > at && !arguments[at].IsMissing
        ? Convert.ToInt64(VB6BuiltIns.NumericArgument(arguments[at], Vb6Value.ValueType.Long).Value) : null;

    // vbInteger and the rest, which is what VarType answers.
    private static Vb6Value.ValueType? VariantType(long? named, Vb6Value held) => named switch
    {
        2 => Vb6Value.ValueType.Integer,
        3 => Vb6Value.ValueType.Long,
        4 => Vb6Value.ValueType.Single,
        5 => Vb6Value.ValueType.Double,
        6 => Vb6Value.ValueType.Currency,
        7 => Vb6Value.ValueType.Date,
        8 => Vb6Value.ValueType.String,
        11 => Vb6Value.ValueType.Boolean,
        17 => Vb6Value.ValueType.Byte,
        8192 + 17 => Bytes,
        null => held.Type == Vb6Value.ValueType.EmptyVariant ? Bytes : held.Type,
        _ => null,
    };

    /// <summary>How many bytes a number of this type is on the line, or 0 for what isn't one.</summary>
    internal static int SizeOf(Vb6Value.ValueType type) =>
        type == Vb6Value.ValueType.Byte ? 1
        : type == Vb6Value.ValueType.Integer || type == Vb6Value.ValueType.Boolean ? 2
        : type == Vb6Value.ValueType.Long || type == Vb6Value.ValueType.Single ? 4
        : type == Vb6Value.ValueType.Double || type == Vb6Value.ValueType.Currency || type == Vb6Value.ValueType.Date ? 8 : 0;

    private sealed class Source(byte[] bytes) : IRecordSource
    {
        private int at;

        public byte[] Take(int count) => bytes[at..(at += count)];
    }
}
