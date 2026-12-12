## A class's Private and Friend members, called from outside it (2026-12-12, #6826, `/make`, native and p-code, SP6)

**The question.** Another module holds an instance of `Class1` and calls one of its Private or Friend members. What
does VB6 do through `Object`, through `Variant` and through `Class1`, as a statement and as an expression? A
UserControl's own members were measured on
[a-form-using-a-project-usercontrols-own-members-and-events.md](a-form-using-a-project-usercontrols-own-members-and-events.md):
through `Object`, a member the control doesn't expose raises 438. An ordinary class hadn't been.

**The probe.**
- **Build:** VB6 SP6, `/make`, native code and p-code, a Standard EXE starting at `Sub Main`, run on the guest's
  console. Both builds built or refused the same projects with the same message, and logged the same lines.
- **`Class1`** declares:
  - `Private Sub P()` and `Friend Sub F()`, each logging that it ran;
  - `Private Function PF() As Long`, returning 5, and `Friend Function FF() As Long`, returning 6;
  - `Private Property Get PP() As Long`, returning 7;
  - `Public Function ViaObjectMe() As Long`, which sets an `Object` to `Me`, calls `o.P` under `On Error Resume Next`,
    and returns `Err.Number`.
- **Project L** holds the rows that build. Its `Sub Main` sets `o As Object`, `v As Variant` and `c As Class1` to one
  `New Class1`, and runs each row under `On Error Resume Next`, logging `Err.Number`.
- **Projects E1 to E5** each hold one row that might not build, with `c As Class1` in `Sub Main`. E5 adds
  `Public Sub CallMeP()`, whose body is `Me.P`, to `Class1`, and calls `c.CallMeP`.

| Row | Where | VB6 |
|---|---|---|
| `o.P` | L | **438**, and P didn't run |
| `Call o.P` | L | 438, and P didn't run |
| `o.F` | L | **438**, and F didn't run |
| `Call o.F` | L | 438, and F didn't run |
| `x = o.PF` | L | 438 |
| `x = o.FF` | L | 438 |
| `x = o.PP` | L | 438 |
| `v.P` | L | 438, and P didn't run |
| `v.F` | L | 438, and F didn't run |
| `x = v.PF` | L | 438 |
| `c.F` | L | **F ran**, no error |
| `Call c.F` | L | F ran, no error |
| `x = c.FF` | L | 6 |
| `CallByName o, "F", VbMethod` | L | 438 |
| `CallByName o, "P", VbMethod` | L | 438 |
| `c.ViaObjectMe`: `o.P` inside `Class1`, with `o` set to `Me` | L | 438 |
| `c.P` | E1 | **compile error "Method or data member not found"** |
| `Call c.P` | E2 | the same |
| `x = c.PF` | E3 | the same |
| `x = c.PP` | E4 | the same |
| `Me.P`, inside `Class1` | E5 | the same, at `Me.P` |

**What the rows show.**
- **Through `Object` or `Variant`, Private and Friend members alike raise 438** (scope: the rows above), as statements,
  with `Call`, as expressions and through `CallByName`. That holds inside the class too, for an `Object` holding `Me`.
  The member doesn't run.
- **Through `Class1`, a Private member is the compile error "Method or data member not found", and a Friend member
  runs** (discriminating: `c.F`, `c.P`; rules out the reading that early binding reaches every member, and the reading
  that it reaches only Public ones). `Me.P` inside the class is refused the same way, as the private field through `Me`
  was in [compile-refusals-continue-with-debug-and-me.md](compile-refusals-continue-with-debug-and-me.md).

**Not measured:** a Friend member called from another project; a Private member of a form or a UserControl called
through its own name; `Set` and `Let` through a Private `Property Let` or `Set`.
