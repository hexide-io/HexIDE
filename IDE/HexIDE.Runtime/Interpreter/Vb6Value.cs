using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Media;
using HexIDE.Runtime.BuiltinTypes;
using LanguageExt;

namespace HexIDE.Runtime.Interpreter;

public readonly struct Vb6Value : IEquatable<Vb6Value>
{
    public bool Equals(Vb6Value other) => Type == other.Type && Equals(Value, other.Value) && IsLeftOut == other.IsLeftOut;

    // With text, two strings compare as Option Compare Text compares them (VbTextCompare), and anything else as without.
    public int? TryCompareTo(Vb6Value other, bool text = false)
    {
        if (IsOddByteString || other.IsOddByteString)
            return IsText && other.IsText ? CompareHalves(this, other, text) : AsNumberText().TryCompareTo(other.AsNumberText(), text);
        if (Type == other.Type)
        {
            if (Type == ValueType.Error)
                return ErrorOrder.CompareTo(other.ErrorOrder);
            if (Type == ValueType.Integer)
                return ((int)Value!).CompareTo((int)other.Value!);
            if (Type == ValueType.Long || Type == ValueType.LongLong)
                return ((long)Value!).CompareTo((long)other.Value!);
            if (Type == ValueType.Byte)
                return ((byte)Value!).CompareTo((byte)other.Value!);
            if (Type == ValueType.Single)
                return ((float)Value!).CompareTo((float)other.Value!);
            if (Type == ValueType.Double)
                return ((double)Value!).CompareTo((double)other.Value!);
            if (Type == ValueType.Currency || Type == ValueType.Decimal)
                return ((decimal)Value!).CompareTo((decimal)other.Value!);
            if (Type == ValueType.Date)
                return ((VbDate)Value!).CompareTo((VbDate)other.Value!);
            if (Type == ValueType.String)
                return text
                    ? VbTextCompare.Compare((string)Value!, (string)other.Value!)
                    : String.Compare((string)Value!, (string)other.Value!, StringComparison.Ordinal);
            // True is -1 and False 0, so True is the lower: measured, #987, a Boolean True is `Case Is < False`. Select
            // Case is this comparison's only Boolean caller.
            if (Type == ValueType.Boolean)
                return ((bool)Value! ? -1 : 0).CompareTo((bool)other.Value! ? -1 : 0);
            return null;
        }

        // Cross-type numeric comparison (e.g. Select Case over Integer/Long/Currency). Stopgap via double;
        // width-exact promotion arrives with VbNumeric in 2.3.
        if (TryNumericToDouble(this, out var a) && TryNumericToDouble(other, out var b))
            return a.CompareTo(b);

        return null;
    }

    /// <summary>True and the numeric value as a double if <paramref name="v"/> is any VB6 numeric subtype
    /// (Byte/Integer/Long/Single/Double/Currency/Decimal, or a Date via its serial, exactly as it is held). The single place
    /// that widens the value model's numeric subtypes to double for the operator/comparison cascades.</summary>
    public static bool TryNumericToDouble(Vb6Value v, out double d)
    {
        v = v.AsNumberText();
        switch (v.Value)
        {
            case uint:
                throw new NotImplementedException("Numeric use of an unsigned Automation Long is not implemented (#4513)");
            case byte b: d = b; return true;
            case int i: d = i; return true;
            case long l: d = l; return true;
            case float f: d = f; return true;
            case double db: d = db; return true;
            case decimal m: d = (double)m; return true;
            case VbDate dt: d = dt.Serial; return true;
        }
        d = 0;
        return false;
    }

    public override bool Equals(object? obj) => obj is Vb6Value other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Type.GetHashCode(), Value);

    public static bool operator ==(Vb6Value left, Vb6Value right) => left.Equals(right);

    public static bool operator !=(Vb6Value left, Vb6Value right) => !left.Equals(right);

    public readonly ValueType Type;
    private readonly object? payload;
    public object? Value => payload is Carrier carried ? carried.Value : payload;

    // A BSTR identity, independent of its text. Null denotes vbNullString or an unassigned String (#2622).
    // Keep the identity in the payload: a separate reference here fattens every value copied on the recursive walk.
    //
    // An object seen as an interface it implements goes in one too, with the interface's name. That's what a reference in VB6 is, so it stays
    // the interface's in an Object, a Variant or a Collection, where nothing says so any more (measured, #7865). One class for both, since
    // every read of a value asks for it.
    private sealed class Carrier(object value, string? seenAs = null)
    {
        public object Value { get; } = value;
        public string? SeenAs { get; } = seenAs;
    }

    internal object? StringBuffer => payload is Carrier { SeenAs: null } text ? text : null;
    internal Vb6Value CopyString() => Type == ValueType.String
        ? new Vb6Value(Type, payload is Carrier text ? new Carrier(text.Value) : payload, HasFixedType, DeclaredAs, HeldAsVariant)
        : this;

    /// <summary>The interface this reference was last seen as, or null where it was its object's own class.</summary>
    internal string? KeptInterface => payload is Carrier carried ? carried.SeenAs : null;

    /// <summary>This reference as something declared As <paramref name="declared"/> holds it. As Object and a Variant, it stays
    /// what it was.</summary>
    internal Vb6Value KeptAs(string? declared) => PayloadAs(declared) is var kept && ReferenceEquals(kept, payload) ? this
        : new Vb6Value(Type, kept, HasFixedType, DeclaredAs, HeldAsVariant, ReadFromControlSlot, HasSpecificReadView, ReadFromObjectArray);

    private object? PayloadAs(string? declared)
    {
        if (declared is null || Type != ValueType.Object)
            return payload;
        if (Value is not VbObject instance || instance.ClassDef.PrePass.Implemented.Count == 0)
            return payload;
        // As Form asks a form for itself, as its own class does (measured, #7865).
        if (string.Equals(declared, instance.ClassName, StringComparison.OrdinalIgnoreCase)
            || instance.ClassDef.Kind == InterpreterModuleKind.Form && string.Equals(declared, "Form", StringComparison.OrdinalIgnoreCase))
            return instance;
        if (!VbInterface.Implements(instance.ClassDef, declared))
            return payload;
        // One for each object is enough for a loop that reads the same variable.
        if (instance.LastSeenAs is not Carrier seen || !string.Equals(seen.SeenAs, declared, StringComparison.OrdinalIgnoreCase))
            instance.LastSeenAs = seen = new Carrier(instance, declared);
        return seen;
    }
    internal static Vb6Value NullString => new(ValueType.String, "");

    /// <summary>
    /// True when this value carries a FIXED type rather than being a Variant that currently happens to
    /// hold one — a declared variable's value, or a literal.
    ///
    /// VB6 treats a declared type as a ceiling and a Variant as having none, so arithmetic that overflows
    /// raises Err 6 for the first and WIDENS for the second (Integer -> Long -> Double). The two are
    /// otherwise indistinguishable: `TypeName` reports a Variant's subtype, so a Variant holding 30000 and
    /// a `Dim x As Integer` holding 30000 both report Integer. Arithmetic is the only observer. (#122)
    ///
    /// Measured: a Variant on EITHER side lifts the ceiling, and fixedness PROPAGATES through
    /// sub-expressions — `(a + 0) * 3` with a declared `a` still raises Err 6, which is why this rides on
    /// the value rather than being looked up at the operator.
    ///
    /// Deliberately NOT part of Equals or GetHashCode: 30000 equals 30000 however it was obtained. Arithmetic
    /// and Select Case are its only observers, with <see cref="HeldAsVariant"/>.
    /// </summary>
    public bool HasFixedType => (flags & Flags.FixedType) != 0;

    /// <summary>
    /// True when the value is positively a Variant's: read from a slot, element, field or call VB6 declares a
    /// Variant, or computed from such a value (#987). A value is typed (<see cref="HasFixedType"/>), a Variant's, or
    /// neither, never both. Neither means a source nobody has measured, and both observers then do what they did before
    /// this was tracked, so an unmeasured source cannot flip: arithmetic widens unless both operands are typed, which a
    /// Variant's value does too, and Select Case compares as it always has.
    ///
    /// Select Case is what reads it: a Variant selector compares as VB6 compares Variants (measured: a Variant 5 is
    /// `Case Is &lt; 5.4`, a declared one is not, and a Variant 5 is not `Case Is &lt; "10"`, compared as text).
    ///
    /// Not part of Equals or GetHashCode, for the same reason as HasFixedType.
    /// </summary>
    public bool HeldAsVariant => (flags & Flags.HeldAsVariant) != 0;

    // Set when this control was read from a variable or parameter, cleared at a function return.
    // A Function declared As Control supplies its own read view (#7539).
    internal bool ReadFromControlSlot => (flags & Flags.ReadFromControlSlot) != 0;
    internal bool HasSpecificReadView => (flags & Flags.SpecificReadView) != 0;
    internal bool ReadFromObjectArray => (flags & Flags.ReadFromObjectArray) != 0;

    // One byte for every flag: a bool field each took the value past four pointers on x86, and the recursive walk copies it
    // at every level (#7741, #2622).
    private readonly Flags flags;

    [Flags]
    private enum Flags : byte
    {
        None = 0,
        FixedType = 1,
        HeldAsVariant = 2,
        ReadFromControlSlot = 4,
        SpecificReadView = 8,
        ReadFromObjectArray = 16,
    }

    /// <summary>This value with a fixed type — a declared variable's value, or a literal.</summary>
    public Vb6Value AsFixedType() => new Vb6Value(Type, payload, true, DeclaredAs);

    /// <summary>This value as neither typed nor a Variant's: no ceiling, so arithmetic widens rather than overflowing,
    /// and Select Case compares it as before (see <see cref="HeldAsVariant"/>).</summary>
    public Vb6Value AsVariantSubtype() => new Vb6Value(Type, payload, false, DeclaredAs);

    /// <summary>This value as a Variant's (see <see cref="HeldAsVariant"/>).</summary>
    public Vb6Value AsVariant() => new Vb6Value(Type, payload, false, DeclaredAs, heldAsVariant: true);

    /// <summary>Whether this is an object, a control or one of the runtime's own, <c>Nothing</c> included.</summary>
    internal bool IsObject => Type == ValueType.Object || Type == ValueType.Control || Type == ValueType.CSharpProxyObject;

    /// <summary>This value as a Variant hands it back, a late-bound call's result or a Collection's item: whatever it was read through before, an
    /// object it holds isn't one declared <c>As Object</c>.</summary>
    internal Vb6Value FromVariant() => string.Equals(DeclaredAs, "Object", StringComparison.OrdinalIgnoreCase)
        ? AsVariant().ViewedAs(null) : AsVariant();

    /// <summary>
    /// The class or interface name this reference was READ THROUGH, for an object read out of a slot
    /// declared <c>As SomeClass</c>. Null for a Variant slot, a literal, and every non-object value.
    ///
    /// This is what makes <c>Implements</c> dispatch work. An object knows its own class, but not the
    /// static type the caller is holding it by, and that is precisely what decides which members are
    /// reachable: through <c>Dim x As IFoo</c> a <c>Bar</c> exposes <c>IFoo_Draw</c> as <c>Draw</c> and
    /// exposes nothing else — <c>x.Own</c> is "Method or data member not found", measured.
    ///
    /// Rides on the value for the same reason <see cref="HasFixedType"/> does, and follows the same rule:
    /// set AND cleared on every slot read, so it describes the name it came through rather than being
    /// inherited from whatever was stored. The slot decides, not the history. A slot that names no class leaves what
    /// was stored its interface, which <see cref="KeptInterface"/> tells.
    ///
    /// Deliberately NOT part of Equals or GetHashCode: two references to the same object are the same
    /// reference however they were reached.
    /// </summary>
    public readonly string? DeclaredAs;

    /// <summary>This reference as read through <paramref name="declaredClass"/> (null = through a Variant).</summary>
    public Vb6Value ViewedAs(string? declaredClass) => new Vb6Value(Type, PayloadAs(declaredClass), HasFixedType, declaredClass, HeldAsVariant);

    internal Vb6Value ViewedFromSlot(string? declaredClass, bool hasSpecificReadView = false) =>
        new(Type, PayloadAs(declaredClass), HasFixedType, declaredClass is UnreadType && !IsStillLeftOut ? null : declaredClass, HeldAsVariant,
            readFromControlSlot: Type == ValueType.Control, hasSpecificReadView: hasSpecificReadView);

    /// <summary>
    /// What a parameter is read through that its caller left out, and whose type is one of a library HexIDE can't read (#7995). It can be a class, and Nothing
    /// then, or an Enum, and 0. By its name it's either Nothing, that reads as Empty where a value is wanted and takes one, or 0, that is Nothing for
    /// <c>Is</c> as well.
    /// </summary>
    internal const string UnreadType = "(unread)";

    internal bool IsNothingOrZero => DeclaredAs is UnreadType && IsStillLeftOut;

    private bool IsStillLeftOut => Type == ValueType.Object ? Value is null : Value is 0L;

    internal Vb6Value WithSpecificReadView() =>
        new(Type, payload, HasFixedType, DeclaredAs, HeldAsVariant, ReadFromControlSlot, hasSpecificReadView: true);

    internal Vb6Value ViewedFromObjectArray(string declaredClass) =>
        new(Type, PayloadAs(declaredClass), false, declaredClass, readFromObjectArray: true);

    /// <summary>This value with <paramref name="array"/> in place of the array it holds, keeping its type and flags.</summary>
    internal Vb6Value WithArray(VBArray array) => new Vb6Value(Type, array, HasFixedType, DeclaredAs, HeldAsVariant);

    internal static Vb6Value NewArray(VBArray array) => new(new ValueType(array.ElementType!, true), array);

    // The payload as it is, not the Value, or a String loses its identity and a reference its interface.
    private Vb6Value(ValueType type, object? payload, bool hasFixedType = false, string? declaredAs = null, bool heldAsVariant = false,
        bool readFromControlSlot = false, bool hasSpecificReadView = false, bool readFromObjectArray = false)
    {
        Type = type;
        this.payload = payload;
        DeclaredAs = declaredAs;
        flags = (hasFixedType ? Flags.FixedType : heldAsVariant ? Flags.HeldAsVariant : Flags.None)
            | (readFromControlSlot ? Flags.ReadFromControlSlot : Flags.None)
            | (hasSpecificReadView ? Flags.SpecificReadView : Flags.None)
            | (readFromObjectArray ? Flags.ReadFromObjectArray : Flags.None);
    }

    public Vb6Value(int value)
    {
        // Magnitude rule: a C# int that fits Int16 is a VB6 Integer (kept int-boxed — its 16-bit range is
        // enforced by range-checks at operator/store boundaries later, not by the box); otherwise it is a Long.
        // This keeps existing `new Vb6Value(3)` an Integer (zero test churn) while `new Vb6Value(40000)` is a Long.
        if (value is >= short.MinValue and <= short.MaxValue)
        {
            Type = ValueType.Integer;
            payload = value;
        }
        else
        {
            Type = ValueType.Long;
            payload = (long)value;
        }
    }
    internal bool IsOddByteString => Type == ValueType.OddByteString;

    internal void RefuseOddBytes(string operation)
    {
        if (IsOddByteString) throw OddBytesNotImplemented(operation);
    }

    internal Vb6Value WithoutOddBytes(string operation)
    {
        RefuseOddBytes(operation);
        return this;
    }

    internal static NotImplementedException OddBytesNotImplemented(string operation) =>
        new($"{operation} with an odd-byte String is not implemented (#1510).");

    // #4576 / the-byte-string-functions.md: pair bytes without an encoding fallback for lone surrogates.
    internal static Vb6Value FromStringBytes(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length % 2 != 0) return new(ValueType.OddByteString, bytes.ToArray());
        var chars = new char[bytes.Length / 2];
        bytes.CopyTo(MemoryMarshal.AsBytes(chars.AsSpan()));
        return new Vb6Value(new string(chars));
    }

    internal byte[] StringBytes() => IsOddByteString ? (byte[])Value! : OrdinaryStringBytes((string)Value!);

    /// <summary>A Byte array as the String of its bytes, which is what VB6 stores into a String (measured, #8828). One never dimensioned
    /// is "", and one with more dimensions than one doesn't convert. Any other value is given back as it is.</summary>
    internal static Vb6Value BytesAsText(Vb6Value value) =>
        !value.Type.IsArray || value.Value is not VBArray { ElementType: var element } array || element != ValueType.Byte ? value
        : array.Rank switch
        {
            0 => new Vb6Value(""),
            1 => FromStringBytes([.. array.EnumerateElements().Select(each => (byte)each.Value!)]),
            _ => throw new VBRunTimeException(VBStandardError.TypeMismatch),
        };

    /// <summary>This String without a last byte that's only half a character.</summary>
    internal Vb6Value WholeCharacters() => IsOddByteString ? FromStringBytes(StringBytes()[..^1]) : this;

    internal bool IsText => IsOddByteString || Type == ValueType.String;

    /// <summary>This String as it's read for a number: half a character at the end counts as the character of that byte, since the text's
    /// end is a 0 and VB6 reads on into it. "12" and the byte of an 8 are 128 (measured, docs/vb6-fidelity-oracle/text-to-bytes-and-back.md).</summary>
    internal Vb6Value AsNumberText()
    {
        if (!IsOddByteString) return this;
        var text = FromStringBytes([.. StringBytes(), 0]);
        return HasFixedType ? text.AsFixedType() : HeldAsVariant ? text.AsVariant() : text;
    }

    /// <summary>How two Strings compare where one has an odd number of bytes: by characters, then the half against the low byte of the
    /// other's character there, then by length. Under <c>Option Compare Text</c> the halves have no part in it (measured).</summary>
    internal static int CompareHalves(Vb6Value left, Vb6Value right, bool text)
    {
        if (text)
            return VbTextCompare.Compare((string)left.WholeCharacters().Value!, (string)right.WholeCharacters().Value!);
        var (a, b) = (left.StringBytes(), right.StringBytes());
        var whole = Math.Min(a.Length, b.Length) / 2 * 2;
        for (var i = 0; i < whole; i += 2)
            if ((a[i] | a[i + 1] << 8) - (b[i] | b[i + 1] << 8) is not 0 and var difference)
                return Math.Sign(difference);
        return a.Length > whole && b.Length > whole && a[whole] != b[whole] ? Math.Sign(a[whole] - b[whole])
            : Math.Sign(a.Length - b.Length);
    }

    private static byte[] OrdinaryStringBytes(string text)
    {
        var bytes = new byte[2 * text.Length];
        for (var i = 0; i < text.Length; i++)
        {
            bytes[2 * i] = (byte)text[i];
            bytes[2 * i + 1] = (byte)(text[i] >> 8);
        }
        return bytes;
    }

    public static Vb6Value NewLongLong(long value) => new(ValueType.LongLong, value);
    public Vb6Value(long value) : this(ValueType.Long, value) {}
    internal static Vb6Value NewAutomationUnsignedLong(uint value) => new(ValueType.AutomationUnsignedLong, value);
    public Vb6Value(byte value) : this(ValueType.Byte, value) {}
    public Vb6Value(VbDate value) : this(ValueType.Date, value) {}

    // Currency and Decimal both box a C# decimal, so a single Vb6Value(decimal) ctor would be ambiguous;
    // these factories pick the intended VB6 subtype (distinguished at runtime by Type).
    // Currency is always a fixed 4 decimal places (banker's-rounded at construction); Decimal keeps full scale.
    public static Vb6Value NewCurrency(decimal value) => new Vb6Value(ValueType.Currency, Math.Round(value, 4, MidpointRounding.ToEven));
    public static Vb6Value NewDecimal(decimal value) => new Vb6Value(ValueType.Decimal, value);

    // A boxed ushort keeps Error numbers out of the implicit numeric helpers. Explicit conversions unwrap it.
    public static Vb6Value NewError(ushort number) => new Vb6Value(ValueType.Error, number);

    // A user-defined Type instance (the concrete type is on the VbUdt).
    public static Vb6Value NewUdt(VbUdt udt) => new Vb6Value(ValueType.UserDefinedType, udt);

    // A class instance (reference type). Nothing is Vb6Value.Nothing (Object type, null Value).
    public static Vb6Value NewObject(VbObject obj) => new Vb6Value(ValueType.Object, obj);

    public Vb6Value(float value) : this(ValueType.Single, value) {}
    public Vb6Value(double value) : this(ValueType.Double, value) {}
    public Vb6Value(bool value) : this(ValueType.Boolean, value) {}
    public Vb6Value(string? value) : this(value == null ? ValueType.Null : ValueType.String, value is null ? null : new Carrier(value)) {}

    public Vb6Value(bool? b) : this(b.HasValue ? ValueType.Boolean : ValueType.Null, b) { }

    public Vb6Value(ICSharpProxy proxy) : this(ValueType.CSharpProxyObject, proxy) { }

    public Vb6Value(Control control) : this(ValueType.Control, control) { }

    public Vb6Value(VBColor color) : this(ValueType.Color, color) { }

    public Vb6Value(ValueType type)
    {
        Type = type;
        payload = GetDefaultValueFor(type);
    }

    public Vb6Value(ValueType type, IReadOnlyList<(int lowerBound, int upperBound)> dimensions)
    {
        if (!type.IsArray)
            throw new Exception("This should be only called when type is an array");

        Type = type;
        var array = new VBArray(type.Type.Match(prim => new ValueType(prim, false), inner => new ValueType(inner, false)), dimensions);
        payload = array;
    }

    private static object? GetDefaultValueFor(ValueType type)
    {
        // A dynamic array before its ReDim knows its element type, as a Variant holding it shows: Put writes an Integer()
        // with no bounds as 02 20 00 00 (measured, #1646).
        if (type.IsArray)
            return VBArray.Unallocated(type.Type.Match(prim => new ValueType(prim, false), inner => new ValueType(inner, false)));
        return type.Type.Match<object?>(
            _ => throw new NotImplementedException(),
            prim => prim switch
            {
                ValueTypePrimitive.Color => VBColor.FromColor(0, 0, 0),
                ValueTypePrimitive.Date => new VbDate(0.0),   // VB6 serial 0 = 1899-12-30 00:00
                ValueTypePrimitive.Double => 0.0,
                ValueTypePrimitive.Single => 0.0f,
                ValueTypePrimitive.File => throw new NotImplementedException(),
                ValueTypePrimitive.Integer => 0,
                ValueTypePrimitive.Long => 0L,
                ValueTypePrimitive.LongLong => 0L,
                ValueTypePrimitive.Byte => (byte)0,
                ValueTypePrimitive.Currency => 0m,
                ValueTypePrimitive.Decimal => 0m,
                ValueTypePrimitive.String => "",
                ValueTypePrimitive.Boolean => false,
                ValueTypePrimitive.Control => throw new NotImplementedException(),
                ValueTypePrimitive.Nothing => null,
                ValueTypePrimitive.EmptyVariant => null,
                ValueTypePrimitive.CSharpProxyObject => null,
                ValueTypePrimitive.Null => null,
                // A UDT's zero value is field-by-field and needs the type table, so it is built by the
                // interpreter (NewUdt), never through the type-only default path — null here is a guard against
                // constructing an unpopulated UDT via `new Vb6Value(ValueType.UserDefinedType)`.
                ValueTypePrimitive.UserDefinedType => null,
                // A class-typed variable defaults to Nothing (a null object reference) — handled where a
                // class-typed Dim is executed; the type-only default path just yields null.
                ValueTypePrimitive.Object => null,
                _ => throw new ArgumentOutOfRangeException(nameof(prim), prim, null)
            });

    }

    public class ValueType
    {
        private readonly Either<ValueType, ValueTypePrimitive> type;
        private readonly bool array;
        // What `type` holds, for comparing: the array's element type when that's an array too, else the primitive. An Either finds
        // how to compare its parts by reflection over every loaded type, which cost a start up to 0.8 s (#6997).
        private readonly ValueType? innerArray;
        private readonly ValueTypePrimitive primitive;

        public ValueType(ValueTypePrimitive primitive, bool array)
        {
            this.type = primitive;
            this.primitive = primitive;
            this.array = array;
        }

        public ValueType(ValueType innerType, bool array)
        {
            if (!innerType.IsArray)
            {
                this.type = innerType.Type;
                this.innerArray = innerType.innerArray;
                this.primitive = innerType.primitive;
            }
            else
            {
                this.type = innerType;
                this.innerArray = innerType;
            }
            this.array = array;
        }

        public bool IsArray => array;
        public Either<ValueType, ValueTypePrimitive> Type => type;

        public static readonly ValueType Color = new ValueType(ValueTypePrimitive.Color, false);
        public static readonly ValueType Date = new ValueType(ValueTypePrimitive.Date, false);
        public static readonly ValueType Double = new ValueType(ValueTypePrimitive.Double, false);
        public static readonly ValueType Single = new ValueType(ValueTypePrimitive.Single, false);
        public static readonly ValueType File = new ValueType(ValueTypePrimitive.File, false);
        public static readonly ValueType Integer = new ValueType(ValueTypePrimitive.Integer, false);
        public static readonly ValueType String = new ValueType(ValueTypePrimitive.String, false);
        public static readonly ValueType Boolean = new ValueType(ValueTypePrimitive.Boolean, false);
        public static readonly ValueType Control = new ValueType(ValueTypePrimitive.Control, false);
        public static readonly ValueType Nothing = new ValueType(ValueTypePrimitive.Nothing, false);
        public static readonly ValueType EmptyVariant = new ValueType(ValueTypePrimitive.EmptyVariant, false);
        public static readonly ValueType CSharpProxyObject = new ValueType(ValueTypePrimitive.CSharpProxyObject, false);
        public static readonly ValueType Null = new ValueType(ValueTypePrimitive.Null, false);
        public static readonly ValueType LongLong = new(ValueTypePrimitive.LongLong, false);
        public static readonly ValueType Long = new ValueType(ValueTypePrimitive.Long, false);
        public static readonly ValueType AutomationUnsignedLong = new(ValueTypePrimitive.AutomationUnsignedLong, false);
        public static readonly ValueType Byte = new ValueType(ValueTypePrimitive.Byte, false);
        public static readonly ValueType Currency = new ValueType(ValueTypePrimitive.Currency, false);
        public static readonly ValueType Decimal = new ValueType(ValueTypePrimitive.Decimal, false);
        // A user-defined Type instance. One shared ValueType for all UDTs — the concrete type identity lives on
        // the VbUdt (its TypeName), not here; MVP does no cross-UDT-type checking (approximation only).
        public static readonly ValueType UserDefinedType = new ValueType(ValueTypePrimitive.UserDefinedType, false);
        // A class-module instance (REFERENCE type). One shared ValueType; the concrete class + per-instance state
        // live on the VbObject. A null Value = Nothing.
        public static readonly ValueType Object = new ValueType(ValueTypePrimitive.Object, false);

        public static readonly ValueType OddByteString = new(ValueTypePrimitive.OddByteString, false);

        public static readonly ValueType Error = new ValueType(ValueTypePrimitive.Error, false);
        /// <summary>A blank argument slot. See <see cref="ValueTypePrimitive.Missing"/>.</summary>
        public static readonly ValueType Missing = new ValueType(ValueTypePrimitive.Missing, false);

        protected bool Equals(ValueType other) =>
            primitive == other.primitive && array == other.array && Equals(innerArray, other.innerArray);

        public override bool Equals(object? obj)
        {
            if (obj is null) return false;
            if (ReferenceEquals(this, obj)) return true;
            if (obj.GetType() != GetType()) return false;
            return Equals((ValueType)obj);
        }

        public override int GetHashCode() => HashCode.Combine(primitive, array, innerArray);

        public static bool operator ==(ValueType? left, ValueType? right) => Equals(left, right);

        public static bool operator !=(ValueType? left, ValueType? right) => !Equals(left, right);

        public override string ToString()
        {
            var name = type.Match(inner => inner.ToString(), primitive => primitive.ToString());
            return array ? name + "()" : name;
        }
    }

    public enum ValueTypePrimitive
    {
        Color,
        Date,
        Double,
        Single,
        File,
        Integer,
        String,
        Boolean,
        Control,
        Nothing,
        EmptyVariant,
        CSharpProxyObject,
        Null,
        // Appended (not inserted) so existing ordinal values are unchanged.
        Long,
        Byte,
        Currency,
        Decimal,
        UserDefinedType,
        Object,

        /// <summary>
        /// An argument the caller left blank — <c>Foo 1, , 3</c>. It occupies its position so the
        /// arguments after it still land in the right parameters, and is distinguishable from every real
        /// value so the callee can tell "not supplied" from "supplied as Empty". Those are different in
        /// VB6 (<c>IsMissing</c> vs <c>IsEmpty</c>), and conflating them would silently override an
        /// <c>Optional</c> parameter's declared default with Empty.
        ///
        /// It should never escape into general value flow: argument binding consumes it.
        /// </summary>
        Missing,

        AutomationUnsignedLong,
        Error,
        LongLong,
        OddByteString
    }

    public static implicit operator Vb6Value(int value) =>
        new Vb6Value(value);   // magnitude rule (Integer if it fits Int16, else Long)

    public static implicit operator Vb6Value(string value) =>
        new Vb6Value(ValueType.String, value);

    public static implicit operator Vb6Value(bool value) =>
        new Vb6Value(ValueType.Boolean, value);

    public static implicit operator Vb6Value(bool? value) =>
        new Vb6Value(value);

    public static implicit operator Vb6Value(double value) =>
        new Vb6Value(ValueType.Double, value);

    public override string ToString()
    {
        return $"<{Type}>({Value})";
    }

    public static readonly Vb6Value Null = new Vb6Value(ValueType.Null);
    // Nothing = a null object reference. Represented as the Object type with a null Value (NOT the legacy
    // value-less ValueTypePrimitive.Nothing) so `Is` / `Is Nothing` / an unset object var all collapse to one
    // ReferenceEquals-on-Value path and never split Nothing across two types.
    public static readonly Vb6Value Nothing = new Vb6Value(ValueType.Object, (object?)null);
    public static readonly Vb6Value Variant = new Vb6Value(ValueType.EmptyVariant);

    /// <summary>A blank argument at a call site: <c>Foo 1, , 3</c>. See <see cref="ValueTypePrimitive.Missing"/>.</summary>
    public static readonly Vb6Value Missing = new Vb6Value(ValueType.Missing, (object?)null);

    public bool IsNull => Type == ValueType.Null;

    // Its own box, so that every copy of the value is known by it.
    private static readonly object LeftOutNumber = (ushort)448;

    /// <summary>
    /// What an <c>Optional</c> Variant holds when the caller left it out: VB6's Error value of number 448, "Named argument not found". It does
    /// what any Error value does, so <c>"x" &amp; v</c> is 13 and <c>CStr(v)</c> "Error 448", and it's still missing in every copy of it. It isn't
    /// <c>CVErr(448)</c>, though (measured, #7995: the oracle's "An argument left out, wherever a program can use it").
    /// </summary>
    public static readonly Vb6Value LeftOut = new Vb6Value(ValueType.Error, LeftOutNumber);

    /// <summary>Whether it's an argument that a caller further up left out, and <see cref="LeftOut"/> stands for.</summary>
    public bool IsLeftOut => ReferenceEquals(payload, LeftOutNumber);

    /// <summary>True when the caller left this argument's position blank.</summary>
    public bool IsBlank => Type == ValueType.Missing;

    /// <summary>Whether a method that may do without this argument does: it was left blank, or what was handed on had been left out.</summary>
    public bool IsMissing => IsBlank || IsLeftOut;

    // One left out is below any other error (measured beside CVErr(5)).
    internal int ErrorOrder => IsLeftOut ? -1 : (ushort)Value!;
}

