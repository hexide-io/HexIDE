using System.Linq;
using System.Threading.Tasks;
using Antlr4.Runtime;

namespace HexIDE.Runtime.Interpreter;

/// <summary>
/// The statements that write into a String where it is: <c>Mid</c>, <c>Mid$</c>, <c>MidB</c>, <c>MidB$</c>, <c>LSet</c> and
/// <c>RSet</c>. Each takes any String or Variant variable, array element or Type's field, its subscripts worked out once, and VB6
/// won't compile one into a number, a property or a function's result (measured, #8404).
/// </summary>
public partial class StatementExecutor
{
    private const string LSetRefused = "LSet allowed only on strings and user-defined types";
    private const string RSetRefused = "RSet allowed only on strings";

    // `Mid(target, start[, length]) = text`, which the grammar reads as a store into an element of an array called Mid. With Let in
    // front, VB6 takes it for the function, whose result has nothing to assign to: 424 (measured).
    private static bool IsMidStatement(VB6Parser.LetStmtContext context, out VB6Parser.ICS_S_ProcedureOrArrayCallContext call, out bool bytes)
    {
        call = context.implicitCallStmt_InStmt().iCS_S_ProcedureOrArrayCall();
        bytes = false;
        if (call?.ambiguousIdentifier() is not { } name || call.dictionaryCallStmt() is not null || call.argsCall().Length != 1
            || call.typeHint() is { } hint && hint.GetText() != "$" || context.PLUS_EQ() is not null || context.MINUS_EQ() is not null)
            return false;
        bytes = name.CachedText().Equals("MidB", System.StringComparison.OrdinalIgnoreCase);
        return bytes || name.CachedText().Equals("Mid", System.StringComparison.OrdinalIgnoreCase);
    }

    // The target, the start, the length and then the text, in that order (measured).
    private async Task<ControlFlow> MidStatement(VB6Parser.LetStmtContext context, VB6Parser.ICS_S_ProcedureOrArrayCallContext call, bool bytes)
    {
        if (context.LET() is not null)
            throw new VBRunTimeException(context, VBStandardError.ObjectRequired);
        var slots = ExpressionExecutor.ArgSlots(call.argsCall(0));
        if (slots.Count is not (2 or 3) || slots.Any(slot => slot is null))
            throw new VBCompileErrorException("Syntax error");
        var into = await InputTargetOf(slots[0]!.valueStmt());
        if (into.IsArray || into.Type is { } type && type != Vb6Value.ValueType.String)
            throw into.ThroughVariant
                ? new VBRunTimeException(context, VBStandardError.TypeMismatch)
                : new VBCompileErrorException(TypeMismatchCompiled);
        var start = await expressionExecutor.EvaluateScalarFast(slots[1]!.valueStmt());
        Vb6Value? length = slots.Count == 3 ? await expressionExecutor.EvaluateScalarFast(slots[2]!.valueStmt()) : (Vb6Value?)null;
        var text = await expressionExecutor.EvaluateScalarFast(context.valueStmt());
        var held = HeldText(into);
        // A Variant's number, Date, Boolean or Empty is text from here on, even where the start, the length or the text is then
        // refused (measured).
        if (held.Type != Vb6Value.ValueType.String && !held.IsNull)
            await StoreInput(into, held = new Vb6Value(VbDisplay.ToText(held)));
        await StoreInput(into, VB6BuiltIns.MidStatementReplace(held, start, length, text, bytes));
        return ControlFlow.Nothing;
    }

