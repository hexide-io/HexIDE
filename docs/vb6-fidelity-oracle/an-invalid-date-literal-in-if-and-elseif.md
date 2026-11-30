## An invalid date literal in `#If` and `#ElseIf` (2026-11-30, #5877, SP6)

**Since explained, in the section below:** the directive line isn't dropped. It stops being a directive and stays as an
ordinary line, and that holds for any directive whose expression doesn't parse.

**What resisted explanation.** In a `#Const` at module level, a date literal that names no date, such as `#31/2/1999#`, is "Expected:
expression" at the `#Const` line. In `#If` or `#ElseIf` it isn't an error at that line at all: the directive is dropped,
as if it weren't there. The obvious guess, the same message as `#Const`, is wrong. No rule we'd defend says why.

**Measured on vb6.exe 6.00.9782 (SP6)** in the oracle VM on 2026-11-30. Each row is a module of its own in a Standard EXE
with `Startup="Sub Main"`. It was written to the VM with CRLF line endings, and built with `/make` twice: as native code
(`CompilationType=0`) and as p-code (`CompilationType=-1`). Every row gave the same answer both ways.

| Probe, inside `Sub Main` | vb6.exe |
|---|---|
| `#If #31/2/1999# Then` / `Debug.Print 1` / `#End If` | **"An # ElseIf, # Else, or # EndIf must be preceded by an # If clause"**, at the `#End If` line |
| `#If 1 = #31/2/1999# Then` / `Debug.Print 1` / `#End If` | the same, at the `#End If` line |
| `#If 0 Then` / `#ElseIf #31/2/1999# Then` / `Debug.Print 1` / `#End If` | **builds** |
| `#Const S = #31/2/1999#` (for comparison). **Corrected 2026-11-30:** this one was at module level, above `Sub Main`, not inside it as the heading says. Inside `Sub Main` it is "Syntax error"; see the section below | "Expected: expression", at the `#Const` line |

The first two read as though the `#If` line were never a directive, which leaves `#End If` without its `#If`. The `#ElseIf`
row is consistent with that: with its line dropped, `#If 0` … `#End If` is complete, and `Debug.Print 1` is inactive.
That's a reading of three rows, not a rule. Whether the dropped line is also dropped from the code, rather than parsed
as a statement, rests only on the error naming the `#End If` line, not the `#If` line.

```vb
Attribute VB_Name = "Module1"
Option Explicit

Sub Main()
#If #31/2/1999# Then
    Debug.Print 1
#End If
End Sub
```

**Not measured:** what an invalid literal does in a project's conditional arguments (`CondComp=`).

## Explained: a directive whose expression doesn't parse is an ordinary line (2026-11-30, #5884, SP6)

**What this overturns.** The section above read its three rows as "the directive line is dropped". It isn't dropped:
it stops being a directive and stays in the module as an ordinary line. The rule isn't specific to dates. Any `#If`,
`#ElseIf` or `#Const` whose expression doesn't parse behaves the same way, whether it holds a date literal that names no
day, like `#31/2/1999#`, or an incomplete expression, like `1 +`. So VB6 treats an invalid date literal as text that
doesn't parse, not as a value that fails to evaluate.

**What follows, measured:**
- **In active code, the line is a syntax error:** "Syntax error" inside a procedure, and "Expected: expression" at
  module level. Those are the messages any unparsable line gets in each place.
- **In an inactive branch,** the line is never parsed, so the module builds.
- **The line opens nothing.** An `#Else` or `#End If` after it has no `#If`, and that error is reported first, at its
  own line. It is reported even when the unparsable line sits inside an inactive branch.

**Measured on vb6.exe 6.00.9782 (SP6),** as the section above was, on 2026-11-30. Each row is a module of its own,
built with `/make` as native code and as p-code, and every row gave the same answer both ways. Line numbers are VB6's:
counted from 0, leaving out the `Attribute` line, so `Option Explicit` is line 0 and `Sub Main()` line 2.

