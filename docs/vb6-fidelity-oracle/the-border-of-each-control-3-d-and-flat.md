## The border of each control, 3-D and flat, read from the screen (2026-12-23, #7123, `/make`, native and p-code, SP6)

**The question.** Which colours is a control's border drawn in, and how many pixels is it?

**The probe.** A form with a cyan background holds one of each control 3-D and one with `Appearance` 0, and one UserControl set to it in code. After a second, `GetPixel` on the screen read six
pixels at each side of each control's window, from one outside it. A Label has no window and wasn't read. Colours are RRGGBB. The guest's system colours: button shadow A0A0A0, dark shadow
696969, light E3E3E3, highlight FFFFFF, window frame 646464, active border B4B4B4.

| Control | 3-D: left, going in | 3-D: right, going in | Flat, on every side |
|---|---|---|---|
| PictureBox | `A0A0A0` `696969` | `FFFFFF` `E3E3E3` | `646464` |
| UserControl, `BorderStyle` 1 | `A0A0A0` `696969` | `FFFFFF` `E3E3E3` | `646464` |
| TextBox | `A0A0A0` `696969` | `FFFFFF` `E3E3E3` | `646464` |
| ListBox | `A0A0A0` `696969` | `FFFFFF` `E3E3E3` | `646464` |
| FileListBox | `646464` `A0A0A0` `696969` | `646464` `FFFFFF` `E3E3E3` | `646464` |
| DirListBox | `A0A0A0` `696969` | `FFFFFF` `E3E3E3` | `646464` |
| Frame | `A0A0A0` `FFFFFF` | `FFFFFF` `A0A0A0` | `646464` `FFFFFF` |

The top is as the left and the bottom as the right, but for a Frame's, whose top line is lower, beside its caption.

- **A 3-D border is two pixels:** button shadow then dark shadow at the left and top, highlight then light at the right and bottom.
- **A 3-D FileListBox has one more round it,** in the window frame's colour. That's the third pixel its mouse X and Y count from (#8228).
- **A flat border is one pixel of the window frame's colour.** A Frame's has a white line inside it.
- **A UserControl's is a PictureBox's,** both ways.

**In HexIDE** a flat PictureBox's border is drawn in the button shadow colour, and a 3-D FileListBox has no outer line. A UserControl had no border at all before #7123.
