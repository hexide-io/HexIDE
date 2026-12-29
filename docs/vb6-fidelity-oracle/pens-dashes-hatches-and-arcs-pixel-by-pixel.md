## Pens, dashes, hatches and arcs, pixel by pixel (2026-12-25, #988, SP6)

**The question.** [The drawing methods page](the-drawing-methods-line-pset-circle-cls-and-point.md) and
[the circles page](circles-arcs-sectors-and-thick-pens-pixel-by-pixel.md) hold grids for a few pens and shapes, and say of several that no
rule is defended. Which pixels does a program get for any line, box, circle, arc or sector, with any DrawWidth, DrawStyle, DrawMode and
FillStyle?

**The probe:**
- **The box:** a borderless PictureBox of 70 by 60 pixels, `ScaleMode` 3 and `AutoRedraw` True, in session 0.
- **Each case:** `Cls`, the whole box filled with &H336699, ForeColor &H55AA0F, FillColor &H0F55AA and BackColor &HC0E0FF. Then the pen, one
  statement, and every pixel read back with `Point`.
- **1,683 cases,** two of them drawn twice. 640 were random: a shape, its places, sizes, angles and aspect, sometimes with a fraction, and the pen. 338 were
  small or odd boxes, circles and arcs. 150 were arcs whose two ends lie close together, 150 arcs with one negative angle, 207 arcs that begin
  or end on an axis or beside one, and 200 were drawn on the form itself, 60 of them with one angle or two plain ones.
- **42 circles and arcs** in six scales whose units differ across and down, and **56 late-bound statements** on 14 kinds of object.
- **The builds:** `/make`, native code and p-code. Every case was the same in both.

**How the rules were found.** VB6 draws with Windows' GDI, so the same shapes were drawn with GDI's documented calls on Windows Server 2025,
and GDI's outlines were read back with `GetPath`. Each rule below was fitted there and then held against VB6's own pixels. 320 of the random
cases were made after the rules were settled.

**How well they hold:** 1,498 of the 1,683 are right in every pixel, and 165 more but for 1 to 4 of them. What's off is nearly all curves with a
wide pen:

| Drawn | Cases | Right in every pixel | Off by 1 to 4 | The most |
|---|---|---|---|---|
| Lines and points, any pen | 224 | 224 | | |
| Boxes, thin or wide | 344 | 342 | 2 | 3 |
| Boxes with DrawStyle 6 and a wide pen | 67 | 63 | 1 | 24, where the pen is as wide as the box |
| Circles, ellipses, arcs and sectors, DrawWidth 1 | 507 | 505 | 1 | 9, a dash moved by one |
| Circles and ellipses, wide pen | 116 | 98 | 13 | 12 |
| Arcs and sectors, wide pen | 299 | 175 | 116 | 12 |
| The same four with DrawStyle 6 and a wide pen | 126 | 91 | 32 | 16 |

