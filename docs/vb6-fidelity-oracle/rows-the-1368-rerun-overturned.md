## Rows #1368's rerun overturned: For Each's own error, a PropertyBag's read cursor, and Resume inside a block (2026-11-30, #5973, #5972, SP6)

**Where these came from.** #1368's rerun on 2026-11-30 ran HexIDE's runtime test programs through vb6.exe. Seven test
methods, 15 programs, came back with a different answer from the one the test pinned and attributed to a measurement
(#5973), and one test pinned a value nothing had measured (#5972). In every case the citation was the test class's, not
the row's. Each row below was then measured again on its own, more widely than the test, so that the rule could be read
off and not just the one value.

**The probe.** vb6.exe 6.00.9782 (SP6), MSVBVM60 6.00.9848, en-GB, each project built with `/make` as native code and
as p-code. **Native and p-code agreed on every row on this page.** Each project logs with `Print #` to a file. Twelve
projects in all; the classes hold a `Private m As New Collection`, filled with 10 and "b" through a `Public Sub Add`.

### For Each over a class that can't be walked: its own error, then 92 at Next

| The class | `For Each x In b`, under `On Error GoTo` | under `On Error Resume Next`: `Err` in the body, then after `Next` |
|---|---|---|
| `CList`: `NewEnum` with `VB_UserMemId = -4` (control) | no error: 10, then b | 0 and 0, two passes |
| `CPlain`: the same `NewEnum`, without the attribute | **438** Object doesn't support this property or method | 438, `x` Empty, then **92**, one pass |
| `CNone`: no `NewEnum` member at all | **438** | 438, then 92, one pass |
| `CNull`: a -4 member that returns Nothing | **451** Property let procedure not defined and property get procedure did not return an object | 451, then 92, one pass |
| `CWrong`: a -4 member that returns the Collection itself | **451** | 451, then 92, one pass |
| `held As IUnknown`, `Set held = c.[_NewEnum]`, the Collection empty or holding 1 and "two" | **13** Type mismatch | 13, then 92, one pass |

**Each class row is the same whichever way the variable is declared:** `Dim b As New C`, `Dim b As C` then `Set`, an
`Object`, a `Variant`.

**What this overturns.** #4679's page (collection.md) records 92 for `CPlain`, `CNull`, `CWrong` and the held `IUnknown`,
with every statement under Resume Next and logged after it ran. Read with these rows, its 92 is the error `Next`
raises after the one pass, not the error the loop itself raises. The obvious reading of "For Each over CPlain: 92"
was that 92 is the loop's error, and three tests pinned it as the error inside the body and the one an outer handler
sees. **It is 438, 451 or 13 there,** depending on why the object can't be walked. This is the same shape as
`Nothing`, a number and `Null`, which raise 424, 13 and 13 and then 92 at `Next` (`ResumeNextIntoABlockTests`, #3213).
#4679's rows stay as they were; they are what its probe logged.

### ReadProperty reads from a cursor

| Writes | Reads, in order | VB6 |
|---|---|---|
| `Dup` 1, `DUP` 2 | `dup`, `Dup`, `DUP` | 1, 2, 1 |
| `Dup` 1, `DUP` 2, `dUP` 3 | `dup` four times | 1, 2, 3, 1 |
| `Dup` 1, `DUP` 2 | `DUP`, `DUP`, `Dup` | 1, 2, 1 |
| `a` 1, `b` 2, `a` 3 | `a`, `a`, `a`, `b`, `a` | 1, 3, 1, 2, 3 |
| `Dup` 1, `DUP` 2, `x` 9 | `dup`, `x`, `dup`, `nothere` (default 42), `dup` | 1, 9, 1, 42, 2 |
| `Dup` 1, `DUP` 2, then `Contents` copied to a new bag | `dup` | 1 |

**The rule, fitted to all 21 reads:** a read searches the entries, names compared without case, **starting just after
the entry the last successful read returned**, and wraps round to the first. A read that finds nothing returns the
default and leaves the position where it was. A new bag, or one just given its `Contents`, starts at the first entry.
Both entries are kept: `Contents` holds two `dup` entries, 1 then 2, in 48 bytes.

**What this overturns.** `PropertyBagTests.Defaults_duplicates_and_case` pinned "the last write wins": `ReadProperty("dup",
42)` after writing `Dup` 1 and `DUP` 2 read 2. A first read gives 1. The PropertyBag page's own row, "`Dup` reads
Integer 2, the second write", is consistent with the cursor if that probe read `Dup` twice, say once for its type and
once for its value. Its probe wasn't kept, so that is reasoned, not checked. That page offered no rule for duplicates.

**Not measured:** whether a write moves the position; reads from a UserControl's own bag.

### The other three rows

| Program | Test pinned | VB6 |
|---|---|---|
| `On Error Resume Next`, `Set zz.O = New Collection`, `zz` undeclared and no `Option Explicit` | 91 | **424** Object required |
| `Private Type T: o As Object`; `Set u.o = New Collection`, the Collection **empty**; `u.o(1) = 9` | 451 | **5** Invalid procedure call or argument. Reading `u.o(1)` is 5 too |
| the same, the Collection holding one item | (not a row) | 451; reading `u.o(1)` succeeds |
| the same, `Set u.o = New StdFont` | 451 | 451, as pinned |
| the same, `u.o` Nothing | 91 | 91, as pinned |
| `Err.Description = "old"`, `Err.Source = "old"`, `Err.Raise &H800A0000`, with no handler and under Resume Next | 0, "", 0, "" | **0, old, 0, old**: no error, and the raise clears neither |

The empty Collection's 5 is its `Item(1)` failing, before VB6 ever gets to the Let that would be 451.

### Resume and Resume Next for a fault inside a block (#5972)

Each Sub runs under `On Error GoTo H`. The faulting statement is `x = 10 / d`, with `d` 0, and the handler sets `d` to
2 and resumes. `Cond` and `Sel` count their calls, and `Obj` is a Function returning a new Collection, counted too.

| The fault is in | VB6 after `Resume` |
|---|---|
| a block `If Cond(True)` | x 5, `Cond` called **once** |
| the `Else` branch of `If Cond(False)` | x 5, once |
| an `If` nested in another, both `Cond(True)` | x 5, **twice**: each condition once |
| `Case 1` of `Select Case Sel(1)` | x 5, `Sel` called once |
| the body of `Do While Cond(n < 2)`, `n` counting the passes | x 5, n 2, `Cond` called 3 times, one fault handled |
| `With Obj()`, as `x = 10 / d + .Count` | x 5, `Obj` called once |
| a `For i = 1 To 3` body, `s = s & i & ";"` then `x = x + 10 / dd(i)`, `dd(2)` 0 and set to 5 by the handler | path `1;2;3;`, one fault handled |

**So `Resume` goes back to the statement that raised,** wherever it is nested. No condition, selector or `With`
object is evaluated again, and a loop keeps its place. `Resume Next` goes on inside the block:
- **In the `If`:** the statement after the fault ran (`y = "after"`), with `x` left Empty.
- **In the `For` body:** the path was `1;2;3;`.

#877 measured the same for a one-line `If`. Retrying the faulting statement is what makes #1368's original program,
whose handler fixes the `If`'s condition rather than the statement, loop for ever on vb6.exe.

**What resisted explanation:** in the `For` rows `x` ended as `1.#INF`, where `dd` is a Double array. So the
division by a Double zero stored infinity into `x` before error 11 reached the handler, and the retried statement
added 2 to it. With `d` a Variant holding Integer 0, as in the other rows, nothing was stored. Reasoned from the
output, not checked further.

### What HexIDE did, on main 8c60ea1ac

- **For Each:** 92 at the loop for the class and `IUnknown` rows.
- **ReadProperty:** the last write.
- **The other three rows:** the pinned values.
- **A nested Resume:** retries the whole top-level statement, so it re-evaluates the condition, restarts a loop and
  re-evaluates the `With` object. This is the documented limitation in `docs/interpreter-gaps.md`, "Resume granularity",
  and `StatementExecutor.cs:6418`; reasoned from the code, not run.
