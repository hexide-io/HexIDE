## Object array fields in a Type (2026-11-18, #4596, SP6)

**The question.** A `Type` may hold an array whose elements are objects: `o(1 To 2) As Object`, `c() As Collection`,
`k(1 To 2) As Class1`. What does each element start as, what may be `Set` into it, what do `Erase` and copying the Type
do, and when do its objects terminate?

**The probe.** One project per row, each a `Sub Main` in `Module1` that writes its results to a file, under
`On Error Resume Next`. The rows from TO5 on share one Type, `k(1 To 2) As Class1`, `o(1 To 2) As Object` and
`c() As Collection`. `Class1` holds `Public V As Long`, and its `Class_Terminate` writes `term` and its `V` to the same
file, so the file shows when each instance ends. Every project was built with `VB6.EXE /make` as native code and as
p-code, on the Win10 guest. **Native and p-code agreed on every row.**

| Row | Statements, on `Dim x As T` | Result |
|---|---|---|
| TO1 | read `x.o(1) Is Nothing`; `Set x.o(1) = New Collection`; `x.o(1).Add 5` | True; then `Count` 1, `TypeName` Collection, no error |
| TO2 | `ReDim x.c(1)`; read `x.c(0) Is Nothing`; `Set x.c(1) = New Collection` | True; then `Count` 0, `UBound` 1 |
| TO3 | read `x.k(1) Is Nothing`; `Set x.k(1) = New Class1`; `x.k(1).V = 3` | True; then `V` 3, `TypeName` Class1 |
| TO4 | `Set x.o(1) = New Collection`; `y = x`; `y.o(1).Add 9`; `Set y.o(1) = Nothing` | `x.o(1).Count` 1, `y.o(1) Is Nothing` True |
| TO5 | `Set x.k(1) = New Collection` | **error 13**, and `x.k(1)` stays Nothing |
| TO9 | `Dim o As Object: Set o = New Collection`, then `Set x.k(1) = o` | error 13, and `x.k(1)` stays Nothing |
| TO6 | `Set x.k(1) = New Class1` with `V` 1, `Set x.o(2) = New Collection`, then `Erase x.k`, `Erase x.o` | `term 1` at the `Erase`; both elements Nothing after; `UBound(x.k)` still 2 |
| TO7 | `ReDim x.c(2)`, `Set x.c(0) = New Collection`, `Erase x.c`, then `UBound(x.c)` | error 9 |
| TO8 | see below | see below |

**TO8, when the objects end.** `Sub Inner` declares a local `Dim x As T`, sets `x.k(1)` to a new `Class1` with `V` 1,
writes `leaving Inner` and returns. Then `Main` sets `y.k(2)` to a new `Class1` with `V` 2, copies `z = y`, and clears
first `y.k(2)` and then `z.k(2)`. The file read, in order:

```
leaving Inner
term 1
after Inner
y cleared
term 2
z cleared
```

**What it shows:**
- **Each element is an object variable of the declared type.** It starts as Nothing, takes `Set`, and refuses an object
  of another class with error 13, whether the object came from `New` or through an `Object` variable.
- **Copying the Type copies the array and shares the objects,** as copying object variables does. In TO4 the copy's
  `Add` shows through the original, but clearing the copy's element leaves the original's.
- **`Erase` on a fixed-size object array sets each element to Nothing and keeps the bounds.** On a dynamic one it frees
  the array, so `UBound` is error 9.
- **An object terminates when its last reference goes:** as the local Type goes out of scope at `End Sub`, at `Erase`,
  and when the last of two copies is cleared, not the first.

### Through a ByRef parameter, and which arrays a field takes (2026-12-24, #7697, `/make`, native and p-code, SP6)

**The probe.** `Sub Fill(ByRef a() As Collection, ByRef c() As Collection)` does `a = c`. `c()` has two elements: 0 is Nothing, and 1 holds a Collection with one item
(hexide-docs, on the Win10 guest).

| Passed as `a` | inside, after `a = c`: `a(0) Is Nothing` | after the call: `(0) Is Nothing` | `(1).Count` | `Set (0) = Nothing`, then `(0).Count` |
|---|---|---|---|---|
| a Type's field `a() As New Collection` | True | **False** | 1 | **0** |
| a local `l() As New Collection` | True | False | 1 | 0 |
| a plain local, or a plain field | True | True | 1 | error 91 |
| a fixed field `b(0)`, or a fixed local `f(0)` | `a = c` raises **13** | its bounds are unchanged | | |

`Sub Again(ByRef a() As Collection)` doing `ReDim a(2)` on an empty `As New` field: inside, `a(0) Is Nothing` is True. After it, `UBound` is 2, and reading `(0)` makes one.

**So `As New` belongs to the name that reads the element,** and not to the array: the parameter `a()` isn't `As New`, and the field still is.

**Which arrays a field takes.** `u1.d` is `d() As C1`, `u1.o` is `o() As Object`, and `u1.n` is `n() As New C1`. `k1()` is `As C1`, `c2()` `As C2` and `ob()` `As Object`. Each was a
project of its own:

- **Copied:** `u1.d = k1()`, `u1.d = M.k1`, `u1.d = FnC1()`, `u1.o = ob()`.
- **Compile error "Can't assign to array":** `u1.d = c2`, `u1.d = c2()`, `u1.d = M.c2`, `u1.d = FnC2()`, `u1.o = c2`, `u1.d = ob`, `u1.n = c2()`, `u1.d = P1.M.c2`. The form of the source makes no difference, and `Object` is a type of its own here, both ways.

**A field `v As Variant`** takes a Collection array, then an Object array, then 5, with no error. `TypeName` is `Object()`, `Object()` and `Integer`.

### A project class named `Control` (2026-12-24, #7697, `/make`, native and p-code, SP6)

**The question.** `Control` is also a type of VB's. In a project `PQ` with a class of that name, what does a bare `As Control` mean? Its `V` is 5. `Class1` implements it, with a
`V` of its own, 22, and a `Control_V` of 11 (hexide-docs, on the Win10 guest).

| Declared | Statement | VB6 |
|---|---|---|
| `Dim s As New PQ.Control` | `s.V`; `Set s = New PQ.Control`; `Set s = e1`, another one, then `s Is e1` | 5; no error; True |
| `Dim s As Control` | `Set s = New PQ.Control`; `TypeName(s)`; `s.V` | no error; `Control`; 5 |
| `Dim s As PQ.Control`, or `As Control` | `Set s = New Class1`; `s.V` | no error; **11** |
| `Dim s As VB.Control` | `Set s = New PQ.Control` | 13 |
| a field `k() As Control`, or `q() As PQ.Control` | `= c`, `c() As PQ.Control` | copies |
| a field `z() As PQ.Class1` | `= c`, `c()` `As Class1` or `As PQ.Class1` | copies |
| a field `k() As Control` | `= c`, `c() As VB.Control` | compile error "Can't assign to array" |

**A bare `Control` is the project's class,** and `VB.Control` is VB's. `Implements Control` and `Implements PQ.Control` both build, and give the same answers.

### In HexIDE

At `86dcc6c50`, in `HexIDE.Runtime.Tests` probes, every row stops before its first statement. Allocating the Type
refuses: "Array field 'o' has an unsupported element type (#178)" (`BasicInterpreter.NewUdt`, #4596). A `Set` through
a Type field reached with arguments is refused separately, as "Set through this Type field is not implemented (#3924)".
