## A damaged or conflicted `.vbp` in the IDE and through `/make` (2026-12-25, #8508, IDE and `/make`, SP6)

**The question.** HexIDE opens a `.vbp` of 0 bytes, or of random bytes, as an empty project and says nothing (#8508). What does VB6 say to such a file, to one with git's conflict marks in it, or to one
that stops in the middle? And what does a save write afterwards?

**The probe.** VB6 SP6 in the Win10 guest's console session, 2026-12-25 (hexide-vb6). Each `.vbp` was opened as the IDE's command-line argument, beside a whole `Form1.frm`, `Module2.bas` and `Module3.bas`. The
messages were read from the dialogs' own windows and answered with OK or Yes, or No where a row says so. Then came File, Save Project, and the files were read back. The same files went through `/make`, set to native code and to
p-code, with the same answers from both.

| The `.vbp` | The IDE says | What is open afterwards | `/make` |
|---|---|---|---|
| 0 bytes | "Input past end of file: '…'" | nothing: "No Open Projects" | the same message, no EXE |
| four blank lines | the same | the same | the same |
| the one line `Hello` | the same | the same | the same |
| 600 other bytes | "The project file '…' contains invalid key '…'.--Continue Loading Project?" twice, "Path/File access error" once, then an offer to add a DAO reference; Yes or Add each time | nothing | refuses at the first bad key |
| whole, with a line `Hello` or `Hello=1` | "contains invalid key 'Hello…'.--Continue Loading Project?" | after Yes the project, **after No nothing** | refuses |
| **whole, but without `Type=`** | **nothing** | the project, as a Standard EXE | **builds** |
| `Type=Exe` as the last line | nothing | the project | builds |
| `Type=Wrong` | "contains invalid 'Type' key value.", then "Display more load errors?", both twice | the project, after Yes and after No | refuses, "One or more of the properties … was bad" |
| `Type=Exe` and nothing else | nothing | an empty project, named after the file | "Must have startup form or Sub Main()" |
| ends inside `Startup="For` | nothing | the project with its form, named after the file | "Must have startup form or Sub Main()" |
| **ends inside a `Module=` line** | nothing: **VB6's window goes away** | VB6 is gone | no message, no EXE |

- **A line VB6 doesn't know takes the next line with it.** The key it names is `Hello` and `Startup`, up to the next `=`. A project of two forms with `Hello` above `Startup="Form2"` opened after Yes, and a save wrote
  `Startup="Form1"`. Without the `Hello` it wrote `Startup="Form2"`. (discriminating: the pair with two forms; rules out skipping only the bad line) `Hello=1` takes nothing with it.
- **A file that was refused isn't touched.** Save Project after the 600 other bytes wrote nothing either. For the other refused files no save was tried.
- **A `Type=` line is written by the next save** where there was none, or a wrong one.
- The last row is the crash in "An unterminated item line crashes the compiler", in
  `what-a-vbp-tolerates-and-the-one-key-for-a-non-code-file.md`. It happens in the IDE too.

**Git's conflict marks,** round two `Module=` lines. The numbers aren't in the file: they keep the marks off the start of the line, where the repository's own check looks for a merge left half done.

```text
1  Type=Exe
2  Form=Form1.frm
3  <<<<<<< HEAD
4  Module=Module2; Module2.bas
5  =======
6  Module=Module3; Module3.bas
7  >>>>>>> zwei
8  Startup="Form1"
```

| | |
|---|---|
| the questions | three "invalid key … Continue Loading Project?": `<<<<<<< HEAD` with `Module`, an empty key, and `>>>>>>> zwei` with `Startup` |
| No at the first | nothing opens, and the file stays as it was |
| Yes to all three | the project opens with Form1 and **Module3 only** |
| a save after that | writes `Form=Form1.frm` and `Module=Module3; Module3.bas`, without the marks and **without Module2** |
| the marks round `Name="P"` and `Name="Q"` instead | the project comes up, and is saved, as Q |
| `/make` | refuses at the first mark |

**So VB6 keeps the second side of a conflict and loses the first,** after asking. After one save nothing in the file shows it.

**A form cut off inside its second button** (`/make`'s side and more shapes are in `a-form-file-whose-designer-part-isnt-closed.md`):

- The IDE says "Errors during load. Refer to '…\Form1.log' for details", then "Input past end of file: ''--Continue Loading Project?". `Form1.log` has "Line 0: The file … could not be loaded."
- **After Yes and after No alike, the project is open without the form.** A save then writes the `.vbp` without its `Form=` line, and `Startup="Sub Main"`.
- **The `.frm` isn't written,** so what is left of it stays.

**Not measured:** VB6's exit code in the IDE for the row where it goes away; a `.vbg` or a class cut off in the same places; the marks round a `Reference=` or `Object=` line.