public class VBArray
{
    private List<(int lbound, int ubound)> bounds = new();
    private object[] array;
    private Func<Vb6Value>? elementDefault;
    private Vb6Value.ValueType? elementType;   // remembered so Erase can reset a FIXED array's elements to default

    // #7047: on ac5649ad8 (.NET 11 x64), GetAllocatedBytesForCurrentThread for 1,000,000 elements gave
    // 80.000–80.007 bytes per Long and 56.000–56.003 per Variant, including the backing array.
    // Use the higher cost rounded up. Each element is boxed up front (#7002).
    private const int ManagedBytesPerElement = 81;

    // Below this estimate the budget isn't consulted, so a small array doesn't pay for GC.GetGCMemoryInfo.
    private const long BudgetFloorBytes = 64L << 20;

    /// <summary>Replaces half of the GC's available memory as the budget, for tests (#7047).</summary>
    internal static long? AllocationBudgetBytesOverride { get; set; }

    /// <summary>
    /// #7047: raise 7, Out of memory, before allocating an array of <paramref name="elements"/> that VB6 couldn't hold,
    /// or that this process shouldn't try to. VB6's limit is its element size times the count over 2,147,483,647 bytes:
    /// reasoned from a 32-bit process's 2 GB of address space, which R1 (8 GB) and R3 (32 GB) lie above. A Type's or a
    /// fixed-length String's size isn't counted there. The host's limit is half of the memory the GC reports available.
    /// Its managed estimate samples one element of a fixed-length String or Type array. This is a deliberate divergence:
    /// on a small machine it refuses arrays vb6.exe might hold.
    /// </summary>
    internal static void EnsureAllocatable(Vb6Value.ValueType innerType, Func<Vb6Value>? elementDefault, long elements) =>
        EnsureAllocatable(innerType, elementDefault, elements, out _);

