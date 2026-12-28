# A Variant For counter that is its own limit or step (2026-12-24, `/make`, SP6)

`For v = 1 To v`, and what a header that raises leaves behind. Issue [#8420](https://github.com/hexide-io/HexIDE/issues/8420).

**How it was measured:** 687 loops, each built as native code and as p-code, Windows 10, en-GB. Each ran under `On Error Resume Next` with the body
`n = n + 1: If n > 6 Then Exit For`, and then gave `Err.Number`, the turns, and the counter's type and value. Random programs run through VB6 and
HexIDE found the first of them.

## The start is stored before the limit and the step are read as numbers

Each cell is the turns, then what the counter is left as. A number in bold is the error. The column is what `v` held before the loop.

| `For v = ` | Integer 3 | `"3"` | Byte 3 | 3.7 | Long 3 | True | Empty | `"x"` | Null |
|---|---|---|---|---|---|---|---|---|---|
| `1 To v` | 1, Integer 2 | 1, Double 2 | 1, Integer 2 | 1, Double 2 | 1, Long 2 | 1, Integer 2 | 1, Integer 2 | 1, Double 2 | **92**, 1, Null |
| `1 To (v)` | 1, Integer 2 | 1, Double 2 | 1, Integer 2 | 1, Double 2 | 1, Long 2 | 1, Integer 2 | 1, Integer 2 | 1, Double 2 | **92**, 1, Null |
| `1 To v + 0` | 3, Integer 4 | 3, Double 4 | 3, Integer 4 | 3, Double 4 | 3, Long 4 | 0, Integer 1 | 0, Integer 1 | **92**, 1, String x | **92**, 1, Null |
| `1 To v Step v` | 1, Integer 2 | 1, Double 2 | 1, Integer 2 | 1, Double 2 | 1, Long 2 | 1, Integer 2 | 1, Integer 2 | 1, Double 2 | **92**, 1, Null |
| `v To 5 Step v` | 1, Integer 6 | 1, Double 6 | 1, Integer 6 | 1, Double 7.4 | 1, Long 6 | 0, Integer -1 | 7, Integer 0 | **92**, 1, String x | **92**, 1, Null |
| `1 To 5 Step v` | 5, Integer 6 | 5, Double 6 | 5, Integer 6 | 5, Double 6 | 5, Long 6 | 5, Integer 6 | 5, Integer 6 | 5, Double 6 | **92**, 1, Null |
| `5 To 1 Step v` | 0, Integer 5 | 0, Double 5 | 0, Integer 5 | 0, Double 5 | 0, Long 5 | 0, Integer 5 | 0, Integer 5 | 0, Double 5 | **92**, 1, Null |
| `-2 To v` | 1, Integer -1 | 1, Double -1 | 1, Integer -1 | 1, Double -1 | 1, Long -1 | 1, Integer -1 | 1, Integer -1 | 1, Double -1 | **92**, 1, Null |
| `-2 To 4 Step v` | 0, Integer -2 | 0, Double -2 | 0, Integer -2 | 0, Double -2 | 0, Long -2 | 0, Integer -2 | 0, Integer -2 | 0, Double -2 | **92**, 1, Null |
| `"1" To v` | 1, Double 2 | 1, Double 2 | 1, Double 2 | 1, Double 2 | 1, Double 2 | 1, Double 2 | 1, Double 2 | 1, Double 2 | **92**, 1, Null |
| `1.5 To v` | 1, Double 2.5 | 1, Double 2.5 | 1, Double 2.5 | 1, Double 2.5 | 1, Double 2.5 | 1, Double 2.5 | 1, Double 2.5 | 1, Double 2.5 | **92**, 1, Null |
| `CByte(1) To v` | 1, Integer 2 | 1, Double 2 | 1, Byte 2 | 1, Double 2 | 1, Long 2 | 1, Integer 2 | 1, Byte 2 | 1, Double 2 | **92**, 1, Null |
| `1& To v` | 1, Long 2 | 1, Double 2 | 1, Long 2 | 1, Double 2 | 1, Long 2 | 1, Long 2 | 1, Long 2 | 1, Double 2 | **92**, 1, Null |
| `v To v Step -1` | 1, Integer 2 | 1, Double 2 | 1, Integer 2 | 1, Double 2.7 | 1, Long 2 | 1, Integer -2 | 1, Integer -1 | **92**, 1, String x | **92**, 1, Null |
| `CDec(1) To v` | 1, Date 01/01/1900 | 1, Date 01/01/1900 | 1, Date 01/01/1900 | 1, Date 01/01/1900 | 1, Date 01/01/1900 | 1, Date 01/01/1900 | 1, Date 01/01/1900 | 1, Date 01/01/1900 | **92**, 1, Null |

- **`1 To v` runs once, whatever `v` held.** By the time the limit is a number, `v` is already 1. So is a step: `1 To 5 Step v` counts by 1.
- **Brackets change nothing. `v + 0` does,** since it's worked out before the start is stored. (discriminating: `1 To (v)` and `1 To v + 0`)
- **The loop's type comes first,** from what the three were before anything is stored. With `v = "3"` or 3.7 the loop counts in Doubles, with a Long in Longs.
- **It isn't about the name.** The same goes for a Type's Variant field (`For u.v = 1 To u.v`), an array's Variant element, a module's Variant, and two
  `ByRef` parameters given one variable: `Cnt(v, v)` runs once and `Cnt(v, (v))` three times.
- **Only a Variant counter.** `For i = 1 To i` with an Integer 3 runs three times, and so do Byte, Long, Single, Double, Currency and Date counters.
- **`v To 5 Step v` with Empty** steps by 0 and never ends.

**The obvious guess was wrong:** that VB6 works out all three, then stores the start.

## In p-code, a Decimal start gives a Date

`For v = CDec(1) To v` leaves 01/01/1900, a Date, as p-code, and Decimal 2 as native code. It needs a limit of another type: `CDec(1) To CDec(2)` counts in
Decimals both ways. The two builds also differ for `CByte(1) To v` with `v` Empty: a Byte in p-code, and an Integer in native code.

## After an error in the header, under `On Error Resume Next`

The loop's body runs as the next statement, and then `Next` does. What it finds, with the counter at 3 before the loop:

| Header, on its first run | p-code | native |
|---|---|---|
| `For i = 1 To "x"`, `For i = 1 To Null` | the body once, and 1 is added | the body once, and nothing is added |
| `For i = 1 To 3 Step ""`, `Step Null` | the body once, `i` as it was | the body for ever, by 0 |
| the same with a Byte or a Double counter | the body once, as it was | the same as an Integer's |
| `For v = 1 To "x"`, `For v = 1 To 3 Step ""` | the body once, `v` is Double 1, then 92 at `Next` | the same |
| `For v = 1 To Null`, `Null To 1`, `Step Null` | the body once, `v` as it was, then 92 at `Next` | the same |

- **A limit isn't kept unless the step works out too.** With an Integer in p-code, `Step ""` leaves a limit of 0, so the loop ends at once
  where the counter is above 0. At 0 it goes on for ever, by 0: that's
  [measured on an older page](resume-next-into-a-block.md), whose rule 4 this narrows.
- **Null is 94, and text that is no number 13.** With a Variant counter Null raises before the start is stored, and text after it.

**When the same `For` ran properly before,** its limit and step are still there. In a loop round it, `k` being 1 and then 2:

| Inner loop | After `k = 1` | After `k = 2`, p-code | native |
|---|---|---|---|
| `For v = 1 To 3 Step IIf(k = 1, 1, "")` | 3 turns, `v` is 4 | 3 more, `v` is 4 | the same |
| `For v = 1 To IIf(k = 1, 3, "x")` | 3 turns, 4 | 3 more, 4 | 1 more, 2 |
| `For v = IIf(k = 1, 1, "x") To 3` | 3 turns, 4 | 1 more, 5 | the same |
| `For v = 1 To IIf(k = 1, 3, Null)`, and in the step | 3 turns, 4 | 1 more, 5 | the same |
| the same five with an Integer, Long or Byte counter | 3 turns, 4 | 1 more, 5 | the same |

**In HexIDE (#8420):** as p-code, in 656 of the 667 loops that VB6 compiles. Ten of the others are the Decimal starts and the Byte beside Empty, where HexIDE
does as native code. The last is `For l = 2147483646 To 2147483647`: after its error 6, p-code leaves `l` at -2147483648, and HexIDE at 2147483647, as native code
does. Before #8420 it was 514. **Not measured:** a limit that is a function changing the counter.
