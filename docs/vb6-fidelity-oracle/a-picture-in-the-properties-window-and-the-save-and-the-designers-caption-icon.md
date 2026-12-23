## A picture in the Properties window and the save, and the designer's caption icon (2026-11-21, #2715, #2716, #2872, design-time, IDE, SP6)

**The probe.** VB6.EXE 6.00.9782 (SP6) in a clone of the oracle VM, driven on its console through Hyper-V's synthetic
keyboard and mouse, with the screen read from the host's framebuffer.
- **The form:** four PictureBoxes and an Image.
- **The pictures:** each loaded through its row's `...` button in the Properties window, in the Load Picture dialog,
  from files made on the guest with .NET's System.Drawing:
  - a 32 × 32 bitmap, 4150 bytes;
  - an icon of the same image, 766 bytes;
  - the same image as a GIF (898 bytes) and a JPEG (756);
  - an enhanced metafile with one ellipse, 636 bytes.
- **The Load Picture dialog** is the old-style common dialog. It refuses a path written with forward slashes:
  `C:/probe/pic/a.bmp` gave "The file name is not valid."

**What the row shows (#2715):**

| Loaded | Row |
|---|---|
| nothing | `(None)` |
| the bitmap | `(Bitmap)` |
| the icon, in a PictureBox and as the form's Icon | `(Icon)` |
| the GIF | `(Bitmap)` |
| the JPEG | `(Bitmap)` |
| the metafile, in the Image | `(Metafile)` |

The Image resized itself to the metafile's size when it was loaded.

**Clearing a picture (#2872):**
- **Delete with the row only selected in the list does nothing.** The row stayed `(Bitmap)`, and the form's Icon stayed
  `(Icon)`.
- **Clicking the row's value cell first, then pressing Delete, clears it.** The row read `(None)`, the picture went from
  Picture1, and the save wrote no `Picture` line for Picture1.

**What the save writes.** `Form1.frm` gave the form `Icon = "Form1.frx":0000`, and each loaded control a `Picture`
line with its offset. Each record in `Form1.frx` was:
- a 4-byte record length;
- `6C 74 00 00`;
- a 4-byte payload length;
- then **the file's own bytes**, as loaded.

| Picture | Record length | Payload | Payload begins |
|---|---|---|---|
| the icon | `0x306` | `0x2FE` (766) | `00 00 01 00`, the icon header |
| the GIF | `0x38A` | `0x382` (898) | `GIF89a` |
| the JPEG | `0x2FC` | `0x2F4` (756) | `FF D8 FF E0` |
| the metafile | `0x284` | `0x27C` (636) | `01 00 00 00`, the EMF header |

So a GIF and a JPEG are saved as GIF and JPEG, though the row calls both `(Bitmap)`. The bitmap's record wasn't read,
because it was cleared before the save.

**The designer's caption (#2716):**

| Icon | BorderStyle and ControlBox | The caption's left |
|---|---|---|
| no Icon line in the file | Sizable | VB's own form icon |
| the loaded icon | Sizable | the loaded icon |
| the loaded icon | Fixed Single | the loaded icon |
| the loaded icon | Fixed Dialog | the loaded icon |
| the loaded icon | Fixed ToolWindow, Sizable ToolWindow | no icon, in a smaller caption |
| the loaded icon | None | no caption at all |
| the loaded icon | Sizable, ControlBox False | no icon |
| `(None)`, cleared as above | Sizable | a different icon: a small window picture |
| `(None)` | Fixed Dialog | the same small window picture |

The small window picture looks like Windows' default application icon. That was not checked against the system's
own.

### Not measured

- **A cursor file, a WMF, or a picture pasted from the clipboard.**
- **The bitmap's record,** and an icon file holding several images.

What a running form's window shows for each Icon is in [A form's window icon](a-forms-window-icon-no-icon-line.md).

### A bitmap's record, and a copied picture saved twice (2026-11-21, #21, design-time, IDE, SP6)

**The questions.** The section above didn't read a bitmap's record. #21's findings list asks two more questions:
- Q10: whether `6C 74 00 00` is a fixed signature or varies with the picture's kind;
- Q14: whether a PictureBox copied and pasted with its picture leaves the picture in the `.frx` once or twice.

**The probe.** VB6.EXE 6.00.9782 (SP6) in a clone of the oracle VM, driven on its console. A one-form Standard EXE held
`Picture1`, a PictureBox. Each picture was made on the guest and loaded through the Picture row's `...` button, and
each save was Ctrl+S:
- a 16-by-16 red bitmap, `red.bmp`, 1078 bytes;
- then a 16-by-16 blue JPEG, GIF, icon and EMF.

**The bitmap's record** has the same shape as the other kinds:

| Picture | Record length | Payload | Payload begins |
|---|---|---|---|
| the bitmap | `0x43E` | `0x436` (1078) | `42 4D`, `BM` |

**Q10, the signature.** With the copy below holding a picture of each kind in turn, every record began the same way: a
length, `6C 74 00 00`, the payload length, then the file's bytes.

| Picture | Record begins |
|---|---|
| JPEG, 633 bytes | `81 02 00 00 6C 74 00 00 79 02 00 00 FF D8 FF E0` |
| GIF, 832 bytes | `48 03 00 00 6C 74 00 00 40 03 00 00 47 49 46 38` |
| icon, 446 bytes | `C6 01 00 00 6C 74 00 00 BE 01 00 00 00 00 01 00` |
| EMF, 568 bytes | `40 02 00 00 6C 74 00 00 38 02 00 00 01 00 00 00` |

- **The signature is fixed.** The record length is the payload's plus 8 in every row, the payload length is the file's
  own size, and there is no class id.
- **The EMF's payload was compared with its file:** byte for byte the same.
- **An SSTab's `TabPicture` record does carry StdPicture's class id**
  ([An SSTab, drawn fresh](in-box-controls-the-sstab.md)), so that shape belongs to a control's property bag, not to a
  form's own `Picture` lines.

**Q14, a copied picture.**
- **The copy:** Picture1, holding the bitmap, was copied and pasted on the form, with No to the control-array question.
- **The save:** `Form1.frx` went from 1090 bytes to 2180, twice the size.
- **The `.frm`** gave the pasted `Picture2` `"Form1.frx":0000` and `Picture1` `"Form1.frx":0442`.
- **The two records were identical,** byte for byte.

So VB6 keeps one copy of the picture per control and shares nothing between them. The pasted control's block comes
first in the `.frm`, so its record does too, and the original's record moved to after it.

### Not measured

- **A WMF or a cursor file,** and an icon file holding several images.
- **Two controls given the same picture file separately,** rather than by copying.

### The designer's frame for BorderStyle None and the two tool windows (2026-12-01, #5304, design-time, IDE, SP6)

**The question.** #2716's rows above say a tool window's designer has "a smaller caption" and a borderless form's has
none. How much smaller, and does a borderless form keep a border?

**The probe.** VB6.EXE 6.00.9782 (SP6) in a clone of the oracle VM at 96 dpi, with Windows 10's default theme. Each form
had `ClientWidth` 4800 and `ClientHeight` 3600 (320 × 240 pixels), `Caption = "Form1 caption"` and one CommandButton
at `Left` 0 and `Top` 0. A fresh vb6.exe opened it, `Shift+F7` showed the designer, and the driver read the screen
rectangles of the designer's form window (class `ThunderForm`) and of the button, then took a screenshot.

| BorderStyle | Form window | The button's top-left, inside the window | Title bar |
|---|---|---|---|
| 0, None | 320 × 240 | 0, 0 | none, and no border |
| 1, Fixed Single | 326 × 269 | 3, 26 | icon, caption, Minimize, Maximize and Close |
| 2, Sizable | 336 × 279 | 8, 31 | icon, caption, Minimize, Maximize and Close |
| 4, Fixed ToolWindow | 326 × 269 | 3, 26 | caption and Close, with no icon |
| 5, Sizable ToolWindow | 336 × 279 | 8, 31 | caption and Close, with no icon |

- **A borderless form's designer window is its client alone:** 320 × 240, with the button at its top-left. There's no
  title bar and no border. The sizing handles sit on the client's corners.
- **A tool window's title bar is as tall as a normal one's.** Its window matches Fixed Single's or Sizable's to the
  pixel, and the title bar's colour band covers screen rows 168 to 191 in both Fixed Single and Fixed ToolWindow.
- **What's smaller is the Close button.** A tool window's is 16 × 16 pixels and stands alone. Fixed Single's and
  Sizable's is 28 pixels wide, beside Minimize and Maximize. So the "smaller caption" above is its buttons and its
  missing icon, not its height.
- **The border follows Fixed or Sizable,** not the tool window: 3 pixels for both fixed styles and 8 for both sizable
  ones, at this theme.

#### Not measured

- the caption text's font in a tool window;
- `ControlBox`, `MinButton` or `MaxButton` set False on a tool window;
- another DPI or theme.

### A Fixed Dialog's designer frame and title bar, and a tool window's caption font (2026-12-01, #6042, design-time, IDE, SP6)

**The question.** The section above measured BorderStyle 0, 1, 2, 4 and 5. What does the designer draw round a Fixed
Dialog (3)? And does a tool window's caption use a smaller font, which that section left unmeasured?

**The probe.** As above: VB6.EXE 6.00.9782 (SP6) in a clone of the oracle VM at 96 dpi, with Windows 10's default theme.
Each form had `ClientWidth` 4800 and `ClientHeight` 3600 (320 × 240 pixels), `Caption = "Form1 caption"` and one
CommandButton at `Left` 0 and `Top` 0. A fresh vb6.exe opened it, `Shift+F7` showed the designer, and the driver read the
screen rectangles of the designer's form window (class `ThunderForm`) and of the button, then took a screenshot. There
were two Fixed Dialog files. One has the `MaxButton`, `MinButton` and `ShowInTaskbar` False lines VB6's designer writes
when a form is set to Fixed Dialog ([measured for #1596](a-forms-window-styles-borderstyle-controlbox-minbutton-and-maxbutton.md#what-vb6s-designer-changes-when-a-forms-borderstyle-changes-2026-11-21-1596-design-time-ide-sp6)),
though its `ClientLeft` and `ClientTop` stayed at Sizable's 60 and 345. The other has only the `BorderStyle` line, which
leaves Minimize and Maximize at True. A Fixed Single form ran beside them as a control.

| Form | Form window | The button's top-left, inside the window | Title bar |
|---|---|---|---|
| 1, Fixed Single, the control | 326 × 269 | 3, 26 | icon, caption, Minimize, Maximize and Close |
| 3, Fixed Dialog, with the lines VB6 writes for it | 326 × 269 | 3, 26 | icon, caption and Close |
| 3, Fixed Dialog, with only the `BorderStyle` line | 326 × 269 | 3, 26 | icon, caption and Close |

- **A Fixed Dialog's frame is Fixed Single's:** 3 pixels a side, with a title bar as tall.
- **Its title bar keeps the icon and has no Minimize or Maximize,** even when the file leaves `MinButton` and
  `MaxButton` at True.
- **Its Close button is as wide as Fixed Single's.** The red of its face spans screen columns 427 to 454, 28 pixels, in
  all three forms.
- **The control matched the section above to the pixel,** so the rig still gives the numbers it gave there.

**A tool window's caption font,** read from the section above's screenshots of all four styles with a title bar. The
caption's text, taken as the pixels darker than a sum of 300 over R, G and B within the title band, has the same mask,
pixel for pixel, in Fixed Single, Sizable, Fixed ToolWindow and Sizable ToolWindow. Only its place differs: its top-left
is at 26, 10 inside Fixed Single's window, 31, 15 inside Sizable's, 4, 10 inside Fixed ToolWindow's and 9, 15 inside
Sizable ToolWindow's. The tool windows have no icon, and the sizable frames are 5 pixels wider. So at this theme a tool
window's designer caption uses the same font as a normal title bar's.

#### Not measured

- `ControlBox` False on a Fixed Dialog;
- `MinButton` or `MaxButton` False on Fixed Single or Sizable;
- another DPI or theme.

### The designer's title bar colours on Windows 10 (2026-12-22, #6155, design-time, IDE, SP6)

**The question.** Which colours does VB6's designer draw a form's title bar in on Windows 10: the system colours, the frame
Windows 10 gives a top-level window, or something of VB6's own?

**The probe.** VB6.EXE 6.00.9782 (SP6) in the Win10 oracle guest, at 96 dpi, culture en-GB, with Windows 10's default theme (`Aero.msstyles`, NormalColor). A plain form was opened in its
designer and the screen copied four times: with the designer active, with the Project Explorer focused, with the form's
code window active beside it, and with the designer active again. The colours were read from the pixels of the form's own
window (class `ThunderForm`), whose title bar is 31 pixels deep with its frame.

| Row, from the window's top | Designer active | Code window active |
|---|---|---|
| 0, the outline | `343434` | `4D4D4D` |
| 1 | `FFFFFF` | `E2E6EF` |
| 3 | `99B4D1` | `BFCEDC` |
| 8 | `9EB9D4` | `C3D1DF` |
| 15 | `A5BFDA` | `C8D6E4` |
| 22 | `B0C8E2` | `D0DEEB` |
| 30, the last | `B9D1EA` | `D7E4F2` |
| the caption's darkest pixel | `000000` | `989898` |

The guest's `GetSysColor`: ActiveCaption `99B4D1`, GradientActiveCaption `B9D1EA`, InactiveCaption `BFCDDB`,
GradientInactiveCaption `D7E4F2`, CaptionText and InactiveCaptionText `000000`.

- **It's a gradient down the title bar, from ActiveCaption to GradientActiveCaption.** Inactive, it runs from InactiveCaption
  to GradientInactiveCaption.
- **It isn't Windows 10's own frame,** which draws a top-level window's title bar white here, and it isn't the accent colour:
  DWM's was `0078D7`, with ColorPrevalence off.
- **The active caption's text is black.** The inactive one's is grey, `989898` at its darkest, and not the black
  InactiveCaptionText reads.
- **Focus in a tool window doesn't make it inactive.** With the Project Explorer focused, every pixel measured matched the
  active form's. It takes another document window.

**Not measured:** another theme or DPI; high contrast; a tool window's or an MDI form's title bar, though the sections above
measured their sizes.
