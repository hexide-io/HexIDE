## A pasted RichTextBox's Enabled line on save (2026-12-08, #6384, design-time, IDE, SP6)

**Asked because** HexIDE keeps a RichTextBox's missing `Enabled` line missing when it re-saves a loaded form (#6384).
That is a chosen divergence: VB6 SP6 writes `Enabled` on every save of a RichTextBox, even at its default
([the RichTextBox's saved files](in-box-controls-the-richtextbox.md)). What VB6 writes for a pasted copy of such a box,
or of a disabled one, wasn't measured.

**The probe.** VB6 SP6's IDE (VB6.EXE 6.00.9782, English), a fresh vb6.exe for each case, the project loaded from disk.
- **The form:** a Standard EXE whose `Form1` held one RichTextBox, `RichTextBox1`, with only `Height`, `Left`,
  `TabIndex`, `Top`, `Width`, `_ExtentX`, `_ExtentY` and `_Version = 393217`. It had no `TextRTF` line. In case 2 it
  also had `Enabled = 0 'False`; in cases 1 and 3 it had no `Enabled` line.
- **The paste:** Shift+F7 opened the designer and a click selected the box. Then Ctrl+C and Ctrl+V (cases 1 and 2), or
  Ctrl+X and Ctrl+V (case 3).
  - Cases 1 and 2 asked "You already have a control named 'RichTextBox1'. Do you want to create a control array?",
    answered No.
  - Case 3 asked nothing: no dialog was among the IDE's windows after the paste.
- **The save:** Ctrl+S, then the saved `.frm` was read back.

| Case | The box copied or cut | Its saved `Enabled` line | The pasted box | Its saved `Enabled` line |
|---|---|---|---|---|
| 1 | no `Enabled` line, copied | `Enabled         =   -1  'True` | `RichTextBox2` | `Enabled         =   -1  'True` |
| 2 | `Enabled = 0 'False`, copied | `Enabled         =   0   'False` | `RichTextBox2` | `Enabled         =   0   'False` |
| 3 | no `Enabled` line, cut | none: the cut removed it | `RichTextBox1` | `Enabled         =   -1  'True` |

**What the rows settle:**
- **A paste copies the box's Enabled.** A disabled box's copy is disabled (case 2).
- **A box with no `Enabled` line is saved with `Enabled = -1 'True`,** the original and its copy alike (cases 1 and 3),
  as every save of a RichTextBox writes it.
  - **Corrected 2026-12-09 (#6582):** not every save. Each box here was read without an `Enabled` line, which is
    when VB6 writes it. A box read with `Enabled = -1 'True` is saved without the line, so the line alternates. See
    [A RichTextBox's Enabled line alternates](a-richtextboxs-enabled-line-alternates.md#a-richtextboxs-enabled-line-alternates-from-save-to-save-2026-12-09-6582-ide-sp6).
- **A cut and paste keeps the box's name** and asks nothing, since no other control holds the name (case 3).

**Also seen:** each pasted box landed at `Left = 0` and `Top = 0`. A copy took the next `TabIndex`, 1, and the cut
box kept its 0. Every saved box gained a `TextRTF` citation into the new `Form1.frx`: the original's at `0000` and the
copy's at `0082`, and the cut box's at `0000`.

**Not measured:** a paste into another form or project, into a control array, or of a box that already had `TextRTF`.

**In HexIDE.** HexIDE chooses not to follow case 1's original row. It keeps a loaded box's missing `Enabled` line
missing (#6384), so after a paste the original still saves with no `Enabled` line. VB6 adds the line at any save,
not only after a paste. Both files load the box as enabled. The pasted copies follow the rows above.
