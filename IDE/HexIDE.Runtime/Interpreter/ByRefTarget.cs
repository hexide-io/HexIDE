namespace HexIDE.Runtime.Interpreter;

/// <summary>
/// What a ByRef parameter stands for when its argument is not a variable: a UDT field (#1451) or an array element (#1455).
/// VB6 passes either by reference, so the parameter's slot reads and writes it for as long as the call runs
/// (<see cref="ExecutionState.AllocRef"/>).
/// </summary>
public interface IByRefTarget
{
    /// <summary>The scalar type the target is declared as, or null for a Variant, a Type or an object.</summary>
    Vb6Value.ValueType? DeclaredType { get; }

    /// <summary>Whether the target is a Variant.</summary>
    bool IsVariant { get; }

    int? FixedStringWidth => null;

    Vb6Value Read();

    void Write(Vb6Value value);

    /// <summary>When the call that passed the target starts.</summary>
    void Lock() { }

    /// <summary>When that call returns.</summary>
    void Unlock() { }
}

/// <summary>
/// One element of an array, as a ByRef argument passes it (#1455). Measured, native and p-code: `PL a(1)`, with `PL(x As
/// Long)` storing 9, leaves 9, and a Variant array's element takes a String. The subscripts are evaluated once, at the call:
/// `PLI al(gi)` writes al(1) although the procedure sets gi to 2 first. A store into the array itself shows through the
/// parameter at once. The array is locked while the call runs: ReDim, ReDim Preserve, Erase, `d = e`, and `v = 5` for a
/// Variant holding the array, each raise 10, "This array is fixed or temporarily locked", and after the call ReDim works.
/// </summary>
public sealed record ArrayElementRef(VBArray Array, IReadOnlyList<int> Index, bool HeldAsVariant) : IByRefTarget
{
    /// <summary>The arrays on the way to <c>a(1)(0)</c>'s own, which the call locks too (measured, #8197).</summary>
    internal IReadOnlyList<VBArray> Through { get; init; } = [];

    // As the element reads (ExpressionExecutor.ElementAsRead, #987): a Variant's in a Variant array or in one reached through
    // a Variant, typed in a declared scalar array, and otherwise as it was stored.
    public Vb6Value.ValueType? DeclaredType =>
        !HeldAsVariant && Array.ElementType is { } type && type != Vb6Value.ValueType.EmptyVariant && VbNumeric.IsDeclarableScalar(type)
            ? type
            : null;

    public int? FixedStringWidth => Array.FixedStringWidth;

    public bool IsVariant => HeldAsVariant || Array.ElementType is not { } type || type == Vb6Value.ValueType.EmptyVariant;

    public Vb6Value Read() => Array.GetValue(Index);

    public void Write(Vb6Value value) => Array.SetValue(Index, value);

    public void Lock() => ByRefArrayLocks.Change(Through, 1, Array);

    public void Unlock() => ByRefArrayLocks.Change(Through, -1, Array);
}

/// <summary>
/// The arrays that a call or a With holds an element of, or something in one. ReDim, ReDim Preserve, Erase and an assignment to one of
/// them raise 10. A fixed one can still be erased, which clears it in place (measured, #7944).
/// </summary>
internal static class ByRefArrayLocks
{
    internal static void Change(IReadOnlyList<VBArray> through, int calls, VBArray? elementArray = null)
    {
        if (elementArray is not null)
            Change(elementArray, calls);
        foreach (var array in through)
            Change(array, calls);
    }

    private static void Change(VBArray array, int calls)
    {
        array.LockCount += calls;
        array.ByRefLockCount += calls;
    }
}

/// <summary>
/// A slot, as one element of a ParamArray stands for it (#2462): the caller's variable, a slot standing for a field or an
/// element (<see cref="ExecutionState.AllocRef"/>), or the call's own copy of any other argument. A store converts as a store
/// into the variable does. Measured, native and p-code: `a(0) = 5.7` through an Integer's element leaves it 6, still an
/// Integer, `a(0) = "abc"` raises 13 and leaves it as it was, and a Variant's takes the String.
/// </summary>
public sealed record SlotRef(ExecutionState State, int Location) : IByRefTarget
{
    public Vb6Value.ValueType? DeclaredType => State.DeclaredTypeOf(Location);

    public bool IsVariant => DeclaredType is null;

    public int? FixedStringWidth => State.FixedStringWidthOf(Location);

    public Vb6Value Read() => State[Location];

    public void Write(Vb6Value value)
    {
        if (State.DeclaredTypeOf(Location) is { } declared)
            value = VbNumeric.CoerceOnDeclaredStore(value, declared, null);
        if (FixedStringWidth is { } width)
            value = FixedLengthString.Store(value, width);
        ModuleExecutionContext.CheckObjectStore(value, State.DeclaredClassOf(Location));
        if (State.IsDeclaredArray(Location) && State[Location].Value is VBArray held)
            CheckSharedArray(held, value);
        State[Location] = value;
    }

    // `p(0) = x` with a caller's array in p(0) does what `x = ...` does through a Variant parameter (measured, #9014): another array of its type goes
    // in, anything else is 458, and an object, which only a Set brings here, 13. VB6 clears one with fixed bounds; it's 13 here, and keeps its values.
    private void CheckSharedArray(VBArray held, Vb6Value value)
    {
        if (value.Type == Vb6Value.ValueType.Object)
            throw new VBRunTimeException(VBStandardError.TypeMismatch);
        if (value.Value is not VBArray given || given.ElementType != held.ElementType)
            throw new VBRunTimeException(VBStandardError.VariableUsesATypeNotSupportedInVisualBasic);
        if (State.IsFixedArray(Location))
            throw new VBRunTimeException(VBStandardError.TypeMismatch);
        given.DeclaredClass = held.DeclaredClass;
        given.DeclaredControlView = held.DeclaredControlView;
    }
}
