## A size line left out: controls on a pixel form and on a form with outer lines (2026-12-09, #6229, IDE, SP6)

**Asked because** HexIDE gives VB6's defaults for a missing size line only on a twips form with no outer `Left`, `Top`,
`Width` or `Height` line. The page before measured two other form shapes,
[a pixel form and one with outer lines](a-size-line-left-out-more-controls-list-fonts-and-forms.md#a-size-line-left-out-more-controls-list-fonts-and-forms-2026-12-09-6229-ide-sp6),
but not the controls on them. Before those forms can take their own rows, the controls on them need theirs.

**The probe.** The same rig as the page before:
- VB6 SP6's IDE (VB6.EXE 6.00.9782, English), a fresh vb6.exe for each case, the project loaded from disk.
- **The steps:** Shift+F7, then a click at `Left = 360`, `Top = 240`, then Ctrl+C and Ctrl+V, with No to the
  control-array question where it was asked. Then Ctrl+S, and the saved `.frm` was read back.
- **No run.** These are the values VB6 saved.

**The forms.** Each had `ClientLeft = 60`, `ClientTop = 345`, `Caption`, `LinkTopic` and `StartUpPosition = 3`, and no
Font block, so MS Sans Serif 8.25.
- **z4 and z6:** `ScaleMode = 3` (Pixel), with `ClientWidth = 7200`, `ClientHeight = 4500`, `ScaleWidth = 480` and
  `ScaleHeight = 300`.
- **z5 and z7:** a twips form with `Left = 1200`, `Top = 1200`, `Width = 8000` and `Height = 5000`, and no
  `ClientWidth` or `ClientHeight` line, as the page before's z3.

**The controls.** No `Width` or `Height` line, except that the ListBox and the ComboBoxes had a `Width`.
- **z4's lines were written as if in pixels:** `Command1` at 24, 16 and 145 by 89, the other controls at positions
  such as 184, 16, and `Width = 114` on the ListBox and the ComboBox.
- **z5, z6 and z7 were written in twips,** with `Width = 1710` where there was one.

**What was pasted:**
- **z4:** nothing. The click missed, and no dialog appeared, but Ctrl+S still rewrote the file.
- **z5:** `Command1` was copied, and `Command3` was pasted at 0, 0.
- **z6 and z7:** the click selected `Picture1`, and `Picture2` was pasted at 0, 0.

**z4 and z5:**

| Control | Lines left out | z4 saved (pixel form) | z5 saved (outer lines) |
|---|---|---|---|
| CommandButton | `Width`, `Height` | 1200 × 480 | 1200 × 480 |
| CheckBox | `Width`, `Height` | 1200 × 480 | 1200 × 480 |
| ListBox | `Height` | 450, and its `Width = 114` saved as 135 | 450 |
| ComboBox, Dropdown Combo | `Height` | 315 | 315 |
| HScrollBar | `Width`, `Height` | 1275 × 255 | 1275 × 255 |

**z6 and z7,** the same in both:

| Control | Lines left out | Saved |
|---|---|---|
| TextBox, Frame, Label, OptionButton, PictureBox, Image, Shape | `Width`, `Height` | 1200 × 480 each |
| VScrollBar | `Width`, `Height` | 255 × 1275 |
| ComboBox, Simple Combo | `Height` | 315 |
| ComboBox, Dropdown List | `Height` | 315 |
| DriveListBox, DirListBox, FileListBox | `Width`, `Height` | 1200 × 480 each |

- **Every value is the twips form's.** #6152's rows and the page before's z1 gave the same: 1200 × 480 for most
  classes, 450 for a ListBox in this font, 315 for each combo style, 1275 × 255 and 255 × 1275 for the scroll bars, and
  1200 × 480 for the file-system controls.
- **A `.frm` holds a control's lines in twips, whatever the form's `ScaleMode`.**
  - **z4's screenshot:** the controls written as if in pixels sat in the form's top left corner.
  - `Command2`, at 184, 16, showed as a button about 80 by 32 pixels, about 12 pixels in from the left.
  - `Command1`, at 24, 16 and 145 by 89, wasn't visible, which is why the click at 360, 240 missed it.
  - So z4's saved `Width = 1200` is 80 pixels, as on a twips form.
- **The ListBox's width:** z4's ListBox, read with `Width = 114`, under 8 pixels, was saved at 135, 9 pixels. z4's
  ComboBox, read with the same width, kept 114.
- **The forms:**
  - z4 and z6 kept their four `Client` lines and their `Scale` lines as read.
  - z5 and z7 both saved `ClientLeft = 1320`, `ClientTop = 1665`, `ClientWidth = 7755` and `ClientHeight = 4410`,
    the window less its frame as in z3. `Width = 8000` is 533 whole pixels, 7995, and 7995 − 240 = 7755.
  - z5 and z7 saved no outer `Left`, `Top`, `Width` or `Height` line, as z3 didn't.

**Not measured:**
- other fonts on these forms;
- a ListBox's minimum width beyond z4's one row, or what a run sees;
- controls inside a container on these forms;
- a `ScaleMode` other than 1 or 3;
- outer lines on a form with a menu, or with another border style.

**In HexIDE,** read at main `7f6fff745`, not run:
- **The reader takes a control's lines as twips on any form** (`FormDeserializer.cs:715-730`). The container's scale
  decides only how a fraction rounds to a whole twip.
- **No control on z4 to z7 gets these values.** `UsesMeasuredMissingSizes` (`FormDeserializer.cs:1195-1214`) is false
  for a `ScaleMode` other than twips and for a form with an outer `Left`, `Top`, `Width` or `Height` line. The same
  check keeps the page before's z2 and z3 forms from their client areas.
- **The ListBox's 135** wasn't checked in HexIDE.

## The outer-line form's rounding and bounds, a pixel form's ListBox in other fonts, and the file lists with one size line (2026-12-10, #6229, IDE, SP6)

**Asked because** the section above left four things open before HexIDE can give the outer-line form its client area:
- whether its window is rounded to whole pixels by edge or by dimension;
- what a small or a very large window does;
- which rectangle wins when the `Client` lines are there too;
- whether `ClientLeft` and `ClientTop` matter.

Two rows from other pages were needed beside them:
- **a ListBox in another font on a pixel form,** which HexIDE's #6696 gives the twips form's value, reasoned and not
  measured;
- **the drive, folder and file lists with only one size line,** which #6660 left out.

**The probe.** The rig above:
- **VB6:** VB6.EXE 6.00.9782 (SP6), a fresh vb6.exe for each case, the project loaded from disk.
- **The guest's screen:** 1920 by 1200 at 96 DPI.
- **Round 4, cases o1 to o6, p1 and f1:** Shift+F7, a click at screen 237, 256, Ctrl+C, Ctrl+V, then Ctrl+S. The click
  missed: o1's log puts `Command1`, 600 by 360, at screen 168 to 208 across and 213 to 237 down. Nothing was pasted, no dialog
  appeared, and Ctrl+S still rewrote each file, as z4's did above.
- **Round 5, cases r1 and r2:** only Shift+F7 and Ctrl+S, which also rewrote each file.
- **What was read:** each saved `.frm`. Nothing was run.

**The outer-line forms.** Each was twips, sizable with no `BorderStyle` line, titled `Form1`, with no menu and
`StartUpPosition = 3`. `Command1` was at 360, 240, 600 by 360.

| Case | Lines read | `ClientLeft`, `ClientTop`, `ClientWidth`, `ClientHeight` saved |
|---|---|---|
| o1 | `ClientLeft = 60`, `ClientTop = 345`, `Left = 1204`, `Top = 1209`, `Width = 8008`, `Height = 5003` | 1320, **1680**, **7770**, **4410** |
| r1 | `Left = 1207`, `Top = 1207`, `Width = 8001`, `Height = 5011`, no `Client` line | 1320, 1665, **7770**, **4440** |
| o2 | `Left = 1200`, `Top = 1200`, `Width = 8000`, `Height = 5000`, no `Client` line | 1320, 1665, 7755, 4410 |
| o5 | `ClientLeft = 60`, `ClientTop = 345`, `Left = 1200`, `Top = 1200`, `Width = 1800`, `Height = 1200` | 1320, 1665, 1560, 615 |
| o6 | `ClientLeft = 60`, `ClientTop = 345`, `Left = 1200`, `Top = 1200`, `Width = 30000`, `Height = 20000` | 1320, 1665, **28560**, **17415** |
| o3 | `Height = 5000`, `Left = 1200`, `Top = 1200`, `Width = 8000`, then `ClientHeight = 2010`, `ClientLeft = 60`, `ClientTop = 345`, `ClientWidth = 4800`, `ScaleHeight = 2010`, `ScaleWidth = 4800` | **60, 345, 4800, 2010** |
| o4 | the same ten lines in alphabetical order | **60, 345, 4800, 2010** |

- **Every save wrote `ScaleWidth` and `ScaleHeight` equal to its client size,** and none kept an outer `Left`, `Top`,
  `Width` or `Height` line.
- **o3 and o4 each held a CheckBox with no size line.** Both saved it at 1200 × 480.

**VB6 rounds each edge of the window to a whole pixel, then takes the frame off.** At 15 twips a pixel:
- **left** = `Left` ÷ 15, rounded;
- **top** = `Top` ÷ 15, rounded;
- **right** = (`Left` + `Width`) ÷ 15, rounded;
- **bottom** = (`Top` + `Height`) ÷ 15, rounded.

Then `ClientLeft` = left × 15 + 120, `ClientTop` = top × 15 + 465, `ClientWidth` = (right − left) × 15 − 240 and
`ClientHeight` = (bottom − top) × 15 − 585. The 120, 465, 240 and 585 are this frame's, as in the section above.

| Case | left, top, right, bottom in pixels | Rule | Saved |
|---|---|---|---|
| o1 | 80.27 → 80, 80.6 → **81**, 614.13 → 614, 414.13 → 414 | 1320, 1680, 7770, 4410 | 1320, 1680, 7770, 4410 |
| r1 | 80.47 → 80, 80.47 → 80, 613.87 → **614**, 414.53 → **415** | 1320, 1665, 7770, 4440 | 1320, 1665, 7770, 4440 |

- **Rounding each dimension alone fails three of the four sizes:**
  - o1's `Height = 5003`, 333.53 pixels, would give 334 and 4425, not 4410;
  - r1's `Width = 8001`, 533.4, would give 533 and 7755, not 7770;
  - r1's `Height = 5011`, 334.07, would give 334 and 4425, not 4440.
- **Truncating each dimension** fails o1's width: 533 and 7755, not 7770.
- **The obvious guess,** from z5's `Width = 8000` saved as 533 pixels, was a dimension rounded or truncated. Only the
  edges fit all four.
- **Not separated:** whether an edge exactly half-way rounds up. With whole twips at 15 a pixel, no edge falls there.

**`ClientLeft` and `ClientTop` lines don't matter on an outer-line form:** o2, with neither, saved what z5 and z7 did
with both.

**The `Client` lines win whenever all four are there, in either order.** o3 put them after the outer lines and o4
before, and both kept them as read, `ClientLeft` and `ClientTop` included. That's what
[the page on both rectangles](a-form-that-declares-both-rectangles.md#a-form-that-declares-both-rectangles-2026-11-21-21-ide-sp6)
found on a Fixed Dialog. These two are sizable.

**Small and large windows:**
- **o5's 120 by 80 pixel window kept its size:** a client area of 104 by 41 pixels.
- **o6's window stopped at the guest's screen.** 28560 + 240 is 28800, 1920 pixels, and 17415 + 585 is 18000, 1200
  pixels. A typed size stops the same way, in
  [a form's Width and Height on a second screen size](a-forms-width-and-height-on-a-second-screen-size.md#a-forms-width-and-height-typed-out-of-range-on-a-second-screen-size-2026-12-07-6140-design-time-ide-sp6).
  Its `ClientLeft` and `ClientTop` stayed 1320 and 1665, so the window wasn't moved back onto the screen.

**p1, a pixel form's ListBox in other fonts.** z6's form lines, with `ScaleMode = 3`, and two ListBoxes at
`Width = 1200` with no `Height` line:

| ListBox font | `Height` saved | On a twips form, the page before |
|---|---|---|
| Times New Roman 18 | 465 | 465 |
| Small Fonts 6.75 | 390 | 390 |

**f1, the drive, folder and file lists with one size line.** A twips form with all four `Client` lines and no Font
block:

| Control | Line read | Saved `Width`, `Height` |
|---|---|---|
| DirListBox | `Width = 2000` | 2000, **480** |
| FileListBox | `Width = 2000` | 2000, **480** |
| DriveListBox | `Width = 2000` | 2000, **480**, as [#6649's page](a-listboxs-narrowest-width.md#a-listboxs-narrowest-width-2026-12-09-6649-ide-and-make-sp6) found at `Width = 114` |
| DriveListBox | `Height = 1000` | **1200**, 1000 |
| DirListBox | `Height = 1000` | **1200**, 1000 |
| FileListBox | `Height = 1000` | **1200**, **870** |

So a missing line takes the value it takes when both are missing, 1200 or 480. The FileListBox's 870 is the next
table's.

**r2, a FileListBox's `Height`.** Eight FileListBoxes at `Width = 1200` on a twips form, in MS Sans Serif 8.25:

| `Height` read, pixels | Saved | Pixels |
|---|---|---|
| 495, 33 | 480 | 32 |
| 600, 40 | 480 | 32 |
| 700, 46.67 | 675 | 45 |
| 800, 53.33 | 675 | 45 |
| 900, 60 | 870 | 58 |
| 1000, 66.67 (f1, and #6649's page) | 870 | 58 |
| 1100, 73.33 | 1065 | 71 |
| 1200, 80 | 1065 | 71 |
| 1500, 100 | 1455 | 97 |

- **Each saved height is the tallest 6 + 13 × n pixels not above the height read,** n whole rows of this font's 13
  pixels. All nine rows fit it, from n = 2 to n = 7.
- **A ListBox's rows in this font** snap to 4 + 13 × n
  ([#6227's page](a-listboxs-loaded-height-in-whole-rows.md#a-listboxs-loaded-height-in-whole-rows-2026-12-07-6227-ide-sp6)), so the file list carries two pixels more.
- **A DirListBox and a DriveListBox at `Height = 1000` kept 1000** (f1).

**Not measured:**
- the outer-line form with another border style, no title bar, or a menu;
- an outer-line form with only some of the four outer lines;
- a screen or DPI other than this guest's, and a window larger than the screen in one dimension only;
- a pixel or user `ScaleMode` beside outer lines;
- the file lists with one size line in another font, in a container, or on a pixel form;
- a FileListBox's `Height` under 33 pixels, in another font, in a container, on a pixel form, or in a run.

**In HexIDE,** read at main `b7bdfcc91`, not run:
- **The outer lines are kept beside the model,** as offsets from the client rectangle (`FormDeserializer.cs:509-531`
  and `:884-898`), so a save writes them back. VB6 writes none.
- **The client rectangle comes only from the `Client` lines,** and `UsesMeasuredMissingSizes` (`:1225-1245`) is false
  for a form with an outer line. So o2's form gets no client size, and o3's and o4's CheckBox holds 0 on each axis.
- **The file lists take 1200 and 480 only when both lines are missing** (`:1275-1276`). With one line, the other holds
  0.
- **No FileListBox `Height` is snapped at load.** `Height = 1000` loads and saves as 1000.
- **p1's two heights** are what #6696, not merged, would give: `ListBoxRowHeights.DefaultHeightTwips` makes 60 + 405
  and 60 + 2 × 165.

## The outer-line form with other form lines, and Save Project with it untouched (2026-12-10, #6229, #6711, IDE, SP6)

**Asked because** the sections above measured each outer-line form with `StartUpPosition = 3` and no other form line.
A form from VB4 or earlier carries no `StartUpPosition` line, and HexIDE gives a form only what was measured. Also,
nothing showed whether VB6's Save Project writes an untouched `.frm`
([member attributes, *Not measured*](member-attributes-where-vb6-attaches-them-and-what-its-ide-writes.md#not-measured)).
That decides whether HexIDE may leave such a form's file alone (#6711).

**The probe.** The same guest and VB6 (6.00.9782), a screen of 1920 by 1200 at 96 DPI, and a fresh vb6.exe for each case.
- **Cases s0 to sc:** z7's form, with one line changed or added. z7's form is twips with `Caption = "Form1"`,
  `ClientLeft = 60`, `ClientTop = 345`, `Left = 1200`, `Top = 1200`, `Width = 8000` and `Height = 5000`, no `ClientWidth`
  or `ClientHeight` line, and `Command1`. The steps were Shift+F7 then Ctrl+S, and the saved `.frm` was read.
- **Case u1:** a Standard EXE of three files:
  - `Form1`, z7's form with `StartUpPosition = 3`;
  - `Form2`, a twips form with all four `Client` lines (4560 by 3015 at 120, 465);
  - `Module1.bas`.

  VB6 opened `Module1`'s code window. `'probe` and Enter were typed at its top, then Alt+F, V (File > Save Project).
  Nothing else was opened: neither form's designer, nor a code window for either form. Each file's size, modification
  time and SHA-256 were read in the guest before and after.

| Case | Changed from z7 | `ClientLeft`, `ClientTop`, `ClientWidth`, `ClientHeight` saved | Other form lines saved |
|---|---|---|---|
| s0 | no `StartUpPosition` line | 1320, 1665, 7755, 4410 | no `StartUpPosition` line |
| s1 | `StartUpPosition = 0 'Manual` | 1320, 1665, 7755, 4410 | **no `StartUpPosition` line** |
| s2 | `StartUpPosition = 1 'CenterOwner` | 1320, 1665, 7755, 4410 | `StartUpPosition = 1` |
| s3 | `StartUpPosition = 2 'CenterScreen` | 1320, 1665, 7755, 4410 | `StartUpPosition = 2` |
| w2 | `WindowState = 2 'Maximized` | 1320, 1665, 7755, 4410 | `StartUpPosition = 3`, `WindowState = 2` |
| cb0 | `ControlBox = 0 'False` | 1320, 1665, 7755, 4410 | `ControlBox = 0`, `StartUpPosition = 3` |
| sc | `ScaleHeight = 4000`, `ScaleWidth = 7000` | 1320, 1665, 7755, 4410 | `StartUpPosition = 3` |

- **None of these lines changed the client rectangle.** All seven saved what z5 and z7 did. So the rule in the section
  above holds with `StartUpPosition` absent or 0 to 3, with a maximized `WindowState`, with no control box, and with
  `Scale` lines beside the outer lines.
- **Every case saved `ScaleHeight = 4410` and `ScaleWidth = 7755`, and no outer line.** sc's own `Scale` lines gave way
  to the client size, as on any twips form.
- **s1's `StartUpPosition = 0` wasn't written back,** and s0, with no line, wrote none.

| u1's file | Before | After File > Save Project |
|---|---|---|
| `Form1.frm`, the outer-line form, untouched | 720 bytes, 05:39:16.953Z | **the same bytes, time and hash** |
| `Form2.frm`, untouched | 485 bytes, 05:39:16.966Z | **the same bytes, time and hash** |
| `Module1.bas`, `'probe` typed | 48 bytes, 05:39:16.967Z | 56 bytes, 05:42:51.671Z, `'probe` above `Option Explicit` |
| `Project1.vbp` | 214 bytes, 05:39:16.946Z | 601 bytes, 05:42:51.718Z, with the lines VB6 adds to a project file it writes |

- **VB6's Save Project left both untouched forms alone,** their bytes and modification times, as Q1 in the page on
  member attributes found for modules. The edited module and the project file were written, so the keys reached
  Save Project.
- **That includes the outer-line form,** although its own save writes a different file (s0 to sc, and z5). So VB6
  doesn't count the conversion it makes at load as a change to the form.

**Not measured:**
- Save Project with an untouched form open in its designer or its code window;
- Save Project with nothing edited at all, and Save Project Group;
- an untouched `.ctl`;
- an outer-line form with `MDIChild = -1`, which needs an MDI form in the project;
- the outer-line form with another border style, no title bar, or a menu, still open from the section above.

**In HexIDE,** read at main `b942ae8b0`, not run:
- **The outer lines are kept beside the model,** as offsets from the client rectangle (`FormDeserializer.cs:571-594` and
  `:954-967`), and written back as client plus offset (`FormSerializer.cs:261-344`). VB6 writes none.
- **Save Project and Save All write every form, changed or not** (#6711). `FilesOf`
  (`IDE/HexIDE/Projects/ProjectService.cs:2387-2392`) lists every form for `SaveProject` (`:2369`) and
  `SaveAllProjects` (`:2892`), and `SaveFiles`' write loop (`:1248`) writes each one without asking whether it changed.
  So u1's `Form1.frm` and `Form2.frm` would both be rewritten.
- **#6229's next run** is to give this form VB6's client rectangle at load, and its client lines at its own save.
  A project's or group's save will leave the form alone while it's unchanged.

## The outer-line form in other frames, with a menu, and with ClientWidth alone (2026-12-10, #6736, IDE, SP6)

**Asked because** the sections above measured the outer-line form in one frame only: sizable, titled, no menu. #6229
derives VB6's client rectangle there and nowhere else. Every other outer-line form keeps HexIDE's offsets, and #6736 is
to refuse to run one until its frame is measured.

**The probe.** The same guest and VB6 (6.00.9782), a screen of 1920 by 1200 at 96 DPI, and a fresh vb6.exe for each
case. Each case was z7's form with one change: twips, `Caption = "Form1"`, `ClientLeft = 60`, `ClientTop = 345`,
`Left = 1200`, `Top = 1200`, `Width = 8000`, `Height = 5000`, `StartUpPosition = 3`, no `ClientWidth` or `ClientHeight`
line, and `Command1`. The steps were Shift+F7 then Ctrl+S, and the saved `.frm` was read. Nothing was run, and no
screenshot was taken.

z7's window has whole-pixel edges at 80, 80, 613 and 413 by #6698's rounding, so it's 7995 by 4995 twips. The frame
columns take each saved value from that window.

| Case | Changed from z7 | `ClientLeft`, `ClientTop`, `ClientWidth`, `ClientHeight` saved | Frame: left, top, width, height |
|---|---|---|---|
| f0 | `BorderStyle = 0 'None` | 1200, 1200, 7995, 4995 | 0, 0, 0, 0 |
| f1 | `BorderStyle = 1 'Fixed Single` | 1245, 1590, 7905, 4560 | 45, 390, 90, 435 |
| f3 | `BorderStyle = 3 'Fixed Dialog` | 1245, 1590, 7905, 4560 | 45, 390, 90, 435 |
| f4 | `BorderStyle = 4 'Fixed ToolWindow` | 1245, 1590, 7905, 4560 | 45, 390, 90, 435 |
| f5 | `BorderStyle = 5 'Sizable ToolWindow` | 1320, 1665, 7755, 4410 | 120, 465, 240, 585 |
| f6 | `Caption = ""` | 1320, 1665, 7755, 4410 | 120, 465, 240, 585 |
| f7 | `Caption = ""`, `ControlBox = 0 'False` | 1320, 1320, 7755, 4755 | **120, 120, 240, 240** |
| f8 | a `VB.Menu` with `Caption = "File"` | **225, 870**, 7755, 4410 | the size as z7's; the position isn't |
| f9 | `ClientWidth = 4800` added | 1320, 1665, **7755**, 4410 | 120, 465, 240, 585 |

**A second window, g0 to g7,** for each frame from f0 to f7 but the menu: r1's lines from the section above, `Left = 1207`,
`Top = 1207`, `Width = 8001` and `Height = 5011`, with no `Client` line. Its edges fall off whole pixels, at 80.47,
80.47, 613.87 and 414.53. Rounded, they're 80, 80, 614 and 415, so the window is 8010 by 5025 twips. A frame taken off
`Width` itself, unrounded, would give a different width: 7911 for `BorderStyle = 1`.

| Case | Frame as | `ClientLeft`, `ClientTop`, `ClientWidth`, `ClientHeight` saved | Predicted by the rounded edges less f's frame |
|---|---|---|---|
| g0 | f0, `BorderStyle = 0` | 1200, 1200, 8010, 5025 | the same |
| g1 | f1, `BorderStyle = 1` | 1245, 1590, 7920, 4590 | the same |
| g3 | f3, `BorderStyle = 3` | 1245, 1590, 7920, 4590 | the same |
| g4 | f4, `BorderStyle = 4` | 1245, 1590, 7920, 4590 | the same |
| g5 | f5, `BorderStyle = 5` | 1320, 1665, 7770, 4440 | the same, and r1's own |
| g6 | f6, `Caption = ""` | 1320, 1665, 7770, 4440 | the same, and r1's own |
| g7 | f7, `Caption = ""`, `ControlBox = 0` | 1320, 1320, 7770, 4785 | the same |

- **#6698's rule holds in every frame measured here:** round each outer edge to a whole pixel, then take off the frame.
  The frames, in twips for left, top, width and height:
  - `BorderStyle = 0`: none;
  - `BorderStyle` 1, 3 and 4: 45, 390, 90 and 435;
  - `BorderStyle = 5`, or an empty `Caption`: 120, 465, 240 and 585, z7's;
  - an empty `Caption` with `ControlBox = 0`: 120, 120, 240 and 240.
- **Every case saved `ScaleWidth` and `ScaleHeight` equal to the client size, and no outer line,** as z7 did.
- **The fixed frames match each other:** `BorderStyle` 1, 3 and 4 each took 3 pixels a side and a 26-pixel top. The
  Fixed ToolWindow saved the same values as Fixed Single.
- **A sizable ToolWindow and an empty `Caption`** took the sizable titled frame (z7's).
- **With no title bar** (f7) the top took 8 pixels, as the other sides.
- **f6 and f7 saved no `Caption` line.**
- **A menu** (f8) left the size as z7's but saved the form at 225 and 870, not 1320 and 1665. One case shows no rule for
  that position, and none is offered here.
- **A `ClientWidth` line without `ClientHeight`** (f9) was ignored: the outer lines gave 7755, not 4800. With all eight
  lines, o3 and o4 above kept the client lines as read.

**Not measured:**
- a third window, or one at another screen position;
- a fixed frame with no title bar, or with a menu;
- a menu's effect on the position, beyond f8;
- `ClientHeight` without `ClientWidth`;
- `MDIChild = -1`;
- a run.

**In HexIDE,** read at main `fb40d7a88`, not run:
- **#6736 derives each frame measured here** (`IDE/HexIDE.Runtime/Serialization/FormDeserializer.cs:1448-1539`). A twips
  `VB.Form` with outer lines and no `Client` line rounds each outer edge to a whole pixel, then takes off the frame its
  `BorderStyle`, `Caption` and `ControlBox` pick (`:1499-1506`). That gives f0 to f7 and f9, and g0 to g7, as VB6 saved
  them. An untitled form's save leaves out `Caption`, as f6 and f7 did.
- **A form outside those frames keeps its outer lines as read,** and writes them back while its size is untouched
  (#6752). A run of one stops at load, naming the form and why: "HexIDE can't size Form1 from its outer window lines:
  VB6 hasn't been measured with a menu (#6736)." (`IDE/HexIDE.Runtime/VBLoader.cs:1039-1042`). That covers a menu (f8),
  `ClientHeight` without `ClientWidth`, a lone `ClientWidth` outside z7's frame, and a fixed frame or `BorderStyle = 5`
  with an empty `Caption` or `ControlBox = 0`. An `MDIChild = -1` form keeps #5313's refusal of a run.

## The outer-line form run in the IDE and as a made EXE: every frame, a menu, missing lines, bounds, scales and MDI children (2026-12-22, #6736, `/make`, native and p-code, and `/runexit`, SP6)

**The question.** The section above read what VB6's designer saved. It left open a run, the frames with no title bar, a
menu's place, `ClientHeight` without `ClientWidth`, files with only some of the outer lines, and `MDIChild = -1`. HexIDE
refuses to run most of those (#6736).

**The probe** (hexide-docs). One project per table, one form per row, on the Win10 guest's console at 96 DPI with a 1024
by 768 screen. Each form was shown, then measured with `GetWindowRect`, `GetClientRect` and `ClientToScreen`, at 15
twips a pixel. The tables give left, top, width and height in twips. Unless a row says otherwise, `StartUpPosition = 0`,
and the form is z7 (`ClientLeft = 60`, `ClientTop = 345`, `Left = 1200`, `Top = 1200`, `Width = 8000`, `Height = 5000`)
or r1 (`Left = 1207`, `Top = 1207`, `Width = 8001`, `Height = 5011`). Each project ran three ways: as native code, as
p-code, and in VB6's own IDE with `VB6.EXE /runexit`. **"EXE" below means both made builds, native code and p-code.**
They gave the same numbers, apart from two things Windows chooses: where it puts a window with `StartUpPosition = 3`,
and the width of a window near its minimum. So the difference between the IDE and an EXE isn't one between p-code and
native code.

**The build's session matters.** A first try built the same projects over PowerShell Direct, in session 0, which has the
older 4-pixel frame. The EXE then opened with a client of 7875 by 4590, where a build from the desktop gave 7755 by
4410. So `/make` works out the client size itself, with the frame of the desktop it runs on. Everything below was built
on the console.

### Every frame

| `BorderStyle` | Title bar | Client in the IDE, z7 | Client in the IDE, r1 | Window of the EXE, z7 |
|---|---|---|---|---|
| 2 | a caption | 1320, 1665, 7755, 4410 | 1320, 1665, 7770, 4440 | 1200, 1200, 7995, 4995 |
| 2 | a caption, `ControlBox = 0` | 1320, 1665, 7755, 4410 | 1320, 1665, 7770, 4440 | 1200, 1200, 7995, 4995 |
| 2 | no caption | 1320, 1665, 7755, 4410 | 1320, 1665, 7770, 4440 | 1200, 1200, 7995, 4995 |
| 2 | no caption, `ControlBox = 0` | 1320, 1320, 7755, 4755 | 1320, 1320, 7770, 4785 | 1200, 1545, 7995, 4650 |
| 0 | a caption | 1200, 1200, 7995, 4995 | 1200, 1200, 8010, 5025 | 1320, 1665, 7755, 4410 |
| 0 | a caption, `ControlBox = 0` | 1200, 1200, 7995, 4995 | 1200, 1200, 8010, 5025 | 1320, 1665, 7755, 4410 |
| 0 | no caption | 1200, 1200, 7995, 4995 | 1200, 1200, 8010, 5025 | 1320, 1665, 7755, 4410 |
| 0 | no caption, `ControlBox = 0` | 1200, 1200, 7995, 4995 | 1200, 1200, 8010, 5025 | 1320, 1665, 7755, 4410 |
| 1 | a caption | 1245, 1590, 7905, 4560 | 1245, 1590, 7920, 4590 | 1275, 1275, 7845, 4845 |
| 1 | a caption, `ControlBox = 0` | 1245, 1590, 7905, 4560 | 1245, 1590, 7920, 4590 | 1275, 1275, 7845, 4845 |
| 1 | no caption | 1245, 1590, 7905, 4560 | 1245, 1590, 7920, 4590 | 1275, 1275, 7845, 4845 |
| 1 | no caption, `ControlBox = 0` | 1215, 1215, 7965, 4965 | 1215, 1215, 7980, 4995 | 1305, 1650, 7785, 4440 |
| 3 | a caption | 1245, 1590, 7905, 4560 | 1245, 1590, 7920, 4590 | 1275, 1275, 7845, 4845 |
| 3 | a caption, `ControlBox = 0` | 1245, 1590, 7905, 4560 | 1245, 1590, 7920, 4590 | 1275, 1275, 7845, 4845 |
| 3 | no caption | 1245, 1590, 7905, 4560 | 1245, 1590, 7920, 4590 | 1275, 1275, 7845, 4845 |
| 3 | no caption, `ControlBox = 0` | 1245, 1245, 7905, 4905 | 1245, 1245, 7920, 4935 | 1275, 1620, 7845, 4500 |
| 4 | a caption | 1245, 1590, 7905, 4560 | 1245, 1590, 7920, 4590 | 1275, 1275, 7845, 4845 |
| 4 | a caption, `ControlBox = 0` | 1245, 1590, 7905, 4560 | 1245, 1590, 7920, 4590 | 1275, 1275, 7845, 4845 |
| 4 | no caption | 1245, 1590, 7905, 4560 | 1245, 1590, 7920, 4590 | 1275, 1275, 7845, 4845 |
| 4 | no caption, `ControlBox = 0` | 1215, 1215, 7965, 4965 | 1215, 1215, 7980, 4995 | 1305, 1650, 7785, 4440 |
| 5 | a caption | 1320, 1665, 7755, 4410 | 1320, 1665, 7770, 4440 | 1200, 1200, 7995, 4995 |
| 5 | a caption, `ControlBox = 0` | 1320, 1665, 7755, 4410 | 1320, 1665, 7770, 4440 | 1200, 1200, 7995, 4995 |
| 5 | no caption | 1320, 1665, 7755, 4410 | 1320, 1665, 7770, 4440 | 1200, 1200, 7995, 4995 |
| 5 | no caption, `ControlBox = 0` | 1320, 1320, 7755, 4755 | 1320, 1320, 7770, 4785 | 1200, 1545, 7995, 4650 |

- **In the IDE the window is what the file says,** in every row: 1200, 1200, 7995, 4995 for z7 and 1200, 1200, 8010,
  5025 for r1, the outer lines rounded to pixels. The client is that window less the frame the form really has.
- **A made EXE always takes off the sizable frame with a title bar.** Its client was 1320, 1665, 7755, 4410 for z7 in
  all 24 rows, and 1320, 1665, 7770, 4440 for r1. The form's own frame then goes around that client, so a fixed form's
  window comes out smaller than the file says (discriminating: `BorderStyle` 1 with a caption, a client 7905 wide in the
  IDE and 7755 in the EXE; rules out an EXE using the form's own frame).
- **The IDE's rows match what the designer saved** in the section above, frame for frame. That section left a run open.
  In the IDE a run agrees with the save, and in an EXE it doesn't.
- **The frames not measured before,** in the IDE, as left, top, width and height taken off the window:
  - no caption and `ControlBox = 0`, with `BorderStyle` 1 or 4: 15, 15, 30 and 30;
  - the same with `BorderStyle = 3`: 45, 45, 90 and 90;
  - the same with `BorderStyle = 5`: 120, 120, 240 and 240, as for a sizable form.
- **`ControlBox = 0` changes nothing while there is a caption,** and neither does an empty caption while there is a
  control box.

### A menu

| z7 with a menu | IDE: window | IDE: client | EXE: window | EXE: client |
|---|---|---|---|---|
| `BorderStyle` = 2 | 1200, 900, 7995, 5295 | 1320, 1665, 7755, 4410 | 1200, 900, 7995, 5295 | 1320, 1665, 7755, 4410 |
| `BorderStyle` = 0 | 1155, 510, 8085, 5730 | 1200, 1200, 7995, 4995 | 1275, 975, 7845, 5145 | 1320, 1665, 7755, 4410 |
| `BorderStyle` = 1 | 1200, 900, 7995, 5295 | 1245, 1590, 7905, 4560 | 1275, 975, 7845, 5145 | 1320, 1665, 7755, 4410 |
| `BorderStyle` = 3 | 1200, 900, 7995, 5295 | 1245, 1590, 7905, 4560 | 1275, 975, 7845, 5145 | 1320, 1665, 7755, 4410 |
| `BorderStyle` = 4 | 1200, 900, 7995, 5295 | 1245, 1590, 7905, 4560 | 1275, 975, 7845, 5145 | 1320, 1665, 7755, 4410 |
| `BorderStyle` = 5 | 1200, 900, 7995, 5295 | 1320, 1665, 7755, 4410 | 1200, 900, 7995, 5295 | 1320, 1665, 7755, 4410 |
| no caption, `ControlBox = 0` | 1200, 900, 7995, 5295 | 1320, 1320, 7755, 4755 | 1200, 1245, 7995, 4950 | 1320, 1665, 7755, 4410 |

- **A menu leaves the client where it would be without one,** and the window grows upwards by the menu's 300 twips (20
  pixels).
- **`BorderStyle = 0` is the exception.** With a menu the form gets a title bar and a fixed frame. In the IDE both go
  around the client of a borderless form, so the window starts at 1155, 510.
- **r1, `Left = 2400` with `Top = 3000`, other `ClientLeft` and `ClientTop` values, none of them, and two menus** all
  followed the same rule. A single menu with `Visible = 0` counted as no menu.
- **The 225 and 870 the designer saved for a menu form (f8) weren't seen in any run.** That form had
  `StartUpPosition = 3`. With 3, a run lets Windows place the window, menu or not.
- **CenterScreen:** the EXE centred the window with its menu, at 3105 down. The IDE put it at 3255, where it puts the
  form without a menu.

### Some of the outer lines, or client lines beside them

| Lines in the file | IDE: window | IDE: client | EXE: window |
|---|---|---|---|
| control: all four outer lines | 1200, 1200, 7995, 4995 | 1320, 1665, 7755, 4410 | the same |
| Width, Height, no Left or Top | 0, 0, 7995, 4995 | 120, 465, 7755, 4410 | the same |
| Width, Height only, no position line at all | 0, 0, 7995, 4995 | 120, 465, 7755, 4410 | the same |
| Left, Top only | 0, 0, 4800, 3600 | 120, 465, 4560, 3015 | the same |
| Left, Top, Width | 0, 0, 4800, 3600 | 120, 465, 4560, 3015 | the same |
| Left, Top, Height | 0, 0, 4800, 3600 | 120, 465, 4560, 3015 | the same |
| Top, Width, Height, no Left | 0, 1200, 7995, 4995 | 120, 1665, 7755, 4410 | the same |
| outer + ClientHeight 3000 | 1200, 1200, 7995, 4995 | 1320, 1665, 7755, 4410 | the same |
| outer + ClientWidth 4800 | 1200, 1200, 7995, 4995 | 1320, 1665, 7755, 4410 | the same |
| outer + ClientWidth 4800, ClientHeight 3000 | -60, -120, 5040, 3585 | 60, 345, 4800, 3000 | the same |
| ClientHeight 3000 with Left, Top, Width | 0, 0, 4800, 3600 | 120, 465, 4560, 3015 | the same |
| ClientWidth 4800 with Left, Top, Height | 0, 0, 4800, 3600 | 120, 465, 4560, 3015 | the same |
| ClientHeight 3000 with Width only | 0, 0, 4800, 3600 | 120, 465, 4560, 3015 | the same |
| ClientWidth 4800, ClientHeight 3000 with Left, Top | -60, -120, 5040, 3585 | 60, 345, 4800, 3000 | the same |
| `BorderStyle = 1`, outer + ClientHeight 3000 | 1200, 1200, 7995, 4995 | 1245, 1590, 7905, 4560 | 1275, 1275, 7845, 4845; client 1320, 1665, 7755, 4410 |
| `BorderStyle = 1`, outer + ClientWidth 4800 | 1200, 1200, 7995, 4995 | 1245, 1590, 7905, 4560 | 1275, 1275, 7845, 4845; client 1320, 1665, 7755, 4410 |
| `BorderStyle = 1`, Width, Height, no Left or Top | 0, 0, 7995, 4995 | 45, 390, 7905, 4560 | 75, 75, 7845, 4845; client 120, 465, 7755, 4410 |
| `BorderStyle = 1`, Left, Top only | 0, 0, 4800, 3600 | 45, 390, 4710, 3165 | 75, 75, 4650, 3450; client 120, 465, 4560, 3015 |

- **`Width` and `Height` are enough.** A missing `Left` or `Top` is 0.
- **Without both of them the form is VB6's default, 4800 by 3600 at 0, 0,** and `Left`, `Top`, `ClientLeft` and
  `ClientTop` are dropped too, as for a file with no size at all.
- **One client size line is ignored,** with or without outer lines.
- **Both client size lines win over every outer line.**

### Bounds and fractions

| Changed from z7 | Window | Between builds |
|---|---|---|
| Width 1000, Height 600 | 1200, 1200, 2040, 600 |  |
| Width 1500 | 1200, 1200, 2040, 4995 | **varied** |
| Width 100 | 1200, 1200, 2040, 4995 |  |
| Width 0 | 0, 0, 4800, 3600 |  |
| Height 0 | 0, 0, 4800, 3600 |  |
| Height 100 | 1200, 1200, 7995, 585 |  |
| Width 1800, Height 1200 | 1200, 1200, 1800, 1200 |  |
| Width 30000 | 1200, 1200, 15660, 4995 |  |
| Height 20000 | 1200, 1200, 7995, 11820 |  |
| Width 30000, Height 20000 | 1200, 1200, 15660, 11820 |  |
| Left -600, Top -600 | -600, -600, 7995, 4995 |  |
| Left -600 | -600, 1200, 7995, 4995 |  |
| Left 30000, Top 20000 | 30000, 19995, 7995, 5010 |  |
| Width 8000.5 | 1200, 1200, 7995, 4995 |  |
| Width 8007.5 | 1200, 1200, 8010, 4995 |  |
| Left 1207.5 | 1215, 1200, 7995, 4995 |  |
| Height 5007.4 | 1200, 1200, 7995, 5010 |  |

- **The widest and tallest windows, 15660 and 11820,** are this screen's 1024 by 768 pixels plus 20 each way. Reasoned:
  Windows' own limit on a window's size, not VB6's.
- **Below about 136 pixels Windows' minimum width shows,** and whether it applied varied from build to build.
- **`Width` or `Height` of 0 gives the default form.**
- **`Width = -500` and `Height = -500` don't load.** `/make` fails, and the form's log says
  `Line 2: Property Width in F0 could not be set.`
- **Fractions round to the nearest pixel edge,** as whole twips do.

### Other scales

| Added to z7 | IDE: client | `ScaleWidth`, `ScaleHeight` read |
|---|---|---|
| ScaleMode 3, no Scale size lines | 1320, 1665, 7755, 4410 | 517, 294 |
| ScaleMode 3, ScaleWidth 500, ScaleHeight 300 | 1320, 1665, 7755, 4410 | 517, 294 |
| ScaleMode 0, ScaleWidth 100, ScaleHeight 50 | 1320, 1665, 7755, 4410 | 99.99999, 50 |
| ScaleMode 0, ScaleLeft 10, ScaleTop 20, ScaleWidth 100, ScaleHeight 50 | 1320, 1665, 7755, 4410 | 99.99999, 50 |
| ScaleMode 5, ScaleWidth 5, ScaleHeight 3 | 1320, 1665, 7755, 4410 | 5.385417, 3.0625 |
| ScaleMode 5, no Scale size lines | 1320, 1665, 7755, 4410 | 5.385417, 3.0625 |
| ScaleMode 2, no Scale size lines | 1320, 1665, 7755, 4410 | 387.75, 220.5 |
| twips, ScaleWidth 7755, ScaleHeight 4410 | 1320, 1665, 7755, 4410 | 7755, 4410 |
| twips, ScaleWidth 5000, ScaleHeight 3000 | 1320, 1665, 7755, 4410 | 7755, 4410 |
| `ScaleMode` 3, `BorderStyle = 1` | 1245, 1590, 7905, 4560 | 527, 304 |

The scale doesn't change the size. The saved `ScaleWidth` and `ScaleHeight` set a user scale's units, and are ignored in
every other scale.

### An MDI child

| An MDI child with | Client in the IDE | Client in the EXE |
|---|---|---|
| four client lines, 7755 by 4410, `BorderStyle` 1 | 7755, 4410 | 7755, 4410 |
| four client lines, 7755 by 4410, `BorderStyle` 3 | 7755, 4410 | 7755, 4410 |
| four client lines, 7755 by 4410, `BorderStyle` 4 | 7755, 4410 | 7755, 4410 |
| four client lines, 7755 by 4410, `BorderStyle` 0 | 7755, 4410 | 7755, 4410 |
| four client lines, 7755 by 4410, `BorderStyle` 5 | 8970, 5625 | 8970, 5625 |
| z7, `BorderStyle` 1 | 0, 0 | 7755, 4410 |
| z7, `BorderStyle` 3 | 0, 0 | 7755, 4410 |
| z7, `BorderStyle` 4 | 0, 0 | 7755, 4410 |
| z7, `BorderStyle` 0 | 9210, 6210 | 7755, 4410 |
| `BorderStyle` 1, ClientWidth -100, ClientHeight 3000 | 0, 3000 | 4560, 3015 |
| `BorderStyle` 1, no size lines | 0, 0 | 4560, 3015 |
| `BorderStyle` 1, Width, Height only | 0, 0 | 7755, 4410 |

- **A sizable child gets the size Windows gives a new MDI child,** 9210 by 6210 here, whatever its lines say, client
  lines included.
- **In the IDE, a child with `BorderStyle` 1, 3 or 4 and without both client size lines has no client area at all:** 0
  by 0, in a window of 90 by 435. Outer lines don't help it. One with `BorderStyle = 0` gets Windows' size there. The
  EXE gives them all the size a form would get.
- **In the IDE, one with `ClientWidth = -100` and `ClientHeight = 3000` got a window 0 wide.** Measured, but no rule I
  would defend.

**Not measured:** the forms' place with the taskbar elsewhere; another DPI. What a designer save writes for these shapes is
in [the section below](#what-the-designer-saves-for-the-other-outer-line-frames-and-which-way-a-saved-client-size-rounds-2026-12-22-6736-7815-ide-and-make-sp6).

**For HexIDE:** a run here follows the IDE's run, so the IDE's columns are the ones to match. What a program *made* by
HexIDE should do is a separate question.

## What the designer saves for the other outer-line frames, and which way a saved client size rounds (2026-12-22, #6736, #7815, IDE and `/make`, SP6)

**The question.** The sections above ran forms with outer size lines in every frame, and left a designer save of them.
And a client size that isn't a whole number of pixels: which way does it go?

**The probe** (hexide-docs, on the Win10 guest). Each file was opened in VB6's IDE and saved. `z7` is `Left = 1200`,
`Top = 1200`, `Width = 8000`, `Height = 5000`, `ClientLeft = 60`, `ClientTop = 345`, sizable, with a caption. The rows
from `ClientWidth = -100` down have no outer lines and `ClientLeft = 9000`, `ClientTop = 6000`.

| The file | Saved `ClientLeft`, `ClientTop`, `ClientWidth`, `ClientHeight` | Also |
|---|---|---|
| z7, no caption, `ControlBox = 0`, `BorderStyle = 1` | 1215, 1215, 7965, 4965 |  |
| z7, no caption, `ControlBox = 0`, `BorderStyle = 3` | 1245, 1245, 7905, 4905 |  |
| z7, no caption, `ControlBox = 0`, `BorderStyle = 4` | 1215, 1215, 7965, 4965 |  |
| z7, no caption, `ControlBox = 0`, `BorderStyle = 5` | 1320, 1320, 7755, 4755 |  |
| z7, no caption, `ControlBox = 0`, `BorderStyle = 0` | 1200, 1200, 7995, 4995 |  |
| z7, caption, `ControlBox = 0`, `BorderStyle = 1` | 1245, 1590, 7905, 4560 |  |
| z7, a menu, `BorderStyle = 2` | 1320, 1665, 7755, 4410 |  |
| z7, a menu, `BorderStyle = 1` | 1245, 1590, 7905, 4560 |  |
| z7, a menu, `BorderStyle = 0` | 1200, 1200, 7995, 4995 |  |
| z7, a menu, `StartUpPosition = 3` | 225, 870, 7755, 4410 |  |
| z7, `ScaleMode = 3` | 1320, 1665, 7755, 4410 | `ScaleWidth` 517, `ScaleHeight` 294 |
| z7, `ScaleMode = 0`, `ScaleWidth = 100`, `ScaleHeight = 50` | 1320, 1665, 7755, 4410 | `ScaleWidth` 100, `ScaleHeight` 50 |
| z7 without `Left` and `Top` | 120, 465, 7755, 4410 |  |
| z7 without `Width` and `Height` | 120, 465, 4560, 3015 |  |
| z7 with `ClientHeight = 3000` | 1320, 1665, 7755, 4410 |  |
| z7, `Width = 0` | 120, 465, 4560, 3015 |  |
| z7, `Left = -600` | -480, 1665, 7755, 4410 |  |
| z7, `Width = 8007.5` | 1320, 1665, 7770, 4410 |  |
| z7, `Width = 1000`, `Height = 600` | 1320, 1665, 1800, 15 |  |
| z7, `Width = 30000` | 1320, 1665, 15120, 4410 |  |
| z7, `MDIChild`, `BorderStyle = 1` | 1245, 1590, 7905, 4560 |  |
| z7, `MDIChild`, `BorderStyle = 2` | 1320, 1665, 7755, 4410 |  |
| `ClientWidth = -100`, `ClientHeight = 3000`, `BorderStyle = 0` | 0, 0, 4800, 3600 |  |
| `ClientWidth = -100`, `ClientHeight = 3000`, `BorderStyle = 1` | 45, 390, 4710, 3165 |  |
| `ClientWidth = -100`, `ClientHeight = 3000`, `BorderStyle = 3` | 45, 390, 4710, 3165 |  |
| `ClientWidth = -100`, `ClientHeight = 3000`, `BorderStyle = 5` | 120, 465, 4560, 3015 |  |
| `ClientWidth = -100`, `ClientHeight = 3000`, a menu | 120, 465, 4560, 3015 |  |
| `ClientWidth = -100`, `ClientHeight = 3000`, no caption, `ControlBox = 0` | 120, 120, 4560, 3360 |  |
| `ClientWidth = -100`, `ClientHeight = 3000`, an MDIForm | 120, 465, 4560, 3015 |  |
| `ClientWidth = 7`, `ClientHeight = 3000` | 120, 465, 4560, 3015 |  |
| `ClientWidth = 8`, `ClientHeight = 3000` | 9000, 6000, 1800, 3000 |  |

- **The outer lines go, and four client lines take their place.** 29 of these files also have a run in the IDE above,
  and 26 saves hold the client that run gave.
- **The three that differ:** the MDI child with `BorderStyle = 1`, which had no client area in the IDE's run, is saved
  with a form's; `StartUpPosition = 3`, where Windows picks the place; and `Width = 30000`, a client of 15420 in the run
  and 15120 here.
- **A menu's bar comes off neither `ClientHeight` nor `ClientTop`,** and `BorderStyle = 0` with a menu saves the whole
  window.
- **A client size that rounds to no pixels is saved as the default form,** 4800 by 3600 less the frame. The line falls
  between 7 and 8 twips here too.
- **Windows' limits are saved as if they were yours:** `Width = 1000` became a client of 1800, on this 1024 by 768
  screen.

**Whole pixels.** Eleven sizes at 96 dpi, with `BorderStyle` 2 and 0, run on the Win10 guest's console on 2026-12-22
(hexide-docs), as native code, as p-code and in the VB6 IDE. Both frames and all three gave the same. The rest of each
form was at 3000, 3000 and 4500 by 3000:

| Saved | The client: left, top, width, height |
|---|---|
| 3000, 3000, 4500 by 3000 | 3000, 3000, 4500, 3000 |
| `ClientWidth = 4000` | 3000, 3000, 4005, 3000 |
| `ClientWidth = 4005` | 3000, 3000, 4005, 3000 |
| `ClientWidth = 4007` | 3000, 3000, 4005, 3000 |
| `ClientWidth = 4008` | 3000, 3000, 4005, 3000 |
| `ClientWidth = 4012.5` | 3000, 3000, 4005, 3000 |
| `ClientHeight = 3005` | 3000, 3000, 4500, 3000 |
| `ClientHeight = 3010` | 3000, 3000, 4500, 3015 |
| `ClientLeft = 9000`, `ClientTop = 9000`, `ClientWidth = 3000`, `ClientHeight = 1500` | 9000, 9000, 3000, 1500 |
| `ClientLeft = 9007`, `ClientTop = 9007`, `ClientWidth = 3000`, `ClientHeight = 1500` | 9000, 9000, 3000, 1500 |
| `ClientLeft = 9008`, `ClientTop = 9008`, `ClientWidth = 3000`, `ClientHeight = 1500` | 9015, 9015, 3000, 1500 |
| `ClientLeft = 9014`, `ClientTop = 9014`, `ClientWidth = 3000`, `ClientHeight = 1500` | 9015, 9015, 3000, 1500 |
| `ClientLeft = 9007`, `ClientTop = 6007`, `ClientWidth = 4007`, `ClientHeight = 3007` | 9000, 6000, 4020, 3015 |
| `ClientLeft = 9008`, `ClientTop = 6008`, `ClientWidth = 4004`, `ClientHeight = 2999` | 9015, 6015, 3990, 2985 |

**Each edge rounds to the nearest pixel, and the size is what's left between them.** `ClientWidth = 4007` is 267.1
pixels. At `ClientLeft = 3000` it gave 4005, and at 9007 it gave 4020, because its right edge, 13014, rounds up while
its left rounds down (discriminating: the two rows; rules out rounding the width on its own).

**`4012.5` gave 4005.** With the half, its right edge would be exactly half a pixel, 467.5. So VB6 either makes the
number whole first, 4012, or rounds that half down. This row can't tell them apart.
**It's the first, measured later:** [whole twips, a half to the even one, and then pixels](a-forms-saved-client-size-in-whole-pixels.md#a-forms-saved-place-or-size-with-a-fraction-whole-twips-first-then-whole-pixels-2026-12-25-7815-make-native-and-p-code-sp6).
