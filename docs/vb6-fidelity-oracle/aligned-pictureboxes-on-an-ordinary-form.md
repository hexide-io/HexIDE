## Three aligned PictureBoxes on an ordinary form (2026-12-15, #7126, `/make`, native and p-code, SP6)

**The question.** #7126: HexIDE leaves an aligned PictureBox on an ordinary form at its saved position and size, so
it doesn't follow the form when the form is resized.
[An MDI form with a menu and aligned PictureBoxes](an-mdi-form-with-a-menu-and-aligned-pictureboxes.md) measured
VB6's layout on an MDI form. Does an ordinary form lay its boxes out the same way? What does the form report, and in
what order do the Resize events come? And what decides that order: the `.frm`'s order, `TabIndex`, the boxes' names
or their edges? The MDI page couldn't tell.

**The probe.**
- **Build:** VB6 SP6 `/make`, native code and p-code, run on the guest's console, Windows 10 at 96 dpi. There were three
  runs. **Native and p-code logged the same lines in each, 92, 45 and 45.** Every `Err.Number` was 0.
- **Four ordinary forms,** each with `ClientWidth = 4560` and `ClientHeight = 3015`. Form1 to Form3 have a File menu
  with one item, and Form4 has none. Each has three PictureBoxes:
  - one with `Align = 1` (top) and `Height = 600`;
  - one with `Align = 2` (bottom) and `Height = 300`;
  - one with `Align = 3` (left) and `Width = 900`.
- **Logging:** `Form_Load` logs the form and each box. `Form_Resize` logs ScaleWidth and ScaleHeight, and each box's
  Resize logs its Width and Height.

| Form | Top, bottom, left | `.frm` order | `TabIndex` 0, 1, 2 | Saved sizes |
|---|---|---|---|---|
| Form1 | Picture1, Picture2, Picture3 | Picture3, Picture2, Picture1, as on the MDI page | Picture1, Picture2, Picture3, as on the MDI page | the top box 3000 wide and the left box 1000 high, both off the layout |
| Form2 | Picture1, Picture2, Picture3 | Picture1, Picture3, Picture2 | Picture3, Picture1, Picture2 | at the layout |
| Form3 | **Picture3, Picture2, Picture1** | Picture1, Picture3, Picture2 | Picture3, Picture1, Picture2 | at the layout |
| Form4, no menu | Picture1, Picture2, Picture3 | as Form1's | as Form1's | as Form1's |

**`Sub Main`** logs before and after each statement, under `On Error Resume Next`, with a `DoEvents` before each read.
The first run shows Form1, takes it through steps 1 to 8, then shows Form2 and sets its top box's Height. The second
run takes Form3 alone, and the third Form4.

**Form1:**

| Step | During the statement | After it returned | Reads |
|---|---|---|---|
| 1. `Form1.Show` | Load, which read the form at 4800 by 3900, ScaleWidth 4560, ScaleHeight 3015, and **the boxes already laid out, but 15 twips larger:** Picture1 at 0, 0, 4575 by 600; Picture2 at 0, 2715, 4575 by 300; Picture3 at 0, 600, 900 by 2130; each `Visible` False. Then **F1 Resize, ScaleWidth 4560, ScaleHeight 3015; P1 Resize, 4560 by 600; P2 Resize, 4560 by 300; P3 Resize, 900 by 2115** | F1 Activate | Form 4800 by 3900, **ScaleWidth 4560, ScaleHeight 3015**. Picture1 at 0, 0, 4560 by 600. Picture2 at 0, 2715, 4560 by 300. Picture3 at 0, 600, 900 by 2115 |
| 2. `Picture1.Height = 1200` | **P3 Resize, 900 by 1515; P1 Resize, 4560 by 1200. No form Resize** | nothing | ScaleHeight 3015. Picture3 at 0, 1200, 900 by 1515 |
| 3. `Picture2.Visible = False` | P3 Resize, 900 by 1815. No form Resize | nothing | Picture2 reads `Visible` False and keeps 0, 2715, 4560 by 300. Picture3 900 by 1815 |
| 4. `Form1.Width = Form1.Width + 1500` | **F1 Resize, ScaleWidth 6060, ScaleHeight 3015; P1 Resize, 6060 by 1200; P2 Resize, 6060 by 300** | nothing | Form 6300 by 3900. Hidden Picture2 at 0, 2715, 6060 by 300. Picture3 unchanged |
| 5. `Form1.Height = Form1.Height + 600` | **F1 Resize, ScaleWidth 6060, ScaleHeight 3615; P3 Resize, 900 by 2415** | nothing | Form 6300 by 4500. **Hidden Picture2 still at Top 2715**, 6060 by 300 |
| 6. `Picture3.Width = 1500` | P3 Resize, 1500 by 2415, and nothing else | nothing | Picture1 and Picture2 unchanged |
| 7. `Picture2.Visible = True` | **P3 Resize, 1500 by 2115. No P2 Resize** | nothing | **Picture2 at 0, 3315**, 6060 by 300. Picture3 at 0, 1200, 1500 by 2115 |
| 8. `Unload Form1` | F1 Unload | | |

**Form2,** with both orders changed:
- **`Form2.Show`:** Load read the same as Form1's, 4575 by 600, 4575 by 300 and 900 by 2130, although Form2's boxes
  were saved at the layout's sizes. Then F2 Resize, P1 Resize, P2 Resize, P3 Resize, with Form1's sizes, and the same
  reads.
- **`Form2.Picture1.Height = 1200`:** P3 Resize, 900 by 1515; P1 Resize, 4560 by 1200; the same reads as Form1's step 2.

**Form3,** whose names are off the edges: Picture3 is the top box and Picture1 the left one.

