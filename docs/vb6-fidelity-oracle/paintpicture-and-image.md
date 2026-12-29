## PaintPicture, and what a form's and a PictureBox's Image is (2026-12-25, #992, `/make`, native and p-code, SP6, Windows 10)

**The question.** `PaintPicture` puts a picture, or a part of one, on a form or a PictureBox: stretched, mirrored, or combined with what's
there. Which pixel of the picture does each pixel get? What do the operations do? And what does a program hold when it holds an `Image`,
once something else is drawn?

**The probe.** 48 form programs, each built both ways, in a guest at 96 dpi. `src` is a borderless PictureBox of 8 by 6 pixels, each with a colour of
its own, and `pic` is one of 24 by 20 on white, both with AutoRedraw. Each call is `pic.PaintPicture src.Image, …` in `ScaleMode` 3 after a `Cls`.
`Point` then reads all 480 pixels back, and each is written as the letter of the pixel it came from. **Native and p-code logged the same lines
throughout.**

This adds to [the drawing methods' page](the-drawing-methods-line-pset-circle-cls-and-point.md), which has the size of an `Image` (#991).

### Which pixel goes where

The rule below was fitted to 276 calls. It then gave all 480 pixels right for 160 random ones made afterwards, positions and sizes from -20 to
40 and halves among them. All 435 calls that differ are a test's data:
[calls.txt](../../IDE/HexIDE.Runtime.Integration.Tests/TestData/PaintPicture/calls.txt).

1. **Every place and size becomes a whole number of pixels by itself,** a half going to the even one: 2.5 is 2 and 3.5 is 4. So a width of 0.5 is 0.
2. **What's left out:** X2 and Y2 are 0. Width2 is what's left of the picture from X2, so -2 makes it two wider. Width1 is Width2.
3. **What lies outside the picture is cut off,** first where the source begins and then where it ends, and the target gets shorter with it. Each cut is
   scaled by Width1 / Width2 as they were given, and rounded, a half to the even one.
4. **Each pixel of the target shows the source pixel under its own middle.** 8 columns on 12 are `011233455677`, on 5 `02457` and on 1 `4`.
   Nothing is blended.
5. **A negative size mirrors.** `8, 0, -8, 6` covers columns **1 to 8**, not 0 to 7: a mirrored run goes from its first pixel down. A negative
   Width1 and a negative Width2 together don't mirror.
6. **One pixel is lost where a mirrored source begins at the picture's own width.** `0, 0, 8, 6, 8, 0, -8, 6` is the usual way to flip a picture. It draws
   `7654321`, seven columns, and leaves the last one alone. Beginning at 7 draws the same.

**Error 5, "Invalid procedure call or argument",** is for a size that is or comes down to 0: `0, 0, 0, 6`, a Width1 of 0.4, a part of the picture of no
width, one wholly before its beginning (`-10, 0, 4, 6`), or so little of it that the target rounds to 0. A part wholly past its end
(`20, 0, 4, 6`) draws nothing and raises nothing. Mirrored, it's the other way round.

**In any scale:** X1, Y1, X2 and Y2 count from `ScaleLeft` and `ScaleTop` of the target, **the source's too.** With `ScaleLeft = 5`, X2 5 is the
picture's first column. An axis that runs the other way turns a given Width1 round, so `Scale (0, 20)-(24, 0)` needs a negative Height1 for a picture
that stands up. Without a Height1 it stands up either way.

**CurrentX and CurrentY stay** where they were.

### The operation

**Only its third byte counts.** `vbSrcCopy`, &HCC0020, is CC. So 0, 1, 13 and &H42 are all black, and -1 is white. The byte is Windows' ternary
operation. Bit 4p + 2s + d of it is the result where the brush's bit is p, the source's s, and the target's d. All 21 tried fit it. With the source
&H336699 on &H0F55C3 and a brush of &HFF8001:

| Opcode | Result | Opcode | Result |
|---|---|---|---|
| `vbSrcCopy` | 336699 | `vbMergePaint` | CFDDE7 |
| `vbSrcPaint` | 3F77DB | `vbPatCopy` | FF8001 |
| `vbSrcAnd` | 034481 | `vbPatPaint` | FFDDE7 |
| `vbSrcInvert` | 3C335A | `vbPatInvert` | F0D5C2 |
| `vbSrcErase` | 302218 | `vbDstInvert` | F0AA3C |
| `vbNotSrcCopy` | CC9966 | &H00AA0029 | 0F55C3, untouched |
| `vbNotSrcErase` | C08824 | &H00990066 | C3CCA5 |
| `vbMergeCopy` | 330001 | &HFF0062 | FFFFFF |

- **The brush is FillColor,** with FillStyle 0. With FillStyle 1, the default, there's none, and an operation that needs one does nothing at all:
  `vbPatCopy`, `vbPatPaint`, `vbPatInvert` and `vbMergeCopy`. With 2 to 7 `vbPatCopy` draws the hatch.
- **DrawMode, DrawWidth and ForeColor have no part in it.**

### Pictures of each kind

- **An icon** draws only its own pixels, stretched and mirrored by the same rule. An operation given with one is **error 5**, `vbSrcCopy` included.
- **A GIF's see-through colour is painted as the colour it is.** A PictureBox shows its background through the same picture, and so does that box's `Image`.
  The obvious guess was that `PaintPicture` would leave those pixels out too.

| Statement | Error |
|---|---|
| an empty picture, `src.Picture`; a PictureBox or a form itself, whose Picture is empty | 481 Invalid picture |
| `Nothing`; 0, `"x"`, Empty or Null for the picture | 91; 13 |
| X1 of `"x"`; Width1 or Opcode of Null; X1 1E+10; Opcode 1E+12 | 13; 13; 6; 6 |
| through `Object`: one or two arguments, or eleven; `x = o.PaintPicture(p, 0, 0)` | 450; 438 |

X1 may be `"2"` or True, and 40000 draws nothing. `CallByName(pic, "PaintPicture", VbMethod, p, 10, 0)` draws and returns Empty.

### Image is the drawing itself

- **`src.Image Is src.Image`,** and one held in a variable goes on showing what's drawn: after `Set p = src.Image`, a `PSet` on `src` shows in `p`.
- **Some things start another Image,** and `p` keeps what it had: `Cls`, `BackColor =` (the same colour too), `Set src.Picture =` anything, and a box that
  grows. Its size, its Handle and `Is` go with it.
- **These don't:** `Refresh`, CurrentX, ScaleMode, BorderStyle, a smaller box and back, `Visible = False`, AutoRedraw off and on.
- **A Picture made from it is a copy.** After `Set pic.Picture = src.Image`, neither `PSet` nor `Cls` on `src` changes `pic`, and
  `pic.Picture Is src.Image` is False.
- **Its own Image paints nothing** on a form or a box with AutoRedraw, without an error: `pic.PaintPicture pic.Image, 4, 0`. With AutoRedraw off it raises nothing.
  `pic.PaintPicture pic.Picture, 10, 0` paints.
- **It never has what was drawn with AutoRedraw off.** Such a box's Image is its background and its Picture.
- **`SavePicture src.Image`** writes 24 bits a pixel: 310 bytes for 10 by 8.
- **`o.Image = p`** and `Set o.Image = p` are 383, "'Image' property is read-only".

### A new Picture wipes what's drawn

`Set pic.Picture = p` takes away every mark, those beside the picture as well, and leaves CurrentX and CurrentY. The same picture again does it, and
so do `Nothing`, `LoadPicture()` and a form's own Picture. `Cls` then clears to the Picture, and **`Point` reads the Picture's pixels**.

**Not measured:** a picture with a palette of its own on a display with 256 colours; a metafile; two boxes on one form that paint each other's Image
with AutoRedraw off; `PaintPicture` in a UserControl beside an empty picture, which is on [its page](a-usercontrols-own-members.md).

### In HexIDE (#992)

All of it runs but these: a hatched brush, an icon's inverting pixels (#6662) and a metafile (#6526) are refused, and so is an Image's Handle. A form's own
`Picture` is measured below (#8883). `DrawingMethodsTests.Pictures.cs` runs the programs and `calls.txt` the calls.

## A form's own Picture (2026-12-25, #8883, `/make`, native and p-code, SP6, Windows 10)

**The question.** Is a form's `Picture` what a PictureBox's is?

**The probe.** One form, 200 by 60 pixels, white, `ScaleMode` 3, `AutoRedraw` True, saved with a bitmap of 16 by 12. 64 statements in five groups. After each, the
program logged `Err.Number`, the value, and a checksum of 6,000 pixels read with `Point`. Both builds logged the same.

**Yes, in every statement:**

| Statement | What it does |
|---|---|
| the saved picture | at the top left, at its size. `Type` 1, `TypeName` "Picture", not Nothing |
| `Line`, `Cls`, `BackColor =` | the drawing lies over it, `Cls` brings it back, and the new BackColor goes round it |
| `Set Me.Picture = p`, `Me.Picture = p`, both bare too | shown, the drawing wiped, CurrentX and CurrentY as they were. After `Set`, `Me.Picture Is p` |
| `= LoadPicture()`, `Set … = Nothing` | an empty Picture, `Type` 0, and not Nothing |
| `Set Me.Picture = Me.Image` | keeps the drawing: `Cls` doesn't take it away any more. As wide as the screen, as the form's Image is |
| `Set Me.Picture = Me.Icon` | `Type` 3, drawn with its see-through pixels |
| `o.Picture =` 5, 0, "x" or Empty, through an Object | 13 |
| `Set o.Picture =` a Font or the form | 481, and the picture stays |
| `CallByName(o, "Picture", …)` | reads it and sets it |

Early-bound, `Me.Picture = 5` doesn't build: "Type mismatch".

**Not measured:** an MDI form's Picture, whether assigning one raises `Paint`, and what a user sees with `AutoRedraw` False.

## On a UserControl it's the same as on a PictureBox (2026-12-25, #5515, `/make`, native and p-code, SP6, Windows 10)

**The question.** Do `Print`, `TextWidth`, `TextHeight`, `PaintPicture`, `Image` and `Picture` do on a UserControl what they do on a borderless PictureBox?

**The probe.** One form with both, each 70 by 60 pixels, white, `AutoRedraw` True and in the default font. The same 115 statements ran on `UserControl.` inside the
control and on `pic.` on the form. After each, the program logged `Err.Number`, the value, CurrentX, CurrentY, and a checksum of all 4,200 pixels read with `Point`.

**All 115 logged the same line on both,** in both builds. They cover:

- the sizes of six texts in two fonts, and the error 6 of one that's too wide;
- `Print` with `;`, `,`, `Tab` and `Spc`, past each edge, before and after `Cls`, and with `FontTransparent` False;
- `ScaleMode` 1 and 4, and two scales of the program's own, one of them upside down;
- `PaintPicture` stretched, mirrored, cut out, with four operations, with error 5 and with error 481;
- `Image` before and after `Cls`, `Picture = Image`, `Set Picture = Nothing`, and the defaults of the properties around them.

**Not measured:** a UserControl with `AutoRedraw` False, a border, or a see-through background.
