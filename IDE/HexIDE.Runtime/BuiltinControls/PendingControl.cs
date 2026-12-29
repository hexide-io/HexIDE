using System;
using Avalonia.Controls;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.Components.InBox;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.BuiltinControls;

/// <summary>
/// A control that a form can hold and that no program can use yet (#6394). It never shows, and does nothing until code uses it, so a form
/// that has one is the same program until then. Each use of a member of its own stops the program, past <c>On Error</c>, and names the member.
/// What VB6 gives every control is there: its Name, Index, Tag and Parent (<see cref="ExtenderMembers"/>). What VB6's control lacks is VB6's own
/// error, which <c>On Error</c> traps, as in a loop that moves every control on the form.
/// </summary>
public abstract class PendingControl : Control
{
    private protected PendingControl() => IsVisible = false;

    internal abstract PendingComponentClass Class { get; }

    /// <summary>What a member reads as where only one answer can be true, since no program can have changed it.</summary>
    internal virtual bool TryRead(string member, out Vb6Value value)
    {
        value = default;
        return false;
    }

    /// <summary>Whether calling <paramref name="member"/> does nothing in VB6 too, as nothing can have been started.</summary>
    internal virtual bool DoesNothing(string member, int arguments) => false;

    /// <summary>What reading, setting or calling <paramref name="member"/> stops with, or VB6's error where its control has no such member.</summary>
    internal Exception Refuse(Vb6Value? reference, string member)
    {
        var name = member.Trim('[', ']');
        if (Class.DeclaresMember(name))
            return Stop(name);
        return reference is { } held && !ExpressionExecutor.IsLateBoundMemberRead(held)
            ? new VBMethodOrDataMemberNotFoundException(name, Vb6Value.ValueType.Control)
            : new VBRunTimeException(VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
    }

    /// <summary>What using the control itself as a value stops with: it stands for its default member.</summary>
    internal Exception RefuseDefault() => Stop(Class.DefaultMember);

    private NotImplementedException Stop(string member)
    {
        var index = VBProps.GetIndex(this) is { } element ? $"({element})" : "";
        // Shown under "HexIDE does not implement this yet:".
        return new($"{VBProps.GetName(this)}{index}.{member}: a form can have a {Class.ControlClassName} on it, but a program can't use one yet (#{Class.Issue}).");
    }
}

/// <summary>MSWINSCK.OCX's Winsock (#6394).</summary>
public sealed class VBWinsock : PendingControl
{
    internal override PendingComponentClass Class => PendingComponentClass.Winsock;

    // Nothing can open one, so it's closed: State is 0, an Integer, and Close does nothing, as in VB6 (measured). That is
    // what If Winsock1.State <> sckClosed Then Winsock1.Close needs, the usual line in a Form_Unload.
    internal override bool TryRead(string member, out Vb6Value value)
    {
        value = new Vb6Value(0);
        return member.Equals("State", StringComparison.OrdinalIgnoreCase);
    }

    internal override bool DoesNothing(string member, int arguments) => arguments == 0 && member.Equals("Close", StringComparison.OrdinalIgnoreCase);
}

/// <summary>MSINET.OCX's Internet Transfer control (#6395).</summary>
public sealed class VBInet : PendingControl
{
    internal override PendingComponentClass Class => PendingComponentClass.Inet;
}

/// <summary>MSCOMM32.OCX's serial port control (#9039).</summary>
public sealed class VBMSComm : PendingControl
{
    internal override PendingComponentClass Class => PendingComponentClass.MSComm;
}
