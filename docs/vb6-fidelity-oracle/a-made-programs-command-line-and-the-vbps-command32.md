## A made program's command line, and the .vbp's Command32 (2026-12-07, #6391, SP6 native and p-code, and the IDE)

**The question.** HexIDE gives a running program the `.vbp`'s `Command32` as `Command$`, as F5 does, and a made program's
own arguments don't reach it (#6391). `command-and-left-in-a-forms-code.md` (#742) found that a made EXE run with no
arguments reads `Command$` as empty, so it doesn't take `Command32`. What does a made EXE read when it does have
arguments: quotes, leading, trailing and inner spaces? And is `Command32` what the IDE's run gives?

**The probe.**
- **The project:** one module whose Sub Main writes `"[" & Command$ & "]"`, `Len(Command$)`, and the process's raw command
  line from `GetCommandLineA`, to a file beside the EXE. The `.vbp` has `Command32="from-vbp"`.
- **The software:** VB6 6.00.9782 (SP6), built with `/make` as native code and as p-code. Both builds logged the same
  lines in every row.
- **The runs:** in the guest's console session, from a scheduled task. A task's argument string reached the program
  with its spaces trimmed, so the spacing rows ran from a batch file instead, and the raw column shows what arrived.
  `<exe>` stands for the EXE's full path.

| Run | Raw command line | `Command$` | `Len` |
|---|---|---|---|
| No arguments | `<exe>` | `` (empty) | 0 |
| `abc` | `<exe> abc` | `abc` | 3 |
| `"a b"`, quoted | `<exe> "a b"` | **`"a b"`**, quotes kept | 5 |
| Batch: `"<exe>"   x  ` | `"<exe>"    x  ` | **`x  `** | 3 |
| Batch: `"<exe>"    y` | `"<exe>"     y` | `y` | 1 |
| Batch: `"<exe>" a   b` | `"<exe>"  a   b` | **`a   b`** | 5 |
| **Under the IDE:** `VB6.EXE /run "<folder>\p.vbp"` | `"<VB6.EXE>" /run "<folder>\p.vbp"` | **`from-vbp`** | 8 |

`cmd.exe` added one space after the EXE's name in each batch row, as the raw column shows.

**Readings:**
- **A made EXE's `Command$` is its own command line after the program's name,** and never the `.vbp`'s `Command32`.
- **The spaces between the name and the first argument are dropped, and nothing else is touched.** Trailing spaces stay
  (`x  `), inner spaces stay (`a   b`), and quotes stay as typed (`"a b"`). It isn't `Trim$`: only the leading run goes.
- **Under the IDE, `Command$` is `Command32`,** whatever the IDE's own command line holds. Run with `/run`, the program
  read `from-vbp`, though `VB6.EXE`'s own arguments were `/run` and the project path. This is the measurement behind
  #742's choice for F5, which that page records as chosen rather than measured.

**Not measured:** the IDE's run started any other way (F5 by hand, or `/cmd`), a command line holding characters
outside the ANSI code page, and an argument string over 255 characters.
