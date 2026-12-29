namespace HexIDE.Runtime.Interpreter;

/// <summary>
/// What <c>r = x</c> leaves in <c>r</c>, a Variant, when x gives an object without a value, or Nothing (#1485, #4906, #8992). It's Empty where the
/// object is a temporary of VB6's: what a call, an object's member, a Collection's item or a library object gives. It keeps its value where the
/// program keeps the object somewhere: a variable, a record's field or an array's element. All measured, native and p-code:
/// docs/vb6-fidelity-oracle/a-variant-after-a-failed-read.md.
/// </summary>
public partial class StatementExecutor
{
    private bool GivesATemporary(VB6Parser.ValueStmtContext source)
    {
        if (source is VB6Parser.VsNewContext)
            return true;
        // In parentheses it isn't one, not even `(F())`.
        if (source is not VB6Parser.VsICSContext read)
            return false;
        var call = read.implicitCallStmt_InStmt();
        if (call.iCS_S_MembersCall() is { } chain)
            return !ReadsAPlace(chain);
        var indexed = call.iCS_S_ProcedureOrArrayCall();
        var bare = call.iCS_S_VariableOrProcedureCall();
        // Me and what `!` reads weren't measured.
        if ((indexed?.dictionaryCallStmt() ?? bare?.dictionaryCallStmt()) is not null
            || (indexed?.ambiguousIdentifier() ?? bare?.ambiguousIdentifier())?.CachedText() is not { } name || name.Equals("Me", StringComparison.OrdinalIgnoreCase))
            return false;
        // `c(1)` and `k(1)` read the default member of what the variable holds. App comes as a variable here.
        if (interpreter.ExecutionContext.TryInspectVariable(currentEnv, name, out var held))
            return indexed is not null ? held.Value is not VBArray : held.Value is VbApp && name.Equals("App", StringComparison.OrdinalIgnoreCase);
        // CVar reads the value itself, so the error isn't the assignment's.
        return !name.Equals("CVar", StringComparison.OrdinalIgnoreCase);
    }

