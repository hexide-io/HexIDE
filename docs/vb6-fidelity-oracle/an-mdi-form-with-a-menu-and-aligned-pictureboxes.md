## An MDI form with a menu and three aligned PictureBoxes (2026-12-14, #5313, `/make`, native and p-code, SP6)

**The question.** In res's corpus, 84% of MDI projects give the MDI form menus, and 82% give it controls: PictureBox,
Toolbar and StatusBar, aligned to an edge. #5313's fourth slice runs them. So: how do aligned controls share an MDI
form's client area, what do they and the MDI form report, and where do children open beside them?
[An MDI form and its child at run time](an-mdi-form-and-its-child-at-run-time.md) measured the MDI form with no menus
or controls, and its child.

**The probe.**
- **Build:** VB6 SP6 `/make`, native code and p-code, run on the guest's console, Windows 10 at 96 dpi. **Native and
  p-code logged the same 78 lines.** Every `Err.Number` was 0.
- **`MDIForm1`** is that page's MDI form, with `ClientWidth = 4560` and `ClientHeight = 3015`, plus:
  - a File menu with one item;
  - `Picture1`, `Align = 1` (top), `Height = 600`, `TabIndex = 0`;
  - `Picture2`, `Align = 2` (bottom), `Height = 300`, `TabIndex = 1`;
  - `Picture3`, `Align = 3` (left), `Width = 900`, `TabIndex = 2`.

  The `.frm` lists them Picture3, Picture2, Picture1. Each PictureBox's Resize logs its Width and Height.
- **`Form1` and `Form2`** are MDI children, as on that page: the lines VB6's IDE writes for a new form, and no menu.
- **`Sub Main`** logs before and after each statement, under `On Error Resume Next`, with a `DoEvents` before each read.

| Step | During the statement | After it returned | Reads |
|---|---|---|---|
| 1. `MDIForm1.Show` | MDI Initialize; MDI Load, hidden; **MDI Resize, ScaleWidth 3600, ScaleHeight 1755; P1 Resize, 4560 by 600; P2 Resize, 4560 by 300; P3 Resize, 900 by 1815** | MDI Activate | MDI 4800 by 3600, **ScaleWidth 3600, ScaleHeight 1755**. Picture1 at 0, 0, 4560 by 600. Picture2 at 0, 2415, 4560 by 300. Picture3 at 0, 600, 900 by 1815 |
| 2. `Form1.Show` | F1 Initialize; F1 Load; F1 Resize | F1 Activate | **Form1 at 0, 0, 3210 by 1365**, ScaleWidth 2970, ScaleHeight 780 |
| 3. `Form2.Show` | F2 Initialize; F2 Load; F2 Resize | F1 Deactivate; F2 Activate | **Form2 at 390, 390**, 3210 by 1365 |
| 4. `Picture1.Height = 1200` | **P3 Resize, 900 by 1215; P1 Resize, 4560 by 1200. No MDI Resize** | nothing | **MDI ScaleWidth 3345, ScaleHeight 900**. Picture3 at 0, 1200, 900 by 1215. Form1 unchanged |
| 5. `Picture2.Visible = False` | P3 Resize, 900 by 1515. No MDI Resize | nothing | MDI ScaleWidth 3345, ScaleHeight 1200. Picture2 reads Visible False and keeps Top 2415, 4560 by 300. Picture3 900 by 1515 |
| 6. `MDIForm1.Width = MDIForm1.Width + 1500` | **MDI Resize, ScaleWidth 4845, ScaleHeight 1200; P1 Resize, 6060 by 1200; P2 Resize, 6060 by 300** | nothing | MDI 6300 by 3600, ScaleWidth 4845, **ScaleHeight 1455** |
| 7. `Form1.WindowState = vbMaximized`, Form2 active | F1 Resize | **F2 Deactivate; F1 Activate; F1 Resize** | MDI ScaleWidth 5100, ScaleHeight 1455. Form1 at −120, −465, 5340 by 2040, ScaleWidth 5100, ScaleHeight 1455 |
| 8. `Form1.WindowState = vbNormal` | F1 Resize | nothing | MDI ScaleWidth 4845, ScaleHeight 1455 |
| 9. `Unload MDIForm1` | MDI QueryUnload, UnloadMode 1; F1 QueryUnload, 4; F2 QueryUnload, 4; F1 Unload; F2 Unload; MDI Unload | | then MDI, F1 and F2 Terminate |

