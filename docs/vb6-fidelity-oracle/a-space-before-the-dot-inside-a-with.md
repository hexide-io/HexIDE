## A space before the dot inside a With, and a dot that starts a continued line (2026-12-25, #8529, `/make`, native and p-code, SP6)

**The question.** Inside `With p`, is `o.Take .Sub1.Label` a call with `p.Sub1.Label` as its argument, or the member `o.Take.Sub1.Label`? And if the line is broken before the dot?

**The probe.** VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run unelevated on a Windows 10 guest's console on
2026-12-25 (hexide-vb6), en-GB, one project for each row. `p` is a class with a `Label` of "outer", and its `Sub1`, `As Object`, has a `Label` of
"inner". `o.Take` is a Sub that logs its arguments. Native and p-code logged the same lines.

**A space before the dot, on one line, starts an argument that belongs to the With:**

| Statement, inside `With p` | VB6 |
|---|---|
| `o.Take .Sub1.Label`; `o.Take .Label` | gets "inner"; gets "outer" |
| `o.Take .Sub1.Label, 1`; `o.Take 1, .N` | both arguments |
| `o.Inner.Take .Sub1.Label`; `late.Take .Sub1.Label`, late-bound | gets "inner" |
| `.Sub1.Take2 .Sub1.Label` | calls the inner one's `Take2`, with "inner" |
| `c.Add .Sub1.Label`, a Collection | holds "inner" |
| `Call o.Take(.Sub1.Label)`; `o.Take v:=.Sub1.Label` | gets "inner" |
| `o.Take .Sub1.Label & .Label`; `o.Take .Sub1.F(.Label)` | "innerouter"; the call's result |
| `o.Take -.N`, with "7" in it; with "inner" | gets a Double, -7; error 13 |
| `If True Then o.Take .Sub1.Label Else o.Take .Label`; with False | "inner"; "outer" |
| `o.Take.Sub1.Label`, with no space | compile error, "Expected Function or variable" |

**A dot at the start of a continued line belongs to a name that ends the line above,** with no spaces, four, or a tab before it:

| Statement, broken after `_` | VB6 |
|---|---|
| `o.Take _` / `.Sub1.Label`, and with `, 1` after it | compile error, "Expected Function or variable", as for `o.Take.Sub1.Label` |
| `late.Take _` / `.Sub1.Label`, late-bound | `Take` runs with no argument, then error 424 |
| `c.Add _` / `.Sub1.Label` | compile error, "Argument not optional" |
| `o.Inner _` / `.Inner _` / `.Take .Sub1.Label` | one chain, and `Take` gets "inner" |
| `o.Take 1, _` / `.N`; `s = _` / `.Sub1.Label`; `s = .Label & _` / `.Sub1.Label` | the With's own |
| `Call o.Take( _` / `.Sub1.Label)`; `o.Take _` / `(.Sub1.Label)`; `o.Take v:= _` / `.Sub1.Label` | the With's own |

- **A continuation counts as no space at all,** however far the next line is indented. So the dot goes on with the expression above if there's one to go on with, and belongs to the With if there isn't. (discriminating: `o.Take _` / `.Sub1.Label` beside the same on one line; rules out a continuation being read as a space)

**Not every space is allowed:**

| Statement | VB6 |
|---|---|
| `o  .Take 5`; `o.Inner .Take .Sub1.Label`; `o.Take .Sub1  .Label` | "Syntax error" |
| `s = p .Label`; `Set q = o .Inner`; `Lg o.Give .Label` | "Syntax error" |
| `o. Take 5`; `o.Take .Sub1. Label` | works: a space *after* a dot is nothing |

- **So a space before a dot is only ever the start of an argument to a Sub called without parentheses, or of an item of `Print`.** Where a member was meant, it's a syntax error, never another reading. (scope: the rows here)

### After statements that aren't ordinary calls

**The question,** for hexide-int: does the same hold after `Print`, `Debug.Print`, `MsgBox`, `If ... Then` and the like? 68 more projects, the same probe. The code was in a form, with a PictureBox. `p.Label` is "outer", and `x`, another of the class, has "xlab". What `Print` drew was compared, pixel for pixel, with the same text printed plainly.

| Broken after `_`, then `.Label` on the next line | VB6 |
|---|---|
| `Show1 _`, a Sub of the module; `MsgBox _` | **the name's:** compile errors, "Expected Function or variable" and "Argument not optional" |
| `Picture1.Print x _`; `Print #1, x _`; `s = "a" & x _`; `Picture1.Print Me _` / `.Caption` | **x's own,** "xlab" |
| `ps(1) _`, an array's element; `Giv() _`, a Function's result | **theirs** |
| `Str$(5) _` | the name's: "Invalid qualifier" |
| `Picture1.Print _`; `Print #1, _`; `Write #1, _` | the With's, "outer" |
| `Picture1.Print "a"; _`; `Print #1, "a"; _`; `Show1 1, _` | the With's, after what came before |
| `Picture1.Print "a" _`; `Print #1, "a" _`; `Picture1.Print 5 _`; `Print #1, Spc(2) _` | the With's, printed after it: "aouter" |
| `Picture1.Print (.N) _` | the With's: 3, then "outer" |
| `If p.Flag Then _`; `Else _`; `If _`; `ElseIf _`; `Do While _`; `Select Case _`; `Case _`; `Not _`; `Call _`; `Let _`; `Set _`; `For i = 1 To _`; `ReDim a(1 To _`; `Str$( _`; `"a" & _` | the With's |
| `Debug.Print _`; `Debug.Assert _`; `Printer.Print _` | compiles. What it reads wasn't seen |

- **Only a name can take the dot, with its own parentheses if it has any.** A keyword, an operator, a comma, a literal or a parenthesised expression can't. (discriminating: `ps(1) _` beside `(.N) _`; rules out a closing bracket deciding it)
- **`Print` is a keyword here, not a name,** though it's written after a dot: `Picture1.Print.Label`, with no space at all, prints the With's Label too, and so does `Picture1.Print (.N).Label` after its 3.
- **On one line a space separates two items of `Print`:** `Picture1.Print (.N) .Label` prints both. `Print #1, x .Label` is `x` and the With's Label, and then error 438, as this `x` has no default member.

**Not measured:** a bang after a space, but for `o.Take !Label` on a class with no default member, which is 438; what the IDE's editor does to these lines as they're typed.
