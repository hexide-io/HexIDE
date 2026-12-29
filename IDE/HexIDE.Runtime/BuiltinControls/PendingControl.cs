using System;
using System.Collections.Generic;
using Avalonia.Controls;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.Components.InBox;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.BuiltinControls;

/// <summary>
/// A control that a form can hold and that a program can't use yet, or only in part (#6394). It never shows, and does nothing until code uses it,
/// so a form that has one is the same program until then. Each use of a member that isn't there yet stops the program, past <c>On Error</c>, and names it.
/// What VB6 gives every control is there: its Name, Index, Tag and Parent (<see cref="ExtenderMembers"/>). What VB6's control lacks is VB6's own
/// error, which <c>On Error</c> traps, as in a loop that moves every control on the form.
/// </summary>
public abstract class PendingControl : Control
{
    private protected PendingControl() => IsVisible = false;

    internal abstract PendingComponentClass Class { get; }

    /// <summary>What a member reads as, where it's there.</summary>
    internal virtual bool TryRead(string member, out Vb6Value value)
    {
        value = default;
        return false;
    }

    /// <summary>Sets a member, where it's there and can be set.</summary>
    internal virtual bool TryWrite(string member, Vb6Value value) => false;

    /// <summary>Calls a method, where it's there.</summary>
    internal virtual bool TryCall(string method, IReadOnlyList<Vb6Value> arguments) => false;

    /// <summary>What the control itself is as a value: its default member.</summary>
    internal Vb6Value ReadDefault() => TryRead(Class.DefaultMember, out var value) ? value : throw Stop(Class.DefaultMember);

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

    private protected NotImplementedException Stop(string member, string? why = null)
    {
        var index = VBProps.GetIndex(this) is { } element ? $"({element})" : "";
        // Shown under "HexIDE does not implement this yet:".
        return new($"{VBProps.GetName(this)}{index}.{member}: {why ?? WhyNot(member)} (#{Class.Issue}).");
    }

    private protected virtual string WhyNot(string member) => "a form can have this control on it, but a program can't use it yet";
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
