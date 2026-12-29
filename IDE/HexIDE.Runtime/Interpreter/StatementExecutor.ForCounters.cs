using Antlr4.Runtime;
using Antlr4.Runtime.Tree;

namespace HexIDE.Runtime.Interpreter;

// The variables of a For and a For Each that aren't a plain name: `t.N`, `a(1)`, `u(1).I.K`, `Module1.i`, `Project1.Module1.r.A(1)`.
public partial class StatementExecutor
{
    private readonly record struct ForCounterPart(string Name, VB6Parser.TypeHintContext? Hint, VB6Parser.ArgsCallContext? Index);

    /// <summary>
    /// What a counter is declared as: a variable, by its slot, or a field of a Type. VB6 compares those and nothing else, so <c>Next r.N</c> ends
    /// <c>For t.N</c> where r is of t's Type, <c>Next g</c> ends <c>For Module1.g</c>, and an index is never looked at (measured, #7884 and #8943).
    /// </summary>
    private readonly record struct ForCounterDeclaration(int Slot, UdtTypeDef? Owner, UdtField? Field);

    private static ForCounterPart[] PartsOf(VB6Parser.MemberForCounterContext counter) =>
        counter.forCounterIndex() is { } index
            ? [new(counter.ambiguousIdentifier().CachedText(), counter.typeHint(), index.argsCall())]
            : [.. counter.forCounterPart().Select(part => new ForCounterPart(part.ambiguousIdentifier().CachedText(), part.typeHint(), part.forCounterIndex()?.argsCall()))];

    private static ForCounterPart[] PartsOf(VB6Parser.WithForCounterContext counter) =>
        [.. counter.iCS_S_MemberCall().Select(member => member.iCS_S_ProcedureOrArrayCall() is { } call
            ? new ForCounterPart(call.ambiguousIdentifier().CachedText(), call.typeHint(), ExpressionExecutor.ParenGroups(call) is [{ } index] ? index : throw UnmeasuredWithForCounter())
            : new ForCounterPart(member.iCS_S_VariableOrProcedureCall().ambiguousIdentifier().CachedText(), member.iCS_S_VariableOrProcedureCall().typeHint(), null))];

    // The scope that has the counter's variable, and which part names it: the first one, or the one after its module's or the project's name.
    private (ExecutionEnvironment Scope, int First)? RootOf(ForCounterPart[] parts)
    {
        if (currentEnv.TryGetVariableLocation(parts[0].Name, out _))
            return (currentEnv, 0);
        if (parts.Length == 1 || parts[0] is not { Hint: null, Index: null } || !TryResolveStatementQualifier(parts[0].Name, out var qualifier))
            return null;
        var first = 1;
        if (qualifier.Kind == BasicInterpreter.QualifierKind.Project && parts.Length > 2 && parts[1] is { Hint: null, Index: null }
            && interpreter.TryResolveQualifier(parts[1].Name, currentModule, out var inner) && inner.Kind == BasicInterpreter.QualifierKind.Module)
            (qualifier, first) = (inner, 2);
        var name = parts[first].Name;
        var module = qualifier.Kind == BasicInterpreter.QualifierKind.Project ? interpreter.ExporterOf(name) : qualifier.Module;
        if (module is null || !SeesVariable(module, name))
        {
            // `For Module1.F = 1 To 2` with a Function is an expression that can't be assigned, and a name that isn't there no member (measured, #8943).
            if (module is not null && (BasicInterpreter.TryGetModuleProcedure(module, name, out _, own: false) || module.PrePass.Properties.ContainsKey(name)))
                return null;
            throw new VBCompileErrorException("Method or data member not found");
        }
        return module.ModuleEnv.TryGetOwnVariableLocation(name, out var slot) && !interpreter.ExecutionContext.State.IsConstant(slot)
            ? (module.ModuleEnv, first) : null;
    }

