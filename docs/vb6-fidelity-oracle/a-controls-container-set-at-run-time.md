## `Set x.Container = y` moves a control: its place, its unit, its order and its focus (2026-12-22, #7857, `/make`, native and p-code, SP6)

**The question.** What do a control's `Left`, `Top`, `Width` and `Height` read after `Set x.Container = y`, and what
else changes? What does VB6 refuse as a container, or as a control to move?

**The probe.** VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on
2026-12-22 (hexide-docs). The two builds logged the same lines. `Form1` is in twips and shown. It holds:
- `P1`, a PictureBox in twips, with `In1`, a CommandButton, and `P3`, a PictureBox, drawn on it;
- `P2`, a PictureBox with `ScaleMode = 3`, pixels; and `Fr`, a Frame;
- one control of each kind below. Their sizes aren't whole pixels, so that a rounding would show.

**The place and size stay the same in twips, and are read in the new container's unit.** Nothing is rounded:

| The control | on the form | in `P1`, twips | in `P2`, pixels | in `Fr` | back on the form |
|---|---|---|---|---|---|
| `Cm`, a CommandButton | 601, 707, 903, 377 | 601, 707, 903, 377 | 40.06667, 47.13334, 60.2, 25.13333 | 601, 707, 903, 377 | 601, 707, 903, 377 |
| `Lb`, a Label | 301, 457, 911, 307 | 301, 457, 911, 307 | 20.06667, 30.46667, 60.73333, 20.46667 | 301, 457, 911, 307 | 301, 457, 911, 307 |
| `Tx`, a TextBox | 100, 1200, 900, 300 | 100, 1200, 900, 300 | 6.666667, 80, 60, 20 | 100, 1200, 900, 300 | 100, 1200, 900, 300 |
| `Im`, an Image | 1800, 1200, 300, 300 | 1800, 1200, 300, 300 | 120, 80, 20, 20 | 1800, 1200, 300, 300 | 1800, 1200, 300, 300 |
| `Sh`, a Shape | 2200, 1200, 300, 300 | 2200, 1200, 300, 300 | 146.6667, 80, 20, 20 | 2200, 1200, 300, 300 | 2200, 1200, 300, 300 |
| `Ln`, a Line: `X1`, `Y1`, `X2`, `Y2` | 100, 1700, 700, 1900 | 100, 1700, 700, 1900 | 6.666667, 113.3333, 46.66667, 126.6667 | 100, 1700, 700, 1900 | 100, 1700, 700, 1900 |
| `Fr`, the Frame | 100, 2600, 2700, 1300 | 100, 2600, 2700, 1300 | 6.666667, 173.3333, 180, 86.66666 |  | 100, 2600, 2700, 1300 |

`Left` and `Top` are measured from the new container's corner. So a control at 601, 707 on the form is at 601, 707
inside `P1`, which may be out of sight there.

**On a form in pixels** (`Form1.ScaleMode = 3`), the same moves:

| The control | on the form, pixels | in `P1`, twips | in `P2`, pixels | in `Fr`, twips | back on the form |
|---|---|---|---|---|---|
| `Cm`, a CommandButton | 40.06667, 47.13334, 60.2, 25.13333 | 601, 707, 903, 377 | 40.06667, 47.13334, 60.2, 25.13333 | 601, 707, 903, 377 | 40.06667, 47.13334, 60.2, 25.13333 |
| `Lb`, a Label | 20.06667, 30.46667, 60.73333, 20.46667 | 301, 457, 911, 307 | 20.06667, 30.46667, 60.73333, 20.46667 | 301, 457, 911, 307 | 20.06667, 30.46667, 60.73333, 20.46667 |
| `Sh`, a Shape | 146.6667, 80, 20, 20 | 2200, 1200, 300, 300 | 146.6667, 80, 20, 20 | 2200, 1200, 300, 300 | 146.6667, 80, 20, 20 |
| `Ln`, a Line | 6.666667, 113.3333, 46.66667, 126.6667 | 100, 1700, 700, 1900 | 6.666667, 113.3333, 46.66667, 126.6667 | 100, 1700, 700, 1900 | 6.666667, 113.3333, 46.66667, 126.6667 |

On a form with `Scale (0, 0)-(100, 100)`, the CommandButton read 10.01667, 17.65294, 15.05, 9.413234 before it went to
`P1` and after it came back. `P1.ScaleMode = 3` with the CommandButton inside changed what it reads to 40.06667,
47.13334, 60.2, 25.13333, and moved nothing.

**What else changes, and what doesn't:**

| | |
|---|---|
| `Container` | the new one, at once |
| the parent of its window, by `GetParent` | the new container |
| the order in front | it goes in front of every other window in its new container. `P1` held `In1`, `P3`; after `Cm` and then `Tx` moved in, `Tx`, `Cm`, `In1`, `P3`, from the front. Moving `Cm` to `P1` again brought it to the front of `Tx` |
| `TabIndex` | the same for every control on the form |
| its place in `Form1.Controls` | the same |
| `Visible` | the same: a hidden CommandButton stayed hidden |
| events | no Resize, for the control's old container or its new one |

**The focus.** A control that has it and moves from the form into `P1` keeps it, and no event comes. **One that moves
out of `P1` loses it to `P1`:** `Cm_LostFocus`, then `P1_GotFocus`, whether it went to the form or to `P2`. A TextBox
did the same. Moving a Label, or a control without the focus, changed nothing.

**Every spelling moves it:** `Set Form1.Cm.Container`, `Set Cm.Container` in the form, `Set o.Container` with
`o As Object`, and `CallByName` with `VbSet`. So does an element of a control array made by `Load`. A control drawn
inside `P1` can be moved out of it.

**Refused, and each time `Cm` was still on the form, at 601, 707:**

| `Set Cm.Container =` | Error |
|---|---|
| a Label, a TextBox, an Image, a Timer | 425 |
| itself | 425 |
| `Nothing` | 425 |
| another form, or a PictureBox on it | 425 |
| `New Collection`; a control array's name | 7 |
| for a PictureBox: a PictureBox inside it | 425 |

- **A Timer, a Data control and a menu have no `Container`:** 438. A menu isn't a container either: 425.
- **425 is "Invalid object use", and 7 is "Out of memory".** The 7 looks like VB6 misreading an object that isn't a
  control. It isn't a rule to copy.
- **A Let, late-bound:** `o.Container = Form1` is 481, "Invalid picture", and `o.Container = 5` is 13.

**Measured before:** a UserControl takes a control only with `ControlContainer` set, and is 425 without it
(`a-usercontrols-own-properties-at-run-time.md`). An SSTab puts it on the tab that's showing
(`in-box-controls-the-sstab.md`).

**A PictureBox with `Align = 2`** moved into `P1` and back with its place, 0, 3705, 6000 by 300, unchanged there, and
`Align` still 2.

**Not measured:** a focused control leaving a Frame; a Toolbar as the container; what's drawn while the control moves;
the order among Labels, Shapes and Lines, which have no window.
