## The Line control (2026-10-15, #163)

Three probes, each compiled native and as p-code. Every line of output was the same both ways.
- **Probe A** reads members back. It ran in session 0, since nothing in it needs a painted window. It holds three
  forms: one in pixels (`ScaleMode = 3`), one with the About Dialog's user scale (`ScaleWidth = 5380.766`,
  `ScaleHeight = 2453.724` on a 5730-by-3555-twip client), and one in twips.
- **Probes B and C** read pixels with `Point` on a painted form, with `AutoRedraw` False, on the guest's **console**
  session. In session 0 `Point` answered -1 everywhere.

**What a Line holds (probe A):**
- **A Line with nothing set** reads X1, Y1, X2 and Y2 as 0, BorderColor `&H80000008` (Window Text), BorderStyle 1,
  BorderWidth 1, DrawMode 13 and Visible True. TypeName is Line.
- **The types:** X1 to Y2 are Single. BorderWidth, BorderStyle and DrawMode are Integer. BorderColor is Long.
- **The .frm gives the endpoints in the container's scale,** not in twips as it gives `Left` and `Top`. On the pixel
  form, a file X1 of 150 reads 150, and 2250 once the program sets `ScaleMode = 1`.
- **VB6 holds them as whole twips, half to even.** On the pixel form:

  | Assigned | Twips | Reads |
  |---|---|---|
  | 10.5 | 157.5, held as 158 | 10.53333 |
  | 10.4 | 156 | 10.4 |
  | 11.5 | 172.5, held as 172 | 11.46667 |

  In twips, 100.6 reads 101, and the file values 100.5, 2000.25 and 500.75 read 100, 2000 and 501. -5 and "12" are
  taken as they are.
- **The About Dialog's user scale.** Its file X1 of 84.515 is 90 twips, and its Y1 of 1687.583 is 2445. In pixels
  they read 6 and 163.
- **The user scale's read-back is in Single precision.** In the user scale itself they read **84.51466 and
  1687.583**. In Double, the scale's own arithmetic gives 84.51465 (90 × 5380.766 / 5730) and 1687.582 (2445 ×
  2453.724 / 3555), which was the obvious guess and is wrong in the last digit.
  - **What reproduces both:** twips divided by a twips-per-unit factor, where the factor is ClientWidth over
    ScaleWidth worked as Singles, and the quotient rounded to a Single. Of fifteen orderings tried, only that one and
    an equivalent route through pixels give both values.
  - **How firm it is:** two measured values pin it, so it is a rule that fits them, not one tested beyond them. The
    supervising session suggested trying Single arithmetic.
- **What it refuses:**
  - BorderWidth 0 is 380; 2.5 is taken as 2; 8192 and 8193 are taken.
  - BorderStyle 7 and -1 are 380, and 6 is taken.
  - DrawMode 0 and 17 are 380, and 16 is taken.
  - BorderColor -1 is 380, and `&H1000000` is taken, as for any colour.
- **Members a Line lacks:**
  - Early-bound, `LineP.Left` is the compile error "Method or data member not found".
  - Late-bound through an `Object`, Left, Move, hWnd and SetFocus are 438, while Refresh and ZOrder are taken.
  - Container and Parent name the form.
- **The control array:** Count 2 and UBound 1. `Load Line1(2)` gives an element that is not Visible, with element 0's
  X1 and Y1, and Count 3. `Unload` takes it back to 2.
