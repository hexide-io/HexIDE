## VB6's own Mover ListBox template loads its lists at whole rows (2026-12-08, #6551, IDE, SP6)

**Asked because** HexIDE's corpus round-trip test reads VB6's Template tree where a machine has one, and failed on
`Controls/Mover ListBox.frm`:
- **What it found:** the template's two ListBoxes are `Height = 1392`, and HexIDE wrote 1230, by
  [#6227's whole-row rule](a-listboxs-loaded-height-in-whole-rows.md).
- **The question:** the template is Microsoft's own file. Does VB6 keep 1392, or does it snap too?

**The probe.** VB6 SP6's IDE (VB6.EXE 6.00.9782, English) at 96 dpi.
- **The form:** the template's form section and its `.frx`, unchanged. The template's code was left out because it
  doesn't compile on its own.
- **Added:** a `Form_Activate` that wrote both lists' `Height` to a file and unloaded the form.
- **The steps:** the project loaded from disk, F5, then Ctrl+S, and the saved `.frm` was read.

| List | In the template | Read at run time | Saved |
|---|---|---|---|
| `lstAll` | 1392 | **1230** | **1230** |
| `lstSelected` | 1392 | **1230** | **1230** |

**What the rows show:**
- **VB6 snaps its own template,** as #6227's rule gives.
- **The template was saved at 12 twips a pixel:** its `ClientHeight` of 1872 and its lists' 1392 are multiples of 12.
- **At 96 dpi, 1392 twips is 92.8 pixels.** That rounds to 93, which less 4 for the border holds 6 rows of 13 in MS
  Sans Serif 8.25: 82 pixels, 1230 twips.
- **So a VB6-authored file needn't round-trip byte for byte through VB6 itself** when it was saved at another dpi.

**Also seen:** without its `.frx`, the form loaded with "Property Picture in cmdDown had an invalid file reference",
for cmdDown and cmdUp, in `Form1.log`.

**In HexIDE,** run at main `a9dceb3f3` (Debug, Windows): the corpus test writes 1230 for both lists, as VB6 does. The
test still expects 1392, which is #6551.
