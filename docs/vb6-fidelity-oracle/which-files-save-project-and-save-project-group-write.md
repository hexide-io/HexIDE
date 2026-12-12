## Which files Save Project and Save Project Group write, with members untouched or open (2026-12-12, #6711, IDE, SP6)

**Asked because** Save Project was measured with one module edited and every other member closed: it wrote that
module and the project file, and left untouched modules and forms alone, bytes and timestamps
([member attributes, Q1](member-attributes-where-vb6-attaches-them-and-what-its-ide-writes.md) and
[the outer-line form, Save Project](a-size-line-left-out-controls-on-a-pixel-form-and-a-form-with-outer-lines.md#the-outer-line-form-with-other-form-lines-and-save-project-with-it-untouched-2026-12-10-6229-6711-ide-sp6)).
#6711 asks what HexIDE's Save Project should leave alone, and four shapes were open:
- an untouched member open in its designer or code window;
- Save Project with nothing edited;
- Save Project Group;
- an untouched `.ctl`.

**The probe.** VB6.EXE 6.00.9782 (SP6) in the Win10 oracle guest, a fresh vb6.exe for each case, the project or group
loaded from disk:
- **The files** were written by a script and copied into the guest, so each started with one timestamp. Each file's
  size, timestamp and SHA-256 was read before and after the save. A file whose timestamp hadn't moved wasn't written.
- **The windows:** a `.vbw` beside the project asked VB6 to open some, and the open MDI windows were read back by their
  titles before and after the save.
- **The saves:** File > Save Project was Alt+F, **V**. The group was saved with the toolbar's Save button, whose
  tooltip read `Save Project Group`.
- **The edit:** a comment line typed at the end of the active code window. No dialog appeared in any case.

**The project** for s1 and s2 held two forms, two modules and a UserControl. After load, four windows were open:
`UserControl1 (Code)`, which was active, `Form1 (Form)`, `Module1 (Code)` and `Module2 (Code)`. `Form2` was closed.

| Case | Edited | Written | Left alone, bytes and timestamp |
|---|---|---|---|
| s1 | nothing | **`Project1.vbp`**, 190 bytes to 595: the script's short file, rewritten as VB6's full project file | `Form1.frm` (its designer open), `Form2.frm`, `Module1.bas` and `Module2.bas` (code windows open), `UserControl1.ctl` (its code window open), `Project1.vbw` |
| s2 | `UserControl1`, in its code window | `UserControl1.ctl`, 410 bytes to 421; `Project1.vbp`, 190 to 595 | `Form1.frm` (designer open), `Module1.bas` and `Module2.bas` (code windows open, not edited), `Form2.frm`, `Project1.vbw` |

s2 meant to edit `Module2`, but VB6 had made `UserControl1`'s window the active one, so the edit went there. The
window titles before and after show it.

**The group,** s3: `Group1.vbg` held Project1 (a form, a module and a UserControl) and Project2 (a form and a module).
After load, `Project2 - Module3 (Code)` was active and `Project1 - Module1 (Code)` was open. `Module3`, Project2's
module, was edited, and the group saved.

| Written | Left alone, bytes and timestamp |
|---|---|
| `Group1.vbg`, the same 64 bytes with a new timestamp; `Module3.bas`, 111 bytes to 121 | **both `.vbp` files**, Project2's included; every other member, `Module1.bas` (its code window open), the `.ctl` and both forms; `Project1.vbw` |

**So:**
- **Save Project writes a member only when it was edited.** A member open in its designer or code window, and a
  `.ctl`, are left alone when untouched.
- **Save Project writes the project file every time,** even with nothing edited. Here VB6 rewrote a short hand-written
  `.vbp` as its own full file. Q1 saw a `.vbp` that was already VB6's keep its bytes and take a new timestamp.
- **Save Project Group writes the group file every time,** keeping its bytes here, and an edited member. In this run
  it wrote **no** project file, not even the one whose member it saved. Both `.vbp` files were short hand-written ones
  that Save Project would have rewritten, as s1 shows.

**Resists explanation:** why the group save left both `.vbp` files alone when Save Project always writes its own.
One run measured it, with project files VB6 hadn't written.

**Not measured:**
- Save Project Group with a project file VB6 wrote itself, or with a project-level change such as a new reference;
- Save Project Group from the File menu rather than the toolbar;
- a `.vbw`: neither save wrote one, and when VB6 does write it wasn't observed;
- an edited form whose designer is closed, or an edited `.ctl` designer.

**In HexIDE,** read at main `2ce709591`, not run:
- **Save Project hands every form and module to the writer, changed or not, then the project file**
  (`IDE/HexIDE/Projects/ProjectService.cs:2478-2484`, used at `:2471`).
- **`SaveAllProjects` does the same for every loaded project, then writes the group file when a group is open**
  (`:2979-2984`).

That is #6711: an untouched member gets a new timestamp, and any normalisation in HexIDE's reproduction of it.
