using Antlr4.Runtime;

namespace HexIDE.Runtime.Interpreter;

/// <summary>
/// Storing in a class's member that has no accessor for it. Where there's a Get, VB6 runs it, and what it returns takes the
/// value. Late-bound, through an Object or a Variant, VB6 asks the object for the member as the statement runs, and what it finds
/// there decides what happens. Early-bound, some of that is a compile error, which HexIDE raises as it reaches the statement.
/// Every branch below was measured (#7910), native and p-code, unless it says otherwise.
/// </summary>
public partial class StatementExecutor
{
    // Public members only: a Private or a Friend one isn't there to be found, even by the class's own code (#6826).
    // Through an interface, what the interface declares.
    private static (ProcedureInfo? Getter, bool IsProperty, bool Any) PublicMember(VbObject obj, string name, ModuleInfo? through = null)
    {
        if (through is not null)
            return VbInterface.MembersThrough(through, obj, name) is var (implemented, method) && implemented?.Get is { } get
                ? (get, true, true) : (method, false, method is not null || implemented is not null);
        var declared = obj.ClassDef.PrePass;
        var property = declared.Properties.GetValueOrDefault(name);
        if (PlacedUserControlMembers.IsPublic(property?.Get))
            return (property!.Get, true, true);
        if (declared.Procedures.GetValueOrDefault(name) is { } procedure && PlacedUserControlMembers.IsPublic(procedure))
            return (procedure, false, true);
        return (null, false, PlacedUserControlMembers.IsPublic(property?.Let) || PlacedUserControlMembers.IsPublic(property?.Set));
    }