    // Null where the declaration can't be told: behind an object or a Variant.
    private ForCounterDeclaration? DeclarationOf(ForCounterPart[] parts)
    {
        if (RootOf(parts) is not var (scope, first) || !scope.TryGetVariableLocation(parts[first].Name, out var slot))
            return null;
        if (first == parts.Length - 1)
            return new(slot, null, null);
        if (!interpreter.ExecutionContext.TryInspectVariable(scope, parts[first].Name, out var variable) || variable.HeldAsVariant)
            return null;
        var owner = parts[first].Index is null ? (variable.Value as VbUdt)?.Definition : (variable.Value as VBArray)?.ElementRecordType;
        for (var i = first + 1; owner is not null; i++)
        {
            var field = owner.Fields.FirstOrDefault(f => f.Name.Equals(parts[i].Name, StringComparison.OrdinalIgnoreCase))
                ?? throw new VBCompileErrorException("Method or data member not found");
            if (i == parts.Length - 1)
                return new(-1, owner, field);
            owner = interpreter.ResolveFieldType(owner, field).NestedType;
        }
        return null;
    }

    private ForCounterDeclaration? DeclarationOf(VB6Parser.WithForCounterContext counter) =>
        ForMemberOf(WithRecordType(), counter.iCS_S_MemberCall(), checkCharacters: false) is ({ } owner, { } field) ? new(-1, owner, field) : null;

    private ForCounterDeclaration? DeclarationOf(string variable) =>
        currentEnv.TryGetVariableLocation(variable, out var slot) ? new(slot, null, null) : null;

    private UdtTypeDef? WithRecordType() =>
        withTargets.TryPeek(out var target) && !target.HeldAsVariant && target.Value is VbUdt record ? record.Definition : null;

    // Whether Next names this loop's counter, and whether a loop around this one has it already. Two plain names aren't compared.
    private void CheckForCounter(VB6Parser.ForNextStmtContext loop)
    {
        if (loop is not { counterMember: null, counterWith: null, nextMember: null, nextWith: null })
            CheckLoopVariable(loop, OwnOf(loop), new(loop.ambiguousIdentifier(), loop.nextMember, loop.nextWith), loop.NEXT());
    }

    private void CheckForEachVariable(VB6Parser.ForEachStmtContext loop)
    {
        if (loop is not { counterMember: null, counterWith: null, nextMember: null, nextWith: null })
            CheckLoopVariable(loop, OwnOf(loop), new(loop.ambiguousIdentifier().LastOrDefault(name => name != loop.element), loop.nextMember, loop.nextWith), loop.NEXT());
    }

    private readonly record struct LoopVariable(VB6Parser.AmbiguousIdentifierContext? Name, VB6Parser.MemberForCounterContext? Member, VB6Parser.WithForCounterContext? With);

    private static LoopVariable OwnOf(VB6Parser.ForNextStmtContext loop) => new(loop.iCS_S_VariableOrProcedureCall()?.ambiguousIdentifier(), loop.counterMember, loop.counterWith);

    private static LoopVariable OwnOf(VB6Parser.ForEachStmtContext loop) => new(loop.element, loop.counterMember, loop.counterWith);

    private ForCounterDeclaration? DeclarationOf(LoopVariable variable) =>
        variable.Member is { } member ? DeclarationOf(PartsOf(member))
        : variable.With is { } inWith ? DeclarationOf(inWith)
        : DeclarationOf(variable.Name!.CachedText());

    private void CheckLoopVariable(ParserRuleContext loop, LoopVariable variable, LoopVariable named, ITerminalNode nextWord)
    {
        if (DeclarationOf(variable) is not { } own)
            return;
        var next = named == default ? own : DeclarationOf(named);
        // A With's counter was accepted with a Next through an object or a Variant, whose member isn't declared (#6959).
        if (next != own && (next is not null || variable.With is null))
            throw new VBCompileErrorException("Invalid Next control variable reference") { Line = nextWord.Symbol.Line };
        if (variable.Member is null)
            return;
        for (var parent = loop.Parent; parent is not null; parent = parent.Parent)
        {
            var outer = parent switch
            {
                VB6Parser.ForNextStmtContext around => OwnOf(around),
                VB6Parser.ForEachStmtContext around => OwnOf(around),
                _ => default,
            };
            if (outer != default && outer.With is null && DeclarationOf(outer) == own)
                throw new VBCompileErrorException("For control variable already in use") { Line = loop.Start.Line };
        }
    }

    // Whether the counter is a ParamArray's element. Any other counter has a declaration that says what it is, and one of these only the caller's
    // argument. So one that isn't a number is found out as the loop starts, and a header that failed leaves Next nothing to go on with (measured
    // in native code, #8374).
    private bool IsAnArgument(VB6Parser.MemberForCounterContext? counter) =>
        counter is not null && PartsOf(counter) is var parts && RootOf(parts) is var (scope, first) && first == parts.Length - 1
        && interpreter.ExecutionContext.TryInspectVariable(scope, parts[first].Name, out var root) && root.Value is VBArray { IsParamArray: true };

