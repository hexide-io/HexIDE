using Antlr4.Runtime;
using HexIDE.Runtime.BuiltinControls;

namespace HexIDE.Runtime.Interpreter;

/// <summary>
/// <c>x.P = h</c> without <c>Set</c>, where <c>h</c> holds an object (#8946). The Property Let that takes it decides what it gets: a
/// parameter that is a Variant or any kind of object gets the object, Nothing included, and only one of a plain type gets the default
/// member's value. The same goes for a default property, <c>x = h</c>. Early-bound, VB6 reads that value before anything else of the
/// statement, and an object of another class is 13 there, even where the receiver is Nothing or not made yet. Late-bound the property's
/// own parameter reads it, and an object without one is 13. All measured, native and p-code:
/// docs/vb6-fidelity-oracle/an-object-given-to-a-property-let.md.
/// </summary>
public partial class StatementExecutor
{
    /// <summary>Whether this Let hands its object over unread, and the receiver, where that had to be read to know. <paramref name="worked"/> is one read before.</summary>
    private async ValueTask<(bool, LetReceiver?)> HandsOver(VB6Parser.LetStmtContext context, Vb6Value value, LetReceiver? worked)
    {
        if (!IsGivenWhole(context, value))
            return (false, null);
        var target = context.implicitCallStmt_InStmt();
        if (EndsInBang(target))
            return (false, null);
        if ((target.iCS_S_VariableOrProcedureCall()?.ambiguousIdentifier() ?? target.iCS_S_ProcedureOrArrayCall()?.ambiguousIdentifier()) is { } bare
            && CalledFunction(bare.CachedText(), target.iCS_S_ProcedureOrArrayCall() is not null, out _) is { } called)
            return (HandsOverToResult(called, late: false, value), null);
        if (target.iCS_S_VariableOrProcedureCall() is { } variable)
            return (HandsOverToDefault(currentEnv, variable.ambiguousIdentifier().CachedText(), value), null);
        if (target.iCS_S_ProcedureOrArrayCall() is { } element)
            return (element.ambiguousIdentifier() is { } indexed && HandsOverAtIndex(currentEnv, indexed.CachedText(), value), null);
        if (target.iCS_S_MembersCall() is not { } call)
            return (false, null);

        var members = call.iCS_S_MemberCall();
        var name = UdtFieldName(members[^1]);
        if (call.iCS_S_VariableOrProcedureCall()?.GetText() is { } lead)
        {
            if (TryResolveModuleReceiver(lead, members, out var qualifier, out var first) && members.Length == first + 1)
                return (qualifier.Module is { } module && (IndexGroups(members[first]) is { Count: > 1 } groups
                    ? HandsOverPast(ClassPast(module.ModuleEnv, name, groups, module), value)
                    : module.PrePass.Procedures.GetValueOrDefault(name) is { IsFunction: true } function ? HandsOverToResult(function, late: false, value)
                    : MemberHasArgs(members[first]) ? HandsOverAtIndex(module.ModuleEnv, name, value)
                    : HandsOverToDefault(module.ModuleEnv, name, value)), null);
            if (members.Length == 1 && TryResolveStatementQualifier(lead, out var project) && project.Kind == BasicInterpreter.QualifierKind.Project
                || interpreter.EnumIsQualifier(lead, currentEnv, currentModule))
                return (false, null);
            // A variable's own class tells it without a read, which would make the object of one declared As New.
            if (members.Length == 1 && IndexGroups(members[0]).Count < 2 && interpreter.ExecutionContext.TryInspectVariable(currentEnv, lead, out var own)
                && !BasicInterpreter.IsLateBound(own) && interpreter.ProjectClassFor(own.DeclaredAs ?? "") is { Kind: InterpreterModuleKind.Class, HostedControl: false } view)
            {
                if (view.PrePass.Properties.GetValueOrDefault(name) is { } its)
                    return (HandsOverToProperty(its, view, MemberHasArgs(members[0]), late: false, value), null);
                if (view.PrePass.Procedures.GetValueOrDefault(name) is { IsFunction: true } reader)
                    return (HandsOverToResult(reader, late: false, value), null);
            }
        }
        // So does the class that a Function is declared to return, and the Function runs after that.
        if (IndexGroups(members[^1]).Count < 2 && ClassOfCalled(call, members) is { } returned && returned.PrePass.Properties.GetValueOrDefault(name) is { } theirs)
            return (HandsOverToProperty(theirs, returned, MemberHasArgs(members[^1]), late: false, value), null);
        // Early-bound, the default member is read before the receiver, so that order is given up only where it may be needed: some
        // property of this name can take an object, or a variable of this name can hold one that takes it at an index.
        var late = ReceiverIsLateBound(call, context, out var seen);
        if (seen.Value is VbUdt)
            return (HandsOverToMember(seen, members[^1], name, value), null);
        if (!late && !interpreter.Modules.All.Any(module => MayTakeAnObject(module, name)
            || MemberHasArgs(members[^1]) && (module.PrePass.PublicVariables.Contains(name) || module.PrePass.Procedures.ContainsKey(name))))
            return (false, null);
        var receiver = worked ?? await ReadLetReceiver(call, context);
        // A record's field As Object comes without that.
        if (late && receiver.Holder.DeclaredAs is null && !receiver.Holder.HeldAsVariant && IsObjectReference(receiver.Holder))
            receiver = receiver with { Holder = receiver.Holder.ViewedAs("Object") };
        return (HandsOverToMember(receiver.Holder, receiver.Members[0], name, value), receiver);
    }

