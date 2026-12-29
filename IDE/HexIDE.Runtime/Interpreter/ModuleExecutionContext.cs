using Antlr4.Runtime;

namespace HexIDE.Runtime.Interpreter;

public class ModuleExecutionContext
{
    private ExecutionState state = new();

    public ExecutionState State => state;

    /// <summary>
    /// Write a named variable, coercing to the slot's declared type on the way in.
    ///
    /// This is the single sink every named write goes through — Let, Set, For counters, For Each elements,
    /// object field writes — so the coercion belongs here rather than at each call site. A slot with no declared
    /// type is a Variant and takes the value unchanged, which is exactly the old behaviour.
    /// </summary>
    /// <param name="fillingConstant">
    /// Set only by the Const statement, which fills the slot the pre-pass hoisted, and fills it again for each instance
    /// of a class. Every other store into a Const is refused.
    /// </param>
    public bool TryUpdateVariable(ExecutionEnvironment env, string name, Vb6Value value, ParserRuleContext? ctx = null,
        bool fillingConstant = false)
    {
        if (env.TryGetVariableLocation(name, out var loc))
        {
            NoteImplicitMemberAccess(env, name);
            // An Enum member and a user Const are constants. VB6 refuses `pTwo = 5`, `MK = 2` and `Set MK = Nothing` at
            // compile time with "Assignment to constant not permitted" (measured, #1003: a module Const, a local one, a
            // class's, `Module1.MK = 2` and `MK = MK + 1` alike); the walk can only refuse it here, as the statement runs,
            // which is the translation interpreter-core:40-42 prescribes. Checked before the coercion, because the write
            // is not going to happen and a coercion error would name the wrong problem. A statement VB6 refuses with
            // another message checks first (StatementExecutor.RefuseConstantTarget): For, For Each, Mid, ReDim and Erase.
            if (state.IsReadOnly(loc) || state.IsConstant(loc) && !fillingConstant)
            {
                if (state.TryRead(loc, out var binding) && binding.Value is BuiltinControls.VBUserControl.Extender)
                    throw BuiltinControls.VBUserControl.Extender.Refused("Assignment to Extender");
                throw new VBCompileErrorException($"Assignment to constant not permitted ({name})");
            }

            // A variable holding an array one of whose elements a running call holds ByRef is locked: `d = e`, and `v = 5` for a
            // Variant holding the array, raise 10 and leave it as it was (measured, #1455). So does replacing a whole record whose
            // Variant field holds the array (measured, #8197). For Each also holds the lock against Let and Set (#7998).
            if (state.MayHaveLockedArrays && state.TryRead(loc, out var current))
            {
                RefuseLockedArrayStore(current, ctx);
                if (current.Value is VbUdt { HoldsLockedVariantArray: true })
                    throw new VBRunTimeException(ctx, VBStandardError.ThisArrayIsFixedOrTemporarilyLocked);
            }
            if (state.DeclaredTypeOf(loc) is { } declared)
                value = VbNumeric.CoerceOnDeclaredStore(value, declared, ctx);
            if (state.FixedStringWidthOf(loc) is { } width)
                value = FixedLengthString.Store(value, width, ctx);
            // #4864: Control still selects late binding on reads, but these measured non-controls
            // cannot replace a scalar's reference. Parameters and other object kinds remain unmeasured.
            if (state.DeclaredViewOf(loc) == "Control" && !env.Parameters.Contains(name)
                && value.Value is VbObject { ClassDef.HostedControl: false } or VbCollection
                    or AvaloniaInterop.ControlFont or FormControls)
                throw new VBRunTimeException(ctx, VBStandardError.TypeMismatch);
            // A class-typed slot enforces its name: the object must BE that class or implement it as an
            // interface. Anything else is Err 13 "Type mismatch" at the Set — measured, both for two unrelated
            // classes and for an interface-typed slot given a non-implementer. Nothing always stores (its Value
            // is null); measured intrinsic and common controls are checked by their runtime class too.
            CheckObjectStore(value, value.Value is VbCollectionEnumerator
                ? state.DeclaredViewOf(loc) : state.DeclaredClassOf(loc), ctx);
            if (value.Value is not null && !BasicInterpreter.IsNoObject(value) && env.ObjectTypeOf(name) is { } type && !type.Takes(value))
                throw new VBRunTimeException(ctx, VBStandardError.TypeMismatch);
            // A Function's own name has its class here and not in the slot, and so has a parameter that was left out. Both may be given on from inside, as an Object
            // (measured, #7865).
            state[loc] = value.KeptAs(env.ReturnClass is { } result && string.Equals(name, env.ReturnName, StringComparison.OrdinalIgnoreCase)
                ? result : state.ReceiverReadViewOf(loc));
            return true;
        }

        return false;
    }