    private static bool CantCount(IByRefTarget argument) => argument.DeclaredType is { } type
        ? type == Vb6Value.ValueType.String || type == Vb6Value.ValueType.Boolean
        : argument.Read() is var held && (IsObjectReference(held) || held.Value is VbUdt);

    private async Task<IByRefTarget> MemberForCounter(VB6Parser.MemberForCounterContext context) =>
        (await PlaceOf(PartsOf(context), record: null, context, forEach: false)).Target;

    /// <summary>What a loop's variable is declared as, where that's an object: a class's store looks at the item before it lets go of what's there.</summary>
    private enum LoopObject { None, Any, OfAClass }

    // Where the loop's variable is now, and what object it's declared as. `record` is the With's, whose field the first part is then. A For
    // counts in numbers and Variants, a For Each goes through objects and Variants (measured, #8943 and #9024).
    private async Task<(IByRefTarget Target, LoopObject Object)> PlaceOf(ForCounterPart[] parts, Vb6Value? record, ParserRuleContext context, bool forEach)
    {
        var last = parts.Length - 1;
        IByRefTarget? target = null;
        var held = LoopObject.None;
        var first = -1;
        var value = record ?? default;
        if (record is null)
        {
            if (RootOf(parts) is not var (scope, root))
                throw NotAVariable();
            first = root;
            interpreter.ExecutionContext.TryInspectVariable(scope, parts[first].Name, out value);
            if (parts[first].Index is { } index)
                target = await Element(value, index, first == last, parts[first].Hint);
            else if (first == last)
                return Variable(scope);
        }
        for (var i = first + 1; i <= last; i++)
        {
            value = target?.Read() ?? value;
            if (value.HeldAsVariant || value.Value is not VbUdt bag)
                throw NotAVariable();
            if (!bag.TryInspect(parts[i].Name, out var inside))
                throw new VBCompileErrorException("Method or data member not found") { Line = context.Start.Line };
            var variant = bag.IsVariantField(parts[i].Name);
            if (parts[i].Index is { } at)
                target = await Element(variant ? inside.AsVariant() : inside, at, i == last, parts[i].Hint);
            else
            {
                if (parts[i].Hint is { } hint)
                    ExpressionExecutor.RefuseMismatchedStorageCharacter(bag.DeclaredTypeOf(parts[i].Name), hint);
                var field = new UdtFieldRef(bag, parts[i].Name);
                if (i == last && !variant)
                {
                    if (forEach && inside.Type.IsArray)
                        throw NotAVariable();
                    if (bag.IsObjectField(parts[i].Name) || bag.AutoNewOf(parts[i].Name) is not null)
                        held = ObjectOf(bag.DeclaredObjectClassOf(parts[i].Name));
                    if (forEach ? held == LoopObject.None : field.DeclaredType is null)
                        throw NotForThisLoop();
                }
                (target, value) = (field, variant ? inside.AsVariant() : inside);
            }
        }
        return (target!, held);

        VBCompileErrorException NotAVariable() => new(VariableRequired) { Line = context.Start.Line };

        VBCompileErrorException NotForThisLoop() => new(forEach ? ForEachVariableType : "Type mismatch") { Line = context.Start.Line };

        (IByRefTarget, LoopObject) Variable(ExecutionEnvironment scope)
        {
            var state = interpreter.ExecutionContext.State;
            scope.TryGetVariableLocation(parts[first].Name, out var slot);
            var isObject = state.DeclaredTypeOf(slot) is null && !state.IsVariant(slot) && !state.IsDeclaredArray(slot) && value.Value is not (VBArray or VbUdt);
            // A Variant counts whatever it holds, since the start replaces that.
            if (!state.IsVariant(slot) && (forEach ? !isObject : state.DeclaredTypeOf(slot) is null))
                throw NotForThisLoop();
            if (parts[first].Hint is { } hint)
                expressionExecutor.RefuseMismatchedVariableCharacter(slot, value, hint);
            return (new SlotRef(state, slot), isObject ? ObjectOf(state.DeclaredViewOf(slot)) : LoopObject.None);
        }

        async Task<IByRefTarget> Element(Vb6Value holder, VB6Parser.ArgsCallContext index, bool last, VB6Parser.TypeHintContext? hint)
        {
            if (holder.HeldAsVariant)
                throw NotAVariable();
            if (holder.Value is not VBArray array)
                throw NotAVariable();
            if (array.IsParamArray)
                return await Argument(array, index, last);
            if (hint is not null && array.ElementType != BaseTypeMapper.Map(hint))
                throw new VBCompileErrorException(ExpressionExecutor.TypeCharacterMismatch);
            if (last)
            {
                if (array.ElementType == Vb6Value.ValueType.Object || array.DeclaredControlView is not null)
                    held = ObjectOf(array.DeclaredClass ?? array.DeclaredControlView);
                if (forEach ? held == LoopObject.None && array.ElementType is { } type && type != Vb6Value.ValueType.EmptyVariant
                    : held != LoopObject.None || array.FixedStringWidth is not null || array.ElementType == Vb6Value.ValueType.UserDefinedType || array.ElementType == Vb6Value.ValueType.String)
                    throw NotForThisLoop();
            }
            // P-code resolves the header's index here, once for the header and once for each Next (#7884).
            return await ForArrayElement(array, index, context);
        }

        // What a ParamArray's element stands for. Native code counts in the caller's variable, in its type (measured, #8574). P-code crashes on `For p(0) = 1 To 3`, and native code does for a For Each, so that one stays refused.
        async Task<IByRefTarget> Argument(VBArray arguments, VB6Parser.ArgsCallContext index, bool last)
        {
            if (last && forEach)
                throw new NotImplementedException("For Each with an element of a ParamArray as its variable is not implemented: the programs VB6 builds of it crash (#8374).");
            return arguments.Alias((await ForArrayElement(arguments, index, context)).Index)!;
        }
    }

