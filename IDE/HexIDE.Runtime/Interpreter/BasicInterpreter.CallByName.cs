using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using HexIDE.Runtime.BuiltinControls;

namespace HexIDE.Runtime.Interpreter;

public partial class BasicInterpreter
{
    // Keep the original CallArgs: RunProcedure's binder shares caller storage for ByRef parameters.
    internal async Task<Vb6Value> CallByName(IReadOnlyList<CallArg> callArgs, Stack<List<Vb6Value>>? callerFrames)
    {
        if (NamedArguments.Any(callArgs))
            await VB6BuiltIns.ArrangeIntrinsicArguments("CallByName", callArgs); // Measured compile error, #4145.
        if (callArgs.Count >= 1 && callArgs[0].Value.Value is Control control)
            VBProps.RefuseIfRemoved(control);
        foreach (var arg in callArgs)
        {
            arg.Value.RefuseOddBytes("CallByName");
            if (arg.Omitted)
                throw new NotImplementedException("CallByName omitted arguments are not implemented (#4520)");
        }
        if (callArgs.Count < 3)
            throw new NotImplementedException("CallByName with fewer than three arguments is not implemented (#4520)");
        var receiver = callArgs[0].Value;
        if (receiver.Value is BuiltinControls.VBUserControl.Extender)
            throw BuiltinControls.VBUserControl.Extender.Refused("CallByName on Extender");
        if (receiver.Type == Vb6Value.ValueType.Object && receiver.Value is null)
            throw new VBRunTimeException(VBStandardError.InvalidProcedureCall);
        if (receiver.Value is not (VbObject or VbCollection or VbErr)
            && receiver.Type != Vb6Value.ValueType.Object && receiver.Type != Vb6Value.ValueType.Control
            && receiver.Type != Vb6Value.ValueType.CSharpProxyObject)
            throw new VBRunTimeException(VBStandardError.ObjectRequired);
        if (callArgs[1].Value.IsNull)
            throw new VBRunTimeException(VBStandardError.InvalidUseOfNull);
        if (callArgs[1].Value.Type != Vb6Value.ValueType.String
            || (callArgs[2].Value.Type != Vb6Value.ValueType.Integer && callArgs[2].Value.Type != Vb6Value.ValueType.Long))
            throw new NotImplementedException("CallByName name/call-type conversion is not implemented (#4520)");
        var name = (string)callArgs[1].Value.Value!;
        var kind = Convert.ToInt64(callArgs[2].Value.Value);
        // The result is a Variant, with VbGet, VbMethod and the two together alike (#7539, #7624, measured beside a Date, #8138).
        static Vb6Value GetResult(Vb6Value result) => result.AsVariant();
        // #6899: VbGet on the form's placed control reaches its public Enabled getter once.
        if (kind == 2 && callArgs.Count == 3 && name.Equals("Enabled", StringComparison.OrdinalIgnoreCase)
            && PlacedUserControlMembers.Instance(receiver) is { } placed
            && PlacedUserControlMembers.HasPublicEnabledAccessor(placed, PlacedUserControlMembers.Access.Read))
            receiver = PlacedUserControlMembers.Resolve(receiver, name, PlacedUserControlMembers.Access.Read);
        if (receiver.Value is VbObject { ClassDef.Kind: InterpreterModuleKind.Class } obj)
            return GetResult(await CallInstanceByName(obj, receiver, name, kind, callArgs, callerFrames));
        if (receiver.Value is Control || receiver.Value is VbObject { ClassDef.Kind: InterpreterModuleKind.Form })
            return GetResult(await CallControlByName(receiver, name, kind, callArgs, callerFrames));
        if (receiver.Value is VbCollection collection)
        {
            if (kind == 2 && (name.Equals("Count", StringComparison.OrdinalIgnoreCase)
                || name.Equals("Item", StringComparison.OrdinalIgnoreCase)))
                throw new VBRunTimeException(VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
            if (kind == 4 && name.Equals("Item", StringComparison.OrdinalIgnoreCase))
                throw new VBRunTimeException(VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
            if (kind == 1)
            {
                var add = name.Equals("Add", StringComparison.OrdinalIgnoreCase);
                var item = name.Equals("Item", StringComparison.OrdinalIgnoreCase);
                var count = name.Equals("Count", StringComparison.OrdinalIgnoreCase);
                var remove = name.Equals("Remove", StringComparison.OrdinalIgnoreCase);
                if (!add && !item && !count && !remove)
                    throw new VBRunTimeException(VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
                var values = CallArgumentValues.FromCallArgs(callArgs, start: 3);
                // CallByName's own arity error is 450, not late-bound Count's 451 (#4688).
                if ((count && values.Count != 0) || (item && values.Count == 0))
                    throw new VBRunTimeException(VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment);
                // #7946 measures the early-bound Count read. CallByName keeps its existing result mark.
                if (count)
                    return new Vb6Value((long)collection.Count);
                // Only the measured argument shapes in this slice; don't inherit Collection's direct-call arity errors.
                if ((add && values.Count is >= 1 and <= 3) || ((item || remove) && values.Count == 1))
                    return await collection.CallAsync(name, values) ?? new Vb6Value(Vb6Value.ValueType.EmptyVariant);
            }
        }
        if (receiver.Value is VbErr err && name.Equals("Number", StringComparison.OrdinalIgnoreCase)
            && kind == 2 && callArgs.Count == 3)
            return GetResult(new Vb6Value(err.Number));
        if (receiver.Value is VbApp app)
        {
            if (kind == 2 && callArgs.Count == 3 && app.TryGetStandardExeProperty(name, out var value))
                return GetResult(value);
            if (kind == 4 && callArgs.Count == 4 && app.TrySetStandardExeProperty(name, callArgs[3].Value, lateBound: true))
                return new Vb6Value(Vb6Value.ValueType.EmptyVariant);
            if (kind == 8 && callArgs.Count == 4)
                VbApp.RefuseWindowsMember(name);
        }
        throw new NotImplementedException("CallByName for this member/call type is not implemented (#4520)");
    }

    // callbyname.md, "Every call type on a form's and a class's own members" (#7569): the two answer alike. 4 or 8 with no
    // value is 446 before the name is looked up. A member that isn't public isn't there.
    private async Task<Vb6Value> CallInstanceByName(VbObject obj, Vb6Value receiver, string name, long kind,
        IReadOnlyList<CallArg> callArgs, Stack<List<Vb6Value>>? callerFrames)
    {
        var isForm = obj.ClassDef.Kind == InterpreterModuleKind.Form;
        if (kind is not (1 or 2 or 3 or 4 or 8) || name.Length == 0) throw CallByNameMissingMember();
        var memberArgs = new List<CallArg>();
        for (var i = 3; i < callArgs.Count; i++) memberArgs.Add(callArgs[i]);
        if (kind is 4 or 8 && memberArgs.Count == 0)
            throw new VBRunTimeException(VBStandardError.ObjectDoesntSupportNamedArguments);
        ProcedureInfo? procedure;
        var indexesResult = false;
        // A reference to an interface finds what the interface declares, and nothing of the class's own (measured, #7865).
        var through = receiver.KeptInterface is { } kept ? ProjectClassFor(kept) : null;
        var (property, method) = through is not null ? VbInterface.MembersThrough(through, obj, name)
            : (obj.ClassDef.PrePass.Properties.GetValueOrDefault(name), obj.ClassDef.PrePass.Procedures.GetValueOrDefault(name));
        bool Found(ProcedureInfo? member) => through is not null ? member is not null : PlacedUserControlMembers.IsPublic(member);
        if (method is not null)
        {
            if (isForm && through is null && IsFormEventProcedure(obj, method)) throw CallByNameMissingMember();
            if (obj.ClassDef.HostedControl && through is null && method.IsPrivate)
                throw new NotImplementedException("CallByName private members are not implemented (#4520)");
            if (!obj.ClassDef.HostedControl && !Found(method)) throw CallByNameMissingMember();
            if (kind is not (1 or 3))
                throw new VBRunTimeException(VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment);
            // 3 is a read as well as a call, so an argument to a procedure that takes none is an index into its result.
            indexesResult = kind == 3 && method.Parameters.Count == 0 && memberArgs.Count > 0;
            procedure = method;
        }
        else if (property is not null)
        {
            procedure = kind switch { 2 or 3 => property.Get, 4 => property.Let, 8 => property.Set, _ => null };
            if (obj.ClassDef.HostedControl && through is null && procedure is { IsPrivate: true })
                throw new NotImplementedException("CallByName property accessor is not implemented (#4520)");
            if (!obj.ClassDef.HostedControl)
            {
                if (!Found(property.Get) && !Found(property.Let) && !Found(property.Set))
                    throw CallByNameMissingMember();
                if (!Found(procedure)) procedure = null;
            }
            if (procedure is null)
            {
                // With no Let, a Property Get that takes no argument is read, and the value has nowhere to go: 451.
                if (kind != 4 || !Found(property.Get))
                    throw new VBRunTimeException(VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment);
                if (property.Get!.Parameters.Count > 0)
                    throw new NotImplementedException("CallByName VbLet on a Property Get with parameters and no Let is not implemented (#7723)");
                procedure = property.Get;
                indexesResult = true;
            }
            indexesResult |= kind is 2 or 3 && procedure.Parameters.Count == 0 && memberArgs.Count > 0;
        }
        else if (through is not null)
            throw CallByNameMissingMember();
        else if (obj.ClassDef.PrePass.PublicVariables.Contains(name))
        {
            NoteMemberAccess(obj, name);
            var (_, field) = await ReadVariable(obj.InstanceEnv, name);
            return await CallFieldByName(obj, name, kind, memberArgs, field, callerFrames);
        }
        else if (obj.ClassDef.HostedControl && obj.ClassDef.PrePass.PrivateVariables.Contains(name))
            throw new NotImplementedException("CallByName private members are not implemented (#4520)");
        else
            throw CallByNameMissingMember();

        if (indexesResult)
            return IndexCallByNameResult(await RunProcedure(obj.ClassDef, procedure, [], obj.InstanceEnv, receiver, callerFrames)
                ?? new Vb6Value(Vb6Value.ValueType.EmptyVariant));

        // An Optional index left out before the value, as the binder fills it in; here so the count below is right.
        if (procedure.Accessor is "Let" or "Set" && memberArgs.Count > 0 && memberArgs.Count < procedure.Parameters.Count
            && procedure.Parameters.Skip(memberArgs.Count - 1).SkipLast(1).All(p => p.Optional && !p.ParamArray))
        {
            var missing = procedure.Parameters.Count - memberArgs.Count;
            while (missing-- > 0)
                memberArgs.Insert(memberArgs.Count - 1, new CallArg(Vb6Value.Missing, null, Omitted: true));
        }

        for (var i = 0; i < procedure.Parameters.Count; i++)
        {
            var parameter = procedure.Parameters[i];
            if (parameter.ParamArray) break;
            if (i >= memberArgs.Count && !parameter.Optional)
                throw new VBRunTimeException(VBStandardError.ArgumentNotOptionalOrInvalidPropertyAssignment);
        }
        if (memberArgs.Count > procedure.Parameters.Count && !procedure.Parameters.Any(p => p.ParamArray))
            throw new VBRunTimeException(VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment);
        // CallByName reaches a member as an object does, whatever its first argument is declared as (#8211).
        return await RunProcedure(obj.ClassDef, procedure, memberArgs, obj.InstanceEnv, receiver.AsVariant(), callerFrames)
            ?? new Vb6Value(Vb6Value.ValueType.EmptyVariant);
    }

    // A public variable of a form or a class, by the same page's table. It isn't a method, so 1 doesn't find it. An argument it
    // doesn't take is an index into the value: 451 for a value that isn't an object, an array included, and 438 for Nothing.
    private async Task<Vb6Value> CallFieldByName(VbObject obj, string name, long kind,
        IReadOnlyList<CallArg> args, Vb6Value old, Stack<List<Vb6Value>>? callerFrames)
    {
        // On a class, one argument that is a form or Nothing is looked at first.
        if (kind == 1 && obj.ClassDef.Kind == InterpreterModuleKind.Class && args.Count == 1 && IsCallByNameObject(args[0].Value)
            && args[0].Value.Value is null or VbObject { ClassDef.Kind: InterpreterModuleKind.Form })
            throw new VBRunTimeException(VBStandardError.TypeMismatch);
        if (kind == 1) throw CallByNameMissingMember();
        // Whatever it's declared as, a WithEvents variable holds an object, so a Set of one is an object's (measured, #8018).
        if (ExecutionContext.DeclarationOf(obj.InstanceEnv, name) is not { } slot || slot is { Scalar: null, Class: null, IsVariant: false }
            && !(kind == 8 && obj.ClassDef.PrePass.WithEventsNames.Contains(name)))
            throw new NotImplementedException("CallByName on this public variable is not implemented (#7723)");
        var typedObject = slot.Class is not null && !slot.IsVariant;
        if (kind is 2 or 3)
            return args.Count == 0 ? old : IndexCallByNameResult(old, kind);

        if (args.Count > 1) return IndexCallByNameResult(old, kind);
        var value = args[0].Value;
        if (kind == 8)
        {
            if (slot.Scalar is not null) throw new VBRunTimeException(VBStandardError.ObjectNotACollection);
            if (!IsCallByNameObject(value)) throw new VBRunTimeException(VBStandardError.TypeMismatch);
        }
        else
        {
            if (typedObject)
            {
                // The value goes to what the variable holds: Nothing has no default member to take it.
                if (old.Value is null) throw new VBRunTimeException(VBStandardError.ObjectVariableOrWithBlockVariableNotSet);
                if (slot.Class!.Equals("Object", StringComparison.OrdinalIgnoreCase) && IsCallByNameObject(value))
                    throw new VBRunTimeException(VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment);
                if (old.Value is VbCollection) throw CallByNameMissingMember();
                throw new NotImplementedException("CallByName VbLet on an object variable is not implemented (#7723)");
            }
            value = ObjectAsValue.Scalar(await ResolveDefaultMember(value, callerFrames: callerFrames), null);
            if (slot.Scalar is { } type)
                value = VbNumeric.CoerceThroughObject(value, type, null);
        }

        await StoreField(obj, name, old, CopyForStore(value));
        return new Vb6Value(Vb6Value.ValueType.EmptyVariant);
    }

    private static Vb6Value IndexCallByNameResult(Vb6Value value, long kind = 2)
    {
        if (IsCallByNameObject(value) && value.Value is null) throw CallByNameMissingMember();
        // A control's default member takes no argument, and no Set.
        if (value.Value is Control && VB6ControlMembers.HasList(VB6BuiltIns.ControlTypeName((Control)value.Value))
            && value.Value is not (VBPictureBox or VBImage or VBOLE))
            throw kind == 8 ? CallByNameMissingMember() : new VBRunTimeException(VBStandardError.MustSpecifyIndexForObjectArray);
        if (IsCallByNameObject(value) || value.Value is VbObject or VbCollection or Control)
            throw new NotImplementedException("CallByName with an index into the member's value is not implemented (#7723)");
        throw new VBRunTimeException(VBStandardError.ObjectNotACollection);
    }

    private static bool IsCallByNameObject(Vb6Value value) =>
        value.Type == Vb6Value.ValueType.Control || value.Type == Vb6Value.ValueType.Object
            || value.Type == Vb6Value.ValueType.CSharpProxyObject;

    private static bool IsFormEventProcedure(VbObject form, ProcedureInfo method)
    {
        if (method.IsFunction || !method.Name.Contains('_')
            || FormRoot.View(form.FormWindow)?.Context.FormDefinition is not { } definition)
            return false;
        foreach (var component in definition.Components)
        {
            var prefix = component.BaseClass is Components.FormComponentClass
                ? (form.ClassDef.IsMdiForm ? "MDIForm" : "Form")
                : component.GetPropertyOrDefault(VBProperties.NameProperty);
            if (component.BaseClass.Events.Any(e => method.Name.Equals($"{prefix}_{e.Name}", StringComparison.OrdinalIgnoreCase)))
                return true;
        }
        return false;
    }
}