    internal static void RefuseLockedArrayStore(Vb6Value current, ParserRuleContext? ctx)
    {
        if (current.Value is VBArray { IsLocked: true })
            throw new VBRunTimeException(ctx, VBStandardError.ThisArrayIsFixedOrTemporarilyLocked);
    }

    // Scalar slots and array elements enforce the same object type (measured, #1482).
    internal static void CheckObjectStore(Vb6Value value, string? declaredClass, ParserRuleContext? ctx = null, bool builtinUdtField = false)
    {
        // #3924: built-in Type fields retain their kind, separately from project classes of the same name.
        if (builtinUdtField && value.Value is not null && declaredClass is not null)
        {
            var accepted = declaredClass.ToLowerInvariant() switch
            {
                "stdfont" => value.Value is AvaloniaInterop.ControlFont,
                "stdpicture" => value.Value is PanelPicture,
                "textbox" => value.Value is BuiltinControls.VBTextBox,
                "control" => value.Value is Avalonia.Controls.Control,
                "form" => value.Value is VbObject { ClassDef.Kind: InterpreterModuleKind.Form },
                // A control class, or one of the project's forms. The object's own class is checked below (#7624).
                _ => ControlObjectType.IsIntrinsic(declaredClass)
                    ? value.Value is Avalonia.Controls.Control : value.Value is VbObject,
            };
            if (!accepted) throw new VBRunTimeException(ctx, VBStandardError.TypeMismatch);
        }
        // #1563: inspect the object itself, even through Object/Variant, before replacing the old reference.
        // ControlTypeName also distinguishes the two scroll bars. UserControl TypeName remains unmeasured (#1631).
        if (declaredClass is not null && value.Value is Avalonia.Controls.Control control
            && control is not BuiltinControls.VBUserControl
            && VB6BuiltIns.ControlTypeName(control) is { } controlClass && ControlObjectType.IsIntrinsic(controlClass)
            && !declaredClass.Equals("Object", StringComparison.OrdinalIgnoreCase)
            && !declaredClass.Equals("Control", StringComparison.OrdinalIgnoreCase)
            && !declaredClass.Equals(controlClass, StringComparison.OrdinalIgnoreCase))
            throw new VBRunTimeException(ctx, VBStandardError.TypeMismatch);
        // A placed UserControl isn't what it implements. Its Object is: `Set x = UC11` is 13 for an interface, and `Set x = UC11.Object` isn't (measured, #7865).
        if (declaredClass is not null && value.Value is BuiltinControls.VBUserControl { Context.FormInstance: { } placed }
            && VbInterface.Implements(placed.ClassDef, declaredClass))
            throw new VBRunTimeException(ctx, VBStandardError.TypeMismatch);
        if (value.Value is VbCollectionEnumerator && declaredClass is not null
            && !declaredClass.Equals("IUnknown", StringComparison.OrdinalIgnoreCase))
            throw new VBRunTimeException(ctx, VBStandardError.TypeMismatch);
        if (declaredClass is not null && ControlObjectType.IsDeclared(declaredClass)
            && value.Value is not null
            && !declaredClass.Equals(ControlObjectType.Of(value.Value), StringComparison.OrdinalIgnoreCase))
            throw new VBRunTimeException(ctx, VBStandardError.TypeMismatch);
        if (declaredClass is not null
            && value.Value is VbObject incoming
            && !VbInterface.IsAssignableTo(incoming, declaredClass))
            throw new VBRunTimeException(ctx, VBStandardError.TypeMismatch);
        // A Collection, likewise, goes only into a Collection-typed slot of the class-typed ones (measured, #1471).
        if (declaredClass is { } classTyped && value.Value is VbCollection
            && !ExpressionExecutor.IsCollectionType(classTyped))
            throw new VBRunTimeException(ctx, VBStandardError.TypeMismatch);
    }

