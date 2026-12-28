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

### What FileName and Pattern take, and where a relative one goes (2026-12-24, #8002, `/make`, native and p-code, SP6)

117 assignments, 112 in the tables and five in the text after them, each starting afresh from `File1.Path = <folder>`, the pattern named, and `File1.ListIndex = 1`, which is
`b.txt`. The folder is `d`, and its parent is the program's own folder and `CurDir`. The probe logs `Err`, `Path`, `Pattern`,
`ListCount`, `ListIndex` and `FileName` after each, and the events in order. **Native code and p-code gave the same lines.** An error
left all of them as they were, and raised no event.

**Overturned:** sitting 9 read `""` as setting `*.*`. Its probe had started at `*.*`. From `*.txt`, `""` and spaces leave `*.txt`.

#### From `*.*`, with `a.txt`, `b.txt`, `c.dat` and `sub\s.txt`

`FileName =`

| Value | `Path`, or the error | `Pattern` | count, `ListIndex`, `FileName` | events |
|---|---|---|---|---|
| `nofile.txt` | **53** | | | |
| `a<b` | **53** | | | |
| `a>b` | **53** | | | |
| `a\|b` | **53** | | | |
| `a"b` | **53** | | | |
| `nofolder\a.txt` | **76** | | | |
| `a/b` | **380** | | | |
| `sub/s.txt` | **380** | | | |
| `""` | the same | `*.*` | 3, 1, `b.txt` | none |
| `"   "` | the same | `*.*` | 3, 1, `b.txt` | none |
| `<folder>\d\sub` | `d\sub` | `*.*` | 1, -1 | `PathChange` |
| `sub` | `d\sub` | `*.*` | 1, -1 | `PathChange` |
| `sub\` | `d\sub` | `*.*` | 1, -1 | `PathChange` |
| `.` | the same | `*.*` | 3, 1, `b.txt` | none |
| `..` | the parent | `*.*` | its files, -1 | `PathChange` |
| `a.txt` | the same | `a.txt` | 1, 0, `a.txt` | `PatternChange` |
| `A.TXT` | the same | `A.TXT` | 1, 0, `a.txt` | `PatternChange` |
| `b.txt` | the same | `b.txt` | 1, 0, `b.txt` | `PatternChange` |
| `*.txt` | the same | `*.txt` | 2, -1 | `PatternChange` |
| `?.txt` | the same | `?.txt` | 2, -1 | `PatternChange` |
| `*.zzz` | the same | `*.zzz` | 0, -1 | `PatternChange` |
| `<folder>\d\sub\s.txt` | `d\sub` | `s.txt` | 1, 0, `s.txt` | `PathChange`, `PatternChange` |
| `sub\s.txt` | `d\sub` | `s.txt` | 1, 0, `s.txt` | `PathChange`, `PatternChange` |
| `sub\*.txt` | `d\sub` | `*.txt` | 1, -1 | `PathChange`, `PatternChange` |
| `sub\no.txt` | **53** | | | |
| `nofolder\*.txt` | **76** | | | |
| `*.txt;*.dat` | the same | `*.txt;*.dat` | 3, -1 | `PatternChange` |
| `a.txt;b.txt` | the same | `a.txt;b.txt` | 2, -1 | `PatternChange` |
| `;` | **380** | | | |
| `a:b` | **68** | | | |
| `Z:\a.txt` | **68** | | | |
| ` a.txt` | **53** | | | |
| `a.txt ` | the same | `a.txt` | 1, 0, `a.txt` | `PatternChange` |
| `5` | **53** | | | |
| `Null` | **94** | | | |
| 300 letters | **380** | | | |

`Pattern =`

| Value | `Path`, or the error | `Pattern` | count, `ListIndex`, `FileName` | events |
|---|---|---|---|---|
| `""` | the same | `*.*` | 3, 1, `b.txt` | none |
| `"  "` | the same | `*.*` | 3, 1, `b.txt` | none |
| `;` | **380** | | | |
| `*.txt;` | **380** | | | |
| `;*.txt` | the same | `;*.txt` | 2, -1 | `PatternChange` |
| `a/b` | **380** | | | |
| `a\b` | **380** | | | |
| `a:b` | **380** | | | |
| `a<b` | the same | `a<b` | 0, -1 | `PatternChange` |
| `a>b` | the same | `a>b` | 0, -1 | `PatternChange` |
| `a\|b` | the same | `a\|b` | 0, -1 | `PatternChange` |
| `a"b` | the same | `a"b` | 0, -1 | `PatternChange` |
| `*.txt;*.dat` | the same | `*.txt;*.dat` | 3, -1 | `PatternChange` |
| `*.txt; *.dat` | the same | `*.txt; *.dat` | 2, -1 | `PatternChange` |
| ` *.txt` | the same | ` *.txt` | 0, -1 | `PatternChange` |
| `*.txt ` | the same | `*.txt` | 2, -1 | `PatternChange` |
| `sub\*.txt` | **380** | | | |
| `sub` | the same | `sub` | 0, -1 | `PatternChange` |
| `..` | the same | `..` | 0, -1 | `PatternChange` |
| `.` | the same | `.` | 0, -1 | `PatternChange` |
| `Null` | **94** | | | |
| 200, 255, 256 or 259 letters | the same | as given | 0, -1 | `PatternChange` |
| 260 or 300 letters | **380** | | | |

#### From `*.txt`, with a hidden `h.txt` and a read-only `ro.txt` as well

`FileName =`

| Value | `Path`, or the error | `Pattern` | count, `ListIndex`, `FileName` | events |
|---|---|---|---|---|
| `""` | the same | `*.txt` | 3, 1, `b.txt` | none |
| `"  "` | the same | `*.txt` | 3, 1, `b.txt` | none |
| `sub` | `d\sub` | `*.txt` | 1, -1 | `PathChange` |
| `<folder>\d\sub` | `d\sub` | `*.txt` | 1, -1 | `PathChange` |
| `.` | the same | `*.txt` | 3, 1, `b.txt` | none |
| `sub\` | `d\sub` | `*.txt` | 1, -1 | `PathChange` |
| `..` | the parent | `*.txt` | its files, -1 | `PathChange` |
| `<folder>\d` | the same | `*.txt` | 3, 1, `b.txt` | none |
| `h.txt` | the same | `h.txt` | 0, -1 | `PatternChange` |
| `ro.txt` | the same | `ro.txt` | 1, 0, `ro.txt` | `PatternChange` |
| `c.dat` | the same | `c.dat` | 1, 0, `c.dat` | `PatternChange` |
| `a.txt;nofile.txt` | the same | `a.txt;nofile.txt` | 1, -1 | `PatternChange` |
| `nofile.txt;zz.txt` | the same | `nofile.txt;zz.txt` | 0, -1 | `PatternChange` |
| `*.txt;` | **380** | | | |
| `sub\a.txt;b.txt` | `d\sub` | `a.txt;b.txt` | 0, -1 | `PathChange`, `PatternChange` |
| `*.*` | the same | `*.*` | 4, -1 | `PatternChange` |
| `*.txt` | the same | `*.txt` | 3, 1, `b.txt` | none |
| `*` | the same | `*` | 4, -1 | `PatternChange` |
| `a.txt\` | the same | `a.txt` | 1, 0, `a.txt` | `PatternChange` |
| `.\a.txt` | the same | `a.txt` | 1, 0, `a.txt` | `PatternChange` |
| `..\d\a.txt` | the same | `a.txt` | 1, 0, `a.txt` | `PatternChange` |
| `C:a.txt` | the same | `a.txt` | 1, 0, `a.txt` | `PatternChange` |
| `" "` | the same | `*.txt` | 3, 1, `b.txt` | none |
| `a.txt\0z` | the same | `a.txt` | 1, 0, `a.txt` | `PatternChange` |
| `\\nohost\noshare\a.txt` | **76** | | | |
| `5` | **53** | | | |
| `Null` | **94** | | | |
| `C:`, the list's own drive | the same | `*.txt` | 3, 1, `b.txt` | none |
| `\` | the drive's root | `*.txt` | its files, -1 | `PathChange` |
| 255, 256, 259 or 260 letters | **380** | | | |

`Pattern =`

| Value | `Path`, or the error | `Pattern` | count, `ListIndex`, `FileName` | events |
|---|---|---|---|---|
| `""` | the same | `*.txt` | 3, 1, `b.txt` | none |
| `" "` | the same | `*.txt` | 3, 1, `b.txt` | none |
| `;` | **380** | | | |
| `*.txt` | the same | `*.txt` | 3, 1, `b.txt` | none |
| `*.TXT` | the same | `*.TXT` | 3, -1 | `PatternChange` |
| `*.txt ` | the same | `*.txt` | 3, 1, `b.txt` | none |
| `*.*` | the same | `*.*` | 4, -1 | `PatternChange` |
| `*.*;` | **380** | | | |
| `a*b;;c` | **380** | | | |
| `*.dat;;*.txt` | **380** | | | |
| `;;` | **380** | | | |
| `; ` | **380** | | | |
| `a.txt` | the same | `a.txt` | 1, -1 | `PatternChange` |
| `5` | the same | `5` | 0, -1 | `PatternChange` |
| `*.d?t` | the same | `*.d?t` | 1, -1 | `PatternChange` |
| `Null` | **94** | | | |

The value after `a.txt` shown as `a.txt\0z` was `"a.txt" & Chr$(0) & "z"`.

**The rules those rows give.**

**`Pattern`:**
1. Trailing spaces go. Leading spaces stay.
2. Nothing left: nothing changes, and no error.
3. Error 380 for a `/`, a `\` or a `:`, for 260 characters or more, and for a `;` with nothing after it before the next `;` or the end. A leading `;` is fine, and matches nothing by itself.
4. The same text as now changes nothing. Another case, `*.TXT`, does change it.

**`FileName`:**
1. The value stops at a `Chr$(0)`, and trailing spaces go. Nothing left: nothing changes.
2. Error 380 for a `/`, for a value too long, and where the last part is a pattern that rule 3 above refuses.
3. The folder part, and a value that is itself a folder, resolve **against the list's own `Path`**, not `CurDir`: `sub`, `sub\`, `.`, `..`, `.\a.txt`, `..\d\a.txt`, `C:a.txt`.
4. A `\` after a file's name is dropped (`a.txt\`).
5. A value that names a folder moves `Path` there and leaves `Pattern` alone. The folder it's already in changes nothing.
6. Otherwise the last part is a pattern if it holds `*`, `?` or `;`, and is taken without looking for a file. If it holds none, the file must be there, or it's error 53. A hidden file counts as there, though it isn't listed.
7. A folder that isn't there is 76, and a drive that isn't there is 68.
8. All of that is settled before anything changes.
9. Where the folder changes, `Path`, `Pattern`, the list and the selection are all in place before `PathChange` runs, and `PatternChange` follows it. Where only the
   filter changes, `PatternChange` runs with nothing selected, and the file is selected after it.

#### What the handlers find (the same day, a second probe, native and p-code alike)

`d` now also holds a file `x;y.txt` and a folder `sub;alt`, with `z.txt` and `q.dat`. The list starts at `*.*`, and each cell is `Pattern`, `ListCount`, `ListIndex`, and `FileName` where there is one.

| `FileName =` | in `PathChange` | in `PatternChange` | after |
|---|---|---|---|
| `sub;alt` | `*.*`, 2, -1 | none | `*.*`, 2, -1 |
| `sub;alt\` | `*.*`, 2, -1 | none | `*.*`, 2, -1 |
| `sub;alt\z.txt` | `z.txt`, 1, -1 | `z.txt`, 1, -1 | `z.txt`, 1, -1 |
| `sub;alt\*.txt` | `*.txt`, 1, -1 | `*.txt`, 1, -1 | `*.txt`, 1, -1 |
| `<folder>\d\sub;alt` | `*.*`, 2, -1 | none | `*.*`, 2, -1 |
| `x;y.txt` | none | `x;y.txt`, 0, -1 | `x;y.txt`, 0, -1 |
| `a.txt;b.txt` | none | `a.txt;b.txt`, 2, -1 | `a.txt;b.txt`, 2, -1 |
| `sub;zzz` | none | `sub;zzz`, 0, -1 | `sub;zzz`, 0, -1 |
| `a.txt` | none | `a.txt`, 1, -1 | `a.txt`, 1, 0, `a.txt` |
| `sub\s.txt` | `s.txt`, 1, 0, `s.txt` | `s.txt`, 1, 0, `s.txt` | `s.txt`, 1, 0, `s.txt` |
| `sub\*.txt` | `*.txt`, 1, -1 | `*.txt`, 1, -1 | `*.txt`, 1, -1 |
| `sub` | `*.*`, 1, -1 | none | `*.*`, 1, -1 |
| `<folder>\d\sub\*.txt`, its handler adding `new.txt` | `*.txt`, 1, -1 | `*.txt`, 1, -1 | `*.txt`, 1, -1 |
| `<folder>\d\sub`, its handler adding `new.txt` | `*.*`, 1, -1 | none | `*.*`, 1, -1 |
| `<folder>\d\sub\s.txt`, its handler adding `new.txt` | `s.txt`, 1, 0, `s.txt` | `s.txt`, 1, 0, `s.txt` | `s.txt`, 1, 0, `s.txt` |

A file that the `PathChange` handler adds isn't listed, though the filter fits it. A `;` anywhere makes the last part a filter, so `sub;alt\z.txt` moves there and
selects nothing. A folder whose own name has one is still a folder. **Overturned:** rule 9 was first written down here, from the order of the events alone, as the filter
and the selection following `PathChange`.

**Not measured:** where between an ordinary name and 255 letters `FileName` starts to refuse. The folder's own path was 26
characters long.

**Names ending in a dot:** `FileName = "b.txt."` gave `Pattern` `b.txt.` and selected `b.txt`. `"sub."` moved `Path` to `d\sub.`, with
the dot. `"con"` was 53.

**In HexIDE** (#8002): the same on Windows, but for names that end in a dot, device names, and `C:` alone or before a relative name with another folder current on that drive. On Linux and macOS a drive has no meaning, and a file name keeps its case.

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
