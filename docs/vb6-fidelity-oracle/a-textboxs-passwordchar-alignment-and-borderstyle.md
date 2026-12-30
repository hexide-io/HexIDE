## A TextBox's PasswordChar (2026-12-25, #8898, `/make`, native and p-code, SP6)

**The question.** What does code read from a password box and may set on it, what do Copy and a double-click do there, and does a
box with several lines hide its text too?

**The probe:**
- **The software:** VB6 SP6 (6.00.9782), in the Win10 guest's console session at 96 DPI, without a common-controls manifest. Built with
  `/make`, native code and p-code. Every line and every picture of the two was the same.
- **The form:** 29 text boxes in MS Sans Serif 8.25, 90 pixels wide. Its pictures are its own `BitBlt` copies.
- **The keys and clicks** are messages sent to the box: `WM_COPY`, `WM_CUT`, `WM_PASTE`, `WM_CHAR` and `WM_LBUTTONDBLCLK`. So nothing here says
  what Ctrl+C or a real double-click does.

**Saved in the form** as `PasswordChar = "*"`:

| | Reads |
|---|---|
| `Text1.PasswordChar` | `"*"`, a String. Without the line, `""` |
| `Text1.Text`, `Text1`, `Text1.SelText`, `Len(Text1.Text)` | the real text and its length |

**Set in code.** The box had `*` and its third to fifth characters selected. The selection stayed in every row, no row raised `Change`, and the
window stayed the same one.

| `Text1.PasswordChar =` | Error | Reads then |
|---|---|---|
| `"*"`, `" "`, `Chr(149)`, `Chr(10)` | none | the character |
| `""`, `vbNullString`, `Empty`, `Chr(0)` | none | `""`, and the text shows again |
| `5` | none | `"5"` |
| `ChrW(&H25CF)`, a black circle that code page 1252 doesn't have | none | `"?"` |
| `"ab"`, `12`, `True`, a Date | 380 | as before |
| `Null` | 94 | as before |
| `Nothing` | 91 | as before |
| An array | 13 | as before |

A form saved with `PasswordChar = "ab"` doesn't load, and `/make` stops.

**What the box does:**

| | An ordinary box | With `PasswordChar` |
|---|---|---|
| `WM_COPY` with six characters selected | the clipboard has them | the clipboard keeps what it had |
| `WM_CUT` | they're cut | nothing is cut, and the clipboard keeps what it had |
| `WM_PASTE` | pastes | pastes |
| A double-click in the first word of `secret one` | selects `secret ` with its blank | selects all ten characters |
| `WM_CHAR` with a q | `KeyPress` 113, and the text gets a q | the same |

- **A box with `MultiLine` True hides its text too,** each line by itself. We had expected the setting to do nothing there,
  from memory of the documentation.
- **Each character is drawn as the password character in the box's own font,** six `*` for `secret`. A disabled box draws them grey.
- **`Alignment` 1** puts them on the right.

## A TextBox's Alignment and BorderStyle (2026-12-25, #8901, `/make`, native and p-code, SP6)

**The probe** is the one above. Rows and columns count from the control's own edge, and the text is `12.50` in a box of 90 × 19 pixels.

**Where the text is drawn.** The number of free pixels between the text's dark pixels and the control's edge:

| Border | Left, `Alignment` 0 | Right, `Alignment` 1 | Above |
|---|---|---|---|
| `BorderStyle` 1, `Appearance` 1 (3D) | 4 | 3 | 5 |
| `BorderStyle` 1, `Appearance` 0 (Flat) | 3 | 2 | 4 |
| `BorderStyle` 0, either `Appearance` | 1 | 0 | 2 |

- **`BorderStyle` 0 draws no border at all.** The box is a rectangle in its back colour.
- **`Alignment` 2** has 32 free pixels on each side in all four kinds.
- **Alignment works on one line** as with `MultiLine`, where each line is placed by itself. A vertical scroll bar narrows the room.
- **A text wider than the box** shows its beginning with each `Alignment`, as long as the caret hasn't moved.

**Set in code:**

| | Error | Reads then |
|---|---|---|
| `Alignment = 0`, `1`, `2`, `"1"` | none | the number, an Integer |
| `Alignment = 0.5`, `1.5`, `2.4`, `2.5` | none | 0, 2, 2, 2 |
| `Alignment = False`, `Empty` | none | 0 |
| `Alignment = 3`, `-1`, `300`, `True` | 380 | as before |
| `Alignment = 40000`, `3000000000#` | 6 | as before |
| `Alignment = "x"` | 13 | as before |
| `Alignment = Null`, `BorderStyle = Null` | 94 | as before |
| `BorderStyle = 0`, `1`, `"0"` | none | the number, an Integer |
| `BorderStyle = 2`, `-1`, `1.5`, `True` | 380 | as before |

- **A new `Alignment` makes the box anew,** with the text that the form was saved with, and then gives it back the one it had. `hWnd` is another one
  afterwards, and the selection goes to 0. A box with one line raises `Change` for the saved text, while `Text` reads as that, and once more if the
  one it had is another. With `MultiLine` True only the second is raised.
- **With `MultiLine` True and `Alignment` 1 or 2** the lines always wrap, and a horizontal scroll bar is gone until `Alignment` is 0 again.
- **The `Alignment` it has already** does nothing: the window and the selection stay, and there's no `Change`.
- **Setting `BorderStyle` keeps the window,** and raises no `Change`. The height stays 285 twips.
- **Neither raises `GotFocus` or `LostFocus`** when the box has the focus.
- **A border taken away in code leaves the text further right** than in a box saved without one: by 1 pixel in a 3-D box, and by 2 in a flat one.
  The 3-D box gets its text back to where it was when the border is given back, and the flat box 1 pixel further right.
