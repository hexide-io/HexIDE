namespace HexIDE.Runtime.Interpreter;

/// <summary>
/// <c>Get</c> and <c>Put</c> on Binary and Random files (#1646), in the bytes <see cref="VbRecordFormat"/> describes. What
/// an operand is decides its bytes, as VB6's compiler decides it: a variable, field or element by its declaration, and any
/// other expression by its type, which HexIDE knows for a literal, a typed variable's value, a call declared to return a
/// type, and an intrinsic measured for it. Where it doesn't know, a Put is refused: a Variant and its value written raw are
/// different files.
/// </summary>
public partial class StatementExecutor
{

    public override async Task<ControlFlow> VisitPutStmt(VB6Parser.PutStmtContext context)
    {
        var files = interpreter.BuiltIns.Files;
        var number = await FileNumber(context.fileNumber());
        long? at = context.position is { } position ? await RecordNumber(position) : null;
        var target = context.target;
        var (arg, operand) = await RecordOperandOf(target, forGet: false);
        var random = files.RecordMode(number) == VbFileMode.Random;
        var value = arg.Location is { } location ? interpreter.ExecutionContext.State[location] : arg.Ref?.Read() ?? arg.Value;
        var writer = new VbRecordFormat.Writer();
        try
        {
            switch (operand.Kind)
            {
                case RecordOperandKind.Udt:
                    VbRecordFormat.WriteUdt(writer, (VbUdt)value.Value!);
                    break;
                case RecordOperandKind.Array:
                    var array = value.Value as VBArray ?? new VBArray();
                    VbRecordFormat.WriteArray(writer, array, descriptor: random && array.IsDynamic);
                    break;
                case RecordOperandKind.Variant:
                    VbRecordFormat.WriteVariant(writer, value);
                    break;
                default:
                    VbRecordFormat.WriteTyped(writer, value, operand.Type!, prefixed: random && operand.FixedStringWidth is null);
                    break;
            }
        }
        catch (RecordObjectInVariant partial)
        {
            files.Put(number, at, partial.Written, move: false);
            throw new VBRunTimeException(target, VBStandardError.TypeMismatch);
        }
        files.Put(number, at, writer.ToArray());
        return ControlFlow.Nothing;
    }

