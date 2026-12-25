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

### Not measured

- **A size with a decimal point that puts an edge exactly half-way.** No whole number of twips does.
- **An MDI form, an MDI child, a UserControl or a PropertyPage.**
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
