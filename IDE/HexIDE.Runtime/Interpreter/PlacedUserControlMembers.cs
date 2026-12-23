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
        if (LookupInstance(receiver, name) is not { } instance || !HasPublicMember(instance, name, access))
            return receiver;

        VBProps.RefuseIfRemoved((VBUserControl)receiver.Value!);
        return Vb6Value.NewObject(instance);
    }

    internal static void RefuseUnexposedMember(Vb6Value reference, VbObject instance, ModuleInfo caller,
        VbObject? callerInstance, string? name, Access access, ParserRuleContext context)
    {
        if (instance.ClassDef.HostedControl)
        {
            if (instance.ClassDef != caller && RuntimeScale.IsLateBound(reference)
                && (name is null || !HasPublicMember(instance, name, access)))
                throw new VBRunTimeException(context, VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
            return;
        }

        if (instance.ClassDef.Kind != InterpreterModuleKind.Class || name is null)
            return;
        if (FindProcedure(instance, name, access) is not { } procedure)
        {
            RefuseHiddenVariable(reference, instance, name, context);
            return;
        }

        // #6826, oracle PR #6831: Object and Variant hide Private and Friend, even inside the class.
        if (RuntimeScale.IsLateBound(reference))
            RefuseNonPublicClassMember(instance, procedure, context);
        else if (procedure.IsPrivate && (instance.ClassDef != caller || ReferenceEquals(instance, callerInstance))
            && (reference.DeclaredAs is null || reference.DeclaredAs.Equals(instance.ClassName, StringComparison.OrdinalIgnoreCase)))
            throw new VBCompileErrorException("Method or data member not found");
    }

    /// <summary>
    /// Raises 438 for a variable or Const a class doesn't declare Public, reached through an Object or a Variant: it's no member
    /// of the object, to read or to store in (#7910, measured).
    /// </summary>
    internal static void RefuseHiddenVariable(Vb6Value reference, VbObject instance, string name, ParserRuleContext context)
    {
        if (instance.ClassDef is { Kind: InterpreterModuleKind.Class, HostedControl: false } && RuntimeScale.IsLateBound(reference)
            && !instance.ClassDef.PrePass.PublicVariables.Contains(name)
            && instance.InstanceEnv.TryGetVariableLocation(name, out _))
            throw new VBRunTimeException(context, VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
    }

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
