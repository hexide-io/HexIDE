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
- `Align = 4` (right), since measured [below](#a-picturebox-on-the-right-edge-2026-12-22-7495-make-native-and-p-code-sp6);
- several PictureBoxes on one edge, since measured [below](#rc-rc2-and-rd-several-controls-on-one-edge);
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

**Not measured:** `Align = 4` (a PictureBox there since measured [below](#a-picturebox-on-the-right-edge-2026-12-22-7495-make-native-and-p-code-sp6)); a screenshot of the scroll bars. Several PictureBoxes on one edge of an MDI form are
measured [below](#rc-rc2-and-rd-several-controls-on-one-edge).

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

## Controls inside an aligned PictureBox, several controls on one edge, and the WindowList menu (2026-12-16, #5313, `/make`, native and p-code, SP6)

**The question.** hexide-res reran the 575 corpus MDI projects on 2026-12-16, and 201 still stopped first on the MDI
form. Three groups had shapes no row above covered:
- **34 projects have an intrinsic control on the MDI form.** In 31, the control sits inside an aligned PictureBox: 27
  directly, and 4 one level deeper. The other 3 are Data controls aligned on the form itself. A control inside a
  PictureBox should run as it does on an ordinary form. What an MDI form adds is a child that can hold focus. Does
  moving focus between the MDI form's controls and its active child raise Activate or Deactivate? And what do
  `ActiveForm` and `ActiveControl` read?
- **14 projects have two aligned controls on one edge.** In 4 they're all PictureBoxes, and 1 has three Toolbars on
  top. How do several controls on one edge stack, and where does one go when it's shown again?
- **23 projects have a `WindowList` menu.** What does the menu list?

**The probe.**
- **Build:** VB6 SP6 `/make`, native code and p-code, each EXE run on the Win10 guest's console at 96 dpi. **Native and
  p-code logged the same lines,** apart from where Windows placed the MDI form on the desktop. Every `Err.Number` was
  0. Positions are in twips.
- **ra** puts Picture1 on the MDI form, aligned to the top and 900 high, under a File menu. Inside Picture1, by
  `TabIndex`, are:
  - Text1 (1), Command1 (2) and Check1 (3);
  - Frame1 (4), holding Option1 (5) and Label2 (6);
  - Picture2 (7), holding Label3 (8);
  - Label1 (9), Line1 and Image1.

  Its child, Form1, holds a TextBox, also named Text1. Every focus and click event of those controls was logged.
  After each step, `Sub Main` called `DoEvents` and read `Screen.ActiveForm`, `Screen.ActiveControl`,
  `MDIForm1.ActiveForm`, `MDIForm1.ActiveControl` and `Form1.ActiveControl`, each as the name and its form.
- **rc and rc2 have PictureBoxes only,** three on the top edge and two on the bottom, with no menu. In rc2, the names,
  the `.frm` order, the reverse of that order and `TabIndex` each give a different order from the saved positions.
  rc2's outer bottom box, PK, is 450 high, and the inner one, PC, 300.
- **rd has three empty MSCOMCTL Toolbars on top:** TA saved at 0, TB at 420 and TC at 840, listed in the `.frm` as TB,
  TC, TA. Under them is PH, a PictureBox aligned to the top, saved at 1260, 300 high, with `Visible = False`.
- **re2 and rf2 have a File menu and a Window menu with `WindowList = True`.** In re2 the Window menu holds Cascade and
  Tile, and in rf2 nothing. Each time, `Sub Main` sent the MDI form `WM_INITMENUPOPUP` for the Window menu, as Windows
  does when a menu opens, then read the menu with `GetMenuString` and `GetMenuState`. Each message also raised
  `mnuWindow_Click`.
  - **Two earlier projects, re and rf,** read the same menus without sending the message. The Window menu then held
    only its own items at every step, ten children included.
  - **A third, rh,** tried to open the menu with `SendKeys "%w"` and read it from a Timer. Its Timer read the menu
    closed, and no Click was raised, so rh measured nothing.

### ra: focus between the MDI form's controls and its child

"M's" is a control on the MDI form, inside Picture1, and "F1's" one on the child. Events in **bold** came during the
statement, and the rest came after it, at the `DoEvents`.

| Step | Events | `Screen.ActiveForm` | `Screen.ActiveControl` | `MDIForm1.ActiveForm` | `MDIForm1.ActiveControl` |
|---|---|---|---|---|---|
| 1. `MDIForm1.Show` | **M Initialize, M Load, M Resize, Picture1 Resize**; M Activate, Picture1 GotFocus | MDIForm1 | Picture1 | Nothing | Picture1 |
| 2. `Form1.Show` | **F1 Load, F1 Resize**; Picture1 LostFocus, F1 Activate, F1's Text1 GotFocus | Form1 | F1's Text1 | Form1 | Picture1 |
| 3. `MDIForm1.Text1.SetFocus` | F1's Text1 LostFocus, M's Text1 GotFocus | MDIForm1 | M's Text1 | Form1 | Text1 |
| 4. `Form1.Text1.SetFocus` | M's Text1 LostFocus, F1's Text1 GotFocus | Form1 | F1's Text1 | Form1 | Text1 |
| 5. `MDIForm1.Command1.SetFocus` | F1's Text1 LostFocus, Command1 GotFocus | MDIForm1 | Command1 | Form1 | Command1 |
| 6. `MDIForm1.Command1.Value = True` | **Command1 Click** | MDIForm1 | Command1 | Form1 | Command1 |
| 7. `MDIForm1.Check1.Value = 1` | **Check1 Click** | not read | not read | not read | not read |
| 8. `MDIForm1.Option1.Value = True` | **Option1 Click** | MDIForm1 | Command1 | Form1 | Command1 |
| 9. `MDIForm1.Text1.SetFocus` | Command1 LostFocus, M's Text1 GotFocus | MDIForm1 | M's Text1 | Form1 | Text1 |
| 10. `MDIForm1.Picture1.Visible = False` | nothing | MDIForm1 | **M's Text1** | Form1 | Text1 |
| 11. `MDIForm1.Picture1.Visible = True` | nothing | MDIForm1 | M's Text1 | Form1 | Text1 |
| 12. `Form1.SetFocus` | M's Text1 LostFocus, F1's Text1 GotFocus | Form1 | F1's Text1 | Form1 | Text1 |
| 13. `MDIForm1.Text1.SetFocus: Unload Form1` | **F1 QueryUnload 1, F1 Unload**; M's Text1 GotFocus | MDIForm1 | M's Text1 | Nothing | Text1 |

- **`Form1.ActiveControl` read F1's Text1** from step 2 to step 12.
- **No step raised MDIForm1's Activate or Deactivate after step 1, or Form1's after step 2.**
- **After step 10,** M's Text1 read `Visible` False, Label3 read True, and `ScaleHeight` went from 1755 to 2655.
- **In step 11, every control read back where its `.frm` put it,** relative to its container: Text1 at 60, 60, Option1
  at 60, 240 and Label3 at 60, 60. `Container.Name` named Picture1, Frame1 or Picture2. `MDIForm1.Controls.Count` was
  14: the twelve controls and the two menus, each listed once.

**What the rows show:**
- **The controls inside the box run as they do on an ordinary form.** Their positions are relative to their
  container, `Container` names it, and their Click events come during the statement that raises them.
- **Focus moving between the MDI form's controls and its active child raises only LostFocus and GotFocus.** The child
  isn't deactivated when one of the MDI form's controls takes focus, and isn't activated again when it takes focus
  back. `MDIForm1.ActiveForm` stays the child throughout.
- **`Screen.ActiveForm` follows focus.** It reads the MDI form while one of the MDI form's controls has focus, or when no
  child is shown, and the child while the child's control has it.
- **`MDIForm1.ActiveControl` keeps the MDI form's last focused control** while focus is in the child, as
  `Form1.ActiveControl` keeps the child's.
- **At Show, the MDI form's first control by `TabIndex` took focus after Activate,** here Picture1 itself.
- **The focus events are posted,** as on an ordinary form ([SetFocus](setfocus.md)): each came after its statement. In
  step 13, Unload ran first, and F1's Text1 raised no LostFocus at all.
- **Hiding the box raised nothing and moved no focus.** `Screen.ActiveControl` still named the hidden Text1. A TextBox
  in the hidden box read `Visible` False and a Label read True, as each does on a form that isn't shown
  ([Visible before a form is shown](visible-before-a-form-is-shown.md)).

### rc, rc2 and rd: several controls on one edge

**rc.**
- **The boxes:** on top, PA saved at 0 (300 high), PB at 300 (600) and PC at 900 (300). At the bottom, PD at 2715,
  outermost, and PE at 2415, both 300.
- **The other orders:** the `.frm` lists PB, PC, PE, PA, PD, and `TabIndex` runs PC, PA, PB, PD, PE.

| Step | During the statement | Tops after it | `ScaleHeight` |
|---|---|---|---|
| 1. `MDIForm1.Show` | MDI Resize at 4500, 1155; then PA, PB, PC, PD, PE Resize | PA 0, PB 300, PC 900; PD 2715, PE 2415 | 1155 |
| 2. `PB.Height = 900` | PB Resize | PC 1200 | 855 |
| 3. `PA.Visible = False` | nothing | PB 0, PC 900. **Hidden PA kept 0** | 1155 |
| 4. `PA.Visible = True` | nothing | **PA 0, PB 300**, PC 1200 | 855 |
| 5. `PD.Visible = False` | nothing | PE 2715. **Hidden PD kept 2715** | 1155 |
| 6. `PD.Visible = True` | nothing | **PD 2715, PE 2415** | 855 |
| 7. `MDIForm1.Width = MDIForm1.Width + 1500` | MDI Resize at 6000, 855; then PA, PB, PC, PD, PE Resize | unchanged | 855 |

**rc2.**
- **The boxes:** on top, PM saved at 0 (300 high), PZ at 300 (600) and PB at 900 (300). At the bottom, PK at 2565
  (450), outermost, and PC at 2265 (300).
- **The other orders:** the names sort B, C, K, M, Z. The `.frm` lists PC, PB, PM, PK, PZ, and `TabIndex` runs PZ, PK,
  PB, PC, PM.

| Step | During the statement | Tops after it |
|---|---|---|
| 1. `MDIForm1.Show` | MDI Resize at 4500, 1005; then **PM, PZ, PB, PK, PC** Resize | PM 0, PZ 300, PB 900; PK 2565, PC 2265 |
| 2. `PK.Visible = False` | nothing | PC 2715. **Hidden PK kept 2565** |
| 3. `PK.Visible = True` | nothing | **PC 2715, and PK 2265, inside it** |
| 4. `PZ.Visible = False` | nothing | PB 300. **Hidden PZ kept 300** |
| 5. `PZ.Visible = True` | nothing | **PZ 300, PB 900** |
| 6. `MDIForm1.Width = MDIForm1.Width + 1500` | MDI Resize at 6000, 1005; then **PM, PZ, PB, PC, PK** Resize | unchanged |

**rd.**

| Step | During the statement | Tops after it | `ScaleHeight` |
|---|---|---|---|
| 1. `MDIForm1.Show` | MDI Resize at 4500, 1695; PH Resize, 4560 by 300 | TA 0, TB 420, TC 840. **Hidden PH at 1260** | 1695 |
| 2. `TB.Visible = False` | nothing | TC 420, and **hidden PH moved up to 840**. TB kept 420 | 2115 |
| 3. `TB.Visible = True` | nothing | **TB 420, TC 840**, PH 1260 | 1695 |
| 4. `PH.Visible = True` | nothing, not even PH's Resize | PH 1260 | 1395 |
| 5. `TA.Visible = False` | nothing | TB 0, TC 420, PH 840. TA kept 0 | 1815 |
| 6. `TA.Visible = True` | nothing | **TA 0, TB 420**, TC 840, PH 1260 | 1395 |
| 7. `MDIForm1.Width = MDIForm1.Width + 1500` | MDI Resize at 6000, 1395; PH Resize, 6060 by 300 | unchanged | 1395 |

**What the rows show:**
- **At Show, the controls on an edge stack in the order of their saved positions:** on top from the smallest `Top`, and
  at the bottom from the largest. In rc2, the names, the `.frm` order, its reverse and `TabIndex` each gave a different
  order.
- **Resize goes by edge, top then bottom, and along an edge from the outermost in.** rc2's step 6 followed the order
  that step 3 left.
- **A hidden control keeps its place in the stack and takes no space.** rd's PH, hidden at load, sat under the
  Toolbars, and moved up with them when TB was hidden. The area didn't lose PH's height until it was shown.
- **A Toolbar takes its place in the stack as a PictureBox does,** with no Resize of its own.
- **One reading fits every row here and the rows of 2026-12-15 above.** At each layout, the controls on an edge,
  hidden ones included, are ordered by their `Top` at that moment: ascending on top, and descending at the bottom. They
  are then laid out from the edge in. Where two have the same `Top`, the one just shown goes first.
  - **Without a tie,** that gives rc2's step 3. Hidden PK kept 2565, while PC had moved to 2715, so PC was now outermost
    and PK went inside it. It gives qg's StatusBar, shown again inside Picture2, for the same reason.
  - **With a tie,** it gives rc's steps 4 and 6, rc2's step 5 and rd's steps 3 and 6. In each, the control just shown
    went back outside.
  - **It's a reading, not a rule.** No other tie-breaker tried here fits all of those ties:
    - the `.frm` order and its reverse, which rd's step 3 and qg's top edge contradict between them;
    - `TabIndex`, which rd's step 3 contradicts;
    - the names, which rc2's step 5 contradicts.

    Others weren't tried.

### re2 and rf2: the WindowList menu

| Step | re2's Window menu, after Cascade and Tile | rf2's Window menu |
|---|---|---|
| 1. `MDIForm1.Show`, no child | nothing more | no items, still a popup |
| 2. `Form1.Show` | a separator, then **`&1 Form1`, checked** | `&1 Form1`, checked, with no separator |
| 3. A second Form1, `Caption = "Second"`, shown | `&1 Form1`, `&2 Second` checked | the same |
| 4. `Form1.SetFocus` | `&1 Form1` checked, `&2 Second` | the same |
| 5. `Form1.Caption = "Renamed"` | `&1 Renamed` checked, `&2 Second` | the same |
| 6. `Form1.Hide` | `&1 Second`, checked | the same |
| 7. `Form1.Show` | `&1 Second`, `&2 Renamed` checked | the same |
| 8. Eight more Form1s, Captions C1 to C8, each shown | `&1 Second` … `&8 C6`, then **`&9 C8`, checked, then `&More Windows...`** | the same |
| 9. `Unload` the second Form1 | `&1 Renamed`, `&2 C1` … `&7 C6`, **`&8 C8` checked, `&9 C7`** | the same |

**What the rows show:**
- **VB6 fills the list when the menu opens.** Read without `WM_INITMENUPOPUP`, the menu held only its own items.
- **It lists the shown children by caption, numbered from `&1`, with the active one checked.** On a menu with items of
  its own, a separator comes first.
- **A hidden child is left out, and one shown again goes to the end.**
- **With more than nine, the ninth place holds the active child, and `&More Windows...` follows.** Here C8, the active
  child, took the ninth place and C7 was left off. Unloading another child then kept C8 ahead of C7.
- **That's how the window menu behaves that Windows' own MDI client keeps for an application.** Reasoned, not
  checked: VB6 hands that menu to the client when it opens.

**Not measured:**
- a Data control aligned on an MDI form, the other 3 of res's 34;
- several controls on the left edge, or on an edge with a Toolbar or StatusBar between boxes;
- the Window menu opened by the keyboard or mouse, choosing one of its items, `More Windows...` and the dialog it
  opens;
- a `WindowList` menu below the top level, or on an MDI child's menu bar;
- a screenshot of any of it.

**HexIDE, on main at `0c1ee857c` (2026-12-16).** Each of these refuses before Initialize:
- **A control inside an aligned PictureBox** refuses by its own type name, as one directly on the MDI form would
  (`IDE/HexIDE.Runtime/MdiFormLayout.cs:76-77`).
- **Two aligned controls on one edge, and a control hidden at load,** refuse at `:94-99`.
- **A `WindowList` menu** refuses at `:68-69`.

## Toolbars and StatusBars on every edge, their geometry at run time, and a re-show that no reading fits (2026-12-17, #5313, #7210, #7168, `/make`, native and p-code, SP6)

**The question.** #7210 ran a Toolbar on the top or bottom edge and a StatusBar on the bottom, and left the other
shapes refused. What does VB6 do with a bar on the left or right edge, a StatusBar on top, or a bar saved with no
`Align` at all? What do `Width`, `Left`, `Top`, `Move`, `Height` and `Align` do to a bar at run time? Does a Toolbar
holding a control, or a Toolbar control array, load? And for the shared edge: rc's readings disagree on a bottom edge
whose outer box is the shorter one, as FormS's is on an ordinary form. Where does that box go when it's shown again?

**The probe.** Built and run as rc was. Native and p-code logged the same lines, apart from where Windows placed the
MDI form. No project wrote a load log, and no statement raised an error unless the table says so. Each MDI form has
no menu, and its client is 4560 by 3015 at load. Its `ScaleWidth` and `ScaleHeight` are those of the area left for
children, inside the client's sunken edge: 4500 by 2955 with nothing aligned. Bars are button-less unless the table
says otherwise.

**Bars on other edges.** Each project has one bar. After Show, the form was widened by 1500 and then heightened by 600.

| Project | Saved | At Show | Area | After both resizes |
|---|---|---|---|---|
| tl0 | Toolbar, `Align = 3`, 600 wide | 0, 0, 600 by 3015 | 3900 by 2955 | 600 by 3615, still at 0, 0 |
| tl3 | as tl0, with three buttons | the same | the same | the same |
| tr0 | Toolbar, `Align = 4`, 600 wide | 3960, 0, 600 by 3015 | 3900 by 2955 | at Left 5460, 600 by 3615 |
| tr3 | as tr0, with three buttons | the same | the same | the same |
| st1 | StatusBar, `Align = 1`, 375 high | 0, 0, 4560 by 375 | 4500 by 2580 | 6060 by 375 |
| st3 | StatusBar, `Align = 3`, 1200 wide | 0, 0, 1200 by 3015 | 3300 by 2955 | 1200 by 3615 |
| st4 | StatusBar, `Align = 4`, 1200 wide | 3360, 0, 1200 by 3015 | 3300 by 2955 | at Left 4860, 1200 by 3615 |
| st0 | StatusBar, no `Align` line, saved at Top 1200 | **`Align` read 1:** 0, 0, 4560 by 375 | 4500 by 2580 | 6060 by 375 |
| tn0 | Toolbar, no `Align` line, saved at Top 1200 | **`Align` read 1:** 0, 0, 4560 by 420 | 4500 by 2535 | 6060 by 420 |

**Geometry at run time.** sd has a Toolbar on top, 420 high, and a StatusBar at the bottom, 375 high. Each statement
ran after Show, in this order. Only the MDI form's Show raised Resize.

| Statement | `Err` | After it |
|---|---|---|
| `Toolbar1.Width = 3000` | 387, "'Width' property can't be set on this control" | unchanged |
| `Toolbar1.Left = 300` | 387, "'Left' property can't be set on this control" | unchanged |
| `Toolbar1.Top = 300` | 0 | unchanged |
| `Toolbar1.Move 0, 0, 3000, 900` | 0 | **unchanged: still 4560 by 420** |
| `StatusBar1.Width = 3000` | 387, as for the Toolbar | unchanged |
| `StatusBar1.Left = 300` | 387 | unchanged |
| `StatusBar1.Top = 300` | 0 | unchanged |
| `StatusBar1.Move 0, 0, 3000, 900` | 0 | **900 high, at Top 2115.** Area 4500 by 1635 |
| `StatusBar1.Height = 600` | 0 | 600 high, at Top 2415. Area 4500 by 1935 |
| `StatusBar1.Align = 1` | 0 | **on top, inside the Toolbar: Top 420,** still 600 high. Area unchanged |

**A Toolbar holding a control, and a Toolbar control array.**
- **se1:** a top Toolbar with two buttons, the first a placeholder (`Style = 4`), holds Combo1 at 60, 30, 1500 by 315.
  It loaded and ran. Combo1's `Container` was Toolbar1, and it stayed at 60, 30 when the form widened. The bar read
  420 high, and the area 4500 by 2535.
- **se2:** `Toolbar1(0)` saved at 0 and `Toolbar1(1)` at 420, both top-aligned and 420 high, stacked so. Area 4500 by
  2115. `Toolbar1(0).Visible = False` moved `Toolbar1(1)` to 0, and the hidden bar kept 0. Shown again, `Toolbar1(0)`
  went back to 0, and `Toolbar1(1)` to 420.

**A bottom edge whose outer box is the shorter one.** sf has Picture4, outermost, saved at 2715 and 300 high, and
Picture5 inside it, at 2265 and 450 high. `TabIndex` runs Picture4, Picture5, and the `.frm` lists Picture5 first.

| Step | Resize | Picture4 | Picture5 | Area height |
|---|---|---|---|---|
| `MDIForm1.Show` | the MDI form; Picture4; Picture5 | 2715 | 2265 | 2205 |
| `Picture4.Visible = False`, the outer box | none | 2715, hidden | 2565 | 2505 |
| `Picture4.Visible = True` | none | **2265, inside** | **2565, outermost** | 2205 |
| `Picture5.Visible = False`, now the outer box | none | 2715 | 2565, hidden | 2655 |
| `Picture5.Visible = True` | none | **2265, inside** | **2565, outermost again** | 2205 |

**What the rows show:**
- **A bar on the left or right edge of an MDI form is laid out as a PictureBox there is.** It keeps its saved width,
  spans the client's height, moves with the right edge, and raises no Resize. Its buttons didn't change its width.
- **A StatusBar on top sits where a Toolbar would.** On the left or right it keeps its saved width and spans the height.
- **A bar saved with no `Align` line is put on top.** VB6 read `Align` 1 for both, whatever their saved `Top`.
- **Along its edge, a bar refuses its size and position with 387, and ignores its position across the edge.** A
  Toolbar ignored `Move`'s height too. A StatusBar took it, and took `Height`. Neither change raised Resize, and the
  area lost what the bar gained.
- **`Align` set at run time moved the StatusBar inside the Toolbar already on top,** as a PictureBox's `Align` does on
  an ordinary form.
- **A Toolbar holding a control, and a Toolbar control array, load and stack as other bars do.**
- **No reading of the order after a re-show fits every row.** Picture4 shown again went inside, so "by `Top` at that
  moment, the one just shown first in a tie" (rc's reading) fails: Picture4's kept 2715 was the larger `Top`. The
  ordinary form's reading, "by the side facing the edge, the one just shown innermost on the bottom in a tie", fits
  sf. But it fails rc's step 6, where PD went back outside. And sf's last two steps repeat rc2's steps 2 and 3
  position for position: a hidden outer box 450 high, kept at 2565, and a 300-high box moved to 2715. Yet rc2's PK went
  inside and sf's Picture5 went outside. So the order after a re-show depends on something besides the positions and
  sizes: perhaps the history of earlier re-shows, z-order, the `.frm` order or `TabIndex`. Two rows can't tell those
  apart. Measured, but not explained.

**Not measured:** a Toolbar's `Height` assignment (the StatusBar's is in the table above), a bar's `Align` set to 3
or 4 at run time, a Toolbar with buttons on the left edge beside a PictureBox, and a re-show built to separate z-order
from the `.frm` order.

**HexIDE, on main at `977b9b708` (2026-12-17).** Each shape here refuses before Initialize, in
`IDE/HexIDE.Runtime/MdiFormLayout.cs`: a Toolbar hosting a control (`:51-52`), in a control array (`:53-54`), or with
`Align` other than 1 or 2 (`:55-57`); a StatusBar with `Align` other than 2 (`:95-100`); and two aligned controls on
one edge (`:133-134`).

## A PictureBox on the right edge (2026-12-22, #7495, `/make`, native and p-code, SP6)

**Asked because** #7495 runs a PictureBox with `Align = 4` on an MDI form, which HexIDE refuses before Initialize. The
first section here measured the left edge, and Toolbars and StatusBars on the right edge are measured
[above](#toolbars-and-statusbars-on-every-edge-their-geometry-at-run-time-and-a-re-show-that-no-reading-fits-2026-12-17-5313-7210-7168-make-native-and-p-code-sp6),
but no PictureBox there.

**The probes.** VB6 SP6 `/make`, native code and p-code, each EXE run on the Win10 guest's console at 96 dpi. Each MDI form
is the first section's, with `ClientWidth = 4560`, `ClientHeight = 3015` and a File menu. Each PictureBox's Resize logs its
Width and Height, and `Sub Main` reads every control after each step, after a `DoEvents`.
- **ta** is the first section's form with its left box moved to the right: `Picture1` (`Align = 1`, 600 high,
  `TabIndex = 0`), `Picture2` (`Align = 2`, 300 high, `TabIndex = 1`) and `Picture3` (`Align = 4`, 900 wide,
  `TabIndex = 2`). The `.frm` lists them Picture3, Picture2, Picture1. `Form1` is an MDI child.
- **tb** has only `Picture3` on the right edge.
- **tc** is ta with the `.frm` order reversed: Picture1, Picture2, Picture3.

**Native and p-code logged the same lines,** apart from the MDI form's own Left and Top, which Windows' default placement
moves from one launch to the next. Every `Err.Number` was 0.

ta:

| Step | During the statement | Reads after it |
|---|---|---|
| 1. `MDIForm1.Show` | MDI Resize at 3600 by 1755; P1 Resize, 4560 by 600; P2, 4560 by 300; **P3, 900 by 1815** | ScaleWidth 3600, ScaleHeight 1755. **Picture3 at 3660, 600, 900 by 1815.** Picture2 at 0, 2415; Picture1 at 0, 0 |
| 2. `Form1.Show` | F1 Resize | Form1 at 0, 0, 3210 by 1365 |
| 3. `Picture1.Height = 1200` | P3 Resize, 900 by 1215; P1 Resize, 4560 by 1200. No MDI Resize | ScaleWidth 3345, ScaleHeight 1155. Picture3 at 3660, 1200, 900 by 1215 |
| 4. `MDIForm1.Width = MDIForm1.Width + 1500` | MDI Resize at 4845 by 1155; P1 Resize, 6060 by 1200; P2 Resize, 6060 by 300. **No P3 Resize** | MDI form 6300 by 3600. **Picture3 at 5160**, 1200, 900 by 1215 |
| 5. `MDIForm1.Height = MDIForm1.Height + 900` | MDI Resize at 4845 by 2055; **P3 Resize, 900 by 2115** | MDI form 6300 by 4500, ScaleWidth 5100, ScaleHeight 2055. Picture3 at 5160, 1200, 900 by 2115; Picture2 at 0, 3315 |
| 6. `MDIForm1.Picture3.Width = 1200` | **P3 Resize, 1200 by 2115. No MDI Resize** | **Picture3 at 4860**, 1200, 1200 by 2115. ScaleWidth 4800, ScaleHeight 2055 |
| 7. `Form1.WindowState = vbMaximized` | F1 Resize | Form1 at −120, −465, 5040 by 2640, ScaleWidth 4800, ScaleHeight 2055 |
| 8. `Unload MDIForm1` | MDI QueryUnload, UnloadMode 1; F1 QueryUnload, 4; F1 Unload; MDI Unload | then MDI and F1 Terminate |

tb, the box alone:

| Step | During the statement | Reads after it |
|---|---|---|
| 1. `MDIForm1.Show` | MDI Resize at 3600 by 2655; P3 Resize, 900 by 2715 | Picture3 at 3660, 0, 900 by 2715 |
| 2. `Form1.Show` | F1 Resize | Form1 at 0, 0, 2820 by 1875 |
| 3. `MDIForm1.Width = MDIForm1.Width + 1500` | MDI Resize at 5100 by 2655. No P3 Resize | Picture3 at 5160, 0, 900 by 2715 |
| 4. `MDIForm1.Height = MDIForm1.Height + 900` | MDI Resize at 5100 by 3555; P3 Resize, 900 by 3615 | Picture3 at 5160, 0, 900 by 3615 |
| 5. `MDIForm1.Picture3.Width = 1200` | P3 Resize, 1200 by 3615. No MDI Resize | Picture3 at 4860, 0, 1200 by 3615. ScaleWidth 4800 |
| 6. `Form1.WindowState = vbMaximized` | F1 Resize | Form1 at −120, −465, 5040 by 4140 |

tc gave ta's geometry and ta's Resize events, in the same order, at its first two steps (`MDIForm1.Show` and
`Picture1.Height = 1200`). **tc shows no child form, so its wider form isn't ta's.** `MDIForm1.Width = MDIForm1.Width + 1500`
raised MDI Resize at **5100** by 1155, then P1 Resize at 6060 by 1200 and P2 Resize at 6060 by 300, with no P3 Resize.
ta's same step, with Form1 shown, read 4845 by 1155. The MDI form was 6300 by 3600 in both, and Picture3 was at 5160,
1200, 900 by 1215 in both.

*Corrected 2026-12-22, from the same run's raw output:* this paragraph first said tc gave ta's geometry at the wider
form too. It didn't: tc's ScaleWidth was 5100 there, not ta's 4845. ta had shown Form1 and tc hadn't, which is the
likeliest reason, though nothing measured that separately. A Codex lane caught it by refusing to pin 5100 against
this page's 4845.

**What the rows show:**
- **A PictureBox on the right edge is the left box mirrored.** It keeps its saved width and spans the height between the
  top and bottom boxes, which own the corners. Its Left is the area's right edge less its width.
- **When the form widens, the box follows the right edge and raises no Resize.** When the form grows taller, it raises
  Resize at its new height.
- **Setting its `Width` at run time is taken.** The box grows to the left and keeps its right edge. It raises its own
  Resize but no MDI Resize, and the area narrows by the difference.
- **The `.frm` order changes nothing here.** ta and tc raised Resize as Picture1, Picture2, Picture3. That's the
  reverse of ta's `.frm` order and the same as tc's. Both probes give `TabIndex` and the names that same order, so they
  can't tell those two apart.
- **ScaleWidth 3345 in step 3 is the MDI area's vertical scroll bar,** as in the first section's step 4: Form1 was
  1365 high and the area had become 1155. tc showed no child, and read 3600 there.

**Not measured here:** a right box beside a left one, two boxes on the right edge, and setting a left box's Width. The next
section measures all three.

**HexIDE, on main at `233a8935c` (2026-12-22).** A PictureBox with `Align = 4` refuses before Initialize, as
"MDIForm (PictureBox Align 4)" (`IDE/HexIDE.Runtime/MdiFormLayout.cs:150-151`).

## An MDI form resized with aligned PictureBoxes, a size assigned in its first Resize or its Load, and two boxes on a side (2026-12-22, #7725, `/make`, native and p-code, SP6)

**The questions.** The sections above widen and grow an MDI form. These rows shrink it, maximize and minimize it, take its
menu away, and assign a size while it is still being shown.

**The probe.** VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on
2026-12-22 (hexide-int). The two builds logged the same lines. `Sub Main` ran each statement with two `DoEvents` after it.
The MDI form is 4800 by 3600 with a one-item menu. Picture1 is on the top edge, 600 high; Picture2 on the bottom, 300
high; Picture3 on a side, 900 wide.

**Resizing.** rz1 has only a right box, rz2 only a left box, and rz3 all three with Picture3 on the right. Everything ran
during the statement, the MDI form's Resize first:

| Change | rz1 and rz2, after the form's Resize | rz3, after the form's Resize |
|---|---|---|
| narrower | nothing | Picture1, Picture2 |
| shorter | Picture3 | Picture3 |
| wider and taller, or narrower and shorter, by one `Move` | Picture3 | Picture1, Picture2, Picture3 |
| wider and shorter, by one `Move` | Picture3 | Picture1, Picture2, Picture3 |
| `WindowState = vbMaximized`, and back to `vbNormal` | Picture3 | Picture1, Picture2, Picture3 |
| `vbMinimized`, and back to `vbNormal` | nothing | nothing |
| from `vbMinimized` to `vbMaximized` | Picture3 | Picture1, Picture2, Picture3 |

- **A box raises Resize when its own size changed,** and not when it only moved.
- **Minimized,** the MDI form read a scale of 0 by 0, and each box kept its place and size.
- **`Picture3.Width = 0` gives 15,** one pixel, with one Resize. 1500 and 900 were taken as given.
- **`Picture3.Visible`** raised no Resize either way. The MDI form's `ScaleWidth` took in the box's 900, then gave it back.
- **Hiding the menu's only item, or showing it again,** raised nothing during the statement. At the `DoEvents` came the MDI
  form's Resize, then Picture3's. The form kept its 3000 height, so its `ScaleHeight` changed by 300.

**A size assigned in the MDI form's first Resize** is allowed, and raises no error. `MDIForm1.Show` had raised Load, then
this Resize. All of it ran before `Show` returned:

| Statement in the first Resize | With only a right box | With all three |
|---|---|---|
| `Picture3.Width = 1200` | Picture3 Resize **twice**, both at 1200 | Picture1, Picture2, Picture3, **Picture3** |
| `Width = Width + 600` | the form's Resize again, inside the assignment; Picture3 | the form's again; Picture1, Picture2, Picture3 |
| `Height = Height + 600` | the same | the same |

- **Those are the only Resizes.** When the handler returned, nothing was raised for the layout that had been waiting.
- **The MDI form's Activate** followed at the `DoEvents`. With a `DoEvents` in the handler before `Picture3.Width = 1200`,
  Activate ran there, and the Resizes were the same.

**A size assigned in the MDI form's Load,** with only a right box:

| Statement in Load | During the assignment | At the end of `Show` |
|---|---|---|
| `Picture3.Width = 1200`, with or without a `DoEvents` before it | Picture3 Resize twice | the form's Resize only |
| `Width = Width + 600`, or `Height = Height + 600` | the form's Resize, Picture3 Resize | the form's Resize only |

**A saved `WindowState`,** with only a right box:

| Saved | At `Show` | Then `WindowState = vbNormal` |
|---|---|---|
| 1 | the form's Resize only, at a scale of 0 by 0. **No Activate.** Picture3 read 900 by 2730 | the form's Resize, Picture3 at 900 by 2715; then Activate |
| 2 | the form's Resize, Picture3 at 14460, 0, 900 by 10275; then Activate | the form's Resize, Picture3 at 3660, 0, 900 by 2715 |

**Two boxes on the left or right edge.** PictureA is 900 wide and PictureB 600, PictureA first in the file. The MDI form is
9240 by 6585 with no menu.

| Saved `Left` | At `Show` |
|---|---|
| both on the left: A 0, B 900 | A at 0, B at 900 |
| both on the left: A 900, B 0 | B at 0, A at 600 |
| both on the left: A 0, B 0 | **B at 0,** A at 600 |
| both on the right: A 7800, B 8400 | A at 7500, B at 8400 |
| both on the right: A 8400, B 7800 | B at 7500, A at 8100 |
| A on the left, B on the right | A at 0, B at 8400 |

- **The saved `Left` orders them,** and with equal `Left`s on the left edge, the later one in the file is outermost. Equal
  `Left`s on the right edge weren't tried.
- **Resize runs outermost first,** at `Show` and when the form grows taller. With one box on each side, the left one's ran
  first.
- **Assigning one box's `Width`** raises only its own Resize, though the inner box moves.
- **Hiding a box** raises no Resize. The other closes up to the edge, and both go back when it's shown again.

**HexIDE, on main at `10e4184e7` (2026-12-22, read, not run).** An MDI form with a PictureBox on its right edge refuses to run.
PR #7733 runs it, and refuses the resizes above, which #7725 tracks.

### A Timer, a CommonDialog or an ImageList on the MDI form changes nothing (2026-12-22, #7725, `/make`, native and p-code, SP6)

**The question.** An MDI form often holds a control with no window at run time. Does one change the boxes' places, or which
Resizes are raised?

**The probe.** VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on
2026-12-22 (hexide-int). The two builds logged the same lines. Four projects are rz1, above, with one thing added to the MDI
form: a Timer (saved disabled), a CommonDialog, an ImageList, and all three.

**All four logged what rz1 logged, line for line:** 21 statements, with every event, the MDI form's size and scale, and
Picture3's place after each. That covers `Show`, the resizes by `Width`, `Height` and `Move`, `Picture3.Width`, the three
window states, and hiding the box and the menu's only item, then showing them again.

**Not measured:** an enabled Timer; these controls beside boxes on the other edges; the controls' own `Left` and `Top`.

### Window states at the same size, sizes below zero, `AutoSize` and `ZOrder` with a box on a side (2026-12-24, #7725, `/make`, native and p-code, SP6)

**The questions.** Does an MDI form raise Resize when its state changes and its size doesn't? What does a side box do with a size below
zero, with `AutoSize` when it has no picture, and with `ZOrder`?

**The probe.** 16 projects, each EXE run unelevated on a Win10 guest's console on 2026-12-24 (hexide-int). The two builds logged the same
lines in every project. On that guest a maximized MDI form reads `-120, -120, 29040, 17640`. A person's change is the system menu's command, posted: `PostMessage MDIForm1.hWnd, &H112, &HF030&, 0`.

**Each new state raises the form's Resize once, whatever happens to the size:**

| Step, with one box on the right or the left | Form's Resize | Box's Resize | When |
|---|---|---|---|
| `Move -120, -120, 29040, 17640`, the maximized size | once | once | inside the statement |
| then `WindowState = 2`, at that size | once | none | inside |
| `WindowState = 0`, at that size | once | none | inside |
| `WindowState = 1`, then `= 2` | once each | none | inside |
| a person restores, then maximizes, at that size | once each | none | after the statement that posted it |
| `WindowState = 2` from a smaller size, and `= 0` back | once each | once each | inside |
| `WindowState = 2: WindowState = 0` on one line | twice | twice | inside, each with its own size |
| a person maximizes a smaller form, and restores it | once each | once each | after |
| a person minimizes it, and restores it | once each | none | after |

A form saved with `WindowState` 2 whose saved size is already the maximized one raises what any form does when it's first shown: Load,
Resize, the box's Resize, and Activate after `Show` has returned.

**Sizes below zero,** on a lone right or left box, on a right box with a top and a bottom one, and on one box on each side:

| Statement | Result |
|---|---|
| `Width = -10`, `Width = -1` on a side box | error 380 "Invalid property value", and nothing changes |
| `Height = -10` on a lone side box, or on the top or bottom box | the same |
| `Width = -0.5`, `Width = -0.4` on a side box | no error: the box is 15 twips wide, and raises its Resize |
| `Height = -0.5` on the top box, or on the bottom one | no error: 15 twips high. The side box's Resize comes first, then its own |
| `Move 0, 0, -10` on a lone side box | error 5 "Invalid procedure call or argument", and nothing changes |

So these boxes follow the rule for any PictureBox: the size is rounded to whole twips first, and only one still below zero is refused.

**`AutoSize = True`, `ZOrder 1` and `ZOrder 0`** raised no error and no event, and moved nothing, on a side box or the top one, in each of
the four layouts. No box had a picture, so `AutoSize` with one isn't settled here.

## A Toolbar on an MDI form's left or right edge (2026-12-22, #7432, `/make`, native and p-code, SP6)

**The probe.** As above, on an MDI form of 9240 by 6585 with no menu. The bar is an `MSComctlLib.Toolbar` saved with
`Align` 3 or 4, `ButtonWidth` 609 and `ButtonHeight` 582, which are HIMETRIC.

| Saved | The bar, `Align = 3` | The bar, `Align = 4` | The MDI form's scale |
|---|---|---|---|
| 1500 wide, two buttons | 0, 0, 1500 by 6000 | 7500, 0, 1500 by 6000 | 7440 by 5940 |
| 700 wide, three buttons | 0, 0, **705** by 6000 | 8295, 0, 705 by 6000 | 8235 by 5940 |
| 900 wide, no buttons | 0, 0, 900 by 6000 | 8100, 0, 900 by 6000 | 8040 by 5940 |
| 1500 wide, two buttons, and a PictureBox 600 high on the top edge | 0, 600, 1500 by 5400 | 7500, 600, 1500 by 5400 | 7440 by 5340 |

- **The bar keeps its saved width,** spans the height the top edge leaves, and doesn't grow or shrink to its buttons.
- **`Bar1.Width = 1200` was ignored,** with no error, in all eight.
- **A wider MDI form** moves the right bar with its edge, and a taller one makes either bar taller.
- **Hiding the bar** gives its width to the MDI form's `ScaleWidth`, and showing it takes it back. Neither raised a Resize.
- **Two buttons fit across 1500,** at `Left` 0 and 345.2599, both at `Top` 30.04725 and 345.2599 by 329.9528, which is the
  saved 609 by 582 HIMETRIC. **Across 705
  the third wrapped,** to `Left` 0 and `Top` 360. They read the same after the form grew.

A Toolbar on an ordinary form's side is in [the Toolbar page](in-box-controls-the-toolbar.md).