- **The default member is Visible:** `"" & LineP` printed False after `LineP.Visible = False`.
- **Visible on the console** (2026-11-18, #4768; probe A above ran in session 0). A Line read True whether its form
  was loaded, shown or hidden, in session 0 and on the console alike, and `Load Line1(2)` read False, with Count 3
  and element 0's X1 and Y1. A Line has no window, so unlike a CommandButton's, its Visible doesn't follow the
  form's (#4829).

**How a Line draws (probes B and C):**
- **An endpoint is on the pixel nearest its twips.** 3007 twips (200.47 pixels) is row 200 and 3008 (200.53) is row
  201. The same holds for X.
- **One pixel wide, it is GDI's line.**
  - It covers every pixel from the first endpoint, the second left out: 20 to 220 covers 20 to 219.
  - A diagonal steps as a midpoint line: (300,200) to (310,205) covers 300 and 301 on row 200, then two to a row, and
    ends at 309 on row 204.
  - Its BorderStyle dashes it from the first endpoint, in pixels on and off:

    | BorderStyle | Pattern |
    |---|---|
    | 2, Dash | 18, 6 |
    | 3, Dot | 3, 3 |
    | 4, Dash-Dot | 9, 6, 3, 6 |
    | 5, Dash-Dot-Dot | 9, 3, 3, 3, 3, 3 |
- **Wider, it is solid whatever the BorderStyle, and covers both endpoints.**
  - Across a horizontal line, 2 covers the endpoint's row and the one above; 3 covers the rows above and below too.
  - A vertical line of 3 covers the endpoint's column and the columns either side.
  - On the top row of a 2-wide line the first pixel is left out (21 to 220). On its bottom row, and on a 3-wide line,
    every pixel is covered (20 to 220).
- **Inside Solid (6) draws as Solid, at every width. Transparent (0) draws nothing.**
- **A Line earlier in the .frm is drawn over one later in it.** Two lines on the same pixels, red then blue in the
  file, show red.
- **The About Dialog's etched rule** is its two lines in that order: grey, then white and 2 wide, on a user scale.
  - Row 163 is grey from 6 to 376.
  - Row 164 is white from 7 to 377.
  - At 377, row 163 shows white: the white line covers its endpoint and the grey one, drawn over it, leaves out its
    own.

**Not measured:**
- Even widths on a vertical line;
- a wide diagonal's end caps;
- DrawMode other than 13;
- a Line beside a Label, Shape or Image, which share its windowless plane (measured since for a Label: "How a running
  form stacks its controls", #1497);
- what VB6's designer writes when it saves a Line, including DrawMode's comment;
- a Line in a PictureBox with a user scale.

**In HexIDE (#163):**
- **All of the above runs:** the loading, the whole twips, the reads, writes and refusals, the control array, the
  user scale's Single factor, and the drawing, pixel for pixel, including the About Dialog's rule.
- **The divergences:**
  - every DrawMode draws as Copy Pen;
  - a Line is drawn under every other control, Labels included (until #1497, which stacks it among the windowless
    controls by file order, as measured there);
  - a wide diagonal's ends are round caps, not measured;
  - the default member is not implemented.
- **Refused:** a Line on a form whose ScaleLeft or ScaleTop is not 0, such as a y-up graph's, since HexIDE
  applies no origin; and a Line in a PictureBox with a user scale.


## What VB6's designer saves for a Line (2026-11-21, #163, SP6)

**The question.** The probes above read a Line from code. #163 also asks what the designer offers and what a save
writes: the property set, its order, and which values are left out.

**The rig.** VB6.EXE 6.00.9782 (SP6) in a clone of the oracle VM, driven on its console through Hyper-V's synthetic
keyboard and mouse. Files were read in the guest over PowerShell Direct. Each project was a one-form Standard EXE, the
form in twips. Each hand-written form was dirtied by a Replace All of a comment in its code, then saved with Ctrl+S.
VB6 loaded each one with no message and no `.log`.

**The Properties window** lists twelve rows for a Line, with these defaults:

| Property | Default shown |
|---|---|
| `(Name)` | |
| BorderColor | `&H80000008&` |
| BorderStyle | `1 - Solid` |
| BorderWidth | `1` |
| DrawMode | `13 - Copy Pen` |
| Index | empty |
| Tag | empty |
| Visible | `True` |
| X1, X2, Y1, Y2 | the endpoints |

**What a save writes.**
- **A Line added with a double-click on its toolbox button,** on a 6000-by-4500 client, was saved as `X1 = 2400`,
  `X2 = 3600`, `Y1 = 2010`, `Y2 = 2490`, and nothing else. That is a diagonal across a 1200-by-480 box.
- **A Line drawn with the mouse** was saved with its four endpoints only.
- **Properties at their defaults are left out,** even when the file names them. A Line whose file gave
  `BorderColor = &H80000008&`, `BorderStyle = 1  'Solid`, `BorderWidth = 1`, `DrawMode = 13  'Copy Pen` and
  `Visible = -1  'True` was saved with its four endpoints only.
- **The order is alphabetical,** whatever order the file gave. The hand-written lines were in reverse order, and VB6
  saved them like this:

```
   Begin VB.Line LineA 
      BorderColor     =   &H000000FF&
      BorderStyle     =   2  'Dash
      DrawMode        =   7  'Invert
      Tag             =   "tag"
      Visible         =   0   'False
      X1              =   300
      X2              =   3000
      Y1              =   300
      Y2              =   900
   End
   Begin VB.Line LineB 
      BorderWidth     =   3
      ...
   End
   Begin VB.Line LineC 
      Index           =   2
      X1              =   300
      ...
```

- **`Index` came before the endpoints** on a Line with nothing else set (LineC). A Line with `Index` and other
  properties together wasn't tried.

**BorderStyle's comments** are the Properties window's names:

| Value | Saved as |
|---|---|
| 0 | `0  'Transparent` |
| 1 | left out |
| 2 | `2  'Dash` |
| 3 | `3  'Dot` |
| 4 | `4  'Dash-Dot` |
| 5 | `5  'Dash-Dot-Dot` |
| 6 | `6  'Inside Solid` |

**DrawMode's comments are one name behind the value.** The obvious guess is that a saved `DrawMode = 7` reads
`'Xor Pen`, the name VB6's Properties window gives 7. It doesn't: the file says `'Invert`, the name of 6.

Sixteen Lines, with DrawMode 1 to 16 in the file and no comment, were saved as:

| Value | Saved comment | The Properties window's name |
|---|---|---|
| 1 | `'Blackness` | Blackness |
| 2 | `'Blackness` | Not Merge Pen |
| 3 | `'Not Merge Pen` | Mask Not Pen |
| 4 | `'Mask Not Pen` | Not Copy Pen |
| 5 | `'Not Copy Pen` | Mask Pen Not |
| 6 | `'Mask Pen Not` | Invert |
| 7 | `'Invert` | Xor Pen |
| 8 | `'Xor Pen` | Not Mask Pen |
| 9 | `'Not Mask Pen` | Mask Pen |
| 10 | `'Mask Pen` | Not Xor Pen |
| 11 | `'Not Xor Pen` | Nop |
| 12 | `'Nop` | Merge Not Pen |
| 13 | left out | Copy Pen |
| 14 | `'Copy Pen` | Merge Pen Not |
| 15 | `'Merge Pen Not` | Merge Pen |
| 16 | `'Merge Pen` | Whiteness |

- **The Properties window's names are right:** its drop-down reads `6 - Invert`, `7 - Xor Pen`, `8 - Not Mask Pen`,
  matching the `vb` constants.
- **The shift isn't the Line's own.** A form's `DrawMode = 7` and a Shape's were saved as `7  'Invert` too.
- **No value is saved as `'Whiteness`,** and `'Blackness` is written twice.
- **The comment is only a comment.** The value before it is what VB6 reads back, so the files load as saved.
- **The spacing is two spaces before the `'`** for one digit and two alike (`7  'Invert`, `10  'Mask Pen`).
  `Visible = 0   'False` has three.

### Not measured on SP6

- **The release build's comments,** so whether the DrawMode shift is SP6's or VB6's from the start.
- **A Line inside a container,** whose endpoints are in the container's scale (above).

## A Line's ends follow its container's current scale, whatever unit it was loaded in (2026-11-23, #5530, SP6)

**The question.** The ends of a Line loaded in centimetres follow its PictureBox's ScaleMode as it changes. That's
#4693's row, oracle PR #5514. Does a Line loaded in another unit do the same? Or does it keep the unit it was loaded
in? HexIDE's runtime assumed the second for every unit but centimetres: a Line loaded in twips read 300 after its
container went to pixels (#5530).

**The rig.** VB6.EXE 6.00.9782 (SP6) in a clone of the oracle VM. `/make` built native code and p-code, and each EXE
ran on the guest's console. The IDE ran the p-code project through `vb6.exe /runexit`. The project was one form and
one module. `Sub Main` showed the form, called its `Probe`, and wrote each line to `out.txt` beside the EXE. All
three runs wrote the same 42 lines.

The form, 9200 × 4800 twips, held three borderless PictureBoxes of 2835 × 2835 twips:

| Box | Saved ScaleMode | Its Line, as saved |
|---|---|---|
| `Picture2` | twips (the default, no line) | `X1 = 300`, `Y1 = 300`, `X2 = 1500`, `Y2 = 1500` |
| `Picture3` | `3 'Pixel`, ScaleWidth and ScaleHeight 189 | `X1 = 20`, `Y1 = 20`, `X2 = 100`, `Y2 = 100` |
| `Picture4` | `5 'Inch`, ScaleWidth and ScaleHeight 1.969 | `X1 = 0.25`, `Y1 = 0.5`, `X2 = 1`, `Y2 = 1.25` |

A fourth Line, on the form itself, was saved at (300, 3200)-(1200, 4000) twips.

Each box ran this, with `R` returning `CStr` of `X1`, `Y1`, `X2` and `Y2` joined by `|`:

```vb
Private Sub Box(ByVal nm As String, p As PictureBox, ln As Control)
    Dim m As Variant
    L nm & " init " & R(ln) & " " & TypeName(ln.X1)
    For Each m In Array(1, 3, 5, 6, 7, 4, 2)
        p.ScaleMode = m
        L nm & " mode" & m & " " & R(ln)
    Next
    p.Scale (0, 0)-(100, 50)
    L nm & " user " & R(ln)
    p.ScaleMode = 3
    ln.X1 = 10
    L nm & " wrote10px px " & R(ln)
    p.ScaleMode = 1
    L nm & " wrote10px twips " & R(ln)
End Sub
```

**What came back.** Each read was a Single (`TypeName` printed `Single` for all four Lines).

| Container's ScaleMode now | Line loaded in twips | Line loaded in pixels | Line loaded in inches |
|---|---|---|---|
| as loaded | 300\|300\|1500\|1500 | 20\|20\|100\|100 | 0.25\|0.5\|1\|1.25 |
| 1, twips | 300\|300\|1500\|1500 | 300\|300\|1500\|1500 | 360\|720\|1440\|1800 |
| 3, pixels | 20\|20\|100\|100 | 20\|20\|100\|100 | 24\|48\|96\|120 |
| 5, inches | 0.2083333\|0.2083333\|1.041667\|1.041667 | the same as twips | 0.25\|0.5\|1\|1.25 |
| 6, millimetres | 5.291672\|5.291672\|26.45836\|26.45836 | the same as twips | 6.350006\|12.70001\|25.40002\|31.75003 |
| 7, centimetres | 0.5291672\|0.5291672\|2.645836\|2.645836 | the same as twips | 0.6350006\|1.270001\|2.540003\|3.175003 |
| 4, characters | 2.5\|1.25\|12.5\|6.25 | the same as twips | 3\|3\|12\|7.5 |
| 2, points | 15\|15\|75\|75 | the same as twips | 18\|36\|72\|90 |
| `Scale (0, 0)-(100, 50)` | 10.58201\|5.291005\|52.91005\|26.45503 | the same as twips | 12.69841\|12.69841\|50.79365\|31.74603 |
| `ScaleMode = 3`, then `X1 = 10` | 10\|20\|100\|100 | the same as twips | 10\|48\|96\|120 |
| then `ScaleMode = 1` | 150\|300\|1500\|1500 | the same as twips | 150\|720\|1440\|1800 |

The form's own Line read the same way through `Me.ScaleMode`:

| Form's ScaleMode now | X1\|Y1\|X2\|Y2 |
|---|---|
| 3, pixels | 20\|213.3333\|80\|266.6667 |
| 5, inches | 0.2083333\|2.222222\|0.8333333\|2.777778 |
| 7, centimetres | 0.5291672\|5.64445\|2.116669\|7.055562 |
| 1, twips | 300\|3200\|1200\|4000 |
| `Scale (0, 0)-(100, 50)` | 3.262643\|33.33333\|13.05057\|41.66667 |

**What it shows.**
- **The unit a Line was loaded in only converts its saved numbers to twips.** After that, every read and write goes
  through the container's scale as it stands. That's the twips row of each column, divided by the current mode's
  twips per unit.
- **A Line loaded in pixels and one loaded in twips are the same Line once loaded.** Both columns agree in every row,
  because 20 pixels is 300 twips.
- **The character mode's two axes differ:** 120 twips across and 240 down, so 300 twips reads 2.5 across and 1.25
  down.
- **A write in pixels lands in whole twips.** 10 pixels reads back as 150 in twips.
- **The obvious guess was right this time, but HexIDE's code had made the other one:** only a centimetre-loaded Line
  followed the container's current scale (#5530).

## A Line's ends add its container's origin (2026-11-23, #5530, SP6)

**The question.** The section above moves the container's scale but never its origin. Does a Line's read add the
container's ScaleLeft and ScaleTop, and does a write take them off? `CoordinateSystemTests` already pins two of these
rows for a centimetre Line. Those rows cite #5530 and oracle PR #5534, but the rows weren't on the page until now.

**The rig.** The same project, VM and builds as the section above. Native code, p-code and the IDE (`vb6.exe /runexit`)
each wrote the same 58 lines. `Box` went on after its last line above:

```vb
    p.Scale (10, 20)-(110, 70)
    L nm & " origin " & R(ln) & " left" & p.ScaleLeft & " top" & p.ScaleTop
    ln.Y1 = 30
    L nm & " origin wroteY1=30 " & R(ln)
    p.ScaleMode = 1
    L nm & " origin then twips " & R(ln)
    p.ScaleMode = 3
    p.ScaleLeft = -5
    L nm & " scaleleft-5 mode" & p.ScaleMode & " " & R(ln)
    p.ScaleTop = 7
    L nm & " scaletop7 mode" & p.ScaleMode & " " & R(ln)
End Sub
```

The form's part ended with `Me.Scale (10, 20)-(110, 70)` after its `Scale (0, 0)-(100, 50)` row, and one more read.

**What came back.** Each row follows the one before it. The first starts where the section above ends: `X1` was
written as 10 pixels, which reads 150 in twips.

| Statement, then a read | Line loaded in twips | Line loaded in pixels | Line loaded in inches |
|---|---|---|---|
| `Scale (10, 20)-(110, 70)` | 15.29101\|25.29101\|62.91005\|46.45502 | the same as twips | 15.29101\|32.69841\|60.79365\|51.74603 |
| `Y1 = 30` | 15.29101\|30\|62.91005\|46.45502 | the same as twips | 15.29101\|30\|60.79365\|51.74603 |
| `ScaleMode = 1` | 150\|567\|1500\|1500 | the same as twips | 150\|567\|1440\|1800 |
| `ScaleMode = 3`, then `ScaleLeft = -5` | 5\|37.8\|95\|100 | the same as twips | 5\|37.8\|91\|120 |
| `ScaleTop = 7` | 5\|44.8\|95\|107 | the same as twips | 5\|44.8\|91\|127 |

Each box read back ScaleLeft 10 and ScaleTop 20 after the `Scale` statement, and ScaleMode 0 after `ScaleLeft = -5`.
The form's Line, after `Me.Scale (10, 20)-(110, 70)`, read 13.26264\|53.33333\|23.05057\|61.66667.

**What it shows.**
- **A read adds the origin.** It's ScaleLeft or ScaleTop plus the twips over the current twips per unit. On the
  twips box, 28.35 twips per unit across and 56.7 down, 150 twips read 10 + 150 / 28.35 = 15.29101.
- **A write takes the origin off, then stores whole twips.** `Y1 = 30` stored (30 − 20) × 56.7 = 567 twips, which
  reads 567 in twips.
- **Setting ScaleLeft or ScaleTop alone moves the origin and keeps the units.** After `ScaleMode = 3` and
  `ScaleLeft = -5`, ScaleMode reads 0, and 150 twips read −5 + 150 / 15 = 5. `ScaleTop = 7` then adds 7 to every
  Y read and leaves X alone.
- **The unit a Line was loaded in plays no part.** The twips and pixels columns agree in every row, as above. The
  inches column differs only because that Line's saved ends were different twips.

## Which click in VB6's designer selects a Line (2026-11-30, #163, design-time, IDE, SP6)

**The question.** HexIDE's designer selects a Line from anywhere in its bounding box, as it does every other control,
because the Line's preview image fills the box (measured on #5603). Does VB6's? A diagonal Line's box is mostly empty.

**The rig.** Each case is a 4800 × 3600-twip form holding one Line, opened in a fresh vb6.exe at 96 dpi, 15 twips to the
pixel. The steps: `Shift+F7` to view the designer, one left click at a screen point, `Delete`, then `Ctrl+S`.
- **How the selection is read:** a saved `.frm` without the Line's block means the click had selected the Line. Every
  other case kept it, because `Delete` did nothing with the form selected.
- **Two cases were also read on screen:**
  - **+4 below:** Line1 selected, with two endpoint handles, and the Properties window read "Line1 Line".
  - **+5 below:** the form selected, and the Properties window read "Form1 Form".
- **Offsets** are in screen pixels from the line's drawn pixels, which were read from a screenshot.

| Line | Drawn at the clicked row or column | Offsets that selected the Line | Offsets that didn't |
|---|---|---|---|
| Diagonal, `X1, Y1 = 300` to `X2, Y2 = 3300`, `BorderWidth` 1 | column 263 on row 316 | −5, −4, −3, 0, +1, +2, +3, +4 (along the row) | −6, +5, +6, +8, +10, +14, +20, +40, +80 |
| Horizontal, `Y1 = Y2 = 1500`, `BorderWidth` 1 | row 297 at column 264 | −3 to +3 (down the column) | −4, +4 |
| The same diagonal, `BorderWidth` 5 | columns 260 to 266 on row 316 | −8, −7, +4, +5, +6, +7 | −10, −9, +8, +10, +12 |

- **The obvious guess, and the answer.** The obvious guess was that a Line takes a click from its whole box, as HexIDE's
  designer does. It doesn't. A click at +80, about 57 px from the stroke and well inside the box, selected the form.
- **Distance from the stroke:** on the 45° line, a step of h along the row is h/√2 perpendicular. The thin diagonal took
  clicks out to 2.8 px on the right (+4) and 3.5 px on the left (−5), and refused 3.5 px on the right (+5). The
  horizontal line took 3 px each side and refused 4.
- **The rule the rows fit:** a Line takes a click within about `BorderWidth`/2 + 3 px of its centre line, measured
  perpendicular. That's 3.5 px for a 1-px pen and 5.5 px for a 5-px pen, and it accounts for every row above to within
  one pixel. It's fitted to these rows, not measured as a constant.
- **What resisted explanation:** both diagonals reach one pixel further left than right: −5 against +4, and −8 against
  +7. A rounding in VB6's twips-to-pixels step would do it, but that isn't measured.

### Not measured

- other angles;
- `BorderWidth` 2 to 4;
- clicks past a segment's ends;
- a Line over another control;
- a scale other than twips;
- a DPI other than 96.

## Clicks past a Line's ends, at a slope of 1:2 and with a 3-pixel pen (2026-12-01, #163, design-time, IDE, SP6)

**The question.** The section above measured clicks beside a Line's stroke, at 0° and 45°. A designer that selects a
Line near its stroke must also decide what happens past each end, at other angles, and for other pens.

**The rig** is the one above: a 4800 × 3600-twip form holding one Line, a fresh vb6.exe at 96 dpi, `Shift+F7`, one left
click, `Delete` and `Ctrl+S`. A save without the Line's block means the click had selected it.
- **Positions here are client pixels:** from the form's client top-left, a twips value divided by 15. The client's
  top-left was screen pixel (144, 197) in every case. The 11-30 diagonal from 300, 300 twips is drawn from screen
  pixel (164, 217), which is client pixel (20, 20).
- **The drawn pixels were read from a screenshot of each Line.**

| Line | Endpoints, client pixels | Drawn |
|---|---|---|
| A: `X1 = 300`, `X2 = 3300`, `Y1 = Y2 = 1500`, `BorderWidth` 1 | (20, 100) to (220, 100) | row 100, x 20 to 219: the last point isn't drawn |
| B: `X1, Y1 = 300, 300` to `X2, Y2 = 3300, 1800`, `BorderWidth` 1 | (20, 20) to (220, 120), a slope of 1:2 | (120, 70) among them |
| C: as A, `BorderWidth` 3 | (20, 100) to (220, 100) | rows 99 to 101: x 20 to 220 on rows 99 and 101, x 19 to 221 on row 100 |

**The clicks.** The distance is from the click to the segment between the two endpoints, in pixels.

| Line | Clicked at | Distance | Selected the Line |
|---|---|---|---|
| A, past its end | (220, 100), (221, 100), (222, 100), (223, 100) | 0, 1, 2, 3 | yes |
| A, past its end | (224, 100), (225, 100) | 4, 5 | no |
| A, past its start | (19, 100), (18, 100), (17, 100) | 1, 2, 3 | yes |
| A, past its start | (16, 100), (15, 100) | 4, 5 | no |
| A, beside its end | (221, 102) | 2.24 | yes |
| A, beside its end | (222, 103), (223, 102) | 3.61 | no |
| B, down column 120 | (120, 67), (120, 73) | 2.68 | yes |
| B, down column 120 | (120, 66), (120, 74) | 3.58 | no |
| B, down column 120 | (120, 65), (120, 75) | 4.47 | no |
| B, along row 70 | (113, 70), (127, 70) | 3.13 | yes |
| B, along row 70 | (111, 70), (129, 70) | 4.02 | no |
| C, down column 120 | (120, 96), (120, 104) | 4 | yes |
| C, down column 120 | (120, 95), (120, 105) | 5 | no |
| C, past its end | (224, 100) | 4 | yes |
| C, past its end | (225, 100) | 5 | no |

- **The ends are round.** Past an end, a click selects the Line within the same distance as beside it, measured to the
  end point. (221, 102) at 2.24 px selected it, and (222, 103) and (223, 102) at 3.61 px didn't. A square end reaching
  3 px past the point would have taken both.
- **The end is the endpoint itself, not the last drawn pixel.** Past A's end, 223 selected and 224 didn't, 3 and 4 from
  `X2`'s pixel, 220. Past its start, 17 selected and 16 didn't, 3 and 4 from 20. Measured from the last drawn pixel,
  219, the end would have reached a pixel further than the start.
- **At a slope of 1:2 the distance is still perpendicular.** Vertically, 3 rows off (2.68 px) selected and 4 (3.58 px)
  didn't. Along the row, 7 columns off (3.13 px) selected and 9 (4.02 px) didn't. The 11-30 diagonal already ruled out
  a purely vertical or horizontal distance: there 4 columns off, 2.83 px away, selected.
- **A 3-pixel pen reaches 4.5 px.** C took 4 px beside and past its end, and refused 5. That's `BorderWidth`/2 + 3, as
  the 1- and 5-pixel pens above gave.
- **So every row here and above fits one rule:** the designer selects a Line when the click is within
  `BorderWidth`/2 + 3 px of the segment from (`X1`, `Y1`) to (`X2`, `Y2`). The exceptions are the two 45° rows that
  lean one pixel further left, −5 and −8 above, which still resist explanation. B's rows came out symmetric.

### Not measured

- angles other than 0°, 45° and a slope of 1:2;
- `BorderWidth` 2 and 4;
- a Line over another control, or inside a container;
- a scale other than twips;
- a DPI other than 96.

## A Line saved in a container with a User scale (2026-12-22, #7556, `/make`, native and p-code, SP6)

**The question.** How does VB6 load a Line's `X1` to `Y2` when its container's saved ScaleMode is `0 'User`, with an origin,
with negative extents, or with some of the scale's lines missing?

**The probe.** VB6.EXE 6.00.9782 (SP6) in the Win10 oracle guest, at 96 dpi, culture en-GB. One form held ten PictureBoxes, each with a client area of 3000 × 3000 twips, and two more forms had
the scale on the form itself. Each held a Line and a Label. The program logged the ends as loaded, then set
`ScaleMode = 1` and logged them again in twips. Native code and p-code logged the same lines.

| Container's saved scale: origin, width × height | Line as saved: X1, Y1 to X2, Y2 | Read as loaded | In twips |
|---|---|---|---|
| 0, 0, 100 × 50 | 10, 5 to 60, 45 | the same | 300, 300 to 1800, 2700 |
| 10, 20, 100 × 50 | 20, 25 to 90, 65 | the same | 300, 300 to 2400, 2700 |
| 0, 100, 100 × **−100** | 10, 90 to 60, 20 | the same | 300, 300 to 1800, 2400 |
| 100, 0, **−100** × 100 | 90, 10 to 20, 60 | the same | 300, 300 to 2400, 1800 |
| `ScaleMode = 0` and nothing else | 300, 310 to 1500, 1510 | the same | 300, 310 to 1500, 1510 |
| origin 10, 20, no width or height | 310, 330 to 1510, 1530 | the same | 300, 310 to 1500, 1510 |
| 0, 0, 2000 × 2000 | 1, 3 to 5, 7 | 1.333333, 2.666667 to 5.333333, 6.666667 | **2, 4 to 8, 10** |
| 0, 0, 100 × 50, with the default border | 10, 5 to 60, 45 | the same | 300, 300 to 1800, 2700 |
| `ScaleWidth = 100`, no height | 10, 300 to 60, 1500 | the same | 300, 300 to 1800, 1500 |
| 0, 0, 12.5 × 7.25 | 1.25, 0.75 to 10.5, 6.5 | 1.25, 0.7491667 to 10.5, 6.500834 | 300, 310 to 2520, 2690 |
| a form: 10, 20, 100 × 50 | 20, 25 to 90, 65 | the same | 300, 300 to 2400, 2700 |
| a form: 0, 100, 100 × **−100** | 10, 90 to 60, 20 | the same | 300, 300 to 1800, 2400 |

**The rule, which fits every row:**
- **An end is (saved value − origin) × client size ÷ scale size, in twips.** A negative extent needs nothing more: 90 in a
  scale from 100 down to 0 is (90 − 100) × 3000 ÷ −100 = 300.
- **It's stored in whole twips, rounded half to even.** 1, 3, 5 and 7 at 1.5 twips a unit are 1.5, 4.5, 7.5 and 10.5, and
  they became 2, 4, 8 and 10. (discriminating: 4.5 and 10.5 rule out rounding halves up)
- **A missing `ScaleWidth` or `ScaleHeight` leaves that side at one twip a unit,** and the other side keeps its own scale.
  The container then reads its client size there, 3000.
- **The client size is what's inside the border:** the bordered box, 3060 twips outside, gave the same ends.
- **A form follows the same rule as a PictureBox,** origin and negative extents included.

**A Label's saved position is in twips, whatever the scale.** The Label beside each Line was saved with the same numbers as
the Line's first end, and read those numbers back in twips: 10, 5 in the first box is 10 twips by 5, which read
0.3333333, 0.08333334 in its scale. Only the Line is saved in its container's units.

**Not measured:** `ScaleWidth = 0`; what VB6's IDE writes for these files; a Line in a UserControl's own designer.

### A scale saved as 0, a UserControl's own surface, and what the IDE writes (2026-12-25, #7556, `/make`, native and p-code, and IDE, SP6)

**The questions.** What the section above left: a saved `ScaleWidth` or `ScaleHeight` of 0; a Line and a control on a UserControl's own surface, when that has a User scale; and what VB6's IDE writes for such files.

**The probe.** VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run unelevated on a Windows 10 guest's console on
2026-12-25 (hexide-vb6), en-GB, 96 dpi. A Line saved at 10, 5 to 60, 45 beside a Label, in a PictureBox of
3000 by 3000 twips and on a form of 6000 by 4005, one project for each row. Native and p-code logged the same lines.

**A side saved as 0 is as if its line were missing:** one twip a unit, and the other side keeps its own scale.

| Saved scale | The PictureBox reads | The Line, in twips |
|---|---|---|
| 0, 0, **0** × 50 | 3000 × 50 | 10, 300 to 60, 2700 |
| 0, 0, 100 × **0** | 100 × 3000 | 300, 5 to 1800, 45 |
| 0, 0, **0 × 0** | 3000 × 3000 | 10, 5 to 60, 45 |
| 10, 20, **0** × 50 | 10, 20, 3000 × 50 | 0, -900 to 50, 1500 |
| `ScaleMode = 3`, `ScaleWidth = 0` | 200 × 200, pixels | 150, 75 to 900, 675 |
| `ScaleWidth = 0`, `ScaleHeight = 0`, and no `ScaleMode` | 3000 × 3000, and `ScaleMode` 1 | 10, 5 to 60, 45 |

- **No row raised an error,** and the form went by the same rule. (discriminating: the first row; rules out a refusal, and the control's size as the scale's)

**A UserControl's own surface follows the PictureBox's rule.** Six UserControls of 3000 by 3000 twips in their `.ctl`, each holding a Line in the scale's units, and a CommandButton saved at 600, 750, 900 × 450:

| Its saved scale | The button's `Left`, `Top`, `Width` × `Height` inside | Its scale, placed at 3000 × 3000 | at 1500 × 3000 | at 3000 × 6000 |
|---|---|---|---|---|
| 0, 0, 100 × 50 | 20, 12.5, 30 × 7.5 | 100 × 50 | 50 × 50 | 100 × 100 |
| 10, 20, 100 × 50 | 30, 32.5, 30 × 7.5 | 100 × 50 | 50 × 50 | 100 × 100 |
| 0, 100, 100 × **−100** | 20, 75, 30 × 15 | 100 × −100 | 50 × −100 | 100 × −200 |
| `ScaleMode = 0` and nothing else | 600, 750, 900 × 450 | 3000 × 3000 | 1500 × 3000 | 3000 × 6000 |
| 0, 0, **0** × 50 | 600, 12.5, 900 × 7.5 | 3000 × 50 | 1500 × 50 | 3000 × 100 |
| pixels | 40, 50, 60 × 30 | 200 × 200 | 100 × 200 | 200 × 400 |

- **Its units stay the size they are in the `.ctl`.** Placed half as wide, the scale reads half as much, and nothing inside moves. (discriminating: the second placing; rules out stretching the saved scale over the new size)
- **A position there is saved in twips, and read and written in the scale's units.** `Cb.Left = 20` and `Cb.Top = 30` in the third put it at 600, 2100 in twips. The Line's ends are saved in the units, as in a PictureBox.
- **So a form, a PictureBox and a UserControl's surface go by one rule.** Controls *placed in* a ControlContainer UserControl are the exception, in twips, as the section below has them.

**What the IDE writes.** The nine PictureBoxes, a form and a `.ctl` were opened in the designer, a comment was added in the code, and Ctrl+S saved them:
- **A Line's ends are written in the container's units, to three decimals,** as they read: 1, 3 to 5, 7 in the 2000 × 2000 scale came back as 1.333, 2.667 to 5.333, 6.667. On a form whose height VB6 had made 4005, 90 became 90.012.
- **A scale saved as 0, or left out, is written with the number it reads:** `ScaleWidth = 3000`.
- A Label's place is written in twips, as it was.

**Not measured:** a PropertyPage's surface; a UserControl's scale changed by its own code before it's sized.

### Controls placed in a ControlContainer UserControl are in twips, whatever its scale

**The question.** A control on a form can sit inside a UserControl whose `ControlContainer` is True, and that UserControl can
have a scale of its own. Which unit are the control's `Left` and `Top` in?

**The probe.** The same project's Form4 placed two ControlContainer UserControls of 3000 × 3000 twips. HU's own scale is
User, 10, 20, 100 × 50, and HP's is pixels. Each holds a CommandButton saved at 600, 750, 900 × 450, a Label and a Line.
The program read them, then again after the UserControl set its own `ScaleMode = 1`, after its own
`Scale (10, 20)-(110, 70)`, and after the form moved the button to 1200, 300.

| Step | HU's button | On screen, inside HU | HU's Line |
|---|---|---|---|
| as loaded, User scale | 600, 750, 900 × 450 | 40, 50, 60 × 30 pixels | 300, 2000 to 1500, 2500 |
| ScaleMode 1 | the same | the same | the same |
| `Scale (10, 20)-(110, 70)` | the same | the same | the same |
| `Left = 1200`, `Top = 300` | 1200, 300, 900 × 450 | 80, 20, 60 × 30 pixels | the same |

HP gave the same numbers at every step. **So the UserControl's scale plays no part:** positions, sizes and a Line's ends in
it are saved, read and assigned in twips.

### On a form with its own scale, saved between whole pixels (2026-12-25, #8132, `/make`, native and p-code, SP6)

**The question.** A form saved at 3007 twips opens 201 pixels wide, though 3007 is 200.47. Does a Line on a user scale work its ends out from the saved size or from the whole pixels it opened at? PR #8446 changes the form, and PR #8360 places the Line.

**The probe.** VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run unelevated on a Windows 10 guest's console on
2026-12-25 (hexide-vb6), en-GB, 96 dpi. Four forms with `ScaleMode = 0` and `ScaleWidth = 100`, each
with twelve vertical Lines at the `X1` in the first column. The rows of the window were read with `GetPixel`, and each cell is the first column of pixels that isn't the background. Native and p-code logged the same lines.

| `X1` | `ClientLeft` 64, `ClientWidth` 3007: opens at 201 | 68, 3008: opens at 200 | 60, 3000: 200 | 60, 3015: 201 |
|---|---|---|---|---|
| 10 | 20 | 20 | 20 | 20 |
| 25 | 50 | 50 | 50 | 50 |
| 50 | 101 | 100 | 100 | 101 |
| 75 | 151 | 150 | 150 | 151 |
| 80 | 161 | 160 | 160 | 161 |
| 85 | 171 | 170 | 170 | 171 |
| 90 | 181 | 180 | 180 | 181 |
| 95 | 191 | 190 | 190 | 191 |
| 97 | 195 | 194 | 194 | 195 |
| 98 | 197 | 196 | 196 | 197 |
| 99 | 199 | 198 | 198 | 199 |
| 99.5 | 200 | 199 | 199 | 200 |

- **It's worked out from the whole pixels the form opened at:** `X1` × 201 ÷ 100 or × 200 ÷ 100, to the nearest pixel, in all 48. The saved size, 200.47 or 200.53 pixels, gives another answer in 15 of them.
  (discriminating: 3007 at `X1 = 50`, column 101; rules out 100.2)
- **So 3007 gives what 3015 gives, and 3008 what 3000 gives.**
- **`X1` read afterwards has gone to whole twips of the width the form opened at.** On the forms of 201 pixels, 3015 twips, 50 is 1507.5 twips, and it read 50.01658, which is 1508. On the others, 3000 twips, it read 50.

**Not measured:** a horizontal Line; a Shape; a scale with an origin or a negative size.
