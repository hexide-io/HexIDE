## `Class_Terminate` lifecycle (interpreter-advanced Phase 4.2)

Verified with a `Thing` class logging `Class_Initialize`/`Class_Terminate` to a file (via a module `Log` sub),
driven through `Set`/scope-exit/escape scenarios. **VB6 `Class_Terminate` is true last-reference-drop
(reference-counted)** — it fires exactly when the final reference to an instance goes away, never before:

| Scenario | `vb6.exe` result |
|---|---|
| `Set x = New T` then `Set x = Nothing` (sole owner) | `Terminate` fires **synchronously** at the `Set … = Nothing` statement |
| `Set y = New T` when `y` already holds an object | the **new** instance's `Initialize` fires **before** the old instance's `Terminate`; the old terminates at the reassignment (its last ref dropped) |
| Two+ locals holding objects, at `End Sub`/`End Function` | `Dim a,b,c` → `Term a`, `Term b`, `Term c`. This was read as declaration order. It's [the order of their names](the-order-a-procedures-locals-let-go-of-their-objects.md), which these three share with it (measured 2026-12-24) |
| Function returns a local object (`Set F = t`) | the local does **NOT** terminate at the function's scope exit — the return value holds a reference; it terminates when the **receiver** is later cleared |
| Local stored into a module-global (factory: `Set gThing = t`) | the local does **NOT** terminate at scope exit — the module global holds it; terminates when the global is cleared |
| Shared local (`Set b = a`) then `Set a = Nothing` | `Terminate` does **NOT** fire — `b` still references it; it fires when the **last** holder drops (here, `b` at `End Sub`) |
| `Set gLast = Nothing` (drops the last *external* ref) **inside a running method** | `Terminate` fires **only after the method returns**, not mid-method — a running method's **`Me` is a counted reference** |
| `New T` passed straight into a call (`Consume New T`), never stored — **`ByVal` and `ByRef`** | the temporary terminates **right after the call statement returns** — the temporary is a counted reference for the statement's duration |
| `With New T … End With` | terminates at **`End With`** — the `With` target is a counted reference for the block |

Every one of these is exactly what **reference counting** predicts (a reference is counted wherever it is held —
named storage, a call parameter, `Me` during a call, a `With` target, a statement temporary — and `Terminate`
fires when the count reaches zero). Phase 4.2 therefore implements **real slot-based reference counting** (runtime
execution machinery — in bounds; the walls are CST-only / no-compile-stage / no-extended-language-surface, none of which
refcounting touches), **not** a best-effort scan. Cycles leak (never reach zero) — faithful to VB6. The only
documented divergence is interface-pointer-granularity temporaries beyond call arguments (rare).

**Design consequence (recorded for Phase 4.2):** a best-effort scheme that fires `Terminate` on *every*
`Set … = Nothing` or scope-exit **without** tracking whether another reference survives would **wrongly**
terminate live objects in the return-escape, module-var-factory, and shared-ref cases — all common patterns, and
a false-fire (running `Terminate` then continuing to use the object) is worse than not firing. Faithful behaviour
needs the last-reference test — either a persistent refcount or a point-in-time reference scan. (Cycles leak in
VB6 too — never collecting them is itself faithful.)

## When a `With`'s own object goes, if the `With` is left early (2026-12-23, #8047, SP6)

**The question.** `With New C` holds the only reference to its object. `End With` lets it go, as measured above. What if `GoTo`, `Exit For` or an
error's handler leaves the `With` before `End With`?

**The object stays until that same `With` runs again, or the procedure ends.** Each `With` in the source has a place of its own for it. Native
code and p-code printed the same. `C` has only a `Class_Terminate`, which prints "gone":

| Written | VB6 prints |
|---|---|
| `With New C` ⏎ `Out "in"` ⏎ `End With` ⏎ `Out "after"` | in, gone, after |
| `With New C` ⏎ `Out "in"` ⏎ `GoTo H` ⏎ `End With` ⏎ `H: Out "h"` ⏎ `Out "end"`, and then `Main` ends | in, h, end, gone |
| the same inside `For i = 1 To 2` | in, h1, gone, in, h2, end, gone |
| `For i = 1 To 2` ⏎ `With New C` ⏎ `Out "in"` ⏎ `Exit For` ⏎ `End With` ⏎ `Next` ⏎ `Out "after"` ⏎ `Out "end"` | in, after, end, gone |
| that `For` run twice by an outer loop | in, after1, gone, in, after2, end, gone |
| `With New C` ⏎ `Err.Raise 5` ⏎ `End With` ⏎ `H: Out "h"` ⏎ `Out "end"` ⏎ `Exit Sub`, with `E: Out "e"` ⏎ `Resume H` | e, h, end, gone |
| the same inside `For i = 1 To 2` | e, h1, gone, e, h2, end, gone |
| `With New C` left by `GoTo H`, then at H another `With New C` that reaches its `End With` | h, in2, gone, end, gone |

**In HexIDE** the object goes as the `With` is left, whichever way that is: in, gone, h, end.
