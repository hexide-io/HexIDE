## A form's saved client size, in whole pixels (2026-12-23, #8132, `/make`, native and p-code, SP6)

**The question.** A form's `ClientLeft`, `ClientTop`, `ClientWidth` and `ClientHeight` are saved in twips. When they aren't
whole pixels, which way does VB6 round? [A form that declares both rectangles](a-form-that-declares-both-rectangles.md)
measured 4000 giving 4005 and 2000 giving 1995, on a form that starts at a whole pixel. That fits two rules: round the
size, or round each edge.

**The probe.** One project of 20 forms with nothing on them, built with `/make` as native code and as p-code, and run at
96 DPI, where `Screen.TwipsPerPixelX` is 15. `Sub Main` loads each form, reads it, shows it, runs `DoEvents` and reads it
again. Each read logs `ScaleWidth`, `ScaleHeight`, `Left`, `Top`, `Width`, `Height`, and what `GetClientRect` gives for the
window. Every form is `ClientWidth` by the same `ClientHeight`. Native code and p-code gave the same sizes in every row.

| Form | `ClientLeft`, `ClientTop` | Size, twips | Also | Client area, pixels | After Show | The size rounded alone |
|---|---|---|---|---|---|---|
| `a` | 60, 345 | 4044 |  | **270 × 270** | the same | 270 |
| `b` | 48, 276 | 4056 |  | **271 × 271** | the same | 270 |
| `c` | 64, 352 | 3007 |  | **201 × 201** | the same | 200 |
| `d` | 68, 353 | 3008 |  | **200 × 200** | the same | 201 |
| `e` | 64, 352 | 3007 | `StartUpPosition` 0 | **201 × 201** | the same | 200 |
| `f` | 68, 353 | 3008 | `StartUpPosition` 0 | **200 × 200** | the same | 201 |
| `g` | 64, 352 | 3007 | `StartUpPosition` 2 | **201 × 201** | the same | 200 |
| `h` | 68, 353 | 3008 | `StartUpPosition` 2 | **200 × 200** | the same | 201 |
| `i` | 64, 352 | 3007 | `BorderStyle = 1` | **201 × 201** | the same | 200 |
| `j` | 68, 353 | 3008 | `BorderStyle = 3` | **200 × 200** | the same | 201 |
| `k` | 64, 352 | 3007 | `BorderStyle = 0` | **201 × 201** | the same | 200 |
| `l` | 68, 353 | 3008 | `BorderStyle = 0` | **200 × 200** | the same | 201 |
| `m` | 64, 352 | 3007 | a menu bar | **201 × 201** | the same | 200 |
| `n` | 68, 353 | 3008 | a menu bar | **200 × 200** | the same | 201 |
| `o` | no line | 4056 |  | **270 × 270** | the same | 270 |
| `p` | no line | 3008 |  | **201 × 201** | the same | 201 |
| `q` | 48, 276 | 4056 | `ScaleMode = 3` | **271 × 271** | the same | 270 |
| `r` | 60, 345 | 4000 |  | **267 × 267** | the same | 267 |
| `s` | 60, 345 | 2000 |  | **133 × 133** | the same | 133 |
| `t` | 64, 352 | 3007 | `WindowState = 1` | **201 × 201** | 0 × 0 | 200 |

`ScaleWidth` and `ScaleHeight` read those pixels times 15. On `q`, a Pixel form, they read 271.

**What the rows show:**
- **VB6 rounds each edge to a whole pixel, and the size is what's between them.** Left is `ClientLeft` ÷ 15, rounded, and
  right is (`ClientLeft` + `ClientWidth`) ÷ 15, rounded. Top and bottom go the same way.
  `(discriminating: `b`, `c`, `d`; rules out rounding the size alone)`
- **It can go either way.** `c` is 200.47 pixels wide and opens at 201. `d` is 200.53 and opens at 200.
- **A missing `ClientLeft` or `ClientTop` counts as 0,** in `o` and `p`.
- **The border, a menu bar and `StartUpPosition` don't change it.**
- **It's the saved place that counts,** and not where the window opens. Windows chose the place of every form but `e` to `h`.

**This matters for a file saved at 120 DPI,** where a pixel is 12 twips. `b` is such a form: a default `ClientLeft` of 48, and 338
pixels across. It opens at 271 pixels at 96 DPI, where its width alone is 270.4.

**`Left` and `Top` follow the rounded corner.** With `StartUpPosition` 0 and the default frame, 120 twips at the left and 465
at the top:

| Form | `ClientLeft`, `ClientTop` | `Left`, `Top` read | Corner, pixels |
|---|---|---|---|
| `e` | 64, 352 | -60, -120 | 4, 23 |
| `f` | 68, 353 | -45, -105 | 5, 24 |

**What was overturned.** #8132 first said that VB6 rounds the size to the nearest pixel.

