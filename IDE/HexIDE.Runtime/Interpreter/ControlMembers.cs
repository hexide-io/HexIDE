using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia.Controls;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Running;

namespace HexIDE.Runtime.Interpreter;

// Shared by parse-tree access and CallByName (#4520).
internal static class ControlMembers
{
    // Part of #790: oracle/a-control-where-a-value-is-wanted-is-its-default-member.md,
    // "Each intrinsic control's default member". Both Let paths use the named property's dispatch.
    internal static string? DefaultMember(Vb6Value value) => value.Value switch
    {
        VBDriveListBox => "Drive",
        VBDirListBox => "Path",
        VBFileListBox => "FileName",
        VBTextBox or VBListBox or VBComboBox => "Text",
        VBLabel or VBFrame => "Caption",
        VBCommandButton or VBCheckBox or VBOptionButton or VBScrollBar => "Value",
        VBShape => "Shape",
        VBTimer => "Enabled",
        VBWinsock => "RemoteHost",
        VBLine => "Visible",
        _ => null,
    };

    /// <summary>What an intrinsic control stands for where a value is wanted, or the control as it came where HexIDE doesn't have that.</summary>
    internal static Vb6Value DefaultIfKnown(Vb6Value value)
    {
        if (value.Value is Control control) VBProps.RefuseIfRemoved(control);
        // With no picture, a PictureBox's (#5549) and an Image's (#790) picture handle is a Long zero.
        if (value.Value is VBPictureBox { PictureForProgram: not { Length: > 0 } } or VBImage { Picture: not { Length: > 0 } })
            return WrapLateBoundDefault(value, new Vb6Value(0L));
        if (DefaultMember(value) is not { } member)
            return value;
        // A control's own property is read at once. Only an index or a method waits, and a default has neither.
        var read = Read(value, member, null);
        return read.IsCompleted ? WrapLateBoundDefault(value, ExpressionExecutor.FixedNumericMember(value.Value, read.GetAwaiter().GetResult()))
            : throw new InvalidOperationException($"{member} wasn't read at once.");
    }

    /// <summary>
    /// As <see cref="DefaultIfKnown"/>, for a caller that has to have the value. A control HexIDE has none for is refused, untrappably:
    /// converted, it would be its .NET type's name (#8112).
    /// </summary>
    internal static Vb6Value Default(Vb6Value value) =>
        DefaultIfKnown(value) is { Value: not Control } read ? read
            : value.Value is PendingControl pending ? pending.ReadDefault()
            : throw new NotImplementedException($"Using a {VB6BuiltIns.ControlTypeName((Control)value.Value!)} as a value reads its default "
                + "member, which is not implemented for it yet (#790). Name the property, or use Set to keep the control.");

    /// <summary>
    /// For <c>VarType</c> and the Is functions, which answer about the control itself where it has no default. One that has been removed
    /// does too, with no 735 (measured, #8112).
    /// </summary>
    internal static Vb6Value DefaultIfAny(Vb6Value value) => value.Value is Control control
        && !VBProps.GetRemoved(control) && ControlObjectType.IsIntrinsic(VB6BuiltIns.ControlTypeName(control)) ? Default(value) : value;

    internal static ValueTask<Vb6Value> ReadDefaultValue(Vb6Value value, string expression)
    {
        if (value.Value is not Control control)
            return new(value);
        var read = DefaultIfKnown(value);
        if (read.Value is not Control)
            return new(read);
        if (value.Type == Vb6Value.ValueType.Control
            && ControlObjectType.IsIntrinsic(VB6BuiltIns.ControlTypeName(control)))
            throw new NotImplementedException($"`{expression}` reads a default member, which is not implemented (#790). "
                + "Name the property, or use Set to keep the reference.");
        return new(value);
    }

    // A late-bound default reads as a Variant (#5504, SP6 native and p-code).
    private static Vb6Value WrapLateBoundDefault(Vb6Value value, Vb6Value result) =>
        ExpressionExecutor.IsLateBoundMemberRead(value) ? result.AsVariant() : result;

