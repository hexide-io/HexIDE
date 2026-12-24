## A breakpoint on a procedure's End line or its header (2026-10-26, #2172, IDE)

**The question.** In HexIDE, a breakpoint on a procedure's `End Sub` line was accepted and never paused the run. Does a
breakpoint there pause VB6's IDE, and where does a step from a procedure's last statement stop?

**The probe.** VB6.EXE 6.00.8176 SP6, the IDE, in the guest's console session through the agent ("Reaching the VB6
*IDE*, not just the compiler" in the README). The project is a Standard EXE whose Form1 holds the code below. Each
procedure appends a line to `log.txt` through `L`, so the log shows how far the program got at each pause. Lines 1 to 10 are `Option Explicit` and `L`.
Breakpoints were set with F9 on lines counted from `Option Explicit` as line 1, as the numbers in the comments below
give them. The run was started with F5 and continued with F5 at each pause. At each pause the
IDE's title, the log and a screenshot were recorded. The IDE's toolbar shows the caret's line as "Ln n, Col 1", and a
pause puts the caret on the line it stops at. This is IDE behaviour, so there is no native or p-code build to compare.

```vb
Private Sub Form_Load()           ' 11
    L "before"
    Helper                        ' 13
    L "after helper"              ' 14
    Dim x As Long                 ' 15
    x = F()                       ' 16
    L "after f " & x              ' 17
    x = P
    L "after p " & x
    Helper2
    L "after helper2"
End Sub                           ' 22

Private Sub Helper()              ' 24
    L "in helper"                 ' 25
End Sub                           ' 26

Private Function F() As Long      ' 28
    L "in f"
    F = 1                         ' 30
End Function                      ' 31

Private Property Get P() As Long  ' 33
    L "in p"
    P = 2
End Property                      ' 36

Private Sub Helper2()             ' 38
    Dim y As Long                 ' 39
    y = 3
    L "in helper2 " & y
End Sub
```

**Breakpoints on lines 26, 31, 36, 22, 38 and 39.**

| Pause | Highlighted line | The log so far |
|---|---|---|
| 1 | 26, Helper's `End Sub` | `before`, `in helper` |
| 2 | 31, `End Function` | … `after helper`, `in f` |
| 3 | 36, `End Property` | … `after f 1`, `in p` |
| 4 | 38, `Private Sub Helper2()` | … `after p 2` |
| 5 | 22, Form_Load's `End Sub` | … `in helper2 3`, `after helper2` |
| then | | the run carried on, title `[run]` |

- **A breakpoint on `End Sub`, `End Function` or `End Property` pauses the run** after the procedure's last statement and
  before it returns. The line is highlighted as the next statement, and the caller's next line hasn't run.
- **A breakpoint on a procedure's declaration line pauses on entry,** with the declaration highlighted, before the
  first statement of the body runs.
- **F9 on a `Dim` line is refused** with a message box captioned "Microsoft Visual Basic": "Breakpoint not allowed on
  this line", with OK and Help. No breakpoint is set.

**Stepping onto the End line.** A second run had breakpoints on line 25, Helper's only statement, and line 30, `F = 1`.
At each pause it pressed Step Over (Shift+F8) twice:

| From | First Shift+F8 | Second Shift+F8 |
|---|---|---|
| line 25, `L "in helper"` | line 26, `End Sub` | line 14, the caller's next line |
| line 30, `F = 1` | line 31, `End Function` | line 17, the caller's next line |

So a step from a procedure's last statement stops on its `End` line, and the step after that returns to the caller and
stops on the caller's next statement. It doesn't stop on the calling line again, even when the call is part of an
assignment, as in `x = F()`.

### In HexIDE

The debugger's gate runs before each statement of a procedure's body, and a procedure's declaration line and its End line
aren't statements. So neither can pause:
- The `End Sub` breakpoint is #2172, found on a live run.
- A breakpoint on a declaration line is accepted and, going by the code, never hit either.
- A step from the last statement goes straight to the caller (debugger divergence D20).

## The lines that close a block, or divide it (2026-12-24, IDE, SP6)