    private static void EnsureAllocatable(Vb6Value.ValueType innerType, Func<Vb6Value>? elementDefault, long elements,
        out Vb6Value? sample)
    {
        if (elements * Vb6ElementBytes(innerType, elementDefault) > int.MaxValue)
            throw new VBRunTimeException(VBStandardError.OutOfMemory);
        sample = null;
        long managed;
        try
        {
            if (elements > 0 && elementDefault is not null)
                sample = elementDefault();
            var sampleBytes = sample is { } element ? EstimateManagedBytes(element) : 0;
            managed = checked(elements * (ManagedBytesPerElement + sampleBytes));
        }
        catch (Exception ex) when (ex is OverflowException or OutOfMemoryException)
        {
            throw new VBRunTimeException(VBStandardError.OutOfMemory);
        }
        var budget = AllocationBudgetBytesOverride
            ?? (managed <= BudgetFloorBytes ? long.MaxValue : GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 2);
        if (managed > budget)
            throw new VBRunTimeException(VBStandardError.OutOfMemory);
    }

    private static long EstimateManagedBytes(Vb6Value value)
    {
        switch (value.Value)
        {
            case string text:
                return 24 + 2L * text.Length;
            case VbUdt type:
                long fields = 0;
                foreach (var (_, field) in type.EnumerateFields())
                    fields = checked(fields + EstimateManagedBytes(field));
                return fields;
            case VBArray array:
                return array.EstimateManagedArrayBytes();
            default:
                return ManagedBytesPerElement;
        }
    }