    public override async Task<ControlFlow> VisitGetStmt(VB6Parser.GetStmtContext context)
    {
        var files = interpreter.BuiltIns.Files;
        var number = await expressionExecutor.FileNumber(context.fileNumber());
        long? at = context.position is { } position ? await RecordNumber(position) : null;
        var target = context.target;
        var (arg, operand) = await RecordOperandOf(target, forGet: true);
        var random = files.RecordMode(number) == VbFileMode.Random;
        var state = interpreter.ExecutionContext.State;
        var current = arg.Location is { } location ? state[location] : arg.Ref!.Read();
        var read = files.BeginGet(number, at);
        try
        {
            switch (operand.Kind)
            {
                case RecordOperandKind.Udt:
                    VbRecordFormat.ReadUdtInto(read, (VbUdt)current.Value!);
                    files.EndGet(read);
                    break;
                case RecordOperandKind.Array:
                    var array = current.Value as VBArray ?? new VBArray();
                    if (array.FixedStringWidth is not null && !VbFiles.Ansi().IsSingleByte)
                        throw new NotImplementedException("Fixed-length String array records with a double-byte code page are not implemented (#179)");
                    if (random && !array.IsDynamic && array.FixedStringWidth is not null)
                        throw new NotImplementedException("Get from a Random file into a fixed array of fixed-length Strings is not implemented (#179): its record layout is unmeasured");
                    if (!(random && array.IsDynamic))
                    {
                        if (array.IsDynamic && array.IsLocked && array.ElementType == Vb6Value.ValueType.UserDefinedType)
                        {
                            // #7008 measured LOF + 1 with an explicit position and no movement without one.
                            if (at is not null)
                                files.Seek(number, files.Length(number) + 1);
                            throw new VBRunTimeException(target, VBStandardError.ThisArrayIsFixedOrTemporarilyLocked);
                        }
                        // A Binary file's array, or a fixed one, is read into as it stands: one with no bounds yet reads
                        // nothing (measured).
                        VbRecordFormat.ReadElementsInto(read, array);
                        files.EndGet(read);
                        break;
                    }
                    // A Random file's dynamic array takes the bounds its descriptor gives, whatever it had (measured). The
                    // record is read before the array is checked: an array locked by a ByRef element is 10, after which
                    // the file has moved on (measured).
                    var bounds = VbRecordFormat.ReadDescriptor(read);
                    var element = array.ElementType ?? Vb6Value.ValueType.EmptyVariant;
                    VBArray replaced;
                    if (element == Vb6Value.ValueType.UserDefinedType)
                    {
                        if (array.IsLocked)
                        {
                            files.EndGet(read);
                            throw new VBRunTimeException(target, VBStandardError.ThisArrayIsFixedOrTemporarilyLocked);
                        }
                        // #4925: bounds are installed before a short record raises 59.
                        replaced = array.NewWithBounds(bounds.Count == 0 ? null : bounds);
                        StoreRecordValue(arg, current.WithArray(replaced));
                        VbRecordFormat.ReadElementsInto(read, replaced);
                    }
                    else if (bounds.Count == 0)
                    {
                        replaced = array.FixedStringWidth is { } width ? FixedLengthString.Array(width, null)
                            : new VBArray(element, [(0, 0)]) { DeclaredClass = array.DeclaredClass };
                        replaced.Free();
                    }
                    else
                    {
                        replaced = array.FixedStringWidth is { } width ? FixedLengthString.Array(width, bounds)
                            : new VBArray(element, bounds) { DeclaredClass = array.DeclaredClass };
                        replaced.IsDynamic = true;
                        try
                        {
                            VbRecordFormat.ReadElementsInto(read, replaced);
                        }
                        catch (RecordGetFailure failure) when (!array.IsLocked
                            && failure.Error.ErrNo == VBStandardError.BadRecordLength.ErrNo)
                        {
                            // #7047 R2, measured for a Long array: a short record raises 59 with the new bounds
                            // installed, as #4925 measured for a Type array. A locked array keeps the order below.
                            StoreRecordValue(arg, current.WithArray(replaced));
                            throw;
                        }
                    }
                    files.EndGet(read);
                    if (array.IsLocked)
                        throw new VBRunTimeException(target, VBStandardError.ThisArrayIsFixedOrTemporarilyLocked);
                    StoreRecordValue(arg, current.WithArray(replaced));
                    break;
                case RecordOperandKind.Variant:
                    var variant = VbRecordFormat.ReadVariant(read);
                    files.EndGet(read);
                    StoreRecordValue(arg, variant);
                    break;
                default:
                    var length = operand.Type == Vb6Value.ValueType.String ? VbDisplay.ToText(current).Length : 0;
                    var typed = VbRecordFormat.ReadTyped(read, operand.Type!, prefixed: random && operand.FixedStringWidth is null, operand.FixedStringWidth ?? length);
                    files.EndGet(read);
                    StoreRecordValue(arg, typed);
                    break;
            }
        }
        catch (RecordGetFailure failure)
        {
            if (failure.ClearTo is { } cleared)
                StoreRecordValue(arg, cleared);
            throw new VBRunTimeException(target, failure.Error);
        }
        return ControlFlow.Nothing;
    }

    // A record or byte number, a Long: 2.5 is 2 and 3.5 is 4, and "6" is 6 (measured).
    private async Task<long> RecordNumber(VB6Parser.ValueStmtContext context) =>
        Convert.ToInt64(VbNumeric.CoerceOnStore(await expressionExecutor.EvaluateValue(context), Vb6Value.ValueType.Long, context).Value,
            System.Globalization.CultureInfo.InvariantCulture);

    private void StoreRecordValue(CallArg arg, Vb6Value value) => StoreInto(interpreter.ExecutionContext.State, arg, value);

    internal static void StoreInto(ExecutionState state, CallArg arg, Vb6Value value)
    {
        if (arg.Location is { } location)
            new SlotRef(state, location).Write(value);
        else
            arg.Ref!.Write(value);
    }

