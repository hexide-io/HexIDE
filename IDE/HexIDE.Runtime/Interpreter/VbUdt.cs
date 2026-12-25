using System;
using System.Collections.Generic;
using Antlr4.Runtime;

namespace HexIDE.Runtime.Interpreter;

/// <summary>One field of a user-defined <c>Type</c>. A scalar field carries a <see cref="Vb6Value.ValueType"/>;
/// a nested-UDT field carries the referenced type's name (resolved from the declaring module at
/// instantiation). Array fields carry their bounds and String fields their declared width.</summary>
public sealed record UdtField(string Name, Vb6Value.ValueType? ScalarType, string? UdtTypeName, string? AutoNewClass = null,
    bool IsArray = false, IReadOnlyList<(int, int)>? Bounds = null, VB6Parser.FieldLengthContext? FixedLength = null)
{
    internal VB6Parser.SubscriptsContext? BoundSyntax { get; init; }
    internal IReadOnlyList<(int, int)>? ResolvedBounds { get; set; }
}

/// <summary>A user-defined <c>Type … End Type</c> definition, owned by the module that declares it.
///
/// <para>
/// A UDT's type identity is MODULE-scoped — measured. Two modules may each declare a <c>Public Type Point</c>
/// and they are two unrelated types; <c>Module2.Point</c> names one of them specifically, and a Private one is
/// invisible from anywhere else. (An Enum is different: its identity is PROJECT-scoped, so two modules may not
/// both export one and <c>Module2.MyEnum</c> is not a type name at all. See docs/vb6-fidelity-oracle/module-scope-for-types-and-enums.md.)
/// </para>
/// </summary>
public sealed class UdtTypeDef
{
    public string Name { get; }
    public IReadOnlyList<UdtField> Fields { get; }
    internal ModuleInfo DeclaringModule { get; set; } = null!;

    /// <summary>Declared <c>Private</c>, so invisible outside its declaring module — even when qualified.</summary>
    public bool IsPrivate { get; }

    // The fields that may hold a record or an array, which a store into the whole record copies into rather than replaces (#8031).
    internal IReadOnlyList<string> StorageFields { get; }

    public UdtTypeDef(string name, IReadOnlyList<UdtField> fields, bool isPrivate = false)
    {
        Name = name;
        Fields = fields;
        IsPrivate = isPrivate;
        var storage = new List<string>();
        foreach (var field in fields)
            if (field.IsArray || field.UdtTypeName is not null)
                storage.Add(field.Name);
        StorageFields = storage;
    }
}

/// <summary>
/// A UDT <em>instance</em> — a mutable, case-insensitive field bag. UDTs are VALUE types in VB6: the interpreter
/// deep-copies a <see cref="VbUdt"/> at every value-assignment boundary (Let, ByVal param, whole-UDT field
/// write) via <see cref="DeepClone"/>, so <c>b = a</c> then mutating <c>b.Field</c> never touches <c>a</c>.
/// Field <em>writes</em> (and nested <c>e.Address.City = x</c>) mutate the bag in place — safe because
/// copy-on-assign guarantees each variable owns its own bag.
/// </summary>
public sealed class VbUdt
{
    public string TypeName { get; }
    internal UdtTypeDef? Definition { get; init; }

    // LSet also copies padding; field stores overwrite their bytes when the layout is next written.
    internal byte[]? LsetBytes { get; set; }
    private Dictionary<string, Vb6Value> fields;

    // How a read of each field reads (#987, measured): a field declared with a scalar type is typed (`u.n * 7000` with
    // `n As Integer` holding 5 is 6), and a Variant field a Variant's (`u.x * 7000` is 35000), whatever was stored in it.
    // A nested Type or anything else is in neither and reads as it was stored. A typed field's declared type is also what a
    // store into it converts into (#221).
    private readonly IReadOnlyDictionary<string, Vb6Value.ValueType> typedFields;
    private readonly IReadOnlySet<string> variantFields;
    private readonly IReadOnlyDictionary<string, int> fixedStringWidths;

    private readonly IReadOnlyDictionary<string, AutoNew> autoNewFields;
    private readonly IReadOnlyDictionary<string, string> objectFields;

    internal IReadOnlySet<string>? BuiltinObjectFields { get; init; }
    internal IReadOnlyDictionary<string, VB6InBoxTypes.InBoxType>? ScalarAliasFields { get; init; }
    internal bool IsPrivate { get; init; }

    public VbUdt(string typeName, Dictionary<string, Vb6Value> fields)
        : this(typeName, fields, new Dictionary<string, Vb6Value.ValueType>(), new HashSet<string>())
    {
    }

