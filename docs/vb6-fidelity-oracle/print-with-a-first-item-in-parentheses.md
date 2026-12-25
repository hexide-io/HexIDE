## `Print` with a first item in parentheses, as in `Debug.Print (x) = 3` (2026-12-25, `/make` and IDE, native and p-code, SP6)

**The question.** `Debug.Print (x) = 3` could be an assignment to `Debug.Print(x)`, or the printing of a comparison. HexIDE took it for the assignment and raised 461 (asked by hexide-int, 2026-12-25). What does VB6 do with it, and with `(x)(1) = 3`?

**The probe.** VB6 SP6, on the Win10 guest, 2026-12-25 (hexide-vb6), with `x As Integer` holding 3. Every line was built with `/make`, native and p-code, which agree. The `Debug` lines were also run in the IDE with F5, and the Immediate window copied out. For a form and a PictureBox, the width a line drew was compared, through
`CurrentX`, with the width of the text given here.

| After `Debug.Print` | Prints | After `Debug.Print` | Prints |
|---|---|---|---|
| **`(x) = 3`** | **True** | `(x)` | ` 3 ` |
| `(x) = 4` | False | `(x); 4` | ` 3  4 ` |
| `(x) + 1`, `(x) - 1` | ` 4 `, ` 2 ` | `(x) & 1` | `31` |
| `(x) > 2`, `(x) <> 3` | True, False | `(x) = 3; "a"` | `Truea` |
| `(x) = 3 And True` | True | `(x) = 3, 5` | True, and 5 in the next print zone |
| `Not (x) = 3` | False | `(x) = 3, ; (x) = 4` | True, and False in the next print zone |
| **`(x)(1) = 3`** | **` 3 False`** | `(x)(1)`, `(x) (1)` | ` 3  1 ` |
| `(x) x` | ` 3  3 ` | `(x) = 3 (1)` | `True 1 ` |

- **What follows `Print` is a list of expressions, and `(x) = 3` is one of them.** `Debug.Print(x) = 3`, without the space, is the same.
- **Where an expression ends and another begins with nothing between, VB6 puts a semicolon.** The editor showed `Debug.Print (x)(1) = 3` as `Debug.Print (x); (1) = 3`. (discriminating: `(x)(1) = 3` prints ` 3 False`; rules out an index on `(x)`)

**The same lines elsewhere:**

| | |
|---|---|
| `Print (x) = 3` in a form's code, `Me.Print`, `Form1.Print`, `Pic.Print`, `Me.Pic.Print`, and `o.Print` with the PictureBox in an Object | as `Debug.Print`; so are `(x) + 1`, `(x); 4`, `(x) x` and `(x)(1) = 3` |
| `Print #n, (x) = 3` and `Print #n, (x)(1) = 3` | `True` and ` 3 False` |
| `Write #n, (x) = 3` | `#TRUE#` |
| **`.Print` inside `With Pic` or `With Me`**, whatever follows | **won't compile:** "Method or data member not found", or "Syntax error" where there's a semicolon |
| `.Print (x) = 3` inside `With Debug` | won't compile: "Syntax error" |
| `Debug.Assert (x) = 3`, `Debug.Assert (x) = 4` | goes on; stops there in the IDE. The EXE passes over both |

**A Sub of your own is different.** With `Sub Take(ByVal a As Variant, Optional ByVal b As Variant)`:

| | |
|---|---|
| `Take (x) = 3`, and `c.Take (x) = 3` with `Take` a class's Sub | won't compile: "Expected Function or variable". It's read as an assignment |
| `c.Take (x) = 3, 5` | won't compile: "Syntax error" |
| `Call Take((x) = 3)` | runs, and `a` is the Boolean True |

**Not measured:** `Printer.Print`; `.Print` in a `With` on an Object or a Variant; `Spc` and `Tab` as the second of two items with nothing between.