    private const string ForEachVariableType = "For Each control variable must be Variant or Object";

    private static LoopObject ObjectOf(string? declared) =>
        declared is null || declared.Equals("Object", StringComparison.OrdinalIgnoreCase) ? LoopObject.Any : LoopObject.OfAClass;

    /// <summary>
    /// The variable of a For Each: a name, or a place. The place is worked out again for each item and for the end, so <c>For Each w(i) In c</c> goes through
    /// the elements when the body counts i, and <c>For Each w(F(1)) In c</c> calls F once more than there are items (measured, #9024).
    /// </summary>
    private sealed class ForEachVariable(string name, Func<Task<(IByRefTarget Target, LoopObject Object)>>? find)
    {
        private IByRefTarget? found;

        /// <summary>Where the next store goes, once it's worked out, or null for a name.</summary>
        public IByRefTarget? Place => found;

        public string Name => name;

        /// <summary>None for a Variant. An object is left Nothing, and takes nothing else.</summary>
        public LoopObject Object { get; set; }

        /// <summary>A Variant parameter that stands for a variable that's no Variant. A Let converts into a typed one, and a For Each raises 13 for any item
        /// (measured, #9024 and #9006).</summary>
        public bool StandsForATypedOne { get; set; }

        /// <summary>Works the place out for the next store.</summary>
        public async ValueTask Prepare()
        {
            if (find is not null)
                (found, Object) = await find();
        }

        /// <summary>Where the next store goes, or null for a name.</summary>
        public async ValueTask<IByRefTarget?> Next()
        {
            if (found is null)
                await Prepare();
            var place = found;
            found = null;
            return place;
        }
    }

    private ForEachVariable VariableOf(VB6Parser.ForEachStmtContext context)
    {
        CheckForEachVariable(context);
        if (context.counterMember is { } member)
            return new(member.GetText(), () => PlaceOf(PartsOf(member), record: null, member, forEach: true));
        if (context.counterWith is { } inWith)
        {
            if (System.Array.Exists(inWith.iCS_S_MemberCall(), HasForMemberBang))
                throw new VBCompileErrorException(VariableRequired) { Line = context.Start.Line };
            return new(inWith.GetText(), () => PlaceOf(PartsOf(inWith), WithTargetOrError(inWith), inWith, forEach: true));
        }

        var name = context.element.GetText();
        RefuseConstantTarget(name, VariableRequired);
        var state = interpreter.ExecutionContext.State;
        var declared = currentEnv.TryGetVariableLocation(name, out var slot);
        // No Variant and no object is declared with a character, so there's none that fits (measured on a Variant, #9024).
        if (context.typeHint() is { } hint)
            throw new VBCompileErrorException(declared && state.DeclaredTypeOf(slot) != BaseTypeMapper.Map(hint) ? ExpressionExecutor.TypeCharacterMismatch : ForEachVariableType)
                { Line = context.Start.Line };
        if (!declared)
            AllocImplicitVariant(name);
        return new(name, null);
    }

