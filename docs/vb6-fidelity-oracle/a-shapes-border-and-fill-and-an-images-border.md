## A Shape's border and fill, and an Image's border (2026-12-26, #8907)

**The question.** Which pixels does a Shape light in VB6, for every `Shape`, `BorderStyle`, `BorderWidth` and `FillStyle`? And what does
`BorderStyle` do to an Image?

**The probes:**
- **Drawn:** two forms with 167 Shapes and two with 39 Images, made with `/make` and run on the Windows 10 guest's console at 96 DPI. The
  window's picture was read pixel by pixel.
- **Where a pattern begins:** three forms that moved themselves to six places on the screen, drew again and read their own pixels with
  `GetPixel`.

**A Shape is what the drawing methods draw,** with the pen, the dashes and the hatches of
[the page on them](pens-dashes-hatches-and-arcs-pixel-by-pixel.md):
- **A Rectangle** covers its `Width` by `Height`, in pixels, its last ones included. **An Oval** is a `Circle` in the same box.
- **A Square, a Circle and a Rounded Square** are as wide and as high as the shorter side, in the middle.
- **`BorderStyle` 2 to 5** are 18 on and 6 off; 3 and 3; 9, 6, 3, 6; and 9, 3, 3, 3, 3, 3. In a Rectangle they're counted from the top right
  corner to the left, down, along the lower side and up again.
- **From `BorderWidth` 2 on it isn't dashed.** Half of the width is outside the Shape: `BorderWidth \ 2` at the left and the top, and
  `(BorderWidth − 1) \ 2` at the right and the bottom. A Rectangle's corners are square.
- **`BorderStyle` 6,** Inside Solid, keeps all of it inside. If it's wider than the Shape, it fills it.
- **`BorderStyle` 0:** the fill is a pixel narrower and lower than the Shape.
- **`BackStyle` 1:** `BackColor` fills the Shape, and also the gaps of the dashes and of the pattern. With `FillStyle` 0 it isn't seen.

**A rounded one's corner** is a quarter of an ellipse. Its size is the shorter side `\ 4`, as
[measured before](a-rounded-shapes-corners.md), times the outline's width or height in proportion to the Shape's. So an Inside Solid border of
8 pixels round a Shape 31 high leaves a corner of 7 × 23 / 31. The outline runs in sixteenths of a pixel. That gives every rounded Shape
to the pixel but one, where a single pixel differs. A Circle of 2 by 2 differs in one as well.

**Where a pattern begins depends on the form:**

| | The upright lines are in the columns | The level ones in the rows |
|---|---|---|
| A form with `AutoRedraw`, and a Frame | 4, 12, 20 and so on | 3, 11, 19 |
| A form without it, which was made with its client area at 60, 23 on the screen | 0, 8, 16 | 2, 10, 18 |
| The same, made at 3, 22 | 7, 15, 23 | 1, 9, 17 |
| A PictureBox, which was made at 191, 36 | 3, 11, 19 | 7, 15, 23 |

So it's 4 and 3 plus the place on the screen where the window was made. Moving the form and drawing again changes nothing.

**An Image:**

| | `Appearance` 1 | `Appearance` 0 |
|---|---|---|
| `BorderStyle` 1 | the sunken edge, 2 pixels | one line, 646464 |
| Its size after `Set Picture`, for a picture of 48 × 32 | 52 × 36 | 50 × 34 |

- **The picture goes inside the border,** also with `Stretch`. An Image without a picture shows its border alone.
- **`BorderStyle` set in code makes it 2 wider and 2 higher, whichever border it is,** and 2 smaller again for 0. So a sunken border covers
  the picture's last 2 pixels. This is only with a picture and without `Stretch`. Setting the value it has does nothing.
- **The next `Set Picture`, or `Stretch` turned on and off, makes it fit.**
- **`Appearance` set in code** changes the border and not the size.

**In HexIDE:** all of this except these:
- **A pattern always begins at 4 and 3 of the form,** as with `AutoRedraw`. The rest goes by where the window happened to be.
- **`DrawMode` is ignored,** and every Shape is drawn as with 13, Copy Pen.
- **A picture with `Stretch` is smoothed.** VB6 leaves out or repeats pixels.
- **At another scaling than 100%** each of these pixels is a larger one, as in a `Circle`.