    private long EstimateManagedArrayBytes()
    {
        if (!IsDefined)
            return 0;
        long elements = 1;
        foreach (var (lower, upper) in bounds)
            elements = checked(elements * ((long)upper - lower + 1));
        // The sampled Type's fields still hold their defaults. Use the first element already built for the field.
        var sampleBytes = elements > 0 && elementDefault is not null
            ? EstimateManagedBytes(Enumerable.First(EnumerateElements())) : 0;
        return checked(elements * (ManagedBytesPerElement + sampleBytes));
    }

    /// <summary>An element's size in VB6, or 0 where it isn't counted: a Type, a fixed-length String, an array.</summary>
    internal static int Vb6ElementBytes(Vb6Value.ValueType innerType, Func<Vb6Value>? elementDefault) =>
        innerType.IsArray || (innerType == Vb6Value.ValueType.String && elementDefault is not null)
            ? 0
            : innerType.Type.Match(_ => 0, primitive => primitive switch
            {
                Vb6Value.ValueTypePrimitive.Byte => 1,
                Vb6Value.ValueTypePrimitive.Boolean or Vb6Value.ValueTypePrimitive.Integer => 2,
                Vb6Value.ValueTypePrimitive.Long or Vb6Value.ValueTypePrimitive.Single
                    or Vb6Value.ValueTypePrimitive.String or Vb6Value.ValueTypePrimitive.Object => 4,
                Vb6Value.ValueTypePrimitive.Double or Vb6Value.ValueTypePrimitive.Currency or Vb6Value.ValueTypePrimitive.Date => 8,
                Vb6Value.ValueTypePrimitive.EmptyVariant => 16,
                _ => 0,
            });

