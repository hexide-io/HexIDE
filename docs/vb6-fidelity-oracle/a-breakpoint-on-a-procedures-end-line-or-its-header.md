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

## The first and last lines of every kind of procedure (2026-12-24, IDE, SP6)

**The question.** Step Into was measured into a standard module's Sub, and a breakpoint on a declaration only on a form's Sub. Do a Function, a Property and a class's procedures stop there too?

**The probe.** VB6.EXE's IDE on Win10-C, driven with keys in the console session, as below. One run pressed F8 to the end. Another set breakpoints with F9 on lines 3, 5, 6, 8, 9, 11, 26 and 29 of the
module, and pressed F5 at each pause.

```vb
Option Explicit
Dim m As Long 'L2
Function F(ByVal k As Long) As Long 'L3
    F = k 'L4
End Function 'L5
Property Get P() As Long 'L6
    P = m 'L7
End Property 'L8
Property Let P(ByVal v As Long) 'L9
    m = v 'L10
End Property 'L11
Sub Main() 'L12
    Dim c As C1 'L13
    m = F(2) 'L14
    P = 3 'L15
    m = P 'L16
    Set c = New C1 'L17
    c.Go 'L18
    m = c.Twice(2) 'L19
    c.Size = 4 'L20
    m = c.Size 'L21
    Set c.Other = c 'L22
    Early 'L23
    Set c = Nothing 'L24
End Sub 'L25
Sub Early() 'L26
    If m > 0 Then Exit Sub 'L27
    m = 1 'L28
End Sub 'L29
```

The class C1:

```vb
Option Explicit
Private o As Object, n As Long 'C2
Private Sub Class_Initialize() 'C3
    n = 1 'C4
End Sub 'C5
Public Sub Go() 'C6
    n = 2 'C7
End Sub 'C8
Public Function Twice(ByVal k As Long) As Long 'C9
    Twice = 2 * k 'C10
End Function 'C11
Public Property Get Size() As Long 'C12
    Size = n 'C13
End Property 'C14
Public Property Let Size(ByVal v As Long) 'C15
    n = v 'C16
End Property 'C17
Public Property Set Other(ByVal v As Object) 'C18
    Set o = Nothing 'C19
End Property 'C20
Private Sub Class_Terminate() 'C21
    n = 0 'C22
End Sub 'C23
```

**F8 stopped on these lines, in this order:**

> L12, L14, **L3**, L4, **L5**, L15, **L9**, L10, **L11**, L16, **L6**, L7, **L8**, L17, **C3**, C4, **C5**, L18, **C6**, C7, **C8**, L19, **C9**, C10, **C11**, L20, **C15**, C16, **C17**, L21, **C12**, C13, **C14**,
> L22, **C18**, C19, **C20**, L23, **L26**, L27, L27, L24, **C21**, C22, **C23**, L25

**The breakpoints paused at** L3, L5, L9, L11, L6, L8 and L26.

- **The declaration and the `End` line of every procedure are stops,** for a Sub, a Function, and a Property Get, Let and Set, in a module and in a class. So are `Class_Initialize`'s at the `New` and `Class_Terminate`'s at the
  `Set c = Nothing`.
- **An `Exit Sub` leaves without stopping on `End Sub`.** Line 27 is two stops, and then the caller's next line, 24.
- **A breakpoint on any of those lines pauses there.**

A form's own procedures weren't in this probe.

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

**In HexIDE,** since #8254, F8 and the breakpoints stop where VB6's did, line for line. Before that none of the 17 breakpoints paused: the program ran to its end, and a step
passed over those lines too.

### The other ways through a block (2026-12-24, IDE, SP6)

**The question.** Which line comes next when a loop goes round, when no branch is taken, when a block is left early, and when an error under Resume Next enters one?

**The probe.** As above: F8 pressed 166 times, which ran the program once and then some of it again. Both times gave the same lines.