    /// <summary>
    /// <c>LSet</c> and <c>RSet</c>: the text at the left or the right of the target, which keeps its length (#2517). LSet between two
    /// Types copies their bytes. The value comes before the target's subscripts, as p-code has it; native code does the opposite.
    /// </summary>
    private async Task<ControlFlow> JustifyString(VB6Parser.ImplicitCallStmt_InStmtContext target, VB6Parser.ValueStmtContext source, bool right)
    {
        if (source is VB6Parser.VsLiteralContext { } literal && literal.literal()?.NOTHING() is not null)
            throw new VBCompileErrorException("Invalid use of object");
        var value = await expressionExecutor.EvaluateScalarFast(source);
        var into = await InputTargetOf(AsValueStmt(target), right ? RSetRefused : LSetRefused, takesUdt: !right);
        if (into.IsUdt)
        {
            if (value.Value is not VbUdt copied)
                throw new VBCompileErrorException(TypeMismatchCompiled);
            var whole = into.Name is { } variable
                ? (await interpreter.ReadVariable(currentEnv, variable)).Item2 : HeldBy(into);
            // Between two of one Type it's a copy, Strings and Variants included, which are 13 between two Types (measured, #2518).
            var held = (VbUdt)whole.Value!;
            if (held.Definition is { } type && ReferenceEquals(type, copied.Definition))
            {
                // The objects in it are held once more, and what the target held is let go (measured, #8404).
                StoreUdt(into, interpreter.CopyForStore(value));
                await interpreter.ReleaseRef(whole);
            }
            else
                StoreUdt(into, Vb6Value.NewUdt(VbUdtLayout.Overlay(held, copied)));
            return ControlFlow.Nothing;
        }
        if (into.IsArray || into.Type is { } declared && declared != Vb6Value.ValueType.String)
        {
            // Into a Variant parameter given a number's variable, VB6 raises nothing and changes nothing (measured).
            if (into.ThroughVariant)
                return into.IsArray ? throw new VBRunTimeException(target, VBStandardError.TypeMismatch) : ControlFlow.Nothing;
            throw new VBCompileErrorException(right ? RSetRefused : LSetRefused);
        }
        if (value.Value is VbUdt || IsDeclaredArrayVariable(source))
            throw new VBCompileErrorException(TypeMismatchCompiled);
        var before = HeldText(into);
        if (before.IsNull || value.IsNull)
            throw new VBRunTimeException(source, VBStandardError.InvalidUseOfNull);
        before.RefuseOddBytes(right ? "RSet" : "LSet");
        value.RefuseOddBytes(right ? "RSet" : "LSet");
        var width = VbDisplay.ToText(before).Length;
        var text = VbDisplay.ToText(value);
        // Both statements keep the leftmost characters when the value is too long (#2517).
        await StoreInput(into, new Vb6Value(text.Length > width ? text[..width] : right ? text.PadLeft(width) : text.PadRight(width)));
        return ControlFlow.Nothing;
    }

    private Vb6Value HeldBy(InputTarget into)
    {
        if (into.Name is { } name)
            return interpreter.ExecutionContext.TryGetVariable(currentEnv, name, out var held) ? held : Vb6Value.Variant;
        return into.Arg.Location is { } location ? interpreter.ExecutionContext.State[location] : into.Arg.Ref!.Read();
    }

    // What the target holds, to be read as text. An object with no default member is 438 there, and Nothing is 91 (measured).
    private Vb6Value HeldText(InputTarget into)
    {
        var held = HeldBy(into);
        return held.Type == Vb6Value.ValueType.Nothing || held.Type == Vb6Value.ValueType.Object && held.Value is null
            ? throw new VBRunTimeException(into.Context, VBStandardError.ObjectVariableOrWithBlockVariableNotSet)
            : held;
    }

    private void StoreUdt(InputTarget into, Vb6Value value)
    {
        if (into.Name is { } name)
            interpreter.ExecutionContext.TryUpdateVariable(currentEnv, name, value);
        else
            StoreRecordValue(into.Arg, value);
    }

    // LSet's target is written as a call, where Input #'s is a value holding one. The nodes are the statement's own.
    private static VB6Parser.ValueStmtContext AsValueStmt(VB6Parser.ImplicitCallStmt_InStmtContext target)
    {
        var value = new VB6Parser.VsICSContext(new VB6Parser.ValueStmtContext((ParserRuleContext)target.Parent, target.invokingState))
        {
            Start = target.Start, Stop = target.Stop,
        };
        value.AddChild(target);
        return value;
    }
}
