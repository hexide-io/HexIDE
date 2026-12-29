using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia.Controls;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.BuiltinControls;

namespace HexIDE.Runtime.Interpreter;

public partial class BasicInterpreter
{
    // SP6 native and p-code measurements: #4520, oracle PR #4759. Dispatch shares the parse-tree helpers.
    private async Task<Vb6Value> CallControlByName(Vb6Value receiver, string name, long kind, IReadOnlyList<CallArg> callArgs,
        Stack<List<Vb6Value>>? callerFrames)
    {
        if (kind is not (1 or 2 or 3 or 4 or 8)) throw CallByNameMissingMember();
        var args = new List<Vb6Value>();
        for (var i = 3; i < callArgs.Count; i++) args.Add(callArgs[i].Value);
        // VbLet and VbSet need a value, and that comes before the name (#7569).
        if (kind is 4 or 8 && args.Count == 0)
            throw new VBRunTimeException(VBStandardError.ObjectDoesntSupportNamedArguments);
        if (receiver.Value is VbObject form)
            return await CallFormByName(form, receiver, name, kind, callArgs, args, callerFrames);

        var control = (Control)receiver.Value!;
        if (control is VBUserControl && kind == 2 && args.Count == 0 && UserControlMembers.LacksExtenderProperty(name)
            && PlacedUserControlMembers.IsUnexposed(receiver, name))
            UserControlMembers.Check(receiver.ViewedAs("Object"), name, reading: true);
        if (control is VBOLE)
        {
            if (kind != 2 || args.Count != 0) throw OleMembers.Refused(name);
            // #790's default-member probe read 394 on the write-only OLE default.
            if (IsCallByNameDefault(name))
                throw new VBRunTimeException(VBStandardError.PropertyGetCantBeExecutedOnWriteOnlyProperty);
            try
            {
                return await ControlMembers.Read(receiver, name, null);
            }
            catch (VBRunTimeException ex) when (ex.Error.ErrNo == VBStandardError.NoObject.ErrNo
                || ex.Error.ErrNo == VBStandardError.ObjectNotAnArray.ErrNo)
            {
                // Oracle PR #5333: these two errors keep their numbers through CallByName and lose their descriptions.
                throw new VBRunTimeException(new VBStandardError(ex.Error.ErrNo, VbErrorMessages.ApplicationDefined));
            }
        }
        if (control is not (VBCommonDialog or PendingControl) && !ControlObjectType.IsIntrinsic(VB6BuiltIns.ControlTypeName(control)))
            throw new NotImplementedException("CallByName on this control is not implemented (#7723)");
        receiver = new Vb6Value(control).ViewedAs("Object");
        var usesDefault = IsCallByNameDefault(name);
        if (usesDefault)
        {
            name = control switch
            {
                VBImage or VBPictureBox => "Picture",
                VBMenu => "Enabled",
                _ => ControlMembers.DefaultMember(receiver)
                    ?? throw new NotImplementedException("CallByName default member on this control is not implemented (#7723)"),
            };
        }

        // Neither has a window to drag, so a Drag that VB6 takes does nothing.
        if (control is VBShape or VBLine && kind is 1 or 3 && name.Equals("Drag", StringComparison.OrdinalIgnoreCase))
        {
            CallByNameArity(args.Count, 0, 1);
            if (args.Count == 1 && Convert.ToInt32(VB6BuiltIns.NarrowNum(args[0], Vb6Value.ValueType.Integer).Value) is < 0 or > 2)
                throw new VBRunTimeException(VBStandardError.InvalidProcedureCall);
            return new Vb6Value(Vb6Value.ValueType.EmptyVariant);
        }
        var member = CheckCallByNameMember(control, name, kind, args);
        var property = name.ToUpperInvariant();
        var method = AvaloniaMethodsInteroperability.CallByNameArity(control, name);
        if (method is not null)
        {
            if (kind is not (1 or 3)) throw CallByNameMissingMember();
            CallByNameArity(args.Count, method.Value.Min, method.Value.Max);
            if (name.Equals("Refresh", StringComparison.OrdinalIgnoreCase) && !ControlRefresh.Takes(control))
                throw new NotImplementedException("CallByName Refresh result is unmeasured and not implemented (#991, #7723)");
            var result = await receiver.CallAsync(name, args, null);
            return result == Vb6Value.Nothing ? new Vb6Value(Vb6Value.ValueType.EmptyVariant) : result;
        }
        if (kind == 1) throw CallByNameMissingMember();
        if (member is { } declared)
        {
            CheckCallByNameArguments(declared, property, usesDefault, kind, args);
            // No Let: 383 for what only a running program has, and 382 for what only the designer sets.
            if (kind == 4 && declared is VB6ControlMembers.MemberKind.Scalar or VB6ControlMembers.MemberKind.Indexed && VB6ControlMembers.LacksLet(VB6BuiltIns.ControlTypeName(control), name))
                throw new VBRunTimeException(property is "HWND" or "HDC" or "LISTCOUNT" or "NEWINDEX" or "SELCOUNT" or "LIST"
                    ? VBStandardError.PropertySetCantBeUsedWithAReadOnlyProperty : VBStandardError.PropertySetCantBeExecutedAtRunTime);
        }
        var indexed = ListMembers.IsList(control) && (name.Equals("List", StringComparison.OrdinalIgnoreCase)
            || (control is VBListBox && name.Equals("Selected", StringComparison.OrdinalIgnoreCase))
            || (!FileSystemListMembers.IsFileSystemList(control) && name.Equals("ItemData", StringComparison.OrdinalIgnoreCase)));
        try
        {
            if (kind is 2 or 3)
            {
                CheckCallByNamePropertyArity(args.Count, indexed ? 1 : 0);
                // The measured Label read is VbGet of Tag (#7539).
                var value = await ControlMembers.Read(receiver, name, indexed ? args : null, classifyMissing: true);
                if (usesDefault && (control is VBImage or VBPictureBox) && value.Value is PanelPicture picture)
                {
                    if (picture.FileBytes.Length == 0) return new Vb6Value(0L);
                    throw new NotImplementedException("CallByName on a nonempty default picture handle is not implemented (#7723)");
                }
                return value;
            }

            if (kind == 4) CheckCallByNamePropertyArity(args.Count, indexed ? 2 : 1);
            else CallByNameArity(args.Count, indexed ? 2 : 1, indexed ? 2 : 1);
            var operand = args[^1];
            args.RemoveAt(args.Count - 1);
            if ((kind == 8 || IsCallByNameObject(operand)) && WriteCallByNameObject(control, property, kind, operand))
                return new Vb6Value(Vb6Value.ValueType.EmptyVariant);
            if (kind == 8)
            {
                var current = await ControlMembers.Read(receiver, name, indexed ? args : null, classifyMissing: true);
                if (IsCallByNameObject(current))
                    throw new NotImplementedException("CallByName Set on this object property is not implemented (#7723)");
                throw CallByNameMissingMember();
            }
            var scalar = ObjectAsValue.Scalar(await ResolveDefaultMember(operand, callerFrames: callerFrames), null);
            if (control is VBImage && property == "PICTURE")
                throw new VBRunTimeException(VBStandardError.TypeMismatch);
            if (!ControlMembers.TryWrite(receiver, name, indexed ? args : null, scalar))
            {
                VB6ControlMembers.RefuseUnresolved(receiver, name);
                throw CallByNameMissingMember();
            }
            return new Vb6Value(Vb6Value.ValueType.EmptyVariant);
        }
        catch (VBMethodOrDataMemberNotFoundException)
        {
            throw CallByNameMissingMember();
        }
        catch (VBRunTimeException ex) when (control is VBTimer && property == "INDEX"
            && ex.Error.ErrNo == VBStandardError.ObjectNotAnArray.ErrNo)
        {
            // The Timer oracle (#801) records the dispatch description for 343.
            throw new VBRunTimeException(new VBStandardError(ex.Error.ErrNo, VbErrorMessages.ApplicationDefined));
        }
    }

