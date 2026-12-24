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
