using Antlr4.Runtime;

namespace HexIDE.Runtime.Interpreter;

/// <summary>
/// Storing in a class's member through an Object or a Variant. VB6 asks the object for the member as the statement runs, and
/// what it finds there decides what happens. Every branch below was measured (#7910), native and p-code, and an Object and a
/// Variant gave the same answers.
/// </summary>
public partial class StatementExecutor
{
    // Public members only: a Private or a Friend one isn't there to be found, even by the class's own code (#6826).
    private static (ProcedureInfo? Getter, bool IsProperty, bool Any) PublicMember(VbObject obj, string name)
    {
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
        if (!FoundByName(receiver, obj, name)
            || PlacedUserControlMembers.IsPublic(obj.ClassDef.PrePass.Properties.GetValueOrDefault(name)?.Let))
            return false;
        if (obj.ClassDef.PrePass.PublicVariables.Contains(name))
        {
            await RefuseIndexedScalar(obj, member, name, context);
            return false;
        }

        // With no Let to take the value, the Get is run for an object whose default member can.
        var (getter, isProperty, any) = PublicMember(obj, name);
        if (!any)
            throw new VBRunTimeException(context, VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
        var indexed = MemberHasArgs(member);
        if (getter is null || !indexed && (!isProperty || getter.Parameters.Any(p => p is { Optional: false, ParamArray: false })))
            throw new VBRunTimeException(context, VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment);
        List<CallArg> args = [];
        if (indexed)
        {
            if (member.iCS_S_ProcedureOrArrayCall().argsCall() is not [var only])
                throw new NotImplementedException("This indexed Property Let assignment is not implemented (#177)");
            args = await expressionExecutor.ResolveCallArgs(only);
        }
        // A Get that takes no index leaves it for what it returns: `o.Items(1) = 5`.
        var takesIndex = getter.Parameters.Count > 0;
        var held = await interpreter.RunProcedure(obj.ClassDef, getter, takesIndex ? args : [], obj.InstanceEnv, receiver, stmtFrames)
            ?? Vb6Value.Variant;
        var left = takesIndex ? [] : args;
        if (!IsObjectReference(held) && held.Type != Vb6Value.ValueType.Nothing || left.Count > 0 && !isProperty)
            throw new VBRunTimeException(context, VBStandardError.ObjectNotACollection);
        if (held.Value is null or VbObject { ClassDef.PrePass.DefaultMember: null })
        {
            // VB6 runs an indexed Get a second time before it gives up (measured), as #4906 found for a default member.
            if (indexed)
                await interpreter.RunProcedure(obj.ClassDef, getter, takesIndex ? args : [], obj.InstanceEnv, receiver, stmtFrames);
            throw new VBRunTimeException(context, VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
        }
        if (left.Count == 0)
        {
            if (!await LetClassDefault(held, value, earlyBound: false, context))
                RefuseLetIntoObject(held, member.GetText(), context);
            return true;
        }
        if (held.Value is VbObject { ClassDef.PrePass: { DefaultMember: { } byDefault } declared }
            && declared.Properties.GetValueOrDefault(byDefault.Name)?.Let is { Parameters.Count: 1 })
            throw new VBRunTimeException(context, VBStandardError.ObjectNotACollection);
        await interpreter.LetDefaultMember(held, left, value, context, stmtFrames, expressionExecutor, fromVariable: true);
        return true;
    }

    /// <summary>
    /// Refuses <c>Set o.M = value</c> and <c>Set o.M(args) = value</c>, unless M is a Public Property Set or a Public variable.
    /// </summary>
    private async Task RefuseLateBoundSet(Vb6Value receiver, VbObject obj, VB6Parser.ICS_S_MemberCallContext member,
        ParserRuleContext context)
    {
        var name = UdtFieldName(member);
        if (!FoundByName(receiver, obj, name)
            || PlacedUserControlMembers.IsPublic(obj.ClassDef.PrePass.Properties.GetValueOrDefault(name)?.Set))
            return;
        if (obj.ClassDef.PrePass.PublicVariables.Contains(name))
            await RefuseIndexedScalar(obj, member, name, context);
        else
            throw new VBRunTimeException(context, PublicMember(obj, name).Any
                ? VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment
                : VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
    }

    // `o.Shown(1) = 5` is 451 where Shown holds no array or object. With one, it goes on to the ordinary store, which refuses it.
    private async Task RefuseIndexedScalar(VbObject obj, VB6Parser.ICS_S_MemberCallContext member, string name,
        ParserRuleContext context)
    {
        if (MemberHasArgs(member) && await interpreter.ReadVariable(obj.InstanceEnv, name) is (true, var held)
            && held.Value is not VBArray && !IsObjectReference(held) && held.Type != Vb6Value.ValueType.Nothing)
            throw new VBRunTimeException(context, VBStandardError.ObjectNotACollection);
    }

    // Not a member reached through an interface, whose own name is another one.
    private static bool FoundByName(Vb6Value receiver, VbObject obj, string name) =>
        PlacedUserControlMembers.IsLateBoundClass(receiver, obj)
        && string.Equals(VbInterface.ResolveMember(receiver, obj, name), name, StringComparison.OrdinalIgnoreCase);
}
