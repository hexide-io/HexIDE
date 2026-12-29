## A project group with a project that isn't there: what VB6 loads, and what its save writes (2026-12-27, VB6's IDE, SP6)

**The question.** A `.vbg` names a project whose file is missing. VB6 asks whether to go on loading. What's open then, and what becomes of the missing one's line when the group is saved?

**The probe.** VB6 6.00.9782 in Windows 10, with keys and the mouse. `G.vbg` held `StartupProject=A.vbp`, `Project=New.vbp`, `Project=C.vbp`, each project with one module, and `New.vbp` was taken away. Each case ran in a new IDE. The file's text and time were read after each step.

**The box:** "File not found: '…\New.vbp'--Continue Loading Project Group?" with Yes, No and Help.

| What was done | `G.vbg` afterwards |
|---|---|
| Nothing missing (the control), Save Project Group | written, the same lines in the same order |
| **Yes, Save Project Group with nothing changed** | **written: `StartupProject=A.vbp`, `Project=C.vbp`. The missing one's line is gone** |
| Yes, `D.vbp` added, saved | `StartupProject=A.vbp`, `Project=C.vbp`, `Project=D.vbp` |
| Yes, C set as start-up, saved | `Project=A.vbp`, `StartupProject=C.vbp` |
| Yes, `New.vbp` put back and added, saved | `StartupProject=A.vbp`, `Project=C.vbp`, `Project=New.vbp`: once, at the end |
| Yes, Save Project Group As `sub\G2.vbg` | not written. `G2.vbg` has `StartupProject=..\A.vbp`, `Project=..\C.vbp` |
| Yes, File > Exit | not written, and VB6 asks nothing |
| Yes, C set as start-up, File > Exit | "Save changes to the following files?" |
| **No** | not written. A is open, in the group |
| **No, Save Project Group** | **written: `StartupProject=A.vbp` alone. C's line is gone too, though its file is there** |

**With `StartupProject=New.vbp`, the missing one, then A and C:**

| Answer | Open | After a save |
|---|---|---|
| Yes | A and C, and **A is the start-up project** | `StartupProject=A.vbp`, `Project=C.vbp` |
| No | nothing. The IDE is empty | |

- **VB6 loads the lines from top to bottom, and forgets the missing one at once.** Nothing on the screen says afterwards that one is missing, and the group doesn't count as changed.
- **No stops the loading there.** It isn't a Cancel: what stood above stays open, and a save writes the shorter group over the file.
- **The start-up project keeps its place in the list.** Only its line's first word changes, so `StartupProject=` needn't be the first line.

**Not measured:** two missing projects, a missing one through `/make` or as an ActiveX project another one refers to, and a group on a network drive.
