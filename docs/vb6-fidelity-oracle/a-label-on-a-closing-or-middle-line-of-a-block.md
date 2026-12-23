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

## A label on a statement inside a block, reached by GoTo and by Resume (2026-12-23, #8047, `/make`, native and p-code, SP6)

**The question.** Can `GoTo` go to a label on a statement in the middle of a loop, an If, a Case or a With, from that block or from one inside it? And can `Resume` go back into a loop by a label?

**The probe.** VB6 SP6 `/make`, as native code and as p-code, run unelevated on an oracle guest's console on 2026-12-23 (hexide-int), one program for each row. Each is a procedure with `Dim i As Integer, j As Integer, z As Integer, s As String, v As Variant, c As New Collection`, the lines given, then `Done:` and a line that logs `s`, `i`, `j` and `z`. The two builds agreed on every row.

| Program | Lines | Logged |
|---|---|---|
| g01 | `Do While i < 3` / `i = i + 1` / `If i = 2 Then GoTo NextOne` / `s = s & i` / `NextOne:` / `z = z + 1` / `Loop` | [13] i 3 j 0 z 3 |
| g02 | `For i = 1 To 3` / `If i = 2 Then GoTo NextOne` / `s = s & i` / `NextOne:` / `Next` | [13] i 4 j 0 z 0 |
| g03 | `For i = 1 To 3` / `If i = 2 Then GoTo 10` / `s = s & i` / `10 z = z + 1` / `Next` | [13] i 4 j 0 z 3 |
| g04 | `For i = 1 To 3` / `If i = 2 Then GoTo 10` / `s = s & i` / `10: z = z + 1` / `Next` | [13] i 4 j 0 z 3 |
| g05 | `c.Add 5: c.Add 6: c.Add 7` / `For Each v In c` / `If v = 6 Then GoTo NextOne` / `s = s & v` / `NextOne:` / `z = z + 1` / `Next` | [57] i 0 j 0 z 3 |
| g06 | `While i < 3` / `i = i + 1` / `If i = 2 Then GoTo NextOne` / `s = s & i` / `NextOne: z = z + 1` / `Wend` | [13] i 3 j 0 z 3 |
| g07 | `For i = 1 To 2` / `j = 0` / `Again:` / `j = j + 1` / `s = s & i & j & " "` / `If j < 3 Then GoTo Again` / `Next` | [11 12 13 21 22 23 ] i 3 j 3 z 0 |
| g08 | `If i = 0 Then` / `s = "a"` / `GoTo Skip` / `s = s & "b"` / `Skip:` / `s = s & "c"` / `End If` | [ac] i 0 j 0 z 0 |
| g09 | `If i = 1 Then` / `s = "a"` / `Else` / `s = "b"` / `GoTo Skip` / `s = s & "c"` / `Skip:` / `s = s & "d"` / `End If` | [bd] i 0 j 0 z 0 |
| g10 | `Select Case i` / `Case 0` / `s = "a"` / `GoTo Skip` / `s = s & "b"` / `Skip:` / `s = s & "c"` / `Case Else` / `s = "e"` / `End Select` | [ac] i 0 j 0 z 0 |
| g11 | `c.Add 5` / `With c` / `.Add 6` / `GoTo Skip` / `.Add 7` / `Skip:` / `.Add 8` / `End With` / `For Each v In c` / `s = s & v` / `Next` | [568] i 0 j 0 z 0 |
| g12 | `For i = 1 To 3` / `For j = 1 To 3` / `If j = 2 Then GoTo NextI` / `s = s & i & j & " "` / `Next` / `NextI:` / `z = z + 1` / `Next` | [11 21 31 ] i 4 j 2 z 3 |
| g13 | `c.Add 5` / `Do` / `i = i + 1` / `With c` / `If i = 2 Then GoTo NextOne` / `.Add i` / `End With` / `s = s & i` / `NextOne:` / `z = z + 1` / `Loop While i < 3` / `s = s & " " & c.Count` | [13 3] i 3 j 0 z 3 |
| g14 | `c.Add 5: c.Add 6` / `For i = 1 To 2` / `For Each v In c` / `If v = 6 Then GoTo NextOne` / `s = s & i & v & " "` / `Next` / `NextOne:` / `z = z + 1` / `Next` | [15 25 ] i 3 j 0 z 2 |
| g15 | `For i = 1 To 3` / `On i GoTo A, B` / `s = s & "0"` / `A:` / `s = s & "a"` / `B:` / `s = s & "b "` / `Next` | [ab b 0ab ] i 4 j 0 z 0 |
| g16 | `For i = 1 To 3` / `Select Case i` / `Case 2` / `If z = 1 Then GoTo NextOne` / `End Select` / `s = s & i` / `NextOne:` / `z = z + 1` / `Next` | [13] i 4 j 0 z 3 |
| g17 | `For i = 1 To 3` / `GoSub R` / `Next` / `GoTo Done` / `R:` / `For j = 1 To 3` / `If j = 2 Then GoTo Inner` / `s = s & i & j & " "` / `Inner:` / `z = z + 1` / `Next` / `Return` | [11 13 21 23 31 33 ] i 4 j 4 z 9 |
| r01 | `On Error GoTo H` / `For i = 1 To 3` / `s = s & i` / `If i = 2 Then Err.Raise 5` / `s = s & "+"` / `NextOne:` / `z = z + 1` / `Next` / `GoTo Done` / `H:` / `s = s & "h" & Err.Number` / `Resume NextOne` | [1+2h53+] i 4 j 0 z 3 |
| r02 | `On Error GoTo H` / `For i = 1 To 3` / `s = s & i` / `If i = 2 Then Err.Raise 5` / `s = s & "+"` / `NextOne:` / `Next` / `GoTo Done` / `H:` / `s = s & "h" & Err.Number` / `Resume NextOne` | [1+2h53+] i 4 j 0 z 0 |
| r03 | `On Error GoTo H` / `For i = 1 To 3` / `s = s & i` / `If i = 2 Then Err.Raise 5` / `s = s & "+"` / `NextOne: Next` / `GoTo Done` / `H:` / `s = s & "h" & Err.Number` / `Resume NextOne` | [1+2h53+] i 4 j 0 z 0 |
| r04 | `On Error GoTo H` / `For i = 1 To 3` / `For j = 1 To 3` / `s = s & i & j` / `If j = 2 Then Err.Raise 5` / `s = s & "+ "` / `Next` / `NextI:` / `z = z + 1` / `Next` / `GoTo Done` / `H:` / `s = s & "h "` / `Resume NextI` | [11+ 12h 21+ 22h 31+ 32h ] i 4 j 2 z 3 |
| r05 | `On Error GoTo H` / `c.Add 5` / `With c` / `.Add 6` / `Err.Raise 5` / `.Add 7` / `Skip:` / `.Add 8` / `End With` / `For Each v In c` / `s = s & v` / `Next` / `GoTo Done` / `H:` / `s = s & "h "` / `Resume Skip` | [h 568] i 0 j 0 z 0 |
| r06 | `On Error GoTo H` / `For i = 1 To 2` / `j = 0` / `Again:` / `j = j + 1` / `s = s & i & j & " "` / `If j < 3 Then Err.Raise 5` / `Next` / `GoTo Done` / `H:` / `Resume Again` | [11 12 13 21 22 23 ] i 3 j 3 z 0 |
| r07 | `On Error GoTo H` / `c.Add 5: c.Add 6: c.Add 7` / `For Each v In c` / `s = s & v` / `If v = 6 Then Err.Raise 5` / `s = s & "+"` / `NextOne:` / `z = z + 1` / `Next` / `GoTo Done` / `H:` / `s = s & "h"` / `Resume NextOne` | [5+6h7+] i 0 j 0 z 3 |
| r08 | `On Error GoTo H` / `Do` / `i = i + 1` / `s = s & i` / `If i = 2 Then Err.Raise 5` / `s = s & "+"` / `NextOne: Loop While i < 4` / `GoTo Done` / `H:` / `s = s & "h"` / `Resume NextOne` | [1+2h3+4+] i 4 j 0 z 0 |
| r09 | `On Error GoTo H` / `For i = 1 To 3` / `If i = 2 Then` / `s = s & "a"` / `Err.Raise 5` / `s = s & "b"` / `Skip:` / `s = s & "c"` / `End If` / `s = s & i` / `Next` / `GoTo Done` / `H:` / `s = s & "h"` / `Resume Skip` | [1ahc23] i 4 j 0 z 0 |
| r10 | `On Error GoTo H` / `For i = 1 To 3` / `If i = 2 Then` / `s = s & "a"` / `Err.Raise 5` / `s = s & "b"` / `Skip: End If` / `s = s & i` / `Next` / `GoTo Done` / `H:` / `s = s & "h"` / `Resume Skip` | [1ah23] i 4 j 0 z 0 |
| r11 | `On Error GoTo H` / `For i = 1 To 4` / `s = s & i` / `If i = 2 Or i = 3 Then Err.Raise 5` / `s = s & "+"` / `NextOne:` / `z = z + 1` / `Next` / `GoTo Done` / `H:` / `s = s & "h" & Err.Number` / `Resume NextOne` | [1+2h53h54+] i 5 j 0 z 4 |
| r12 | `On Error GoTo H` / `While i < 3` / `i = i + 1` / `s = s & i` / `If i = 2 Then Err.Raise 5` / `s = s & "+"` / `NextOne: Wend` / `GoTo Done` / `H:` / `s = s & "h"` / `Resume NextOne` | [1+2h3+] i 3 j 0 z 0 |

- **`GoTo` reaches a label in its own block and in any block around it.** The loop carries on with its counter as it was, a For Each with the next item, and a With with its object.
- **`Resume` reaches a label in any block the error came out of,** and enters it again the same way. The inner blocks are left (r04).
- **A label alone on the line above `Next`, or on the `Next`, `Loop`, `Wend` or `End If` line itself,** ends the pass, or the If, for `Resume` as for `GoTo`.
- **An error raised after such a `Resume` is trapped again** by the same handler (r11).

**Measured earlier the same day, with fewer programs,** and not run by HexIDE yet (#8062): VB6 also jumps into a block from outside it, and from one Case or branch to another. A `GoSub` finds its routine inside a loop, and `On Error GoTo` a label inside one.
