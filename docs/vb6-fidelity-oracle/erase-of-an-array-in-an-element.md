## Erase of an array that an element holds, and the order (2026-12-26, #9018, `/make`, native and p-code, SP6)

**The question.** `Erase w(1)`, with an array in a Variant array's element, and `Erase p(0)` in a ParamArray raised 424 in HexIDE. And in which order does `Erase a, b, c` go?

**The probe.** `w(0)` holds `Array(1)`, `w(1)` `Array(3, Array(4, 5))`, `t.H(1)`, `t.D(1)`, `th(1)` of another module `M2`, `k.V` and `c(1)` hold `Array(1, 2)`. `nu(1)` holds a `Long` array and `bx(1)` a 5. `k.G(1)` is a Property Get that gives an array
the object keeps, `k.A(1)` and `Fn(1)` are Functions. The project is `Eras`. After each statement `Err.Number` and one array are logged.

| Statement | Looked at | VB6 |
|---|---|---|
| `Erase w(1)(1)` | `w(1)(1)` | without bounds |
| `Erase w(1)(1)` | `w(1)` | `(0 To 1)` 3 |
| `Erase t.H(1)` | `t.H(1)` | without bounds |
| `Erase t.D(1)` | `t.D(1)` | without bounds |
| `Erase M2.th(1)` | `M2.th(1)` | without bounds |
| `Erase Eras.M2.th(1)` | `M2.th(1)` | without bounds |
| `Erase Eras.th(1)` | `M2.th(1)` | without bounds |
| `Erase th(1)` | `M2.th(1)` | without bounds |
| `Erase w(9)` | `w(1)` | error 9, `(0 To 1)` 3 |
| `Erase w(0), w(1)` | `w(1)` | without bounds |
| `Erase w(0), w(9), w(1)` | `w(1)` | error 9, without bounds |
| `Erase w(0), w(9), w(1)` | `w(0)` | error 9, `(0 To 0)` 1 |
| `Erase lo(1)` | `lo(1)` | without bounds, and the object in it has gone before the next statement |
| `Erase nu(1)` | `nu(1)` | without bounds |
| `Erase bx(1)` | `w(1)` | error 13, `(0 To 1)` 3 |
| `Erase c(1)` | `c(1)` | `(0 To 1)` 1, 2 |
| `Erase c.Item(1)` | `c(1)` | `(0 To 1)` 1, 2 |
| `Erase k.G(1)` | `k.G(1)` | `(0 To 1)` 1, 2 |
| `Erase k.V` | `k.V` | `(0 To 1)` 1, 2 |
| `Erase k.A(1)` | `w(1)` | `(0 To 1)` 3 |
| `Erase o.G(1)` | `k.G(1)` | `(0 To 1)` 1, 2 |
| `Erase Fn(1)` | `w(1)` | `(0 To 1)` 3 |
| `Erase Fn` | `w(1)` | `(0 To 1)` 3 |
| `Erase Array(1, 2)` | `w(1)` | `(0 To 1)` 3 |
| `With t: Erase .H(1): End With` | `t.H(1)` | without bounds |
| `With t: Erase .V: End With` | `t.V` | without bounds |
| `Erase (w(1))` | | **Compile error: "Syntax error"** |

**In a ParamArray,** `Sub S(ParamArray p())`, with `v`, `t.V` and `w(1)` holding `Array(3, 1, 2)`:

| In the procedure | The call | The caller's |
|---|---|---|
| `Erase p(0)` | `S v` | without bounds |
| `Erase p(0)` | `S t.V` | without bounds |
| `Erase p(0)` | `S w(1)` | without bounds |
| `Erase p(0)` | `S 5` | error 13 |
| `Erase p(0)` | `S k` | error 13 |
| `Erase p(0)` | `S e` | error 13 |
| `Erase p(0), p(1)` | `S v, v` | without bounds |
| `Erase p(0)(1)` | `S v` | error 13, `(0 To 2)` 3, 1, 2 |
| `Erase p(0)`, twice | `S v` | without bounds |
| `Erase p(0)`, `p(0) = Array(6)` | `S w(1)` | `(0 To 0)` 6 |

`k` is an object and `e` an Empty Variant. With a caller's own `Dim a() As Long`, `Erase p(0)` ended the VB6 program itself.