    public bool TryGetVariable(ExecutionEnvironment env, string name, out Vb6Value value) =>
        TryRead(env, name, out value, inspecting: false);

    internal bool TryGetVariable(ExecutionEnvironment env, string name, out Vb6Value value, bool trackMemberAccess) =>
        TryRead(env, name, out value, inspecting: false, trackMemberAccess);

    /// <summary>
    /// Read a variable for the debugger: as <see cref="TryGetVariable"/> does, except that a form's control is read even
    /// before the form has loaded, and a form's name holding no instance reads as the Nothing it holds. Locals and the
    /// watch window only look: a program reading either loads the form or makes its instance (#822), and the debugger
    /// mustn't.
    /// </summary>
    public bool TryInspectVariable(ExecutionEnvironment env, string name, out Vb6Value value) =>
        TryRead(env, name, out value, inspecting: true);

    private bool TryRead(ExecutionEnvironment env, string name, out Vb6Value value, bool inspecting, bool trackMemberAccess = true)
    {
        if (env.TryGetVariableLocation(name, out var loc))
        {
            if (!inspecting && trackMemberAccess) NoteImplicitMemberAccess(env, name);
            if (!inspecting && state.PendingControlOf(loc) is { } form)
                throw new FormLoadNeeded(form, name);
            if (inspecting)
            {
                if (!state.TryRead(loc, out value))
                    return false;
            }
            else
                value = state[loc];
            // A form's name holding no instance makes one where it's read, as VB6's predeclared name does (#822). Only
            // through the name: a ByRef parameter aliasing the slot reads the Nothing it holds.
            if (!inspecting && value.Type == Vb6Value.ValueType.Object && value.Value is null
                && state.DefaultFormOf(loc) is { } module
                && string.Equals(name, module.Name, StringComparison.OrdinalIgnoreCase))
                throw new FormInstanceNeeded(module);
            // A variable declared As New holding Nothing makes its object where it's read, any read (#435). Not through a
            // parameter, the one other name a slot is reached by: a ByRef parameter aliasing the slot reads the Nothing it
            // holds, even one of the same name (measured: `Set x = Nothing` in the callee, then `x Is Nothing` there, is
            // True).
            if (!inspecting && value.Type == Vb6Value.ValueType.Object && value.Value is null
                && state.AutoNewOf(loc) is { } autoNew && !env.Parameters.Contains(name))
                throw new AutoInstanceNeeded(loc, autoNew);
            // A slot with a declared type is a ceiling: overflowing it is Err 6, where a Variant would widen.
            // Marked on the VALUE because fixedness propagates through sub-expressions — `(a + 0) * 3` with a
            // declared `a` still raises Err 6, measured. (#122)
            //
            // Set AND cleared, because the flag rides on the value and would otherwise be inherited from
            // whatever was stored: `a = 30000` puts a LITERAL (fixed) into an undeclared slot, and reading it
            // back as fixed would make `a * b` overflow where VB6 widens. The slot decides, not the history.
            //
            // An untyped or Variant parameter is a Variant, though it may share a caller's typed slot: measured, #1001, a
            // `v As Variant` or an untyped `v` given a `Dim n As Integer` holding 5 widens `v * 7000` to a Long 35000. The
            // name decides that, since the slot is the caller's. A slot known to be a Variant reads as a Variant's too
            // (#987), and that includes a Const declared As Variant. Every other Const, and an Enum member, is typed
            // (measured, #1005: `K * m` with `Const K = 5` and `m As Integer` 7000 overflows, and `Select Case mFive`
            // converts `Case 4.6` into 5). A slot that is none of these, such as an object's, reads as neither, and
            // compares as it always has.
            // A Function's own As Object or As Variant return slot also late-binds member reads (#7539, D22).
            // Without a type, or As Variant, its name is a Variant whatever it holds, as a variable is (measured, #8985).
            var variantReturn = env.ReturnsVariant && string.Equals(name, env.ReturnName, StringComparison.OrdinalIgnoreCase)
                && !state.IsDeclaredArray(loc);
            var variantObjectReturn = variantReturn && value.IsObject;
            value = env.VariantParameters.Contains(name) || variantReturn ? value.AsVariant()
                : state.DeclaredTypeOf(loc) != null ? value.AsFixedType()
                : state.IsVariant(loc) && !env.ReadsAsClass(name) ? value.AsVariant()
                : state.IsConstant(loc) || state.IsReadOnly(loc) ? value.AsFixedType()
                : value.AsVariantSubtype();
            // And the NAME the slot was declared with, for a class-typed or Object slot — set and cleared by the same
            // rule and for the same reason. This is what an `As IFoo` read carries into member dispatch.
            // A parameter As Object reads as that, and a Variant one as a Variant, whatever the caller's variable is declared as (measured,
            // #8946). So does a Function's own name.
            var receiverView = env.ObjectParameters.Contains(name) || variantObjectReturn && env.ReturnsObject ? "Object"
                : env.VariantParameters.Contains(name) || variantObjectReturn ? null
                : env.ByRefReceiverView(name) ?? state.ReceiverReadViewOf(loc) ?? state.DeclaredViewOf(loc);
            value = value.ViewedFromSlot(receiverView, state.HasSpecificReadView(loc));
            return true;
        }
        value = default;
        return false;
    }