    /// <summary>The element type the array was declared with, or null for a Variant array (<c>Dim a()</c>, Array()).</summary>
    public Vb6Value.ValueType? ElementType => elementType;

    internal string? DeclaredClass { get; set; }
    // A Type's array field As Form or As VB.Form, whose elements take only a form, as the scalar field does (measured, #3924).
    internal bool IsFormField { get; set; }
    // #7539 measures arrays of Label, TextBox and ComboBox and gives the read rule for every control class.
    // Their store rules keep their existing scope.
    internal string? DeclaredControlView { get; set; }
    internal string? ObjectElementView => DeclaredControlView
        ?? (ElementType == Vb6Value.ValueType.Object ? DeclaredClass ?? "Object" : null);
    internal string? DeclaredEnum { get; set; }
    internal UdtTypeDef? ElementRecordType { get; set; }
    internal int? FixedStringWidth { get; set; }
    internal bool IsLocalFixedStringArray { get; set; }
    internal object PointerStorage => array;

    internal AutoNew? AutoNew { get; set; }

    // Dynamic (`Dim a()`, ReDim, Array()/Split()/Filter()) vs fixed (`Dim a(N)`). Only Erase distinguishes them:
    // a dynamic array is freed (undimensioned), a fixed one keeps its bounds and resets elements. Default dynamic;
    // the fixed-`Dim` declaration sites flip it to false.
    public bool IsDynamic { get; set; } = true;