    // The procedure of a module, or of the code's own class, that a name stands for here. In its own code a Function's name is its result, and
    // with parentheses it calls itself, a Variant that holds an array by then included (measured, #8946 and #8453). An array of a type doesn't
    // compile there in VB6, and takes the element here.
    private ProcedureInfo? CalledFunction(string name, bool parentheses, out ModuleInfo owner)
    {
        owner = currentModule;
        return (!interpreter.ExecutionContext.TryInspectVariable(currentEnv, name, out var held)
                || parentheses && IsOwnResult(currentEnv, name) && (held.Value is not VBArray || currentEnv.ReturnsVariant))
            && interpreter.TryResolveProcedure(name, currentModule, out owner, out var function) ? function : null;
    }

    // The class that `F()` of `F().P` and `M.F().P` is declared to return.
    private ModuleInfo? ClassOfCalled(VB6Parser.ICS_S_MembersCallContext call, VB6Parser.ICS_S_MemberCallContext[] members)
    {
        var indexed = call.iCS_S_ProcedureOrArrayCall();
        if ((call.iCS_S_VariableOrProcedureCall()?.ambiguousIdentifier() ?? indexed?.ambiguousIdentifier())?.CachedText() is not { } lead)
            return null;
        ProcedureInfo? function;
        IReadOnlyList<VB6Parser.ArgsCallContext?> groups;
        if (members.Length == 1)
            (function, groups) = (CalledFunction(lead, indexed is not null, out _), indexed is null ? [] : ExpressionExecutor.ParenGroups(indexed));
        else if (indexed is null && TryResolveModuleReceiver(lead, members, out var qualifier, out var first) && members.Length == first + 2)
            (function, groups) = (qualifier.Module?.PrePass.Procedures.GetValueOrDefault(UdtFieldName(members[first])), IndexGroups(members[first]));
        else
            return null;
        // With an index that isn't F's own, P is on what the default member gives.
        return function is { IsFunction: true } && (groups.Count == 0 || groups.Count == 1 && (groups[0] is null || function.Parameters.Count > 0))
            && interpreter.ProjectClassFor(function.ReturnUdtTypeName ?? "") is { Kind: InterpreterModuleKind.Class, HostedControl: false } returned ? returned : null;
    }

    // `x.P = Nothing` doesn't compile in VB6, and keeps the error it has here. Parentheses read the default member, `x.P = (o)`,
    // but not of what a Variant holds (measured).
    private static bool IsGivenWhole(VB6Parser.LetStmtContext context, Vb6Value value) => IsObjectReference(value)
        && context.PLUS_EQ() is null && context.MINUS_EQ() is null && !(context.valueStmt() is VB6Parser.VsLiteralContext or VB6Parser.VsStructContext && !value.HeldAsVariant);