    // Measured late-bound list receivers, including Collection items and function results (#5135).
    // VB.Control declarations also reach dispatch with the bare Control view.
    private static bool IsLateBoundListReference(Vb6Value variable) =>
        variable.HeldAsVariant
            || string.Equals(variable.DeclaredAs, "Object", StringComparison.OrdinalIgnoreCase)
            || string.Equals(variable.DeclaredAs, "Control", StringComparison.OrdinalIgnoreCase);

    internal static async Task<Vb6Value> Read(Vb6Value variable, string memberIdentifier, IReadOnlyList<Vb6Value>? args,
        string? propertySpelling = null, Func<Task<List<Vb6Value>>>? evaluateArgs = null,
        Func<Task<List<Vb6Value>>>? evaluateMemberArgs = null, bool classifyMissing = false)
    {
        var memberName = memberIdentifier;
        var hasArgs = args is not null || evaluateArgs is not null;
        // The parse-tree path evaluates indexes only once it reaches the member that consumes them.
        async Task<IReadOnlyList<Vb6Value>> Arguments()
        {
            if (args is not null) return args;
            return evaluateArgs is not null ? await evaluateArgs() : [];
        }
        // The form owns TabIndex, including for controls that otherwise use their own member table.
        if (!hasArgs && variable.Value is Control tabControl
            && memberName.Equals("TabIndex", StringComparison.OrdinalIgnoreCase)
            && AvaloniaInteroperability.TryGet(tabControl, VBProperties.TabIndexProperty, out var tabIndex))
            return tabIndex;

        if (!hasArgs && variable.Value is Control shared && ExtenderMembers.TryRead(variable, shared, memberName, out var sharedValue))
            return sharedValue;

        if (variable.Value is PendingControl pending)
        {
            VBProps.RefuseIfRemoved(pending);
            return !hasArgs && pending.TryRead(memberName, out var known) ? known : throw pending.Refuse(variable, memberName);
        }

        if (variable.Value is VBMSFlexGrid grid)
        {
            VBProps.RefuseIfRemoved(grid);
            return await FlexGridMembers.ReadAsync(grid, memberIdentifier, await Arguments(), RuntimeScale.IsLateBound(variable));
        }

        if (variable.Value is VBTreeView capacityTree && memberIdentifier.Equals("GetVisibleCount", StringComparison.OrdinalIgnoreCase))
        {
            if ((await Arguments()).Count != 0) throw new NotImplementedException();
            return new Vb6Value(capacityTree.GetVisibleCount());
        }

        if (variable.Value is VBTreeView treeView && memberIdentifier.Equals("Nodes", StringComparison.OrdinalIgnoreCase)
            && hasArgs)
            return treeView.Nodes.Default(await Arguments());

        if (variable.Value is VBSSTab tab && SSTabMembers.IsIndexed(memberIdentifier)
            && hasArgs)
            return SSTabMembers.ReadIndexed(tab, memberIdentifier, await Arguments());

        if (variable.Value is ItemsControl searchList && ListMembers.IsList(searchList) && ListMembers.IsExtension(searchList, memberIdentifier))
            return ListMembers.CallExtension(searchList, memberIdentifier, await Arguments());

        // A list's List(i) and ItemData(i), including a late-bound empty argument list (#5135).
        if (variable.Value is Control listControl && ListMembers.IsList(listControl))
        {
            var fileSystemList = FileSystemListMembers.IsFileSystemList(listControl);
            var itemData = memberIdentifier.Equals("ItemData", StringComparison.OrdinalIgnoreCase);
            var item = memberIdentifier.Equals("List", StringComparison.OrdinalIgnoreCase);
            if (item || itemData && !fileSystemList)
            {
                var indexes = await Arguments();
                var lateBound = ExpressionExecutor.IsLateBoundMemberRead(variable);
                if (lateBound && indexes.Count == 0)
                {
                    VBProps.RefuseIfRemoved(listControl);
                    throw new VBRunTimeException(VBStandardError.NeedPropertyArrayIndex);
                }
                if (item && fileSystemList)
                {
                    if (!hasArgs)
                        throw new VBCompileErrorException("Argument not optional");
                    VBProps.RefuseIfRemoved(listControl);
                    return FileSystemListMembers.ReadItem(listControl, indexes);
                }
                if (hasArgs)
                    return itemData ? ListMembers.ReadItemData(listControl, indexes) : ListMembers.ReadItem(listControl, indexes, lateBound);
            }
            if (hasArgs && listControl is VBFileListBox && memberIdentifier.Equals("Selected", StringComparison.OrdinalIgnoreCase))
                throw VBFileListBox.Unimplemented("Selected");
            if (hasArgs && !fileSystemList && listControl is VBListBox listBox && memberIdentifier.Equals("Selected", StringComparison.OrdinalIgnoreCase))
                return ListMembers.ReadSelected(listBox, await Arguments());
        }

        // Preserve the parser's existing scalar-property lookup (including any written parentheses).
        memberIdentifier = propertySpelling ?? memberIdentifier;
        var throughObject = variable.HeldAsVariant || string.Equals(variable.DeclaredAs, "Object", StringComparison.OrdinalIgnoreCase);
        if (variable.Value is VBCommonDialog dialog && dialog.TryGetProperty(memberIdentifier, out var dialogValue, throughObject))
            return dialogValue;

        CommonDialogMembers.Check(variable, memberIdentifier);

        if (variable.Value is VBUserControl.RootObject root)
        {
            if (throughObject && FormMembers.IsCoordinateMember(memberName))
                throw new NotImplementedException($"UserControl.{memberIdentifier} through an Object variable is not implemented (#4693)");
            if (RuntimeScale.IsConversion(memberName))
                return RuntimeScale.ConvertUnits(root.Owner, memberName,
                    evaluateMemberArgs is not null ? await evaluateMemberArgs() : await Arguments());
            VBUserControl.CheckOwn(memberName);
            if (VB6FormMembers.TryGetUserControl(memberName, out var own) && own.IsMethod)
                return root.Owner.CallOwn(memberName, evaluateMemberArgs is not null ? await evaluateMemberArgs() : await Arguments());
            if (hasArgs && FormMembers.IsControls(memberName))
                return FormMembers.ReadControlsItem(root.Owner.Context!.FormInstance!, await Arguments());
            if (hasArgs && memberName.Equals("ContainedControls", StringComparison.OrdinalIgnoreCase))
                return ((VBUserControl.ContainedControls)root.Owner.ReadOwn(memberName).Value!).Item(await Arguments());
        }

        // A CSharp property bag (e.g. Err.Number) resolves its own properties by name.
        if (variable.Value is ICSharpPropertyBag propertyBag && propertyBag.TryGetProperty(memberIdentifier, out var bagValue))
            return bagValue;

        if (variable.Type != Vb6Value.ValueType.Control ||
            variable.Value is not Control control)
            throw new VBMethodOrDataMemberNotFoundException(memberIdentifier, variable.Type);
        // Every member of a control Controls.Remove took out is 735, its Name included (measured, #1556).
        VBProps.RefuseIfRemoved(control);
        VB6ControlMembers.RefuseUnlisted(variable, memberName, VB6ControlMembers.Access.Read);
        if (control is VBOLE ole && OleMembers.TryRead(ole, memberName, hasArgs, out var oleValue))
            return oleValue;
        if (control is VBPictureBox && memberName.Equals("Image", StringComparison.OrdinalIgnoreCase))
            return new Vb6Value(RuntimeDrawing.ImageOf(control));
        if (throughObject && (control is VBTextBox && RuntimeScale.IsConversion(memberName)
            || control is VBUserControl && FormMembers.IsCoordinateMember(memberName)))
            throw new VBRunTimeException(VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
        if (control is VBPictureBox && RuntimeDrawing.IsMethod(memberName))
        {
            if (memberName.Equals("Refresh", StringComparison.OrdinalIgnoreCase))
                throw new NotImplementedException("Refresh used as a value is not implemented (#991)");
            if (memberName.Equals("Cls", StringComparison.OrdinalIgnoreCase))
                throw RuntimeDrawing.Refused("Cls used as a value");
            if (memberName.Equals("PaintPicture", StringComparison.OrdinalIgnoreCase))
                throw throughObject ? new VBRunTimeException(VBStandardError.ObjectDoesntSupportThisPropertyOrMethod)
                    : new VBCompileErrorException("Expected Function or variable");
            return RuntimeDrawing.Call(control, memberName,
                evaluateMemberArgs is not null ? await evaluateMemberArgs() : await Arguments());
        }
        if (control is VBPictureBox && RuntimeScale.IsConversion(memberName))
            return RuntimeScale.ConvertUnits(control, memberName,
                evaluateMemberArgs is not null ? await evaluateMemberArgs() : await Arguments(), throughObject);

        if (control is VBShape or VBLine && memberIdentifier.Equals("MousePointer", StringComparison.OrdinalIgnoreCase))
            throw new VBRunTimeException(VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);

        if (control is VBTimer)
        {
            TimerMembers.RefuseUnmeasuredRead(memberName, parenthesized: memberName != memberIdentifier);
            if (TimerMembers.TryGet(control, memberIdentifier, out var timerValue,
                    throughObject: ExpressionExecutor.IsLateBoundMemberRead(variable)))
                return timerValue;
        }
        if (AvaloniaInteroperability.IsScrollBarColour(control, memberName))
            throw new VBRunTimeException(VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);

        AvaloniaInterop.UserControlMembers.Check(variable, memberIdentifier, reading: true);
        if (AvaloniaInterop.UserControlMembers.TryGet(control, memberIdentifier, out var userControlValue))
            return userControlValue;

        if (AvaloniaInterop.UserControlContainers.TryGet(control, memberIdentifier, out var containerValue))
            return containerValue;

        if (AvaloniaInterop.RichTextBoxMembers.IsMethod(control, memberName)
            && AvaloniaInterop.RichTextBoxMembers.TryCall(control, memberName, evaluateMemberArgs is not null ? await evaluateMemberArgs() : await Arguments(), out var found))
            return found;
        if (AvaloniaInterop.RichTextBoxMembers.TryGet(control, memberIdentifier, out var richTextValue))
            return richTextValue;

        // An in-box control's own members, and the extender's it lacks, by its member table (#1082).
        if (AvaloniaInterop.SliderMembers.TryGet(control, memberIdentifier, out var sliderValue) is { } slider)
            return slider ? sliderValue : throw new VBMethodOrDataMemberNotFoundException(memberIdentifier, variable.Type);
        if ((AvaloniaInterop.StatusBarMembers.TryGet(control, memberIdentifier, out var inBoxValue)
             ?? AvaloniaInterop.ProgressBarMembers.TryGet(control, memberIdentifier, out inBoxValue)) is { } inBox)
            return inBox ? inBoxValue : throw new VBMethodOrDataMemberNotFoundException(memberIdentifier, variable.Type);

        if (AvaloniaInterop.SSTabMembers.TryGet(control, memberIdentifier, out var tabValue))
            return tabValue;

        if (control is not VBUserControl && RuntimeDrawing.TryGet(control, memberIdentifier, out var drawingMember))
            return drawingMember;
        // An Image's Opacity, in a run that takes RDCore's additions (#4967).
        if (RDCoreMembers.TryGet(control, memberIdentifier, out var rdcoreMember))
            return rdcoreMember;
        if (FileSystemListMembers.IsFileSystemList(control)
            && FileSystemListMembers.TryGet(control, memberIdentifier, out var fileSystemMember))
            return fileSystemMember;
        var props = VBProperties.PropertiesByName.GetValueOrDefault(memberIdentifier, []);

        // A provider's property registers when its class first initialises, which can happen during this walk.
        foreach (var prop in props.ToArray())
        {
            // Visible before the form is shown, #4520's TextBox among them, is VBVisibility's: windowed controls only (#4829).
            if (AvaloniaInteroperability.TryGet(control, prop, out var value))
                return value;
        }
        if (control is not VBUserControl && RuntimeScale.TryGet(control, memberIdentifier, out var scaleMember))
            return scaleMember;
        // FontName, which is no property of its own here but the name of the control's font (#1141).
        if (FontMembers.TryGet(control, memberIdentifier, out var fontMember))
            return fontMember;
        // A TextBox's SelStart, SelLength and SelText, which exist only at run time (#1150).
        if (TextBoxMembers.TryGet(control, memberIdentifier, out var textBoxMember))
            return textBoxMember;
        // A combo box's (#9028).
        if (ComboBoxMembers.TryGet(control, memberIdentifier, out var comboBoxMember))
            return comboBoxMember;
        // A list's ListCount (#821), and a ListBox's SelCount and Text (#1395).
        if (ListMembers.TryGet(control, memberIdentifier, out var listMember, ExpressionExecutor.IsLateBoundMemberRead(variable)))
            return listMember;
        if (ContainerMembers.TryGet(control, memberIdentifier, out var containerMember))
            return containerMember;
        // Any control's Name, and an array element's Index (#1431).
        if (IdentityMembers.TryGet(control, memberIdentifier, out var identityMember))
            return identityMember;

        if (classifyMissing) VB6ControlMembers.RefuseUnresolved(variable, memberName, memberIdentifier);
        throw new VBMethodOrDataMemberNotFoundException(memberIdentifier, variable.Type);
    }

    internal static async ValueTask<bool> TryWriteAsync(Vb6Value variable, string memberIdentifier, IReadOnlyList<Vb6Value>? args, Vb6Value value)
    {
        if (variable.Value is not VBUserControl control || !memberIdentifier.Equals("Visible", StringComparison.OrdinalIgnoreCase))
            return TryWrite(variable, memberIdentifier, args, value);
        var previous = control.IsVisible;
        if (!TryWrite(variable, memberIdentifier, args, value))
            return false;
        await control.VisibilityAssigned(previous);
        return true;
    }

    /// <summary>Writes a control's property. A control that can no longer have the focus after it passes the focus on (#7978).</summary>
    internal static bool TryWrite(Vb6Value variable, string memberIdentifier, IReadOnlyList<Vb6Value>? args, Vb6Value value) =>
        (memberIdentifier.Equals("Enabled", StringComparison.OrdinalIgnoreCase) || memberIdentifier.Equals("Visible", StringComparison.OrdinalIgnoreCase))
            && variable.Value is Control control && FormRoot.View(control) is null
            ? FocusMoves.Changing(control, () => WriteMember(variable, memberIdentifier, args, value))
            : WriteMember(variable, memberIdentifier, args, value);

    /// <summary>
    /// No property of these controls takes an Error value, an argument left out further up included: 13, and before a read-only one is 383 (measured
    /// for 26 properties of the eight, #7995). VB's own controls and a UserControl say so where they convert.
    /// </summary>
    internal static void RefuseErrorValue(Vb6Value receiver, string member, Vb6Value value)
    {
        if (value.Type != Vb6Value.ValueType.Error || receiver.Value is not (VBStatusBar or VBProgressBar or VBSlider or VBToolbar or VBListView or VBTreeView
                or VBMSFlexGrid or VBTabStrip))
            return;
        VBProps.RefuseIfRemoved((Control)receiver.Value);
        VB6ControlMembers.RefuseUnlisted(receiver, member, VB6ControlMembers.Access.Write);
        throw new VBRunTimeException(VBStandardError.TypeMismatch);
    }

    private static bool WriteMember(Vb6Value variable, string memberIdentifier, IReadOnlyList<Vb6Value>? args, Vb6Value value)
    {
        var control = (Control)variable.Value!;
        var throughObject = variable.HeldAsVariant || string.Equals(variable.DeclaredAs, "Object", StringComparison.OrdinalIgnoreCase);
        // Measured on each control that has one (#9011).
        if (args is null && value.IsNull && memberIdentifier.Equals("TabIndex", StringComparison.OrdinalIgnoreCase)
            && ExpressionExecutor.IsLateBoundMemberRead(variable) && AvaloniaInteroperability.TryGet(control, VBProperties.TabIndexProperty, out _))
            throw new VBRunTimeException(VBStandardError.TypeMismatch);
        if (args is null && memberIdentifier.Equals("TabIndex", StringComparison.OrdinalIgnoreCase)
            && AvaloniaInteroperability.TrySet(control, VBProperties.TabIndexProperty, value))
            return true;

        if (MdiFormLayout.OfBar(control) is { } barLayout
            && (memberIdentifier.ToLowerInvariant() is "width" or "left" or "top"
                || control is VBStatusBar && memberIdentifier.ToLowerInvariant() is "align" or "height"))
        {
            barLayout.RefuseRightBoxChange(control, memberIdentifier);
            throw MDIFormRunRefusal.For($"MDIForm ({VB6BuiltIns.ControlTypeName(control)} {memberIdentifier} assignment)");
        }
        if (memberIdentifier.Equals("Container", StringComparison.OrdinalIgnoreCase))
        {
            UserControlContainers.CheckRightBoxContainerChange(control, value);
            // Without Set (measured on an MSFlexGrid and a TextBox).
            if (args is null && ExtenderMembers.HasShared(control, "Container"))
                throw new VBRunTimeException(ExpressionExecutor.IsLateBoundMemberRead(variable) ? VBStandardError.InvalidProcedureCall : VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
        }
        if (args is null && ExtenderMembers.TryWrite(variable, control, memberIdentifier, value)) return true;
        if (control is PendingControl pending)
        {
            VBProps.RefuseIfRemoved(pending);
            return args is null && pending.TryWrite(memberIdentifier, value) ? true : throw pending.Refuse(variable, memberIdentifier);
        }
        // Here, so that a grid with the focus passes it on once it's disabled.
        if (control is VBMSFlexGrid grid && args is null && memberIdentifier.Equals("Enabled", StringComparison.OrdinalIgnoreCase))
        {
            VBProps.RefuseIfRemoved(grid);
            FlexGridMembers.Write(grid, memberIdentifier, [], value, throughObject);
            return true;
        }
        if (control is VBCommonDialog dialog && dialog.TrySetProperty(memberIdentifier, value, throughObject)) return true;
        // FlatScrollBar's typed stores report Null differently through Object (#1097, oracle PR #5507).
        if (control is VBFlatScrollBar && throughObject && value.IsNull
            && memberIdentifier.ToLowerInvariant() is "value" or "_value" or "[_value]" or "min" or "max" or "smallchange" or "largechange" or "enabled")
            throw new VBRunTimeException(VBStandardError.TypeMismatch);
        if (args is null)
            RefuseErrorValue(variable, memberIdentifier, value);
        if (control is ICSharpPropertyBag bag && bag.TrySetProperty(memberIdentifier, value)) return true;
        VBProps.RefuseIfRemoved(control);
        VB6ControlMembers.RefuseUnlisted(variable, memberIdentifier, VB6ControlMembers.Access.Write);
        if (ExpressionExecutor.IsLateBoundMemberRead(variable))
        {
            value = VB6ControlMembers.ForLateBoundLet(VB6BuiltIns.ControlTypeName(control), memberIdentifier, value);
            // VB6 itself gives a control from another library its ToolTipText, so it follows the intrinsic controls' rule: measured on
            // five of MSCOMCTL's and a UserControl (#8034).
            if (memberIdentifier.Equals("ToolTipText", StringComparison.OrdinalIgnoreCase)
                && AvaloniaInteroperability.TryGet(control, VBProperties.ToolTipTextProperty, out _))
                value = VB6ControlMembers.LateBoundText(value, isString: true);
        }
        if (control is VBOLE ole)
            OleMembers.CheckWrite(ole, memberIdentifier, args, value);
        if (throughObject && control is VBUserControl && FormMembers.IsCoordinateMember(memberIdentifier))
            throw new VBRunTimeException(VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
        var fileSystemList = FileSystemListMembers.IsFileSystemList(control);
        if (fileSystemList && FileSystemListMembers.TrySet(control, memberIdentifier, value))
            return true;
        if (!fileSystemList && ListMembers.IsList(control) && args is not null)
        {
            if (memberIdentifier.Equals("ItemData", StringComparison.OrdinalIgnoreCase))
            {
                ListMembers.WriteItemData(control, args, value, IsLateBoundListReference(variable));
                return true;
            }
            if (memberIdentifier.Equals("List", StringComparison.OrdinalIgnoreCase))
            {
                ListMembers.WriteItem(control, args, value, IsLateBoundListReference(variable));
                return true;
            }
            if (control is VBListBox list && memberIdentifier.Equals("Selected", StringComparison.OrdinalIgnoreCase))
            {
                ListMembers.WriteSelected(list, args, value, IsLateBoundListReference(variable));
                return true;
            }
        }
        if (control is VBTimer)
            TimerMembers.CheckWrite(memberIdentifier, value, ExpressionExecutor.IsLateBoundMemberRead(variable));

        UserControlMembers.Check(variable, memberIdentifier);
        if (UserControlMembers.TrySet(control, memberIdentifier, value))
            return true;

        if (RichTextBoxMembers.TrySet(control, memberIdentifier, value))
            return true;

        // An in-box control's own members, and the extender's it lacks, by its member table (#1082).
        if (SliderMembers.TrySet(control, memberIdentifier, value, throughObject) is { } slider)
        {
            if (!slider) throw new VBMethodOrDataMemberNotFoundException(memberIdentifier, variable.Type);
            return true;
        }
        if ((StatusBarMembers.TrySet(control, memberIdentifier, value)
             ?? ProgressBarMembers.TrySet(control, memberIdentifier, value)) is { } inBox)
        {
            if (!inBox) return false;
            return true;
        }

        if (SSTabMembers.TrySet(control, memberIdentifier, value))
            return true;

        if (control is not VBUserControl && RuntimeDrawing.TrySet(control, memberIdentifier, value))
            return true;
        if (RDCoreMembers.TrySet(control, memberIdentifier, value))
            return true;
        var props = VBProperties.PropertiesByName.GetValueOrDefault(memberIdentifier, []);

        foreach (var prop in props.ToArray())
        {
            if (AvaloniaInteroperability.TrySet(control, prop, value))
                return true;
        }
        if (control is not VBUserControl && RuntimeScale.TrySet(control, memberIdentifier, value))
            return true;
        // FontName sets the control's font by name (#1141).
        if (FontMembers.TrySet(control, memberIdentifier, value))
            return true;
        // A TextBox's SelStart, SelLength and SelText (#1150).
        if (TextBoxMembers.TrySet(control, memberIdentifier, value) || ComboBoxMembers.TrySet(control, memberIdentifier, value))
            return true;
        // A list's ListCount, which is read-only (#821), and a ListBox's Text (#1395).
        if (ListMembers.TrySet(control, memberIdentifier, value, IsLateBoundListReference(variable)))
            return true;
        // Any control's Name and Index, which are read-only at run time (#1431).
        if (IdentityMembers.TrySet(control, memberIdentifier))
            return true;

        return false;
    }
}
