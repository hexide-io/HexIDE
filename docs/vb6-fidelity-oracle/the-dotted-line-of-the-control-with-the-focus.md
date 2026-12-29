## The dotted line of the control with the focus, and where a mark's caption begins (2026-12-26, #9009, `/make`, native code, SP6)

**The question.** A CommandButton, a CheckBox or an OptionButton that has the focus has a dotted line in it. Where is it, when is there none, and what
colour has it?

**The probe.** Five forms with 248 controls, run on the Windows 10 guest's desktop at 96 DPI. A program gave each control the focus with `SetFocus`, and read
all its pixels with `GetPixel` before and after. An OptionButton had `Value` True before, since the focus sets it. Some buttons were also held down with
`BM_SETSTATE`. No key was pressed, so the line is there without one.

**In a button** it's 4 pixels in from each side: in one of 80 by 25 from 4, 4 to 75, 20. That goes for a CommandButton and for a CheckBox or an OptionButton
with `Style` 1.
- **A CommandButton with `Style` 0 and no caption has none.** One space is a caption. With `Style` 1 it's there without a caption, with a picture or without.
- **It stays where it is while the button is held down,** and the caption moves by a pixel.
- **On a button that's on,** whose face has every second pixel white, the line is solid black.
- In a CommandButton of 13 by 13 pixels or less nothing of it could be told from the caption.

**Round the caption of a CheckBox or an OptionButton** it's one pixel to the left, above and to the right, and two pixels below. For a caption that's *w* wide on
*n* lines, each as high as Windows' line for the font, that's a rectangle of *w* + 2 by *n* × line + 3.
- **Without a caption there's none.**
- **A line that's broken at a space counts the space, if it fits.** `mill mi` in the default font is 14, and the space 3. In a box that gives the words 16 pixels
  the line is 14 + 2 wide, and in one that gives them 17 it's 17 + 2.
- **What would reach out of the control is drawn at its edge,** so that a box that's too low still has all four sides.
- `Alignment` 1 changes nothing but the place, which begins at 1.

**The dots** are black, and are where column + row is odd, counted from the control's corner. That was the same on BackColors of white, grey, red and yellow, and
on a black one they can't be seen. **The pixels between them** are the ground's colour, XOR the ForeColor. So with a black ForeColor they're left alone, with a red one
on F0F0F0 they're 0FF0F0, and with a white one on black they're white.

**Where the caption begins,** beside a mark at the left: **15 pixels and half the width of a `0`,** rounded down. That's 18 in the default font and up to 25 at 24
points. It fits all 72 rows, twelve fonts at five sizes and 12 points in bold. Half of Windows' average letter was the first guess and was a pixel or two off in 38 of them.

| | 8.25 | 9.75 | 12 | 13.5 | 18 | 24 | 12, bold |
|---|---|---|---|---|---|---|---|
| MS Sans Serif | 18 | 18 | 19 | 20 | 21 | 24 | 20 |
| Arial | 18 | 18 | 19 | 20 | 21 | 24 | 19 |
| Verdana | | 19 | 20 | 20 | 22 | 25 | 20 |
| Courier New | | 19 | 20 | 20 | 22 | 24 | 20 |

- **MS Sans Serif in bold begins at 19 at 8.25 points.** Windows makes its bold letters from the plain ones, and counts one more pixel for a line.
- **With `Alignment` 1 the caption begins at 2 in every font.**
- **The words have the control's width less that beginning and 2 more,** with either `Alignment`. In the default font that's the 20 pixels measured before.
  Five fonts were tried at every width round the limit.

**In HexIDE:** all of this. At another scaling than 100% a dot is one pixel of the screen.