    // Whether VB6 finds P of `lead.P`, `lead.M.P` and `.P` as the program runs, as far as it can be told without running anything: the
    // receiver comes first then, and the value is read by the property (measured, #8946). `held` is the receiver, where it was found.
    private bool ReceiverIsLateBound(VB6Parser.ICS_S_MembersCallContext call, ParserRuleContext context, out Vb6Value held)
    {
        held = Vb6Value.Variant;
        var members = call.iCS_S_MemberCall();
        if (call.iCS_S_DictionaryCall() is not null || members.Any(member => ExpressionExecutor.BangOf(member) is not null))
            return false;
        var next = 0;
        var indexed = call.iCS_S_ProcedureOrArrayCall();
        if ((call.iCS_S_VariableOrProcedureCall()?.ambiguousIdentifier() ?? indexed?.ambiguousIdentifier())?.CachedText() is not { } lead)
        {
            if (call.iCS_S_VariableOrProcedureCall() is not null || indexed is not null)
                return false;
            held = WithTargetOrError(context);
        }
        else if (indexed is null && TryResolveModuleReceiver(lead, members, out var qualifier, out var first) && qualifier.Module is { } module)
        {
            if (members.Length <= first + 1)
                return false;
            next = first + 1;
            if (IsLateAt(module.ModuleEnv, UdtFieldName(members[first]), IndexGroups(members[first]), module, out held) is { } known)
                return Known(known, out held);
        }
        else if (IsLateAt(currentEnv, lead, indexed is null ? [] : ExpressionExecutor.ParenGroups(indexed), currentModule, out held) is { } known)
            return Known(known, out held);
        for (; next < members.Length - 1; next++)
        {
            if (IsLate(held))
                return true;
            var name = UdtFieldName(members[next]);
            var groups = IndexGroups(members[next]);
            if (held.Value is VbUdt record && record.TryInspect(name, out var field) && groups.Count == 0)
                held = record.IsObjectField(name) ? field.ViewedAs(record.DeclaredObjectClassOf(name) ?? "Object") : record.IsVariantField(name) ? field.AsVariant() : field;
            else if (held.Value is VbObject obj && VbInterface.ResolveMember(held, obj, name) is { } own)
            {
                if (IsLateAt(obj.InstanceEnv, own, groups, obj.ClassDef, out held) is { } known)
                    return Known(known, out held);
            }
            else
                return Known(false, out held);
        }
        return IsLate(held);

        // A UserControl's own members are found late through As Control.
        static bool IsLate(Vb6Value held) => held.Value is not (VbUdt or VBArray) && (BasicInterpreter.CallsLateBound(held)
            || string.Equals(held.DeclaredAs, "Control", StringComparison.OrdinalIgnoreCase));

        static bool Known(bool late, out Vb6Value held)
        {
            held = Vb6Value.Variant;
            return late;
        }

        // Null where it's a variable without an index, which `held` is then.
        bool? IsLateAt(ExecutionEnvironment env, string name, IReadOnlyList<VB6Parser.ArgsCallContext?> groups, ModuleInfo module, out Vb6Value held)
        {
            if (interpreter.ExecutionContext.TryInspectVariable(env, name, out held))
                return groups.Count == 0 ? null : held.Value switch
                {
                    VBArray { ObjectElementView: null or "Object" } array => array.ElementType is not { } type || type == Vb6Value.ValueType.Object
                        || type == Vb6Value.ValueType.EmptyVariant,
                    VBArray array => groups.Count > 1 && interpreter.ProjectClassFor(array.DeclaredClass ?? "") is not null && ClassPast(array.DeclaredClass, groups.Count - 1) is null,
                    VbCollection => true,
                    VbObject => IsLate(held) || ClassPast(held.DeclaredAs, groups.Count) is null,
                    _ => false,
                };
            var reader = (interpreter.TryResolveProcedure(name, module, out _, out var function) ? function : null)
                ?? (interpreter.TryResolveProperty(name, module, out _, out var property) ? property.Get : null);
            return reader is { IsFunction: true } && (reader.ReturnsObject || reader.ReturnsVariant);
        }
    }

