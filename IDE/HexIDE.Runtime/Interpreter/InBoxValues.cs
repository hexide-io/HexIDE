using System.Collections.Generic;
using System.Linq;

namespace HexIDE.Runtime.Interpreter;

/// <summary>
/// What a common control's objects make of a value that a program gives them (#8913). Measured with 41 kinds of values on vb6.exe SP6,
/// native code and p-code alike: the oracle's "Which values a ListView takes".
/// </summary>
/// <remarks>
/// <para>A property takes what a variable of its type would take, and raises the same errors: 94 for Null, 91 for Nothing, 13 for an Error
/// or a text that is no number, and 6 for a number too large.</para>
/// <para>An argument of Add, FindItem or a collection's Item is a Variant, which the control turns into what it needs by itself. So True
/// is <c>-1</c> there, a string is a key even where it holds a number, and whatever can't be turned raises 13.</para>
/// <para>Late bound, VB6 raises 13 for Null and Nothing instead. That isn't told apart here.</para>
/// </remarks>
internal static class InBoxValues
{
    internal static string Text(Vb6Value value) =>
        (string)VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.String, null).WithoutOddBytes("InBoxValues text conversion").Value!;

    /// <summary>A text that the control shows, which ends at the first <c>Chr(0)</c>. A key, a Tag and a ToolTipText keep all of it.</summary>
    internal static string Shown(string text) => text.IndexOf('\0') is >= 0 and var end ? text[..end] : text;

    internal static bool Boolean(Vb6Value value) =>
        (bool)VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Boolean, null).Value!;

    internal static long Long(Vb6Value value) =>
        Convert.ToInt64(VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Long, null).Value, System.Globalization.CultureInfo.InvariantCulture);

    internal static long Integer(Vb6Value value) =>
        Convert.ToInt64(VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Integer, null).Value, System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>A whole number from 0 to <paramref name="maximum"/>, or 380. An Integer raises 6 sooner than a Long.</summary>
    internal static int Within(Vb6Value value, int maximum, bool asInteger = false)
    {
        var number = asInteger ? Integer(value) : Long(value);
        return number >= 0 && number <= maximum ? (int)number : throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);
    }

    /// <summary>What Let puts into a Tag: the value with its type, or an object's default value. Empty and a missing argument become "".</summary>
    internal static Vb6Value Tag(Vb6Value value) =>
        value.IsMissing || value.Type == Vb6Value.ValueType.EmptyVariant ? new Vb6Value("")
        : value.IsNull || value.Type == Vb6Value.ValueType.Error || value.Type.IsArray || VbNumeric.IsDeclarableScalar(value.Type) ? value
        : HasNoValue(value.Value) ? throw new VBRunTimeException(VBStandardError.ObjectDoesntSupportThisPropertyOrMethod)
        : ObjectAsValue.Scalar(value, null);

    /// <summary>
    /// Whether an object has no value that Let could put into a Tag. A Tag says 438 to all of them, a Collection and a form among
    /// them, which are 450 in an expression (measured, #8913).
    /// </summary>
    internal static bool HasNoValue(object? value) => value is VbCollection or FormControls or VbForms
        or BuiltinControls.VBTreeView or BuiltinControls.VBListView or BuiltinControls.VBToolbar or BuiltinControls.VBStatusBar
        or BuiltinControls.VBTabStrip or BuiltinControls.VBImageList
        or VbObject { ClassDef: { Kind: InterpreterModuleKind.Form, PrePass.DeclaresDefaultMember: false } };

    /// <summary>The text of an argument, "" where it's missing.</summary>
    internal static string ArgumentText(Vb6Value value)
    {
        if (value.IsMissing)
            return "";
        if (value.Value is bool yes)
            return yes ? "-1" : "0";
        return Turned(() => Text(value));
    }

    /// <summary>A number of an argument, from 0 to <paramref name="maximum"/>, or 380. One too large for a Long raises 13 here.</summary>
    internal static int ArgumentWithin(Vb6Value value, int maximum) => Turned(() => Long(value)) is var number && number >= 0 && number <= maximum
        ? (int)number : throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);

    /// <summary>A size of an argument.</summary>
    internal static double ArgumentDouble(Vb6Value value) => Turned(() => Double(value));

    internal static double Double(Vb6Value value) =>
        Convert.ToDouble(VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Double, null).Value, System.Globalization.CultureInfo.InvariantCulture);

    // A variable would raise its own errors, such as 94 and 6. A control says 13 to all of them.
    private static T Turned<T>(Func<T> turn)
    {
        try
        {
            return turn();
        }
        catch (VBRunTimeException)
        {
            throw new VBRunTimeException(VBStandardError.TypeMismatch);
        }
    }

    /// <summary>The key of an argument, "" where it's missing. A date, True and Empty are numbers here, and no number can be a key.</summary>
    internal static string ArgumentKey(Vb6Value value)
    {
        if (value.IsMissing)
            return "";
        if (value.Type != Vb6Value.ValueType.String && AsLong(value) is not null)
            throw ListViewItems.Error(35603);
        return ArgumentText(value);
    }

    /// <summary>Whether a text is a number to the control, one that fits a Long, and so can't be a key: "5", " 5", "1.5" or "&amp;H5".</summary>
    internal static bool IsNumber(string key) => VB6BuiltIns.IsNumericValue(new Vb6Value(key)) && AsLong(new Vb6Value(key)) is not null;

    /// <summary>Whether a value is an object, Nothing among them.</summary>
    internal static bool IsObject(Vb6Value value) => value.Type == Vb6Value.ValueType.Object || value.Type == Vb6Value.ValueType.Control
        || value.Type == Vb6Value.ValueType.CSharpProxyObject || value.Value is VbObject or VbCollection or ICSharpProxy or Avalonia.Controls.Control;

    /// <summary>Refuses a key that is a number or that another entry has. Capitals and small letters differ.</summary>
    internal static void CheckKey(string key, IEnumerable<string> others)
    {
        if (key.Length == 0)
            return;
        if (IsNumber(key))
            throw ListViewItems.Error(35603);
        if (others.Contains(key))
            throw ListViewItems.Error(35602);
    }

    /// <summary>Where the entry is that <paramref name="index"/> names, by its number or its key, counted from 0.</summary>
    /// <param name="find">Where the entry with this key is, or -1.</param>
    internal static int Position(Vb6Value index, int count, Func<string, int> find)
    {
        if (index.Type == Vb6Value.ValueType.String)
        {
            var key = (string)index.WithoutOddBytes("InBoxValues text conversion").Value!;
            if (key.Length == 0)
                throw ListViewItems.Error(35603);
            return find(key) is >= 0 and var found ? found : throw ListViewItems.Error(35601);
        }
        // Neither names an entry, and the answer is that there's none, not that it's no index.
        if (index.Type == Vb6Value.ValueType.EmptyVariant || index.Type == Vb6Value.ValueType.Error)
            throw ListViewItems.Error(35601);
        return AsLong(index) is not { } number ? throw ListViewItems.Error(35603)
            : number >= 1 && number <= count ? (int)number - 1 : throw ListViewItems.Error(35600);
    }

    /// <summary>Where Add puts a new entry among <paramref name="count"/>, counted from 0. A string is a number here.</summary>
    internal static int NewPosition(Vb6Value index, int count)
    {
        if (index.IsMissing)
            return count;
        var number = AsLong(index) ?? throw new VBRunTimeException(VBStandardError.TypeMismatch);
        return number >= 1 && number <= count + 1 ? (int)number - 1 : throw ListViewItems.Error(35600);
    }

    // The whole number a value stands for, rounded to even, or null where it has none that fits a Long.
    private static long? AsLong(Vb6Value value)
    {
        double number;
        if (value.Value is bool yes)
            number = yes ? -1 : 0;
        else if (value.Type == Vb6Value.ValueType.EmptyVariant)
            number = 0;
        else if (value.Type == Vb6Value.ValueType.String)
            number = VB6BuiltIns.ToNum(value);
        else if (!Vb6Value.TryNumericToDouble(value, out number))
            return null;
        number = Math.Round(number, MidpointRounding.ToEven);
        return number is >= int.MinValue and <= int.MaxValue ? (long)number : null;
    }
}
