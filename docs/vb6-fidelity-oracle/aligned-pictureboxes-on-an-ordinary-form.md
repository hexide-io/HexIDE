## Three aligned PictureBoxes on an ordinary form (2026-12-15, #7126, `/make`, native and p-code, SP6)

**The question.** #7126: HexIDE leaves an aligned PictureBox on an ordinary form at its saved position and size, so
it doesn't follow the form when the form is resized.
[An MDI form with a menu and aligned PictureBoxes](an-mdi-form-with-a-menu-and-aligned-pictureboxes.md) measured
VB6's layout on an MDI form. Does an ordinary form lay its boxes out the same way? What does the form report, and in
what order do the Resize events come? And what decides that order: the `.frm`'s order, `TabIndex`, the boxes' names
or their edges? The MDI page couldn't tell.

**The probe.**
- **Build:** VB6 SP6 `/make`, native code and p-code, run on the guest's console, Windows 10 at 96 dpi. There were four
  runs. **Native and p-code logged the same lines in each, 92, 45, 45 and 113.** Every `Err.Number` was 0.
- **Six ordinary forms,** each with `ClientWidth = 4560` and `ClientHeight = 3015`. Form4 has no menu, and the others
  have a File menu with one item. Each has three PictureBoxes:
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
| Form5 | Picture1, Picture2, Picture3 | as Form1's | as Form1's | at the layout |
| Form6, which sets `Picture1.Height = 1200` in `Form_Load` | Picture1, Picture2, Picture3 | as Form1's | as Form1's | at the layout |

**`Sub Main`** logs before and after each statement, under `On Error Resume Next`, with a `DoEvents` before each read.
The first run shows Form1, takes it through steps 1 to 8, then shows Form2 and sets its top box's Height. The second
run takes Form3 alone, and the third Form4. The fourth takes Form5 through the steps below, then shows Form6.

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

**Form5,** for `Visible` on each edge and a resize the window system makes:

| Step | During the statement | Reads |
|---|---|---|
| 1. `Form5.Show` | as Form1's step 1 | as Form1's step 1 |
| 2. `Picture1.Visible = False`, the top box | **P3 Resize, 900 by 2715** | the hidden Picture1 keeps 0, 0, 4560 by 600. **Picture3 at 0, 0**, 900 by 2715 |
| 3. `Form5.Width = Form5.Width + 1500` | F5 Resize; **P1 Resize, 6060 by 600**, the hidden box; P2 Resize, 6060 by 300 | the hidden Picture1 at 0, 0, 6060 by 600 |
| 4. `Form5.Height = Form5.Height + 600` | F5 Resize; P3 Resize, 900 by 3315 | Picture2 moved to 0, 3315. Picture3 at 0, 0, 900 by 3315 |
| 5. `Picture1.Visible = True` | P3 Resize, 900 by 2715. No P1 Resize | Picture1 at 0, 0, 6060 by 600. Picture3 at 0, 600, 900 by 2715 |
| 6. `Picture3.Visible = False`, the left box | **nothing** | the hidden Picture3 keeps 0, 600, 900 by 2715 |
| 7. `Picture1.Height = 900`, with the left box hidden | **P3 Resize, 900 by 2415, the hidden box; P1 Resize, 6060 by 900** | **the hidden Picture3 moved to 0, 900**, 900 by 2415 |
| 8. `Form5.Height = Form5.Height + 600` | F5 Resize; **P3 Resize, 900 by 3015, the hidden box** | the hidden Picture3 at 0, 900, 900 by 3015. Picture2 at 0, 3915 |
| 9. `Picture3.Visible = True` | nothing | Picture3 at 0, 900, 900 by 3015 |
| 10. `MoveWindow` from `user32`, on `Form5.hWnd`: 100 pixels wider and 40 higher, at the same place | **F5 Resize; P1 Resize, 7560 by 900; P2 Resize, 7560 by 300; P3 Resize, 900 by 3615** | form 7800 by 5700. Picture2 at 0, 4515 |

**Form6,** whose `Form_Load` sets the top box's Height before the form is shown:
- **In `Form_Load`, before the assignment:** the boxes read as Form1's did there, 4575 by 600, 4575 by 300 and 900 by
  2130.