    private async Task<Vb6Value> CallFormByName(VbObject form, Vb6Value receiver, string name, long kind,
        IReadOnlyList<CallArg> callArgs, List<Vb6Value> args, Stack<List<Vb6Value>>? callerFrames)
    {
        if (IsCallByNameDefault(name))
        {
            if (kind is not (2 or 3)) throw CallByNameMissingMember();
            CallByNameArity(args.Count, 1, 1);
            return await Loading((Form: form, Args: args), static s => FormMembers.ControlsItem(s.Form, s.Args));
        }
        var members = form.ClassDef.PrePass;
        // Through an interface only what that declares is there, and nothing that every form has (measured, #7865).
        if (receiver.KeptInterface is not null || members.Procedures.ContainsKey(name) || members.Properties.ContainsKey(name) || members.PublicVariables.Contains(name))
            return await CallInstanceByName(form, receiver, name, kind, callArgs, callerFrames);
        if (members.PrivateVariables.Contains(name)) throw CallByNameMissingMember();

        var (found, field) = await ReadVariable(form.InstanceEnv, name);
        if (found && field.Value is ControlArrayGroup group && name.Equals(group.Name, StringComparison.OrdinalIgnoreCase))
        {
            if (kind is not (2 or 3)) throw CallByNameMissingMember();
            CallByNameArity(args.Count, 0, 1);
            return args.Count == 0 ? field : ExpressionExecutor.ReadControlArrayElement(group, args[0], null);
        }
        if (found && field.Value is Control namedControl
            && name.Equals(VBProps.GetName(namedControl), StringComparison.OrdinalIgnoreCase))
        {
            if (kind == 4) throw new VBRunTimeException(VBStandardError.TypeMismatch);
            if (kind is not (2 or 3)) throw CallByNameMissingMember();
            CallByNameArity(args.Count, 0, 0);
            return field;
        }
        if (!FormMembers.IsMember(form, name, out var member)) throw CallByNameMissingMember();
        var window = await Loading((Form: form, Member: name), static s => s.Form.BuiltInMembersFor(s.Member));
        if (member.IsMethod)
        {
            if (kind is not (1 or 3)) throw CallByNameMissingMember();
            CallByNameArity(args.Count, member.RequiredArgs, member.MaxArgs);
            if (name.Equals("Refresh", StringComparison.OrdinalIgnoreCase))
                throw new NotImplementedException("CallByName Refresh result is unmeasured and not implemented (#991, #7723)");
            var result = FormMembers.Call(form, name, args);
            return result == Vb6Value.Nothing ? new Vb6Value(Vb6Value.ValueType.EmptyVariant) : result;
        }
        if (kind is 2 or 3)
        {
            CheckCallByNamePropertyArity(args.Count, 0);
            return FormMembers.Read(form, name);
        }
        if (kind == 1 || kind == 8 && !member.CanSet) throw CallByNameMissingMember();
        if (kind == 4) CheckCallByNamePropertyArity(args.Count, 1);
        else CallByNameArity(args.Count, 1, 1);
        // VbSet as Set does it, and VbLet of a picture as an assignment on an Object does (#8883).
        if (FormMembers.IsPicture(name) && (kind == 8 || IsCallByNameObject(args[0])))
        {
            FormMembers.WritePictureProperty(form, name, args[0], byReference: kind == 8);
            return new Vb6Value(Vb6Value.ValueType.EmptyVariant);
        }
        if (window is not null && (kind == 8 || IsCallByNameObject(args[0]))
            && WriteCallByNameObject(window, name.ToUpperInvariant(), kind, args[0]))
            return new Vb6Value(Vb6Value.ValueType.EmptyVariant);
        if (kind == 8)
            throw new NotImplementedException("CallByName Set on this object property is not implemented (#7723)");
        FormMembers.Write(form, name, member,
            ObjectAsValue.Scalar(await ResolveDefaultMember(args[0], callerFrames: callerFrames), null), lateBound: true);
        return new Vb6Value(Vb6Value.ValueType.EmptyVariant);
    }

