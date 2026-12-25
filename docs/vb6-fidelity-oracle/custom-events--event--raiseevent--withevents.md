## Custom events — `Event` / `RaiseEvent` / `WithEvents` (interpreter-advanced Phase 5)

Verified with a `Clock` source class (declares `Event Tick(ByRef Cancel As Boolean)` + `Event Plain()`, raises
them from `DoTick`/`DoPlain`) and a `Listener` class (`Private WithEvents src As Clock`, `src_Tick` handler, an
`Attach`/`Detach` to `Set src`), driven from `Sub Main`.

| Behaviour | `vb6.exe` result |
|---|---|
| `WithEvents` in a **standard `.bas`** module | **compile error: "Only valid in object module"** — `WithEvents` (and the event-sink pattern) is **class/form-only**. The sink is therefore always a class **instance**; the handler `{var}_{event}` is a method of that instance and runs **on it** (with `Me` = the listener instance). |
| `RaiseEvent` with **no sink** bound (`WithEvents` var is `Nothing`) | **silent no-op** — the raiser's pre/post lines bracket nothing; a `ByRef Cancel` stays unchanged. |
| `RaiseEvent` of an event with **no matching `{var}_{event}` handler** | **silent no-op** (handlers are optional; e.g. `Plain` with no `src_Plain`). |
| handler present | runs **synchronously between** the raiser's surrounding statements (blocking); a **`ByRef Cancel` written by the handler is seen by the raiser** after `RaiseEvent` returns. |
| **Multiple** `WithEvents` vars bound to one source (multicast) | **ALL fire, in *attachment* order** (first-`Set` fires first). The event's `ByRef` args are **shared across handlers** — a later handler sees an earlier one's write-back (e.g. `Cancel` left `True` by the first handler is `True` when the second runs, and to the raiser). |
| `Set src = Nothing` | unbinds **that** sink only — other sinks on the same source still fire. |
| Rebind `Set src = otherSource` | the sink **moves** — raising on the *old* source no longer reaches this handler; raising on the *new* source does. |
| Advised listener whose **own** references drop (source stays alive elsewhere) | the listener **terminates** at scope-exit — a source does **NOT** hold a strong back-reference to its listeners, so there is **no leaked cycle**. VB6 then auto-unadvises, so a later raise on the still-alive source does **not** reach the (now-dead) handler. *(Overturned the initial "strong back-ref → leak" guess — the oracle says the opposite.)* |
| `RaiseEvent Foo(SideEffect())` with **no listener** bound | the **argument expressions are still evaluated** (a side-effecting arg runs — a counter incremented to 1) — then dispatch is a no-op. VB6 evaluates `RaiseEvent` args regardless of whether any connection is advised. |
| `Set src = Nothing` where the old source raises an event in its **own `Class_Terminate`** (source held only by that `WithEvents` field) | VB6 **unadvises before releasing** — the detaching listener is disconnected first, so the source's `Class_Terminate`-time `RaiseEvent` does **not** reach it. (Unadvise-then-release ordering.) |

**`Set` slot ordering — assign the new reference BEFORE releasing the old.** Probed with a `CThing` whose
`Class_Terminate` reports what the global `g` points to across `Set g = New CThing` (twice) then `Set g = Nothing`:
result **`0;N;`**. So during the reassign, the release-triggered `Class_Terminate` of the *old* instance already sees
`g` pointing at the *new* instance (whose `Id` is still 0), and the final `Set g = Nothing`'s terminate sees `g` as
Nothing. Consequence for the interpreter: `Set` must write the slot/field/element **then** `ReleaseRef` the old
occupant (not the reverse) — otherwise a terminate reads the dying object, and a reassignment made inside that
terminate is clobbered by a late slot-write. (When this was written it was defense-in-depth, because a `Class_Terminate`
couldn't read an outer-scope slot. It can now read a module's Public variables, so the ordering is reachable.)

