## An invalid date literal in `#If` and `#ElseIf` (2026-11-30, #5877, SP6)

**What resisted explanation.** In a `#Const`, a date literal that names no date, such as `#31/2/1999#`, is "Expected:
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
| `#Const S = #31/2/1999#` (for comparison) | "Expected: expression", at the `#Const` line |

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
