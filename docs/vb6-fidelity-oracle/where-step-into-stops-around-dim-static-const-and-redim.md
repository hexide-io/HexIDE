## Where Step Into stops around Dim, Static, Const and ReDim (2026-11-21, #4326, IDE, SP6)

**The question.** HexIDE's Step Into stops on a `Dim` line as though it were a statement (#4326). It's commonly said
that VB6's F8 never does, because a `Dim` isn't executable. Where does VB6's F8 stop when a procedure starts with a
`Dim`, a `Static`, a `Const` or a `ReDim`, and when one of them sits between two statements?

**The probe:**
- **The IDE:** VB6.EXE 6.00.9782 (SP6), in the console session of a clone of the oracle guest. It was driven through
  the console agent, as "Reaching the VB6 *IDE*, not just the compiler" in the README describes.
- **The keys:** F8 from design mode, then F8 again, 32 presses in all, until the IDE was back in design mode. Each
  went to the IDE's window through `SendKeys`.
- **What was recorded after each key:**
  - the IDE's title;
  - a screenshot;
  - the caret's line, copied with Home, Shift+End and Ctrl+C.
- **Why the caret line is the stop:** a pause puts the caret on the line it stops at. In three screenshots, after the
  5th, 17th and 23rd F8, the yellow current-statement bar and its arrow were on the copied line.
- **Builds:** this is IDE behaviour, so there is no native or p-code build to compare.
- **The program:** a Standard EXE whose startup is `Sub Main`, with this module and nothing else:

```vb
Option Explicit
Dim n As Integer

Sub Main()
    n = 1
    ProcDim
    ProcStatic
    ProcConst
    ProcReDim
    ProcMid
    ProcOnlyDim
    n = 99
End Sub

Private Sub ProcDim()
    Dim dimA As Integer
    dimA = 11
End Sub

Private Sub ProcStatic()
    Static stB As Integer
    stB = 22
End Sub

Private Sub ProcConst()
    Const kC = 33
    n = kC
End Sub

Private Sub ProcReDim()
    ReDim rD(2) As Integer
    rD(1) = 44
End Sub

Private Sub ProcMid()
    n = 55
    Dim midE As Integer
    midE = 66
    Static midF As Integer
    midF = 77
    Const midG = 88
    n = midG
End Sub

Private Sub ProcOnlyDim()
    Dim onlyZ As Integer
End Sub
```

**Where each F8 stopped.** `Sub Main` stopped at `Sub Main()`, `n = 1`, then at each call line before stepping into
the call. Inside each procedure:

| Procedure | VB6's stops, in order |
|---|---|
| `ProcDim` | `Private Sub ProcDim()`, `dimA = 11`, `End Sub` |
| `ProcStatic` | `Private Sub ProcStatic()`, `stB = 22`, `End Sub` |
| `ProcConst` | `Private Sub ProcConst()`, `n = kC`, `End Sub` |
| `ProcReDim` | `Private Sub ProcReDim()`, **`ReDim rD(2) As Integer`**, `rD(1) = 44`, `End Sub` |
| `ProcMid` | `Private Sub ProcMid()`, `n = 55`, `midE = 66`, `midF = 77`, `n = midG`, `End Sub` |
| `ProcOnlyDim` | `Private Sub ProcOnlyDim()`, `End Sub` |

After `ProcOnlyDim`'s `End Sub`, F8 stopped at `n = 99`, then at `Sub Main`'s `End Sub`, and the 32nd F8 left the IDE
in design mode.

**Readings:**
- **F8 never stopped on a `Dim`, `Static` or `Const` line.** That held for one as a procedure's first line and for
  one between two statements. The step went from the line before it straight to the next executable statement.
