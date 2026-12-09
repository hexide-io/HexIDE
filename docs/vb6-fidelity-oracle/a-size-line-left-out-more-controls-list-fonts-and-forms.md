## A size line left out: more controls, list fonts and forms (2026-12-09, #6229, IDE, SP6)

**Asked because** #6229 lists the shapes that #6152's probe didn't reach. See
[A control or a form with a size line left out](a-property-named-twice-and-a-measurement-vb6-cant-set-in-a-frm.md#a-control-or-a-form-with-a-size-line-left-out-2026-12-03-6152-and-6147-ide-sp6).
HexIDE gives VB6's values only for the shapes measured there.

**The probe.** VB6 SP6's IDE (VB6.EXE 6.00.9782, English), a fresh vb6.exe for each case, the project loaded from disk.
- **The steps:** Shift+F7, then a click at `Left = 360`, `Top = 240`, then Ctrl+C and Ctrl+V.
  - "You already have a control named 'Command1' ..." was answered No.
  - Then Ctrl+S, and the saved `.frm` was read back.
  - In z2 the click missed `Command1` and nothing was pasted, but Ctrl+S still rewrote the file.
- **No run:** unlike #6152's probe, these are the values VB6 saved, not ones a run read.
  - That probe found the two the same on a twips form.
  - No message box appeared at load.

**z1: controls on a twips form,** with `ClientWidth = 9000`, `ClientHeight = 6000` and `Command1`.
- **The combos and lists** had `Width = 1710` and no `Height` line.
- **The file-system and Data controls** had neither line.
- **Each ListBox and the Simple Combo** had a Font block of its own.

| Control | Lines left out | VB6 saved |
|---|---|---|
| ComboBox, `Style = 2` (Dropdown List), the form's MS Sans Serif 8.25 | `Height` | `Height = 315` |
| ComboBox, `Style = 1` (Simple Combo), Arial 12 | `Height` | `Height = 390` |
| ListBox, Small Fonts 6.75 | `Height` | `Height = 390`: 60, and two rows of 165 |
| ListBox, Small Fonts 5.25 | `Height` | `Height = 420`: 60, and three rows of 120 |
| ListBox, Small Fonts 3.75 | `Height` | `Height = 420`: 60, and four rows of 90 |
| ListBox, Times New Roman 18 | `Height` | `Height = 465`: 60, and one row of 405 |
| DriveListBox | `Width`, `Height` | `Width = 1200`, `Height = 480` |
| DirListBox | `Width`, `Height` | `Width = 1200`, `Height = 480` |
| FileListBox | `Width`, `Height` | `Width = 1200`, `Height = 480` |
| Data | `Width`, `Height` | `Width = 1140`, `Height = 240` |

- **The four ListBoxes fit the rule the 14 earlier fonts follow:** 480 less 60, in whole rows, at least one.
  - **The rows** are the plain rows [A checkbox ListBox's row height](a-checkbox-listboxs-row-height.md) measured:
    11, 8, 6 and 27 pixels, which is 165, 120, 90 and 405 twips at 15 twips a pixel.
  - **420 holds** 2, 3, 4 and 1 of them.
- **The Simple Combo's 390** compares with the 315 it took in MS Sans Serif 8.25 in #6152's probe.
  - Each is 8 pixels more than a ListBox row in that font, 13 and 18 pixels.
  - That's two fonts, so it isn't a rule yet.
  - **Both are the edit box heights** [A Simple Combo's Height, by font](a-simple-combos-height-by-font.md) measured
    in those fonts, 21 and 26 pixels. A Simple Combo saved at 400 loaded at that height in both.
- **The Dropdown List's 315** is the Dropdown Combo's, in the same font.
- **The file-system controls took 1200 by 480,** the size most intrinsic classes took in #6152's probe.

**z2 and z3: forms with no `ClientWidth` or `ClientHeight` line.** Each also had `ClientLeft = 60`, `ClientTop = 345`,
`Caption`, `LinkTopic` and `StartUpPosition = 3`, and no `Scale` lines.

| Case | The form also had | VB6 saved `ClientLeft`, `ClientTop`, `ClientWidth`, `ClientHeight` |
|---|---|---|
| z2 | `ScaleMode = 3` (Pixel), and `Command1` in pixels | 120, 465, 4560, 3015, with `ScaleWidth = 304` and `ScaleHeight = 201` |
| z3 | `Left = 1200`, `Top = 1200`, `Width = 6000`, `Height = 5000` | 1320, 1665, 5760, 4410 |

- **A pixel form takes a twips form's values** (z2). Its `Scale` lines are the same area in pixels: 304 × 15 = 4560,
  and 201 × 15 = 3015. `Command1` kept its lines.
  - **Corrected 2026-12-09:** they weren't pixel lines. A `.frm` holds a control's lines in twips whatever the
    form's `ScaleMode`, so `Command1` was 145 by 89 twips at 24, 16, which is why the click missed it. See
    [the controls on these two form shapes](a-size-line-left-out-controls-on-a-pixel-form-and-a-form-with-outer-lines.md#a-size-line-left-out-controls-on-a-pixel-form-and-on-a-form-with-outer-lines-2026-12-09-6229-ide-sp6).
- **The outer lines set the window, and the client area is that window less its frame** (z3).
  - **The frame:** 120 at each side and the bottom, and 465 at the top: the sizable frame from the *Other window shapes* rows in #6152's section.
  - **The arithmetic:**
    - 1200 + 120 = 1320 and 1200 + 465 = 1665;
    - 6000 − 240 = 5760;
    - `Height = 5000` is 333 whole pixels, 4995, and 4995 − 465 − 120 = 4410.
  - **So that section's rule generalizes.** The window defaults to 4800 by 3600 at 0, 0, which is what every earlier form
    with a size line left out got, and the file's outer lines replace that default.
- **Both dropped the file's `ClientLeft` and `ClientTop`,** as #6152's forms did.
- **Neither saved an outer `Left`, `Top`, `Width` or `Height` line.**

**Not measured:**
- the OLE container, in-box ActiveX controls, and UserControls;
- controls on a UserControl, PropertyPage or MDIForm, and those roots themselves;
- a Simple Combo or Dropdown List in other fonts;
- a ScaleMode other than 1 or 3;
- a form with only some of the four outer lines;
- a single refused line, such as `Height = 1,5`;
- a run of any of these.

**In HexIDE,** read at main `0d051025f`, not run:
- **The controls:** `FormDeserializer.ApplyMissingControlSize` gives none of z1's values but the Simple Combo's.
  - It has no row for the Dropdown List or the file-system controls.
  - **The Data control isn't modelled.** Its block is carried as the text it was read as, so a missing line stays
    missing.
  - **The Simple Combo:** it sets the `Width` but not the `Height`. The whole-rows snap that follows (#1655) then takes
    the missing `Height` to the edit box, 26 pixels, which is VB6's 390. `MissingFormSizeTests` pins that row.
  - **Corrected 2026-12-09,** read at main `7f6fff745`: this section first said HexIDE gave none of z1's values,
    reading `ApplyMissingControlSize` alone. That missed the Simple Combo's snap after it, and that the Data control
    never reaches it.
  - `ListBoxRowHeights.DefaultHeightTwips` declines the four fonts. Their rows came from loaded heights, and their
    defaults weren't measured until now.
- **The forms:** `UsesMeasuredMissingSizes` is false for a form with a `ScaleMode` other than twips, or with an outer
  `Left`, `Top`, `Width` or `Height` line. So neither z2 nor z3 gets VB6's client area.