**An element of an array that isn't Variant** doesn't compile: `Erase n(1)`, `Erase s(1)` and `Erase oo(1)`, `As Long`, `As String` and `As Object`, are "Expected array". An element of a Variant array that holds none is 13, `Erase vn(1)`.

**So Erase takes any place that a Variant can be,** and what a call gives is a copy: nothing happens, without an error.

**A call that has an element of the held array** locks it: `Erase mw(1)`, inside a Sub that was given `mw(1)(0)`, is 10, and given `mw(1)` it's erased. Inside a `For Each` over `mw(1)` it's 10.

### From last to first

**The probe.** Arrays `As Object`, `a()`, `b()`, `c()`, `f(1)`, `g(1)`, a Type's `t.A()` and `t.B()`, a module's `ma()` and another module's `pa()`, Variant arrays `va()` and `vb()`, and arrays in `w(0)`, `w(1)` and `v`. Each object says its name when it goes. `Ix(n)` logs its number.

| Statement | What's logged |
|---|---|
| `Erase a, b` | b0, b1, a0, a1 |
| `Erase a, b, c` | c0, b0, b1, a0, a1 |
| `Erase f, a` | a0, a1, f0, f1 |
| `Erase a, f` | f0, f1, a0, a1 |
| `Erase f, g` | g0, f0, f1 |
| `Erase va, vb` | vb0, va0, va1 |
| `Erase t.A, t.B` | tB0, tA0 |
| `Erase t.A, a, w(1)` | w1, a0, a1, tA0 |
| `Erase w(1), w(0)` | w0, w1 |
| `Erase a, a` | a0, a1 |
| `Erase ma, a` | a0, a1, ma0 |
| `Erase M2.pa, a` | a0, a1, pa0 |
| `Erase a, f, w(0), va` | va0, va1, w0, f0, f1, a0, a1 |
| `Erase v, w(3), a` | a0, a1, then error 13 |
| `Erase a, v2, b` | b0, b1, then error 13 |
| `Erase w(Ix(0)), w(Ix(1))` | Ix1, w1, Ix0, w0 |
| `Erase w(Ix(0)), w(Ix(9)), w(Ix(1))` | Ix1, w1, Ix9, then error 9 |

**So the last one named goes first,** its index is worked out when its turn comes, and what's before the one that fails is left. Within an array the objects go first to last, as [before](redim-preserve.md#when-redim-redim-preserve-and-erase-let-go-of-an-arrays-objects-2026-12-22-make-native-and-p-code-sp6).

**The guess was first to last,** which HexIDE did.

### A Variant's array with empty parentheses

`v()` with a Variant that holds an array is an index with nothing in it: error 9, and nothing changes. The same for a module's `gv()`, `w(1)()`, `t.V()`, `u(1).V()`, `M2.pv()` and `M2.rec.V()`, in 144 statements:

| Statement, with any of these for `v` | VB6 |
|---|---|
| `Take v()` | error 9 |
| `Call Take(v())` | error 9 |
| `Grow v()` | error 9 |
| `Whole v()` | error 9 |
| `TakeL v()` | **Compile error: "Type mismatch: array or user-defined type expected"** |
| `TakeP v()` | error 9 |
| `TakeU v()` | error 9 |
| `x = TypeName(v())` | error 9 |
| `x = UBound(v())` | error 9 |
| `x = IsArray(v())` | error 9 |
| `x = v()` | error 9 |
| `Set x = v()` | error 9 |
| `v() = 5` | error 9 |
| `o.Take v()` | error 9 |
| `k.Take v()` | error 9 |
| `x = Join(v())` | error 9 |
| `For Each x In v(): Log CStr(x): Next` | error 92 |
| `Erase v()` | error 9 |

`Take` has `x As Variant`, `TakeU` `x`, `TakeP` a ParamArray and `TakeL` `x() As Long`, `k` is declared as its class and `o` `As Object`. `x` is Empty afterwards in all of them.

**HexIDE doesn't do that yet** ([#9019](https://github.com/hexide-io/HexIDE/issues/9019)): a field with empty parentheses is the whole array, and a plain `v()` stops the program. Only `Erase v()` and stores in a field, `t.V() = 5`, are error 9.