    private bool HandsOverToMember(Vb6Value holder, VB6Parser.ICS_S_MemberCallContext member, string name, Vb6Value given)
    {
        var indexed = MemberHasArgs(member);
        if (holder.Value is VBUserControl.Extender extender)
            holder = extender.ResolveOwnMember(name, PlacedUserControlMembers.Access.Let) ?? holder;
        holder = PlacedUserControlMembers.Resolve(holder, name, PlacedUserControlMembers.Access.Let);
        var late = BasicInterpreter.CallsLateBound(holder);
        if (holder.Value is VbUdt record)
            return HandsOverToField(record, member, name, given);
        // `v.P` with a number in v is 424, before the value is read.
        if (late && BasicInterpreter.IsNoObject(holder))
            return true;
        // Nothing has no member: 91, and early-bound the default member is read before that for a plain type.
        if (holder.Value is null && holder.Type == Vb6Value.ValueType.Object)
            return late || interpreter.ProjectClassFor(holder.DeclaredAs ?? "") is { } declared
                && declared.PrePass.Properties.GetValueOrDefault(name) is { } its && HandsOverToProperty(its, declared, indexed, late, given);
        if (holder.Value is not VbObject obj)
            return false;
        // No such member is 438 without the default member being read.
        var through = VbInterface.LateView(holder);
        if (PlacedUserControlMembers.IsLateBoundClass(holder, obj) && (through is not null || !obj.ClassDef.PrePass.PublicVariables.Contains(name))
            && !PublicMember(obj, name, through).Any)
            return true;
        // Through an interface the class's Let is found though it's Private, and it takes the object or refuses it, as does a member with no Let (measured, #7865).
        if (through is not null)
            return true;
        if (!late && IndexGroups(member) is { Count: > 1 } groups)
            return HandsOverPast(ClassPast(holder, obj, name, groups), given);
        // An index goes to what a public variable holds.
        if (indexed && obj.ClassDef.PrePass.PublicVariables.Contains(name))
            return late ? FoundByName(holder, obj, name) : HandsOverAtIndex(obj.InstanceEnv, name, given);
        if (VbInterface.ResolveMember(holder, obj, name) is not { } own)
            return false;
        // What a Function returns takes the value as what a Property Get returns does (measured).
        if (obj.ClassDef.PrePass.Procedures.GetValueOrDefault(own) is { IsFunction: true } function)
            return late ? PlacedUserControlMembers.IsPublic(function) : HandsOverToResult(function, late, given);
        return obj.ClassDef.PrePass.Properties.GetValueOrDefault(own) is { } property
            && HandsOverToProperty(property, obj.ClassDef, indexed, late, given);
    }

    // `t.b = h`, `t.b("k") = h` and `t.a(1) = h`, with t a Type's variable: the field's declaration tells, as a variable's does (measured).
    private bool HandsOverToField(VbUdt record, VB6Parser.ICS_S_MemberCallContext member, string name, Vb6Value given)
    {
        if (!record.TryInspect(name, out var field))
            return false;
        var groups = IndexGroups(member).Count;
        var declared = record.DeclaredObjectClassOf(name);
        if (field.Value is VBArray array)
        {
            if (array.ObjectElementView is null && groups < 2)
                return false;
            (declared, groups) = (array.DeclaredClass, groups - 1);
            if (groups < 0)
                return false;
        }
        else if (groups == 0 ? !record.IsObjectField(name) : !record.IsObjectField(name) && !(record.IsVariantField(name) && field.Value is VbObject))
            return false;
        var view = ClassPast(declared, groups - 1);
        return groups == 0 ? view is null || TakesOrHasNoDefault(view, given) : HandsOverPast(view, given);
    }

    // The property's own Let, or, where it has none with room for the index, the default member of what its Get returns.
    private bool HandsOverToProperty(PropertyInfo property, ModuleInfo module, bool indexed, bool late, Vb6Value? given = null)
    {
        if (property.Let is { } letter && !(indexed && letter.Parameters.Count == 1) && (!late || PlacedUserControlMembers.IsPublic(letter)))
            return late || TakesAnObject(letter, module, given);
        return property.Get is { } getter && HandsOverToResult(getter, late, given);
    }

