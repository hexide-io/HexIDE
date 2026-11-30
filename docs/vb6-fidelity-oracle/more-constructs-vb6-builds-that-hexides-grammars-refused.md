## More constructs VB6 builds that HexIDE's grammars refused (2026-11-29, #5871 to #5875, SP6)

**The obvious guess, overturned again:** that a construct HexIDE's grammars refuse is one VB6 refuses too. As with
[the first five](five-constructs-vb6-builds-that-hexides-grammars-refused.md#five-constructs-vb6-builds-that-hexides-grammars-refused-2026-11-28-5831-to-5835-sp6),
the corpus pilot found these, and VB6 builds every one. HexIDE's refusals are the pilot's measurements on main of
2026-11-28, as each issue records them, and are not repeated here.

**Measured on vb6.exe 6.00.9782 (SP6)** in the oracle VM on 2026-11-29. Each row is its issue's example, verbatim, as a
module of its own in a Standard EXE with an empty `Sub Main` added. It was written to the VM with CRLF line endings, and
built with `/make` twice: as native code (`CompilationType=0`) and as p-code (`CompilationType=-1`). Every row built both
ways. The probes were built, not run.

| Issue | Construct | Native | P-code |
|---|---|---|---|
| #5871 | `Debug.Print c. _`, then `Count` on the next line | builds | builds |
| #5871 | `Debug.Print c _`, then `. _`, then `Count` | builds | builds |
| #5871 | `Debug.Print c _`, then `! _`, then `k` | builds | builds |
| #5872 | `If x Then Else` | builds | builds |
| #5872 | `If x Then: Else` | builds | builds |
| #5872 | `If x Then Else Debug.Print 3` | builds | builds |
| #5872 | `ElseIf y Then Debug.Print 4`, inside a block `If` | builds | builds |
| #5872 | `If x Then 100 Else 200`, two line numbers as targets | builds | builds |
| #5873 | A `Type` member `Scale As Single` | builds | builds |
| #5873 | A `Type` member `Circle As Integer` | builds | builds |
| #5873 | A `Type` member `PSet As Byte` | builds | builds |
| #5874 | An empty `Do` … `Loop Until n < 1` | builds | builds |
| #5875 | `r = c!x!y!z`, a chained bang on the right of an assignment | builds | builds |

Each build wrote "Build of 'p.exe' succeeded." to its `/out` log and left `p.exe`. The harness's control is in
[A `#Const` with a Null operand, and a day-first date](conditional-compilation.md#a-const-with-a-null-operand-and-a-day-first-date-2026-11-29-5876-5877-sp6),
measured in the same run: an unparsable line under `#If 1` is "Syntax error".

### What #5871's and #5875's constructs give when run (2026-11-30, SP6)

The same toolchain, on 2026-11-30, each project built both ways and run, with the same answer both ways. `L` appends a
line to a log. For #5871, `Sub Main` declares `Dim c As New Collection, x As Variant`, then runs `c.Add 1` and
`c.Add 2, "k"`. For #5875, `e.Add 9, "z"`, `d.Add e, "y"` and `c.Add d, "x"` on three new Collections.

| Issue | Statement, with each `_` ending its line | vb6.exe |
|---|---|---|
| #5871 | `L c. _` / `Count` | builds; 2 |
| #5871 | `L c _` / `. _` / `Count` | builds; 2 |
| #5871 | `L c _` / `! _` / `k` | builds; 2, the item keyed "k" |
| #5871 | `x = c. _` / `Count` | builds; 2 |
| #5871 | `c. _` / `Add 3`, then `L c.Count` | builds; 3 |
| #5871 | `L c! _` / `k`, the bang touching the name | **"Syntax error"**: `c!` reads as `c` with the Single type character |
| #5875 | `r = c!x!y!z`, then `L r` | builds; 9 |
| #5875 | `L c!x!y!z` | 9 |
| #5875 | `Set o = c!x!y`, then `L o.Count` | 1 |
| #5875 | `r = c!x!y("z")` | 9 |
| #5875 | `r = c("x")!y!z` | 9 |

So a continuation after the dot or bang changes nothing: the access reads as it would on one line. A bang touching the
name before it is a type character, as anywhere else, so the bang must be separated from the name.

#5871's bang row, for example:

```vb
Public Sub Bar3()
    Dim c As New Collection
    c.Add 2, "k"
    Debug.Print c _
        ! _
        k
End Sub
```

**Not measured:** what any of these does when run, including where `If x Then 100 Else 200` jumps.

## A `Type` member named `Scale`, `Circle` or `PSet`, and its uses (2026-11-30, #5873, SP6)

**The obvious guess, and what it misses.** #5873's rows showed VB6 builds `Public Type Shape1` / `Scale As Single` /
`End Type`, so the obvious next step is "these names are ordinary member names". They aren't. VB6 lets such a member be
declared and read, but a statement that assigns it through a qualified name is VB6's own syntax error: it reads as the
graphics method on the variable.

**Measured on vb6.exe 6.00.9782 (SP6)** in the oracle VM on 2026-11-30. Each row is a project of its own, built with
`/make` as native code (`CompilationType=0`) and as p-code (`-1`), and run when the build succeeded. Every row gave the
same answer both ways.

The setup: `Public Type Shape1` / `Scale As Single` / `Circle As Integer` / `PSet As Byte` / `End Type` in the module,
and `Dim s As Shape1` in `Sub Main`.

| Inside `Sub Main` | vb6.exe |
|---|---|
| `x = s.Scale` | builds; `x` is 0 |
| `L s.Circle`, the member as an argument | builds; 0 |
| `With s` / `x = .PSet` / `End With` | builds; 0 |
| `With s` / `.Scale = 1.5` / `End With`, then `s.Scale` | **builds; 1.5** |
| `SetIt s.Circle`, where `SetIt(v As Integer)` sets `v = 42` | builds; `s.Circle` is 42 |
| `t = s`, a copy of the whole UDT | builds |
| `s.Scale = 2.5`, as the first statement | **"Syntax error"**, at that line |
| `s.Circle = 5`, in a `Private Type` holding only `Circle As Integer` | **"Syntax error"** |
| `Let s.Scale = 2.5` | **"Syntax error"** |
| `PSet(2) As Byte`, an array member, in a `Private Type` | **"Expected: list separator"**, at the member's line |
| `Dim Scale As Single`, a variable | **"Syntax error"** |
| `Line As Long` as a member, `s.Line = 8`, then reading it (the control) | builds; 8 |

**Inside `With`, all three names and `Let`** (the same day and builds, one later probe of four projects, each run):

| Inside `Sub Main` | vb6.exe |
|---|---|
| `With s` / `.Circle = 5` / `End With`, then read `s.Circle` | builds; 5 |
| `With s` / `.PSet = 7` / `End With`, then read `s.PSet` | builds; 7 |
| `With s` / `Let .Scale = 2.5` / `End With`, then read `s.Scale` | builds; 2.5 |
| `With s` / `.Scale = 1.5` / `.Scale = .Scale + 1` / `.Circle = .Scale * 2` / `End With`, then read both | builds; 2.5 and 5 |

So the qualified assignment is the one use refused. With a leading dot inside `With`, the same assignment builds, since
there's no receiver to read as the graphics method's. A member named `Line` doesn't share the restriction, though `Line`
is a graphics method too.

**Not measured:** `Scale(2)` and `Circle(2)` as array members; `s.Scale` read from a `Public Type` in another module; and a
`Property` or class member with these names.

## What the single-line `If` forms of #5872 do when run (2026-11-30, #5872, SP6)

**The question.** The table at the top of this page shows that VB6 builds each of #5872's single-line `If` forms. This
section measures what each does when run. That matters most for the forms that end in a bare line number, which could
be read as a label, a call, or a jump.

**Measured on vb6.exe 6.00.9782 (SP6)** in the oracle VM on 2026-11-30, in one module of a Standard EXE with
`Sub Main`, built with `/make` as native code (`CompilationType=0`) and as p-code (`-1`) and run. Each form is a `Sub` of
its own, called with each value shown, and `L` appends a line to a log. Both builds wrote the same log.

| Form | Called with | VB6 ran |
|---|---|---|
| `If x Then Else` | True, False | nothing, both ways |
| `If x Then: Else` | True, False | nothing, both ways |
| `If x Then Else L "e"` | True | nothing |
| | False | `L "e"` |
| `If x Then` / `L "t"` / `ElseIf y Then L "ei"` / `End If` | x True, y True | `L "t"` |
| | x False, y True | `L "ei"` |
| | x False, y False | nothing |
| `If x Then 100 Else 200` / `100 L "a"` / `200 L "b"` | True | `L "a"`, then `L "b"`: it jumps to 100 and falls into 200 |
| | False | `L "b"` |
| `If x Then 100` / `L "f"` / `100 L "a"` | True | `L "a"`, skipping `L "f"` |
| | False | `L "f"`, then `L "a"` |
| `If x Then L "t" Else 200` / `L "n"` / `Exit Sub` / `200 L "b"` | True | `L "t"`, then `L "n"` |
| | False | `L "b"` |
| `If x Then Else: L "e"` / `L "n"` | True | `L "n"` |
| | False | `L "e"`, then `L "n"` |

**What it shows:**
- **A bare line number after `Then` or `Else` is a jump to that line,** a `GoTo`, not a call to a procedure named by
  the number.
- **A statement on the line of `ElseIf … Then`** is the first statement of that branch.
- **A statement after `Else:`** belongs to the `Else` branch: it runs only when the condition is false. The colon
  doesn't end the `If`.

**`Else:` after a `Then` part, and `Then:` before `Else`** (the same day and builds, a later probe of six projects). In
each, `Sub P(ByVal x As Boolean)` holds the line shown and then `L "n"`, and `Sub Main` calls `P True` then `P False`:

| `P`'s `If` line | `P True` ran | `P False` ran |
|---|---|---|
| `If x Then L "t" Else: L "e"` | `t`, `n` | `e`, `n` |
| `If x Then 100 Else: L "e"`, then `L "n"`, `Exit Sub`, `100 L "a"` | `a` | `e`, `n` |
| `If x Then: L "t" Else L "e"` | **"Syntax error"**: it doesn't build | |
| `If x Then: Else L "e"` | `n` | `e`, `n` |
| `If x Then: Else: L "e"` | `n` | `e`, `n` |
| `If x Then L "t1": L "t2" Else: L "e1": L "e2"` | `t1`, `t2`, `n` | `e1`, `e2`, `n` |

So whatever precedes `Else`, the statements after `Else:` are the `Else` branch. A `Then:` may be followed by `Else`,
but not by a statement and then `Else`.

**Not measured:** a line number after `Then` that names a line in another procedure, which VB6 should refuse at compile
time; and a label rather than a number after `Then`.
