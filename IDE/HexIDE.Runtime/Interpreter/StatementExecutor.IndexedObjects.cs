using Antlr4.Runtime;
using HexIDE.Runtime.Components;

namespace HexIDE.Runtime.Interpreter;

// A store whose last index isn't taken by what's named, but by what that holds: `Set b(k) = x` and `h.List(1) = 5` (#8369).
public partial class StatementExecutor
{
    private const string WrongArguments = "Wrong number of arguments or invalid property assignment";

    /// <summary>
    /// Stores through an index that member M of a class or a form doesn't take itself: <c>h.List(1) = 5</c>, <c>Set h.Held(1) = x</c>,
    /// <c>h.Items(2)(3) = 5</c>. VB6 reads M and gives the index to what it holds. An object's default member takes it. An array is a
    /// copy by then, so the index is only checked. Anything else is 13 (all measured, #8369). False leaves it to the ordinary store.
    /// </summary>
    private async Task<bool> StoreThroughMember(Vb6Value receiver, VbObject obj, VB6Parser.ICS_S_MemberCallContext member,
        Vb6Value value, bool isSet, ParserRuleContext context)
    {
        if (member.iCS_S_ProcedureOrArrayCall() is not { } call || ExpressionExecutor.BangOf(member) is not null
            || ExpressionExecutor.ParenGroups(call) is not { Count: > 0 } groups || groups[^1] is not { } last)
            return false;
        if (groups.Count > 1)
        {
            var at = await expressionExecutor.ResolveCallArgs(last);
            var before = await expressionExecutor.ReadButLastIndex(receiver, member, groups, context);
            if (!isSet && IsObjectReference(before) && ClassPast(receiver, obj, UdtFieldName(member), groups) is null)
                before = before.AsVariant();
            await StoreAtIndex(before, at, value, isSet, copied: true, context);
            return true;
        }

        // Through As Form, a form's own members are found as the program runs.
        var late = ExpressionExecutor.IsLateBoundMemberRead(receiver)
            || string.Equals(receiver.DeclaredAs, "Form", StringComparison.OrdinalIgnoreCase);
        if (late ? !isSet : !expressionExecutor.IsBoundToOwnClass(receiver, obj)
            || VbInterface.ResolveMember(receiver, obj, UdtFieldName(member)) is null)
            return false;
        var name = VbInterface.ResolveMember(receiver, obj, UdtFieldName(member)) ?? UdtFieldName(member);
        var declared = obj.ClassDef.PrePass;
        if (declared.PublicVariables.Contains(name))
            return await StoreThroughVariable(obj, name, late, last, value, isSet, context);
        if (late)
        {
            // A form's own property or function without a Set is 450, as a class's is (measured). RefuseLateBoundSet knows only a class's.
            if (obj.ClassDef.Kind == InterpreterModuleKind.Form && PublicMember(obj, name).Any
                && !PlacedUserControlMembers.IsPublic(declared.Properties.GetValueOrDefault(name)?.Set))
                throw new VBRunTimeException(context, VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment);
            return false;
        }

        RefuseHiddenOnForm(receiver, obj, name, isSet ? property => property.Set : property => property.Let);
        // A Get or a Function without parameters. A Let to a class's that has no Let is LetEarlyBoundMember's.
        var property = declared.Properties.GetValueOrDefault(name);
        var getter = property is null ? declared.Procedures.GetValueOrDefault(name) : property.Get;
        var accessor = isSet ? property?.Set : property?.Let;
        if (getter is not { IsFunction: true, Parameters.Count: 0 } || accessor is { Parameters.Count: > 1 } || accessor is null && !isSet && obj.ClassDef.Kind == InterpreterModuleKind.Class
            || !getter.ReturnsVariant && !getter.ReturnsObject && interpreter.ProjectClassFor(getter.ReturnUdtTypeName ?? "") is null)
            return false;
        var index = await expressionExecutor.ResolveCallArgs(last);
        var held = await interpreter.RunProcedure(obj.ClassDef, getter, [], obj.InstanceEnv, receiver, stmtFrames) ?? Vb6Value.Variant;
        await StoreAtIndex(held, index, value, isSet, copied: true, context);
        return true;
    }