    public bool IsDefined => bounds.Count > 0;

    /// <summary>Moves a new one-dimensional array's bounds to start at <paramref name="lower"/>, its elements unmoved.</summary>
    internal void StartAt(int lower) => bounds[0] = (lower, lower + bounds[0].ubound - bounds[0].lbound);

    // A ParamArray's elements (#2462), each read and written through the argument it stands for while the call runs.
    private IByRefTarget[]? aliases;

    /// <summary>Whether this is a ParamArray's array, as the call made it, rather than a copy of one.</summary>
    public bool IsParamArray => aliases is not null;

    /// <summary>
    /// A ParamArray (#2462): a Variant array from 0 whatever Option Base says, empty (0 To -1) when the call gave it nothing,
    /// each of whose elements is one of the call's arguments (measured, native and p-code).
    /// </summary>
    internal static VBArray ParamArray(IByRefTarget[] elements) =>
        new(Vb6Value.ValueType.EmptyVariant, [(0, elements.Length - 1)]) { aliases = elements };

    /// <summary>
    /// How many running calls and Withs hold an element (#1455, #7944), plus For Each loops walking this array (#1460).
    /// While any does, ReDim and Erase raise 10 (<see cref="IsLocked"/>). The ByRef path also refuses stores into
    /// a variable holding the array.
    /// </summary>
    public int LockCount { get; set; }

    internal int ByRefLockCount { get; set; }

    public bool IsLocked => LockCount > 0;

    /// <summary>
    /// The copy an assignment makes (#970). VB6 copies an array where HexIDE shared it: on a Let, into a dynamic array or
    /// a Variant, at a ByVal argument, into an element and into a For Each variable, all measured. The copy is dynamic,
    /// since only a dynamic array or a Variant can be assigned one, so it can be ReDimmed although the original is fixed
    /// (measured). <paramref name="copyElement"/> copies each element as a store copies it.
    /// </summary>
    public VBArray CopyForLet(Func<Vb6Value, Vb6Value> copyElement) => CopyForLet(copyElement, elementType);

    internal VBArray CopyForLet(Func<Vb6Value, Vb6Value> copyElement, Vb6Value.ValueType? destinationType) => new()
    {
        IsDynamic = true,
        bounds = new List<(int lbound, int ubound)>(bounds),
        elementType = destinationType,
        elementDefault = elementDefault,
        FixedStringWidth = FixedStringWidth,
        DeclaredClass = DeclaredClass,
        IsFormField = IsFormField,
        DeclaredControlView = DeclaredControlView,
        DeclaredEnum = DeclaredEnum,
        ElementRecordType = ElementRecordType,
        array = aliases is null ? CopyLevel(array, copyElement) : CopyAliases(copyElement),
    };

    // A copy of a ParamArray holds what its elements read now, and is an ordinary array (measured: `copy = a`, then
    // `copy(0) = 99`, leaves a(0) as it was).
    private object[] CopyAliases(Func<Vb6Value, Vb6Value> copyElement)
    {
        var copy = new object[aliases!.Length];
        for (int i = 0; i < copy.Length; i++)
            copy[i] = copyElement(aliases[i].Read());
        return copy;
    }

    private static object[] CopyLevel(object[] level, Func<Vb6Value, Vb6Value> copyElement)
    {
        var copy = new object[level.Length];
        for (int i = 0; i < level.Length; i++)
            copy[i] = level[i] is object[] inner ? CopyLevel(inner, copyElement) : copyElement((Vb6Value)level[i]);
        return copy;
    }

    internal VBArray NewWithBounds(IReadOnlyList<(int, int)>? newBounds)
    {
        var result = newBounds is null ? Unallocated(elementType ?? Vb6Value.ValueType.EmptyVariant, elementDefault)
            : new VBArray(elementType ?? Vb6Value.ValueType.EmptyVariant, newBounds, elementDefault);
        result.FixedStringWidth = FixedStringWidth;
        result.DeclaredClass = DeclaredClass;
        result.IsFormField = IsFormField;
        result.DeclaredControlView = DeclaredControlView;
        result.DeclaredEnum = DeclaredEnum;
        result.ElementRecordType = ElementRecordType;
        result.AutoNew = AutoNew;
        return result;
    }

