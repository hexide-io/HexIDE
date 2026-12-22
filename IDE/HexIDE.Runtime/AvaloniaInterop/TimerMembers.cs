using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.AvaloniaInterop;

// Measured on vb6.exe SP6, native and p-code: "What a Timer has at run time" (#801).
internal static class TimerMembers
{
    private static readonly HashSet<string> Properties = new(StringComparer.OrdinalIgnoreCase)
    {
        "Enabled", "Index", "Interval", "Name", "Parent", "Tag", "Left", "Top",
    };

    public static bool HasProperty(string name) => Properties.Contains(name);

    internal static bool IsParent(string name) => name.Equals("Parent", StringComparison.OrdinalIgnoreCase);

    // Hidden methods VB6.OLB gives a Timer, with their least and most arguments (#1433).
    private static (int Min, int Max)? HiddenMethod(string name) => name.ToLowerInvariant() switch
    {
        "additem" => (1, 2),
        "removeitem" => (1, 1),
        "clear" => (0, 0),
        _ => null,
    };

    /// <summary>
    /// What calling a method on a Timer raises: 438, the hidden AddItem, RemoveItem and Clear included. Those give 450
    /// for the wrong number of arguments late-bound, which wasn't measured early-bound (oracle PR #7716).
    /// </summary>
    internal static Exception MethodError(string name, int count, bool lateBound)
    {
        if (HiddenMethod(name) is { } arity && (count < arity.Min || count > arity.Max))
            return lateBound ? new VBRunTimeException(VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment)
                : new NotImplementedException($"A Timer's {name} with {count} arguments is not implemented (#7704)");
        return new VBRunTimeException(VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
    }

    /// <summary>Reads not measured (#7704): a hidden method's value, and a property with an empty argument list.</summary>
    internal static void RefuseUnmeasuredRead(string name, bool parenthesized)
    {
        if (HiddenMethod(name) is not null || parenthesized && HasProperty(name))
            throw new NotImplementedException($"Reading a Timer's {name} this way is not implemented (#7704)");
    }

    /// <summary>
    /// A Set on a Timer's member (oracle PRs #7682 and #7716). Early-bound, a Set on any of its run-time properties is a
    /// compile error, raised as the statement runs. Late-bound, Parent is 383 and the others 438.
    /// </summary>
    internal static void RefuseSet(string name, bool lateBound)
    {
        if (name.Equals("Left", StringComparison.OrdinalIgnoreCase) || name.Equals("Top", StringComparison.OrdinalIgnoreCase))
            throw new NotImplementedException($"Set on a Timer's {name} is not implemented (#7704)");
        if (!lateBound && HasProperty(name))
            throw new VBCompileErrorException("Invalid use of property");
        throw new VBRunTimeException(IsParent(name) ? VBStandardError.PropertySetCantBeUsedWithAReadOnlyProperty
            : VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
    }

    private static void Check(string name)
    {
        if (!HasProperty(name))
            throw new VBRunTimeException(VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
    }

    public static bool TryGet(Control control, string name, out Vb6Value value, bool throughObject = false)
    {
        // Preserve early-bound extender compile errors; through Object these are trappable 438 (#801, #3431).
        if (!throughObject && (name.Equals("TabIndex", StringComparison.OrdinalIgnoreCase)
            || name.Equals("ToolTipText", StringComparison.OrdinalIgnoreCase)))
            throw new VBMethodOrDataMemberNotFoundException(name, Vb6Value.ValueType.Control);
        Check(name);
        value = default;
        if (!IsParent(name))
            return false;
        var form = control.GetLogicalAncestors().OfType<IFormView>().FirstOrDefault()?.Context.FormInstance;
        value = form is not null ? Vb6Value.NewObject(form)
            : throw new NotImplementedException("A Timer's Parent outside a running form is not implemented (#7704)");
        return true;
    }

    public static void CheckWrite(string name, Vb6Value value, bool lateBound)
    {
        Check(name);
        if (name.Equals("Left", StringComparison.OrdinalIgnoreCase) || name.Equals("Top", StringComparison.OrdinalIgnoreCase))
            throw IdentityMembers.ReadOnlyAtRunTime(name);
        // Measured for 5 late-bound (oracle PR #7716). A form or Nothing never reaches here: its Let fails first (#7704).
        if (IsParent(name))
            throw lateBound && value.Type == Vb6Value.ValueType.Integer
                ? new VBRunTimeException(VBStandardError.SubscriptOutOfRange)
                : new NotImplementedException("Assigning this value to a Timer's Parent is not implemented (#7704)");
    }

    /// <summary>A row of VB6's Locals window under a Timer: its value, or the text of the error its read raises, and the
    /// member's declared type, which the row shows either way.</summary>
    internal sealed record LocalsRow(string Name, Vb6Value Value, string? Error, string DeclaredType);

    // What VB6's Locals window lists under a Timer, in its order: these seven and no others, neither Left and Top nor any
    // member that raises 438. [_Default] is Enabled, the Timer's default member (measured on #2289, the table on #2329).
    private static readonly (string Name, string Member, string Declared)[] Listed =
    [
        ("[_Default]", "Enabled", "Boolean"), ("Enabled", "Enabled", "Boolean"), ("Index", "Index", "Integer"),
        ("Interval", "Interval", "Long"), ("Name", "Name", "String"), ("Parent", "Parent", "Form"), ("Tag", "Tag", "String"),
    ];

    /// <summary>The rows VB6's Locals window gives a Timer, each read as a program reads it (#2329). A read that raises is
    /// listed with its error, as VB6's Index is for a Timer in no control array.</summary>
    public static IReadOnlyList<LocalsRow> LocalsRows(Control timer) =>
    [
        .. Listed.Select(row =>
        {
            try
            {
                return new LocalsRow(row.Name, Read(timer, row.Member), null, row.Declared);
            }
            catch (VBRunTimeException e)
            {
                return new LocalsRow(row.Name, default, e.Error.Description, row.Declared);
            }
            // Not a raise VB6 would make, such as Parent outside a running form, but one shouldn't hide the other rows.
            catch (Exception e)
            {
                return new LocalsRow(row.Name, default, e.Message.ReplaceLineEndings(" ").Trim(), row.Declared);
            }
        }),
    ];

    // The way the interpreter reads a Timer's member: Parent here, a bound property, then Name and Index.
    private static Vb6Value Read(Control timer, string member)
    {
        if (TryGet(timer, member, out var parent))
            return parent;
        foreach (var property in VBProperties.PropertiesByName.GetValueOrDefault(member, []))
            if (AvaloniaInteroperability.TryGet(timer, property, out var value))
                return value;
        return IdentityMembers.TryGet(timer, member, out var identity)
            ? identity
            : throw new NotImplementedException($"A Timer's {member} has no reader");
    }
}