    public VbUdt(string typeName, Dictionary<string, Vb6Value> fields, IReadOnlyDictionary<string, Vb6Value.ValueType> typedFields,
        IReadOnlySet<string> variantFields, IReadOnlyDictionary<string, AutoNew>? autoNewFields = null,
        IReadOnlyDictionary<string, string>? objectFields = null, IReadOnlyDictionary<string, int>? fixedStringWidths = null)
    {
        this.fixedStringWidths = fixedStringWidths ?? new Dictionary<string, int>();
        this.autoNewFields = autoNewFields ?? new Dictionary<string, AutoNew>();
        this.objectFields = objectFields ?? new Dictionary<string, string>();
        this.typedFields = typedFields;
        this.variantFields = variantFields;
        TypeName = typeName;
        this.fields = fields;
    }

    internal bool TryInspect(string field, out Vb6Value value) => fields.TryGetValue(field, out value);

    public bool TryGet(string field, out Vb6Value value)
    {
        if (!fields.TryGetValue(field, out value))
            return false;
        if (value.Value is null && autoNewFields.TryGetValue(field, out var autoNew))
            throw new AutoInstanceNeeded(this, field, autoNew);
        value = typedFields.ContainsKey(field) ? value.AsFixedType()
            : variantFields.Contains(field) ? value.AsVariant()
            // An array field is still its declared array after `R.D = v`, whatever the Variant held (measured, #8045).
            : value is { HeldAsVariant: true, Type.IsArray: true } ? value.AsVariantSubtype()
            : value;
        if (objectFields.TryGetValue(field, out var declaredClass))
        {
            // A class-typed field reads early-bound even after Set from a Variant (#7539).
            if (declaredClass.Equals("Control", StringComparison.OrdinalIgnoreCase))
                value = value.ViewedFromSlot(declaredClass);
            else
            {
                // The three built-in classes of #3924 that aren't a control's: Form reads late, and a font or picture has its own types.
                var otherBuiltin = BuiltinObjectFields?.Contains(field) == true
                    && (declaredClass.Equals("Form", StringComparison.OrdinalIgnoreCase)
                        || declaredClass.Equals("StdFont", StringComparison.OrdinalIgnoreCase)
                        || declaredClass.Equals("StdPicture", StringComparison.OrdinalIgnoreCase));
                if (!otherBuiltin
                    && !declaredClass.Equals("Object", StringComparison.OrdinalIgnoreCase)
                    && !ExpressionExecutor.IsCollectionType(declaredClass))
                    value = value.AsVariantSubtype();
                value = value.ViewedAs(declaredClass);
            }
        }
        else if (autoNewFields.TryGetValue(field, out autoNew))
            value = value.AsVariantSubtype().ViewedAs(autoNew.ClassName);
        return true;
    }

    /// <summary>Enumerate the fields (name → value) in declaration order — the dictionary preserves the
    /// typedef's insertion order (fields are never removed). Read-only; used by the debugger's Locals inspector.</summary>
    public IEnumerable<KeyValuePair<string, Vb6Value>> EnumerateFields() => fields;

    /// <summary>
    /// Store into a field, converted into its declared type as a store into a variable of that type is (measured, #221:
    /// `u.l = 5` with `l As Long` is a Long, `u.dt = "1/2/2003"` a Date, `u.s = 5` the String "5", and `u.i = 40000` with
    /// `i As Integer` is 6). A value that will not convert raises before the store, so the field keeps what it held.
    /// </summary>
    public bool TrySet(string field, Vb6Value value, ParserRuleContext? ctx = null)
    {
        if (!fields.TryGetValue(field, out var held)) return false;
        // A Variant field holding an array one of whose elements a call holds: 10, as for a variable (measured, #8197).
        if (held.Value is VBArray { ByRefLockCount: > 0 } && IsVariantField(field))
            throw new VBRunTimeException(ctx, VBStandardError.ThisArrayIsFixedOrTemporarilyLocked);
        if (typedFields.TryGetValue(field, out var declared))
            value = VbNumeric.CoerceOnStore(value, declared, ctx);
        if (FixedStringWidthOf(field) is { } width)
            value = FixedLengthString.Store(value, width, ctx);
        if (objectFields.TryGetValue(field, out var declaredClass))
            ModuleExecutionContext.CheckObjectStore(value, declaredClass.Equals("Object", StringComparison.OrdinalIgnoreCase) ? null : declaredClass, ctx, builtinUdtField: BuiltinObjectFields?.Contains(field) == true);
        fields[field] = value;
        return true;
    }