    private async Task<bool> StoreThroughVariable(VbObject obj, string name, bool late, VB6Parser.ArgsCallContext last, Vb6Value value,
        bool isSet, ParserRuleContext context)
    {
        var state = interpreter.ExecutionContext.State;
        if (!obj.InstanceEnv.TryGetVariableLocation(name, out var slot))
            return false;
        // Early-bound, VB6 knows what the variable is declared as, and compiles only what can work.
        if (!late && !state.IsVariant(slot))
        {
            if (state.DeclaredTypeOf(slot) is { } scalar && VbNumeric.IsDeclarableScalar(scalar))
                throw new VBCompileErrorException(isSet ? WrongArguments : "Can't assign to read-only property");
            // `h.B(1) = 5` with B declared as a class doesn't compile, even where the class's default member has a Let. Through a
            // Property Get it does, and so does `Set h.B(1) = x`.
            if (!isSet && state.DeclaredClassOf(slot) is { } type)
                return interpreter.ProjectClassFor(type) is not null || ExpressionExecutor.IsCollectionType(type)
                    ? throw new VBCompileErrorException(WrongArguments) : false;
        }

        interpreter.NoteMemberAccess(obj, name, currentModule.Name, context.Start.Line);
        if (await interpreter.ReadVariable(obj.InstanceEnv, name) is not (true, var held))
            return false;
        var index = await expressionExecutor.ResolveCallArgs(last);
        if (late)
        {
            if (!IsObjectReference(held) && held.Type != Vb6Value.ValueType.Nothing)
                throw new VBRunTimeException(context, VBStandardError.ObjectNotACollection);
            if (held.Value is null)
                throw new VBRunTimeException(context, VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
            if (held.Value is VbCollection)
                throw new VBRunTimeException(context, VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
            held = held.AsVariant();
        }
        await StoreAtIndex(held, index, value, isSet, copied: true, context);
        return true;
    }

    /// <summary>
    /// Stores into <paramref name="held"/> at an index: an object's default member, or an array's element. An array that was read out of
    /// an object is a copy, so VB6 checks the index and changes nothing the program can see (measured).
    /// </summary>
    private async Task StoreAtIndex(Vb6Value held, List<CallArg> index, Vb6Value value, bool isSet, bool copied, ParserRuleContext context)
    {
        if (held.Value is VBArray array)
        {
            if (isSet)
                RefuseSetIntoValues(held, array);
            var at = await expressionExecutor.ResolveSubscripts([.. index.Select(argument => argument.Value)]);
            // Held for the statement, so an object made for it ends with it where nothing keeps it.
            interpreter.AddRef(value);
            var released = value;
            try
            {
                var old = array.GetValue(at);
                if (!copied)
                {
                    array.SetValue(at, isSet ? value : interpreter.CopyForStore(value));
                    released = old;
                }
            }
            catch (IndexOutOfRangeException)
            {
                throw new VBRunTimeException(context, VBStandardError.SubscriptOutOfRange);
            }
            finally
            {
                await interpreter.ReleaseRef(released);
            }
            return;
        }
        // Its item is read-only, and the value isn't read (measured, #7580).
        if (!isSet && held.Value is VbCollection readOnly)
            throw readOnly.ItemAssigned(held, [.. index.Select(argument => argument.Value)], VbCollection.ItemAssignment.Index);
        if (!isSet)
            value = await ForIndexOf(held, value, context);
        if (!IsObjectReference(held) && held.Type != Vb6Value.ValueType.Nothing)
            throw held.HasFixedType ? new VBCompileErrorException("Type mismatch")
                : new VBRunTimeException(context, VBStandardError.TypeMismatch);
        if (held.Value is null)
            throw new VBRunTimeException(context, VBStandardError.ObjectVariableOrWithBlockVariableNotSet);
        if (isSet)
            await SetDefaultMember(held, index, value, context);
        else if (!await LetIntoFormsControl(held, index, value, context.GetText(), context))
            await interpreter.LetDefaultMember(held, index, await ForDefaultOf(held, value, context), context, stmtFrames, expressionExecutor, fromVariable: true);
    }

    // `Set n(1) = x` with n an array of Long or String doesn't compile (measured, #9007). Through a Variant it wasn't measured.
    private static void RefuseSetIntoValues(Vb6Value holder, VBArray array)
    {
        if (!holder.HeldAsVariant && array.ElementType is { } type && VbNumeric.IsDeclarableScalar(type))
            throw new VBCompileErrorException("Object required");
    }

    /// <summary>
    /// <c>Set b(k) = x</c>: the Property Set of the object's default member. Without a default member it's 438. Without a Set it's 450
    /// late-bound, and VB6 doesn't compile it early-bound. A Collection's items can't be Set (all measured, #8369).
    /// </summary>
    private async Task SetDefaultMember(Vb6Value held, List<CallArg> index, Vb6Value value, ParserRuleContext context)
    {
        if (held.Value is VbCollection items)
            throw items.ItemAssigned(held, [.. index.Select(argument => argument.Value)], VbCollection.ItemAssignment.SetIndex);
        if (held.Value is not VbObject obj)
            throw new NotImplementedException("Set through this object's default member is not implemented (#8801)");
        var late = BasicInterpreter.IsLateBound(held);
        // Through an interface, the default member is the interface's.
        var seen = interpreter.ViewOf(held) ?? obj.ClassDef;
        if (seen.PrePass.DefaultMember is not { } byDefault)
            throw new VBRunTimeException(context, VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
        if (byDefault.Kind == PrePass.DefaultMemberKind.Variable)
            throw new NotImplementedException("Set through a default member that is a variable is not implemented (#8801)");
        var name = ReferenceEquals(seen, obj.ClassDef) ? byDefault.Name : VbInterface.MangledName(seen.Name, byDefault.Name);
        var property = obj.ClassDef.PrePass.Properties.GetValueOrDefault(name);
        // One that gives a Variant or an Object is read first, and 424 when that's no object (measured through an interface, #7580).
        if (!late && property?.Set is null && !ReferenceEquals(seen, obj.ClassDef)
            && (property?.Get ?? obj.ClassDef.PrePass.Procedures.GetValueOrDefault(name)) is { } reader && (reader.ReturnsVariant || reader.ReturnsObject)
            && await interpreter.RunProcedure(obj.ClassDef, reader, index, obj.InstanceEnv, held, stmtFrames) is var read
            && !IsObjectReference(read ?? Vb6Value.Variant))
            throw new VBRunTimeException(context, VBStandardError.ObjectRequired);
        if (property?.Set is not { Parameters.Count: > 1 } setter)
            throw late ? new VBRunTimeException(context, VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment)
                : new VBCompileErrorException("Type mismatch");
        await interpreter.RunProcedure(obj.ClassDef, setter, [.. index, new CallArg(value, null)], obj.InstanceEnv, held, stmtFrames);
    }

    /// <summary>
    /// <c>Set b(k) = x</c>, <c>Set bags(0)(k) = x</c> and <c>Set MakeBag()(k) = x</c>, by a bare name. False for an array's own element
    /// and for what isn't handled here.
    /// </summary>
    private async Task<bool> SetThroughIndex(VB6Parser.ICS_S_ProcedureOrArrayCallContext call, Vb6Value value, ParserRuleContext context)
    {
        if (call.ambiguousIdentifier()?.CachedText() is not { } name || call.baseType() is not null || call.typeHint() is not null
            || call.dictionaryCallStmt() is not null || ExpressionExecutor.ParenGroups(call) is not { Count: > 0 } groups
            || groups[^1] is not { } last)
            return false;
        Vb6Value holder;
        List<CallArg> index;
        if (groups.Count > 1)
        {
            index = await expressionExecutor.ResolveCallArgs(last);
            holder = await expressionExecutor.EvaluateButLastIndex(call, groups);
        }
        else if (await interpreter.ReadVariable(currentEnv, name) is (true, var variable))
        {
            if (variable.Value is not VbObject || string.Equals(currentEnv.ReturnName, name, StringComparison.OrdinalIgnoreCase))
                return false;
            holder = variable;
            index = await expressionExecutor.ResolveCallArgs(last);
        }
        else
        {
            // `Set MakeBag(k) = x`: a Function without parameters leaves the index to its result.
            if (!interpreter.TryResolveProcedure(name, currentModule, out _, out var function)
                || function is not { IsFunction: true, Parameters.Count: 0 }
                || !function.ReturnsVariant && !function.ReturnsObject && interpreter.ProjectClassFor(function.ReturnUdtTypeName ?? "") is null)
                return false;
            index = await expressionExecutor.ResolveCallArgs(last);
            holder = await expressionExecutor.EvaluateButLastIndex(call, [null, last]);
        }
        await StoreAtIndex(holder, index, value, isSet: true, copied: false, context);
        return true;
    }

    // `Set t.b(k) = x` and `Set t.v(1)(0) = x`, with t a Type's variable, where the field isn't an array itself.
    private async Task SetThroughField(Vb6Value field, IReadOnlyList<VB6Parser.ArgsCallContext?> groups, Vb6Value value, ParserRuleContext context)
    {
        var index = await expressionExecutor.ResolveCallArgs(groups[^1]
            ?? throw new NotImplementedException("Set through this Type field is not implemented (#3924)"));
        for (var g = 0; g < groups.Count - 1; g++)
            field = await expressionExecutor.IndexUdtField(field, await expressionExecutor.EvaluateDefaultMemberArgs(groups[g]), context);
        await StoreAtIndex(field, index, value, isSet: true, copied: false, context);
    }

    /// <summary>
    /// Whether <paramref name="target"/> is a class's or a form's Variant, <c>h.List</c>, that holds an array. <c>Erase h.List</c> clears the
    /// copy that reading it gives, so nothing the program can see changes (measured, #8369).
    /// </summary>
    private async Task<bool> IsArrayThroughObject(VB6Parser.ValueStmtContext target)
    {
        if (target is not VB6Parser.VsICSContext { } call || call.implicitCallStmt_InStmt().iCS_S_MembersCall() is not { } members
            || members.iCS_S_MemberCall() is not [.., { } last] || MemberHasArgs(last)
            || members.iCS_S_VariableOrProcedureCall() is not { } lead
            || await interpreter.ReadVariable(currentEnv, lead.GetText()) is not (true, { Value: VbObject } receiver))
            return false;
        var chain = members.iCS_S_MemberCall();
        var owner = chain.Length > 1 ? await expressionExecutor.ResolveMemberChain(receiver, chain[..^1], 0, target) : receiver;
        return owner.Value is VbObject obj && obj.ClassDef.PrePass.PublicVariables.Contains(UdtFieldName(last))
            && await interpreter.ReadVariable(obj.InstanceEnv, UdtFieldName(last)) is (true, { Value: VBArray });
    }
}
