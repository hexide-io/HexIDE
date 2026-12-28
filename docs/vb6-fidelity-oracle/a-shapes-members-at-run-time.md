## A Shape's members at run time (2026-12-24, #8351, #8006, `/make`, native and p-code, SP6)

One form with two Shapes and a Line, none with a saved property but its place. `Sub Main` loads it, assigns, and writes each
answer to a file. Then it shows the form and reads pixels with `GetPixel` on the form's own DC, on the guest's console at
96 dpi. **Native code and p-code gave the same 266 lines.**

**What a Shape holds with nothing set,** and the type each member reads as, early and late bound alike:

| Member | Reads | Type |
|---|---|---|
| `BackColor` | `&H80000005`, the window colour | Long |
| `BackStyle` | 0 | Integer |
| `BorderColor` | `&H80000008` | Long |
| `BorderStyle` | 1 | Integer |
| `BorderWidth` | 1 | Integer |
| `DrawMode` | 13 | Integer |
| `FillColor` | 0 | Long |
| `FillStyle` | 1 | Integer |
| `Shape` | 0 | Integer |

The obvious guess for `BackColor` is the button colour, as a Label's and a Frame's is. It's the window colour.

**What each takes.** A refused value leaves the old one:

| Member | Taken | Error 380 |
|---|---|---|
| `BackStyle` | 0, 1 | -1, 2, 1.5, True |
| `BorderStyle` | 0, 2, 6 | -1, 7 |
| `BorderWidth` | 1, 2, 20, **8192** | 0, -1, **8193**, 32767 |
| `DrawMode` | 1, 13, 16 | 0, 17 |
| `FillStyle` | 0, 1, 7 | -1, 8 |
| `Shape` | 0, 5 | -1, 6 |
| the three colours | `vbRed`, `&H80000005`, `&H80000018`, `&H1000000`, `&H2000000`, `&H2FFFFFF` | -1, `&H80000019`, `&H8000001E`, `&H3000000`, `&H7FFFFFFF` |

- **A Line's `BorderWidth` takes 8193 and 32767,** run in the same program. A Shape's stops at 8192.
- **A fraction is rounded half to even, and then the range is checked.** `BorderStyle`, `BorderWidth`, `DrawMode`, `FillStyle`
  and `Shape` take 2.5 as 2. `BackStyle` takes 0.5 as 0 and refuses 1.5. A colour takes 255.6 as 256.
- **A String that holds a number is that number:** `FillStyle = "3"`, `BackStyle = "1"`, and `"255"` for a colour. `"x"` is
  error 13.
- **`Empty` is 0,** tried on `BackStyle` and the colours.
- **`Null` is error 94 on `Form1.Shape1` and error 13 through an `Object` variable.**
- **Too large is error 6:** 32768 into `BackStyle`, `BorderWidth` and `FillStyle`, and 4294967295# into a colour.
- **A Line's `BorderColor`, `BorderStyle` and `DrawMode` gave the Shape's answers,** early bound.

**Setting one changes no other.** After each of eleven assignments the nine members were read, and only the assigned one had
changed. `BorderStyle = 3` with `BorderWidth = 5` keeps both.

**What's drawn.** `Shape1` is 40 by 40 pixels at (40, 20) on a form whose background is `F0F0F0`. Each step follows the one
above. The colours here are RRGGBB, along the row y = 40:

| Step | x = 40 | x = 41 | x = 42 | x = 60 | (41, 21) |
|---|---|---|---|---|---|
| as saved | 000000 | F0F0F0 | F0F0F0 | F0F0F0 | F0F0F0 |
| `FillStyle = 0`, `FillColor = vbRed` | 000000 | FF0000 | FF0000 | FF0000 | FF0000 |
| `FillColor = vbBlue` | 000000 | 0000FF | 0000FF | 0000FF | 0000FF |
| `BackStyle = 1`, `BackColor = vbGreen` | 000000 | 0000FF | 0000FF | 0000FF | 0000FF |
| `FillStyle = 1` | 000000 | 00FF00 | 00FF00 | 00FF00 | 00FF00 |
| `BackStyle = 0` | 000000 | F0F0F0 | F0F0F0 | F0F0F0 | F0F0F0 |
| `BorderColor = vbRed`, `BorderWidth = 3` | FF0000 | FF0000 | F0F0F0 | F0F0F0 | FF0000 |
| `BorderStyle = 0` | F0F0F0 | F0F0F0 | F0F0F0 | F0F0F0 | F0F0F0 |
| `FillStyle = 0` | 0000FF | 0000FF | 0000FF | 0000FF | 0000FF |
| `BorderStyle = 1`, `DrawMode = 7` | 0FF0F0 | 0FF0F0 | F0F00F | F0F00F | 0FF0F0 |
| `DrawMode = 13`, `Shape = 3` | FF0000 | FF0000 | 0000FF | 0000FF | F0F0F0 |
| `Visible = False` | F0F0F0 | F0F0F0 | F0F0F0 | F0F0F0 | F0F0F0 |

- **The fill covers the background colour.** `BackColor` shows only where the fill doesn't draw.
- **With no border, the fill reaches the edge** the border had covered.
- **`DrawMode = 7` combines each pixel with what's under it,** the border's red and the fill's blue separately.
- `Refresh` on the Shape and on the Line raises nothing.

**Not measured:** the hatched fills, a Shape in a Frame or a PictureBox, `DrawMode` over another control, and any scaling
but 96 dpi.
