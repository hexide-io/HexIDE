## A picture on a CommandButton (2026-12-25, #8896, `/make`, native and p-code, SP6)

**The question.** A CommandButton with `Style` 1 (Graphical) shows its `Picture`. Where does the picture stand beside the caption,
what happens when there isn't room, and what does a disabled or a pressed button show?

**The probe:**
- **The software:** VB6 SP6 (6.00.9782), in the Win10 guest's console session at 96 DPI, without a common-controls manifest, so
  the buttons are the classic ones. Built with `/make`, native code and p-code; every picture of the two was the same, pixel for pixel.
- **The form:** 27 and 79 buttons in the default font, MS Sans Serif 8.25, whose line is 13 pixels. The program copied its own form with
  `BitBlt` and saved the copy, and the positions below were read from that file.
- **The pictures:** solid red bitmaps of 16, 17, 32 and 64 pixels with a green first pixel and a blue last one, so that a cut or a
  shift shows; one half red, half magenta; a 32-pixel one with sixteen colours; and a 32-pixel icon whose right half is clear. They were
  given in code with `LoadPicture`, and one came from the form's `.frx`. The saved one was drawn the same.
- **Pressed** is a real mouse button held down. A `WM_LBUTTONDOWN` sent to the button only gave it the focus, which was our first try.

**Where they stand.** Rows count from the button's top edge.

| Button, W × H | Caption | Picture | The picture's columns | Its rows | The caption line's top |
|---|---|---|---|---|---|
| 40 × 40 | none | 16 | 12–27 | 11–26 | |
| 41 × 41 | none | 16 | 12–27 | 11–26 | |
| 80 × 60 | `OK` | 16 | 32–47 | 14–29 | 43 |
| 80 × 61 | `OK` | 16 | 32–47 | 15–30 | 44 |
| 80 × 60 | `OK` | 17 | 31–47 | 14–30 | 43 |
| 80 × 40 | `OK` | 16 | 32–47 | 4–19 | 23 |
| 80 × 33 | `OK` | 16 | 32–47 | 1, cut to 2–16 | 16 |
| 80 × 25 | `OK` | 16 | 32–47 | −3, cut to 2–12 | 8 |
| 80 × 80 | `OK` | 32 | 24–55 | 16–47 | 63 |
| 80 × 40 | `OK` | 32 | 24–55 | −3, cut to 2–28 | 23 |
| 60 × 80 | `Save the file now`, two lines | 16 | 22–37 | 18–33 | 50 |
| 80 × 60 | `OK` | 64 | 8–71 | −9, cut to 2–54 | 43 |
| 40 × 40 | none | 64 | cut to 2–37 | cut to 2–37 | |

**The rule that fits every row,** with *T* the caption's height, 13 pixels a line and 0 without a caption, *p* the picture's size and
*b* the border, 2 pixels:
- **The caption's top is `H − 4 − T`.** It stands at the bottom, whatever the picture's size.
- **The picture's top is `b + trunc((H − 4 − T − b − p) / 2)`,** so it's centred between the border and the caption. `trunc` rounds
  towards zero, which the negative rows need.
- **Its left is `trunc((W − p) / 2)`.**
- **What doesn't fit is cut at the border,** and the caption is drawn over the picture.

| | |
|---|---|
| `UseMaskColor` True, `MaskColor` magenta | the magenta half isn't drawn |
| `MaskColor` magenta alone | it's drawn |
| The icon | its clear half isn't drawn |
| `BackColor` yellow | the face is yellow, and the picture unchanged |
| Style 0 with a `Picture` given in code | no error, the property keeps it, and nothing is drawn |
| `Set Command1.Picture = LoadPicture()` | the caption goes back to the middle |
| With the focus | the black frame makes *b* 3, so the picture of the 80 × 60 button is at 15 and not 14. The caption doesn't move |
| Pressed | as with the focus, and then the picture and the caption are both 1 pixel further right and down |
| Pressed, with a `DownPicture` | that one instead, in the same place |