    private bool HandsOverToResult(ProcedureInfo reader, bool late, Vb6Value? given = null) =>
        interpreter.ProjectClassFor(reader.ReturnUdtTypeName ?? "") is { } returned
            ? late || (given is { } whole ? TakesOrHasNoDefault(returned, whole) : DefaultTakesAnObject(returned))
            : reader.ReturnsObject || reader.ReturnsVariant;

    private bool MayTakeAnObject(ModuleInfo module, string name) => module.PrePass.Properties.GetValueOrDefault(name) is { } property
        ? HandsOverToProperty(property, module, indexed: false, late: false) || HandsOverToProperty(property, module, indexed: true, late: false)
        : module.PrePass.Procedures.GetValueOrDefault(name) is { IsFunction: true } function && HandsOverToResult(function, late: false);

    // `x = h`: the default member of the variable's declared type, or for As Object that of what it holds.
    private bool HandsOverToDefault(ExecutionEnvironment env, string name, Vb6Value given)
    {
        var state = interpreter.ExecutionContext.State;
        if (!env.TryGetVariableLocation(name, out var slot) || !IsObjectVariable(env, name, slot)
            || !interpreter.ExecutionContext.TryInspectVariable(env, name, out var held) || !IsObjectReference(held))
            return false;
        var declared = IsOwnResult(env, name) ? env.ReturnClass : env.ObjectParameters.Contains(name) ? "Object" : state.DeclaredViewOf(slot);
        if (interpreter.ProjectClassFor(declared ?? "") is { } view)
            return TakesOrHasNoDefault(view, given);
        // Nothing is 91 and a class without a default member 438, neither of which reads the value.
        return string.Equals(held.DeclaredAs, "Object", StringComparison.OrdinalIgnoreCase)
            && (held.Value is null || held.Value is VbObject { ClassDef.Kind: InterpreterModuleKind.Class } obj && LetsDefaultLate(interpreter.ViewOf(held) ?? obj.ClassDef));
    }

    // `v = h` in a procedure with `v As Variant` ByRef, given a variable declared as an object. The value is read, since v is a Variant, and
    // then VB6 gives it to the default member of the object, which stays (measured, #8946), whether that variable is Dim's, a ByVal parameter or a Function's own name (#7865).
    private bool SharesObjectVariable(ExecutionEnvironment env, string name, int slot) =>
        env.VariantParameters.Contains(name) && !env.ObjectParameters.Contains(name) && !interpreter.ExecutionContext.State.IsVariant(slot)
        && interpreter.ExecutionContext.State.ObjectTypeOf(slot) is not null;

    private static bool IsOwnResult(ExecutionEnvironment env, string name) => string.Equals(name, env.ReturnName, StringComparison.OrdinalIgnoreCase);

    // `a(1) = h` and `b("k") = h`. In an array As Object the element decides, once its index is known (LetIntoElementObject). A variable's
    // class tells, also where it's Nothing or declared As New and not made yet. Late-bound, the object it holds does (ForIndexOf).
    private bool HandsOverAtIndex(ExecutionEnvironment env, string name, Vb6Value given)
    {
        if (!interpreter.ExecutionContext.TryInspectVariable(env, name, out var held))
            return false;
        // An item is read-only, and VB6 says so without reading the value (measured, #7580).
        if (held.Value is VbCollection)
            return true;
        if (held.Value is VBArray array)
            return array.ObjectElementView is not null
                && (array.DeclaredClass is not { } elementClass || TakesOrHasNoDefault(interpreter.ProjectClassFor(elementClass), given));
        if (BasicInterpreter.IsLateBound(held))
            return held.Value is VbObject late ? DefaultLet(interpreter.ViewOf(held) ?? late.ClassDef) is not null : held.Value is null && held.Type == Vb6Value.ValueType.Object;
        var view = interpreter.ProjectClassFor(held.DeclaredAs ?? "") ?? (held.Value as VbObject)?.ClassDef;
        // Through an interface whose default member has no Let, the statement fails without reading it (measured, #7580).
        return DefaultTakesAnObject(view, given) || DefaultLet(view) is null && held.Value is VbObject { ClassDef: var own } && !ReferenceEquals(own, view);
    }