| Step | During the statement | Reads |
|---|---|---|
| `Form3.Show` | Load read the top box 4575 by 600, the bottom 4575 by 300, the left 900 by 2130. Then **F3 Resize; P3 Resize, 4560 by 600; P2 Resize, 4560 by 300; P1 Resize, 900 by 2115**. F3 Activate came after it returned | the same layout as Form1's step 1 |
| `Form3.Width = Form3.Width + 1500` | F3 Resize, ScaleWidth 6060, ScaleHeight 3015; **P3 Resize, 6060 by 600; P2 Resize, 6060 by 300** | the left box unchanged |
| `Form3.Picture3.Height = 1200`, the top box | **P1 Resize, 900 by 1515; P3 Resize, 6060 by 1200** | the left box at 0, 1200 |
| `Form3.Picture2.Height = 600`, the bottom box | **P1 Resize, 900 by 1215; P2 Resize, 6060 by 600** | Picture2 at 0, 2415 |

**Form4,** Form1's shape with no menu:

| Step | During the statement | Reads |
|---|---|---|
| `Form4.Show` | Load read the form at 4800 by 3600, and the boxes as Form1's: 4575 by 600, 4575 by 300, 900 by 2130. Then F4 Resize, ScaleWidth 4560, ScaleHeight 3015; P1 Resize, 4560 by 600; P2 Resize, 4560 by 300; P3 Resize, 900 by 2115 | Form1's step 1 layout |
| `Form4.Width = Form4.Width + 1500` | F4 Resize, ScaleWidth 6060, ScaleHeight 3015; P1 Resize, 6060 by 600; P2 Resize, 6060 by 300 | the left box unchanged |
| `Form4.Height = Form4.Height + 600` | **F4 Resize, ScaleWidth 6060, ScaleHeight 3615; P3 Resize, 900 by 2715. No P2 Resize** | **Picture2, visible, moved to 0, 3315**, 6060 by 300. Picture3 at 0, 600, 900 by 2715 |
| `Form4.Picture1.Height = 1200` | P3 Resize, 900 by 2115; P1 Resize, 6060 by 1200 | Picture3 at 0, 1200 |

**What the rows show:**
- **An ordinary form lays its boxes out as an MDI form does.**
  - The top and bottom boxes span the client's full width.
  - The left box fills the height between them.
  - A hidden box gives its space back.

  That held in three `.frm` orders, which put the edges left, bottom, top in Form1, top, left, bottom in Form2, and
  left, top, bottom in Form3. Form4, with no menu, laid out and raised its events as Form1 did.
- **Unlike an MDI form's, an ordinary form's ScaleWidth and ScaleHeight are its whole client area.** The boxes take
  nothing from them. They read 4560 by 3015 until the form itself was resized.
- **The Resize order is by edge: top, then bottom, then left.**
  - Showing the form raised its own Resize first, then the boxes', in that order, in all four forms.
  - Resizing the form raised its own Resize, then the top box's and the bottom box's.
  - Form3's names, its `.frm` order, that order reversed and its `TabIndex` order would each have given a different
    order, so none of them decides it.
  - The MDI page's P1, P2, P3 was also top, bottom, left.
- **Resizing the form raises Resize on each box whose size changed.**
  - A width change resized the top and bottom boxes, the hidden one included.
  - A height change resized the left box only. A visible bottom box moved down to the new edge, and raised no Resize,
    since its size hadn't changed.

  That is as on the MDI form.
- **Setting a top or bottom box's Height raises the left box's Resize first, then the assigned box's.** It raises no
  form Resize. This held for the top box in all four forms, and for the bottom box in Form3. Setting the left box's
  Width raised its own Resize only.
- **A hidden box follows the form's width but keeps its Top.**
  - After the form widened, the hidden bottom box was 6060 wide, which matches the MDI form.
  - After the form grew 600 taller, the hidden box was still at Top 2715.
  - Shown again, it moved to the bottom edge, 3315. It raised no Resize, since its size hadn't changed.
- **The boxes read `Visible` False in `Form_Load`,** before the form was shown. That matches what
  [a UserControl's own properties at run time](a-usercontrols-own-properties-at-run-time.md) recorded for a
  UserControl.
- **Measured, but resisted explanation: in `Form_Load` the boxes are already laid out, but 15 twips larger.**
  - The top and bottom boxes read 4575 wide, 15 twips (one pixel at 96 dpi) more than the client's 4560.
  - The left box read 2130 high, 15 more than the 2115 between the top and bottom boxes.
  - This was so whatever size was saved: Form1's top box was saved 3000 wide and its left box 1000 high, and
    Form2's and Form3's were saved at the layout.
  - The bottom box's Top read 2715, the client's 3015 less 300, not 15 more.
  - After `Show`, every box read the client exactly.

  [AutoSize on a Label and a PictureBox](autosize-on-a-label-and-a-picturebox.md)'s Align Top box, loaded 12015 wide
  on a form 12000 wide, is 15 twips over too. Nothing here says why.

**Not measured:**
- `Align = 4` (right);
- two boxes on one edge;
- a box hidden at load;
- a Toolbar, StatusBar or UserControl aligned beside a PictureBox;
- any scaling but 96 dpi;
- a ScaleMode other than twips;
- `Move`, `Left` or `Top` on an aligned box;
- a Height change that resizes no other box.

**HexIDE, on main at `1a1723c68` (2026-12-15).** An ordinary form places an aligned PictureBox once, at its saved
position and size, and never lays it out again (#7126). `MDIAlignedControlsTests` pins that, with a top box left 900
wide on a client grown to 4500. An MDI form's boxes are laid out by #5313's fourth slice.