### An edge at exactly half a pixel, and which forms the rule is for (2026-12-26, `/make`, native and p-code, SP6)

**The question.** Which way does an edge go that lies exactly between two pixels, such as `ClientLeft = 3000` with `ClientWidth = 4012.5`? Are the saved numbers rounded first? And does the rule hold for an MDI form, an MDI child, and a file with plain `Left` and `Width` lines?

**The probe.** VB6 SP6 (6.00.9782), `/make` as native code and as p-code, run on the Win10 guest's console at 96 dpi, on 2026-12-26. 639 readings of a place and a size, across and down, with fractions of .25, .4, .5, .6 and .75, left of zero too, read by `GetClientRect` and `ClientToScreen`. The two builds gave the same.

**Each saved number is rounded to whole twips first, half to even. Then each edge goes to the nearest pixel, half up:**

```text
L = roundEven(ClientLeft)          W = roundEven(ClientWidth)
left = floor(L / 15 + 0.5)         right = floor((L + W) / 15 + 0.5)
```

| `ClientLeft` | `ClientWidth` | The edges in pixels | VB6: from, wide | What it rules out |
|---|---|---|---|---|
| 3000 | 4012.5 | 200, 467.5 | 200, **267** | the edge half to even (268), half up (268) |
| 3000 | 4027.5 | 200, 468.5 | 200, **269** | half to even (268), half down (268) |
| 3000 | 4012.6 | 200, 467.507 | 200, 268 | cutting the twips (267) |
| 22.5 | 4500 | 1.5, 301.5 | **1**, 300 | half to even (2), half up (2) |
| 37.5 | 4500 | 2.5, 302.5 | **3**, 300 | half to even (2), half down (2) |
| 22.5 | 4005 | 1.5, 268.5 | 1, **267** | rounding the sum of the two (268) |
| 67 | 4007 | 4.467, 271.6 | 4, **268** | the width alone (267) |

A half twip can only become a half pixel when the twips end in .5, so a whole number of twips never lies between two pixels, and half up, half down and half to even are the same for it.

**Which forms:**

| | Size | Place |
|---|---|---|
| sizable, `BorderStyle` 0, 1 and 4, `StartUpPosition` 0 | the rule | the rule |
| an MDI form | the rule | the rule |
| an MDI child with `BorderStyle` 0, 1 or 3 | **the rule** | not from the file: each new one 26 pixels further (here, in an MDI form of 6000 by 4000 twips, the fifth starts again at 0) |
| a sizable MDI child | not from the file: Windows' own size for a child | the same |
| `Left`, `Top`, `Width` and `Height` lines in place of the Client ones | the rule, then **8 pixels off the width and 27 off the height,** whatever the border | the rule, then 4 to the right and 23 down |

The last row is a file no VB6 writes. VB6 reads it, and takes its own fixed numbers for the border and the title bar, with `BorderStyle = 0` as well.

**Not measured here:** another DPI; `BorderStyle` 2 written out, 3 and 5 for a form that isn't an MDI child; a UserControl's edges.

**In HexIDE.** An ordinary form follows the rule, whole twips first, since #8132. An MDI form, an MDI child and a file with plain
`Left` and `Width` lines don't yet.

### Not measured

- **A UserControl or a PropertyPage.**
- **What the IDE saves** for the forms whose edges and size round differently.

## Dragging a form's edge in the designer, with a menu bar and without (2026-12-24, #8376, design-time, IDE, SP6)

**The questions.** HexIDE's designer took a menu bar's height out of the form's client area, and put a dragged form's size on the grid. What
does VB6 do with each?

**The probe.** SP6's IDE (VB6.EXE 6.00.9782) at 96 DPI, one fresh vb6.exe per case, in the guest's console session through the agent. `Form1`
had `ClientWidth = 4500` and `ClientHeight = 3000`, and a CommandButton whose bottom edge was the client's. In half the cases it also had one
menu, `mnuFile`, with one item. The IDE's settings were its defaults, with the grid showing. Shift+F7 opened the designer, the real pointer
dragged one handle of the form by the distance below, Ctrl+S saved, and the saved file was read.

**The menu bar.** With the menu, the form was drawn 20 pixels taller, and the button showed whole in both.

| The handle | Dragged by, pixels | Saved, with a menu bar | Saved, without |
|---|---|---|---|
| lower middle | 40 | `ClientHeight` 3600 | 3600 |
| lower middle | 44 | 3660 | 3660 |
| lower middle | 47 | 3705 | 3705 |
| lower middle | 52 | 3780 | 3780 |
| right middle | 43 | `ClientWidth` 5145 | 5145 |
| lower right corner | 37 across, 21 down | 5055 by 3315 | not taken |

A UserControl of the same size, its corner dragged by 37 and 21: `ClientHeight` 3315 and `ClientWidth` 5055, the form's own answer.

