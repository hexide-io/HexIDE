using System;

namespace HexIDE.IDE;

/// <summary>
/// Marks a setting, or an Options page's property or command, whose change widens what the IDE trusts: turning on
/// automation, loading unsigned add-ins, enabling an add-in. Automation never makes a change that widens it, through a
/// control, a view model's property or a command; one that narrows it is allowed (#6996).
/// </summary>
/// <remarks>
/// With no argument every change widens, as for a command or a choice with no single safe direction. With
/// <c>widensTo</c>, only setting that value does, as for a check box that is safe unticked.
/// </remarks>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Method, Inherited = true)]
public sealed class SecurityGrantAttribute : Attribute
{
    /// <summary>Every change widens.</summary>
    public SecurityGrantAttribute() { }

    /// <summary>Only setting <paramref name="widensTo"/> widens.</summary>
    public SecurityGrantAttribute(object widensTo)
    {
        WidensTo = widensTo;
        HasDirection = true;
    }

    /// <summary>The value that widens, when <see cref="HasDirection"/>.</summary>
    public object? WidensTo { get; }

    /// <summary>Whether only <see cref="WidensTo"/> widens, rather than every change.</summary>
    public bool HasDirection { get; }

    /// <summary>
    /// For a command whose direction depends on the state, such as a button that enables or disables: the name of a
    /// <see cref="bool"/> property or field on the same object that is true while running the command would widen.
    /// </summary>
    public string? WidensWhen { get; set; }

    /// <summary>Whether setting <paramref name="value"/> widens the grant.</summary>
    public bool Widens(object? value) => !HasDirection || Equals(WidensTo, value);
}