```vb
Option Explicit
Dim m As Integer
Function G(ByVal k As Integer) As Integer 'L3
    G = k 'L4
End Function 'L5
Sub Main() 'L6
    Dim i As Integer, j As Integer, n As Integer, z As Integer, c As New Collection, v As Variant 'L7
    Do 'L8
        n = n + 1 'L9
    Loop Until n = 2 'L10
    Do 'L11
        n = n + 1 'L12
        If n > 3 Then Exit Do 'L13
    Loop 'L14
    If n = 0 Then 'L15
        n = 1 'L16
    End If 'L17
    If n = 0 Then 'L18
        n = 1 'L19
    ElseIf n = 1 Then 'L20
        n = 2 'L21
    End If 'L22
    Select Case n 'L23
        Case 1 'L24
            n = 2 'L25
        Case 2, 3 'L26
            n = 4 'L27
    End Select 'L28
    For i = 5 To 1 'L29
        n = 9 'L30
    Next 'L31
    For i = 1 To 3 'L32
        Exit For 'L33
    Next 'L34
    For i = 1 To 2: n = n + 1: Next 'L35
    For i = 1 To 2 'L36
    Next 'L37
    For i = 1 To 2 'L38
        For j = 1 To 1 'L39
            n = n + 1 'L40
    Next j, i 'L41
    Do Until n > 0 'L42
        n = n + 1 'L43
    Loop 'L44
    If n > 0 Then n = 1: m = 2 'L45
    If n = 0 Then n = 1 'L46
    If n = 0 Then n = 1 Else n = 2: m = 3 'L47
    If n = 0 Then Else 'L48
    With c 'L49
    End With 'L50
    For Each v In c 'L51
        n = 1 'L52
    Next 'L53
    While n < 0 'L54
    Wend 'L55
    GoTo Inside 'L56
    If n = 0 Then 'L57
Inside: n = 5 'L58
    Else 'L59
        n = 6 'L60
    End If 'L61
    On Error Resume Next 'L62
    If 1 \ z = 1 Then 'L63
        n = 7 'L64
    End If 'L65
    For i = 1 To 2 'L66
        If i = 1 Then 'L67
            n = G(i) 'L68
        End If 'L69
    Next 'L70
    For i = 1 To 2 'L71
        Dim q As Integer 'L72
        n = 2 'L73
    Next 'L74
    For i = 1 To 2 'L75
        Dim r As Integer 'L76
    Next 'L77
    Do While n < 4: n = n + 1: Loop 'L78
    Select Case 1 'L79
        Case 1: n = 2 'L80
    End Select 'L81
    Do While 1 \ z = 1 'L82
        n = 3 'L83
        Exit Do 'L84
    Loop 'L85
    n = 99 'L86
End Sub 'L87
```

**F8 stopped on these lines, in this order:**

> 6, 8, 9, 10, 9, 10, 11, 12, 13, 14, 12, 13, 13, 15, 17, 18, 20, 22, 23, 24, 26, 28, 29, 32, 33, 35, 35, 35, 35, 35, 36, 37, 37, 38, 39, 40, 41, 41, 39, 40, 41, 41, 42, 45, 45, 45, 46, 47, 47, 47, 48, 49, 50, 51, 54, 56, 58, 61, 62, 63, 64, 65, 66, 67, 68, 3, 4, 5, 69, 70, 67, 69, 70, 71, 73, 74, 73, 74, 75, 77, 77, 78, 78, 78, 78, 78, 79, 80, 80, 81, 82, 83, 84, 86, 87

- **`Loop Until` goes back to the first line of the body,** as `Next` does, and not to the `Do`. So does a plain `Loop`.
- **A `For` or a `While` that doesn't run at all goes straight past its `Next` or `Wend`.** So does an `Exit For` or an `Exit Do`.
- **Where no branch is taken,** an `If` with no `Else` still stops on its `End If`, and a `Select Case` on its `End Select`.
- **A loop with nothing in it stops on its `Next`** each time round. So does one that holds only a `Dim`.
- **`Next j, i` is two stops,** one for each loop.
- **A `GoTo` into a branch** goes on to that `If`'s `End If`.
- **A condition that raises under Resume Next** goes on to the first line inside its block, and then on to the closing line.
- **Each statement after a one-line `If`'s `Then` or `Else` is a stop,** so line 45 is three.

### Several statements on one line (2026-12-24, IDE, SP6)

**The question.** What do F8 and a breakpoint do on a line that holds a whole loop, or several statements?

**The probe.** The same way, with one program run twice. The first run pressed F8 to the end. The second set a breakpoint with F9, the caret at the start of the line, on lines 4 to 11, 13, 15 and 17, and
pressed F5 at each pause.

```vb
Option Explicit
Sub Main() 'L2
    Dim a As Integer, b As Integer, i As Integer 'L3
    a = 1: b = 2 'L4
    If a = 1 Then b = 3 'L5
    If a = 1 Then b = 3: a = 2 'L6
    If a = 1 Then b = 3 Else a = 3 'L7
    For i = 1 To 2: b = b + 1: Next 'L8
    Do While b < 7: b = b + 1: Loop 'L9
    Do: b = b + 1: Loop Until b > 8 'L10
    While b < 11: b = b + 1: Wend 'L11
    Select Case a 'L12
        Case 3: b = 9 'L13
    End Select 'L14
    If a = 3 Then GoTo Past 'L15
    a = 4 'L16
Past: a = 5 'L17
    b = 6 'L18
End Sub 'L19
```

**F8 stopped on these lines:**

> 2, 4, 4, 5, 5, 6, 6, 6, 7, 7, 8, 8, 8, 8, 8, 9, 9, 9, 9, 9, 10, 10, 10, 11, 11, 11, 11, 11, 12, 13, 13, 14, 15, 15, 17, 18, 19

**The breakpoints paused at** 4, 5, 6, 7, 8, 9, 9, 9, 10, 11, 11, 11, 13, 15 and 17.

- **A breakpoint is on the first statement of its line.** What follows a colon there doesn't pause for it.
- **On one line, `Loop` and `Wend` aren't stops,** and `Next` still is. The two loops that go round twice are five stops as `For`, three as `Do … Loop Until`, and five as `Do While`, whose
  three pauses at the breakpoint show that it's the `Do While` that is stopped on again.

The caret stood at the start of the line each time, so which statement of a line a stop was on comes from the counts, not from the screen.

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