**What the rows show:**
- **The MDI form's ScaleWidth and ScaleHeight are the area left for children.** That's the client area less the
  menu bar, every visible aligned control, and 60 twips of the area's own edge:
  - **ScaleWidth:** 4560 − 900 − 60 = 3600;
  - **ScaleHeight:** 3015 − 300 for the bar − 600 − 300 − 60 = 1755.

  The MDI form's Width and Height don't move.
- **A top or bottom control spans the client's full width,** 4560, not the 4500 left for children. A left control
  fills the height between them. Hiding a control gives its space back, and the control keeps its own reads.
- **Showing the MDI form raises its Resize first, then each aligned control's,** Picture1, Picture2, Picture3. That's
  `TabIndex` order, and also the reverse of their order in the `.frm`, so this probe can't tell which rule applies.
- **Changing a control's Height raises Resize on each control whose size changed, and not on the MDI form,** although
  its ScaleHeight changed. The left control came before the top one. Resizing the MDI form raises its Resize, then
  Resize on the top and bottom controls, the hidden one included. The left control's height hadn't changed, and it got
  none.
- **Children open in the area left,** by the cascade rule that page records (oracle PR #7076): an area 240 by 117 px gives k = 1, so a
  child is 214 by 91 px, 3210 by 1365 ✓, and the second opens at 26, 26, 390 by 390 ✓. This is the rule's first test
  with k = 1.
- **Maximising a child that isn't active activates it.** Its Resize comes again after the activation. A menu bar
  already there gains no row: ScaleHeight stayed 1455. The maximised child fills the area left.
- **Measured, but explained only by reasoning: ScaleWidth and ScaleHeight drop by 255 twips each when children
  overflow the area left.** After step 4, the area left was 3600 by 1155. Form1, 1365 high at Top 0, and Form2, at 390
  and 3210 wide, both reached outside it. The area then read 3345 by 900. 255 twips is 17 pixels, a scroll bar's width
  at 96 dpi, and an MDI form's `ScrollBars` defaults to True. So the reading is that the MDI area grew both scroll
  bars, which no screenshot here confirms. In step 6, ScaleHeight read 1200 during the MDI form's Resize and 1455 after
  `DoEvents`, as if the horizontal bar went only after the event.

**Not measured:**
- `Align = 4` (right);
- several PictureBoxes on one edge;
- setting a left control's Width;
- a screenshot of the scroll bars.

The Resize order, `ScrollBars = False`, a Toolbar and a StatusBar beside the boxes, and a control hidden at load are
measured [below](#the-resize-order-scrollbars-false-a-toolbar-and-a-statusbar-2026-12-15-5313-7168).

**HexIDE, on main at `b2c408b2d` (2026-12-14).** An MDI form with any control or menu refuses before Initialize: "An MDI
form's controls and menus are not implemented (#5313)" (`IDE/HexIDE.Runtime/VBLoader.cs:529-533`). #5313's fourth
slice runs them.

## The Resize order, ScrollBars False, a Toolbar and a StatusBar (2026-12-15, #5313, #7168)

**The question.** The probe above left open what decides the Resize order, whether the 255 twips were scroll bars, how
a Toolbar and a StatusBar share the area with PictureBoxes, and what a control hidden at load does. It also didn't
give an MDI child an aligned control of its own.

**The probe.**
- **Build:** VB6 SP6 `/make`, native code and p-code, run on the guest's console, Windows 10 at 96 dpi. **Native and
  p-code logged the same lines.** Every `Err.Number` was 0.
- **Two MDI forms,** each in a project of its own, shared with some of the forms of
  [aligned PictureBoxes on an ordinary form](aligned-pictureboxes-on-an-ordinary-form.md):
  - **The first** is the MDI form above, with its File menu, but with `ScrollBars = False`. Its boxes take #7126's
    Form3 order: Picture3 is the top box, 600 high; Picture2 the bottom one, 300 high; and Picture1 the left one, 900
    wide. The `.frm` lists Picture1, Picture3, Picture2, and `TabIndex` 0, 1, 2 is Picture3, Picture1, Picture2. Its
    children are Form1, which has a PictureBox aligned to its top, 300 high, and Form2, as above.
  - **The second** has no menu. Its `.frm` lists StatusBar1 (bottom, 375 high), Picture1 (top, 600), Toolbar1 (top,
    420), Picture2 (left, 900 wide), and Picture3 (bottom, 300, `Visible = False`). Each was saved where that order
    stacks it: Picture1 above Toolbar1, and StatusBar1 below Picture3. The Toolbar and StatusBar are MSCOMCTL's.
    `TypeName` read Toolbar and StatusBar.

**The first MDI form, with `ScrollBars = False`:**

| Step | During the statement | Reads |
|---|---|---|
| 1. `MDIForm1.Show` | MDI Resize, ScaleWidth 3600, ScaleHeight 1755; **Picture3, 4560 by 600; Picture2, 4560 by 300; Picture1, 900 by 1815** | as the first probe's step 1 |
| 2. `Form1.Show` | K1 Resize, ScaleWidth 2970, ScaleHeight 780; **its Picture1, 2970 by 300** | Form1 3210 by 1365, as before. Its box at 0, 0, 2970 by 300 |
| 3. `Form2.Show` | K2 Resize, ScaleWidth 2970, ScaleHeight 780 | Form2 3210 by 1365 |
| 4. `Picture3.Height = 1200`, the top box | Picture1, 900 by 1215; Picture3, 4560 by 1200. No MDI Resize | **MDI ScaleWidth 3600, ScaleHeight 1155.** The first probe read 3345 by 900 here |
| 5. `MDIForm1.Width = MDIForm1.Width + 1500` | **MDI Resize, ScaleWidth 5100, ScaleHeight 1155**; Picture3, 6060 by 1200; Picture2, 6060 by 300 | MDI 6300 by 3600, ScaleWidth 5100, ScaleHeight 1155 |
| 6. `Form1.Width = Form1.Width + 600` | K1 Resize, ScaleWidth 3570, ScaleHeight 780; its Picture1, 3570 by 300 | Form1 3810 wide |

**The second MDI form, with a Toolbar and a StatusBar:**

| Step | During the statement | Reads |
|---|---|---|
| 1. `MDIForm1.Show` | MDI Resize, ScaleWidth 3600, **ScaleHeight 1560**; Picture1, 4560 by 600; **Picture3, 4560 by 300, hidden**; Picture2, 900 by 1620 | Picture1 at 0, 0. **Toolbar1 at 0, 600, 4560 by 420.** Picture2 at 0, 1020, 900 by 1620. **StatusBar1 at 0, 2640, 4560 by 375.** The hidden Picture3 at its saved 0, 2340, 4560 by 300 |
| 2. `Picture3.Visible = True` | Picture2, 900 by 1320. No Picture3 Resize | ScaleHeight 1260. Picture3 at 0, 2340, above StatusBar1 |
| 3. `Toolbar1.Visible = False` | Picture2, 900 by 1740 | ScaleHeight 1680. Picture2 at 0, 600 |
| 4. `MDIForm1.Width = MDIForm1.Width + 1500` | MDI Resize, ScaleWidth 5100, ScaleHeight 1680; Picture1, 6060 by 600; Picture3, 6060 by 300 | StatusBar1, and the hidden Toolbar1, 6060 wide |

**What the rows show:**
- **An MDI form's Resize order is by edge: top, bottom, left,** as an ordinary form's is. In the first form, the
  boxes' names, the `.frm` order, that order reversed and `TabIndex` would each have given a different order. The
  first probe's P1, P2, P3 was edge order too.
- **With `ScrollBars = False`, the area loses no 255 twips.** After step 4, the area left read 3600 by 1155: the client less
  the menu bar, the boxes and 60. The first probe, with `ScrollBars` True, read 3345 by 900 at the same step, with the
  same children reaching outside the area. That bears out the reading that the 255 twips there were two scroll bars.
- **A Toolbar and a StatusBar take their place in the layout as PictureBoxes do.** They span the client and take their
  thickness from the area left for children: 3015 − 600 − 420 − 375 − 60 = 1560. On an edge they share with a box,
  they stacked in saved order, as boxes do on [an ordinary form](aligned-pictureboxes-on-an-ordinary-form.md). That
  was also their `.frm` order, so for them the two rules weren't told apart. Hiding one lays the rest out again. Neither has a
  Resize event.
- **A control hidden at load raises Resize at the first layout,** laid out along its edge with its saved Top kept, as
  a hidden box is on an ordinary form. Shown, it raised no Resize, since its size hadn't changed.
- **An MDI child lays out its own aligned box against its own client,** as an ordinary form does: the child's Resize,
  then the box's.

**Not measured:** `Align = 4`; several PictureBoxes on one edge of an MDI form; a screenshot of the scroll bars.

**HexIDE, on main at `eaca0940b` (2026-12-15).** #5313's fourth slice lays out one PictureBox on each of an MDI form's
top, bottom and left edges. It raises their Resize in the reverse of their `.frm` order
(`IDE/HexIDE.Runtime/MdiFormLayout.cs:80`, with the list built at `IDE/HexIDE.Runtime/VBLoader.cs:461-464`), not by
edge. It refuses to run every other shape here: `ScrollBars = False`, a Toolbar or StatusBar, `Align = 4`, two
controls on one edge, a control hidden at load, and a `TabIndex` order that isn't the reverse of the `.frm`'s
(`IDE/HexIDE.Runtime/MdiFormLayout.cs:20-69`).

## A Toolbar or StatusBar alone on its edge, and each shown again beside a PictureBox (2026-12-15, #5313, #7168)

**The question.** The section above measured a Toolbar and a StatusBar only on edges they shared with a PictureBox,
on an MDI form with no menu, and hid the Toolbar without showing it again. An MDI application is more often a menu, a
Toolbar alone at the top and a StatusBar alone at the bottom, with a View menu that hides and shows each. How are
those laid out, and where does each go when it's shown again?

**The probe.**
- **Build:** VB6 SP6 `/make`, native code and p-code, run on the guest's console, Windows 10 at 96 dpi. **Native and
  p-code logged the same lines,** apart from the MDI form's place on the desktop, which Windows' default placement moved
  from run to run. Every `Err.Number` was 0.
- **The controls** are MSCOMCTL's: a Toolbar with no buttons, saved 420 high, and a StatusBar with one panel, saved 375
  high. `TypeName` read Toolbar and StatusBar.
- **qf's MDI form** has the File menu of the first probe above. Its `.frm` lists Toolbar1 (top, saved at 0) and
  StatusBar1 (bottom, saved at 2640), and nothing else. Its child Form1 is the child of
  [An MDI form and its child at run time](an-mdi-form-and-its-child-at-run-time.md).
- **qg's MDI form** has no menu. Its `.frm` lists Toolbar1 (top, saved at 0), Picture1 (top, saved at 420, 600 high),
  Picture2 (bottom, saved at 2340, 300 high) and StatusBar1 (bottom, saved at 2640). So the Toolbar is the outer of the
  two top controls, and the StatusBar the outer of the two bottom ones.

**qf, a Toolbar alone on top and a StatusBar alone at the bottom, under a menu:**

| Step | During the statement | Reads |
|---|---|---|
| 1. `MDIForm1.Show` | MDI Resize, ScaleWidth 4500, **ScaleHeight 1860**; then MDI Activate | Toolbar1 at 0, 0, 4560 by 420. **StatusBar1 at 0, 2340**, 4560 by 375 |
| 2. `Form1.Show` | F1 Initialize; F1 Load; F1 Resize, 3870 by 885; then F1 Activate | **Form1 at 0, 0, 4110 by 1470** |
| 3. `Toolbar1.Visible = False` | **nothing, not even the MDI form's Resize** | ScaleHeight 2280. Toolbar1 kept 0, 0. Form1 unchanged |
| 4. `Toolbar1.Visible = True` | nothing | ScaleHeight 1860. Toolbar1 at 0, 0 |
| 5. `StatusBar1.Visible = False` | nothing | ScaleHeight 2235. StatusBar1 kept 0, 2340 |
| 6. `StatusBar1.Visible = True` | nothing | ScaleHeight 1860. StatusBar1 at 0, 2340 |
| 7. `MDIForm1.Width = MDIForm1.Width + 1500` | MDI Resize, ScaleWidth 6000, ScaleHeight 1860 | Toolbar1 and StatusBar1 each 6060 wide |
| 8. `MDIForm1.Height = MDIForm1.Height + 600` | MDI Resize, ScaleWidth 6000, ScaleHeight 2460 | StatusBar1 at 0, 2940 |
| 9. `Unload MDIForm1` | MDI QueryUnload, UnloadMode 1; F1 QueryUnload, UnloadMode 4; F1 Unload; MDI Unload | |

**qg, each sharing its edge with a PictureBox:**

| Step | During the statement | Reads |
|---|---|---|
| 1. `MDIForm1.Show` | MDI Resize, ScaleWidth 4500, ScaleHeight 1260; Picture1, 4560 by 600; Picture2, 4560 by 300 | Toolbar1 at 0, 0. Picture1 at 0, 420. Picture2 at 0, 2340. StatusBar1 at 0, 2640 |
| 2. `Toolbar1.Visible = False` | nothing | ScaleHeight 1680. **Picture1 moved up to 0.** Toolbar1 kept 0, 0 |
| 3. `Toolbar1.Visible = True` | nothing | ScaleHeight 1260. **Toolbar1 back at 0, and Picture1 at 420** |
| 4. `StatusBar1.Visible = False` | nothing | ScaleHeight 1635. **Picture2 moved down to 2715.** StatusBar1 kept 0, 2640 |
| 5. `StatusBar1.Visible = True` | nothing | ScaleHeight 1260. **StatusBar1 at 0, 2340, inside Picture2, which stayed at 2715** |
| 6. `MDIForm1.Height = MDIForm1.Height + 600` | MDI Resize, ScaleWidth 4500, ScaleHeight 1860 | Picture2 at 3315, StatusBar1 at 2940: the new order held |
| 7. `Unload MDIForm1` | MDI QueryUnload, UnloadMode 1; MDI Unload | |

**What the rows show:**
- **A Toolbar alone on top and a StatusBar alone at the bottom are laid out as boxes are.** Each spans the client, and
  the area left for children loses its thickness: in qf, 3015 − 300 (the menu bar) − 420 − 375 − 60 = 1860. The
  StatusBar's saved Top didn't place it: it was saved at 2640, and laid out at 2340, against the client below the menu.
- **Hiding or showing either one raises no event,** not even the MDI form's Resize, though ScaleHeight changes. A
  PictureBox raises its own Resize only when the change resizes it, as Picture2's did in the section above. A child
  isn't moved or resized.
- **Alone on its edge, each goes back to its place when shown again.** Hidden, it keeps its last position.
- **Beside a PictureBox, a Toolbar shown again went back outside it, and a StatusBar went inside it.** That's the
  ordinary form's pattern: a top or left box shown again went back where it was, and a bottom box went inside the other
  ([More aligned shapes on an ordinary form](aligned-pictureboxes-on-an-ordinary-form.md#more-aligned-shapes-on-an-ordinary-form-2026-12-15-7168)).
  The reading recorded there fits these rows too. While hidden, the Toolbar kept Top 0, and Picture1 moved to 0. The
  StatusBar kept 2640 + 375 = 3015, and Picture2 moved to 2715 + 300 = 3015. Each tie went to the control just shown,
  first in ascending order: outermost on top, innermost at the bottom.
- **The new order holds** through a later resize of the MDI form.
- **A Toolbar with buttons was no taller.** In a third project, ql, built and run the same way, qf's Toolbar has three
  buttons with no caption or picture, and the MDI form has the menu and nothing else aligned. It read 420 high, with
  `ButtonHeight` 329.9528 and `ButtonWidth` 345.2599 twips, and the area 4500 by 2235: 3015 − 300 − 420 − 60. Hiding
  it gave 2655 and raised nothing, and showing it again gave 2235.
- **The child's default size fits the cascade rule** in [Where a child opens](an-mdi-form-and-its-child-at-run-time.md#where-a-child-opens-fitted-2026-12-14-to-three-measured-sizes-and-tested-on-two-positions)
  for a fourth area, with the bars taken off. The area of 4500 by 1860 twips is 300 by 124 pixels, so k is 1 and the
  child is 274 by 98 pixels: 4110 by 1470.

**Not measured:**
- a Toolbar whose buttons have captions or pictures, or one that wraps;
- a Toolbar or StatusBar aligned left or right;
- `Align` assigned at run time on an MDI form;
- a StatusBar's `Style` or panels changing its height;
- any scaling but 96 dpi.

**HexIDE, on main at `0ce7ba785` (2026-12-15).** An MDI form with a Toolbar or a StatusBar refuses before Initialize,
naming the control: a Toolbar, which the form carries as a block, at `IDE/HexIDE.Runtime/MdiFormLayout.cs:32-39`, and a
StatusBar at `:53-54`. So do two aligned controls on one edge (`:60-61`) and a control hidden at load (`:62-63`).
