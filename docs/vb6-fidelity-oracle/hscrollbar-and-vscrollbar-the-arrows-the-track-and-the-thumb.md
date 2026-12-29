## HScrollBar and VScrollBar: the arrows, the track and the thumb (2026-12-26, #8906)

**The question.** How long is the thumb, where does it stand, and what does VB6 draw when there isn't room for all the parts?

**The probe:** two forms with 159 scroll bars, made with `/make` and run on the Windows 10 guest's console at 96 DPI. The window's picture
was read pixel by pixel. For the held ones the real mouse button was down when the picture was taken. In what follows *L* is the bar's
length and all numbers are pixels.

**The parts along the bar:**
- **The two buttons are 17 long,** or `L \\ 2` when *L* is less than 34. An odd *L* leaves one pixel of track between them.
- **The track is what's left.** Its length is *K* below.
- **The thumb's length is `K × LargeChange / (range + LargeChange)`,** with the range `Abs(Max − Min)`. It's rounded, a half down, and is at
  least 8.
- **With `LargeChange` 1 and a range of 32767 or more it's 17.** Those are a new bar's values. With `LargeChange` 2, or `Max` 32766, it's 8.
- **There's no thumb when it doesn't fit on the track:** *L* of 41 or less, and 50 or less with a new bar's values.
- **With `Min` equal to `Max` it's the whole track.**
- **It stands `(K − thumb) × Abs(Value − Min) / range` from the start of the track,** again with a half rounded down. A bar whose `Min` is
  the greater one goes by the same rule, so `Min` is always at the left or the top.

| *L* | `Min` | `Max` | `LargeChange` | `Value` | The thumb begins at | Its length |
|---|---|---|---|---|---|---|
| 161 | 0 | 32767 | 1 | 0 | 17 | 17 |
| 161 | 0 | 32767 | 2 | 0 | 17 | 8 |
| 161 | 0 | 32766 | 1 | 0 | 17 | 8 |
| 161 | 0 | 32767 | 3000 | 0 | 17 | 11 |
| 161 | 0 | 32767 | 32767 | 0 | 17 | 63, for 63.5 |
| 161 | −32768 | 32767 | 1 | −32768 | 17 | 17 |
| 161 | −32768 | 32767 | 20000 | −32768 | 17 | 30 |
| 161 | 0 | 100 | 1 | 50 | 76, for 76.5 | 8 |
| 161 | 0 | 10 | 10 | 3 | 36 | 63, for 63.5 |
| 161 | 0 | 3 | 1 | 1 | 49 | 32 |
| 161 | 0 | 100 | 200 | 50 | 38 | 85 |
| 161 | 0 | 1000 | 100 | 333 | 55 | 12 |
| 161 | 100 | 0 | 10 | 25 | 103 | 12 |
| 161 | −50 | 50 | 10 | 0 | 74 | 12 |
| 161 | 0 | 100 | 30000 | 50 | 17 | 127 |
| 161 | 5 | 5 | 1 | 5 | 17 | 127 |
| 60 | 0 | 100 | 10 | 50 | 26 | 8 |
| 42 | 0 | 100 | 10 | 0 | 17 | 8 |
| 41 | 0 | 100 | 10 | 0 | | none |
| 51 | 0 | 32767 | 1 | 0 | 17 | 17 |
| 50 | 0 | 32767 | 1 | 0 | | none |

**What's drawn,** with the colours by their system names:
- **A button and the thumb** have two rings of one pixel and the button's face inside them. The outer ring is 3DLIGHT (E3E3E3) at the left
  and the top and 3DDKSHADOW (696969) at the right and the bottom. The inner one is BTNHIGHLIGHT (FFFFFF) and BTNSHADOW (A0A0A0). So the two
  light ones are the other way round than on a CommandButton.
- **The track** is white. Its long sides are a BTNSHADOW line, with a line of the button's face inside it.
- **Held, a button** has one ring, BTNSHADOW on all four sides, and its arrow is 1 pixel further right and down.
- **Held, the track** has its colours inverted between the button and the thumb: 000000, 0F0F0F and 5F5F5F.
- **Disabled,** the thumb isn't there. The arrows are BTNSHADOW with a white copy 1 pixel right and down.
- **With the focus** the face of the thumb blinks: every other pixel is inverted, 0F0F0F, and then it's plain again.

**The arrows** are BTNTEXT triangles whose size goes by a square *d*: the shorter side of the button, at most 17. The square is in the
middle of the button, and what doesn't divide evenly goes to the right or the bottom. Inside it nothing follows a rule, as with a small
font. This is the triangle's length along the bar, and the row or column where the first pixel of it is:

| *d* | 5 | 6 | 7 | 8 | 9 | 10 | 11 | 12 | 13 | 14 | 15 | 16 | 17 |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Length, left and right | 1 | 1 | 1 | 1 | 2 | 2 | 2 | 3 | 3 | 3 | 3 | 4 | 4 |
| Left begins at | 3 | 3 | 3 | 3 | 3 | 4 | 4 | 4 | 4 | 5 | 5 | 5 | 5 |
| Right begins at | 2 | 2 | 3 | 4 | 3 | 4 | 5 | 5 | 5 | 6 | 7 | 6 | 7 |
| Its middle row | 2 | 2 | 3 | 3 | 4 | 4 | 5 | 5 | 6 | 6 | 7 | 7 | 8 |
| Length, up and down | 1 | 1 | 1 | 2 | 2 | 2 | 2 | 3 | 3 | 3 | 3 | 4 | 4 |
| Up begins at | 3 | 3 | 3 | 3 | 4 | 4 | 4 | 4 | 5 | 4 | 5 | 6 | 6 |
| Down begins at | 2 | 2 | 3 | 3 | 3 | 4 | 5 | 4 | 5 | 7 | 7 | 6 | 7 |
| Its middle column | 2 | 2 | 3 | 4 | 4 | 4 | 5 | 5 | 6 | 6 | 7 | 7 | 8 |

A smaller square has no arrow. The table held at every arrow of both forms.

**Not measured:** any scaling but 96 DPI, and what the thumb looks like while it's dragged.

**In HexIDE:** all of this. 147 of the 159 bars are the same as VB6's to the pixel. Four are only 4 or 6 pixels long, and
HexIDE draws those a little differently. One was drawn in another moment of the blinking, and seven stood at the window's lower edge, which
cut VB6's picture.