**The question.** Does the VB6 IDE stop on `Next`, `Loop`, `Wend`, `Else`, `ElseIf`, `Case`, `End If`, `End Select` and `End With`, for F8 and for a breakpoint?

**The probe.** VB6.EXE's IDE on Win10-C, driven with keys in the console session. One program with every kind of block. At each stop the line under the caret was copied as text, so each line ends in
its own number. One case pressed F8 fifty-two times. The other set a breakpoint with F9 on all 17 closing and dividing lines, and pressed F5 at each pause. This is IDE behaviour, so there's no
native or p-code build to compare.

```vb
Option Explicit
Sub Main() 'L2
    Dim i As Integer, n As Integer, c As New Collection, v As Variant 'L3
    c.Add 1 'L4
    For i = 1 To 2 'L5
        n = n + 1 'L6
    Next i 'L7
    For Each v In c 'L8
        n = n + 10 'L9
    Next v 'L10
    Do While n < 14 'L11
        n = n + 1 'L12
    Loop 'L13
    Do 'L14
        n = n + 1 'L15
    Loop Until n > 14 'L16
    While n < 16 'L17
        n = n + 1 'L18
    Wend 'L19
    If n = 16 Then 'L20
        n = 20 'L21
    ElseIf n = 7 Then 'L22
        n = 8 'L23
    Else 'L24
        n = 9 'L25
    End If 'L26
    If n = 0 Then 'L27
        n = 1 'L28
    ElseIf n = 20 Then 'L29
        n = 30 'L30
    End If 'L31
    If n = 0 Then 'L32
        n = 1 'L33
    Else 'L34
        n = 40 'L35
    End If 'L36
    Select Case n 'L37
        Case 1 'L38
            n = 2 'L39
        Case 40 'L40
            n = 50 'L41
        Case Else 'L42
            n = 3 'L43
    End Select 'L44
    With c 'L45
        n = .Count 'L46
    End With 'L47
    If n = 1 Then n = 60 Else n = 61 'L48
    n = 70 'L49
End Sub 'L50
```

**F8 stopped on these lines, in this order:**

> 2, 4, 5, 6, **7**, 6, **7**, 8, 9, **10**, 11, 12, **13**, 11, 12, **13**, 11, 14, 15, **16**, 17, 18, **19**, 17, 20, 21, **26**, 27, **29**, 30, **31**, 32, **34**, 35, **36**, 37, **38**, **40**, 41, **44**, 45, 46, **47**, 48, 48, 49, 50

**The breakpoints paused at** 7, 7, 10, 13, 13, 16, 19, 26, 29, 31, 34, 36, 38, 40, 44 and 47: each of those lines, each time F8 would stop there. Lines 22, 24 and 42 weren't reached.

- **Every closing line is a stop,** `Loop Until` included, and so is `Do` by itself.
- **After `Next` it goes to the first line of the loop's body,** not to the `For`. After `Loop` and `Wend` it goes back to the `Do While` or `While`, once more when that ends the loop.
- **A taken branch ends at `End If`,** without stopping on the `ElseIf` or `Else` after it. Not taken, it stops on each `ElseIf` it tries, and on the `Else`.
- **`Select Case` stops on each `Case` it tries,** and then at `End Select`.
- **A one-line `If` is two stops,** one for the test and one for the part that runs.
- **F9 is taken on all 17,** with no message.

**In HexIDE** none of the 17 breakpoints paused: the program ran to its end. A step passes over those lines too.

## Ctrl+Break in a loop with nothing in it (2026-12-24, IDE, SP6)

**The question.** A `Do` and a `Loop` with nothing between them run for ever. Does Ctrl+Break stop them, and on which line?

**The probe.** VB6.EXE's IDE on Win10-B, driven with keys in the console session: F5, 1.5 seconds, Ctrl+Break, and a picture. One run. This is IDE behaviour, so there's no native or p-code build
to compare.

```vb
Sub Main()
    Dim i As Long
    i = 1
    Do
    Loop
End Sub
```

**It stopped, in break mode, with the arrow on `Loop`.** The arrow wasn't seen on `Do`, but one run can't say that it never is.
