## Save As onto a file the project already uses (2026-12-25, #8584, IDE, SP6)

**The question.** A project has `Module1.bas` and `Module2.bas`. What does VB6 do when Module1 is saved with Save As and `Module2.bas` is chosen?

**The probe.** VB6's IDE, SP6 (6.00.9782), a fresh vb6.exe for each case, in a Windows 10 guest's console session through the agent on 2026-12-25 (hexide-vb6), en-GB, 96 dpi. Module1, or `Form1`, was given a comment line, and *File, Save Module1.bas As...* was
answered with the full path of the file in the table. The file sizes and hashes were read before, after the last box, and after a Ctrl+S and *Save Project*.

| Saved as | What VB6 shows | After it |
|---|---|---|
| `Module2.bas`, the project's other module | *Confirm Save As*, Yes and No. After Yes, a box with OK and Help: **"'C:\...\Module2.bas' already exists in project"** | **no file has changed** |
| the same, with unsaved changes in Module2 | the same two boxes | the same |
| `Form2.frm`, from `Form1` | the same two boxes, naming `Form2.frm` | the same |
| `Module2.bas`, and No to *Confirm Save As* | the Save As dialog again; Esc closed it | the same |
| `Module1.bas`, its own file | *Confirm Save As* alone | saved |
| `Other.bas`, a file on disk that the project doesn't use | *Confirm Save As* alone | saved there, and *Save Project* then lists Module1 as `Other.bas` |

- **VB6 refuses it, in one box that names the file.** There is no Yes in that box. (discriminating: the last row; rules out a refusal for any file that exists)
- **The refusal comes after *Confirm Save As*,** which is Windows' own question about a file that exists.
- **OK ends the Save As.** The dialog doesn't come back. The module still has its own file: the next Ctrl+S and *Save Project* wrote the comment to `Module1.bas`, or `Form1.frm`, and the other file got nothing of it.

**Not measured:** a file another project of the group uses, which [has a page of its own](a-file-shared-by-two-projects-of-a-group.md); the same file by another path, such as a short name; the box's Help.

**In HexIDE,** by #8584, run on main `5fd5af169`: three questions, none of which says that Module2 uses the file, and a fourth if Module2 has unsaved changes. After Yes to each, both modules use `Module2.bas`.
