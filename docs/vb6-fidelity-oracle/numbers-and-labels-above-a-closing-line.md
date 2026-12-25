## Numbers and labels above a block's closing line: jumps to them, and `Erl` (2026-12-25, #8739, `/make`, native and p-code, SP6)

**The question.** `17` stands alone on its line, and the next line is `End If`, `Next` or `Loop`. Can a `GoTo` reach it from inside the block, and from above it? What does `Erl` say afterwards? This goes on from
`a-line-number-on-a-closing-or-middle-line-of-a-block.md`, which didn't run any jump.

**The probe.** VB6 SP6 `/make`, each EXE run on the Win10 guest on 2026-12-25 (hexide-vb6). 85 programs, one shape each, and 38 rows in one more. Native code and p-code agree everywhere, and every shape builds.

**From above the block.** Each was tried in three ways: `17` alone above the closing line, `87:` in front of it, and `10` alone above `Skip:` in front of it. All three did the same.

| The jump goes to | Then |
|---|---|
| `End If` (condition true or false), `End With`, `End Select` | on behind the block |
| `Else`, `ElseIf n = 0`, `Case Else` | on behind the block: neither the branch nor the condition is run |
| `Loop While i < 3`, `Loop` under `Do While i < 3`, `Wend`, with `i` 0 | **the loop goes on as if it had been running:** its condition is asked, and the body runs three times |
| `Loop Until i = 2` | the same, twice |

**From inside the block,** in a `For` of three rounds that jumps in the second:

| Lines | |
|---|---|
| `10`, then `Next`; `10:`, then `Next`; `10`, a blank line or a comment, then `Next`; `10`, then `Skip: Next`, jumping to either | the rest of the round is skipped and the third one runs |
| `10`, then `ElseIf`, `Else` or `Case 2`; `10`, then `Skip: Else` | out of the block |

**At a procedure's end:** `GoTo 90` with `90` and then `End Sub`, with `90: End Sub`, `90 End Sub` and `Fin: End Sub`, leaves it. The same goes for a Function and a Property Get, which keep the value set before the jump.

**A block with nothing in it but a number or a label** builds and runs: `10`; `Skip:`; `10` and `20`; `10` and `Skip:`, on one line or two. Tried in `If`, `Else`, `For`, `Do`, `While`, `With` and `Select Case`. A `For` makes all its rounds.

**`Erl` afterwards.** An error on a later line without a number of its own has the last number the program came past:

| The number stands | `Erl` |
|---|---|
| `20 End If`, `20: End If`, or `20` alone above it; the block was run | 20 |
| `20 End If`, and the condition was False | 20 |
| `20 Next`, or `20` above `Next`; `20 Next` when the loop made no round | 20 |
| `20 Loop While`, `20 Wend`, `20 End With` | 20 |
| `20 Else`, reached from the end of the Then part; and inside the Else part | 20 |
| `20 ElseIf`, whose condition was False; `20 Case 2`, passed over for Case 3 | 20 |
| `20 End Select`, with no Case matched | 20 |
| `20 End If` behind an `Exit For`, then `30 Next` | **30,** so `Exit For` comes past `Next` and not past the `End If` |

- **So it's the text's order that counts, not what was run:** `Erl` is the nearest number above the failing line. (discriminating: `20 Next` of a loop with no round gives 20; rules out counting only lines that ran)

**HexIDE** at `6b3fbd8ec` ends the program at a jump to a number alone above a closing line, and `Erl` misses such a number (#8739).

**Not measured:** a jump from above to `Next`, which has no loop to go on with; `On Error GoTo` such a number.