    // Finds out where the next item goes and what the variable is declared as. One As New makes its object here, before the enumeration starts, so a
    // loop whose object can't be made hasn't started (measured, #9024).
    private async ValueTask PrepareForEach(VB6Parser.ForEachStmtContext context, ForEachVariable variable)
    {
        await variable.Prepare();
        DeclareForEach(context, variable);
        if (variable.Object != LoopObject.None)
            await HeldInForEach(variable, variable.Place);
    }

    private void DeclareForEach(VB6Parser.ForEachStmtContext context, ForEachVariable variable)
    {
        if (context.element is null)
            return;
        var state = interpreter.ExecutionContext.State;
        currentEnv.TryGetVariableLocation(variable.Name, out var slot);
        if (currentEnv.ObjectParameters.Contains(variable.Name))
        {
            variable.Object = LoopObject.Any;
            return;
        }
        if (!IsObjectVariable(currentEnv, variable.Name, slot))
        {
            variable.StandsForATypedOne = currentEnv.VariantParameters.Contains(variable.Name) && !state.IsVariant(slot);
            return;
        }
        if (state.DeclaredTypeOf(slot) is not null || state.IsDeclaredArray(slot) || state[slot].Value is VbUdt)
            throw new VBCompileErrorException(ForEachVariableType) { Line = context.Start.Line };
        if (state.DeclaredClassOf(slot) is not null || IsObjectReference(state[slot]))
            variable.Object = ObjectOf(state.DeclaredViewOf(slot));
    }

    // What the variable holds as the next item goes in. Each store reads it first, so one declared As New that holds Nothing makes an object there, only to
    // let go of it: at the header, at Next after an item that was Nothing, and in a loop that has no items (measured, #435 and #9024).
    private async ValueTask<Vb6Value> HeldInForEach(ForEachVariable variable, IByRefTarget? place)
    {
        var state = interpreter.ExecutionContext.State;
        if (place is null)
        {
            if (!currentEnv.TryGetVariableLocation(variable.Name, out var slot))
                return default;
            place = new SlotRef(state, slot);
            // A parameter that stands for one reads the Nothing it holds (#435).
            if (currentEnv.Parameters.Contains(variable.Name))
                return place.Read();
        }
        var need = place switch
        {
            SlotRef variableSlot when state.AutoNewOf(variableSlot.Location) is { } made && variableSlot.Read().Value is null
                => new AutoInstanceNeeded(variableSlot.Location, made),
            UdtFieldRef field when field.Bag.AutoNewOf(field.Name) is { } made && field.Bag.TryInspect(field.Name, out var inside) && inside.Value is null
                => new AutoInstanceNeeded(field.Bag, field.Name, made),
            ArrayElementRef { Array.AutoNew: { } made } element when element.Read().Value is null => new AutoInstanceNeeded(element.Array, element.Index, made),
            _ => null,
        };
        if (need is not null)
            await interpreter.MakeAutoInstance(need);
        return place.Read();
    }

    // The variable's place couldn't be worked out, so the loop hasn't started: the body runs once, and Next looks for the place again before it raises 92
    // (measured, #9024).
    private async Task<ControlFlow> FailAtForEachVariable(VB6Parser.ForEachStmtContext context, ForEachVariable variable, VBRunTimeException error, bool overArray)
    {
        if (ResumesNext)
        {
            CaptureError(error);
            return await RunUninitialisedForEach(context, variable, emptiesElement: !overArray);
        }
        if (TrapsWithLabel)
            await RecordResume(error, new HeaderResumeFrame(() => RunUninitialisedForEach(context, variable, emptiesElement: !overArray)));
        throw error;
    }

    // Empty, or Nothing where the variable is an object, once the loop has run out.
    private async ValueTask EndForEachVariable(VB6Parser.ForEachStmtContext context, ForEachVariable variable)
    {
        var place = await variable.Next();
        await StoreForEachItem(context, variable, place, await HeldInForEach(variable, place), null);
    }
}
