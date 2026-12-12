using System;
using System.Collections.Generic;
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
        "Drag", "ShowWhatsThis", "hWnd", "KeyPreview", "MousePointer", "RightToLeft", "ScaleX", "ScaleY",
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
        var module = instance.ClassDef.PrePass;
        var procedure = FindProcedure(instance, name, access);
        var isPublic = procedure is null
            ? access != Access.Call && module.PublicVariables.Contains(name)
            : IsPublic(procedure);
        if (!isPublic)
            return receiver;

        VBProps.RefuseIfRemoved((VBUserControl)receiver.Value!);
        return Vb6Value.NewObject(instance);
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