- **The assignment raised four Resizes, inside `Form_Load`:** P1, 4560 by 1200; P2, 4560 by 300; P3, 900 by 1515; then
  P1 again, 4560 by 1200. The boxes then read 0, 0, 4560 by 1200; 0, 2715, 4560 by 300; and 0, 1200, 900 by 1515.
- **`Form6.Show` raised F6 Resize, and no box Resize.** F6 Activate came after it returned, and the reads were the
  same.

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
  - Showing the form raised its own Resize first, then the boxes', in that order, in Form1 to Form5.
  - Resizing the form raised its own Resize, then the boxes'. That held for `Width` and `Height` assignments and for
    a resize by `MoveWindow`, which goes through the window system as a drag of the frame would.
  - Form3's names, its `.frm` order, that order reversed and its `TabIndex` order would each have given a different
    order, so none of them decides it.
  - The MDI page's P1, P2, P3 was also top, bottom, left.
- **Resizing the form raises Resize on each box whose size changed, a hidden one included.**
  - A width change resized the top and bottom boxes.
  - A height change resized the left box.
  - A visible bottom box moved down to the new edge, and raised no Resize, since its size hadn't changed.

  That is as on the MDI form.
- **An assignment to a box lays the boxes out again, with no form Resize.** Each other box whose size changed raises
  Resize first, then the assigned box raises its own, if its size changed.
  - **`Height`:** on the top box in Form1 to Form5, with the left box hidden in Form5, and on the bottom box in Form3.
  - **`Width`:** on the left box in Form1.
  - **`Visible`:** on the bottom box in Form1, and on the top and left boxes in Form5.

  A box shown or hidden keeps its own size, so it raised no Resize of its own. Hiding the left box changed no other
  box's size, and raised nothing.
- **A hidden box is laid out along its edge, but not across it.**
  - **A hidden top or bottom box takes the client's width,** and keeps its Top. After the form grew 600 taller, the
    hidden bottom box was still at Top 2715. Shown again, it moved to the bottom edge, 3315.
  - **A hidden left box takes the Top and height a visible one would.** When the top box's Height changed, it moved to
    Top 900. It also took the height between the top and bottom boxes, there and when the form grew.
  - **Either way, its Resize comes as a visible box's would.** Shown again, it raised none, since it was already at
    its size.
- **Every box's Resize at Show came from the first layout after load, not from Show itself.**
  - In Form6, the Height set in `Form_Load` laid the boxes out. Each raised Resize there, in edge order, and then the
    assigned box raised its own. Show then raised the form's Resize alone.
  - Reasoned, not measured: in each form, the first layout after load changed every box's size, from the 15 twips
    larger it read in `Form_Load` to the client's. In Form1 to Form5 that layout came at Show.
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
- a user's drag of the frame (`MoveWindow` stands in for it);
- any scaling but 96 dpi;
- a ScaleMode other than twips;
- a Height change that resizes no other box.