    /// <summary>Whether a Variant field holds an array that a running call has an element of, which keeps the record as it is. So does one
    /// of a record inside it, an array's elements included, fixed or dynamic (measured, #8031).</summary>
    internal bool HoldsLockedVariantArray =>
        variantFields.Any(name => fields[name].Value is VBArray { ByRefLockCount: > 0 })
        || Definition is not null && Definition.StorageFields.Any(name => fields[name].Value is VbUdt { HoldsLockedVariantArray: true }
            || !variantFields.Contains(name) && fields[name].Value is VBArray { HoldsLockedRecord: true });

    /// <summary>Whether the Type has a field of this name.</summary>
    public bool Has(string field) => fields.ContainsKey(field);

    /// <summary>The scalar type a field is declared as, or null for a Variant, a nested Type or an object field.</summary>
    public Vb6Value.ValueType? DeclaredTypeOf(string field) =>
        typedFields.TryGetValue(field, out var declared) ? declared : null;

    internal string? DeclaredObjectClassOf(string field) => objectFields.GetValueOrDefault(field)
        ?? (autoNewFields.TryGetValue(field, out var autoNew) ? autoNew.ClassName : null);

    /// <summary>Whether a field is declared As Variant, or with no As clause.</summary>
    public bool IsVariantField(string field) => variantFields.Contains(field);

    internal int? FixedStringWidthOf(string field) => fixedStringWidths.TryGetValue(field, out var width) ? width : null;

    internal bool HasLongLongFields => typedFields.Values.Any(type => type == Vb6Value.ValueType.LongLong)
        || fields.Values.Any(value => value.Value is VbUdt nested && nested.HasLongLongFields);

    internal void RefuseUnmeasuredLongLongLayout()
    {
        if (HasLongLongFields)
            throw new NotImplementedException("The layout of a Type containing LongLong is unmeasured (#1548)");
    }

    // Len counts declared field sizes without padding, independent of their contents (#4924, measured native and
    // p-code: docs/vb6-fidelity-oracle/what-len-counts-in-a-user-defined-type.md). A Variant field is 16 whatever it
    // holds, an array included, so it is tested before the array field it may hold; a dynamic array is 4 whatever its
    // element type, Byte, Double, Variant or a Type, allocated or not (measured).
    internal long FixedRecordLength()
    {
        long size = 0;
        foreach (var (name, value) in fields)
        {
            var isAlias = ScalarAliasFields?.ContainsKey(name) == true;
            if (IsVariantField(name)) size += 16;
            else if (value.Value is VBArray array)
            {
                if (array.IsDynamic) size += 4;
                else
                    foreach (var element in array.EnumerateElements())
                        size += isAlias ? 4 : FieldLength(element, array.ElementType, array.FixedStringWidth);
            }
            else if (isAlias || IsObjectField(name) || autoNewFields.ContainsKey(name)) size += 4;
            else size += FieldLength(value, DeclaredTypeOf(name), FixedStringWidthOf(name));
        }
        return size;
    }

    // #4925 measured LenB for records with a fixed array and scalar of the same stdole alias.
    // Their elements have the same in-memory width, so there is no padding between fields.
    internal long? ScalarAliasByteLength()
    {
        if (ScalarAliasFields is not { Count: > 0 } aliases || aliases.Count != fields.Count)
            return null;
        var alias = aliases.Values.First();
        if (aliases.Values.Any(field => field != alias))
            return null;
        long count = 0;
        foreach (var value in fields.Values)
        {
            if (value.Value is VBArray { IsDynamic: true })
                return null;
            count += value.Value is VBArray array ? array.EnumerateElements().LongCount() : 1;
        }
        return count * FieldLength(default, alias.Scalar, null);
    }

    private static long FieldLength(Vb6Value value, Vb6Value.ValueType? declared, int? fixedWidth)
    {
        if (fixedWidth is { } width) return width;
        if (value.Value is VbUdt nested) return nested.FixedRecordLength();
        var type = declared ?? Vb6Value.ValueType.EmptyVariant;
        if (type == Vb6Value.ValueType.Byte) return 1;
        if (type == Vb6Value.ValueType.Integer || type == Vb6Value.ValueType.Boolean) return 2;
        if (type == Vb6Value.ValueType.Long || type == Vb6Value.ValueType.Single
            || type == Vb6Value.ValueType.String || type == Vb6Value.ValueType.Object) return 4;
        if (type == Vb6Value.ValueType.Double || type == Vb6Value.ValueType.Currency || type == Vb6Value.ValueType.Date) return 8;
        if (type == Vb6Value.ValueType.LongLong)
            throw new NotImplementedException("The layout of a Type containing LongLong is unmeasured (#1548)");
        return 16; // Variant, whatever it holds.
    }

