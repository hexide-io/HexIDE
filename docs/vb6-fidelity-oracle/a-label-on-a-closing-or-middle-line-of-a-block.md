## A label on a closing or middle line of a block (2026-10-28, #2529)

**Measured on vb6.exe SP6, native and p-code, which logged the same lines.** A named label on the line that closes a block,
or opens its next part, behaves exactly as a line number there does. `Skip: Next` is the usual way to go round a loop early;
a `GoTo` to it from inside the loop goes round, and one to `Skip: Else`, `Skip: Case Else`, `Skip: End If`,
`Skip: End Select` or `Skip: End With` from inside ends the block it is in. A number and a label may share the head,
`30 Skip: Next`. A label before the first `Case` is refused, "Statements and labels invalid between Select Case and first
Case", as a number there is.

HexIDE read `Skip` in `Skip: Next` as a call to a procedure named Skip, so the loop died with "Sub or Function not defined"
the first time it reached the line. The corpus recorded that divergence as the tree-walking limit; it was not one, since the
label marks the end of the block before it (#2529).

Each probe is a `Sub Main` with `On Error GoTo h` and a handler logging `err`, `erl`, `s` and `i`; `ok` is the line after the
block:

| Probe | Lines | Logged, native | Logged, p-code |
|---|---|---|---|
| l-caseelse-inside | `Select Case i` / `Case 0` / `GoTo Skip` / `s = "zero"` / `Skip: Case Else` / `s = s & "other"` / `End Select` | ok [] i 0 | same |
| l-else-from-then | `i = 1` / `If i = 1 Then` / `GoTo Skip` / `s = "then"` / `Skip: Else` / `s = "else"` / `End If` | ok [] i 1 | same |
| l-endif-inside | `If i = 0 Then` / `GoTo Skip` / `s = "skipped"` / `Skip: End If` / `s = s & "after"` | ok [after] i 0 | same |
| l-endselect-inside | `Select Case i` / `Case 0` / `GoTo Skip` / `s = "zero"` / `Skip: End Select` / `s = s & "after"` | ok [after] i 0 | same |
| l-endsub | `Sub T()` / `L "T starts"` / `GoTo Done` / `L "not reached"` / `Done: End Sub` / `Sub Main()` / `T` / `L "l-endsub: back in Main"` | T starts · back in Main | same |
| l-endwith-inside | `With c` / `GoTo Skip` / `.Add 2` / `Skip: End With` / `s = CStr(c.Count)` | ok [0] i 0 | same |
| l-firstcase | `Select Case i` / `Skip: Case 0` / `s = "zero"` / `End Select` | NO EXE | same |
| l-foreach-inside | `c.Add 1` / `c.Add 2` / `c.Add 3` / `For Each v In c` / `If v = 2 Then GoTo Skip` / `s = s & v` / `Skip: Next` | ok [13] i 0 | same |
| l-loop-inside | `Do` / `i = i + 1` / `If i < 3 Then GoTo Skip` / `s = s & i` / `Skip: Loop While i < 5` | ok [345] i 5 | same |
| l-next-inside | `For i = 1 To 3` / `If i = 2 Then GoTo Skip` / `s = s & i` / `Skip: Next` | ok [13] i 4 | same |
| l-nexti-inside | `For i = 1 To 3` / `If i = 2 Then GoTo Skip` / `s = s & i` / `Skip: Next i` | ok [13] i 4 | same |
| l-numlabel-next | `For i = 1 To 3` / `If i = 2 Then GoTo Skip` / `s = s & i` / `30 Skip: Next` | ok [13] i 4 | same |
| l-plain-next | `For i = 1 To 3` / `s = s & i` / `Skip: Next` | ok [123] i 4 | same |
| l-wend-inside | `While i < 3` / `i = i + 1` / `If i = 1 Then GoTo Skip` / `s = s & i` / `Skip: Wend` | ok [23] i 3 | same |

**A head on `End Function` and `End Property`, and two edge shapes** (#2561), native and p-code alike. A `GoTo 90` to
`90 End Function`, or to `Done: End Function`, returns the value the Function had (5 and 6, not 7 and 8); `End Property`
the same (3 and 4). `90: End Sub`, a number with a colon, is a head as well. `L "T starts": End Sub`, an `End Sub` after a
statement and a colon on one line, compiles and returns: there is no head there.

| Probe | Lines | Logged, native | Logged, p-code |
|---|---|---|---|
| f-colon-number | `Sub T()` / `L "T starts"` / `GoTo 90` / `L "not reached"` / `90: End Sub` / `Sub Main()` / `T` / `L "f-colon-number: back in Main"` / `End Sub` | T starts · back in Main | same |
| f-endfunction | `Function F() As Long` / `10  F = 5` / `20  GoTo 90` / `30  F = 7` / `90 End Function` / `Function G() As Long` / `G = 6` / `GoTo Done` / `G = 8` / `Done: End Function` / `Sub Main()` / `L "f-endfunction: F " & F() & " G " & G()` / `End Sub` | F 5 G 6 | same |
| f-endproperty | `Property Get P() As Long` / `P = 3` / `GoTo Done` / `P = 9` / `Done: End Property` / `Property Get Q() As Long` / `10  Q = 4` / `20  GoTo 90` / `90 End Property` / `Sub Main()` / `L "f-endproperty: P " & P & " Q " & Q` / `End Sub` | P 3 Q 4 | same |
| f-statement-then-end | `Sub T()` / `L "T starts": End Sub` / `Sub Main()` / `T` / `L "f-statement-then-end: back in Main"` / `End Sub` | T starts · back in Main | same |

## A label on a statement inside a block (2026-12-23, #8047, SP6)

**The question.** Where can `GoTo`, `On n GoTo`, `GoSub`, `Resume` and `On Error GoTo` reach a label that's on a statement inside a loop, an
`If`, a `Case` or a `With`?

**VB6 lets every one of them go anywhere in the procedure.** Native code and p-code printed the same lines. Each probe is a `Sub Main` that
ends by writing "MAIN done"; `P x` below prints x.

**From inside the block, or from a block inside that one:**

| Written | VB6 prints | HexIDE before #8047 |
|---|---|---|
| `Do While i < 3` ⏎ `i = i + 1` ⏎ `If i = 2 Then GoTo NextOne` ⏎ `P "b" & i` ⏎ `NextOne:` ⏎ `z = z + 1` ⏎ `Loop` ⏎ `P z` | b1, b3, 3 | "Label not defined" |
| the same jump in a `For`, a `For Each` and a `While`, by name and by number | b1, b3, and what the label's statement did three times | "Label not defined" |
| `If i = 2 Then GoTo H` … `H:` ⏎ `Next`, with nothing after the label, or only a remark | b1, b3 | not run |
| `For i = 1 To 2` ⏎ `n = 0` ⏎ `Again: n = n + 1` ⏎ `If n < 3 Then GoTo Again` ⏎ `P i & ":" & n` ⏎ `Next` | 1:3, 2:3 | "Label not defined" |
| `GoTo H` past a statement in the same `Then`, `Else`, `Case` or `With` | what's at H, and on | "Label not defined" |
| out of an inner `For`, `Do`, `With` or `If` to a label in the loop round it | the outer loop goes on from there | "Label not defined" |
| out of a `For Each` over a Collection, or over an array in a variable, the same | 1:5, 2:5 | "Label not defined" |
| `For i = 1 To 2` ⏎ `On i GoTo A, B` … `A: P "a"` ⏎ `B: P "b"` ⏎ `Next` | a, b, b | "Label not defined" |
| in a routine called with `GoSub`, three times: `For j = 1 To 3` ⏎ `If j = 2 Then GoTo H` ⏎ `P i & j` ⏎ `H:` ⏎ `z = z + 1` ⏎ `Next` ⏎ `Return` | 11, 13, 21, 23, 31, 33, and z is 9 | "Label not defined" |

**From a handler below, back into the loop that raised the error:**

| Written, with `On Error GoTo E` above and `E: Resume H` below | VB6 prints |
|---|---|
| `Do While i < 3` ⏎ `i = i + 1` ⏎ `If i = 2 Then Err.Raise 5` ⏎ `P "b" & i` ⏎ `H:` ⏎ `Loop` | b1, b3 |
| the same in a `For Each` | 1, 3 |
| `For i = 1 To 3` ⏎ `Err.Raise 5` ⏎ `H: z = z + 1` ⏎ `Next` ⏎ `P "z" & z` | z3: each pass's error is trapped |
| an error in an inner `For`, and H in the outer one | the outer loop goes on from H |
| `If True Then` ⏎ `Err.Raise 5` ⏎ `P "skipped"` ⏎ `H: P "h"` ⏎ `End If` ⏎ `P "after"` | h, after |
| a loop of 3 whose second pass raises the error, with H on the closing line: `H: Next`, for a `For` and a `For Each`, `H: Loop`, `H: Loop Until i = 3`, `H: Wend`, and by number, `30 Next` with `Resume 30` | b1, b3: that pass is over |
| the error in an inner `For`, and `H: Next` closing the outer one | the outer loop goes round |
| back to a label before the error: `For i = 1 To 2` ⏎ `j = 0` ⏎ `Again:` ⏎ `j = j + 1` ⏎ `P i & j` ⏎ `If j < 3 Then Err.Raise 5` ⏎ `Next`, with `Resume Again` | 11, 12, 13, 21, 22, 23 |
| `With c`, a Collection that holds 5 ⏎ `.Add 6` ⏎ `Err.Raise 5` ⏎ `.Add 7` ⏎ `H:` ⏎ `.Add 8` ⏎ `End With` | c holds 5, 6, 8: the `With` keeps its object |
| `H: End If`, `H: End With` or `H: End Select`, closing the block that raised the error | the block is done, and what follows it runs |

**A label's case makes no difference.** `GoTo NEXTONE` reaches `NextOne: z = z + 1` in its own loop, `GoTo nexti` reaches `NextI: Next`,
and `GoTo SKIPIT` a label beside it. So do `Resume NEXTI`, `On Error GoTo OOPS` and `GoSub SUBR`.

**HexIDE still refuses these (#8062),** saying that the label is inside a block and that jumping there from outside isn't supported. VB6 runs them:

| Written | VB6 prints |
|---|---|
| `GoTo H` ⏎ `If False Then` ⏎ `H: P "h"` ⏎ `End If` ⏎ `P "after"` | h, after |
| `GoTo H` ⏎ `Do While z < 2` ⏎ `P "top"` ⏎ `H: z = z + 1` ⏎ `Loop` ⏎ `P z` | top, 2 |
| from one `Case` into another, and from the `Then` part into the `Else` | h, and past the block |
| `For i = 1 To 2` ⏎ `GoSub H` ⏎ `P "back"` … `H: P "h"` ⏎ `Return` … `Next` | h, back, h, back |
| `For i = 1 To 3` ⏎ `On Error GoTo H` ⏎ `If i = 2 Then Err.Raise 5` ⏎ `P "b" & i` ⏎ `H: P "h" & Err.Number` ⏎ `Next` | b1, h0, h5, b3, h0 |
| `Resume H` from a handler, with H in a `For` that wasn't running | goes round for ever, printing h |
| `E: GoTo H`, from a handler into the loop that raised the error | h1, and then the second error isn't trapped |

**One that resisted explanation.** With `For Each v In Array(5, 6)` as the inner loop, and the array made in the loop's own line, a `GoTo` out of it worked on
the outer loop's first pass. The second pass raised error 10, "This array is fixed or temporarily locked", at the `For Each`. `Exit For` in
place of the `GoTo` raised nothing, and nor did an array held in a variable. HexIDE raises nothing in any of them.