- **`ReDim` is a statement, and F8 stopped on it.**
- **A procedure whose body is only a `Dim`** stopped at its declaration and then at its `End Sub`.
- This agrees with F9: VB6 refuses a breakpoint on a `Dim` line ("Breakpoint not allowed on this line", in
  [A breakpoint on a procedure's End line or its header](a-breakpoint-on-a-procedures-end-line-or-its-header.md)).

### In HexIDE

#4326 records `step_into` stopping on `Dim a As Integer` on a Debug build of `fix/4261-codex` (e96b240b2), on
2026-11-16. That wasn't checked again for this page.

### Not measured

- `Dim x As New Class1`, and a `Dim` of a fixed-length string or an array with bounds;
- F9 on a `Static` or a `Const` line;
- Step Over (Shift+F8) and Step Out across these lines. Only F8 was pressed.

## Step Into for every kind of procedure, in a form and a class (2026-12-24, #5295, IDE, SP6)

**The question.** The section above measured `Private Sub`s in a standard module. Does F8 stop on the declaration line of the others too: a form's
and a class's own procedures, a `Function` or `Property` called inside an expression, `Class_Initialize` and `Class_Terminate`?

**The probe.** VB6.EXE 6.00.9782 (SP6) on a clone of the oracle guest, driven as above: 44 F8s from design mode, with the caret's line copied after
each. A Standard EXE with `Form1` as its startup and one class. `Form_Load` held these lines, and each procedure had one statement:

```vb
Private Sub Form_Load() 'F1
    Dim t As Long
    Dim c As Class1
    Own 'F2
    t = Fn() 'F3
    t = Pg 'F4
    Pg = 2 'F5
    Set c = New Class1 'F6
    c.Go 'F7
    t = c.Fn2() 'F8
    t = c.Amount 'F9
    c.Amount = 3 'F10
    Set c = Nothing 'F11
    t = 1 'F12
End Sub 'F13
```

**Where each F8 stopped.** The first stop was `Private Sub Form_Load()`, and each line of it above but the two `Dim`s was a stop. Stepping into a call:

| From | VB6's stops, in order |
|---|---|
| `Own`, the form's `Sub` | `Private Sub Own()`, `mP = 1`, `End Sub` |
| `t = Fn()`, the form's `Function` | `Private Function Fn() As Long`, `Fn = 5`, `End Function` |
| `t = Pg`, the form's `Property Get` | `Private Property Get Pg() As Long`, `Pg = mP`, `End Property` |
| `Pg = 2`, the form's `Property Let` | `Private Property Let Pg(ByVal v As Long)`, `mP = v`, `End Property` |
| `Set c = New Class1` | `Private Sub Class_Initialize()`, `mA = 7`, `End Sub` |
| `c.Go`, the class's `Sub` | `Public Sub Go()`, `mA = mA + 1`, `End Sub` |
| `t = c.Fn2()`, the class's `Function` | `Public Function Fn2() As Long`, `Fn2 = mA`, `End Function` |
| `t = c.Amount`, the class's `Property Get` | `Public Property Get Amount() As Long`, `Amount = mA`, `End Property` |
| `c.Amount = 3`, the class's `Property Let` | `Public Property Let Amount(ByVal v As Long)`, `mA = v`, `End Property` |
| `Set c = Nothing` | `Private Sub Class_Terminate()`, `mA = 0`, `End Sub` |

After each `End` line, F8 stopped on `Form_Load`'s next line. The 43rd stop was its own `End Sub`, and the 44th F8 let the program run.

**A second run, for the shapes the first left out:** 46 F8s, with a class held `WithEvents` and a private UserControl, `Gauge`, on the form. 41 of them
stopped, and the last was `Form_Load`'s `End Sub`.

| From | VB6's stops, in order |
|---|---|
| `Set c.Owner = Me` | `Public Property Set Owner(ByVal o As Object)`, `Set mOwner = o`, `End Property` |
| `c.Take c.Amount`, a `Sub` whose argument is a `Property Get` | the `Property Get`'s three lines, then the `Sub`'s three |
| `c.Fire` | `Public Sub Fire()`, `RaiseEvent Hit(5)`, then the form's `Private Sub c_Hit(ByVal n As Long)`, `Me.Tag = n`, `End Sub`, then `Fire`'s own `End Sub` |
| `Gauge1.Level = 3`, the control's `Property Let` | `Public Property Let Level(ByVal v As Long)`, `mL = v`, `End Property` |
| `t = Gauge1.Level`, its `Property Get` | `Public Property Get Level() As Long`, `Level = mL`, `End Property` |
| `Gauge1.Go`, its `Sub` | `Public Sub Go()`, `mL = mL + 1`, `End Sub` |
| `t = Gauge1.Twice(2)`, its `Function` | `Public Function Twice(ByVal n As Long) As Long`, `Twice = n * 2`, `End Function` |
| `c.Empty1`, a `Sub` with nothing in it | `Public Sub Empty1()`, `End Sub` |

**So F8 stops on the declaration line and the `End` line of every procedure it enters,** whatever kind it is, wherever it lives, and whether the code
calls it or an object's life does.

### In HexIDE

Step Into stops on the declaration line only for a `Sub` in a standard module (#5295), and doesn't stop on a `Property Get`'s `End` line. #8471 has
the rest.

### Not measured

- a control's own event raised by a statement, such as `Text1_Change` from `Text1.Text = "x"`;
- a UserControl's own events, and the event it raises to its form;
- Step Over and Step Out at these lines.