    /// <summary>
    /// <c>o.M = value</c> and <c>o.M(args) = value</c>. False where the ordinary store does it: M is a Public Property Let, or a
    /// Public variable.
    /// </summary>
    private async Task<bool> LetLateBoundMember(Vb6Value receiver, VbObject obj, VB6Parser.ICS_S_MemberCallContext member,
        Vb6Value value, ParserRuleContext context)
    {
        var name = UdtFieldName(member);
        // A Let without room for the index leaves it to what a Get without parameters gives, as having no Let does (measured, #8230).
        var through = VbInterface.LateView(receiver);
        var accessors = through is null ? obj.ClassDef.PrePass.Properties.GetValueOrDefault(name) : VbInterface.MembersThrough(through, obj, name).Property;
        var lets = through is null ? PlacedUserControlMembers.IsPublic(accessors?.Let) : accessors?.Let is not null;
        if (through is null && !FoundByName(receiver, obj, name)
            || lets && !(MemberHasArgs(member) && accessors is { Let.Parameters.Count: 1, Get.Parameters.Count: 0 }))
            return false;
        if (through is null && obj.ClassDef.PrePass.PublicVariables.Contains(name))
        {
            // An index goes to the object the variable holds, as one given to a Get's result does (measured, #8230).
            if (!MemberHasArgs(member) || member.iCS_S_ProcedureOrArrayCall().argsCall() is not [var fieldIndex]
                || await interpreter.ReadVariable(obj.InstanceEnv, name) is not (true, var kept))
                return false;
            await LetIntoResult(kept, null, await expressionExecutor.ResolveCallArgs(fieldIndex), value, late: true, null, member.GetText(), context);
            return true;
        }

        // With no Let to take the value, the Get is run for an object whose default member can.
        var (getter, isProperty, any) = PublicMember(obj, name, through);
        if (!any)
            throw new VBRunTimeException(context, VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
        var indexed = MemberHasArgs(member);
        var called = indexed || IndexGroups(member) is [null];
        if (getter is null || !called && (!isProperty || getter.Parameters.Any(p => p is { Optional: false, ParamArray: false })))
            throw new VBRunTimeException(context, VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment);
        var given = GivenArguments(member);
        if (called && getter.Parameters.Count > 0 && given < getter.Parameters.Count(p => p is { Optional: false, ParamArray: false }))
            throw new VBRunTimeException(context, VBStandardError.ArgumentNotOptionalOrInvalidPropertyAssignment);
        if (indexed && getter.Parameters.Count > 0 && given > getter.Parameters.Count && !getter.Parameters[^1].ParamArray)
            throw new VBRunTimeException(context, VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment);
        List<CallArg> args = [];
        if (indexed)
        {
            if (member.iCS_S_ProcedureOrArrayCall().argsCall() is not [var only])
                throw new NotImplementedException("This indexed Property Let assignment is not implemented (#177)");
            args = await expressionExecutor.ResolveCallArgs(only, parameters: getter.Parameters, late: true);
        }
        // A Get that takes no index leaves it for what it returns: `o.Items(1) = 5`. A Function leaves it only to be read with.
        var takesIndex = getter.Parameters.Count > 0;
        var left = takesIndex ? [] : args;
        var held = await Run() ?? Vb6Value.Variant;
        // VB6 runs an indexed Get a second time before it gives up, as #4906 found for a default member.
        await LetIntoResult(held, interpreter.ProjectClassFor(getter.ReturnUdtTypeName ?? ""), left, value, late: true,
            called && isProperty ? Run : null, member.GetText(), context, letsDefault: isProperty || left.Count == 0);
        return true;

        Task<Vb6Value?> Run() =>
            interpreter.RunProcedure(obj.ClassDef, getter, takesIndex ? args : [], obj.InstanceEnv, receiver, stmtFrames);
    }

    /// <summary>
    /// The same through a variable of the class's own type, or of an interface it implements. False where the ordinary store does
    /// it: M has a Property Let, or is a variable.
    /// </summary>
    private async Task<bool> LetEarlyBoundMember(Vb6Value receiver, VbObject obj, VB6Parser.ICS_S_MemberCallContext member,
        Vb6Value value, ParserRuleContext context)
    {
        if (EarlyBoundReader(receiver, obj, member, context, property => property.Let) is not { } reader)
            return false;
        var (getter, isProperty, view, run) = reader;
        if (view is null && !getter.ReturnsVariant && !getter.ReturnsObject)
            throw new VBCompileErrorException(isProperty ? "Can't assign to read-only property" : NotAnObjectsFunction);
        VB6Parser.ArgsCallContext? index = null;
        if (MemberHasArgs(member))
            index = member.iCS_S_ProcedureOrArrayCall().argsCall() is [var only] ? only
                : throw new NotImplementedException("This indexed Property Let assignment is not implemented (#177)");
        await LetIntoReader(getter, view, run, index, value, member.GetText(), context);
        return true;
    }

    private const string NotAnObjectsFunction = "Function call on left-hand side of assignment must return Variant or Object";

    /// <summary>
    /// <c>F = value</c>, <c>F() = value</c> and <c>F(args) = value</c> outside F, also as <c>M.F</c>, with F a module's Function or one of the
    /// code's own class: F runs, and what it returns takes the value through its default member (measured, #8946). False for a Type or
    /// a library's class, which weren't measured.
    /// </summary>
    private async Task<bool> LetIntoFunction(ModuleInfo owner, ProcedureInfo function, VB6Parser.ArgsCallContext? index, Vb6Value value, string target,
        ParserRuleContext context)
    {
        if (!function.IsFunction)
            throw new VBCompileErrorException("Expected Function or variable");
        var view = interpreter.ProjectClassFor(function.ReturnUdtTypeName ?? "");
        if (view is null && !function.ReturnsVariant && !function.ReturnsObject)
            return function.ReturnUdtTypeName is not null ? false : throw new VBCompileErrorException(NotAnObjectsFunction);
        if ((index?.argCall().Length ?? 0) < function.Parameters.Count(p => p is { Optional: false, ParamArray: false }))
            throw new VBCompileErrorException("Argument not optional");
        await LetIntoReader(function, view, args => interpreter.RunNamed(owner, function, args, currentEnv, stmtFrames), index, value, target, context);
        return true;
    }

    private async Task LetIntoReader(ProcedureInfo getter, ModuleInfo? view, Func<List<CallArg>, Task<Vb6Value?>> run, VB6Parser.ArgsCallContext? index,
        Vb6Value value, string target, ParserRuleContext context)
    {
        var args = index is null ? [] : await expressionExecutor.ResolveCallArgs(index, parameters: getter.Parameters);
        var takesIndex = getter.Parameters.Count > 0;
        // VB6 knows what a class's own default takes before any of it runs.
        if (view?.PrePass.DefaultMember is { Kind: PrePass.DefaultMemberKind.Property } byDefault && (takesIndex || args.Count == 0))
        {
            if (DefaultNeedsArgument(view))
                throw new VBCompileErrorException("Argument not optional");
            if (view.PrePass.Properties.GetValueOrDefault(byDefault.Name)?.Let is null)
                throw new VBCompileErrorException("Invalid use of property");
        }
        await LetIntoResult(await run(takesIndex ? args : []) ?? Vb6Value.Variant, view, takesIndex ? [] : args, value, late: false,
            null, target, context);
    }

    /// <summary>
    /// Refuses <c>Set c.M = value</c> where M has no Property Set, through the class's own type or an interface. One that returns an
    /// Object or a Variant is run first.
    /// </summary>
    private async Task RefuseEarlyBoundSet(Vb6Value receiver, VbObject obj, VB6Parser.ICS_S_MemberCallContext member,
        ParserRuleContext context)
    {
        if (EarlyBoundReader(receiver, obj, member, context, property => property.Set) is not { } reader)
            return;
        if (reader.View is not null || !reader.Getter.ReturnsVariant && !reader.Getter.ReturnsObject)
            throw new VBCompileErrorException("Invalid use of property");
        List<CallArg> args = [];
        if (reader.Getter.Parameters.Count > 0 && MemberHasArgs(member)
            && member.iCS_S_ProcedureOrArrayCall().argsCall() is [var only])
            args = await expressionExecutor.ResolveCallArgs(only, parameters: reader.Getter.Parameters);
        var held = await reader.Run(args) ?? Vb6Value.Variant;
        // Measured for an object and for a value. Nothing is reasoned: it's what reading through it raises.
        var isObject = IsObjectReference(held) || held.Type == Vb6Value.ValueType.Nothing;
        throw new VBRunTimeException(context, !isObject ? VBStandardError.ObjectRequired
            : held.Value is null ? VBStandardError.ObjectVariableOrWithBlockVariableNotSet
            : VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment);
    }

    private sealed record MemberReader(ProcedureInfo Getter, bool IsProperty, ModuleInfo? View, Func<List<CallArg>, Task<Vb6Value?>> Run);

    /// <summary>
    /// The Get or the Function that a store into <paramref name="member"/> runs, early-bound, or null where the ordinary store does
    /// it. A name the class doesn't declare is the compile error, whatever other modules call theirs.
    /// </summary>
    private MemberReader? EarlyBoundReader(Vb6Value receiver, VbObject obj, VB6Parser.ICS_S_MemberCallContext member,
        ParserRuleContext context, Func<PropertyInfo, ProcedureInfo?> accessorOf)
    {
        var written = UdtFieldName(member);
        RefuseHiddenOnForm(receiver, obj, written, accessorOf);
        if (obj.ClassDef is not { Kind: InterpreterModuleKind.Class, HostedControl: false } || BasicInterpreter.IsLateBound(receiver))
            return null;
        var name = VbInterface.ResolveMember(receiver, obj, written);
        var declared = obj.ClassDef.PrePass;
        if (name is null || !PlacedUserControlMembers.Declares(obj, name))
            throw receiver.DeclaredAs is { } type && interpreter.ProjectClassFor(type) is not null
                ? new VBMethodOrDataMemberNotFoundException(written, receiver.Type)
                : BasicInterpreter.NoSuchMember(receiver, obj, written, context);
        var property = declared.Properties.GetValueOrDefault(name);
        var getter = property is null ? declared.Procedures.GetValueOrDefault(name) : property.Get;
        if (property is null && getter is null)
            return null;
        // Through an interface, its own declaration tells what there is. The class may have a Let it doesn't (measured, #7580). For the class, its
        // accessors for the interface are Private by custom.
        var own = ReferenceEquals(name, written);
        var asInterface = !own ? interpreter.ProjectClassFor(receiver.DeclaredAs ?? "")?.PrePass.Properties.GetValueOrDefault(written) : null;
        // A Private one isn't there, inside the class itself too: `Me.P = 5` doesn't compile, only `P = 5` does (measured, #7580).
        if (property is not null && accessorOf(asInterface ?? property) is { } accessor)
            return own && accessor.IsPrivate ? throw new VBMethodOrDataMemberNotFoundException(written, receiver.Type) : null;
        if (getter is null)
            throw new VBCompileErrorException("Invalid use of property");
        var needed = getter.Parameters.Count(p => p is { Optional: false, ParamArray: false });
        if (property is null && !getter.IsFunction)
            throw new VBCompileErrorException(GivenArguments(member) < needed ? "Argument not optional" : "Expected Function or variable");
        var view = interpreter.ProjectClassFor(getter.ReturnUdtTypeName ?? "");
        // A Type, an array or a library's class, which weren't measured, go on to the ordinary store, which refuses them.
        if (view is null && !getter.ReturnsVariant && !getter.ReturnsObject
            && (getter.ReturnUdtTypeName is not null || getter.ReturnType.IsArray || !VbNumeric.IsDeclarableScalar(getter.ReturnType)))
            return null;
        if (GivenArguments(member) < needed)
            throw new VBCompileErrorException("Argument not optional");
        return new(getter, property is not null, view,
            args => interpreter.RunProcedure(obj.ClassDef, getter, args, obj.InstanceEnv, receiver, stmtFrames));
    }

    // A form's Private Let or Set isn't there for other code, as a class's isn't (measured, #7580).
    private void RefuseHiddenOnForm(Vb6Value receiver, VbObject obj, string name, Func<PropertyInfo, ProcedureInfo?> accessorOf)
    {
        if (obj.ClassDef.Kind == InterpreterModuleKind.Form && !BasicInterpreter.IsLateBound(receiver)
            && obj.ClassDef.PrePass.Properties.GetValueOrDefault(name) is { } property && IsHiddenFromHere(accessorOf(property), obj.ClassDef))
            throw new VBMethodOrDataMemberNotFoundException(name, receiver.Type);
    }

    private static int GivenArguments(VB6Parser.ICS_S_MemberCallContext member) =>
        MemberHasArgs(member) && member.iCS_S_ProcedureOrArrayCall()?.argsCall() is [var first, ..] ? first.argCall().Length : 0;

    /// <summary>
    /// Stores <paramref name="value"/> in what a Get or a Function returned, through that object's default member.
    /// </summary>
    /// <param name="held">What was returned.</param>
    /// <param name="view">The class or interface it's declared to return, whose default member it is; null for a Variant or an
    /// Object, which take the object's own.</param>
    /// <param name="left">The arguments the Get didn't take, which go to the default member.</param>
    /// <param name="late">Whether the Get was found late-bound.</param>
    /// <param name="again">Runs the Get once more before a 438, or null.</param>
    /// <param name="letsDefault">False where the default member is only read: late-bound, a Function's leftover arguments.</param>
    private async Task LetIntoResult(Vb6Value held, ModuleInfo? view, List<CallArg> left, Vb6Value value, bool late,
        Func<Task<Vb6Value?>>? again, string target, ParserRuleContext context, bool letsDefault = true)
    {
        // A copy of the array, so the index is checked and nothing else changes (measured, #8369).
        if (!late && left.Count > 0 && held.Value is VBArray)
        {
            await StoreAtIndex(held, left, value, isSet: false, copied: true, context);
            return;
        }
        if (!IsObjectReference(held) && held.Type != Vb6Value.ValueType.Nothing)
            throw new VBRunTimeException(context, late ? VBStandardError.ObjectNotACollection
                : left.Count > 0 ? VBStandardError.TypeMismatch : VBStandardError.ObjectRequired);
        if (held.Value is null && !late)
            throw new VBRunTimeException(context, VBStandardError.ObjectVariableOrWithBlockVariableNotSet);
        var obj = held.Value as VbObject;
        var seen = view ?? interpreter.ViewOf(held) ?? obj?.ClassDef;
        if (held.Value is null || obj is not null && seen!.PrePass.DefaultMember is null)
        {
            if (again is not null)
                await again();
            throw new VBRunTimeException(context, VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
        }
        // A Collection's Item can't be assigned (measured, #8230).
        if (late && left.Count > 0 && held.Value is VbCollection)
        {
            if (again is not null)
                await again();
            throw new VBRunTimeException(context, VBStandardError.ObjectNotACollection);
        }
        if (obj is null || seen!.PrePass.DefaultMember is not { Kind: PrePass.DefaultMemberKind.Property } byDefault)
        {
            if (left.Count > 0 && view is not null && !late)
                throw new VBRunTimeException(context, VBStandardError.TypeMismatch);
            value = await ForDefaultOf(held, value, context, left.Count == 0 ? view : null);
            if (left.Count > 0)
                await interpreter.LetDefaultMember(held, left, value, context, stmtFrames, expressionExecutor, fromVariable: true);
            else if (!await LetClassDefault(held, value, earlyBound: false, context, view?.Name))
                RefuseLetIntoObject(held, target, context);
            return;
        }

        var accessors = seen.PrePass.Properties.GetValueOrDefault(byDefault.Name);
        var own = obj.ClassDef.PrePass.Properties.GetValueOrDefault(ReferenceEquals(seen, obj.ClassDef)
            ? byDefault.Name : VbInterface.MangledName(seen.Name, byDefault.Name));
        if (letsDefault && Shown(accessors?.Let) && own?.Let is { } letter)
        {
            if (left.Count == 0 && letter.Parameters.SkipLast(1).Any(p => p is { Optional: false, ParamArray: false }))
                throw new VBRunTimeException(context, VBStandardError.ArgumentNotOptionalOrInvalidPropertyAssignment);
            if (left.Count == 0 || letter.Parameters.Count > 1)
            {
                if (late || view is null)
                    value = GivenLate(letter, obj.ClassDef, value, context);
                await interpreter.RunProcedure(obj.ClassDef, letter, [.. left, new CallArg(value, null)], obj.InstanceEnv, held, stmtFrames);
                return;
            }
        }
        // No Let that can take it, so the default's own Get is run, and what that returns can't take it either.
        if (Shown(accessors?.Get) && own?.Get is { } reader)
        {
            var takesIndex = reader.Parameters.Count > 0;
            if (left.Count == 0 && reader.Parameters.Any(p => p is { Optional: false, ParamArray: false }))
                throw new VBRunTimeException(context, VBStandardError.ArgumentNotOptionalOrInvalidPropertyAssignment);
            var inner = await interpreter.RunProcedure(obj.ClassDef, reader, takesIndex ? left : [], obj.InstanceEnv, held, stmtFrames)
                ?? Vb6Value.Variant;
            if (IsObjectReference(inner) && inner.Value is not null)
            {
                await LetIntoResult(inner, null, takesIndex ? [] : left, value, late: true, null, target, context);
                return;
            }
            throw new VBRunTimeException(context, left.Count > 0 && view is not null && !late
                ? VBStandardError.TypeMismatch : VBStandardError.ObjectNotACollection);
        }
        throw new VBRunTimeException(context, VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment);

        // A result declared as the class shows its Friend members too, early-bound. Any other shows only its Public ones.
        bool Shown(ProcedureInfo? accessor) =>
            PlacedUserControlMembers.IsPublic(accessor) || view is not null && !late && accessor is { IsPrivate: false };
    }

    /// <summary>
    /// Refuses <c>Set o.M = value</c> and <c>Set o.M(args) = value</c>, unless M is a Public Property Set or a Public variable.
    /// </summary>
    private async Task RefuseLateBoundSet(Vb6Value receiver, VbObject obj, VB6Parser.ICS_S_MemberCallContext member,
        ParserRuleContext context)
    {
        var name = UdtFieldName(member);
        var through = VbInterface.LateView(receiver);
        if (through is not null ? VbInterface.MembersThrough(through, obj, name).Property?.Set is not null
            : !FoundByName(receiver, obj, name)
                || PlacedUserControlMembers.IsPublic(obj.ClassDef.PrePass.Properties.GetValueOrDefault(name)?.Set))
            return;
        if (through is null && obj.ClassDef.PrePass.PublicVariables.Contains(name))
            await RefuseIndexedScalar(obj, member, name, context);
        else
            throw new VBRunTimeException(context, PublicMember(obj, name, through).Any
                ? VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment
                : VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
    }

    // `o.Shown(1) = 5` is 451 where Shown holds no array or object. With one, it goes on to the ordinary store, which refuses it.
    private async Task RefuseIndexedScalar(VbObject obj, VB6Parser.ICS_S_MemberCallContext member, string name,
        ParserRuleContext context)
    {
        if (MemberHasArgs(member) && await interpreter.ReadVariable(obj.InstanceEnv, name) is (true, var held)
            && !IsObjectReference(held) && held.Type != Vb6Value.ValueType.Nothing)
            throw new VBRunTimeException(context, VBStandardError.ObjectNotACollection);
    }

    // Not a member reached through an interface, whose own name is another one.
    // A form's or a placed UserControl's own members are found the same way (measured, #8230). What every form or control has isn't.
    private static bool FoundByName(Vb6Value receiver, VbObject obj, string name) =>
        (PlacedUserControlMembers.IsLateBoundClass(receiver, obj)
            || obj.ClassDef is ({ Kind: InterpreterModuleKind.Form } or { HostedControl: true }) and var form && BasicInterpreter.CallsLateBound(receiver)
                && (form.PrePass.Properties.ContainsKey(name) || form.PrePass.PublicVariables.Contains(name)))
        && string.Equals(VbInterface.ResolveMember(receiver, obj, name), name, StringComparison.OrdinalIgnoreCase);
}