    /// <summary>
    /// What a Put or Get operand is: a variable, field or element by its declaration; for Put, any other expression by the type
    /// HexIDE knows it has. Get needs something to store into, and a literal, a Const or a call is VB6's compile error
    /// "Variable required" (measured). An object variable is VB6's compile error for Get and Put alike (measured).
    /// </summary>
    private async Task<(CallArg Arg, RecordOperand Operand)> RecordOperandOf(VB6Parser.ValueStmtContext target, bool forGet) =>
        RecordOperandOf(target, await expressionExecutor.ResolveByRef(target), forGet, VbRecordFormat.ObjectRefused);

    private (CallArg Arg, RecordOperand Operand) RecordOperandOf(VB6Parser.ValueStmtContext target, CallArg arg, bool forGet,
        string objectRefused)
    {
        var state = interpreter.ExecutionContext.State;
        if (forGet && arg.Location is { } constant && (state.IsConstant(constant) || state.IsReadOnly(constant)))
            throw new VBCompileErrorException(VariableRequired);
        if (VariableOperandOf(state, arg, objectRefused) is { } variable)
            return (arg, variable);
        if (forGet)
            throw new VBCompileErrorException(VariableRequired);
        var value = arg.Value;
        if (value.Value is VbUdt)
            return (arg, new RecordOperand(RecordOperandKind.Udt));
        // Null and Empty are only ever a Variant's, and a literal Null is written 01 00 (measured).
        if (value.Type == Vb6Value.ValueType.EmptyVariant || value.Type == Vb6Value.ValueType.Null || value.HeldAsVariant)
            return (arg, new RecordOperand(RecordOperandKind.Variant));
        if (value.HasFixedType && IsRecordScalar(value.Type))
            return (arg, new RecordOperand(RecordOperandKind.Typed, value.Type));
        throw new NotImplementedException(
            $"Put of {target.GetText()} is not implemented: whether VB6 writes it as a Variant or as its value was not measured (#1646)");
    }

    /// <summary>
    /// What a variable, an element or a field is, by its declaration, or null for anything else. One declared as an object is the compile error
    /// <paramref name="objectRefused"/>, or for null just that.
    /// </summary>
    internal static RecordOperand? VariableOperandOf(ExecutionState state, CallArg arg, string? objectRefused)
    {
        if (arg.Location is { } location)
        {
            if (state[location].Value is VbUdt)
                return new RecordOperand(RecordOperandKind.Udt);
            if (state.IsDeclaredArray(location))
                return new RecordOperand(RecordOperandKind.Array);
            // As Object and As Control among them, which DeclaredClassOf leaves out.
            if (state.DeclaredViewOf(location) is not null)
                return OperandOfType(Vb6Value.ValueType.Object, objectRefused);
            return state.FixedStringWidthOf(location) is { } fixedWidth
                ? new RecordOperand(RecordOperandKind.Typed, Vb6Value.ValueType.String, fixedWidth)
                : OperandOfType(state.DeclaredTypeOf(location), objectRefused);
        }
        if (arg.Ref is not { } reference)
            return null;
        if (reference.Read().Value is VbUdt)
            return new RecordOperand(RecordOperandKind.Udt);
        if (reference.FixedStringWidth is { } width)
            return new RecordOperand(RecordOperandKind.Typed, Vb6Value.ValueType.String, width);
        return reference.IsVariant ? new RecordOperand(RecordOperandKind.Variant)
            : OperandOfType(reference.DeclaredType ?? Vb6Value.ValueType.Object, objectRefused);
    }

    private static RecordOperand OperandOfType(Vb6Value.ValueType? declared, string? objectRefused)
    {
        if (declared is null || declared == Vb6Value.ValueType.EmptyVariant)
            return new RecordOperand(RecordOperandKind.Variant);
        if (IsRecordScalar(declared) || objectRefused is null)
            return new RecordOperand(RecordOperandKind.Typed, declared);
        throw new VBCompileErrorException(objectRefused);
    }

    private static bool IsRecordScalar(Vb6Value.ValueType type) =>
        !type.IsArray && (type == Vb6Value.ValueType.Integer || type == Vb6Value.ValueType.Long || type == Vb6Value.ValueType.Single
            || type == Vb6Value.ValueType.Double || type == Vb6Value.ValueType.Currency || type == Vb6Value.ValueType.Date
            || type == Vb6Value.ValueType.Boolean || type == Vb6Value.ValueType.Byte || type == Vb6Value.ValueType.String);
}