**Design consequence:** VB6 events are **multicast** with deterministic attach-order dispatch and shared ByRef
args. A "single-sink" MVP would visibly diverge whenever ≥2 listeners bind one source (only one would fire). The
sink is a **(listener-instance, WithEvents-var-name)** pair; a source keeps the set of currently-bound sinks and
dispatches to `{varName}_{eventName}` on each listener instance, synchronously, in attach order, passing the same
(ByRef-aliased) args to each.

**`WithEvents` belongs to each declarator, not to the statement** (2026-10-14, hexide-io/HexIDE#1021). Measured with
`scripts/vb6-oracle.ps1`, one headless `/make` and run per row. `Class2` is the source (`Public Event Ev()`, and
`Public Sub Fire()` raising it); `Class1` holds the row's declaration line, a `Hits` string, `Private Sub A_Ev()` and
`Private Sub B_Ev()` each appending their letter, and `Test()`, which sets `A` and `B` to new `Class2`s, fires each,
and returns `"[" & Hits & "]"`.

| Row | `Class1`'s declaration | `/make` | `Test()` |
|---|---|---|---|
| R1 | `Public WithEvents A As Class2, WithEvents B As Class2` | compiles | `[AB]` |
| R2 | `Private WithEvents A As Class2, WithEvents B As Class2` | compiles | `[AB]` |
| R3 | `Dim WithEvents A As Class2, WithEvents B As Class2` | compiles | `[AB]` |
| R4 | `Public WithEvents A As Class2, B As Class2` | compiles | `[A]` |
| R5 | `Public A As Class2, WithEvents B As Class2` | compiles | `[B]` |
| R6 | the two declarations on two lines (control) | compiles | `[AB]` |
| N1 | `Public WithEvents A As Class2, WithEvents B As Long` | `Expected: identifier` | |
| N2 | `Public WithEvents B As Long` (control) | `Expected: identifier` | |

So a `WithEvents` may stand before any declarator of a comma list, makes that declarator alone a sink, and is held
to the same rule behind a comma as at the front (N1 against N2). HexIDE previously treated it as a statement
modifier: both grammars took it once after the visibility or `Dim`,
refusing R1–R3 and R5 and making both names in R4 sinks. Both grammars now take it per declarator, and the
interpreter records and seeds only marked names as sinks (#1021). Both compile errors report `Line 0`, which nothing
here explains. The non-object-type refusals (N1/N2) remain unimplemented; no new type validation is added here.
Whether VB6 accepts a variable named `WithEvents` is unmeasured; HexIDE's existing parse is preserved.

### Connecting from outside the class, and what a listener hears as it goes (2026-12-23, #8018, `/make`, native and p-code, SP6)

**The probe.** `Listener` has `Public WithEvents A As Source` and `Holder` has a Private one. `Source` raises `Ev`, and
`Tick(ByRef Cancel As Boolean)`. Both builds logged the same.

| What the program does | What happens |
|---|---|
| `Set L.A = s` from outside the class | connected: `L` hears `s` |
| `Set L.A = Nothing` from outside, after the class itself connected it | disconnected |
| `Set Me.A = s` inside the class | connected |
| `Set src = o`, `o` an `Object` holding another class with the same events | **13** |
| `SetIt src, s`, whose `t As Source` is ByRef and is `Set` in the callee | no error, and **not** connected |
| `RaiseEvent Tick(False)`, two listeners that each read `Cancel` and then set it True | the second reads True |
| the first listener's handler releases the second listener | the second doesn't hear that event |
| a listener whose `Class_Terminate` makes its source raise | it **hears** the event |

**The last one is the surprise.** A source that raises from its own `Class_Terminate` isn't heard, as measured above, because the
listener lets go first. A listener on its way out hasn't let go yet.

HexIDE differed in rows 1, 2, 4, 6 and 8 ([#8018](https://github.com/hexide-io/HexIDE/issues/8018)).

## A form heard through `WithEvents` (2026-12-24, #8368, `/make`, native and p-code, SP6)

**The question.** A class holds a form in `Private WithEvents frm As Form`. Which of the form's events does it hear, in what order beside
the form's own handlers, and what happens when a listener starts or stops listening inside one? Does a form hear one in the same way?

**The probe.** Four projects, each built both ways, native and p-code agreeing on every line. Each handler writes its owner's name and the
event's. `F` is the form's own handler. The classes A and B listen to it, and A was set first.

**Which events, and in what order.**

| Step | Log |
|---|---|
| `Load F` | `F Load, B Load, A Load` |
| `F.Width = 5000` | `F Resize, B Resize, A Resize` |
| `F.Show`, with A alone | `F Resize, A Resize, F Activate, A Activate, F GotFocus, A GotFocus` |
| mouse button down, up, and a double click | F first, then A, for `MouseDown`, `MouseUp` and `DblClick` |
| a key down, a character, the key up | F first, then A, for `KeyDown`, `KeyPress` and `KeyUp` |
| another form shown, then unloaded | F, then A, for `LostFocus`, `Deactivate`, `Activate` and `GotFocus` |
| `Unload F` | `F QueryUnload, B QueryUnload, A QueryUnload, F Unload, B Unload, A Unload` |
| `Load F` again | heard as before |
| `Initialize`, `Terminate` | F alone, even where `Form_Initialize` itself set the listener |

`WithEvents m As MDIForm` hears an MDI form's `Load`, `Resize`, `QueryUnload` and `Unload` in the same way.

**`Cancel`** passes from one handler to the next, and what's left at the end decides.

| Who sets it | Log (the number is `Cancel` as it arrived) |
|---|---|
| F, to 5, in `QueryUnload` | `F QueryUnload 0, B QueryUnload 5, A QueryUnload 5`, and the form stays |
| A, in `QueryUnload` | `F QueryUnload 0, B QueryUnload 0, A QueryUnload 0`, and the form stays |
| F, to 6, in `Unload` | the three `QueryUnload`s, then `F Unload 0, B Unload 6, A Unload 6`, and the form stays |
| A, in `Unload` | the three `QueryUnload`s, then `F Unload 0, B Unload 0, A Unload 0`, and the form stays |

**Starting or stopping inside an event.** C is a third class.

| At | What happens there | That event | The next `Resize` |
|---|---|---|---|
| F's `Load` | C starts listening | F, B, A | F, C, B, A |
| F's, B's or A's `Resize` | C starts listening | F, B, A | F, C, B, A |
| F's `Resize` | A is let go (`Set frm = Nothing`) | F, B | F, B |
| F's `Resize` | B is let go | F, A | F, A |
| B's `Resize` | A is let go | F, B | F, B |
| B's `Resize` | B is let go | F, B, A | F, A |
| A's `Resize` | B is let go | F, B, A | F, A |
| F's `Resize` | A's last reference goes | F, `A ends`, B | F, B |
| B's `Resize` | A's last reference goes | F, B, `A ends` | F, B |
| B's `Resize` | B's last reference goes | F, B, `B ends`, A | F, A |
| F's or B's `Resize` | A is let go and set again | F, B | F, A, B |

So the listeners are listed as the event starts, the one set last first. One that has let go by its turn is skipped, even if it has
started again since. A listener that a resizer class sets in `Form_Load` misses that `Load` and hears the first `Resize`.

**The variable's class decides which events.** The form declares `Public Event Ping(ByVal n As Integer)` and raises it.

| The variable | `Load`, `Resize`, `Activate`, `QueryUnload`, ... | `Ping` |
|---|---|---|
| `WithEvents frm As Form` | heard | not heard |
| `WithEvents t As frmP`, the form's own class | not heard | heard |

The likely guess is that the form's own class would hear both. It compiles with `t_Load` and `t_Resize` in it, and they never run.

**A form that listens** hears the same, whether it's loaded itself or not. One that listens to itself, with `Set frm = Me`, runs its own handler
and then the variable's: `own Load, G Load`.

HexIDE matches these rows, with one difference left: a variable `As Form` hears `Ping` too. A class that holds a *control* is #8338.
