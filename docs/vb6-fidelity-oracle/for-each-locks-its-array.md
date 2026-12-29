## For Each locks its array (#1460)

**Measurement supplied by #1460:** `vb6.exe /make`, en-GB, native and p-code identical. Each row uses
`On Error Resume Next` and `Exit For` immediately after the attempted mutation. The Long array starts with
`ReDim a(2)`; the Variant array starts with `ReDim w(1)`.

| Inside the loop | Err.Number | Bounds afterwards |
|---|---|---|
| `ReDim Preserve a(5)` inside `For Each x In a` | 10 | 0 To 2 |
| `ReDim a(6)` inside `For Each x In a` | 10 | 0 To 2 |
| `Erase w` inside `For Each x In w` | 10 | 0 To 1 |

Error 10 is "This array is fixed or temporarily locked". What happens to remaining elements after a refused
mutation was not measured: each probe leaves immediately.

**In HexIDE:** For Each increments the same `VBArray.LockCount` as an element passed ByRef (#1455), and a
`finally` decrements it on every way out. `ForEachArrayLockTests` pins all three rows, including Preserve
(now implemented by #1459), and checks that a later ReDim succeeds after completion, Exit For, GoTo out,
Exit Sub/Function and an error leaving the procedure. Those release checks express the lock's lifetime
requirement, without claiming further VB6 measurements. Stores into the array variable (`a = b`, or `v = 5`
for a Variant holding an array) are measured below. Nested For Each over the same array remains unmeasured and unchanged,
beyond the counter naturally nesting.

### Assigning to the array inside the loop (2026-12-23, #7998, `/make`, native and p-code, SP6)

**The probe.** `a` and `b` are `Long()`, and `v` is a Variant holding `Array(1, 2, 3)`. Each store is made on the loop's first pass,
and the loop then runs on. Both builds logged the same.

| Inside the loop | Err | Afterwards |
|---|---|---|
| `a = b`, in `For Each x In a` | 10 | `a` has its own bounds |
| `ReDim a(7)`, then `Erase a`, on the same pass | 10, 10 | the same |
| `v = Array(7)`, in `For Each x In v` | 10 | `v` has its own three elements |

Both loops still visit every element they started with, which the page above left open. After the loop, `a = b` works.

HexIDE let both assignments go ahead ([#7998](https://github.com/hexide-io/HexIDE/issues/7998)).

### What else is refused inside the loop, and how long it lasts (2026-12-23, #7998, `/make`, native and p-code, SP6)

**The probe.** `a` and `b` are `Long()`, `v` a Variant holding an array, and `r.D` a Type's array field. Both builds logged the same.

| Inside the loop over it | Err | Afterwards |
|---|---|---|
| `v = 5`, `v = Empty`, `Set v = Nothing` | 10 | unchanged |
| `r.D = b`, looping over `r.D` | 10 | unchanged |
| `r = r2`, the whole record | **none** | `r2`'s array |
| a procedure given `a` ByRef does `p = w` | 10 | unchanged |
| a module array, assigned by a procedure the loop calls | 10 | unchanged |
| `a = b` after an inner loop over `a` has ended | 10 | unchanged |
| `a(1) = 50`, `v(0) = 5` | none | stored, and the loop reads the new value when it gets there |
| `x = 9`, the loop's own variable | none | the array keeps its element |
| `c = b`, another array; `b = a`, reading it | none | copied |

**How long the lock lasts:**

| The loop is left by | Then `a = b`, `ReDim a` or `Erase a` |
|---|---|
| its end, or `Exit For` | works |
| `Exit Sub`, or an error that leaves the procedure (a module array) | works |
| **`GoTo`, in the same procedure** | **10,** and still 10 after another whole loop over `a` |

So VB6 holds the lock until the loop ends or the procedure does. HexIDE lets go at the `GoTo`, and keeps doing so: the lock is there to
protect a loop, and none is running ([#7998](https://github.com/hexide-io/HexIDE/issues/7998)).

### An array reached through an object is a copy (2026-12-24, #7998, `/make`, native and p-code, SP6)

**The question.** The lock above is on an array a variable holds. What about one in a Type, in another array, or in an object?

**The probe.** Every array has two elements. `v`, `g` (a module's) and `V` (a Type's or a class's field) are Variants holding an array, `r` and `mr`
are records of the Type, `ra` an array of them, `nr` a Type holding one, `va` an array of Variants, `h` an object of a class and `o` the same
`As Object`. `h.Me1` gives `h` back; `h.P`, `h.F()` and `h.L` give its array. `MadeK` makes an object that logs its `Class_Terminate`.
Both builds logged the same.

| The loop walks | Err | For each of these inside it |
|---|---|---|
| `r.V` | 10 | `Set r.V = Nothing`, `r.V = 5`, `r.V = Array(MadeK("a"))`, `Set r.V = MadeK("a")`, `r = r2` |
| `v` | 10 | `Over v`, `OverR v`, `Erase v`, `ReDim v(1)`, `v = Array(MadeK("a"))`, `Set v = MadeK("a")`, `For Each v In oa: Next`, `v = v`, `v = "x"`, `v = Null` |
| `g` | 10 | `Module1.g = Array(MadeK("a"))`, `Set Module1.g = MadeK("a")`, `Module1.g = 5` |
| `va(0)` | 10 | `va(0) = 5`, `Set va(0) = MadeK("a")` |
| `a` | 10 | `a = b` |
| `.V`, in `With r` | 10 | `.V = 5`, `r.V = 5`, `Set .V = MadeK("a")` |
| `r.V`, in `With r` | 10 | `.V = 5` |
| `.V`, in `With ra(0)` | 10 | `.V = 5`, `ra(0).V = 5` |
| `ra(0).V` | 10 | `ra(0).V = 5` |
| `Module1.g` | 10 | `Module1.g = 5`, `g = 5` |
| `Module1.mr.V` | 10 | `mr.V = 5` |
| `mr.V` | 10 | `Module1.mr.V = 5`, `mr.V = 5` |
| `nr.N.V` | 10 | `nr.N.V = 5` |
| `.V`, in `With nr.N` | 10 | `.V = 5` |
| `.N.V`, in `With nr` | 10 | `.N.V = 5` |
| `V`, in the class itself | 10 | `V = 5`, `Me.V = 5` |
| `mL`, in the class itself | 10 | `ReDim mL(3)`, `Erase mL` |
| `h.V` | none | `Set h.V = MadeK("a")`, `h.V = Array(MadeK("a"))`, `h = Array(MadeK("a"))`, `CallByName h, "V", VbLet, 5` |
| `o.V` | none | `o.V = 5`, `Set o.V = MadeK("a")` |
| `v` | none | `x = 5` |
| `.V`, in `With h` | none | `.V = 5`, `h.V = 5`, `Set .V = MadeK("a")` |
| `h.V`, in `With h` | none | `.V = 5` |
| `.V`, in `With o` | none | `.V = 5`, `o.V = 5` |
| `.V`, in `With h.Me1` | none | `.V = 5` |
| `h.Me1.V` | none | `h.V = 5` |
| `h.P` | none | `h.V = 5` |
| `h.F()` | none | `h.V = 5` |
| `h.L` | none | `h.Redo` |
| `c(1)` | none | `c.Remove 1` |
| `va(0)` | none | `Erase va` |
| `ha(0).V` | none | `ha(0).V = 5` |
| `Me.V`, in the class itself | none | `V = 5`, `Me.V = 5` |

- **An array a variable or a Type's field holds is walked itself, and one reached through an object is a copy.** So a store into `h.V` works,
  and the loop goes on over the values it started with. `With h` changes nothing: `.V` is a copy there and `With r`'s `.V` isn't.
- **In a class's own code `V` is the array and `Me.V` is a copy of it.**
- **A refused store lets go of what it was given at once:** `v = Array(MadeK("a"))` logs the object's Terminate before the next statement.
  The exceptions are `Set v = MadeK("a")` and `Set Module1.g = MadeK("a")`, whose object goes only as the program ends.
- **`Erase va`, while `va(0)`'s array is walked, works,** where `va(0) = 5` is refused.

### An object's array really is copied (2026-12-24, #7998, `/make`, native and p-code, SP6)

**The probe.** As above, with methods of `h` that change its own `V` while `For Each x In h.V` runs. Both builds logged the same.

| Inside the loop | Err | The loop reads |
|---|---|---|
| `V(1) = 99`, in a method of `h` | none | 1, 2 |
| `Erase V` or `ReDim V(5)`, in a method of `h` | none | 1, 2 |
| `v(1) = 99`, walking the variable `v` | none | 1, 99 |

- **The copy holds the objects in it until the procedure ends,** not just the loop.
- **An array inside a Variant's array is a copy too:** walking `va(0)`, with `va = Array(Array(1, 2), 0)`, `va(0) = 5` works. So does `r.V(0) = 5`. When `va` is
  declared as an array of Variants, `va(0) = 5` is refused, as above.
- **Reading a file into the array walked is refused as well:** `Get #1, 1, v`, `Input #1, v` and `Line Input #1, v` raise 10.
- **A procedure given `v` in a `ParamArray p()`** is refused `p(0) = 5`, and an object made for the store goes at once.

### `For Each v In v`, the array's own variable as the loop's (2026-12-25, #7998, `/make`, native and p-code, SP6)

**The question.** The loop locks its array. What if the loop variable is the Variant that holds the array, or holds a Collection? PR #8297 stops the first with error 10, and nobody had run it.

**The probe.** VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run unelevated on a Windows 10 guest's console on
2026-12-25 (hexide-vb6), en-GB, one project for each row. `v` is a Variant and `n` counts the passes. Native and p-code logged the same lines.

| Program | VB6 |
|---|---|
| `v = Array(1, 2, 3)`, `For Each v In v` | **error 10**, "This array is fixed or temporarily locked", before the first pass; `v` still holds the array |
| `ReDim v(2)` and three elements set, the same loop | the same |
| `v = w`, a copy of another Variant's array, the same loop | the same |
| `Set v = New Collection` with three items, `For Each v In v` | **no pass and no error;** `v` is Empty afterwards |
| `For Each i In v`, with `v = 5` in the second pass | error 10 at `v = 5`, after two passes; `v` still holds the array |

Under `On Error Resume Next` the first three ran the body once, with `v` still the array, and `Err.Number` was 10 after the loop.

- **The array is locked before the first element is stored,** so storing it in the same variable is refused, as any other assignment to it is.
- **A Collection isn't locked.** The loop had nothing to walk. (no rule fits)

**Not measured:** an object of a class with an enumerator; a String array in a Variant.

### A loop that walks its own variable (2026-12-25, #7998, `/make`, native and p-code, SP6)

**The question,** for hexide-mcp: `For Each v In v`, where `v` holds the array or the Collection that the loop walks.

**The probe.** VB6 SP6 `/make`, each EXE run unelevated on the Win10 guest's console on 2026-12-25 (hexide-vb6). 24 rows, logged the same by the two builds.

| `v` holds | `For Each v In v` | `v` afterwards |
|---|---|---|
| `Array(1, 2, 3)`; a copy of a Long or a Variant array; `Split("p q r")`; an array of arrays; the same in a module variable | **error 10 on the `For Each` line,** and no round | the whole array |
| `Array()`, with no items | **error 10 as well** | the same |
| a Collection that another variable holds too | walks all of it | Empty |
| a Collection that only `v` holds | **no round, and no error** | Empty |
| an Object variable with a Collection of Collections held elsewhere | walks all of it | Nothing |

- **The array is locked before the loop's variable is given its first item,** and that variable is the array. (discriminating: `Array()`, which has no item to give; rules out an error from storing the first one)
- **Under `On Error Resume Next`** the body ran once with `v` still the array, and `Err` was 10 again after `Next`.
- **A Collection that only `v` held** is let go when the loop takes the variable over, before anything is walked.
- `For Each v In (v)` is a syntax error.