**What the rows say:**
- **A form's size isn't put on the grid.** The client area grows by exactly the drag, 15 twips a pixel. The obvious guess was that it lands on
  the grid, as a control's does. (discriminating: 44, 47, 52, 43, 37 and 21, none a multiple of 8; rules out an 8-pixel grid)
- **A menu bar is outside the client area,** and changes nothing about what a drag saves.

**Not measured:** a menu bar of two rows, a drag that ends at a size too small for the caption, a PropertyPage, an MDI form, and another DPI.

**In HexIDE.** Followed since #8376.

## A form's saved place or size with a fraction: whole twips first, then whole pixels (2026-12-25, #7815, `/make`, native and p-code, SP6)

*(The section above, [an edge at exactly half a pixel](#an-edge-at-exactly-half-a-pixel-and-which-forms-the-rule-is-for-2026-12-26-make-native-and-p-code-sp6), was measured a day later, with 639 readings, and gives the same rule. These are 27 others.)*

**The question.** `ClientWidth = 4012.5` on a form at 3000 gave 4005 before, and its right edge is then exactly half a pixel. Does VB6 round such an edge down, or does it make the number whole before it looks at pixels?

**The probe.** VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run unelevated on a Windows 10 guest's console on
2026-12-25 (hexide-vb6), en-GB, 96 dpi. 27 forms with nothing on them, one height, and `StartUpPosition` 0. Each
was loaded, and its `ScaleWidth` and `Left` were read. Native and p-code logged the same lines.

| `ClientLeft` | `ClientWidth` | As whole twips | Left and right edge, pixels | `ScaleWidth`, pixels | `Left` read |
|---|---|---|---|---|---|
| 3000 | 4012.5 | 3000, 4012 | 200, 467 | **267** | 2880 |
| 3000 | 4027.5 | 3000, 4028 | 200, 469 | **269** | 2880 |
| 3000 | 4042.5 | 3000, 4042 | 200, 469 | **269** | 2880 |
| 3000 | 4057.5 | 3000, 4058 | 200, 471 | **271** | 2880 |
| 3000 | 4012.4 | 3000, 4012 | 200, 467 | **267** | 2880 |
| 3000 | 4012.6 | 3000, 4013 | 200, 468 | **268** | 2880 |
| 3000 | 4027.4 | 3000, 4027 | 200, 468 | **268** | 2880 |
| 3000 | 4027.6 | 3000, 4028 | 200, 469 | **269** | 2880 |
| 3000 | 4013 | 3000, 4013 | 200, 468 | **268** | 2880 |
| 3000 | 4028 | 3000, 4028 | 200, 469 | **269** | 2880 |
| 3000 | 4007.5 | 3000, 4008 | 200, 467 | **267** | 2880 |
| 3000 | 4007.4 | 3000, 4007 | 200, 467 | **267** | 2880 |
| 3000 | 4008.5 | 3000, 4008 | 200, 467 | **267** | 2880 |
| 3000 | 4022.5 | 3000, 4022 | 200, 468 | **268** | 2880 |
| 3000 | 3997.5 | 3000, 3998 | 200, 467 | **267** | 2880 |
| 7.5 | 4500 | 8, 4500 | 1, 301 | **300** | -105 |
| 22.5 | 4500 | 22, 4500 | 1, 301 | **300** | -105 |
| 37.5 | 4500 | 38, 4500 | 3, 303 | **300** | -75 |
| 52.5 | 4500 | 52, 4500 | 3, 303 | **300** | -75 |
| 7.6 | 4500 | 8, 4500 | 1, 301 | **300** | -105 |
| 22.4 | 4500 | 22, 4500 | 1, 301 | **300** | -105 |
| 22.6 | 4500 | 23, 4500 | 2, 302 | **300** | -90 |
| 3007.5 | 4500 | 3008, 4500 | 201, 501 | **300** | 2895 |
| 3022.5 | 4500 | 3022, 4500 | 201, 501 | **300** | 2895 |
| 7.5 | 4012.5 | 8, 4012 | 1, 268 | **267** | -105 |
| 22.5 | 4027.5 | 22, 4028 | 1, 270 | **269** | -105 |
| 3007.5 | 4012.5 | 3008, 4012 | 201, 468 | **267** | 2895 |

The third and fourth columns are worked out by the rule below, and the last two are what VB6 gave.

- **Each saved number becomes a whole number of twips first, and a half goes to the even one.** Then each edge goes to the nearest pixel, as the section above says. That gives all 27 rows, width and `Left`.
  (discriminating: `4012.5` beside `4027.5`, 267 and 269; rules out rounding a half edge down, up or to even without that step)
- **The fraction isn't cut off.** (discriminating: `4012.6`; rules out 4012, which gives 267)
- Of the four other rules tried on the same rows, halves of a pixel down missed 5, up 3, to even 8, and cutting the fraction off 7.

**Not measured:** `ClientTop` and `ClientHeight` with a fraction, which are taken to go the same way; the IDE.
