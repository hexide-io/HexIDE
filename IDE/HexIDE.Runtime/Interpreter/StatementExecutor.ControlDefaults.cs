using Antlr4.Runtime;
using HexIDE.Runtime.BuiltinControls;

namespace HexIDE.Runtime.Interpreter;

// A Let that reaches a control through what holds it: its form, a control array, an object's field, or Controls. VB6 sets the
// control's default property, as it does for the bare name (all measured, #790).
public partial class StatementExecutor
{
    /// <summary><c>F1.Text1 = 5</c>, and <c>k.o = 5</c> where a class's or a form's variable holds a control.</summary>
    private bool LetIntoMember(Vb6Value receiver, int slot, Vb6Value held, Vb6Value value, VB6Parser.LetStmtContext context)
    {
        if (!IsObjectReference(held))
            return false;
        // A form's own control is typed, so Null is 94. An object's variable is reached as Object is, one declared As TextBox
        // included, and there it's 13 (measured).
        var state = interpreter.ExecutionContext.State;
        var late = ReachedLate(receiver);
        if (held.Value is ControlArrayGroup)
            throw late ? new VBRunTimeException(context, VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment)
                : new VBCompileErrorException("Argument not optional");
        return TryLetIntoObject(late || !state.IsValue(slot) ? held.AsVariant() : held, value, state.DeclaredViewOf(slot),
            context.implicitCallStmt_InStmt().GetText(), context);
    }

    /// <summary><c>F1.T(1) = 5</c> with T a control array, and <c>o.Controls("Text1") = 5</c>. False for any other member.</summary>
    private async Task<bool> LetIntoIndexed(Vb6Value receiver, VbObject form, VB6Parser.ICS_S_MemberCallContext member,
        Vb6Value value, VB6Parser.LetStmtContext context)
    {
        if (member.iCS_S_ProcedureOrArrayCall() is not { } call || call.argsCall().Length != 1)
            return false;
        var name = UdtFieldName(member);
        // VB6 compiles this only through Object.
        if (form.ClassDef.Kind == InterpreterModuleKind.Form && name.Equals("Controls", StringComparison.OrdinalIgnoreCase)
            && (ExpressionExecutor.IsLateBoundMemberRead(receiver) || !BasicInterpreter.CallsLateBound(receiver)))
        {
            if (!BasicInterpreter.CallsLateBound(receiver))
                throw new VBCompileErrorException(FormMembers.AssignToReadOnly);
            var at = await expressionExecutor.EvaluateCallArgs(call.argsCall(0));
            var control = await interpreter.Loading((Form: form, At: at), static s => FormMembers.ReadControlsItem(s.Form, s.At));
            return TryLetIntoObject(control, value, null, context.implicitCallStmt_InStmt().GetText(), context);
        }
        if (await expressionExecutor.ControlArrayOf(receiver, name, context) is not { } array)
            return false;
        interpreter.NoteMemberAccess(form, array.Name, currentModule.Name, context.Start.Line);
        var held = new Vb6Value(array);
        LetIntoElement(ReachedLate(receiver) ? held.AsVariant() : held, await expressionExecutor.EvaluateCallArgs(call.argsCall(0)), value,
            context);
        return true;
    }

    /// <summary><c>f("Text1") = "x"</c>, which VB6 compiles only where it finds the member as it runs (measured, #9027).</summary>
    private async Task<bool> LetIntoFormsControl(Vb6Value receiver, List<CallArg> at, Vb6Value value, string text, ParserRuleContext context)
    {
        // Its Controls in a variable take it as well.
        if (receiver.Value is FormControls controls && at.Count > 0 && ReachedLate(receiver))
            return TryLetIntoObject(controls.ReadItem([.. at.Select(index => index.Value)]), value, null, text, context);
        if (receiver.Value is not VbObject { ClassDef: { Kind: InterpreterModuleKind.Form, PrePass.DefaultMember: null } } form || at.Count == 0)
            return false;
        if (!BasicInterpreter.CallsLateBound(receiver))
            throw new VBCompileErrorException(FormMembers.AssignToReadOnly);
        return TryLetIntoObject(await interpreter.FormsControl(form, at), value, null, text, context);
    }

    /// <summary><c>Item(i) = 5</c> on a form's Controls or a control array, which gives a Variant whatever it is read from.</summary>
    private async Task<bool> LetIntoItem(Vb6Value receiver, VB6Parser.ICS_S_MemberCallContext member, Vb6Value value,
        VB6Parser.LetStmtContext context)
    {
        if (receiver.Value is not (FormControls or ControlArrayGroup) || member.iCS_S_ProcedureOrArrayCall() is not { } call
            || call.argsCall().Length != 1 || !UdtFieldName(member).Equals("Item", StringComparison.OrdinalIgnoreCase))
            return false;
        var indexes = await expressionExecutor.EvaluateCallArgs(call.argsCall(0));
        if (receiver.Value is FormControls controls)
            TryLetIntoObject(controls.ReadItem(indexes), value, null, context.implicitCallStmt_InStmt().GetText(), context);
        else
            LetIntoElement(receiver, indexes, value, context);
        return true;
    }

    private void LetIntoElement(Vb6Value array, List<Vb6Value> indexes, Vb6Value value, VB6Parser.LetStmtContext context)
    {
        // Two indexes don't compile where VB6 knows the array, and are 450 where it finds it as the program runs (measured).
        var late = ReachedLate(array);
        if (indexes.Count != 1)
            throw late ? new VBRunTimeException(context, VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment)
                : new VBCompileErrorException("Wrong number of arguments or invalid property assignment");
        var element = ExpressionExecutor.ReadControlArrayElement((ControlArrayGroup)array.Value!, indexes[0], context);
        TryLetIntoObject(late ? element.AsVariant() : element, value, null,
            context.implicitCallStmt_InStmt().GetText(), context);
    }

    /// <summary>
    /// <c>a(1) = 5</c> where the array holds objects: it sets the default member of the one there, which stays. It used to be
    /// replaced by the 5. False where the array holds no objects.
    /// </summary>
    private async Task<bool> LetIntoElementObject(Vb6Value holder, VBArray array, Vb6Value element, Vb6Value value, ParserRuleContext target,
        ParserRuleContext context)
    {
        if (array.ObjectElementView is null)
            return false;
        // One never set is Nothing.
        if (!IsObjectReference(element))
            throw new VBRunTimeException(context, VBStandardError.ObjectVariableOrWithBlockVariableNotSet);
        var view = interpreter.ProjectClassFor(array.DeclaredClass ?? "");
        value = await ForDefaultOf(element, value, context, view);
        var read = ExpressionExecutor.ElementAsRead(holder, array, element);
        return await LetClassDefault(read, value, view is not null, context, array.DeclaredClass)
            || TryLetIntoObject(read, value, array.DeclaredClass, target.GetText(), context);
    }

    private static bool ReachedLate(Vb6Value receiver) => ExpressionExecutor.IsLateBoundMemberRead(receiver)
        || string.Equals(receiver.DeclaredAs, "Form", StringComparison.OrdinalIgnoreCase);
}
