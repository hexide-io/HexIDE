using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.AvaloniaInterop;

/// <summary>
/// The members VB6 gives every control on a form, whichever library the control is from: where it is, whether it shows, its Tag and tip,
/// Move and SetFocus (#9011). A library's controls get them here, from the code that the built-in ones use, before any control's own members
/// are asked. So a control added later has them from the start. Which control has which, and every error, is measured:
/// docs/vb6-fidelity-oracle/the-members-every-control-has.md.
/// </summary>
internal static class ExtenderMembers
{
    /// <summary>Which of the libraries' controls have a member.</summary>
    private enum Of
    {
        /// <summary>All of them.</summary>
        Every,
        /// <summary>Those that show at run time: not an ImageList, a CommonDialog, a Winsock, an Inet or an MSComm.</summary>
        Shown,
        /// <summary>Those that can have the focus: not a ProgressBar, StatusBar, Toolbar or FlatScrollBar either.</summary>
        Focused,
        /// <summary>Those that show and have a Refresh of their own: not an SSTab, an UpDown or an Animation.</summary>
        Refreshed,
    }

    private static readonly Dictionary<string, Of> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Name"] = Of.Every, ["Index"] = Of.Every, ["Tag"] = Of.Every, ["Parent"] = Of.Every,
        ["Left"] = Of.Shown, ["Top"] = Of.Shown, ["Width"] = Of.Shown, ["Height"] = Of.Shown, ["Visible"] = Of.Shown, ["Enabled"] = Of.Shown,
        ["Container"] = Of.Shown, ["TabIndex"] = Of.Shown, ["ToolTipText"] = Of.Shown, ["WhatsThisHelpID"] = Of.Shown, ["DragMode"] = Of.Shown, ["DragIcon"] = Of.Shown,
        ["TabStop"] = Of.Focused, ["CausesValidation"] = Of.Focused, ["HelpContextID"] = Of.Focused,
        ["Move"] = Of.Shown, ["ZOrder"] = Of.Shown, ["Drag"] = Of.Shown, ["SetFocus"] = Of.Focused, ["Refresh"] = Of.Refreshed,
    };

    private static bool IsMethod(string name) => name.ToLowerInvariant() is "move" or "zorder" or "drag" or "setfocus" or "refresh";

    /// <summary>Whether this is a control from a library, as opposed to one of VB6's own, a UserControl or an OLE container.</summary>
    internal static bool IsFromLibrary(Control control) => ControlObjectType.Of(control) is not null;

    // VB6's own controls have their members from the shared code already, but for Drag.
    private static bool Has(Control control, string name) => IsFromLibrary(control) ? Names.ContainsKey(name) && !DoesItself(control, name)
        : name.Equals("Drag", StringComparison.OrdinalIgnoreCase) && IsOnList(control, name);

    // Some answer for themselves. Enabled is in each library, wherever a control has one. A Toolbar is as high as its buttons, a StatusBar
    // keeps to the form's edge, and a ListView sorts at a Refresh.
    private static bool DoesItself(Control control, string name) => name.ToLowerInvariant() switch
    {
        "enabled" => IsShown(control),
        "height" => control is VBToolbar or VBStatusBar,
        "refresh" => control is VBListView or VBProgressBar or VBSlider or VBStatusBar or VBMonthView or VBFlatScrollBar,
        _ => false,
    };

    /// <summary>Whether a program reads and sets this member of the control here, rather than among the control's own.</summary>
    internal static bool HasProperty(Control control, string name) => Has(control, name) && !IsMethod(name);

    /// <summary>Whether VB6 gives this control, of a library's, no such member. Of its own controls it knows nothing: <see cref="VB6ControlMembers"/> has their lists.</summary>
    internal static bool Lacks(Control control, string name) => IsFromLibrary(control) && Names.TryGetValue(name, out var which) && which switch
    {
        Of.Shown => !IsShown(control),
        // A Toolbar's HelpContextID is its library's own.
        Of.Focused => !TakesFocus(control) && !(control is VBToolbar && name.Equals("HelpContextID", StringComparison.OrdinalIgnoreCase)),
        Of.Refreshed => !IsShown(control) || control is VBSSTab or VBUpDown or VBAnimation,
        _ => false,
    };

    private static bool IsShown(Control control) => control is not (VBImageList or VBCommonDialog or PendingControl);

    /// <summary>Whether a control from a library can have the focus, and so a TabStop.</summary>
    internal static bool TakesFocus(Control control) => IsFromLibrary(control) && IsShown(control)
        && control is not (VBProgressBar or VBStatusBar or VBToolbar or VBFlatScrollBar);

    /// <summary>Whether a control has a HelpContextID, a WhatsThisHelpID, a DragMode or a DragIcon. VB6's own have what's on their list.</summary>
    internal static bool HasShared(Control control, string name) => IsFromLibrary(control) ? !Lacks(control, name) : IsOnList(control, name);

    private static bool IsOnList(Control control, string name) => control is not (VBUserControl or VBOLE) && FormRoot.View(control) is null
        && !MenuMembers.IsMenu(control) && VB6ControlMembers.KindOf(VB6BuiltIns.ControlTypeName(control), name) is not null;

    private static void RefuseLacking(Vb6Value? reference, Control control, string name, bool write = false)
    {
        if (!Lacks(control, name))
            return;
        // One that never shows has a place on the form all the same, for the designer.
        if (name.ToLowerInvariant() is "left" or "top")
        {
            var shown = name.Equals("Left", StringComparison.OrdinalIgnoreCase) ? "Left" : "Top";
            throw write ? IdentityMembers.ReadOnlyAtRunTime(shown)
                : new VBRunTimeException(new VBStandardError(VBStandardError.PropertyGetCantBeExecutedAtRunTime.ErrNo, $"'{shown}' property cannot be read at run time"));
        }
        throw IsLateBound(reference) ? new VBRunTimeException(VBStandardError.ObjectDoesntSupportThisPropertyOrMethod)
            : new VBMethodOrDataMemberNotFoundException(name, Vb6Value.ValueType.Control);
    }

    private static bool IsLateBound(Vb6Value? reference) => reference is { } held && ExpressionExecutor.IsLateBoundMemberRead(held);

    internal static bool TryRead(Vb6Value reference, Control control, string name, out Vb6Value value)
    {
        value = default;
        if (IsFromLibrary(control) && IsShown(control) && name.Equals("Enabled", StringComparison.OrdinalIgnoreCase))
        {
            VBProps.RefuseIfRemoved(control);
            value = new Vb6Value(VBEnabled.Get(control));
            return true;
        }
        if (!HasProperty(control, name))
            return false;
        VBProps.RefuseIfRemoved(control);
        RefuseLacking(reference, control, name);
        foreach (var property in VBProperties.PropertiesByName.GetValueOrDefault(name, []).ToArray())
            if (AvaloniaInteroperability.TryGet(control, property, out value))
                return true;
        return ContainerMembers.TryGet(control, name, out value) || IdentityMembers.TryGet(control, name, out value);
    }

    internal static bool TryWrite(Vb6Value reference, Control control, string name, Vb6Value value)
    {
        if (!HasProperty(control, name))
            return false;
        VBProps.RefuseIfRemoved(control);
        var place = name.ToLowerInvariant() is "left" or "top";
        if (!place)
            RefuseLacking(reference, control, name, write: true);
        if (IsLateBound(reference))
            value = VB6ControlMembers.LateBoundText(value, isString: name.ToLowerInvariant() is "tag" or "tooltiptext");
        // A value that is no number is an error before the place that can't be set is one.
        if (place && Lacks(control, name))
        {
            AvaloniaInteroperability.ConvertForAssignment(VBProperties.LeftProperty, value);
            RefuseLacking(reference, control, name, write: true);
        }
        foreach (var property in VBProperties.PropertiesByName.GetValueOrDefault(name, []).ToArray())
            if (AvaloniaInteroperability.TrySet(control, property, value))
                return true;
        if (name.Equals("Parent", StringComparison.OrdinalIgnoreCase))
            throw new VBRunTimeException(VBStandardError.TypeMismatch);
        return IdentityMembers.TrySet(control, name);
    }

    internal static bool TryCall(Vb6Value? reference, Control control, string name, IReadOnlyList<Vb6Value> args)
    {
        if (!Has(control, name) || !IsMethod(name))
            return false;
        RefuseLacking(reference, control, name);
        var method = name.ToLowerInvariant();
        var (least, most) = method switch { "move" => (1, 4), "zorder" or "drag" => (0, 1), _ => (0, 0) };
        if (args.Count < least || args.Count > most)
        {
            var error = VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment;
            throw IsLateBound(reference) ? new VBRunTimeException(error) : new VBCompileErrorException(error.Description);
        }
        if (args.Count > 0 && args[0].IsNull && IsLateBound(reference))
            throw new VBRunTimeException(VBStandardError.TypeMismatch);
        if (method == "drag")
            Drag(control, args.Count == 0 ? 1 : Convert.ToInt32(VbNumeric.CoerceOnStore(args[0], Vb6Value.ValueType.Integer, null).Value, CultureInfo.InvariantCulture));
        else if (method == "refresh")
            control.InvalidateVisual();
        else
            AvaloniaMethodsInteroperability.CallCommon(control, name, args);
        return true;
    }

    // Cancelling a drag, or ending one, does nothing where there is none (measured).
    private static void Drag(Control control, int action)
    {
        if (action is < 0 or > 2)
            throw new VBRunTimeException(VBStandardError.InvalidProcedureCall);
        if (action == 1)
            throw Dragging(control);
    }

    internal static NotImplementedException Dragging(Control control) =>
        new($"Dragging {VBProps.GetName(control) ?? "a control"} is not implemented (#9015)");

    /// <summary>Whether a form's file can have a line for this member of the control, which <see cref="Load(Control, ComponentInstance)"/> reads.</summary>
    internal static bool IsSaved(Control control, string name) => IsSavedOnAny(name) && !Lacks(control, name);

    /// <summary>The same for a control that has them all.</summary>
    internal static bool IsSavedOnAny(string name) => name.ToLowerInvariant() is
        "tag" or "tooltiptext" or "tabstop" or "causesvalidation" or "helpcontextid" or "whatsthishelpid" or "dragmode" or "dragicon";

    /// <summary>Whether a line in the control's block is VB6's and not the library's: one of those, or the Index of an array's element, which the form loader reads.</summary>
    internal static bool IsNotOwn(string name) => IsSavedOnAny(name) || name.Equals("Index", StringComparison.OrdinalIgnoreCase);

    /// <summary>Gives a running control the members its form's file has, where its class doesn't model them.</summary>
    internal static void Load(Control control, ComponentInstance instance)
    {
        // The form reader knows these two on any control, whether its class lists them or not.
        foreach (var number in new[] { VBProperties.HelpContextIDProperty, VBProperties.WhatsThisHelpIdProperty })
            if (instance.TryGetProperty(number, out var saved))
                LoadNumber(control, number.Name, new Vb6Value((double)saved));
        // Known as saved, so that a program that reads it is told, and not given an empty picture (#6531).
        if (HasShared(control, "DragIcon") && instance.GetPropertyOrDefault(FormDeserializer.SavedDragIconLineProperty))
            ControlDragIcon.MarkSaved(control);
        foreach (var property in instance.UnknownRawProperties)
            if (property.Lines is [var line])
                LoadNumber(control, property.Name, VBLoader.DesignTimeValue(line[(line.IndexOf('=') + 1)..].Trim()));
    }

    /// <summary>The same for a control that the form carries as text, and the lines that are the control's own.</summary>
    internal static List<(string Property, string Text)> Load(Control control, List<(string Property, string Text)> saved)
    {
        Dictionary<string, string>? unreadable = null;
        foreach (var (property, text) in saved)
        {
            if (!IsSaved(control, property))
                continue;
            if (property.Equals("DragIcon", StringComparison.OrdinalIgnoreCase))
            {
                ControlDragIcon.MarkSaved(control);
                continue;
            }
            var tip = property.Equals("ToolTipText", StringComparison.OrdinalIgnoreCase);
            if (!tip && !property.Equals("Tag", StringComparison.OrdinalIgnoreCase))
                LoadNumber(control, property, VBLoader.DesignTimeValue(text));
            else if (FormDeserializer.WholeCompanionCitation(text) is not null)
                (unreadable ??= [])[tip ? VBProperties.ToolTipTextProperty.Name : VBProperties.TagProperty.Name] = FormDeserializer.UnsupportedCompanionPropertyCause;
            else if (tip)
                AvaloniaInteroperability.TrySet(control, VBProperties.ToolTipTextProperty, VBLoader.DesignTimeValue(text));
            else
                control.Tag = VBLoader.DesignTimeValue(text).Value;
        }
        if (unreadable is not null)
            AttachedProperties.SetUnreadableCompanionProperties(control, unreadable);
        return [.. saved.Where(p => !IsSaved(control, p.Property))];
    }

    /// <summary>Gives a control array's new element what its first one has now, which code may have set (measured).</summary>
    internal static void CopyToElement(Control from, Control element)
    {
        AttachedProperties.SetHelpContextID(element, AttachedProperties.GetHelpContextID(from));
        AttachedProperties.SetWhatsThisHelpID(element, AttachedProperties.GetWhatsThisHelpID(from));
        AttachedProperties.SetDragMode(element, AttachedProperties.GetDragMode(from));
        ControlDragIcon.CopyToElement(from, element);
        if (!IsFromLibrary(from))
            return;
        ArrayElementState.Copy(from, element);
        if (!IsShown(from))
            return;
        KeyboardNavigation.SetIsTabStop(element, KeyboardNavigation.GetIsTabStop(from));
        element.IsEnabled = from.IsEnabled;
        AttachedProperties.SetMousePointer(element, AttachedProperties.GetMousePointer(from));
        element.Cursor = from.Cursor;
        if (AttachedProperties.GetFont(from) is { } font)
            AttachedProperties.SetFont(element, font);
        // One that couldn't be read from the form's file is marked so on the new element, too.
        if (AttachedProperties.GetUnreadableCompanionProperties(from)?.ContainsKey(VBProperties.ToolTipTextProperty.Name) != true
            && AvaloniaInteroperability.TryGet(from, VBProperties.ToolTipTextProperty, out var tip))
            AvaloniaInteroperability.TrySet(element, VBProperties.ToolTipTextProperty, tip);
    }

    private static void LoadNumber(Control control, string name, Vb6Value value)
    {
        if (Lacks(control, name) || value.Value is not double number || number is < int.MinValue or > int.MaxValue)
            return;
        switch (name.ToLowerInvariant())
        {
            case "tabstop" when TakesFocus(control): KeyboardNavigation.SetIsTabStop(control, number != 0); break;
            case "causesvalidation": AttachedProperties.SetCausesValidation(control, number != 0); break;
            case "helpcontextid": AttachedProperties.SetHelpContextID(control, (int)number); break;
            case "whatsthishelpid": AttachedProperties.SetWhatsThisHelpID(control, (int)number); break;
            case "dragmode": AttachedProperties.SetDragMode(control, number == 1 ? 1 : 0); break;
        }
    }
}
