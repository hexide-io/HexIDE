## ChDrive, ChDir and CurDir on two drives (2026-12-07, #6424, `/make`, native and p-code, SP6)

**Asked because** HexIDE's `ChDrive` changes the IDE process's current folder and leaves the program's `CurDir` where
it was (#6424). VB6's own rules for a current folder on each drive weren't recorded.

**The probe.** One Standard EXE with a `Sub Main`, built with `/make` both as native code and as p-code (VB6.EXE
6.00.9782), and run in the console session from a command script.
- **The second drive:** the script ran `subst Q:` onto a folder on C before starting the program, in the program's own
  logon session, and removed it afterwards.
- **The folders:** `A`, a folder on C, holding `rel`; and `Q:\sub`, holding `rel`. The program started in its own folder
  on C, `P`.
- **Each step** ran under `On Error Resume Next` and wrote `Err.Number`, `CurDir`, `CurDir("C")` and `CurDir("Q")` to a
  file in `App.Path`.

| Step | Statement | `Err` | `CurDir` | `CurDir("C")` | `CurDir("Q")` |
|---|---|---|---|---|---|
| 0 | (the start) | 0 | `P` | `P` | `Q:\` |
| 1 | `ChDir` A | 0 | `A` | `A` | `Q:\` |
| 2 | `ChDir "Q:\sub"` | 0 | `A` | `A` | `Q:\sub` |
| 3 | `ChDrive "C"` | 0 | `A` | `A` | `Q:\sub` |
| 4 | `ChDir "rel"` | 0 | `A\rel` | `A\rel` | `Q:\sub` |
| 5 | `ChDrive "Q"` | 0 | `Q:\sub` | `A\rel` | `Q:\sub` |
| 6 | `ChDir "rel"` | 0 | `Q:\sub\rel` | `A\rel` | `Q:\sub\rel` |
| 7 | `ChDrive "c:\no\such"` | 0 | `A\rel` | `A\rel` | `Q:\sub\rel` |
| 8 | `ChDrive ""` | 0 | `A\rel` | `A\rel` | `Q:\sub\rel` |
| 9 | `ChDrive "W"`, no such drive | 68 | `A\rel` | `A\rel` | `Q:\sub\rel` |

Native code and p-code printed the same rows.

**What the rows settle:**
- **Each drive keeps its own current folder.** `ChDir` to a folder on another drive sets that drive's folder and leaves
  the current drive alone (step 2). `CurDir` with no argument names the current drive's folder.
- **`ChDrive` makes a drive current at the folder it last had** (steps 3 and 5). `Q:` was back at `Q:\sub`.
- **A relative `ChDir` resolves on the current drive** (steps 4 and 6).
- **`ChDrive` reads only the first letter,** so a path that doesn't exist changes the drive and raises nothing (step 7).
  An empty string changes nothing, and a drive that doesn't exist raises 68, Device unavailable (steps 8 and 9), as in
  `relational-comparison--chdirchdrive.md`.
- **A drive never visited reads as its root** (step 0, `Q:\`), in a process started from a command script.

**Not measured:** a drive visited by the process that started the program, whose folder the program might inherit;
`ChDir` to a drive that doesn't exist.

**In HexIDE.** #6424.
