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
- a Toolbar or StatusBar, which align through the same property but weren't run;
- two controls on one edge;
- a control hidden at load;
- `ScrollBars = False`;
- setting a left control's Width;
- whether `TabIndex` or file order decides the Resize order;
- a screenshot of the scroll bars.

**HexIDE, on main at `b2c408b2d` (2026-12-14).** An MDI form with any control or menu refuses before Initialize: "An MDI
form's controls and menus are not implemented (#5313)" (`IDE/HexIDE.Runtime/VBLoader.cs:529-533`). #5313's fourth
slice runs them.