**Disabled:**
- **With a `DisabledPicture`,** that one is drawn as it is.
- **Without one, the picture is drawn in two colours.** Each pixel nearer to black than to white becomes COLOR_BTNSHADOW, A0A0A0, and
  each nearer to white becomes the button's face, F0F0F0. The sixteen colours showed where the line is: 404040, pure red, pure green
  and pure blue are dark, and 808080, yellow, cyan and magenta are light. That's a sum of the three parts of 255 on one side, and 384
  on the other.
- **The dark part has a white shadow** 1 pixel right and down, cut at the picture's own rectangle. So a picture that's dark all over
  shows none.
- **The face's colour covers the button's own.** On a yellow button the light part is a F0F0F0 rectangle.
- **The masked part and an icon's clear part** count as light.
- **The caption** is plain COLOR_GRAYTEXT, 6D6D6D, with no white shadow. A disabled button with Style 0 has the shadow.

**Not measured:** any scaling but 96 DPI; a themed button; a metafile; a picture with the button's `RightToLeft`; whether `MaskColor` counts in a
`DownPicture`.

**In HexIDE,** on main at `aac00a0f7`: a saved picture isn't drawn, and nothing says so. Giving one in code stops the program with
"Assigning a picture to Picture here is not implemented (#7123)" ([#8896](https://github.com/hexide-io/HexIDE/issues/8896)).

## A caption too wide for its CommandButton, CheckBox or OptionButton (2026-12-25, #8893, #8892, `/make`, native and p-code, SP6)

**The question.** What does VB6 do with a caption that's wider than its button?

**The probe:** the same program and the same guest. `Save file` is 41 pixels wide and `WWWWWW` 66. Each was put on buttons that
grew by one pixel, and `Save the file now`, `Unpronounceablenesses` and `"First" & vbCrLf & "second"` on single ones.

| | One line from | Wrapped lines |
|---|---|---|
| CommandButton, Style 0 and Style 1 | W = 49 for 41 pixels; W = 74 for 66 (Style 0) | centred, each by itself |
| CheckBox, OptionButton | W = 61 for 41 pixels | begin at column 18 |

- **So the text has W − 8 pixels on a CommandButton, and W − 20 on the other two.**
- **It breaks between words.** `Save the file now` is `Save the` and `file now` on a button 60 pixels wide.
- **One word that's too long is broken inside the word** with Style 0, and on a CheckBox and an OptionButton: `Unpronou`, `nceablene`,
  `sses`. **With Style 1 it isn't:** `WWWWWW` on a button of 60 to 73 pixels is one line that begins at column 4 and is cut at the
  right.
- **`vbCrLf` in a caption begins a new line.**

**From top to bottom,** with *T* 13 pixels a line:

| | The first line's top |
|---|---|
| CommandButton, Style 0 | `trunc((H − 1 − T) / 2)` |
| CommandButton, Style 1 | `trunc((H − T) / 2)` |
| CheckBox, OptionButton | `trunc((H − 1 − T) / 2)` |

- **Lines that don't fit are cut at both ends:** two lines on a CommandButton 25 pixels high begin at −1.
- **The box and the circle are centred too,** so they're beside the middle of the lines. An OptionButton 80 pixels high has its two
  lines at 26 and its circle at 33.

**Measured, and not explained:** a wrapped line on a Style 0 button stands one pixel further right than the same line with Style 1, at
nearly every width. `Save` begins at columns 10, 11, 11, 12 and 12 on buttons of 44 to 48 pixels, and at 9, 9, 10, 10 and 11 with
Style 1. A caption on one line has the same columns in both.

**In HexIDE,** on main at `aac00a0f7`: one line in all three, cut at both ends on a CommandButton and at the right on the others
([#8893](https://github.com/hexide-io/HexIDE/issues/8893)). An OptionButton's caption is at the top of the control and its circle in the middle ([#8892](https://github.com/hexide-io/HexIDE/issues/8892)).
