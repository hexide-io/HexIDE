## A form's ScaleMode lines, and what a container's controls load (2026-12-22, #7769, #7771, #7772 and #7773, `/make` and IDE, SP6)

**The question.** Four things left over from #7707, which made a fractional position load as whole twips:
- How does VB6 round the `ScaleHeight` and `ScaleWidth` it saves?
- Does a Frame's scale follow its form's?
- Are ListBoxes in a container, or under 8 pixels high, fitted to whole rows?
- What does VB6 do with a fraction that crosses a whole twip as a Single, and with a `ScaleMode` it doesn't have, can't read, or is given twice?

**The rig.** VB6 SP6 (6.00.9782) on the Win10 guest's console at 96 dpi. The IDE rows are a fresh vb6.exe, Form1's designer
opened, then Save Form1.frm As. The other rows are also `/make`, native code and p-code, read at load and converted to twips with
the container's `ScaleX` and `ScaleY`. Native code, p-code and the IDE's save agreed on every row that built.

### The scale numbers VB6 saves (IDE)

| `ScaleMode` | Client in the file | Client saved | Saved `ScaleHeight` | Saved `ScaleWidth` |
|---|---|---|---|---|
| 5 (inches) | 4410 × 6210 | the same | 3.0625 as **3.063** | 4.3125 as **4.313** |
| 5 (inches) | 4590 × 4230 | the same | 3.1875 as 3.188 | 2.9375 as 2.938 |
| 3 (pixels) | 4510 × 6205 | **4515 × 6210** | 301 | 414 |
| 2 (points) | 4511 × 6207 | **4515 × 6210** | 225.75 | 310.5 |
| 4 (characters) | 4511 × 6207 | **4515 × 6210** | 18.8125 as 18.813 | 51.75 |
| 6 (millimetres) | 4511 × 6207 | **4515 × 6210** | 79.64 | 109.538 |
| 7 (centimetres) | 4511 × 6207 | **4515 × 6210** | 7.964 | 10.954 |
| 1 (twips) | 4510.4 × 6207.5 | **4515 × 6210** | 4515 | 6210 |

Client sizes are height by width. Where a file's scale numbers had more than three decimals, the save rewrote them, though nothing
on the form was edited.

- **Three decimals at most, an exact tie rounding up:** 3.0625 and 4.3125 would be 3.062 and 4.312 if a tie went to the even digit.
- **The client is saved as whole pixels,** and the scale numbers are worked out from that. Every size tried was more than half way
  to the next pixel, so these rows don't say whether it rounds or always goes up.

### A Frame's controls

A form in each of the eight scales, holding a Frame with a CommandButton at `Left = 121.5`, `Top = 181.5`, `Width = 1201.5` and
`Height = 375.9`, one at `Left = -120.9` and `Top = -121.5`, and a plain ListBox at `Height = 652.9`.

**All eight gave the same:** 122, 182, 1202 and 376; -121 and -122; and 645. So a Frame's controls are in twips on every form, and
round as a twips form's do.

### ListBoxes in a container, and very low ones

**In a twips PictureBox and in a Frame,** both on a twips form:

| The list | 1000 | 1000.5 | 765 |
|---|---|---|---|
| plain, and with `MultiSelect` 1 or 2 | 840 | 840 | 645 |
| `Style = 1` (Checkbox) | 960 | 960 | 735 |
| `Columns = 2` | 840 | 840 | 645 |
| Small Fonts 6.75 | 885 | 885 | 720 |
| Small Fonts 5.25 | 900 | 900 | 660 |
| Small Fonts 3.75 | 960 | 960 | 690 |
| Times New Roman 18 | 870 | 870 | 465 |

**An inch and a pixel PictureBox** on a twips form gave the same values, row for row.

**In each font HexIDE has a row height for,** at `Height = 765` in a twips PictureBox and in a Frame, which agreed, and at 100
directly on a twips form:

| Font | Plain, 765 | Checkbox, 765 | Plain, 100 |
|---|---|---|---|
| MS Sans Serif 8.25, Microsoft Sans Serif 8.25, Tahoma 8.25, Verdana 8.25 | 645 | 735 | 255 |
| MS Sans Serif 9.75, Tahoma 9.75, Arial 9.75, Courier New 9.75 | 540 | 600 | 300 |
| MS Sans Serif 12 | 660 | 720 | 360 |
| MS Sans Serif 13.5 | 420 | 450 | 420 |
| Arial 8.25 | 690 | 540 | 270 |
| Arial 12 | 600 | 660 | 330 |
| Times New Roman 12 | 630 | 690 | 345 |
| Segoe UI 9 | 735 | 570 | 285 |
| Small Fonts 6.75 | 720 | 645 | 225 |
| Small Fonts 5.25 | 660 | 645 | 180 |
| Small Fonts 3.75 | 690 | 645 | 150 |
| Times New Roman 18 | 465 | 495 | 465 |

