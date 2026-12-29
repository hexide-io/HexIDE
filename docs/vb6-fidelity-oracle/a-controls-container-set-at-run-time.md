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

**Not measured here:** what's drawn while the control moves. A focused control leaving a Frame, a Toolbar as the container,
and the order among Labels and Shapes, which have no window, are in the section below.

## Which handlers run once a control has moved, and what the page above left open (2026-12-25, #8181, #7857, `/make`, native and p-code, SP6)

**The questions.** A control made by `Load` or `Controls.Add` moves into a UserControl. Do its handlers in the form still
run? Then what #7857 left: a Toolbar as the container, a focused control leaving a Frame, and where a moved Label or Shape
stands among the others.

**The probe.** VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run unelevated on a Windows 10 guest's
console on 2026-12-25 (hexide-vb6), en-GB, 96 DPI. The keys and clicks were real, sent with `keybd_event` and `mouse_event`
to a form that held the foreground. Both builds logged the same lines. Two rows measured before were asked again first, and
gave the same: a UserControl without `ControlContainer` is 425, and a CommandButton at 601 twips reads 40.06667 in a
PictureBox in pixels.

- `uc1` is a UserControl with `ControlContainer` True. It has a TextBox array `Tx` of its own, with its own `Tx_Change`.
- The form has a control array of each of nine kinds, with the handlers in the form.

### The handlers

**Every handler ran, in the form, wherever the control was.** Each kind's element 0, saved with the form, and element 1, made
by `Load`, were moved from the form into `uc1`, then into a PictureBox, then back to the form. The event was raised by code in
each of the four places:

| The array | Raised by | Handler | Element 0 | Element 1 |
|---|---|---|---|---|
| TextBox | `.Text =` | `Change` | 4 of 4 | 4 of 4 |
| CommandButton | `.Value = True` | `Click` | 4 of 4 | 4 of 4 |
| CheckBox | `.Value =` | `Click` | 4 of 4 | 4 of 4 |
| OptionButton | `.Value = True` | `Click` | 4 of 4 | 4 of 4 |
| HScrollBar | `.Value =` | `Change` | 4 of 4 | 4 of 4 |
| ListBox | `.ListIndex =` | `Click` | 4 of 4 | 4 of 4 |
| ComboBox | `.ListIndex =` | `Click` | 4 of 4 | 4 of 4 |
| Label | `.Caption =` | `Change` | 4 of 4 | 4 of 4 |
| PictureBox | `.Width =` | `Resize` | 4 of 4 | 4 of 4 |

| Also | VB6 |
|---|---|
| `Load Tx(2)` while `Tx(0)` stands in `uc1`, for all nine kinds | made in `uc1`, and its handler in the form runs |
| `Unload Tx(1)` in `uc1` | no error, and it leaves `ContainedControls` |
| `Controls.Add` into a `WithEvents` variable, a TextBox and a CommandButton, then moved to the same places | `Change` and `Click` ran 4 of 4 |
| `Controls.Add("VB.TextBox", "Tb1", uc1)` | made in `uc1`, and its `Change` in the form runs |
| `Parent`, in every place | `Form1` |
| the form's `Tx(0)` changed while in `uc1`, which has a `Tx(0)` and a `Tx_Change` of its own | the form's `Tx_Change(0)`, and not the UserControl's |
| `uc1` changing its own `Tx(0)` | the UserControl's `Tx_Change(0)`, and not the form's |

- **A control's handlers are in the module that declares it, and moving it changes nothing about that**
  (discriminating: the form's `Tx(0)` changed while in `uc1`, which has a `Tx(0)` and a `Tx_Change` of its own; rules out
  looking in the module of the nearest container).

**Keys, the focus and clicks go the same way.** `k` was typed in the form's `Bx(0)`, in `Bx(1)` made by `Load`, and in a
TextBox made by `Controls.Add`, on the form and then in `uc1`. Each raised `KeyDown 75`, `KeyPress 107`, `Change` and
`KeyUp 75` in the form both times, with `GotFocus` and `LostFocus` as the focus came and went. A click on each of two
CommandButtons raised `MouseDown`, `GotFocus`, `Click`, `MouseUp` in the form, both times.

### KeyPreview, with a control held in a UserControl

| `KeyPreview` of the form | of `uc1` | `k` typed in | Raised, in this order |
|---|---|---|---|
| False | False | the form's `Bx`, held in `uc1` | Bx KeyDown, KeyPress, KeyUp |
| False | True | the form's `Bx`, held in `uc1` | Bx KeyDown, KeyPress, KeyUp |
| True | False | the form's `Bx`, held in `uc1` | Form then Bx, for each of the three |
| True | True | the form's `Bx`, held in `uc1` | Form then Bx, for each of the three |
| False | True | `uc1`'s own TextBox | the UserControl's KeyDown, KeyPress and KeyUp |

- **A UserControl's `KeyPreview` sees the keys of its own controls, and not of the ones placed in it** (discriminating: the
  second row and the last; rules out every container with `KeyPreview` seeing the key first, [the rule when one
  UserControl is drawn in another](a-usercontrols-own-keys-and-keypreview.md)).
- **Going to a held control leaves the UserControl.** `UserControl_ExitFocus` ran as the focus went from `uc1`'s own TextBox to
  the form's `Bx` inside it.