    // `u.F`, `u.A(0)`, `u.T.F` and `.F` with a record, and `Module1.v`. `k.Child`, `u.k.Child` and `k.Make()` aren't, and neither is a Collection's
    // item there. Nothing is evaluated, as the statement has run already: the record's Type tells what a field is.
    private bool ReadsAPlace(VB6Parser.ICS_S_MembersCallContext call)
    {
        var members = call.iCS_S_MemberCall();
        if (call.iCS_S_DictionaryCall() is not null || call.dictionaryCallStmt() is not null || members.Any(member => ExpressionExecutor.BangOf(member) is not null))
            return true;
        Vb6Value held;
        var next = 0;
        if ((call.iCS_S_VariableOrProcedureCall()?.ambiguousIdentifier() ?? call.iCS_S_ProcedureOrArrayCall()?.ambiguousIdentifier())?.CachedText() is not { } lead)
            held = WithTargetOrError(call);
        else if (call.iCS_S_ProcedureOrArrayCall() is null && TryResolveModuleReceiver(lead, members, out var qualifier, out var first) && qualifier.Module is { } module)
        {
            next = first + 1;
            if (!interpreter.ExecutionContext.TryInspectVariable(module.ModuleEnv, UdtFieldName(members[first]), out held))
                return false;
            if (next == members.Length)
                return !MemberHasArgs(members[first]) || held.Value is VBArray;
        }
        else if (!interpreter.ExecutionContext.TryInspectVariable(currentEnv, lead, out held))
            return false;
        var record = RecordOf(held);
        for (; next < members.Length - 1; next++)
        {
            var name = UdtFieldName(members[next]);
            if (record is not null)
            {
                if (record.Fields.FirstOrDefault(field => field.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is not { } field)
                    return true;
                record = field.UdtTypeName is { } type && interpreter.TryResolveNamedUdt(type, record.DeclaringModule, out var nested) ? nested : null;
                held = default;
                continue;
            }
            if (held.Value is not VbObject obj || VbInterface.ResolveMember(held, obj, name) is not { } own)
                return false;
            // A record that a Function or a Property Get returns wasn't measured, and r keeps its value.
            if ((obj.ClassDef.PrePass.Procedures.GetValueOrDefault(own) ?? obj.ClassDef.PrePass.Properties.GetValueOrDefault(own)?.Get)?.ReturnUdtTypeName is { } returned
                && interpreter.ProjectClassFor(returned) is null)
                return true;
            if (!interpreter.ExecutionContext.TryInspectVariable(obj.InstanceEnv, own, out held))
                return false;
            record = RecordOf(held);
        }
        // `u.c(1)` is an item of the Collection that the record has, or what an object's default member gives (measured for the Collection).
        return record is not null && !(MemberHasArgs(members[^1])
            && record.Fields.FirstOrDefault(field => field.Name.Equals(UdtFieldName(members[^1]), StringComparison.OrdinalIgnoreCase)) is { IsArray: false, UdtTypeName: not null });

        static UdtTypeDef? RecordOf(Vb6Value held) => (held.Value as VbUdt)?.Definition ?? (held.Value as VBArray)?.ElementRecordType;
    }

    // Every place that is certainly a Variant's own: a variable, a parameter, a Function's own name, an array's element and a record's field, also as
    // `Module1.v`. A parameter that shares another variable or an array, a ParamArray's element and an object's property aren't (measured). A variable of a
    // class's or a form's own code, an element of a parameter's array, `a(1).V` and `.V` weren't measured. Whatever isn't certain keeps what it has: a
    // value too many does less harm than one that's gone. Without <paramref name="empties"/>, only an index outside the array is found: `a(9) = q`.
    private async Task EmptyLetTarget(VB6Parser.LetStmtContext context, bool empties)
    {
        var target = context.implicitCallStmt_InStmt();
        var env = currentEnv;
        var indexed = target.iCS_S_ProcedureOrArrayCall();
        VB6Parser.ICS_S_MemberCallContext[] rest = [];
        var name = (indexed?.ambiguousIdentifier() ?? target.iCS_S_VariableOrProcedureCall()?.ambiguousIdentifier())?.CachedText();
        if ((indexed?.dictionaryCallStmt() ?? target.iCS_S_VariableOrProcedureCall()?.dictionaryCallStmt()) is not null)
            return;
        if (target.iCS_S_MembersCall() is { } members)
        {
            rest = members.iCS_S_MemberCall();
            if (members.dictionaryCallStmt() is not null || members.iCS_S_VariableOrProcedureCall() is not { } owner || owner.dictionaryCallStmt() is not null
                || rest.Any(member => ExpressionExecutor.BangOf(member) is not null))
                return;
            name = owner.ambiguousIdentifier().CachedText();
            if (TryResolveModuleReceiver(name, rest, out var qualifier, out var first) && qualifier.Module is { } module)
            {
                (env, name, indexed) = (module.ModuleEnv, UdtFieldName(rest[first]), MemberHasArgs(rest[first]) ? rest[first].iCS_S_ProcedureOrArrayCall() : null);
                rest = rest[(first + 1)..];
            }
        }
        // Only looked at: one declared As New isn't made for this.
        if (name is null || !empties && indexed is null || !env.TryGetVariableLocation(name, out var slot)
            || !interpreter.ExecutionContext.TryInspectVariable(env, name, out var held)
            || ReferenceEquals(env, currentEnv) && currentModule.Kind != InterpreterModuleKind.Standard && !declaredLocals.Contains(name)
                && !env.Parameters.Contains(name) && !IsOwnResult(env, name))
            return;
        if (rest.Length > 0)
        {
            // One that holds an array keeps it when given New Collection (measured, #8203).
            if (rest is [var member] && indexed is null && !MemberHasArgs(member) && context.valueStmt() is not VB6Parser.VsNewContext
                && held.Value is VbUdt record && record.IsVariantField(UdtFieldName(member)) && record.TryGet(UdtFieldName(member), out var was) && !was.Type.IsArray)
            {
                record.TrySet(UdtFieldName(member), Vb6Value.Variant);
                await interpreter.ReleaseRef(was);
            }
        }
        else if (indexed is not null)
        {
            if (indexed.argsCall() is not [var index] || held.Value is not VBArray array || array.ElementType is { } type && type != Vb6Value.ValueType.EmptyVariant)
                return;
            var indexes = await expressionExecutor.ResolveSubscripts(await expressionExecutor.EvaluateCallArgs(index));
            Vb6Value old;
            try
            {
                old = array.GetValue(indexes);
                if (!empties || array.IsParamArray || env.Parameters.Contains(name))
                    return;
                array.SetValue(indexes, Vb6Value.Variant);
            }
            catch (IndexOutOfRangeException)
            {
                // It's this error then, and not the read's (measured).
                throw new VBRunTimeException(context, VBStandardError.SubscriptOutOfRange);
            }
            await interpreter.ReleaseRef(old);
        }
        else if (IsVariantPlace(env, name, slot))
        {
            interpreter.ExecutionContext.TryUpdateVariable(env, name, Vb6Value.Variant);
            await interpreter.ReleaseRef(held);
        }
    }

    // A ByRef parameter As Variant can share a caller's variable of another type, or an array, which keeps its value.
    private bool IsVariantPlace(ExecutionEnvironment env, string name, int slot) =>
        interpreter.ExecutionContext.State.IsVariantsOwn(slot) || env is { ReturnsVariant: true, ReturnsObject: false } && IsOwnResult(env, name);
}