    // A control answers the names on its own list, and no others (#7569). What the project's provider adds to one comes first,
    // then the measured exceptions. A control with no list, such as a CommonDialog, isn't checked here.
    private static VB6ControlMembers.MemberKind? CheckCallByNameMember(Control control, string name, long kind, IReadOnlyList<Vb6Value> arguments)
    {
        var type = VB6BuiltIns.ControlTypeName(control);
        if (!VB6ControlMembers.HasList(type)) return null;
        if (RDCoreMembers.Has(control, name)) return VB6ControlMembers.MemberKind.Scalar;
        if (CallByNameExceptions.For(type, name, kind, arguments) is { } error) throw new VBRunTimeException(error);
        return VB6ControlMembers.KindOf(type, name) ?? throw CallByNameMissingMember();
    }

    // What VB6 raises for the arguments and values a property doesn't take, by how the type library declares it: callbyname.md,
    // "Every name on each control's own list" (#7569). An argument to a property that takes none is 385, or 344 where the property
    // was reached as the control's default. What's left here for an object property is an index into the object's own default
    // member, which isn't done.
    private static void CheckCallByNameArguments(VB6ControlMembers.MemberKind declared, string property, bool usesDefault, long kind,
        List<Vb6Value> args)
    {
        var writes = kind is 4 or 8;
        var extra = args.Count > (writes ? 1 : 0);
        var isForm = writes && args.Count == 1 && args[0].Value is VbObject { ClassDef.Kind: InterpreterModuleKind.Form };
        var notTaken = usesDefault ? VBStandardError.MustSpecifyIndexForObjectArray : VBStandardError.NeedPropertyArrayIndex;
        switch (declared)
        {
            case VB6ControlMembers.MemberKind.Scalar:
                if (kind == 8) throw CallByNameMissingMember();
                if (extra) throw new VBRunTimeException(notTaken);
                if (isForm) throw new VBRunTimeException(VBStandardError.TypeMismatch);
                break;
            case VB6ControlMembers.MemberKind.Indexed:
                if (kind == 8) throw CallByNameMissingMember();
                if (!extra) throw new VBRunTimeException(VBStandardError.NeedPropertyArrayIndex);
                break;
            case VB6ControlMembers.MemberKind.Picture:
                if (extra) throw new VBRunTimeException(notTaken);
                if (writes && !IsCallByNameObject(args[0])) throw new VBRunTimeException(VBStandardError.TypeMismatch);
                if (isForm)
                    throw new VBRunTimeException(property == "IMAGE" ? VBStandardError.PropertySetCantBeUsedWithAReadOnlyProperty
                        : VBStandardError.InvalidPicture);
                break;
            case VB6ControlMembers.MemberKind.Object:
                if (kind == 8 && extra) throw new VBRunTimeException(VBStandardError.NeedPropertyArrayIndex);
                if (kind == 8 && !IsCallByNameObject(args[0])) throw new VBRunTimeException(VBStandardError.TypeMismatch);
                // Neither holds anything until a program sets it, so there's no object to index or to assign through.
                if (property == "DATASOURCE" && (extra || kind == 4))
                    throw new VBRunTimeException(VBStandardError.ObjectVariableOrWithBlockVariableNotSet);
                if (property == "DATAFORMAT" && (extra || kind == 4)) throw CallByNameMissingMember();
                // A form's own default takes one index. A Font's takes none, which VB6 minds only when it writes.
                if (property is "PARENT" or "CONTAINER" && kind != 4 && args.Count > 1)
                    throw new VBRunTimeException(VBStandardError.MustSpecifyIndexForObjectArray);
                if (property == "FONT" && kind == 4 && extra)
                    throw new VBRunTimeException(VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment);
                if (extra)
                    throw new NotImplementedException("CallByName with an index into the property's object is not implemented (#7723)");
                if (property is "PARENT" or "CONTAINER" && kind == 4)
                {
                    if (!IsCallByNameObject(args[0])) throw CallByNameMissingMember();
                    if (isForm) throw new VBRunTimeException(VBStandardError.TypeMismatch);
                }
                if (property == "FONT" && isForm) throw new VBRunTimeException(VBStandardError.TypeMismatch);
                break;
        }
    }

