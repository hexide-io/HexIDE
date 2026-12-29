## Several statements on one line under `On Error Resume Next` (2026-12-26, native and p-code, SP6)

**The question.** When a statement raises an error and others follow it on the same line, which statement is the next one? In a one-line `If`, and in a loop written on one line?

**The probe.** `L "x"` logs its letter, `Bad` stands for `Err.Raise 5` or `1 \ y` with y 0, and `Q` is a Sub that handles its own error and logs q. Each line runs in a Sub of its own, and `end` is logged behind it.

### In a one-line `If`

| The line | Logged |
|---|---|
| `If True Then Bad: L "b"` | b end |
| `If True Then L "a": Bad: L "b": L "c"` | a b c end |
| `If True Then L "a": Bad: L "b" Else L "e"` | a b end |
| `If False Then L "a" Else L "e": Bad: L "f"` | e f end |
| `If True Then If True Then L "a": Bad: L "b" Else L "e"` | a b end |
| `If n = 1 \ y Then L "a": L "b" Else L "e": L "f"` | a b end |
| `If True Then L "a": Q: L "b"` | a q b end |

**The next statement is the next one on the line,** in the `Then` part and in the `Else` part. After the last one of a part it's the next line. An error in the condition goes on with the `Then` part, as in [a block](resume-next-into-a-block.md). 38 of 39 such lines are the same in both builds, whatever raised the error: a division, `CInt("x")`, `Kill`, an index out of range, a method of Nothing, a Sub or a Function. The one that isn't holds a loop.

### In a loop on one line, p-code differs

| The loop | P-code | Native code |
|---|---|---|
| `For i = 1 To 3: L "b" & i: Bad: Next` | b1 end | b1 b2 b3 end |
| the same, then `: L "same line"` | b1 same line end | b1 b2 b3 same line end |
| the same with `L "c"` between `Bad` and `Next` | b1 c b2 c b3 c end | b1 c b2 c b3 c end |
| the same with `Bad::` before `Next` | b1 b2 b3 end | b1 b2 b3 end |
| `For i = 1 To 3`, then `L "b" & i`, then `Bad: Next`, on three lines | b1 b2 b3 end | b1 b2 b3 end |
| `For i = 1 To 3: L "b" & i: Bad`, `Next` on the line below | b1 b2 b3 end | b1 b2 b3 end |
| `For Each v In a: L "b" & v: Bad: Next` | b1 end | b1 b2 b3 end |
| `Do While k < 3: k = k + 1: L "b" & k: Bad: Loop` | b1 end | b1 b2 b3 end |
| `While k < 3: k = k + 1: L "b" & k: Bad: Wend` | b1 end | b1 b2 b3 end |

**In p-code, an error in the last statement before `Next`, `Loop` or `Wend` ends the loop, if the whole loop stands on one line.** VB6 goes on behind the loop, on the same line if there's more. The counter keeps its value, and a `For Each`'s variable its element. Native code goes round again. (discriminating: a line break anywhere in the loop, a statement in between, or an empty one, `::`, and p-code goes round too.)

- **In two loops on one line** the inner one ends at its error. With `Next: Next` or `Next i, j` side by side both end.
- **With `On Error GoTo` and `Resume Next` in the handler** it's the same.
- A `Bad` that isn't the last statement makes no difference between the two.

**HexIDE goes with native code here, on purpose.** Where the two builds differ it follows p-code otherwise. This program shows why not here:

```vb
Private Sub Main()
    Dim i As Long, n As Long
    On Error Resume Next
    For i = 1 To 3: n = n + 1: Err.Raise 5: Next
    Debug.Print n, i          ' p-code: 1  1     native code: 3  4
End Sub
```

With `Next` on a line of its own both give 3 and 4. So p-code drops the rest of the loop because of how the line is laid out, while native code does what the program says. No program can want the first.

### Checked with random programs

1,076 random Subs of nested blocks, errors, `Exit`, `GoTo` and `GoSub`, in random layouts: statements joined with colons, one-line `If`s and loops, lines continued with ` _`, comments, line numbers. The two builds differ in 159 of them. Some of that is the rule above, and the rest wasn't sorted: p-code and native code also differ in [the order of a `For`'s limits](resume-next-into-a-block.md).

**Two things VB6 doesn't compile,** both "Syntax error":
- a block `If` that doesn't begin its line: `L "a": If x Then` with the block on the lines below;
- `Else` straight after a loop in a one-line `If`: `If x Then For i = 1 To 2: L "b": Next Else L "e"`.
