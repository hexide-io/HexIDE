using System;
using System.Runtime.CompilerServices;
using Avalonia.Controls;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.AvaloniaInterop;

// #1631 part C, issuecomment-6425849231: Container keeps coordinates, and an ineligible UC is 425.
internal static class UserControlContainers
{
    private sealed record Holder(Control? Owner);
    private static readonly ConditionalWeakTable<Control, Holder> Owners = new();

    internal static void Register(Control control, Control? owner) => Owners.AddOrUpdate(control, new(owner));

    internal static bool TryGet(Control control, string member, out Vb6Value value)
    {
        value = default;
        if (!member.Equals("Container", StringComparison.OrdinalIgnoreCase) || !Owners.TryGetValue(control, out var holder)
            || holder.Owner is not VBUserControl)
            return false;
        value = new Vb6Value(holder.Owner);
        return true;
    }

    internal static bool TrySet(Control control, string member, Vb6Value value)
    {
        if (!member.Equals("Container", StringComparison.OrdinalIgnoreCase))
            return false;
        CheckRightBoxContainerChange(control, value);
        if (value.Value is not VBUserControl uc)
            return false;
        if (!UserControlMembers.IsContainer(uc))
            throw new VBRunTimeException(VBStandardError.InvalidObjectUse);
        if (control.Parent is not Panel old)
            throw new NotImplementedException("Container assignment from this host is not implemented (#7123)");
        if (control is VBToolbar toolbar)
            toolbar.RefuseUnmeasuredLayoutChange();
        old.Children.Remove(control);
        // In front of what is there (measured, a-controls-container-set-at-run-time.md, and by ContainedControls, #9085).
        ControlStacking.PlaceOver(control, ControlStacking.IsWindowless(control), uc.ContainerHost);
        uc.ContainerHost.Children.Add(control);
        if (control is VBLine line)
            line.UseTwips();
        Register(control, uc);
        return true;
    }

    internal static void CheckRightBoxContainerChange(Control control, Vb6Value value)
    {
        MdiFormLayout.Of(control)?.RefuseRightBoxChange(control, "Container");
        if (value.Value is VBPictureBox destination)
            MdiFormLayout.Of(destination)?.RefuseRightBoxChange(destination, "Container");
    }
}