Of the 320 made afterwards, 288 are exact. **A form draws the same** as a box. The 22
grids of arcs and sectors that no rule was found for before ([#4771](https://github.com/hexide-io/HexIDE/issues/4771)) come out right, all of them.

**Three of the rules came only from asking for more of one kind:**
- The random cases held two arcs with one negative angle that were off. In 150 of that kind the rule for the others was right 41 times, and the
  one below 104 times.
- Arcs with one angle left out were wrong, until the missing end was read as 0.
- No random angle is π. Every arc that began or ended at π or 3π/2 was off by one pixel, until the diamond below got two of its corners.

### Where a circle's box and an arc's ends lie

- **A place is a Single before it becomes a whole twip,** and a half goes to the even one: 30.7 pixels are 460.5 twips, so 460, and `CurrentX` is
  30.66667 afterwards. As a Double it would be 460.500011 and round up. All 2,554 places of lines, points and circles here go by that, and so does
  a radius: 10.9 pixels are 164 twips.
- **The half-axes are whole twips, and a half goes to the even one.** The radius is the longer one, as measured before. `Circle (37, 34), 5, , ,
  , 0.3` has 75 × 0.3 = 22.5 twips down, kept as **22**, and radius 15 has 67.5, kept as **68**. The box runs from the centre less the half-axis
  to the centre plus it, each side rounded to a pixel by itself.
- **An arc's end is found on whole pixels.** With the box's pixels counted in, the middle is `(left + right) \ 2` and the half-axis
  `(right - left + 1) \ 2`. The ray goes from the middle to the pixel at that half-axis times the angle's cosine and sine, rounded.
- **Two ends on one pixel** draw no curve, when the start is the smaller angle:

  | Statement, at (35, 30) with radius 7 | Drawn |
  |---|---|
  | `, , 1, 1.02` | one pixel, as `PSet` would |
  | `, , 0, 6.283185` | **one pixel, on the right, and not a circle** |
  | `, , -5.43, -5.45` and `, , -0.0001, -6.283` | the radius alone |
  | `, , 1, 1` and `, , 1.02, 1` | the whole circle |
  | `, , -1, -1` | the whole circle and the radius |

- **An angle left out is 0,** the end as well as the start. So `, , 1` goes from 1 round to the right, and `, , 0` and `, , 6.283185` alone are whole
  circles, where `, , 0, 6.283185` is a dot.
- **With one angle negative** the arc is an open one, unfilled, and a line goes from the middle to that end. As every line does, it leaves out
  its last pixel. **Such an arc is a pixel smaller** where its box is an odd number of pixels across or down: it goes evenly round the middle
  pixel, `(left + right) \ 2`, so its right side is at twice that less the left. The line starts at that middle too, and not at the centre's own
  pixel.
- **In a scale whose units differ, the radius counts in the units across,** and a circle is still round: `Scale (0, 0)-(140, 20)` on this box and
  `Circle (70, 10), 5` reach 2.5 pixels each way. Angles aren't turned round in a scale that runs backwards.
- **A circle of one pixel's box** lights nothing with DrawWidth 1, the pen's own dot with a wider one, and nothing with DrawStyle 6. An arc there
  lights what `PSet` lights.

### Lines and curves one pixel wide

Everything is worked out in sixteenths of a pixel.

- **A curve is four Bezier quarters,** each control point at 0.5523 of the half-axis: rounded up across and down along, in sixteenths. A part of
  a quarter has its points at 4/3 of the tangent of a quarter of its angle.
- **Each quarter is drawn as straight pieces.** It starts as one. A piece is halved while the curve leaves it by more than half a pixel, and
  doubled again after a step where it doesn't and the count left is even. Its ends are rounded to a sixteenth.
- **A pixel is lit** where a piece crosses its row or its column, nearest to the pixel's middle, and a half goes up or to the left. An end lights its
  pixel if it lies inside the diamond around the pixel's middle, half a pixel each way, and a piece's own last end never does. The diamond has
  its right and its bottom corner, and not the other two or its edges.

This is what the circles page's outlines show. The guess before was an ellipse rounded pixel by pixel. That was right at a few radii only.

### Wider pens

- **A pen of 2 to 6 isn't round.** Its corners, in sixteenths from its middle, are these and their opposites:

  | DrawWidth | Corners |
  |---|---|
  | 2 | (8, -16), (-8, -16), (-16, 0) |
  | 3 | (8, -24), (-8, -24), (-24, -8), (-24, 8) |
  | 4 | (8, -32), (-8, -32), (-24, -24), (-32, -8), (-32, 8), (-24, 24) |
  | 5 | (8, -40), (-8, -40), (-24, -32), (-32, -24), (-40, -8), (-40, 8), (-32, 24), (-24, 32) |
  | 6 | (8, -48), (-8, -48), (-24, -40), (-40, -24), (-48, -8), (-48, 8), (-40, 24), (-24, 40) |

- **From 7 on it's a circle** of that width, in straight pieces as above. A pen of 7 to 11 has 8 corners, 12 has 12, and 13 has 16.
- **A line is the outline of the pen moved along it,** filled. The two corners farthest to its sides are rounded to half a pixel, and the
  others at its ends lie a sixteenth nearer. Where pieces meet, the pen's corners go round the outside, and the outline passes through the
  meeting point on the inside.
- **A pixel is in** when its middle is inside the outline or on its left or top edge. So a thick line is a pixel shorter on one side of a pair.
- **A curve's first and last piece** take their sides from the way the curve sets out and arrives, not from the piece. **With a fill they
  don't:** `Circle (37, 33), 22` with DrawWidth 2 lights 280 pixels with FillStyle 1, and 285 with FillStyle 4.
- **`PSet` is a line to the pixel below.** That's why a thick point is one row taller than it's wide.
- **A thick box has square corners.** It reaches DrawWidth \ 2 pixels out to the left and up, and (DrawWidth - 1) \ 2 to the right and down. A box of
  no height or width loses its last pixel along, and its corners.

### DrawStyle

- **A dash starts at the shape's first pixel and runs on round it.** A box is drawn from its top right corner, round by the left. A circle starts at
  its right and goes counter-clockwise, and an arc at its start.
- **5, invisible, draws the fill alone,** and that's smaller:
  - **a box** with a solid fill in DrawMode 13 is filled inside its edge. In another mode, or hatched, it's filled from its left and top edge on,
    and up to its right and bottom one;
  - **`BF` fills with black,** and not with the colour named;
  - **a circle's** box is a quarter of a pixel larger to the left and the top, and three quarters smaller to the right and the bottom.
- **6, inside,** makes a circle half a pen smaller on each side. A pen wider than the shape fills it with ForeColor, and draws nothing of an arc.
  In a box as wide as the pen, Windows leaves pixels out that no rule here gives.

### DrawMode with a fill

- **A thin outline is drawn over the fill,** so its pixels take both. **A thick one isn't:** the fill leaves out what the edge covers, and each pixel
  is changed once. A box's fill leaves its edge out at any width.
- **A box of no height or width is drawn there and back** with DrawWidth 1, so with `vbXorPen` it's gone again.

### What a gap shows: FontTransparent, one step late

The page before found that a dash's and a hatch's gaps are BackColor with `FontTransparent` False, and show what's beneath with True. **An
assignment isn't taken up at once.** In 106 cases of one assignment and one more statement, then a hatched box:

| Between `FontTransparent =` and the box | The gaps |
|---|---|
| nothing | as before the assignment |
| `Cls` | the new value |
| `BackColor =` | the new value |
| `AutoRedraw = False: AutoRedraw = True` | the new value |
| `PSet`, `Line`, `Circle`, `Print`, `Point`, `TextWidth`, `Refresh`, `DoEvents`, `hDC` | as before |
| DrawWidth, DrawStyle, DrawMode, FillStyle, FillColor, ForeColor, ScaleMode, CurrentX, FontSize, FontBold, Font, each assigned | as before |

`FontTransparent` itself reads the new value all along.

### Late-bound

`o.PSet`, `o.Line` and `o.Circle` through an Object, a Variant or a Control **read their arguments first**, from left to right, and then ask the
object:

| `o` holds | Err.Number |
|---|---|
| a form or a PictureBox | 0, and it's drawn |
| Nothing | 91 |
| Empty, a String, a number | 424 |
| a TextBox, a CommandButton, an Image, a class of the project, a Collection | 438 |

**Not measured:** a hatched brush in `PaintPicture`.