    public VBArray()
    {
        array = [];
    }

    /// <summary>An array of <paramref name="elementType"/> with no bounds yet, as a dynamic array is before its ReDim.</summary>
    internal static VBArray Unallocated(Vb6Value.ValueType elementType, Func<Vb6Value>? elementDefault = null) =>
        new() { elementType = elementType, elementDefault = elementDefault };

    public VBArray(Vb6Value.ValueType innerType, IReadOnlyList<(int lowerBound, int upperBound)> bounds, Func<Vb6Value>? elementDefault = null)
    {
        this.elementDefault = elementDefault;
        // An array too big to allocate is 7, Out of memory (measured for ReDim b(2147483647) and b(1 To 2147483647), which
        // is all those rows say: 8 GB fails in a 32-bit process anyway). The count is taken as a long: as an int,
        // 0 To 2147483647 wrapped negative and raised 9.
        // VB6's own count wraps too, so its full range, -2147483648 To 2147483647, wraps to no elements and raises
        // nothing, leaving an array whose bounds claim four billion elements and hold none. That is a defect, not a
        // behaviour to reproduce, so here it is 7 like the rest.
        long elements = 1;
        foreach (var (lowerBound, upperBound) in bounds)
        {
            elements *= Math.Max(0L, (long)upperBound - lowerBound + 1);
            if (elements > Array.MaxLength)
                throw new VBRunTimeException(VBStandardError.OutOfMemory);
        }
        EnsureAllocatable(innerType, elementDefault, elements, out var sample);

        this.bounds.AddRange(bounds);
        elementType = innerType;
        try
        {
            array = CreateArray(0, ref sample);
        }
        catch (OutOfMemoryException)
        {
            // Fewer elements than that can still be more than this process can hold, as 1 To 2147483647 is.
            throw new VBRunTimeException(VBStandardError.OutOfMemory);
        }
    }

    /// <summary>
    /// ReDim Preserve (#1459): the last dimension becomes <paramref name="lowerBound"/> To <paramref name="upperBound"/>, in place, so every
    /// holder of the array sees it. Its elements keep their order, the first one at the new lower bound. A new one takes the element type's default,
    /// and those there's no room for are returned, for the caller to release. The new storage is built before the old is
    /// let go, so an array too big to hold is 7 and is left as it was (measured).
    /// </summary>
    public List<Vb6Value> Preserve(int lowerBound, int upperBound)
    {
        var last = bounds.Count - 1;
        long length = (long)upperBound - lowerBound + 1;
        var elements = length;
        for (var d = 0; d < last; d++)
            elements *= (long)bounds[d].ubound - bounds[d].lbound + 1;
        if (elements > Array.MaxLength)
            throw new VBRunTimeException(VBStandardError.OutOfMemory);
        // #7047: the new storage is built before the old is let go, so the limits apply here too.
        EnsureAllocatable(elementType ?? Vb6Value.ValueType.EmptyVariant, elementDefault, elements);
        var dropped = new List<(long At, Vb6Value Value)>();
        object[] resized;
        try
        {
            resized = PreserveLevel(array, 0, last, (int)length, dropped, 0, 1);
        }
        catch (OutOfMemoryException)
        {
            throw new VBRunTimeException(VBStandardError.OutOfMemory);
        }
        array = resized;
        bounds[last] = (lowerBound, upperBound);
        // In the order they were held in, the first subscript turning fastest, as Erase ends them (measured).
        dropped.Sort((a, b) => a.At.CompareTo(b.At));
        return dropped.ConvertAll(element => element.Value);
    }

    private object[] PreserveLevel(object[] level, int dimension, int last, int length, List<(long At, Vb6Value Value)> dropped, long at, long stride)
    {
        if (dimension < last)
        {
            var copy = new object[level.Length];
            for (var i = 0; i < level.Length; i++)
                copy[i] = PreserveLevel((object[])level[i], dimension + 1, last, length, dropped, at + i * stride, stride * level.Length);
            return copy;
        }
        var leaf = new object[length];
        var keep = Math.Min(length, level.Length);
        Array.Copy(level, leaf, keep);
        for (var i = keep; i < length; i++)
            leaf[i] = NewElement();
        for (var i = keep; i < level.Length; i++)
            dropped.Add((at + i * stride, (Vb6Value)level[i]));
        return leaf;
    }

    /// <summary>Erase of a DYNAMIC array: free it → undimensioned. Subsequent LBound/UBound/element access raise
    /// Err 9 (oracle-verified) and it can be ReDim'd again. In-place, so the holding slot sees the change.</summary>
    public void Free()
    {
        bounds.Clear();
        array = [];
    }

    /// <summary>
    /// Erase of a fixed array, which keeps its bounds. Every element goes to its default in place: a record keeps its identity, since a
    /// ByRef parameter or a With may be on it, and reads as a new one (measured, #7944).
    /// </summary>
    /// <param name="released">What the elements held, for the caller to release.</param>
    internal void ResetElements(ICollection<Vb6Value>? released)
    {
        // VB6 lets go of the elements with the first subscript going fastest, as For Each goes (measured).
        if (released is not null && bounds.Count > 1)
        {
            foreach (var held in EnumerateElements())
                if (held.Value is VbUdt record && NewElement().Value is VbUdt empty)
                    record.Reset(empty, released);
                else
                    released.Add(held);
            released = null;
        }
        ResetLevel(array, released);
    }

    private Vb6Value NewElement() => elementDefault?.Invoke()
        ?? (elementType is { } type ? new Vb6Value(type) : Vb6Value.Variant);

    private void ResetLevel(object[] level, ICollection<Vb6Value>? released)
    {
        for (int i = 0; i < level.Length; i++)
            if (level[i] is object[] inner)
                ResetLevel(inner, released);
            else
            {
                var held = (Vb6Value)level[i];
                var fresh = NewElement();
                if (held.Value is VbUdt record && fresh.Value is VbUdt empty)
                {
                    record.Reset(empty, released);
                    continue;
                }
                released?.Add(held);
                level[i] = fresh;
            }
    }

    private object[] CreateArray(int dimension, ref Vb6Value? sample)
    {
        // An inverted/negative range (Dim a(-2), a(2 To 0), ReDim a(5 To 1)) gives a negative element count. VB6
        // raises a trappable Subscript-out-of-range (Err 9); `new object[-1]` would throw an UNCATCHABLE
        // OverflowException. An empty array — bounds (0,-1), size 0 — is valid (used by Split/Filter/Array).
        long size = (long)bounds[dimension].ubound - bounds[dimension].lbound + 1;
        if (size < 0)
            throw new VBRunTimeException(VBStandardError.SubscriptOutOfRange);
        var arr = new object[(int)size];
        if (dimension == bounds.Count - 1)
        {
            int start = 0;
            // Reuse the sample so nested Type arrays don't construct the same default twice at each level.
            if (arr.Length > 0 && sample is { } first)
            {
                arr[0] = first;
                sample = null;
                start = 1;
            }
            for (int i = start; i < arr.Length; ++i)
                arr[i] = NewElement();
        }
        else
        {
            for (int i = 0; i < arr.Length; ++i)
                arr[i] = CreateArray(dimension + 1, ref sample);
        }