| Module body, after `Option Explicit` and a blank line | vb6.exe |
|---|---|
| `Sub Main()` / `#If #31/2/1999# Then` / `Debug.Print 1` / `End Sub`, with no `#End If` | **"Syntax error", line 3: the `#If` line itself** |
| `Sub Main()` / `#If #31/2/1999# Then` / `Debug.Print 1` / `#Else` / `Debug.Print 2` / `#End If` / `End Sub` | "An # Else clause must be preceded by an # If", line 5 |
| `Sub Main()` / `#If 1 Then` / `Debug.Print 1` / `#ElseIf #31/2/1999# Then` / `Debug.Print 2` / `#End If` / `End Sub` | **"Syntax error", line 5: the `#ElseIf` line**, in the active branch |
| `Sub Main()` / `#If 0 Then` / `#ElseIf #31/2/1999# Then` / `This Is Not Code ((` / `#End If` / `End Sub` | builds: both lines are in the inactive branch |
| `Sub Main()` / `#If 0 Then` / `This Is Not Code ((` / `#ElseIf #31/2/1999# Then` / `This Is Not Code ((` / `#Else` / `Debug.Print 3` / `#End If` / `End Sub` | builds |
| `#If #31/2/1999# Then`, at module level, with no `#End If`, then `Sub Main()` / `End Sub` | **"Expected: expression"**, line 2 |
| `Sub Main()` / `#If 1 + Then` / `Debug.Print 1` / `#End If` / `End Sub` | "An # ElseIf, # Else, or # EndIf must be preceded by an # If clause", line 5: the same as an invalid date |
| `Sub Main()` / `#If 1 + Then` / `Debug.Print 1` / `End Sub` | "Syntax error", line 3 |
| `#If 1 + Then`, at module level, then `Sub Main()` / `End Sub` | "Expected: expression", line 2 |
| `#Const S = 1 +`, at module level | "Expected: expression", line 2 |
| `Sub Main()` / `#Const S = #31/2/1999#` / `End Sub` | **"Syntax error"**, line 3, where the same line at module level is "Expected: expression" |
| `Sub Main()` / `#Const S = 1 +` / `End Sub` | "Syntax error", line 3 |
| `#If 0 Then` / `#Const S = #31/2/1999#` / `#End If`, at module level | **builds** |
| `Sub Main()` / `#If 1 Then` / `#If #31/2/1999# Then` / `Debug.Print 1` / `#End If` / `End Sub` | "Syntax error", line 4: the inner line, while the `#End If` closes `#If 1` |
| `Sub Main()` / `#If 0 Then` / `#If #31/2/1999# Then` / `Debug.Print 1` / `#End If` / `#End If` / `End Sub` | "An # ElseIf, # Else, or # EndIf must be preceded by an # If clause", line 7: the inner line opened nothing, even when inactive |
| `Sub Main()` / `#If #12/31/1999# Then` / `This Is Not Code ((` / `#End If` / `End Sub` (the control: a valid date) | "Syntax error", line 4: the branch is active |

**So the section above's rows read differently now.** `#If #31/2/1999# Then` … `#End If` refuses at the `#End If`
because the orphan is reported before the `#If` line is parsed as code. The `#ElseIf` row builds because its line sits
in `#If 0`'s inactive branch. And `#Const S = #31/2/1999#` is "Expected: expression" in
[Which number of a date literal is the month](file-number-hashes-and-date-literals.md) only because that probe put it at
module level.

**A stray directive, for comparison** (the same session and builds). The second table row above, an orphaned `#Else`,
gives a message of its own. So does a plain stray `#Else`, and a stray `#ElseIf` has a third:

| Module body | vb6.exe |
|---|---|
| `Sub Main()` / `#Else` / `Debug.Print 1` / `End Sub` | "An # Else clause must be preceded by an # If", line 3 |
| `#Else` at module level, then `Sub Main()` / `End Sub` | "An # Else clause must be preceded by an # If", line 2 |
| `Sub Main()` / `#ElseIf 1 Then` / `Debug.Print 1` / `End Sub` | "An # ElseIf must be preceded by an # If or # ElseIf and followed by an # Else or # EndIf", line 3 |
| `Sub Main()` / `#End If` / `End Sub` | "An # ElseIf, # Else, or # EndIf must be preceded by an # If clause", line 3 |

These are VB6's messages for a `#Else` after a `#Else`, and for an `#ElseIf` after a `#Else`. It uses them for the stray
case too.

**Not measured:** a project's conditional arguments (`CondComp=`) holding an unparsable expression.