    private static List<VB6Parser.ArgsCallContext?> IndexGroups(VB6Parser.ICS_S_MemberCallContext member) =>
        member.iCS_S_ProcedureOrArrayCall() is { } call ? ExpressionExecutor.ParenGroups(call) : [];

    private bool HandsOverPast(ModuleInfo? declared, Vb6Value given) => declared is null || DefaultTakesAnObject(declared, given);

    /// <summary>
    /// The class declared for what the last of <paramref name="groups"/> stands on, in <c>a(0)("x") = h</c> and <c>F(1)(2)("x") = h</c>, or null
    /// where VB6 finds that out as the program runs. Declared, the value is made ready first, and late-bound last (measured, #8946).
    /// </summary>
    private ModuleInfo? ClassPast(ExecutionEnvironment env, string name, IReadOnlyList<VB6Parser.ArgsCallContext?> groups, ModuleInfo module)
    {
        if (!string.Equals(name, env.ReturnName, StringComparison.OrdinalIgnoreCase)
            && interpreter.ExecutionContext.TryInspectVariable(env, name, out var held))
            return held.Value is VBArray array ? ClassPast(array.DeclaredClass, groups.Count - 2)
                : BasicInterpreter.IsLateBound(held) ? null : ClassPast(held.DeclaredAs, groups.Count - 1);
        return interpreter.TryResolveProcedure(name, module, out _, out var function) ? ClassPast(function, groups)
            : interpreter.TryResolveProperty(name, module, out _, out var property) && property.Get is { } getter ? ClassPast(getter, groups) : null;
    }

    // The first group is the Function's own where it takes arguments, or is empty.
    private ModuleInfo? ClassPast(ProcedureInfo reader, IReadOnlyList<VB6Parser.ArgsCallContext?> groups) =>
        ClassPast(reader.ReturnUdtTypeName, groups.Count - 1 - (reader.Parameters.Count > 0 || groups[0] is null ? 1 : 0) - (reader.ReturnType.IsArray ? 1 : 0));

    // `sh(1)("x")` with `sh As Shelf`: what the default member of Shelf is declared to return, for each group before the last.
    private ModuleInfo? ClassPast(string? declared, int groups)
    {
        var view = interpreter.ProjectClassFor(declared ?? "");
        for (; view is not null && groups > 0; groups--)
            view = interpreter.ProjectClassFor(view.PrePass.DefaultMember switch
            {
                { Kind: PrePass.DefaultMemberKind.Property } byDefault => view.PrePass.Properties.GetValueOrDefault(byDefault.Name)?.Get?.ReturnUdtTypeName,
                { Kind: PrePass.DefaultMemberKind.Function } byDefault => view.PrePass.Procedures.GetValueOrDefault(byDefault.Name)?.ReturnUdtTypeName,
                _ => null,
            } ?? "");
        return view;
    }

    // The same for `x.M(1)("x")`.
    private ModuleInfo? ClassPast(Vb6Value receiver, VbObject obj, string name, IReadOnlyList<VB6Parser.ArgsCallContext?> groups)
    {
        if (BasicInterpreter.CallsLateBound(receiver) || VbInterface.ResolveMember(receiver, obj, name) is not { } own)
            return null;
        var declared = obj.ClassDef.PrePass;
        return declared.PublicVariables.Contains(own) ? ClassPast(obj.InstanceEnv, own, groups, obj.ClassDef)
            : (declared.Properties.GetValueOrDefault(own)?.Get ?? declared.Procedures.GetValueOrDefault(own)) is { } reader ? ClassPast(reader, groups) : null;
    }