    private static bool IsCallByNameDefault(string name) =>
        name.Length == 0 || name.Equals("_Default", StringComparison.OrdinalIgnoreCase);

    private static bool WriteCallByNameObject(Control control, string property, long kind, Vb6Value value)
    {
        switch (property)
        {
            case "FONT" when ControlFont.AppliesTo(control):
                if (ControlFont.IsAbsent(control)) throw CallByNameMissingMember();
                // Measured (#7569): a Font is taken either way. A Set of Nothing is 380, and of anything else 13, a String naming a
                // font included. A Let of Nothing is 13, and of anything else its value as the font's name.
                if (value.Value is not ControlFont && value != Vb6Value.Nothing)
                    return kind == 4 ? false : throw new VBRunTimeException(VBStandardError.TypeMismatch);
                if (kind == 4 && value == Vb6Value.Nothing)
                    throw new VBRunTimeException(VBStandardError.TypeMismatch);
                ControlFont.Set(control, value);
                return true;
            case "PICTURE" when control is VBImage or VBPictureBox or IPictureButton:
            case "DOWNPICTURE" or "DISABLEDPICTURE" when control is IPictureButton:
                if (value.Value is not PanelPicture && value != Vb6Value.Nothing)
                    throw new NotImplementedException("CallByName Picture Set conversion is not implemented (#7723)");
                return AvaloniaInteroperability.TrySetCallByNamePicture(control, ButtonPictures.PropertyNamed(property)!, value);
            case "DRAGICON" when control is VBCommandButton or VBPictureBox or VBImage or VBTextBox:
            case "MOUSEICON" when control is VBCommandButton:
                return ControlDragIcon.SetFromCallByName(control, property == "MOUSEICON", value);
            case "PARENT" when kind == 8 && (control is VBTimer || ContainerMembers.TryGet(control, "Parent", out _)):
                throw new VBRunTimeException(VBStandardError.PropertySetCantBeUsedWithAReadOnlyProperty);
            case "CONTAINER" when kind == 8:
                return ContainerMembers.TrySet(control, value);
            default:
                return false;
        }
    }

    private static VBRunTimeException CallByNameMissingMember() =>
        new(VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);

    private static void CheckCallByNamePropertyArity(int count, int expected)
    {
        if (count != expected && (expected == 0 || count == 0))
            throw new VBRunTimeException(VBStandardError.NeedPropertyArrayIndex);
        CallByNameArity(count, expected, expected);
    }

    private static void CallByNameArity(int count, int min, int max)
    {
        if (count < min || count > max)
            throw new VBRunTimeException(VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment);
    }
}
