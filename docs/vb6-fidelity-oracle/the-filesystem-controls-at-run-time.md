## The filesystem controls at run time: what they hold, and what a program's assignments raise (2026-12-07, #164, `/make`, native and p-code, SP6)

**Asked because** HexIDE refuses to run a form holding a DriveListBox, DirListBox or FileListBox (#164). A corpus sample
found 28 projects refused for it. Building the run time needs the controls' startup values, their lists, and which
assignments raise which events. Until now only a run with clicks was recorded (*The chain at run time*, in
[the-filesystem-controls-in-vb6s-designer.md](the-filesystem-controls-in-vb6s-designer.md)).

**The probe.** A clone of the oracle guest (VB6.EXE 6.00.9782), whose only drive is `C:`.
- **The project:** one Standard EXE, built with `/make` as native code and as p-code. `Sub Main` changed to a known
  folder, loaded `Form1`, read the three controls, showed the form, then made each assignment below.
- **The form:** `Form1` held `Drive1`, `Dir1` and `File1`, each with only its position in the `.frm`, so every other
  property kept its default.
- **The handlers:** `Form_Load`, `Drive1_Change`, `Dir1_Change`, `Dir1_Click`, `File1_PathChange`,
  `File1_PatternChange` and `File1_Click` each wrote a line to a file, with the property it concerns.
- **How it ran:** each build ran in the console session, and its lines were read back. Every read was under
  `On Error Resume Next`, with `Err.Number` written beside it.
- **The folder tree,** made fresh in the guest before each build:
  - **`C:\p164\start`**, the folder `Sub Main` changed to:
    - folders `beta`, `Alpha`, `gamma dir`, `hid` (Hidden) and `sysd` (System);
    - files `b.txt`, `A.TXT`, `c.frm`, `d`, `Long Name File.txt`, `h.txt` (Hidden), `s.txt` (System) and `r.txt`
      (ReadOnly).
  - **`C:\p164\other`:** folder `x`, files `o1.txt` and `o2.frm`.
  - Every file had the Archive attribute.
- **A second run** gave `C:` the volume label `PROBELBL` for its rows, then took it away. It ran its own assignments,
  marked "second run" below.

Native and p-code wrote the same lines in both runs: 176 lines in the first, 76 in the second.

### When the form loads

`Form_Load` ran during `Load Form1`. No `Change`, `PathChange` or `PatternChange` was raised as the controls were made.
The reads were the same after `Load` and after `Show`.

| Read | Value |
|---|---|
| `Drive1.Drive` | `c:`, and `c: [PROBELBL]` with the label (second run) |
| `Drive1.ListIndex`, `Drive1.ListCount` | `0`, `1` |
| `Drive1.List(0)` | the same text as `Drive` |
| `Drive1.List(-1)`, `Drive1.List(1)` | empty, no error |
| `Dir1.Path` | `C:\p164\start`, the current folder |
| `Dir1.ListIndex`, `Dir1.ListCount` | `-1`, `4` |
| `Dir1.List(-1)`, `List(-2)`, `List(-3)` | `C:\p164\start`, `C:\p164`, `C:\` |
| `Dir1.List(-4)`, `List(-5)`, `List(4)` | empty, no error |
| `Dir1.List(0)` to `List(3)` | `C:\p164\start\Alpha`, `C:\p164\start\beta`, `C:\p164\start\gamma dir`, `C:\p164\start\sysd` |
| `File1.Path`, `File1.Pattern` | `C:\p164\start`, `*.*` |
| `File1.ListIndex`, `File1.ListCount`, `File1.FileName` | `-1`, `6`, empty |
| `File1.List(0)` to `List(5)` | `A.TXT`, `b.txt`, `c.frm`, `d`, `Long Name File.txt`, `r.txt` |
| `File1.List(-1)`, `File1.List(6)` | empty, no error |
| `Dir1`, `File1`, `Drive1` read bare, at the end | the `Path`, the `FileName` and the `Drive` |
| `TypeName` of each | `DirListBox`, `FileListBox`, `DriveListBox` |

- **The DirListBox's list:**
  - Its subfolders are full paths, sorted ignoring case, from index 0.
  - Its current folder is index −1, and each folder above it one lower, down to the root.
  - The Hidden folder was left out, and the System one listed.
- **The FileListBox's list:** names without the folder, sorted ignoring case. The Hidden and System files were left
  out, and the ReadOnly one listed.
- **An index outside either list** read as an empty string, with no error.

### Setting the DirListBox's Path and ListIndex

| Assignment, in order | Raised | Then read | `Err` |
|---|---|---|---|
| `Dir1.Path = "C:\p164\other"` | `Dir1_Change`, with `Path` already `C:\p164\other` and `ListIndex` −1 | `ListCount` 1, `List(0)` `C:\p164\other\x` | 0 |
| the same again | nothing | | 0 |
| `Dir1.Path = "c:\P164\OTHER\"` | `Dir1_Change` | `Path` `c:\P164\OTHER`: as typed, without the trailing backslash | 0 |
| `Dir1.Path = ".."` | `Dir1_Change` | `Path` `c:\P164`. That's the folder above the old `Path`, not above `CurDir`, which stayed `C:\p164\start` | 0 |
| `Dir1.Path = "C:\nope"` | nothing | `Path` unchanged | 76, "Path not found" |
| `Dir1.Path = "C:\p164\start"`, then `Dir1.ListIndex = 1` | `Dir1_Change`, then `Dir1_Click` with `ListIndex` 1 | `Path` still `C:\p164\start`, `ListIndex` 1 | 0 |
| `Dir1.ListIndex = -2` | `Dir1_Click` with `ListIndex` −2 | `Path` still `C:\p164\start` | 0 |
| `Dir1.ListIndex = 99` (second run) | nothing | | 381, "Invalid property array index" |
| `Dir1.Path = Drive1.Drive`, the Drive reading `c: [PROBELBL]` (second run) | `Dir1_Change` | `Path` `c:\p164\start`: the drive's current folder, with the drive letter as the Drive gives it | 0 |
| `Dir1.Path = "C:\"` (second run) | `Dir1_Change` | `Path` `C:\`, `List(-1)` `C:\`, `List(-2)` empty | 0 |

- **A Path whose text differs only in case,** or by a trailing backslash, raised `Change`. The same text again didn't.
  Whether the comparison is by text or by something else wasn't tested.
- **Setting `ListIndex` raises `Click` and moves the highlight, but doesn't change `Path`,** even to a parent's index.

### Setting the FileListBox's Path, Pattern, FileName, ListIndex and filters

| Assignment, in order | Raised | Then read | `Err` |
|---|---|---|---|
| `File1.Path = "C:\p164\other"` | `File1_PathChange` | list `o1.txt`, `o2.frm` | 0 |
| the same again | nothing | | 0 |
| `File1.Path = "C:\p164\start"` | `File1_PathChange` | | 0 |
| `File1.Pattern = "*.txt"` | `File1_PatternChange` | list `A.TXT`, `b.txt`, `Long Name File.txt`, `r.txt` | 0 |
| the same again | nothing | | 0 |
| `File1.Pattern = "*.txt;*.frm"` | `File1_PatternChange` | list `A.TXT`, `b.txt`, `c.frm`, `Long Name File.txt`, `r.txt` | 0 |
| `File1.Pattern = "*.*"`, then `File1.Hidden = True` | `File1_PatternChange` for the Pattern; nothing for `Hidden` | `h.txt` listed too, 7 files | 0 |
| `File1.Hidden = False`, then `File1.FileName = "*.frm"` | `File1_PatternChange` | `Pattern` `*.frm`, `Path` unchanged, `FileName` empty, list `c.frm` | 0 |
| `File1.FileName = "C:\p164\other\*.txt"` | `File1_PathChange`, then `File1_PatternChange` | `Path` `C:\p164\other`, `Pattern` `*.txt`, `FileName` empty, list `o1.txt` | 0 |
| `File1.FileName = "o1.txt"` | `File1_PatternChange` | `Pattern` `o1.txt`, `ListIndex` 0, `FileName` `o1.txt`, list `o1.txt` | 0 |
| `File1.ListIndex = 0`, already 0 | nothing | | 0 |
| `File1.Path = "C:\nope"` | nothing | | 76, "Path not found" |
| `File1.ListIndex = 1`, from −1 (second run) | `File1_Click` with `ListIndex` 1 | `FileName` `b.txt` | 0 |
| `File1.ListIndex = -1` (second run) | `File1_Click` with `ListIndex` −1 | `FileName` empty | 0 |
| `File1.ListIndex = 99` (second run) | nothing | | 381, "Invalid property array index" |
| `File1.Path = "c:\P164\OTHER\"` (second run) | `File1_PathChange` | `Path` `c:\P164\OTHER` | 0 |
| `File1.Path = "C:\"` (second run) | `File1_PathChange` | `Path` `C:\` | 0 |
| `File1.Path = "C:\p164\start"`, then `File1.System = True` (second run) | `File1_PathChange` for the Path | `s.txt` listed too, 7 files | 0 |
| `File1.System = False`, then `File1.ReadOnly = False` (second run) | nothing | `r.txt` still listed, 6 files | 0 |

- **`FileName` set to a pattern sets `Pattern`,** and with a folder in front it sets `Path` first.
- **`FileName` set to a plain name made that name the `Pattern`.** The one file it matched was selected, `ListIndex` 0,
  and no `Click` was raised.
- **`ReadOnly = False` didn't leave out the ReadOnly file.** That resists explanation here: the property's name suggests
  it would. Only one file and this one order were tried.

### Setting the DriveListBox's Drive

| Assignment | Raised | Then read | `Err` |
|---|---|---|---|
| `Drive1.Drive = "c:"`, the drive already chosen | nothing | `c:` | 0 |
| `Drive1.Drive = "C:\Windows"` | nothing | `c:` | 0 |
| `Drive1.Drive = "q:"`, no such drive | nothing | `c:`, `ListIndex` 0 | 68, "Device unavailable" |
| `Drive1.Drive = "c: [anything]"`, labelled (second run) | nothing | `c: [PROBELBL]` | 0 |
| `Drive1.Drive = "C"` (second run) | nothing | `c: [PROBELBL]` | 0 |

Each of these named the drive already chosen, or none, so none shows when `Change` is raised. With one drive in the
guest, a change of drive couldn't be made.

### Not measured

- **A second drive:** a change of drive, its `Change`, and the list of several drives in order. Nor a network drive, or
  a removable drive with no disc.
- **The user's actions at run time,** beyond the double-click recorded on the designer page. That covers a click in any
  of the three, and the DriveListBox's drop-down.
- **More of the FileListBox:** `MultiSelect` and `Selected`, `Archive` and `Normal`, and a `Pattern` holding a folder. (`Refresh` is
  [below](#refresh-on-the-three-lists-2026-12-24-8259-make-native-and-p-code-sp6).)
- **Startup in a folder** whose path is long, or holds characters outside the code page.

**In HexIDE.** #164.

## Refresh on the three lists (2026-12-24, #8259, `/make`, native and p-code, SP6)

**The question.** What does `Refresh` change on a FileListBox, a DirListBox and a DriveListBox, what happens to the selection and the
scroll position, and what does it raise?

**The probe.** Ten projects, each EXE run unelevated on a Win10 guest's console on 2026-12-24 (hexide-int). Files and folders were made
and deleted by the program itself, and drives added and removed with `subst`. Their Click, Scroll, Change, PathChange and PatternChange
events logged themselves. The two builds logged the same lines in each project.

**Nothing changes until `Refresh`,** and then the list is what the disk has at that moment.

| On a FileListBox | After `Refresh` |
|---|---|
| a file made, or deleted | listed, or gone |
| a listed file given the Hidden attribute, with `Hidden` False | gone |
| a file chosen, and nothing changed on the disk | `ListIndex` -1, `FileName` "" |
| the chosen file deleted, or a file made before or after it | the same |
| `MultiSelect` 2 with two files selected | none selected, and `ListIndex` 0, as when the list was first filled |
| `Pattern` | kept |
| 40 files with `TopIndex` 20, nothing changed | `TopIndex` 20 |
| three files made that sort above | `TopIndex` 20 still, so the rows on view move down by three |
| 8 files left | `TopIndex` 0. The obvious guess was the last full page |
| the folder deleted, files and all | `ListCount` 0, `Path` as it was, error 0 |

| On a DirListBox | After `Refresh` |
|---|---|
| a folder made, or removed | listed, or gone |
| a subfolder chosen (`ListIndex` 2), or the folder above (`ListIndex` -2) | `ListIndex` -1, the current folder |
| the current folder deleted | `ListCount` 0, `Path` as it was, error 0 |

| On a DriveListBox | After `Refresh` |
|---|---|
| a drive added after the chosen one, or before it | listed. The chosen drive stays chosen, at its new `ListIndex` |
| the chosen drive removed | the program's current drive is chosen, with `Drive1_Change`. It isn't the first in the list: with `b:` and `c:` left it chose `c:`, and after `ChDrive "b:"` it chose `b:` |
| another drive removed | gone, and the chosen drive stays |

- **It raises nothing of its own:** no `PathChange`, `PatternChange`, `Click`, `Scroll` or `Change`, but for that one `Drive1_Change`.
- **It works on a list that isn't showing:** before the form is shown, with `Visible` False and with `Enabled` False.
- **Late bound,** `v = o.Refresh` is error 438 and `o.Refresh 1` is 450. `CallByName(o, "Refresh", vbMethod)` gives Empty.
