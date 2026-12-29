using System;
using System.Collections.Generic;
using Antlr4.Runtime;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.BuiltinControls;

namespace HexIDE.Runtime.Interpreter;

// The container's view of a project UserControl (#6555, oracle PR #6559).
internal static class PlacedUserControlMembers
{
    internal enum Access { Read, Let, Set, Call }

    // Keep the extender's names and HexIDE's existing shared bindings, even when a setting removes one.
    private static readonly HashSet<string> ExtenderNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Name", "Index", "Parent", "Object", "Container", "Left", "Top", "Width", "Height", "Visible",
        "Tag", "ToolTipText", "TabIndex", "TabStop", "CausesValidation", "HelpContextID", "WhatsThisHelpID",
        "DragMode", "DragIcon", "Default", "Cancel", "Align", "Negotiate", "Move", "SetFocus", "ZOrder",
        "Drag", "ShowWhatsThis", "hWnd", "ScaleX", "ScaleY",
    };

    internal static VbObject? Instance(Vb6Value receiver) =>
        (receiver.Value as VBUserControl)?.Context?.FormInstance;

    internal static bool IsExtenderName(string name) => ExtenderNames.Contains(name);

    private static VbObject? LookupInstance(Vb6Value receiver, string name) =>
        Instance(receiver) is { } instance && !IsExtenderName(name) ? instance : null;

    internal static Vb6Value Resolve(Vb6Value receiver, string name, Access access)
    {
        if (LookupInstance(receiver, name) is not { } instance)
            return receiver;
        // Through an object variable, a Variant or As Control its members are late-bound, as a class's are: found by name first, and
        // refused for how they're used after (measured, #8230).
        var lateBound = BasicInterpreter.CallsLateBound(receiver)
            || string.Equals(receiver.DeclaredAs, "Control", StringComparison.OrdinalIgnoreCase);
        if (!HasPublicMember(instance, name, access) && !(lateBound && HasPublicProcedure(instance, name)))
            return receiver;

        VBProps.RefuseIfRemoved((VBUserControl)receiver.Value!);
        // It also takes a value as an object does (measured, #8211).
        var resolved = Vb6Value.NewObject(instance);
        return lateBound ? resolved.AsVariant() : resolved;
    }

    internal static void RefuseUnexposedMember(Vb6Value reference, VbObject instance, ModuleInfo caller,
        VbObject? callerInstance, string? name, Access access, ParserRuleContext context)
    {
        // Through an interface, `name` is the class's own for one of its members, and Private or not doesn't matter (measured, #7865).
        if (name is not null && VbInterface.LateView(reference) is { } view)
        {
            // Or as it's written, where the caller hasn't looked it up: `Load o.Cmd(1)`.
            var prefix = VbInterface.MangledName(view.Name, "");
            var (accessors, method) = VbInterface.MembersThrough(view, instance, name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? name[prefix.Length..] : name);
            if (method is null && (access != Access.Read || accessors?.Get is null))
                throw new VBRunTimeException(context, accessors is not null
                    ? VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment
                    : VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
            return;
        }
        if (instance.ClassDef.HostedControl)
        {
            if (instance.ClassDef != caller && RuntimeScale.IsLateBound(reference)
                && (name is null || !HasPublicMember(instance, name, access) && !HasPublicProcedure(instance, name)))
                throw new VBRunTimeException(context, VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
            return;
        }

        if (name is null)
            return;
        // A form's property too: a Private Get isn't there for other code, and late-bound it's 450 (measured, #7580). Through a variable As an interface it's what the form has
        // for one of the interface's, and it's always Private.
        if (instance.ClassDef.Kind == InterpreterModuleKind.Form && instance.ClassDef != caller
            && !(reference.DeclaredAs is { } seenAs && VbInterface.Implements(instance.ClassDef, seenAs))
            && instance.ClassDef.PrePass.Properties.GetValueOrDefault(name) is { } owned && access == Access.Read && owned.Get is { IsPrivate: true })
            throw !RuntimeScale.IsLateBound(reference) ? new VBCompileErrorException("Method or data member not found")
                : new VBRunTimeException(context, IsPublic(owned.Let) || IsPublic(owned.Set)
                    ? VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment : VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
        if (instance.ClassDef.Kind != InterpreterModuleKind.Class)
            return;
        // #6826, oracle PR #6831: Object and Variant hide Private and Friend, even inside the class.
        if (IsLateBoundClass(reference, instance))
        {
            // `x = o.DoIt` runs a Sub, and gives Empty (#7910).
            if (HasPublicMember(instance, name, access)
                || access == Access.Read && IsPublic(instance.ClassDef.PrePass.Procedures.GetValueOrDefault(name)))
                return;
            // A property that can't be used this way is 450, and anything else isn't there at all (#7910, measured).
            var property = instance.ClassDef.PrePass.Properties.GetValueOrDefault(name);
            throw new VBRunTimeException(context, IsPublic(property?.Get) || IsPublic(property?.Let) || IsPublic(property?.Set)
                ? VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment
                : VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
        }
        if (FindProcedure(instance, name, access) is not { } procedure)
            return;
        if (procedure.IsPrivate && (instance.ClassDef != caller || ReferenceEquals(instance, callerInstance))
            && (reference.DeclaredAs is null || reference.DeclaredAs.Equals(instance.ClassName, StringComparison.OrdinalIgnoreCase)))
            throw new VBCompileErrorException("Method or data member not found");
    }

    /// <summary>A class read or stored through an Object or a Variant, so VB6 looks its members up as the statement runs.</summary>
    internal static bool IsLateBoundClass(Vb6Value reference, VbObject instance) =>
        instance.ClassDef is { Kind: InterpreterModuleKind.Class, HostedControl: false } && RuntimeScale.IsLateBound(reference);

    /// <summary>
    /// Whether a class has no variable of its own called <paramref name="name"/>. Its instance's environment also finds other
    /// modules' Public names and the program's own objects, such as App, which are no members of the class.
    /// </summary>
    internal static bool LacksOwnVariable(VbObject instance, string name) =>
        instance.ClassDef is { Kind: InterpreterModuleKind.Class, HostedControl: false } && !DeclaresVariable(instance, name);

    private static bool DeclaresVariable(VbObject instance, string name)
    {
        var declared = instance.ClassDef.PrePass;
        return declared.PublicVariables.Contains(name) || declared.PrivateVariables.Contains(name)
            || declared.WithEventsNames.Contains(name) || declared.ModuleConsts.ContainsKey(name);
    }

    /// <summary>Whether a class declares <paramref name="name"/> itself, as a variable, a constant, a procedure or a property.</summary>
    internal static bool Declares(VbObject instance, string name) =>
        DeclaresVariable(instance, name) || instance.ClassDef.PrePass.Properties.ContainsKey(name)
        || instance.ClassDef.PrePass.Procedures.ContainsKey(name);

    internal static void RefuseNonPublicClassMember(VbObject instance, ProcedureInfo procedure, ParserRuleContext? context = null)
    {
        if (instance.ClassDef is { Kind: InterpreterModuleKind.Class, HostedControl: false } && !IsPublic(procedure))
            throw new VBRunTimeException(context, VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
    }

    internal static bool HasPublicMember(VbObject instance, string name, Access access)
    {
        var procedure = FindProcedure(instance, name, access);
        return procedure is null
            ? access != Access.Call && instance.ClassDef.PrePass.PublicVariables.Contains(name)
            : IsPublic(procedure);
    }

    private static bool HasPublicProcedure(VbObject instance, string name) =>
        IsPublic(instance.ClassDef.PrePass.Procedures.GetValueOrDefault(name))
        || instance.ClassDef.PrePass.Properties.GetValueOrDefault(name) is { } property
            && (IsPublic(property.Get) || IsPublic(property.Let) || IsPublic(property.Set));

    internal static bool HasPublicEnabledAccessor(VbObject instance, Access access)
    {
        var property = instance.ClassDef.PrePass.Properties.GetValueOrDefault("Enabled");
        return IsPublic(access switch { Access.Read => property?.Get, Access.Let => property?.Let, _ => null });
    }

    internal static ProcedureInfo? FindProcedure(VbObject instance, string name, Access access)
    {
        var module = instance.ClassDef.PrePass;
        module.Properties.TryGetValue(name, out var property);
        return access switch
        {
            Access.Read => module.Procedures.GetValueOrDefault(name) is { IsFunction: true } function ? function : property?.Get,
            Access.Let => property?.Let,
            Access.Set => property?.Set,
            Access.Call => module.Procedures.GetValueOrDefault(name),
            _ => null,
        };
    }

    internal static bool IsUnexposed(Vb6Value receiver, string name)
    {
        if (LookupInstance(receiver, name) is not { } instance)
            return false;
        var module = instance.ClassDef.PrePass;
        module.Properties.TryGetValue(name, out var property);
        return !module.PublicVariables.Contains(name) && !IsPublic(module.Procedures.GetValueOrDefault(name))
            && !IsPublic(property?.Get) && !IsPublic(property?.Let) && !IsPublic(property?.Set);
    }

    internal static bool IsPublic(ProcedureInfo? procedure) => procedure is { IsPrivate: false, IsFriend: false };
}
