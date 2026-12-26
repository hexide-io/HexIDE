## An array's name with empty parentheses: `Sort a()`, `UBound(a())`, `Erase a()` (2026-12-26, `/make`, native and p-code, SP6)

**The probe.** 587 programs: 35 uses of `a()`, on 17 kinds of array. Run on the Win10 guest on 2026-12-26 (hexide-vb6). Native code and p-code agree on every row.

**For anything declared as an array, `a()` is the array itself, everywhere.** That's a local, a fixed one, a module's, `Module1.a()`, a Type's field `t.A()`, and arrays of String, Variant and objects. All of these work as they do without the parentheses:

- `UBound(a())`, `LBound(a(), 1)`, `For i = 0 To UBound(a())`, `ReDim Preserve a(UBound(a()) + 1)`
- **`For Each q In a()`**
- **`Erase a()`:** a dynamic array has no elements afterwards, a fixed one's are 0 again
- `x = a()`, `b = a()` into a dynamic array of the same type, `k.V = a()`, `c.Add a()`, `Array(a())`
- `IsArray(a())`, `TypeName(a())`, `VarType(a())`, `Join(a(), ",")`, `Filter(a(), "a")`
- `a()(0)`, the element
- **as an argument, `Sort a()` and `Call Sort(a())`, it's the array and not a copy:** what the procedure changes is changed in the caller's, with a parameter `x() As Long`, `x` and `x As Variant`, early and late bound. `Sort (a())` hands over a copy.

**For a Variant that holds an array, `v()` is an index without subscripts, and that's error 9:** `UBound(v())`, `IsArray(v())`, `v()(0)`, `Join(v(), ",")`, and as an argument. Without the parentheses all of them work. (discriminating: `UBound(a())` is 2 for `a() As Long` and 9 for a Variant holding the same array)

**For a Function, a method or a class's Public Variant, `f()` is the call.** Its result can go wherever `a()` can, and what the procedure changes is lost. `f(0)` hands the Function an argument, so it doesn't compile when it takes none: "Wrong number of arguments or invalid property assignment". `f()(0)` is the element.

**The compiler refuses:**

| | |
|---|---|
| `Foo a()` where the parameter is an array of another type, or `a` a Variant | Type mismatch: array or user-defined type expected |
| `b = a()` with `b() As Long` and `a() As String` | Can't assign to array |
| `x = a()`, `Foo a()` with a Variant parameter, for an array of a module's Type | Only user-defined types defined in public object modules can be coerced … |

**HexIDE** at `bcfab6669` has 403 of the 487 rows that run. What it gets wrong is in [#NUMBER](https://github.com/hexide-io/HexIDE/issues/NUMBER).