    private static void NoteImplicitMemberAccess(ExecutionEnvironment env, string name)
    {
        if (env.Instance is { } instance
            && !ReferenceEquals(env, instance.InstanceEnv)
            && instance.Terminated
            && !env.TryGetOwnVariableLocation(name, out _)
            && instance.InstanceEnv.TryGetOwnVariableLocation(name, out var fieldSlot)
            && (!instance.ClassDef.ModuleEnv.TryGetOwnVariableLocation(name, out var sharedSlot) || sharedSlot != fieldSlot))
            instance.Interpreter?.NoteMemberAccess(instance, name);
    }

    /// <summary>What <paramref name="name"/>'s slot was declared as, for the Locals window's Type column (#2700): its
    /// scalar type, its class or <c>Object</c>, and whether it is known to be a Variant. A slot with none of the three, a
    /// UDT's or an array's, is one whose declaration the slot doesn't record. Null when there is no such variable.</summary>
    internal (Vb6Value.ValueType? Scalar, string? Class, bool IsVariant)? DeclarationOf(ExecutionEnvironment env, string name) =>
        env.TryGetVariableLocation(name, out var location)
            ? (state.DeclaredTypeOf(location), state.DeclaredViewOf(location), state.IsVariant(location))
            : null;

    /// <summary>Allocate a slot for <paramref name="name"/>. Pass <paramref name="declaredType"/> for a
    /// variable declared <c>As T</c> with a coercible scalar T; leave it null for a Variant, an array, an
    /// object or a UDT, whose slots are replaced wholesale rather than coerced.</summary>
    public void AllocVariable(ExecutionEnvironment env, string name, Vb6Value value,
        Vb6Value.ValueType? declaredType = null, string? declaredClass = null)
    {
        var loc = state.Alloc(value, declaredType, declaredClass);
        env.AllocatedSlots?.Add(loc);
        env.DefineVariable(name, loc);
    }

    /// <summary>Makes a variable that no statement declares, on its first use.</summary>
    internal void AllocUndeclared(ExecutionEnvironment env, string name, Vb6Value value, Vb6Value.ValueType? type = null)
    {
        AllocVariable(env, name, value, type);
        env.OwnUndeclared(name);
    }

    internal void AllocNamedControl(ExecutionEnvironment env, string name, Vb6Value value)
    {
        AllocVariable(env, name, value);
        if (!env.TryGetOwnVariableLocation(name, out var loc))
            return;
        state.MarkSpecificReadView(loc);
        state.MarkValue(loc);
    }

    internal void SetReceiverReadView(ExecutionEnvironment env, string name, string? view)
    {
        if (view is not null && env.TryGetOwnVariableLocation(name, out var loc))
            state.SetReceiverReadView(loc, view);
    }
}
