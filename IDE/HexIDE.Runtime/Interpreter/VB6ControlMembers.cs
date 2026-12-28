using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Avalonia.Controls;

namespace HexIDE.Runtime.Interpreter;

// #1433, oracle PR #5193: the corpus is the measured inventory, including hidden members.
internal static class VB6ControlMembers
{
    /// <summary>What a member is, by its declaration in the type library.</summary>
    internal enum MemberKind { Method, Scalar, Indexed, Picture, Object }

    /// <summary>One name on a control's list, and the type its Property Let takes, where it has one: "BSTR", "I2".</summary>
    internal readonly record struct Member(MemberKind Kind, string? LetType);

    private static readonly Lazy<Dictionary<string, Dictionary<string, Member>>> members = new(Load);

    internal static void RefuseUnresolved(Vb6Value receiver, string name, string? propertySpelling = null)
    {
        if (receiver.Value is not Control control) return;
        var lateBound = receiver.HeldAsVariant
            || string.Equals(receiver.DeclaredAs, "Object", StringComparison.OrdinalIgnoreCase)
            || string.Equals(receiver.DeclaredAs, "Control", StringComparison.OrdinalIgnoreCase)
            || propertySpelling is not null && ExpressionExecutor.IsLateBoundMemberRead(receiver);
        if (lateBound && PlacedUserControlMembers.IsUnexposed(receiver, name))
            throw new VBRunTimeException(VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
        var className = VB6BuiltIns.ControlTypeName(control);
        if (!members.Value.TryGetValue(className, out var names)) return;
        // #6607: VB6 has hWnd on Frame and TextBox, including through a typed parameter.
        if (names.ContainsKey(name))
            throw new NotImplementedException($"{className}.{name} is not implemented (#7123)");
        if (lateBound)
            throw new VBRunTimeException(VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
        throw new VBMethodOrDataMemberNotFoundException(propertySpelling ?? name, receiver.Type);
    }

    /// <summary>Which of the four things a program can do with a member is being done.</summary>
    internal enum Access { Read, Write, Call, Set }

    /// <summary>
    /// Raises 438 for a name that VB6 doesn't give this control, reached through an <c>Object</c>, a <c>Control</c> or a Variant, before
    /// anything here can answer for it. Many properties are registered for a base class, so <c>o.ForeColor</c> on a CommandButton had an
    /// answer. Measured on 7,711 pairs of an intrinsic control and a name it lacks: all 438 but the four that can only be set at design
    /// time, 393 to read and 382 to store (#7909).
    /// <para>Fifteen lists hold <c>AddItem</c>, <c>RemoveItem</c> and <c>Clear</c>, hidden, for a control that isn't a list. Those are 438
    /// too, once the number of arguments is right, and 450 before that (measured, #7569).</para>
    /// </summary>
    internal static void RefuseUnlisted(Vb6Value receiver, string name, Access access, int arguments = 0)
    {
        // An assignment names a member with its index: `o.LinkItem(0) = 1`.
        if (name.IndexOf('(') is > 0 and var index)
            name = name[..index].TrimEnd();
        if (receiver.Value is not Control control || !ExpressionExecutor.IsLateBoundMemberRead(receiver))
            return;
        var className = VB6BuiltIns.ControlTypeName(control);
        if (!members.Value.TryGetValue(className, out var names) || AvaloniaInterop.RDCoreMembers.Has(control, name))
            return;
        if (names.ContainsKey(name))
        {
            if (className is "ListBox" or "ComboBox")
                return;
            var takes = name.ToLowerInvariant() switch { "additem" => 1..2, "removeitem" => 1..1, "clear" => 0..0, _ => (Range?)null };
            if (takes is not { } range)
                return;
            throw new VBRunTimeException(access == Access.Call && (arguments < range.Start.Value || arguments > range.End.Value)
                ? VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment
                : VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
        }
        var designTime = (className, name.ToLowerInvariant()) is ("Timer", "left" or "top") or ("Menu", "negotiateposition" or "shortcut");
        throw new VBRunTimeException(!designTime || access is Access.Call or Access.Set ? VBStandardError.ObjectDoesntSupportThisPropertyOrMethod
            : access == Access.Write ? VBStandardError.PropertySetCantBeExecutedAtRunTime
            : new VBStandardError(VBStandardError.PropertyGetCantBeExecutedAtRunTime.ErrNo, $"'{name}' property cannot be read at run time"));
    }

    /// <summary>Whether a control has a list at all. The intrinsic controls do, and a CommonDialog doesn't.</summary>
    internal static bool HasList(string className) => members.Value.ContainsKey(className);

    /// <summary>What <paramref name="name"/> is on this control's list, or null when the list leaves it out.</summary>
    internal static MemberKind? KindOf(string className, string name) =>
        members.Value.TryGetValue(className, out var names) && names.TryGetValue(name, out var member) ? member.Kind : null;

    /// <summary>Whether <paramref name="name"/> is a property on this control's list that has no Let.</summary>
    internal static bool LacksLet(string className, string name) =>
        members.Value.TryGetValue(className, out var names) && names.TryGetValue(name, out var member)
        && member is { Kind: not MemberKind.Method, LetType: null };

    /// <summary>
    /// The value a late-bound assignment gives an intrinsic control's property, where it isn't the one an early-bound assignment
    /// gives. A Boolean is "-1" or "0" in a String property, not "True" or "False", and Null is 13 in every property, not 94.
    /// Measured on every property with a Let, and through every kind of late-bound receiver (#7569, callbyname.md).
    /// </summary>
    internal static Vb6Value ForLateBoundLet(string className, string name, Vb6Value value)
    {
        if (value is { IsNull: false, Value: not bool }
            || !members.Value.TryGetValue(className, out var names) || !names.TryGetValue(name, out var member)
            || member is not { Kind: not MemberKind.Indexed, LetType: { } type })
            return value;
        return LateBoundText(value, type == "BSTR");
    }

    internal static Vb6Value LateBoundText(Vb6Value value, bool isString)
    {
        if (value.IsNull) throw new VBRunTimeException(VBStandardError.TypeMismatch);
        return isString && value.Value is bool flag ? new Vb6Value(flag ? "-1" : "0") : value;
    }

    /// <summary>The intrinsic controls and their lists, for the test that walks them.</summary>
    internal static IReadOnlyDictionary<string, Dictionary<string, Member>> All => members.Value;

    private static MemberKind KindOf(JsonElement entry) => entry.GetProperty("invoke").GetString() == "method" ? MemberKind.Method
        : entry.GetProperty("params").GetArrayLength() > 0 ? MemberKind.Indexed
        : entry.GetProperty("type").GetString() switch
        {
            "BSTR" or "BOOL" or "I2" or "I4" or "R4" or "VARIANT" => MemberKind.Scalar,
            "Picture" => MemberKind.Picture,
            _ => MemberKind.Object,
        };

    private static Dictionary<string, Dictionary<string, Member>> Load()
    {
        using var stream = typeof(VB6ControlMembers).Assembly.GetManifestResourceStream("HexIDE.Runtime.VB6-members.jsonl")
                           ?? throw new InvalidOperationException("Missing VB6 control member inventory");
        using var reader = new StreamReader(stream);
        var result = new Dictionary<string, Dictionary<string, Member>>(StringComparer.OrdinalIgnoreCase);
        while (reader.ReadLine() is { } line)
        {
            using var row = JsonDocument.Parse(line);
            var entry = row.RootElement;
            if (entry.GetProperty("kind").GetString() != "MEMBER") continue;
            var className = entry.GetProperty("class").GetString()!;
            if (!result.TryGetValue(className, out var names))
                result[className] = names = new Dictionary<string, Member>(StringComparer.OrdinalIgnoreCase);
            // A property's get, let and set each have a row, the get first. They agree on its type.
            var name = entry.GetProperty("name").GetString()!;
            names.TryAdd(name, new Member(KindOf(entry), null));
            if (entry.GetProperty("invoke").GetString() == "let")
                names[name] = names[name] with { LetType = entry.GetProperty("type").GetString() };
        }
        return result;
    }
}
