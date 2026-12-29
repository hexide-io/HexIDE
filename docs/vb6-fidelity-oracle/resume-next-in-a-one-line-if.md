## An error in a one-line If under Resume Next (2026-12-26, #9036, `/make`, native and p-code, SP6)

**The question.** `If Len(sOld) Then Kill sOld: FileCopy sNew, sOld` under `On Error Resume Next`: does VB6 copy when `Kill` fails? HexIDE left the whole line and didn't.

**The answer: it copies.** The next statement on the line runs, as the next one of a block does, in the Then part and in the Else part, whatever raised the error.

37 lines, each in a Sub of its own under `On Error Resume Next`, native and p-code alike. `A`, `B` and `C` log their letter, `Bad` is a Sub that raises 5, `BadF` a Function that does. `y` is 0, `Nob` is Nothing, `c1` is an object whose property `P` raises 5. `/` is a line break, and `end` is logged after the lines.

| Lines | Logged |
|---|---|
| `10 If True Then Bad: LogErl: Bad: LogErl` | erl 10 err 5, erl 10 err 5, end |
| `10 If True Then A / 20 If True Then Bad: LogErl Else B / 30 LogErl` | A, erl 20 err 5, erl 20 err 5, end |
| `10 A: If True Then Bad: LogErl` | erl 10 err 5, end |
| `10 If True Then A: _ / Bad: LogErl` | A, erl 10 err 5, end |
| `10 If True Then If True Then Bad: LogErl / LogErl` | erl 10 err 5, erl 10 err 5, end |
| `If True Then On Error GoTo 0: On Error Resume Next: Bad: B` | B, end |
| `On Error GoTo 0 / If True Then On Error Resume Next: Bad: B / Bad: C` | B, C, end |
| `If True Then On Error GoTo h: Bad: B / C / Exit Sub / h: Log 'h': Resume Next` | h, B, C |
| `If True Then Bad: Err.Clear: LogErr: Bad: LogErr` | err 0, err 5, end |
| `If True Then Bad: LogErr: A: LogErr` | err 5, A, err 5, end |
| `If True Then A: Bad: A / LogErr` | A, A, err 5, end |
| `If True Then Bad: Exit Sub / A` | nothing |
| `For i = 1 To 2 / If True Then Bad: Exit For / A / Next / Log 'i' & i` | i1, end |
| `Do / i = i + 1: If i > 3 Then Exit Do / If True Then Bad: Exit Do / A / Loop / Log 'i' & i` | i1, end |
| `If True Then Bad: GoTo x / A / x: B` | B, end |
| `If False Then A Else Bad: GoTo x / A / x: B` | B, end |
| `For i = 1 To 2 / If True Then Bad: If i = 1 Then Exit For / A / Next / Log 'i' & i` | i1, end |
| `Select Case 1: Case 1: Bad: B: Case Else: C: End Select` | B, end |
| `If True Then Select Case 1: Case 1: Bad: B: End Select: C` | B, C, end |
| `With c1: Bad: B: End With: C` | B, C, end |
| `If True Then With c1: Bad: B: End With: C` | B, C, end |
| `Do: i = i + 1: Bad: B: Loop While i < 2: C` | B, B, C, end |
| `If True Then Do: i = i + 1: Bad: B: Loop While i < 2: C` | B, B, C, end |
| `While i < 2: i = i + 1: Bad: B: Wend: C` | B, B, C, end |
| `If True Then / A: Bad: B: C / End If` | B, C, end |
| `For i = 1 To 2: If True Then Bad: B / Next / C` | B, B, C, end |
| `If True Then n = 1 / y: n = n + 7: Log 'n' & n` | n7, end |
| `If True Then Set o = Nob.X: B` | B, end |
| `If True Then n = BadF(1): B` | B, end |
| `If True Then Take BadF(1): B` | B, end |
| `If BadF(1) Then Bad: B Else C` | B, end |
| `If Not (1 / y) Then Bad: B Else C` | B, end |
| `If False Then A Else If True Then Bad: B Else C` | B, end |
| `If True Then If True Then If True Then Bad: B: Bad: C` | B, C, end |
| `Inner` | end |
| `If True Then c1.P = 1: B` | B, end |
| `If False Then A Else Bad: B: Bad` | B, end |

