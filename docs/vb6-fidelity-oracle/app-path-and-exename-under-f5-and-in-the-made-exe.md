## App.Path and App.EXEName under F5, and in the made exe (2026-11-17, #4504)

**The question.** HexIDE's Run with VB6 makes the project's exe and runs it. That stands in for F5, but F5 writes no exe. Does the made program see the same `App.Path`, `App.EXEName` and `CurDir` as F5 does, and what changes when the exe is run from somewhere else?

**The probe.**
- **The project:** `Proj.vbp` with `Name="Proj"` and `ExeName32="Built.exe"`, so the two names differ. Its one module's `Sub Main` appends `App.Path`, `App.EXEName`, `App.Title` and `CurDir` to a log at a fixed absolute path.
- **The runs:**
  1. F5 in VB6 SP6's IDE on the Win10 guest, with the IDE started from another folder;
  2. `VB6.EXE /make`, then the made `Built.exe` started from the project's folder;
  3. the same exe started with `C:\` as its working directory;
  4. the exe copied to another folder as `Renamed.exe` and started there.

| Run | `App.Path` | `App.EXEName` | `App.Title` | `CurDir` |
|---|---|---|---|---|
| F5 | the project's folder | **`Proj`**, the project's Name | `Proj` | the IDE's own working folder |
| `Built.exe` in the project's folder, started there | the project's folder | **`Built`**, the exe's file name | `Proj` | the project's folder |
| the same exe, started with `C:\` as its working directory | the project's folder | `Built` | `Proj` | `C:\` |
| the exe copied elsewhere as `Renamed.exe` | that folder | `Renamed` | `Proj` | `C:\` |

**What it shows:**
- **`App.Path` is the folder the exe sits in,** and under F5 it is the project's folder. So an exe made in the project's folder sees the same `App.Path` as F5, and one made anywhere else does not.
- **`App.EXEName` under F5 is the project's Name, and in an exe it is the exe's own file name.** The two differ whenever `ExeName32` isn't the project's Name, wherever the exe is.
- **`App.Title` stayed the project's Name in every run,** since the probe set no Title.
- **`CurDir` is the working directory the process was started with.** Under F5 that's the IDE's, not the project's folder.

### Started by a relative path or a short name (2026-12-25, #8804)

**The question.** A program is started as `Book.exe`, `.\Book.exe` or `..\book\Book.exe`, or VB6 is given the project that way. Is `App.Path` still a full path?

**The probe.** `Book.vbp`, whose `Sub Main` appends `Command$`, `App.Path`, `App.EXEName` and `CurDir$` to a log at a fixed absolute path. It was made native and as p-code, and run in the IDE with `VB6.EXE /runexit <project> /cmd <text>`. A batch file started each on the Win10 guest's desktop, unelevated. VB6 is SP6 (6.00.9782). `C:\probe10\native` is the folder with the native exe and its project; `R:` is that folder, by `subst`.

| Started in | As | `App.Path`, native | p-code | the IDE, given `.vbp` |
|---|---|---|---|---|
| the folder | `Book` | the full path | the full path | the full path |
| the folder | `.\Book` | the full path | the full path | the full path |
| the folder | `..\native\Book` | the full path | the full path | the full path |
| the folder | the full path | the full path | the full path | the full path |
| the folder | the full path with `..` in it | the full path, without the `..` | the same | not tried |
| `C:\` | `probe10\native\Book` | the full path | the full path | the full path |
| `C:\` | `Book`, found on `PATH` | the full path | the full path | not tried |
| `R:\` | `Book` | `R:\` | not tried | `R:\` |
| `C:\` | `C:\probe10\NATIVE~1\Book`, a short name | **`C:\probe10\NATIVE~1`** | not tried | **`C:\probe10\NATIVE~1`** |
| `C:\probe10\NATIVE~1` | `Book` | `C:\probe10\NATIVE~1` | not tried | `C:\probe10\NATIVE~1` |

`App.EXEName` was `Book` in all 27 runs, and `CurDir$` the folder the program was started in.

**What it shows:**
- **`App.Path` is always a full path,** worked out when the program starts. A `..` is taken out.
- **A short name isn't expanded.** `App.Path` holds what was typed, or what the current folder was called.
- **The root of a drive keeps its backslash,** as `R:\`. So `App.Path & "\data.txt"` is `R:\\data.txt` there.

**In HexIDE,** on main at aac00a0f7, `HexIDE.Standalone Book.vbp` in the project's folder gave an empty `App.Path`, `./Book.vbp` gave `.`, and `../book/Book.vbp` gave `..\book` (#8804).

**Unmeasured:** `App.EXEName` under F5 with an `ExeName32` but no `Name` line, and with the project saved under another file name.
