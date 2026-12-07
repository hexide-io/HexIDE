## The DriveListBox with a second drive: when Change is raised (2026-12-07, #164, `/make`, native and p-code, SP6)

**Asked because** the first run-time probe of the filesystem controls had one drive, `C:`, so no assignment could change
the DriveListBox's drive. When its `Change` is raised was left unmeasured. That probe is in oracle PR #6408,
`the-filesystem-controls-at-run-time.md` (#164).

**The probe.** As that probe, on a clone of the oracle guest (VB6.EXE 6.00.9782).
- **The project:** one Standard EXE, built with `/make` as native code and as p-code. Its `Form1` held `Drive1`,
  `Dir1` and `File1`, with defaults, and each event handler wrote a line to a file.
- **The second drive:** the program ran from a `cmd /c` line in the console session that first made `Q:` a
  substituted drive for `C:\p164\other`, and removed it afterwards. `C:` had no volume label.
- **The run:** `Sub Main` changed to `C:\p164\start`, loaded and showed `Form1`, then made each assignment below in
  order, under `On Error Resume Next`.

Native and p-code wrote the same 29 lines.

**When the form loads:** `Drive1.ListCount` 2, `List(0)` `c:`, `List(1)` `q:`, `Drive` `c:`, `ListIndex` 0.

| Assignment, in order | Raised | Then read | `Err` |
|---|---|---|---|
| `Drive1.Drive = "q:"` | `Drive1_Change`, with `Drive` already `q:` | `Drive` `q:`, `ListIndex` 1. `CurDir` still `C:\p164\start`, `Dir1.Path` still `C:\p164\start` | 0 |
| `Drive1.Drive = "q:"` again | nothing | | 0 |
| `Drive1.ListIndex = 0` | `Drive1_Change`, with `Drive` `c:` | `Drive` `c:`, `ListIndex` 0 | 0 |
| `Drive1.ListIndex = 0` again | nothing | | 0 |
| `Drive1.Drive = "Q:\x"` | `Drive1_Change`, with `Drive` `q:` | `Drive` `q:` | 0 |
| `Dir1.Path = Drive1.Drive`, the Drive reading `q:` | `Dir1_Change` | `Dir1.Path` `q:\`, the current folder of `Q:`, its root | 0 |
| `Drive1.ListIndex = -1` | `Drive1_Change`, with `Drive` empty | `Drive` empty, `ListIndex` −1 | 0 |
| `Drive1.ListIndex = 5` | nothing | | 381, "Invalid property array index" |

**What the rows settle:**
- **A change of drive raises `Change`,** whether `Drive` or `ListIndex` makes it. Naming the drive already chosen
  raises nothing.
- **`Drive` takes a path's drive,** as `Q:\x` gave `q:`.
- **`ListIndex = -1` empties `Drive`** and raises `Change`.
- **Changing the drive changes nothing else:** neither `CurDir` nor the DirListBox follows it. A program does that in
  `Drive1_Change`, as `Dir1.Path = Drive1.Drive` above.

**Not measured:** a drive with a volume label beside one without, a network drive, a removable drive with no disc, and
choosing a drive with the mouse.

**In HexIDE.** #164.
