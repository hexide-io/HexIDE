## What shows a value changed in the Immediate window (2026-12-24, IDE, SP6)

**The question.** A program is paused, and `total = 99` is typed in the Immediate window. Do Locals and Watches show 99 at once, or only at the next step? What does an open value tip show after a step? And where is the
Immediate window's caret after a run has printed?

**The probe.** VB6.EXE's IDE (6.00.9782) on Win10, driven with keys and the mouse, and read from pictures of the screen. The project is one form:

```vb
Private Sub Form_Load()
    Dim total As Long, i As Long
    For i = 1 To 3
        total = total + i
    Next
    Other total
End Sub

Private Sub Other(ByVal n As Long)
    Dim inner As Long
    inner = n
    Debug.Print inner
End Sub
```

**Paused on `total = total + i`, the first time round:**

| Done | Shown |
|---|---|
| Nothing yet | Locals: `total` 0, `i` 1. The watch on `total`: 0 |
| `total = 99` and Enter in the Immediate window, Locals open | Locals: `total` 99, `i` 1, with the program still on the same statement |
| The same with the watch and no Locals | The watch: 99 |
| `? total` after it | ` 99 ` |

**The mouse at rest on `i` in that statement, with its tip open:**

| Done | The tip |
|---|---|
| Nothing yet | `i = 1` |
| One F8, to `Next` | `i = 1`, still right |
| Two more, round the loop to `Next` again | `i = 2`, with the mouse never moved |

**After the program has run to its end and printed ` 6 `,** Ctrl+G and a typed `x` put the `x` on the empty line below the 6.

- **Locals and Watches follow the Immediate window at once,** without a step.
- **A tip never keeps an old value.** Whether VB6 changes the open tip or closes it and opens another wasn't seen: the pictures are 400 ms or more after the key.
- **The Immediate window's caret stays after the output.**

**Not measured:** a value that a property or a function called from the Immediate window changes on its way, an object's rows in Locals, and Quick Watch.