    /// <summary>What the default member of <paramref name="held"/> gets with an index, where the value is an object that hasn't been read.</summary>
    private async ValueTask<Vb6Value> ForIndexOf(Vb6Value held, Vb6Value value, ParserRuleContext context)
    {
        if (held.Value is null || !IsObjectReference(value) || context is not VB6Parser.LetStmtContext statement)
            return value;
        if (held.Value is VbObject obj && interpreter.DefaultMemberOf(held, obj) is { Kind: PrePass.DefaultMemberKind.Property } member
            && obj.ClassDef.PrePass.Properties.GetValueOrDefault(member.Name)?.Let is { } letter)
        {
            if (BasicInterpreter.IsLateBound(held))
                return GivenLate(letter, obj.ClassDef, value, context);
            if (TakesAnObject(letter, obj.ClassDef))
                return value;
        }
        // Through an interface whose default member has no Let, the statement fails without reading it (measured, #7580).
        else if (held.Value is VbObject seen && !BasicInterpreter.IsLateBound(held)
            && interpreter.ProjectClassFor(held.DeclaredAs ?? "") is { } view && !ReferenceEquals(view, seen.ClassDef))
            return value;
        return await LetValue(statement, evaluated: value);
    }

    // `given` is the object, where the Let is known early: one of another class is 13 before anything else of the statement (measured).
    private bool TakesAnObject(ProcedureInfo letter, ModuleInfo module, Vb6Value? given = null)
    {
        if (letter.Parameters is not [.., var value])
            return false;
        if (value.ReadsAsVariant)
            return true;
        if (interpreter.ObjectTypeOf(value, module) is not { } type)
            return false;
        return given is not { Value: not null } whole || type.Takes(whole) ? true : throw new VBRunTimeException(VBStandardError.TypeMismatch);
    }

    private ProcedureInfo? DefaultLet(ModuleInfo? module) =>
        module?.PrePass.DefaultMember is { Kind: PrePass.DefaultMemberKind.Property } byDefault
            ? module.PrePass.Properties.GetValueOrDefault(byDefault.Name)?.Let : null;

    private bool DefaultTakesAnObject(ModuleInfo? module, Vb6Value? given = null) =>
        DefaultLet(module) is { } letter && TakesAnObject(letter, module!, given);

    // A class without a default member is 438 before the value is read (measured). Where it's a public variable, the store tells (LetClassDefault).
    private bool TakesOrHasNoDefault(ModuleInfo? module, Vb6Value given) => DefaultTakesAnObject(module, given)
        || module is { Kind: InterpreterModuleKind.Class, PrePass.DefaultMember: null or { Kind: PrePass.DefaultMemberKind.Variable } };

    private bool LetsDefaultLate(ModuleInfo module) => module.PrePass.DefaultMember is null || DefaultLet(module) is not null;

    /// <summary>
    /// The value for the default member of <paramref name="held"/>, where the Let handed its object over before that was known: the object
    /// itself, unless a plain variable or a member without a Let is to take it. Through <paramref name="view"/>, an interface, that's the
    /// interface's default member (measured, #7580).
    /// </summary>
    private async ValueTask<Vb6Value> ForDefaultOf(Vb6Value held, Vb6Value value, ParserRuleContext context, ModuleInfo? view = null)
    {
        if (!IsObjectReference(value) || held.Value is null || context is not VB6Parser.LetStmtContext statement)
            return value;
        if (held.Value is VbObject { ClassDef.Kind: InterpreterModuleKind.Class } obj)
        {
            // What an Object or a Variant was given an interface as, it still is (measured, #7865).
            var seen = view ?? interpreter.ViewOf(held) ?? obj.ClassDef;
            if (view is null || ReferenceEquals(seen, obj.ClassDef) ? seen.PrePass.DefaultMember is null || DefaultLet(seen) is not null : TakesOrHasNoDefault(seen, value))
                return value;
        }
        return await LetValue(statement, evaluated: value);
    }

    /// <summary>What a Property Let found as the program runs gets. An object without a value is 13 for a plain parameter. Measured for
    /// Nothing, a class without a default member, a Collection and a form; App, Screen and Clipboard are reasoned.</summary>
    private Vb6Value GivenLate(ProcedureInfo letter, ModuleInfo module, Vb6Value value, ParserRuleContext context) =>
        IsObjectReference(value) && value.Value is null or VbCollection or VbApp or VbScreen or VbClipboard
            or VbObject { ClassDef.PrePass.DeclaresDefaultMember: false } && !TakesAnObject(letter, module)
            ? throw new VBRunTimeException(context, VBStandardError.TypeMismatch) : value;
}