    internal bool IsObjectField(string field) => objectFields.ContainsKey(field);

    private static Vb6Value CloneValue(Vb6Value value) => value.Value switch
    {
        VbUdt nested => Vb6Value.NewUdt(nested.DeepClone()),
        VBArray array => CloneArray(value, array),
        _ => value,
    };

    private static Vb6Value CloneArray(Vb6Value value, VBArray array)
    {
        var copy = array.CopyForLet(CloneValue);
        copy.AutoNew = array.AutoNew;
        copy.IsDynamic = array.IsDynamic;
        return value.WithArray(copy);
    }

    /// <summary>Whether a record can be stored over this one: they're of one Type.</summary>
    internal bool TakesFrom(VbUdt other) => Definition is not null && ReferenceEquals(Definition, other.Definition);

    /// <summary>
    /// Takes the contents of <paramref name="other"/>, a copy that nothing else holds, and leaves it this record's. VB6 copies a record into
    /// the storage that's there. So this stays the record it was, and so does each record and fixed array in it: a With or a ByRef parameter
    /// goes on standing for its part. A dynamic array in it is another array from then on (measured, #8031).
    /// </summary>
    internal void Exchange(VbUdt other)
    {
        (fields, other.fields) = (other.fields, fields);
        (LsetBytes, other.LsetBytes) = (other.LsetBytes, LsetBytes);
        foreach (var name in Definition!.StorageFields)
        {
            var (incoming, held) = (fields[name], other.fields[name]);
            if (held.Value is VbUdt record && incoming.Value is VbUdt from && record.TakesFrom(from))
                record.Exchange(from);
            else if (!variantFields.Contains(name) && held.Value is VBArray { IsDynamic: false } array
                && incoming.Value is VBArray { IsDynamic: false } elements)
                array.Exchange(elements);
            else
                continue;
            (fields[name], other.fields[name]) = (held, incoming);
        }
    }

    /// <summary>A deep, independent copy, including nested records and array fields. Fixed array fields keep
    /// their fixedness; scalar fields copy by value and object fields keep their references.</summary>
    public VbUdt DeepClone()
    {
        var copy = new Dictionary<string, Vb6Value>(fields.Comparer);
        foreach (var (name, value) in fields)
            copy[name] = CloneValue(value);
        return new VbUdt(TypeName, copy, typedFields, variantFields, autoNewFields, objectFields, fixedStringWidths)
        {
            Definition = Definition,
            LsetBytes = LsetBytes is null ? null : (byte[])LsetBytes.Clone(),
            BuiltinObjectFields = BuiltinObjectFields,
            ScalarAliasFields = ScalarAliasFields,
            IsPrivate = IsPrivate,
        };
    }
}

/// <summary>
/// One field of one Type instance, as a ByRef argument passes it (#1451): VB6 passes the field itself, so a store through the
/// parameter lands in the field at once and converts into the field's type, and the field reads back the new value while the
/// procedure is still running (measured: `PL u.l`, with `PL(x As Long)` storing `x = "9"`, leaves 9; a module's `g.l`
/// passed so reads 3 inside the procedure straight after `x = 3`; and a Variant parameter given a Long field stores 2 for
/// `x = 2.5`, and raises 13 for `x = "hello"`). The parameter reads as the field does: given `u.i As Integer` holding 5,
/// `x * 7000` is 6 in `PI(x As Integer)` and 35000 in a Variant or untyped parameter.
/// </summary>
public sealed record UdtFieldRef(VbUdt Bag, string Name) : IByRefTarget
{
    /// <summary>The variable whose own record the field is part of, where that's known.</summary>
    internal SlotRef? PointerOwner { get; set; }

    // `R = S` copies into the record that's there (BasicInterpreter.StoreRecord). Where it can't, another instance goes into R's slot, so the
    // field is looked up in the record the variable holds now, and a parameter given R.X goes on being R.X (#7920).
    private VbUdt Held => PointerOwner?.Read().Value as VbUdt ?? Bag;

    /// <summary>The scalar type the field is declared as, or null for a Variant, a nested Type or an object field.</summary>
    public Vb6Value.ValueType? DeclaredType => Bag.DeclaredTypeOf(Name);

    /// <summary>Whether the field is a Variant.</summary>
    public bool IsVariant => Bag.IsVariantField(Name);

    public int? FixedStringWidth => Bag.FixedStringWidthOf(Name);

    public Vb6Value Read() => Held.TryGet(Name, out var value) ? value : Vb6Value.Variant;

    public void Write(Vb6Value value) => Held.TrySet(Name, value);
}
