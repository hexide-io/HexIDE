## A project UserControl inside another, and its events (2026-12-09, #6584, `/make`, native and p-code, SP6)

**The question.** When a project UserControl is placed inside another project UserControl, do the inner control's
events reach the outer control's handlers? If so, from when? A form's handlers get a placed control's events from
`Form_Load` on ([A form using a project UserControl's own members and events](a-form-using-a-project-usercontrols-own-members-and-events.md)).
HexIDE connects a placed control's events only when a form is being loaded (#6584).

**The probe.**
- **Build:** VB6 SP6 (VB6.EXE 6.00.9782), `/make`, native code and p-code. The EXE ran on the guest's console.
  **Native and p-code logged the same lines, in the same order.**
- **`Inner`** is a UserControl with a `Shade` property that ReadProperties reads and WriteProperties writes. It declares
  `Public Event Changed(ByVal n As Long)` and raises it:
  - with 101 in Initialize, 103 in ReadProperties, 104 in Show and 105 in Resize;
  - with `n` from a Public Sub `FireNow(n)`.

  Each raise logs a line before it and a line after it.
- **`Outer`** is a UserControl holding two `Inner`s: `Inner1`, saved with `Shade` 4, and `ina(0)`, the first element of
  a control array, saved with `Shade` 7. Its handlers `Inner1_Changed(ByVal n As Long)` and
  `ina_Changed(Index As Integer, ByVal n As Long)` log what they get. It also does the following:
  - its ReadProperties calls `Inner1.FireNow 31`;
  - its Show calls `Inner1.FireNow 32`;
  - its Public Sub `Poke` calls `Inner1.FireNow 33` and `ina(0).FireNow 34`, then loads `ina(1)` and calls
    `ina(1).FireNow 35`, then sets `Inner1.Width = 2400`.
- **`Form1`** holds one `Outer`, `o1`. `Sub Main` loads the form, shows it, calls `DoEvents`, then calls a form method
  that runs `o1.Poke`, and then unloads the form.

### What happened

An outer handler's line appeared between the inner control's "before" and "after" lines each time it ran.

| Raised by the inner control | `Outer`'s handler |
|---|---|
| in Initialize (101), ReadProperties (103) and Resize (105), as `Outer` loads, for `Inner1` and `ina(0)` | **doesn't run** |
| by `Inner1.FireNow 31`, called from `Outer`'s ReadProperties | **runs**: `Inner1_Changed 31` |
| in Show (104), after the form's `Load` returned | runs: `Inner1_Changed 104`, then `ina_Changed` with Index 0, both before `Outer`'s own Show |
| by `Inner1.FireNow 32`, called from `Outer`'s Show | runs: `Inner1_Changed 32` |
| by `Inner1.FireNow 33` and `ina(0).FireNow 34`, from `Poke` once shown | runs: `Inner1_Changed 33`, then `ina_Changed` with Index 0 and n 34 |
| in Initialize, ReadProperties and Resize of `ina(1)`, during `Load ina(1)` | **doesn't run** |
| by `ina(1).FireNow 35`, after `Load ina(1)` returned | runs: `ina_Changed` with Index 1 and n 35 |
| in Resize (105), during `Inner1.Width = 2400` | runs: `Inner1_Changed 105`, during the statement |

**The order of loading:**
1. Form_Initialize.
2. `Outer`'s Initialize.
3. For `Inner1` and then `ina(0)`: Initialize, ReadProperties, Resize.
4. `Outer`'s ReadProperties, then `Outer`'s Resize.
5. Form_Load.

After the form's `Load` returned:
1. `Inner1`'s Show, then `ina(0)`'s.
2. `Outer`'s Show.
3. Form_Activate.

At unload, `Outer` terminated before its three `Inner`s.

- **The inner control's events reach the outer control's handlers synchronously, with `Index` first for an array
  element.** As on a form, they're lost while the inner control itself is being loaded: in its Initialize,
  ReadProperties and Resize, at the outer control's load and in `Load` of an array element alike.
- **They arrive earlier than a form's do.** A raise from the outer control's own ReadProperties reaches it, though the
  outer control is still loading. On a form, nothing arrives before `Form_Load`, which comes after every placed
  control's ReadProperties.

**The obvious guess.** #6584 reasoned that the outer control would get the events as a form does. It does, but from
its own ReadProperties on, which is earlier than a form's `Form_Load`.

### Not measured

- A raise in the inner control's InitProperties. Both instances were saved, so neither ran it.
- A raise from the outer control's Initialize, which comes before its inner controls load.
- A raise in Terminate. Measured on 2026-12-12: an outer control terminates before its inner one, so a raise from the
  inner Terminate doesn't reach it. See [A UserControl's Extender read from inside it](a-usercontrols-extender-read-from-inside-it.md#a-usercontrols-extender-read-from-inside-it-and-the-order-of-its-first-events-2026-12-12-6701-6685-make-native-and-p-code-sp6).
- An MDI form's own controls (#5313).
- Three levels of nesting.

## How deep project UserControls can nest across files, and how many controls they can make (2026-12-25, #7570, `/make` and IDE, SP6)

**The question.** Within one file VB6 allows 24 levels of controls below the form. Is there a limit on UserControls nested across `.ctl` files, each holding the next, or on the controls that one form expands into? HexIDE stops at 24 levels and at 10,000 controls.

**The probe.** VB6 SP6 (6.00.9782) in a Windows 10 guest, 2026-12-25 (hexide-vb6). For depth, `Form1` holds `U1`, `U1` holds `U2` and so on, one `.ctl` each. Every `UserControl_Initialize` counts itself. For numbers, `Form1` holds a control array of one
UserControl, which holds an array of 255 Labels or 255 TextBoxes. `Sub Main` loads the form, shows it and logs the counts.

**Depth:**

| Levels | Built and ran |
|---|---|
| 10, 24, 25, 26, 32, 48, 64, 100 | yes, native and p-code: every level's `Initialize` ran |
| 128 | yes, native and p-code; `/make` took 80 seconds as p-code |
| 200 | yes, p-code; native wasn't tried. `/make` took 290 seconds |
| 32, opened in the IDE and run with F5 | yes, with no message |

**Numbers:**

| On one form | Controls made | Result |
|---|---|---|
| 50 UserControls of 255 Labels | 12,750 | built and ran, native and p-code |
| 200 of 255 Labels | 51,000 | the same |
| 10, 20 and 30 of 255 TextBoxes, p-code | 2,550, 5,100 and 7,650 | built and ran, in 11, 27 and 47 seconds |
| 50 of 255 TextBoxes, p-code | 12,750 | **`/make` failed:** "The current process has used all of its system allowance of handles for Window Manager objects", then "Not enough memory to run; quitting" |

- **No limit of VB6's own was met,** at 200 levels or 51,000 controls. (scope: the rows above)
- **The number that stops it is Windows':** 10,000 window handles for one process, by default. A Label has no window, so Labels don't count. The run with 7,650 TextBoxes held 7,709 of them at its highest.
- **Building gets slow, not refused:** 200 levels took more than three times as long as 128.

**Failures that were the rig's.** Started over PowerShell Direct, in a session with no desktop, two things went wrong that look like a limit:
- The first native build of 64 levels stopped with "Cannot load control x" at level 37, and for every level above it up to 20. Two other `/make`s hung beside it at the time. On the guest's console, alone, the same project built twice out of two, and ran.
- `/make` of the TextBox projects stopped using the processor and never ended. On the console the one of 2,550 built in 8 seconds.

Why wasn't looked into. The rows above are from builds that ran to the end, and those of 128 levels and more, and the TextBoxes, were all built on the console.

**Not measured:** opening more than 32 levels in the IDE; a cycle; a UserControl from another project.

**In HexIDE,** by #7570, read on main `66f87bf26`: 24 levels and 10,000 controls, its own limits, past which a placement is carried and refused at run time.
