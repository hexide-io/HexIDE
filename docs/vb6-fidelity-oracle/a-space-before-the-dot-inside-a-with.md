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

**A dot at the start of a continued line belongs to the line above,** with no spaces, four, or a tab before it:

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

- **So a space before a dot is only ever the start of an argument to a Sub called without parentheses.** Where a member was meant, it's a syntax error, never another reading. (scope: the rows here)

**Not measured:** a bang after a space, but for `o.Take !Label` on a class with no default member, which is 438; what the IDE's editor does to these lines as they're typed.