**What follows from them:**

- **A condition that raises runs the Then part** ([resume-next-into-a-block.md](resume-next-into-a-block.md)), and an error in there goes on to the next statement as well.
- **`Erl` is the number of the If's line** for every statement on it, on a line continued with `_` too.
- **`On Error` on the line counts from there on,** and `Exit Sub`, `Exit For`, `Exit Do` and `GoTo` after the error leave the line as they do without one.
- **An error in a Sub that has no handler** leaves that Sub: in `Inner` the rest of its own one-line If doesn't run.
- **`A: Bad: B: C` at the start of a line** has a label `A`, so that isn't a call.

## When a statement's temporary objects end

Under `On Error Resume Next`. `Mk(n)` makes an object whose `Class_Terminate` says `gone` and its number, with an `On Error Resume Next` of its own, `Take` says `t` and its argument's number, and `Fails` raises 11. The last word is `end` and `Err.Number`. VB6 SP6, p-code.

| Line | What it says |
|---|---|
| `If y Then Take New K1: Say 'B'` | t0 gone0 B end0 |
| `If y Then x = Mk(1).Ix: Say 'B': x = Mk(2).Ix: Say 'C'` | gone1 B gone2 C end0 |
| `If y Then Take Mk(1): If y Then Take Mk(2): Say 'B'` | t1 gone1 t2 gone2 B end0 |
| `If Not y Then Say 'A' Else Take Mk(1): Say 'B'` | t1 gone1 B end0 |
| `If y Then Take Mk(1) Else Say 'A'` | t1 gone1 end0 |
| `If Mk(1).Ix = 1 Then Take Mk(2): Say 'B'` | gone1 t2 gone2 B end0 |
| `If y Then x = Fails(Mk(1)): Say 'B'` | gone1 B end11 |
| `If y Then x = Fails(Mk(1)): Say 'n' & Err.Number: Take Mk(2): Say 'n' & Err.Number` | gone1 n11 t2 gone2 n0 end0 |
| `If y Then Set o = Mk(1): Say 'B': Set o = Mk(2): Say 'C'` | B gone1 C end0 gone2 |
| `If y Then Mk 1: Say 'B'` | gone1 B end0 |
| `If y Then With Mk(1): Say 'w': End With: Say 'B'` | w gone1 B end0 |
| `If y Then For x = Mk(1).Ix To 2: Say 'f' & x: Next: Say 'B'` | gone1 f1 f2 B end0 |
| `For x = 1 To 2: If y Then Take Mk(x): Say 'B' / Next` | t1 gone1 B t2 gone2 B end0 |
| `If y Then Take Mk(1): Exit Sub / Say 'never'` | t1 gone1 |
| `If y Then Take Mk(1): GoTo z / Say 'never' / z: Say 'z'` | t1 gone1 z end0 |

- **Each statement's temporary objects end with that statement,** before the next one on the line runs.
- **They end before the statement's error counts,** so a `Class_Terminate` with an `On Error` of its own doesn't take the number away. `If y Then Set a(5) = New K1` leaves 9, as it does without the `If`, whatever the `Class_Terminate` does: 50 lines asked, with one that does nothing, calls a procedure, sets an `On Error`, clears `Err` or raises an error itself.
- **Native code differs in one thing:** after `x = Fails(Mk(1))` it's 0. HexIDE does what p-code does.
- **Not the same in HexIDE:** a temporary in a header, `If Mk(1).Ix = 1 Then` or `For x = Mk(1).Ix To 2`, ends after the whole statement and not before the body ([#9040](https://github.com/hexide-io/HexIDE/issues/9040)).
