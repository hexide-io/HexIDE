## What's kept of a drawing: a smaller box, AutoRedraw off and on, a new BackColor, an Image whose box has gone (2026-12-26, `/make`, native and p-code, SP6)

**The question.** [Turning AutoRedraw off keeps the picture it held](the-drawing-methods-line-pset-circle-cls-and-point.md), and the window repaints from it. Is it still whole after the box has been smaller for a while? What happens to it when AutoRedraw goes on again after something else was drawn, and with a new `BackColor`? And can an `Image` be used when what it came from has been removed?

**The probe.** VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run on the Win10 guest's console, unelevated, 96 dpi, on 2026-12-26 (hexide-vb6). Every order was run in a **PictureBox, a form, a UserControl and an MDI child**, each loaded afresh, 300 by 100 pixels, `ScaleMode` 3. The colours were read by `Point`, by `Image` put into another PictureBox, and from the screen. The two builds gave the same. Some reads of the screen straight after `Show` caught Windows fading the window in, and only those after `Refresh` are used here.

**1. Smaller and larger again: nothing is lost,** with AutoRedraw off or on, in all four. A red drawing 300 wide, then 150, then 300:

| | At 150 | At 300 again, before and after `Refresh` |
|---|---|---|
| the window | the left half | red all over |
| `Point(250, 50)`, AutoRedraw off | -1 | red |
| `Point(250, 50)`, AutoRedraw on | red | red |
| `Image` | **still 300 wide, and red all over** | the same |

- **What was drawn with AutoRedraw off is lost where the box was cut,** and what's kept is there instead.
- **Larger than before:** at 400, a PictureBox and a UserControl have the background in the new part, and their Image is 400 wide. A form and an MDI child have the drawing there too, if it went that far: theirs is the screen's size from the start.
- Drawn to 300 while the box is 150 wide, then made 300: a PictureBox and a UserControl have it only up to 150, a form and an MDI child all of it.

**2. AutoRedraw off, something else, AutoRedraw on again.** A blue square was kept. The four are alike:

| With AutoRedraw off | `Point` once it's on again | `Image`, and the window after `Refresh` |
|---|---|---|
| a red square drawn over it | **blue** | **blue: the red one is gone** |
| `Cls` | blue | **blue: `Cls` doesn't touch what's kept** |
| `Cls`, then a red square; a red square, then `Cls` | blue | blue |
| `BackColor =` another colour, `Set Picture = LoadPicture()` | the background | the background: what was kept is gone |

- **The window shows the red square until its next repaint,** though `Point` already reads blue. (discriminating: window red, `Point` blue, `Image` blue at the same moment)
- With AutoRedraw off, `Cls` shows the kept picture in the window at once.
- **It's the same Image afterwards:** one held from before shows what's drawn next, except after the last row.

**3. `BackColor =` over a drawing.** With AutoRedraw on or off, another colour wipes what's kept, in all four, and an Image held from before keeps its pixels.

- **The same colour again, `x.BackColor = x.BackColor`, wipes a PictureBox, and does nothing at all on a form, a UserControl and an MDI child:** the drawing stays, and a held Image goes on following it. (discriminating: the Image afterwards is background in the one and blue in the three)
- "The same" goes by the number: `&H80000005` after `vbWhite` wipes all four, though both are white.
- **A colour that's refused** (380 for `&H80000019` and -1) leaves the drawing and the held Image alone, in all four.
- With a `Picture`, another colour leaves the picture there, in all four. A drawing on top of the picture was tried with the same colour only: gone in a PictureBox, still there in the other three.

**`FontTransparent` and the gaps of a dash.** The first thing drawn settles it, and a later assignment waits. Between `FontTransparent =` and the next line:

| | PictureBox | Form, UserControl, MDI child |
|---|---|---|
| `BackColor =` another colour, `Cls`, `Set Picture =`, AutoRedraw off and on | **counts** | **counts** |
| `BackColor =` the same colour | counts | **doesn't** |
| nothing, `Refresh`, `Print`, `TextWidth`, FontBold, FontSize, ForeColor, a line in another DrawStyle, DrawWidth, DrawMode or FillStyle, ScaleMode, `Image`, `Point`, `Circle`, `PaintPicture`, smaller and back, hidden and shown, the same `FontTransparent` again | doesn't | doesn't |

Both ways round, from True to False and from False to True. If nothing has been drawn yet, `FontTransparent =` counts at once.

**4. An Image outlives what it came from.** `Set p = b.Image`, then `b` goes: by `Controls.Remove`, whether it was ever shown or not; `Unload` of a control array's element; `Unload` of the form with the box; of the form itself, with and without `Set Form = Nothing`; of the form with the UserControl; of an MDI child.

- **`p` can be shown, painted and saved in all of them,** with no error: `Set q.Picture = p`, `q.PaintPicture p, 0, 0` and `SavePicture p, file`, read back.
- **It has everything drawn up to the end,** what came after `Set p =` as well, with AutoRedraw on. What was drawn with AutoRedraw off isn't in it.
- `p.Type` is 1, and its size stays: a form's is the screen's.

**Not measured:** a window made smaller by its edge with the mouse; minimized; a UserControl in the designer.
