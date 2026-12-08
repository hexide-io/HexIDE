## LoadPicture of a cursor file, and the rest of a form's MouseIcon (2026-12-08, #6478, #6489, `/make`, native and p-code, SP6)

**The question.** [A form's own MouseIcon set at run time](a-forms-own-mouseicon-set-at-run-time.md) found that
`LoadPicture` takes a cursor file without an error, but its rows couldn't say what it returns (#6478). What picture does
`LoadPicture` return for a cursor file, which image does it take from a file of several, and what does it draw? And for
a form's MouseIcon (#6489): what does a saved one read before the program sets it, what do values other than a picture
do, and does an MDIForm's behave as a form's does?

**The probe.**
- **Build:** VB6 SP6 (VB6.EXE 6.00.9782), `/make`, native code (`CompilationType=0`) and p-code
  (`CompilationType=-1`). Each EXE was run on the guest, Windows 10 at 96 dpi (`Screen.TwipsPerPixelX` 15). After the
  first line, which names the EXE, the two logged the same 166 lines.
- **The project:** `Sub Main` loads Form1 without showing it and runs the rows in it, then reads Form3, Form4, Form5 and
  MDIForm1. Form1 holds a PictureBox `Picture1`, an Image `Image1`, a CommandButton `Command1`, and two PictureBoxes
  for drawing, described in their section.
- **Each row:** the statement runs under `On Error Resume Next`, and the row logs `Err.Number`. It then reads the picture
  back: its `TypeName`, `Type`, whether its `Handle` is 0, and its `Width` and `Height` in HiMetric, and tests it with
  `Is` against the pictures the row names.
- **The files:**

  | File | Bytes | What it holds |
  |---|---:|---|
  | `4WAY01.CUR`, VB6's sample from `Common\Graphics\Cursors` | 766 | one 32 by 32 image at 4 bits |
  | `4WAY04.CUR`, from the same folder | 326 | one 32 by 32 image at 1 bit |
  | Windows 10's `arrow_m.cur` | 8774 | five images at 1 bit: 128, 96, 64, 48 and 32 pixels square, in that order |
  | Windows 10's `aero_arrow.cur` | 136606 | five images at 32 bits, the same sizes in the same order |
  | `C64_48.CUR` and `C48_64.CUR`, made on the host from `arrow_m.cur`'s own 64 and 48 images | 1926 each | those two images, 64 first and 48 first, and no 32 by 32 image |
  | Windows 10's `aero_busy.ani` | 556304 | an animated cursor |
  | `ARW01UP.ICO`, VB6's sample icon | 1078 | 32 by 32 and 16 by 16, 4 bits |
  | `BALLOON.BMP`, VB6's sample bitmap | 382 | a bitmap |
  | `2DARROW1.WMF`, VB6's sample from `Common\Graphics\Metafile\Arrows` | 1750 | a metafile |
  | `RED16.JPG` and `RED16.GIF`, made on the host with .NET's `System.Drawing` | 634 and 832 | 16 by 16 |

`p` and `p2` are two loads of `ARW01UP.ICO`: Type 3, 847 by 847. `q` is `LoadPicture(BALLOON.BMP)`, Type 1. `c` is
`LoadPicture(4WAY01.CUR)`, and `c48` is `LoadPicture(C48_64.CUR)`.

### LoadPicture of a cursor file

| Row | `Set x = LoadPicture(…)` | Err | `x` |
|---|---|---|---|
| L1 | `4WAY01.CUR` | 0 | TypeName Picture, Type 3, 847 by 847, Handle not 0 |
| L2 | `4WAY04.CUR` | 0 | Type 3, 847 by 847, Handle not 0 |
| L3 | `arrow_m.cur` | 0 | Type 3, 847 by 847, Handle not 0 |
| L4 | `aero_arrow.cur` | 0 | Type 3, 847 by 847, Handle not 0 |
| L5 | `C64_48.CUR` | 0 | Type 3, 1693 by 1693, Handle not 0 |
| L6 | `C48_64.CUR` | 0 | Type 3, 1270 by 1270, Handle not 0 |
| L7 | `aero_busy.ani` | 481, Invalid picture | still Nothing |
| L8 | `ARW01UP.ICO`, for comparison | 0 | Type 3, 847 by 847, Handle not 0 |
| L9 | `2DARROW1.WMF` | 0 | Type 2, 14661 by 8573, Handle not 0 |
| L10 | `RED16.JPG` | 0 | Type 1, 423 by 423 |
| L11 | `RED16.GIF` | 0 | Type 1, 423 by 423 |

**What the rows show:**
- **A cursor file loads as an icon picture, Type 3, the size of one of its images** (L1 to L6). 847 HiMetric is 32
  pixels at 96 dpi, 1270 is 48 and 1693 is 64.
- **It takes the 32 by 32 image where the file has one, and the first image otherwise.** `arrow_m.cur` and
  `aero_arrow.cur` give 32 by 32, their last image of five (L3, L4). `C64_48.CUR` gives 64 and `C48_64.CUR` gives 48, the
  first of each (L5, L6). That's the rule [#4603 and #4748](a-forms-window-icon-no-icon-line.md) measured for an icon file.
  (scope: each file with several images had exactly one 32 by 32 image, at 96 dpi)
- **An animated cursor is refused with 481** (L7).
- **The metafile** loaded as Type 2, 14661 by 8573 (L9). That's recorded for this one file: its header wasn't read here.

### Where a cursor picture can go

Each target first held `p2`, or an empty picture for MouseIcon, and was then given `c`, the 4-bit `4WAY01.CUR`:

| Row | Statement | Err | The target after it |
|---|---|---|---|
| A1 | `Set Picture1.Picture = c` | 0 | Type 3, 847 by 847. `Is c` is True |
| A2 | `Set Image1.Picture = c` | 0 | Type 3, 847 by 847. `Is c` is True |
| A3 | `Set Picture1.DragIcon = c` | 0 | Type 3, 847 by 847. `Is c` is True |
| A4 | `Set Icon = c`, the form's | 0 | Type 3, 847 by 847. `Is c` is True |
| A5 | `Set Picture = c`, the form's | 0 | Type 3, 847 by 847. `Is c` is True |
| A6 | `Set MouseIcon = c` | 0 | Type 3, 847 by 847. `Is c` is True. MousePointer stays 0 |

**Every one of these takes the cursor picture and keeps the object it was given.**

### What a cursor picture draws

Two more PictureBoxes on Form1: AutoRedraw True, BorderStyle 0, ScaleMode 3 (pixels), 64 by 64 pixels. `Picture2`'s
BackColor is white and `Picture3`'s is `&H00C0C0C0`, a grey. Each row sets the box's Picture to `LoadPicture()`, runs
`Cls`, sets the Picture to the file, and reads `Point(x, y)` over the top-left 32 by 32 pixels.

**On white (D1, D2):** each grid was compared on the host with the file's selected image, composed from its AND and XOR
masks over white. `4WAY04.CUR` (D1) and `arrow_m.cur` (D2), both 1-bit, matched in all 1024 pixels. On white, though, a
transparent pixel and an opaque white one read the same, as do an inverted pixel and a black one. So D1 and D2 can't
show the mask's transparency.

**On grey, against an icon twin (D3 to D6):** for each cursor, an `.ICO` file was made on the host holding the cursor's
selected image as its one image. The DIB bytes are the same, and the directory entry gives planes 1 and the image's
bit depth where a cursor's gives its hotspot. Each row draws the cursor, then its twin, and compares the two grids
pixel by pixel:

| Row | Cursor | Its selected image | Pixels that differ from its twin | The cursor's pixels |
|---|---|---|---|---|
| D3 | `4WAY04.CUR` | 32 by 32, 1 bit | 0 of 1024 | 784 grey (the background), 108 black, 132 white |
| D5 | `arrow_m.cur` | 32 by 32, 1 bit | 0 of 1024 | 842 grey, 64 black, 118 white |
| D4 | `4WAY01.CUR` | 32 by 32, 4 bits | 92 of 1024 | 848 grey, 92 black, 84 white |
| D6 | `aero_arrow.cur` | 32 by 32, 32 bits | 144 of 1024 | 880 grey, 144 black |

- **In D4,** the twin drew 92 pixels in a colour that is neither black, white nor the background, and 84 white. The
  cursor drew those 92 black. The first 12 differences were all `&H800000` in the twin.
- **In D6,** the twin drew 64 white pixels and 80 in other colours. The cursor drew all 144 black, the white ones too.
- **No cursor pixel in any row read as the inverted grey, `&H3F3F3F`.**

**What the rows show:**
- **A 1-bit cursor draws as an icon of its selected image** (D3, D5), with its transparent pixels showing the
  background. (scope: two 1-bit cursors, in a PictureBox)
- **A colour cursor draws differently from its icon twin** (D4, D6). In the 4-bit one, white pixels stayed white and
  the other colours turned black (the first 12 were dark blue, `&H800000`, in the twin). In the 32-bit one, every drawn pixel turned black, white included. **Measured, but no rule
  I'd defend:** two colour cursors are too few to say what VB6 does with a colour cursor's pixels.

### A form's saved MouseIcon, read before the program sets it

Form3, Form4 and Form5 each have the lines `MouseIcon = "FormN.frx":0000` and `MousePointer = 99`. **Their `.frx`
records were written by hand, not by VB6's save.** Each is a 4-byte length of the rest of the record, then the bytes
`6C 74 00 00`, then a 4-byte length of the file, then the file whole: `ARW01UP.ICO`, `4WAY01.CUR` and `arrow_m.cur`. No
load-error log appeared beside them in the first build's folder. `Main` reads each form's MouseIcon, which loads it:

| Row | Form | Its saved file | Err | The MouseIcon | `MouseIcon Is MouseIcon` | MousePointer |
|---|---|---|---|---|---|---|
| S1 | Form3 | `ARW01UP.ICO` | 0 | Type 3, 847 by 847, Handle not 0 | True | 99 |
| S2 | Form4 | `4WAY01.CUR` | 0 | Type 3, 847 by 847, Handle not 0 | True | 99 |
| S3 | Form5 | `arrow_m.cur` | 0 | Type 3, 847 by 847, Handle not 0 | True | 99 |

**A saved MouseIcon reads as the saved picture, the same object on every read** (S1 to S3). From a file of several images,
it's the 32 by 32 one, as `LoadPicture` takes (S3). (scope: records holding the file whole; what VB6's own save writes
for a cursor file is listed as unmeasured on
[the Properties window's page](a-picture-in-the-properties-window-and-the-save-and-the-designers-caption-icon.md))

### Other values for a form's MouseIcon

Each row starts from `Set MouseIcon = p`. Row order matters for V1 to V3: by then `Picture1.Picture` held `p2` and
`Image1.Picture` held `c`.

| Row | Statement | Err | The MouseIcon after it |
|---|---|---|---|
| V1 | `Set MouseIcon = Picture1`, whose Picture is `p2` | 0 | Type 3, 847 by 847. `Is p` False, `Is p2` False |
| V2 | `MouseIcon = Picture1`, without Set, the same | 0 | Type 3, 847 by 847. `Is p` False, `Is p2` False |
| V3 | `Set MouseIcon = Image1`, whose Picture is `c` | 0 | Type 3, 847 by 847. `Is p` False |
| W1 | `Set MouseIcon = Picture1`, whose Picture is `c48` and DragIcon empty | 0 | Type 3, 1270 by 1270. `Is Picture1.Picture` False, with its Handle. Not `Picture1.Image`, nor its Handle |
| W2 | `MouseIcon = Picture1`, without Set, the same | 0 | Type 3, 1270 by 1270. `Is Picture1.Picture` False, with its Handle |
| W3 | `Set MouseIcon = Picture1`, whose Picture is `q`, the bitmap | 380, Invalid property value | unchanged: `Is p` True |
| W4 | `Set MouseIcon = Picture1`, whose Picture is `LoadPicture()` | 0 | Type 0, Handle 0. `Is Picture1.Picture` False |
| W5 | `Set MouseIcon = Image1`, whose Picture is `c48` | 0 | Type 3, 1270 by 1270. `Is Image1.Picture` False, with its Handle |
| W6 | `Set MouseIcon = Command1` | 13, Type mismatch | unchanged |
| V4 | `Set MouseIcon = x`, a `New Class1` with no default member | 13, Type mismatch | unchanged |
| W7 | `Set MouseIcon = x`, a `Class2` whose default member, a `Property Get`, returns `c48` | 13, Type mismatch | unchanged |
| W8 | `MouseIcon = x`, without Set, the same | 13, Type mismatch | unchanged |
| V5 | `MouseIcon = v`, a Variant holding `"abc"` | 424, Object required | unchanged |
| V6 | `MouseIcon = v`, a Variant holding `5` | 424, Object required | unchanged |
| V11 | `MouseIcon = v`, a Variant holding Empty | 424, Object required | unchanged |
| V12 | `MouseIcon = v`, a Variant holding Null | 424, Object required | unchanged |
| V13 | `MouseIcon = v`, a Variant given `c48` with `Set v = c48` | 0 | Type 3, 1270 by 1270. `Is c48` True |
| V7 | `Set MouseIcon = LoadPicture(RED16.JPG)` | 380, Invalid property value | unchanged |
| V8 | `Set MouseIcon = LoadPicture(RED16.GIF)` | 380, Invalid property value | unchanged |
| V9 | `Set MouseIcon = LoadPicture(2DARROW1.WMF)` | 380, Invalid property value | unchanged |
| V10 | `Set MouseIcon = q`, the bitmap, as #6401's R8 | 380, Invalid property value | unchanged |

Two controls for W7: with the same `Class2` instance, `v = x` into a Variant gave `TypeName(v)` Picture, whose Handle
is `c48`'s (W9), and `Set o = x.Pic` gave `o Is c48` True (W10). So Class2's default member answers a plain read.

**Four more statements didn't compile.** Each was built on its own, in a form's procedure, with `/make` as p-code, and
each build failed with the compile error "Type mismatch":
- `MouseIcon = "abc"`;
- `MouseIcon = 5`;
- `MouseIcon = s`, where `s` is `Dim`'d `As String`;
- `MouseIcon = n`, where `n` is `Dim`'d `As Long`.

`MouseIcon = "abc"` in Form1 failed the first build the same way, native and p-code alike.

**What the rows show:**
- **A PictureBox or an Image is taken for its Picture** (W1, W2, W5). V1 to V3 agree, but don't show it on their own:
  the control's Picture there was 847 wide, as was the icon set before it, so their readback can't tell the two apart.
  W1, W2 and W5 used `c48`, 1270 wide. The MouseIcon becomes a new Picture
  object with the same Handle as the control's Picture, not that Picture itself, with Set or without it. A bitmap in it
  is 380 (W3), and an empty picture gives an empty picture (W4).
- **A CommandButton and an instance of a project's class are 13** (W6, V4), even a class whose default member returns a
  picture (W7, W8) and answers a plain read (W9). **Measured, but no rule I'd defend:** these rows don't show why a
  PictureBox gives its Picture here and Class2's default member doesn't.
- **A Variant holding a value that isn't an object is 424** (V5, V6, V11, V12), and one holding a picture is taken
  as the picture itself (V13). A literal, or a variable declared String or Long, doesn't compile.
- **A JPEG, a GIF and a metafile are refused with 380, as a bitmap is** (V7 to V10). Each of these rows left the MouseIcon
  as it was.

### An MDIForm's MouseIcon

MDIForm1 has no MouseIcon line. `Load MDIForm1` raised no error (M0).

| Row | Statement | Err | `MDIForm1.MouseIcon` after it |
|---|---|---|---|
| M1 | reading it, untouched | 0 | Type 0, Handle 0, 0 by 0. `Is Nothing` False. MousePointer 0 |
| M2 | `Set MDIForm1.MouseIcon = p` | 0 | Type 3, 847 by 847. `Is p` True |
| M3 | `Set MDIForm1.MouseIcon = q`, the bitmap | 380, Invalid property value | unchanged: `Is p` True |
| M4 | `Set MDIForm1.MouseIcon = Nothing` | 0 | Type 0, Handle 0. `Is Nothing` False |
| M5 | `Set MDIForm1.MouseIcon = c`, starting from M4's empty picture | 0 | Type 3, 847 by 847. `Is c` True |

**An MDIForm's MouseIcon behaved as a form's did in every row here**, as R1, R4, R5 and R8 of #6401's page measured a
form's.

**Not measured:**
- what Windows draws as the mouse pointer at MousePointer 99, with any MouseIcon;
- a cursor's hotspot, a cursor file whose images are PNG-compressed, and a display at other than 96 dpi;
- colour cursors beyond these two, at 8 or 24 bits, and what rule VB6 follows in drawing one;
- a cursor picture drawn in an Image control, as a form's Picture, as a form's Icon, or as a DragIcon;
- what VB6's own save writes for a form's MouseIcon set from a cursor file;
- `Set MouseIcon` to a control other than a PictureBox, an Image or a CommandButton, or to a UserControl;
- `MouseIcon =` a function's result, or a Variant holding an array;
- `2DARROW1.WMF`'s header, and any other metafile.