        return arr;
    }

    public Vb6Value GetValue(IReadOnlyList<int> index)
    {
        if (index.Count != bounds.Count)
            throw new VBRunTimeException(VBStandardError.SubscriptOutOfRange);   // undimensioned/wrong-dim → Err 9 (oracle), trappable
        if (Alias(index) is { } alias)
            return alias.Read().ViewedAs(DeclaredClass);
        object arr = array;
        for (var index1 = 0; index1 < index.Count; index1++)
        {
            var i = index[index1];
            arr = ((object[])arr)[i - bounds[index1].lbound];
        }

        return ((Vb6Value)arr).ViewedAs(DeclaredClass);
    }

    // Expression reads make an untouched element (#4150). Stores, enumeration and inspection use GetValue.
    internal Vb6Value ReadValue(IReadOnlyList<int> index)
    {
        var value = GetValue(index);
        if (value.Value is null && AutoNew is { } autoNew)
            throw new AutoInstanceNeeded(this, index.ToArray(), autoNew);
        return value;
    }

    public void SetValue(IReadOnlyList<int> index, Vb6Value val)
    {
        if (index.Count != bounds.Count)
            throw new VBRunTimeException(VBStandardError.SubscriptOutOfRange);   // undimensioned/wrong-dim → Err 9 (oracle), trappable
        // The argument converts, as a store into it does.
        if (Alias(index) is { } alias)
        {
            alias.Write(val);
            return;
        }
        object arr = array;
        for (var index1 = 0; index1 < index.Count - 1; index1++)
        {
            var i = index[index1];
            arr = ((object[])arr)[i - bounds[index1].lbound];
        }

        // Coerce to the DECLARED element type, the same way a declared scalar variable does — `Dim a(1 To 3)
        // As Long : a(1) = 5` holds a Long, and `a(2) * 3` widens like a Long rather than overflowing an
        // Integer (measured). elementType is null for `Dim a()` and for Array()/Split() results, which are
        // Variant arrays and take the value unchanged.
        if (elementType is { } et && VbNumeric.IsDeclarableScalar(et))
            val = VbNumeric.CoerceOnDeclaredStore(val, et, null);
        // An element that is itself an array, one of whose elements a call holds, can't be replaced until it returns
        // (measured, #8197).
        else if (((object[])arr)[index[^1] - bounds[^1].lbound] is Vb6Value { Value: VBArray { ByRefLockCount: > 0 } })
            throw new VBRunTimeException(VBStandardError.ThisArrayIsFixedOrTemporarilyLocked);

        if (FixedStringWidth is { } width)
            val = FixedLengthString.Store(val, width);
        // #4925: Type array fields retain the declared object constraint at Set.
        if (DeclaredClass is { } declared && val.Value is not null
            && !(val.Value is VbObject incoming && VbInterface.IsAssignableTo(incoming, declared))
            && (declared.Equals("Control", StringComparison.OrdinalIgnoreCase)
                && val.Value is not Avalonia.Controls.Control
                || (declared.Equals("StdFont", StringComparison.OrdinalIgnoreCase)
                    || declared.Equals("stdole.StdFont", StringComparison.OrdinalIgnoreCase))
                    && val.Value is not AvaloniaInterop.ControlFont
                || ControlObjectType.IsIntrinsic(declared) && val.Value is AvaloniaInterop.ControlFont))
            throw new VBRunTimeException(VBStandardError.TypeMismatch);
        ModuleExecutionContext.CheckObjectStore(val, DeclaredClass, builtinUdtField: IsFormField);

        ((object[])arr)[index[^1] - bounds[^1].lbound] = val.KeptAs(DeclaredClass);
    }

    // A subscript out of range falls through to the ordinary path, which raises 9 as it does for any array.
    internal IByRefTarget? Alias(IReadOnlyList<int> index) =>
        aliases is not null && (uint)(index[0] - bounds[0].lbound) < (uint)aliases.Length ? aliases[index[0] - bounds[0].lbound] : null;

    /// <summary>The number of dimensions (0 for an undimensioned array). Used by the debugger's Locals inspector
    /// to label array elements by their real subscripts.</summary>
    public int Rank => bounds.Count;

    /// <summary>Like <see cref="EnumerateElements"/> but yields each element's SUBSCRIPT TUPLE alongside its value,
    /// in the same column-major (first-subscript-fastest) order. Each yielded index array is a fresh copy (safe to
    /// retain). Yields nothing for an undimensioned array. Debugger-inspector use only.</summary>
    public IEnumerable<(int[] index, Vb6Value value)> EnumerateIndexed()
    {
        int n = bounds.Count;
        if (n == 0)
            yield break;

        var idx = new int[n];
        for (int i = 0; i < n; i++)
        {
            if (bounds[i].ubound < bounds[i].lbound)
                yield break;   // an empty dimension (UBound < LBound, e.g. Split("")) => no elements
            idx[i] = bounds[i].lbound;
        }

        while (true)
        {
            yield return ((int[])idx.Clone(), GetValue(idx));
            int d = 0;
            while (d < n)
            {
                idx[d]++;
                if (idx[d] <= bounds[d].ubound)
                    break;
                idx[d] = bounds[d].lbound;   // carry into the next (slower) dimension
                d++;
            }
            if (d == n)
                yield break;
        }
    }

    public int LowerBound(int dimension = 1)
    {
        return bounds[dimension - 1].lbound;
    }

    public int UpperBound(int dimension = 1)
    {
        return bounds[dimension - 1].ubound;
    }

    public int Length(int dimension = 1)
    {
        return UpperBound(dimension) - LowerBound(dimension) + 1;
    }

    /// <summary>Enumerates every element in VB6 <c>For Each</c> order — the FIRST subscript varies FASTEST
    /// (column-major), verified against vb6.exe: a <c>(1..2, 1..3)</c> array yields (1,1),(2,1),(1,2),(2,2),
    /// (1,3),(2,3). Yields nothing for an undimensioned array.</summary>
    public IEnumerable<Vb6Value> EnumerateElements()
    {
        int n = bounds.Count;
        if (n == 0)
            yield break;

        var idx = new int[n];
        for (int i = 0; i < n; i++)
        {
            if (bounds[i].ubound < bounds[i].lbound)
                yield break;   // an empty dimension (UBound < LBound, e.g. Split("")) => For Each iterates zero times
            idx[i] = bounds[i].lbound;
        }

        while (true)
        {
            yield return GetValue(idx);
            if (bounds.Count != n)
                yield break;                 // a Class_Terminate erased the array its object is going from
            int d = 0;
            while (d < n)
            {
                idx[d]++;
                if (idx[d] <= bounds[d].ubound)
                    break;
                idx[d] = bounds[d].lbound;   // carry into the next (slower) dimension
                d++;
            }
            if (d == n)
                yield break;                 // overflowed the slowest dimension
        }
    }
}