### Inside a UserControl that holds another

`UCo` declares a TextBox array `Tn`, a TextBox `Ts`, and `Ti`, which is drawn inside `inner`, a `uc1` of its own. Every handler
is in `UCo`.

| The control | Where | Change, GotFocus, KeyDown, KeyPress, KeyUp |
|---|---|---|
| `Tn(0)`, `Tn(1)` made by `Load`, `Ts` | in `UCo`, then moved into `inner` | ran in `UCo`, both times |
| `Ti` | drawn in `inner`, then moved out to `UCo` | ran in `UCo`, both times |

- **`Container` gives `UCo` itself:** `Ts.Container Is Me` is True in its code. `Set Ti.Container = Me` moves a control out to it.
- **`Set Ti.Container = UserControl` doesn't compile:** "Invalid use of base class name".

### A Toolbar and a StatusBar as the container

| | Toolbar | StatusBar |
|---|---|---|
| a CommandButton, a TextBox made by `Load`, a Label | moved, and its handlers run | 425, and it stays on the form |
| `Left`, `Top`, `Width`, `Height` in it, from 601, 707, 903, 377 on a form in twips | 601, 707, 903, 377 | |
| the same from a form in pixels | 601, 707, 903, 377: twips, whatever the form's `ScaleMode` | |
| its own size, afterwards | unchanged | unchanged |

### The focus, when a control leaves a Frame or a UserControl

| The focused control | goes to | Raised | The focus after |
|---|---|---|---|
| in a Frame | the form | its LostFocus | **the Frame**, by `ActiveControl` and by `GetFocus` |
| in a Frame | a PictureBox | its LostFocus | the Frame |
| in a Frame, and the last one there | the form | its LostFocus | the Frame |
| in a PictureBox | a Frame | its LostFocus, the PictureBox's GotFocus | the PictureBox |
| in `uc1` | the form | `UserControl_EnterFocus`, its LostFocus | `uc1`: a `k` typed next went into the UserControl's own TextBox |
| on the form | a Frame, or `uc1` | nothing | the control |

- **A control that leaves its container loses the focus to it,** a Frame included, which can't otherwise take it. A Frame has no
  GotFocus to raise. A control that leaves the form for a container keeps the focus. (scope: the rows above)

### The order in front, for a Label or a Shape

**It goes behind every Label and Shape already there,** where a control with a window goes in front of the others. Each PictureBox
held a red one from 300 to 900 twips, in front of a green one from 600 to 1200. A blue one, 300 to 1500, moved in from the form,
and `GetPixel` read the screen at four places:

| | 450: red, blue | 750: red, green, blue | 1050: green, blue | 1350: blue alone |
|---|---|---|---|---|
| before | red | red | green | the background |
| a Label into two Labels | red | red | green | blue |
| a Shape into two Shapes | red | red | green | blue |
| a Label into a Label and a Shape | red | red | green | blue |
| then `ZOrder` on it | blue | blue | blue | blue |
| then `Set Container` to the PictureBox it's in | red | red | green | blue |
| `ZOrder`, then out to the form and in again | red | red | green | blue |
| a Label made by `Load` | red | red | green | blue |

- **At the very back,** not one place behind the front (discriminating: a Label into two Labels, at 1050; rules out going in just
  behind the front one).
- **Setting `Container` to the one it's already in** sends it to the back too, as the page above found that it brings a window to
  the front.

**What went wrong on the way.** A first run logged error 343 after two of the moves. That was the probe's own: its helper read
`ActiveControl.Index` of a control outside any array, and left the error for the caller. With `Err` cleared, both moves gave 0.

**A Line does the same,** measured later the same day. One thing stood in a PictureBox, and another was moved in across it from the form. The colour where they cross was read from the PictureBox's own surface:

| Already there | Moved in | In front |
|---|---|---|
| a Shape, a Label, or a Line | a Line | the one already there |
| a Line | a Shape, or a Label | the Line |

`ZOrder 0` then put the one moved in in front, and `ZOrder 1` behind again, in all five.

### A Label, a Shape or a Line in other containers, and a control that leaves an SSTab

- **Each of the three moves into a Frame, a UserControl with `ControlContainer`, an SSTab and a PictureBox,** and back to the form, with no error. All were in twips, and the place read the same every time: `Left`, `Top`, `Width` and `Height`, or a Line's `X1` to `Y2`.
- **A control that leaves an SSTab's showing page** keeps its place: a TextBox at 120, 480 read 120, 480 on the form.
- **One that leaves a page that isn't showing** keeps its place too, and that's 75000 to the left, where the SSTab had put it. It read `Left` -74880 on the form, `Visible` True and out of sight. A program that moves one out has to set `Left` as well.
- **Moved back in,** it goes by [the SSTab's rule for what's on a page](in-box-controls-the-sstab.md): 16 more places for a Label, from -150000 to 80000, all fitted it. So one still at -74880 comes back on its own page, and one given `Left` 300 meanwhile shows on both.

**Not measured:** a Toolbar with buttons, or one at
another `Align`; a Data control; a control moved while one of its own handlers runs.

**In HexIDE,** by #8181, run on main on 2026-12-23: none of `Change`, `Click` and `KeyDown` runs for an element made by `Load` once it
stands in a UserControl.