A right box, several boxes on one edge, a box hidden at load, a statement in `Form_Load`, `Move`, `Left` and `Top`, and
a Toolbar, StatusBar or UserControl beside the boxes are measured
[below](#more-aligned-shapes-on-an-ordinary-form-2026-12-15-7168).

**HexIDE, on main at `1a1723c68` (2026-12-15).** An ordinary form places an aligned PictureBox once, at its saved
position and size, and never lays it out again (#7126). `MDIAlignedControlsTests` pins that, with a top box left 900
wide on a client grown to 4500. An MDI form's boxes are laid out by #5313's fourth slice.

## More aligned shapes on an ordinary form (2026-12-15, #7168)

**The question.** #7126 measured one PictureBox on each of the top, bottom and left edges, each visible when the form
loaded. #7168 lists what that left out:
- a right box;
- several boxes on one edge;
- a box hidden at load;
- a statement in `Form_Load` that changes the layout;
- an assignment to a box's other size or its position;
- `Align` set at run time;
- an aligned box inside a Frame;
- a Toolbar, StatusBar or UserControl aligned beside the boxes.

**The probe.**
- **Build:** VB6 SP6 `/make`, native code and p-code, run on the guest's console, Windows 10 at 96 dpi. The forms
  were spread over seven projects, and **native and p-code logged the same lines in each.** An `Err.Number` other than
  0 is given in its row.
- **Every form** has `ClientWidth = 4560` and `ClientHeight = 3015`, and no menu.
- **Logging:** as above. Each read lists the form, then every control's Visible, Align, Left, Top, Width and Height.
  A Toolbar and a StatusBar declare no Resize event, so only their reads show them.
- **The shape,** unless a row says otherwise, is #7126's Form2: Picture1 at the top, 600 high; Picture2 at the
  bottom, 300 high; Picture3 at the left, 900 wide; saved at the layout.
- **`/make` loads each form to compile it,** and that ran a UserControl's own Resize, logging lines before the program
  started. They aren't rows here.

**A box on each edge.** FormR and FormB have Picture2 at the top (600 high), Picture4 at the bottom (300), Picture3 at
the left (1200 wide) and Picture1 at the right (900 wide). The `.frm` lists Picture3, Picture1, Picture4, Picture2,
and `TabIndex` 0 to 3 is Picture4, Picture1, Picture2, Picture3.

| Step, FormR | During the statement | Reads |
|---|---|---|
| `FormR.Show` | R Resize; **Picture2, 4560 by 600; Picture4, 4560 by 300; Picture3, 1200 by 2115; Picture1, 900 by 2115** | **Picture1 at 3660, 600, 900 by 2115** |
| `Picture2.Height = 1200`, the top box | Picture3, 1200 by 1515; Picture1, 900 by 1515; Picture2, 4560 by 1200 | the left and right boxes at Top 1200 |
| `Picture1.Width = 1500`, the right box | Picture1, 1500 by 1515, and nothing else | Picture1 at Left 3060 |
| `FormR.Width = FormR.Width + 1500` | R Resize; Picture2, 6060 by 1200; Picture4, 6060 by 300 | **Picture1 moved to Left 4560,** with no Resize |
| `FormR.Height = FormR.Height + 600` | R Resize; Picture3, 1200 by 2115; Picture1, 1500 by 2115 | Picture4 at Top 3315 |

**Several boxes on one edge.** FormE has three top boxes and a left one, Picture4. FormS has three top boxes, two
bottom and two left. Each sets the orders a rule might follow against each other:

| Form, edge | Thickness | `.frm` order | `TabIndex` order | Saved nearest the edge first | **Laid out, outermost first** |
|---|---|---|---|---|---|
| FormE, top | Picture1 300, Picture2 450, Picture3 600 | 2, 3, 1 | 3, 1, 2 | 3, 2, 1 | **3, 2, 1**, at Tops 0, 600, 1050 |
| FormS, top | Picture1 600, Picture2 300, Picture3 450 | 1, 3, 2 | 3, 2, 1 | 2, 1, 3 | **2, 1, 3**, at Tops 0, 300, 900 |
| FormS, bottom | Picture4 300, Picture5 450 | 5, 4 | 5, 4 | 4, 5 | **4, 5**, at Tops 2715, 2265 |
| FormS, left | Picture6 600, Picture7 900 | 7, 6 | 7, 6 | 6, 7 | **6, 7**, at Lefts 0, 600 |

| Step | During the statement | Reads |
|---|---|---|
| `FormE.Show` | E Resize; Picture3, Picture2, Picture1, each 4560 wide; Picture4, 900 by 1665 | as in the table |
| `FormE.Picture2.Visible = False`, the middle top box | Picture4, 900 by 2115 | **Picture1 moved up to Top 600,** with no Resize |
| `FormE.Picture1.Height = 900`, the inner top box | Picture4, 900 by 1515; Picture1, 4560 by 900 | Picture4 at Top 1500 |
| `FormE.Picture2.Visible = True` | Picture4, 900 by 1065 | **Picture2 back at 600, and Picture1 at 1050** |
| `FormS.Show` | S Resize; Picture2, Picture1, Picture3; Picture4, Picture5; Picture6, 600 by 915; Picture7, 900 by 915 | as in the table |
| `FormS.Height = FormS.Height + 600` | S Resize; Picture6 and Picture7, each 1515 high | the bottom boxes at Tops 2865 and 3315 |
| `FormS.Picture1.Visible = False` | Picture6 and Picture7, each 2115 high | Picture3 moved up to Top 300 |
| `FormS.Picture1.Visible = True` | Picture6 and Picture7, each 1515 high | Picture1 at 300 again, and Picture3 at 900 |

A later run took FormS further, after Show. No statement raised an error.

| Statement | Resize, in order | Reads |
|---|---|---|
| `Picture6.Visible = False`, the outer left box | none | Picture7 moved to Left 0. The hidden Picture6 kept 0, 1350 |
| `FormS.Height = FormS.Height + 600` | S Resize; **Picture7, then the hidden Picture6,** each 1515 high | the bottom boxes at 2865 and 3315 |
| `Picture6.Visible = True` | none | **Picture6 back at Left 0, and Picture7 at 600** |
| `Picture4.Visible = False`, the outer bottom box | Picture6 and Picture7, each 1815 high | Picture5 moved down to 3165. The hidden Picture4 kept 3315 |
| `Picture4.Visible = True` | Picture6 and Picture7, each 1515 high | **Picture4 at 2865, inside Picture5, which stayed at 3165** |
| `Picture3.Top = 0`, the inner top box | none | **Picture3 at 0, Picture2 at 450 and Picture1 at 750:** the stack reordered |
| `Picture7.Left = 0`, the inner left box | none | **Picture7 at Left 0, and Picture6 at 900** |
| `Picture3.Move 0, 0` | none | unchanged |
| `FormS.Height = FormS.Height + 600` | S Resize; Picture7, Picture6, each 2115 high | the new order held |

**A box hidden at load.** FormH's top box, Picture1, has `Visible = False` in the `.frm`.
- **In `Form_Load`:** Picture1 read 0, 0, 4575 by 600. **The left box read 0, 0, 900 by 2730:** laid out as if there
  were no top box, and 15 twips over, as #7126's were. The bottom box read 0, 2715, 4575 by 300.
- **`FormH.Show`:** H Resize; **Picture1, 4560 by 600, still hidden**; Picture2, 4560 by 300; Picture3, 900 by 2715.
  Picture1 then read 0, 0, 4560 by 600, and Picture3 0, 0, 900 by 2715.
- **`FormH.Picture1.Visible = True`:** Picture3, 900 by 2115, and no Picture1 Resize. Picture3 moved to 0, 600.

**A statement in `Form_Load`.** Before it, each form read its boxes 15 twips over, as #7126's did.
- **FormW, `Me.Width = Me.Width + 1500`:** W Resize, ScaleWidth 6060; then **Picture1, 6060 by 600; Picture2, 6060 by
  300; Picture3, 900 by 2115, all inside `Form_Load`.** The boxes then read the client exactly. **`FormW.Show` raised
  the form's Resize alone.**
- **FormV, `Picture2.Visible = False`, the bottom box:** **Picture1, 4560 by 600; Picture2, 4560 by 300; Picture3, 900
  by 2415, all inside `Form_Load`, with no form Resize.** **`FormV.Show` raised the form's Resize alone.** Picture2
  then read hidden at 0, 2715.

**The 15 twips.** FormZ's boxes have `BorderStyle = 0`, no border. FormY has `BorderStyle = 1`, Fixed Single, and read
4650 by 3450. Each was loaded and not shown. Both read their boxes as #7126's did in `Form_Load`: 4575 by 600, 4575
by 300 and 900 by 2130.

**Assignments to a box's other size and its position,** after Show, on FormA (Form2's shape) and FormB (FormR's).
Each row changed nothing and raised no event, unless it says otherwise.

| Statement | Box | `Err.Number` |
|---|---|---|
| `Width = 3000` | top, bottom | **387** |
| `Left = 300` | top, bottom | **387** |
| `Height = 1000` | left, right | **387** |
| `Top = 300` | left, right | **387** |
| `Top = 300` | top, bottom | 0 |
| `Left = 300` | left, right | 0 |
| `Move 120, 120` | left | 0 |
| `Move 0, 0, 3000` | top | 0 |
| `Move 300` | top | 0 |
| `Move 0, 0, 4560, 900` | top | 0, and **laid out as `Height = 900` would be:** Picture3 and Picture1, the left and right boxes, each 1815 high, then Picture2, 4560 by 900 |
| `Move 0, 600, 1500` | left | 0, and laid out as `Width = 1500` would be: Picture3, 1500 by 1815 |

A later run read each 387's `Err.Description` on FormB: "'Width' property can't be set on this control" for the top
box's Width, and the same with 'Left', 'Height' and 'Top' for the top box's Left, the left box's Height and the right
box's Top. `Err.Source` was the project's name. Native and p-code read the same.

Another run, on FormL and FormN in Form2's shape, raised the same 387 for the top box's `Width = 3000`:
- in `Form_Load`;
- on a form loaded and not shown;
- after Show, as `Picture1.Width = Picture1.Width`, its own value;
- on the top box hidden.

None changed the box. FormL's Show then raised its Resize and every box's, as the first layout.

**`Align` set at run time.** `FormA.Picture2.Align = 1` made the bottom box a top box, with no error and no event. It
went inside the top box already there, at 0, 600, 4560 by 300. The left box moved to 0, 900, still 2115 high. A later
`FormA.Height = FormA.Height + 600` raised A Resize, then Picture3, 900 by 2715.

**An aligned box in a Frame.** FormC's Frame1 holds Picture1, saved with `Align = 1`, and Picture2, with none. The form
loaded with no error, and `/make` wrote no `.log` for it. Picture1 read `Align` 0, and stayed where it was saved, at
120, 240, 2760 by 600. `Picture2.Align = 1` gave no error, and Picture2 still read `Align` 0. Resizing the form moved
neither.

**A Toolbar and a StatusBar.** FormT holds MSCOMCTL's Toolbar1 (top, 420 high), Picture1 (top, 600), Picture2 (left,
900 wide) and MSCOMCTL's StatusBar1 (bottom, 375), saved in that order and stacked so. `TypeName` read Toolbar and
StatusBar.

| Step | During the statement | Reads |
|---|---|---|
| `FormT.Show` | T Resize; Picture1, 4560 by 600; Picture2, 900 by 1620 | **Toolbar1 at 0, 0, 4560 by 420. Picture1 at 0, 420.** Picture2 at 0, 1020, 900 by 1620. StatusBar1 at 0, 2640, 4560 by 375 |
| `Toolbar1.Visible = False` | Picture2, 900 by 2040 | **Picture1 moved up to 0,** with no Resize. Picture2 at 0, 600 |
| `FormT.Width = FormT.Width + 1500` | T Resize; Picture1, 6060 by 600 | StatusBar1, and the hidden Toolbar1, 6060 wide |
| `StatusBar1.Visible = False` | Picture2, 900 by 2415 | StatusBar1 kept 0, 2640 |

**An alignable UserControl.** UserCtl1 has `Alignable = True`, and its `UserControl_Resize` logs its size. FormU and
FormX place it with `Align = 3` beside a top PictureBox 600 high. FormU saved it at 900 by 2415, the layout, and
FormX at 900 by 1000.
- **`Load FormX`:** **UC Resize, 900 by 2415, before `Form_Load` ran.**
- **`FormX.Show`:** X Resize; Picture1, 4560 by 600. No UC Resize. The control read 0, 600, 900 by 2415.
- **FormU:** Show raised UC Resize, 900 by 2415, then U Resize and Picture1's. A width change raised U Resize and
  Picture1's. **A height change raised U Resize, then UC Resize, 900 by 3015.**

**What the rows show:**
- **A right box is laid out as a left one is, at the right edge.** It fills the height between the top and bottom
  boxes, and moves when the form's width changes.
- **Resize goes by edge: top, bottom, left, right.** Within an edge, the outermost box comes first.
- **At load, boxes on one edge stack in the order of their saved positions,** the outermost being the one saved
  nearest the edge. Across the four rows of the table, the `.frm` order, that order reversed, `TabIndex`, the names
  and the thicknesses each gave another order somewhere.
- **After load the order isn't fixed.** A `Top` on a top box, or a `Left` on a left box, moved that box within its
  stack, with no error and no event. A top or left box shown again went back where it was. A bottom box shown again
  went inside the other bottom box.
- **Measured, but not settled: what orders a stack after load.** One reading fits every row here.
  - At each layout, an edge's boxes are ordered by the side of each that faces the edge: Top for a top box, Top +
    Height for a bottom box, Left for a left box. A hidden box keeps its last position for this.
  - In a tie, the box just assigned or shown comes first in ascending order. That makes it the outermost on the top
    and left edges, and the innermost on the bottom.

  No row was built to break that reading. It also doesn't say why, with the outer left box hidden, the visible
  Picture7's Resize came before the hidden Picture6's.
- **A Toolbar and a StatusBar take part in the layout as boxes do.** Each stacked with the box on its edge in saved
  order, but that was also the `.frm` order here, so for them the two rules weren't told apart. Hiding one lays the
  rest out again.
- **So does an alignable UserControl,** which raises its own Resize when the layout changes its size. **It's laid out
  at load, before `Form_Load`, at the client exactly,** not 15 twips over.
- **A box hidden at load is left out of the layout until it's shown.** Meanwhile it's laid out along its edge, and the
  first layout raises its Resize as it does the others'.
- **A statement in `Form_Load` that changes the layout makes the first layout there.** Each box raises its Resize at
  that statement, and Show then raises only the form's Resize. That was so for the form's `Width`, a box's `Visible`,
  and, in #7126's Form6, a box's `Height`. A form resize raises the form's Resize first. A box's `Visible` raises
  none.
- **An aligned box's size and position along its edge can't be set: error 387,** "'Width' property can't be set on
  this control", naming the property.
  - That is `Width` and `Left` on a top or bottom box, and `Height` and `Top` on a left or right box.
  - So it was after Show, in `Form_Load`, on a form loaded and not shown, for the box's own value, and on a hidden
    box.
  - **With one box on its edge, its position across the edge is ignored,** with no error. With several, it moves the
    box within the stack, as above.
  - **`Move` sets only the thickness,** laying the boxes out as that assignment would. It ignores the rest without an
    error.
- **`Align` set at run time puts the box inside those already on that edge.**
- **A PictureBox in a Frame isn't aligned.** A saved `Align` is dropped at load, and an assignment is ignored.
- **The 15 twips don't come from a border,** the box's or the form's: borderless boxes and a Fixed Single form read
  the same. A UserControl laid out at load reads the client exactly. Why the boxes read 15 over is still unexplained.

**Not measured:**
- several boxes on one edge of an MDI form, since measured in [an MDI form's several controls on one edge](an-mdi-form-with-a-menu-and-aligned-pictureboxes.md#rc-rc2-and-rd-several-controls-on-one-edge);
- a box hidden at load and shown before the form is;
- `ZOrder` on boxes sharing an edge;
- a tie in a stack where neither box was just assigned or shown;
- a ProgressBar, or an alignable UserControl beside a PictureBox on the same edge;
- AutoSize on an aligned box beside others.

**HexIDE, on main at `eaca0940b` (2026-12-15).** An ordinary form doesn't lay out its aligned boxes. #7171, open for
#7126, lays out one PictureBox on each of the top, bottom and left edges when each is visible at load and nothing else
on the form is aligned, and leaves every other shape here at its saved place (#7168). In it, a statement in
`Form_Load` lays the boxes out without their Resize, which comes at Show. An assignment of a box's other size or its
position is applied, where VB6 raises 387 or ignores it.

## A hidden right box while the form changes size (2026-12-17, #7168, `/make`, native and p-code, SP6)

**The question.** A hidden left box takes its edge's height, with its own Resize, and keeps its `Left` (FormS, above).
Is a hidden right box the same, or does it follow the right edge while hidden?

**The probe.** sg is FormR, built and run as FormR was. Native and p-code logged the same lines, and every
`Err.Number` was 0. Picture1 is the right box, 900 wide.

| Statement, after Show | Resize, in order | Picture1, the right box |
|---|---|---|
| `Picture1.Visible = False` | none | hidden, at 3660, 600, 900 by 2115 |
| `Form1.Width = Form1.Width + 1500` | the form; Picture2, 6060 by 600; Picture4, 6060 by 300 | **still at Left 3660** |
| `Form1.Height = Form1.Height + 600` | the form; Picture3, 1200 by 2715; **the hidden Picture1, 900 by 2715** | at 3660, 600, 900 by 2715 |
| `Picture1.Visible = True` | none | **at Left 5160,** at the right edge, 900 by 2715 |

**What the rows show:** a hidden right box is laid out as a hidden left box is. It takes its edge's `Top` and height,
with its own Resize, and keeps its `Left` until it's shown, when it moves to the edge with no Resize.

**HexIDE.** #7261, open for #7168, lays out a hidden right box this way, as an inference from the hidden left box.
These rows measure it.
