## A ListBox's narrowest width (2026-12-09, #6649, IDE and `/make`, SP6)

**Asked because** case z4 of
[A size line left out: controls on a pixel form and on a form with outer lines](a-size-line-left-out-controls-on-a-pixel-form-and-a-form-with-outer-lines.md#a-size-line-left-out-controls-on-a-pixel-form-and-on-a-form-with-outer-lines-2026-12-09-6229-ide-sp6)
saved a ListBox read with `Width = 114` as 135, while a ComboBox kept 114. Which widths does VB6 widen, and on which
controls?

**The probes.** VB6 SP6 (VB6.EXE 6.00.9782), in the Win10 oracle guest at 96 dpi, 15 twips a pixel.
- **The form:** twips, with every control on the form itself, saved with `Height = 1000` unless said, in the form's
  MS Sans Serif 8.25 unless said.
- **ly1, the IDE:** 22 controls. A fresh vb6.exe opened the project, another control was copied and pasted, answered
  No, and Ctrl+S saved the form, which was read back.
- **lw1, a run:** the same form, built as p-code with `/make` and run in the guest's session 0. `Form_Load` logged each
  control's Width and Height, then the same after 30 `AddItem`s and some assignments.
- **lw2, a run:** 25 more ListBoxes, for the boundary, the borders, the styles and the fonts.

**ly1 and lw1 agree on all 22 controls,** so each row is what the IDE saved and what the run read, in twips:

| Control, as read | Width, Height |
|---|---|
| ListBox, `Width` 0, 15, 60, 114 or 120 | **135**, 840 |
| ListBox, `Width` 134 | **134**, 840 |
| ListBox, `Width` 135 or 150 | unchanged, 840 |
| ListBox with no `Height` line, `Width` 60 or 114 | 135, 450 |
| ListBox, `Style = 1` (Checkbox), 114 | 135, 960 |
| ListBox, `Columns = 2`, 114 | 135, 840 |
| ListBox, `IntegralHeight = 0`, 114 | **114**, 1000 |
| ListBox, flat (`Appearance = 0`), 114 | **114**, 1000 |
| ListBox, flat, 15 | **105**, 1000 |
| DirListBox, 114 | 114, 1000 |
| FileListBox, 114 | 114, 870 |
| DriveListBox, 114, no `Height` line | 114, **480** |
| ComboBox, `Style = 0`, 114, no `Height` line | 114, 315 |
| ComboBox, `Style = 1` (Simple Combo), 114 | **390**, 960 |
| ComboBox, `Style = 2`, 114, no `Height` line | 114, 315 |
| TextBox, 114 | 114, 1000 |

**lw2, the run,** each ListBox saved at `Height = 1000`:

| ListBox | Width read |
|---|---|
| 3-D, `Width` 112, 113, 119, 121 or 127 | 135 |
| 3-D, `Width` 128 or 129 | **unchanged** |
| flat, `Width` 60, 90 or 97 | 105 |
| flat, `Width` 98 or 104 | **unchanged** |
| `IntegralHeight = 0`, `Width` 15, 60, 90 or 105, and 15 flat | unchanged |
| 3-D, `Width` 15, with `Style = 1`, `Columns = 2`, `MultiSelect = 2` or `Sorted = -1` | 135 |
| 3-D, `Width` 15, Arial 12 | **165** |
| 3-D, `Width` 15, MS Sans Serif 12 | **180** |
| 3-D, `Width` 15, Small Fonts 6.75 | 135 |
| 3-D, `Width` 15, Times New Roman 18 | **210** |

**From code, in lw1:**
- A ListBox at 150 set to `Width = 60`, `114` or `0` read 135 each time, and set back to 150 read 150.
- `Move` with a width of 30 gave 135.
- Adding 30 items changed no width.
- A TextBox read at 114, set to `Width = 60`, read **150**.

**What it says.**
- **An integral-height ListBox has a narrowest width, in whole pixels,** and a narrower width becomes it. In
  MS Sans Serif 8.25 that's 9 pixels, 135 twips, with a 3-D border, and 7 pixels, 105, flat. Style, Columns,
  MultiSelect and Sorted didn't change it.
- **The width is compared in rounded pixels.** 127 twips is 8.47 pixels, which rounds to 8, under 9, and it became 135.
  128 is 8.53, which rounds to 9, and it was kept as 128, not widened. Flat, 97 became 105 and 98 was kept.
- **The narrowest width follows the font:** with a 3-D border, 11 pixels in Arial 12, 12 in MS Sans Serif 12, 9 in
  Small Fonts 6.75 and 14 in Times New Roman 18.
- **Less the border on both sides,** that's 5 pixels in MS Sans Serif 8.25 (3-D and flat alike) and Small Fonts 6.75,
  7 in Arial 12, 8 in MS Sans Serif 12 and 10 in Times New Roman 18. That fits each font's average character width
  as I'd guess it, but I didn't read the fonts' metrics. It's a pattern in these six rows, not a rule I'd defend.
- **`IntegralHeight = 0` showed no narrowest width:** 15 twips was kept, 3-D or flat.
- **Saving and running agree.** The IDE saved what the run read for all 22 controls of ly1. A program's width for a
  3-D ListBox in MS Sans Serif 8.25 was held to the same 135.
- **The other list controls kept 114:** the Dir, File and Drive lists, and both dropdown combos. A Simple Combo at
  114 became 390, 26 pixels, a narrowest width of its own, measured in one font only.

**What resisted explanation:** the TextBox kept the 114 it was read with, but a program's `Width = 60` gave it 150.

**Also seen, for #6229:** a DriveListBox with a `Width` line and no `Height` line loaded and saved at `Height = 480`.
That issue's first probe measured only both lines missing.

**Not measured:**
- a ListBox in a Frame, a PictureBox, a UserControl or a PropertyPage;
- bold or italic faces, and fonts other than these five;
- a flat ListBox in any font but MS Sans Serif 8.25;
- the rounding boundary in any font but MS Sans Serif 8.25;
- a `Width` line that isn't whole twips;
- the Simple Combo in other fonts and at other widths;
- other dpi settings.

**In HexIDE,** main `b621f05b1`, read from the code, not run: nothing holds a ListBox to a narrowest width. The reader
snaps a form-level ListBox's loaded height to whole rows (`IDE/HexIDE.Runtime/Serialization/FormDeserializer.cs:1034-1047`),
with no step for its width, so a ListBox read at 114 most likely loads and saves 114.

## A ListBox's height with MultiSelect, and a Simple Combo's narrowest width (2026-12-22, #6665, `/make`, native and p-code, SP6)

**Asked because** #6665 needs a `MultiSelect` ListBox's loaded height, which the section above doesn't record, and
the Simple Combo's 390 above was measured at one width only. Where does a Simple Combo's width stop being widened?

**The probe, ms6665.** VB6 SP6 (VB6.EXE 6.00.9782), in the Win10 oracle guest at 96 dpi, 15 twips a pixel.
- **The form:** twips, with every control on the form itself, in the form's MS Sans Serif 8.25 with a 3-D border.
  Each ListBox was saved with `Width = 1215`, and each Simple Combo (`Style = 1`) with `Height = 960`.
- **The run:** built with `/make` as native code and as p-code, each run in the guest's console session. `Sub Main`
  loaded the form and logged each control's `Width` and `Height`, showed it and logged them again, then set one
  Simple Combo's `Width` from code seven times, reading it back each time.
- **Native code and p-code logged the same lines,** and each control read the same at load and once shown.

**The ListBoxes:**

| ListBox | `MultiSelect` | `Height` line | Height read |
|---|---|---|---|
| L0 | 0 | 1000 | 840 |
| L1 | 1 | 1000 | 840 |
| L2 | 2 | 1000 | 840 |
| L3 | 1 | 1100 | 1035 |
| L4 | 2 | 1100 | 1035 |
| L5 | 2 | 600 | 450 |
| L6 | 2 | none | 450 |
| L7, with `IntegralHeight = 0` | 2 | 1000 | 1000 |

Each read its 1215 width.

**The Simple Combos,** loaded. Each read its 960 height:

| Simple Combo | `Width` line | Width read |
|---|---|---|
| C114 | 114 | **390** |
| C374 | 374 | **390** |
| C382 | 382 | **390** |
| C383 | 383 | 383 |
| C389 | 389 | 389 |
| C390 | 390 | 390 |
| C405 | 405 | 405 |

**From code:** a Simple Combo loaded at 1215, assigned each width in turn.

| Assigned | Width read | `Err.Number` |
|---|---|---|
| `Width = 60` | 390 | 0 |
| `Width = 374` | 390 | 0 |
| `Width = 382` | 390 | 0 |
| `Width = 383` | 383 | 0 |
| `Width = 389` | 389 | 0 |
| `Width = 390` | 390 | 0 |
| `Width = 1215` | 1215 | 0 |

**What it says.**
- **At 1000, `MultiSelect` 0, 1 and 2 read the same 840.** At 1100 and 600, the `MultiSelect` lists read whole rows,
  as a plain one does: 1035 is 69 pixels, the border's 4 and five rows of 13, and 450 is 30, the border and two rows.
  With no `Height` line, L6 read the 450 a plain ListBox reads above. `IntegralHeight = 0` kept 1000.
- **A Simple Combo's width is compared in rounded pixels, as a ListBox's is.** 382 twips is 25.47 pixels, which
  rounds to 25, under 26, and became 390. 383 is 25.53, which rounds to 26, and was kept as 383, not widened.
  (discriminating: C382, C383; rules out a comparison in twips, and one in truncated pixels, each of which widens 383)
- **A program's width is held the same way:** 60, 374 and 382 read 390, and 383 and 389 were kept. No error was
  raised.

**Not measured:**
- the Simple Combo in another font, flat, or in a container;
- a `Width` that isn't whole twips;
- `Move`;
- the Dropdown Combo and Dropdown List below 114;
- a `MultiSelect` ListBox in another font, flat, or in a container.

**In HexIDE,** main `a94e884ef`, read from the code, not run:
- **The loaded-height snap** requires `MultiSelect` to be None
  (`IDE/HexIDE.Runtime/Serialization/FormDeserializer.cs:1288`), so L1 to L5 most likely keep the file's height.
- **The width step at load** is for ListBoxes only (`FormDeserializer.cs:1305-1322`), so a Simple Combo read at 114
  most likely loads 114.
- **A program's width** goes through `ControlPositions.ApplyMinimum`, whose ComboBox case is 390 for each style,
  taken with `Math.Max` (`IDE/HexIDE.Runtime/AvaloniaInterop/ControlPositions.cs:112` and `:166-167`), so 383 and
  389 most likely become 390.
