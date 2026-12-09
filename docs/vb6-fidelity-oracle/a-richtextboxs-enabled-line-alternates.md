## A RichTextBox's Enabled line alternates from save to save (2026-12-09, #6582, IDE, SP6)

**Asked because** two sets of VB6 saves seemed to disagree about a RichTextBox's `Enabled` line (#6582).
- **#6384's boxes read without an `Enabled` line** were saved with `Enabled = -1 'True`:
  [A pasted RichTextBox's Enabled line](a-pasted-richtextboxs-enabled-line.md).
- **#6570's and #6571's 34 boxes** were all saved with no `Enabled` line.
- **The confound:** the earlier rows mixed two differences.
  - Every box read without an `Enabled` line was copied, cut, or deleted and restored: #6384's cases 1 and 3, 3
    boxes in #6515's probes and 1 in #6520's. All 6 gained the line.
  - The 34 boxes read with `Enabled = -1 'True` were left alone, and none kept it.
  - So either the line in the file or what happened to the box could explain both sets.

**The probe.** VB6 SP6's IDE (VB6.EXE 6.00.9782, English), a fresh vb6.exe for each case, the project loaded from disk.
- **The form:** `Form1` held `Command1` and a `RichTextLib.RichTextBox` (RICHTX32.OCX 1.2, `_Version = 393217`),
  `RichTextBox1`.
  - The box had only `Height`, `Left`, `TabIndex`, `Top`, `Width`, `_ExtentX`, `_ExtentY` and `_Version`, plus, in
    case e2, `Enabled = -1 'True`.
  - It had no `TextRTF` line.
- **The steps:**
  - Shift+F7, then a click on the control at `Left = 360`, `Top = 240`, then Ctrl+C and Ctrl+V.
  - "You already have a control named ... Do you want to create a control array?" was answered No.
  - Then Ctrl+S, and the saved `.frm` was read back.
- **Case e3** loaded e1's saved project as VB6 wrote it, `Form1.frx` included, and repeated the steps.

| Case | `RichTextBox1` as read | Control copied | `RichTextBox1`'s saved `Enabled` line | The pasted copy's |
|---|---|---|---|---|
| e1 | no `Enabled` line | `Command1` | `Enabled         =   -1  'True` | (a CommandButton) |
| e2 | `Enabled = -1 'True` | `RichTextBox1` | none | `RichTextBox2`: none |
| e3 | e1's saved block: `Enabled = -1 'True` and `TextRTF` | `Command2` | none | (a CommandButton) |

In e3 the click landed on `Command2`, which e1's paste had put at `Left = 0`, `Top = 0`, over that point.

**Two more cases, later the same day,** with the same rig. In e4 the box was cut with Ctrl+X rather than copied.

| Case | `RichTextBox1` as read | Control selected | Steps | `RichTextBox1`'s saved `Enabled` line |
|---|---|---|---|---|
| e4 | `Enabled = -1 'True` | `RichTextBox1` | Ctrl+X, Ctrl+V | none |
| e5 | `Enabled = 0 'False` | `Command1` | Ctrl+C, Ctrl+V, No | `Enabled         =   0   'False` |

- **e4:** no dialog appeared after the paste.
  - The box came back as `RichTextBox1`, at `Left = 0`, `Top = 0`.
  - It took `TabIndex = 1`, and `Command1`, read at 1, was saved at 0.
- **e5:** `Command2` was pasted at `Left = 0`, `Top = 0`, and the box was left alone.

**The rule these rows fit,** with the 40 earlier boxes:
1. **A box read without an `Enabled` line is saved with `Enabled = -1 'True`** (e1, and the 6 earlier boxes).
2. **A box read with `Enabled = -1 'True` is saved with no `Enabled` line** (e2, e3, e4, and the 34 earlier boxes).
3. **A pasted copy follows its source:** a copy of a box read with the line was saved without it (e2), and a copy of
   one read without it was saved with it ([#6384's case 1](a-pasted-richtextboxs-enabled-line.md)).
   - **A cut box follows it too:** one read with the line was saved without it (e4), and one read without it was
     saved with it (#6384's case 3).
4. **So VB6's own re-saves alternate.** e1's file gained the line, and the same file, loaded again, lost it (e3).
   Whether the box was copied made no difference.

**Also:**
- **A box read with `Enabled = 0 'False` kept it** in #6384's case 2, where it was also copied. The first run didn't
  measure it uncopied; e5 did, and the box kept it there too.
- **Every saved box gained a `TextRTF` citation** into a new `Form1.frx`, whether or not its line changed. In e3,
  where the file already had one, it stayed at `0000`.

**Resisted explanation:** why a line read at its default value is dropped while a missing one is written. Both
load as an enabled box. The rows show the alternation, and no rule I'd defend says why.

**What was overturned:**
- **The earlier pages' "every save":**
  [the RichTextBox's saved files](in-box-controls-the-richtextbox.md) and #6384's page both said VB6 writes `Enabled`
  on every save. That holds only for a box read without the line.
- **#6582's own guess:** the issue expected copying the box to be what mattered. It made no difference, in e2 or in
  #6384's rows.

**Not measured:**
- `Enabled = -1 'True` elsewhere among the box's own lines (it was after `_Version` in every case);
- a cut box read with `Enabled = 0 'False` (this list first named an uncopied one, which e5 measured);
- a RichTextBox on a UserControl, or in a control array.

**In HexIDE,** read at main `0d051025f`, not run:
- **HexIDE keeps the line as read, both ways** (`RichTextBoxPersistence.Write`):
  - a box read without it saves without it, #6384's chosen divergence;
  - a box read with `Enabled = -1 'True` saves with it, where VB6 drops it.
- **A pasted copy saves its source's value,** or True if the source had no line. For a copy of a box read with
  `Enabled = -1 'True`, VB6 writes no line. #6582 tracks that row.
  - **A cut box is rebuilt the same way** when it's pasted (`FormEditViewModel.PasteControls`, read at main
    `7f6fff745`). So e4's box saves its line, where VB6 drops it, and #6582 tracks that row too.