Every checkbox list at 100 became 60. A checkbox list with `Columns = 2` in MS Sans Serif 8.25 was 735 at 765 and 60 at 100.

**Directly on a twips form and on a pixel form,** at `Height` 30, 66, 100 and 119: 255 for the plain and `Columns = 2` lists, 60 for
the checkbox list, 225 in Small Fonts 6.75 and 465 in Times New Roman 18, at all four heights.

Both fit [the whole-row rule](a-listboxs-loaded-height-in-whole-rows.md) that a list on a form follows: at least one row, and none
for a checkbox list.

### A fraction that crosses a whole twip as a Single

| The form | `Left` 121.99999 | `Top` 181.9999 | `Width` 1201.99999 | `Height` 652.99999 | List 652.99999 | List 652.9999 |
|---|---|---|---|---|---|---|
| twips | 122 | 182 | 1202 | 653 | 645 | 645 |
| pixels, and inches | **121** | **181** | **1202** | **653** | 645 | **652** |

**So the value becomes a Single first, and is truncated after.** The nearest Single to 652.99999 is 653, and to 1201.99999 is 1202.
121.99999 has one of its own, just below 122.

### `Left` and `Top` that cross a whole twip as a Single (2026-12-25, #7773, `/make`, native and p-code, SP6)

**The question.** The table above has a `Width` and a `Height` that become a whole number as a Single, but its `Left`, 121.99999, doesn't. Does a `Left` that does cross go the same way?

**The probe.** VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run unelevated on a Windows 10 guest's console on
2026-12-25 (hexide-vb6), en-GB. A form in twips, one in pixels and one in inches, each saved with these controls,
and read after `ScaleMode = 1`. Native and p-code logged the same lines.

| In the file | On the twips form | On the pixel form, and on the inch form |
|---|---|---|
| a CommandButton's `Left` and `Top`, both 652.99999 | 653, 653 | **653, 653** |
| a TextBox's `Left`, 652.9999; its `Top`, 1652.99999 | 653; 1653 | **652**; 1653 |
| a CommandButton's `Left`, 652.5; its `Top`, 653.5 | 652; 654 | 652; 653 |

**The same rule: the value becomes a Single first, and is then rounded on a twips form and cut on the others.** The nearest Single to 652.99999 is 653, and 652.9999 has one of its own. (discriminating: the first two rows on the pixel form; rules out cutting the number as it's written)

### A ScaleMode VB6 doesn't have, can't read, or is given twice

A twips-sized form (4500 × 9300) with a CommandButton at `Left = 121.5` and a plain ListBox at `Height = 652.9`. Rounding gives 122
and 645, and truncating gives 121 and 652. The PictureBox rows hold the same controls on a twips form.

| `ScaleMode` | On | `/make` | IDE: `Left`, list | IDE saves |
|---|---|---|---|---|
| 1, then 5 | the form | builds: 121, 652 | 121, 652 | `ScaleMode = 5 'Inch` |
| 5, then 1 | the form | builds: 122, 645 | 122, 645 | no line |
| 5, then 5 | the form | builds: 121, 652 | 121, 652 | `ScaleMode = 5 'Inch` |
| 1, then 5 | a PictureBox | builds: 121, 652 | 121, 652 | `ScaleMode = 5 'Inch` |
| 5, then 1 | a PictureBox | builds: 122, 645 | 122, 645 | no line |
| 99 | the form | **refused** | 121, 652 | `ScaleMode = 99 'User` |
| 99 | a PictureBox | **refused** | 121, 652 | `ScaleMode = 99 'User` |
| 8, and 100 | the form | **refused** | 121, 652 | `ScaleMode = 8 'User`, `ScaleMode = 100 'User` |
| 99, then 5 | the form | builds: 121, 652 | 121, 652 | `ScaleMode = 5 'Inch` |
| 5, then 99 | the form | **refused** | 121, 652 | `ScaleMode = 99 'User` |
| `Bogus`, -1, 5.5, and `True` | the form | **refused** | 122, 645 | no line |

- **The last line decides,** and a number above VB6's own scales counts as one of them. With 99 first and 5 last, even `/make`
  accepts the form, and nothing is logged.
- **8, 99 and 100 are kept, and truncate as a user scale does.** The load logs "Line 2: Property ScaleMode in Form1 could not be set."
- **One VB6 can't read leaves the form in twips,** and that covers a negative number, a fraction and `True`. The load logs "Line 10:
  Property ScaleMode in Form1 had an invalid value."

**A probe trap:** a program that didn't build printed no rows, and the first reading of the log gave it the next program's. The
`/make` column comes from the build log.

**Not measured:** a `ScaleMode` line VB6 can't read beside a good one; numbers above 100; lists in a PictureBox in any scale but
twips, inches and pixels; a list under 30 twips high; a container inside another; and any scaling but 96 dpi.
