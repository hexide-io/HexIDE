## Names a file can't have (2026-12-26, `/make`, native and p-code, SP6)

**The question.** `MkDir "?"` turned out to raise 76 in VB6 and 75 in HexIDE. Which error does each file statement raise for a name with a wildcard in it, a character Windows doesn't allow, a file where a folder should be, or too many letters?

**The probe.** 19 statements and functions, each with 30 names, 570 cases. Each case has a fresh folder of its own with a file `f.txt` and a folder `d` in it, and the name stands behind that folder's full path. A handler takes the error's number, and the folder is listed before and after. Windows 10, NTFS. Native code and p-code gave the same line in all 570.

| | a wildcard, `a?b.txt`, `a*b.txt` | `a>b.txt`, `a"b.txt` | `a\|b.txt`, a tab, `Chr(1)` | a colon, `a:b.txt` | a file as a folder, `f.txt\` | `f.txt\x` | no such folder, `no\x.txt` | 300 letters |
|---|---|---|---|---|---|---|---|---|
| `Open`, For Output, Append, Binary, Random | 52 | 52 | 52 | runs | 52 | 76 | 76 | 53 |
| `Open`, For Input | 52 | 52 | 52 | 53 | 52 | 76 | 76 | 53 |
| `FileCopy` to it | 52 | 52 | 52 | runs | 52 | 76 | 76 | 53 |
| `FileCopy` from it | 52 | 52 | 52 | 53 | 52 | 76 | 76 | 53 |
| `Name f As` it | 52 | 5 | 5 | 5 | runs | 75 | 53 | 53 |
| `Name` it `As` | 52 | 5 | 5 | 53 | 5 | 53 | 53 | 53 |
| `MkDir` | 76 | 76 | 76 | 76 | 75 | 76 | 76 | 76 |
| `RmDir`, `ChDir` | 76 | 76 | 76 | 76 | 76 | 76 | 76 | 76 |
| `Kill` | 53 | 53 | 53 | 53 | 53 | 53 | 53 | 53 |
| `GetAttr` | 52 | 5 | 5 | 53 | 5 | 76 | 76 | 53 |
| `SetAttr` | 52 | 53 | 53 | 53 | 53 | 53 | 53 | 53 |
| `FileLen`, `FileDateTime` | 52 | 53 | 5 | 5 | 5 | 5 | 76 | 53 |
| `Dir`, also with `vbDirectory` | `""` | `""` | 52 | 52 | 52 | 52 | `""` | 53 |

A number is the error's. "Runs" means no error.

**What the table shows:**
- **`Open` and `FileCopy` say 52,** "Bad file name or number", for every character that can't stand in a name. (discriminating: a missing folder is 76 and 300 letters are 53, so 52 isn't simply "it didn't work".)
- **`MkDir`, `RmDir` and `ChDir` know no 52.** A name that can't be is 76, "Path not found". `MkDir` has 75 only where something is in the way: an existing file or folder, or a file with a backslash behind it.
- **`Kill` says 53 for everything it doesn't find,** a missing folder included.
- **`Name` and `GetAttr` say 5,** "Invalid procedure call or argument", for the characters that aren't wildcards. `SetAttr` says 53 there. No rule I'd defend covers all three.
- **A colon is no error when it writes.** `Open "a:b.txt" For Output` makes an empty file `a` and puts the text into a stream of it, which no listing shows. That's NTFS, not VB6.
- **`Dir` gives `""` for a name with `<`, `>` or `"`,** which are wildcards to Windows, and 52 for the other bad ones.

**Small ones:**
- **A space or a dot at the end doesn't count:** `f.txt ` and `f.txt.` are `f.txt` for every statement. A space in front does.
- **`FileCopy f, "F.TXT"`,** a file onto itself, is 70.
- **`FileCopy` and `Open` with an existing folder's name** are 75, and with a backslash behind it 76. `Name f As` an existing folder is 58.
- **`FileLen("<")` is 0 and `FileDateTime("<")` gives a date,** where `a>b.txt` is 53. `<` matches the folder's own `.` entry, so that's reasoned: Windows finds that one.

### Two faults in one name: the first from the left counts (2026-12-29, native and p-code, SP6)

**The question.** `a>b.txt` in a folder that isn't there: 52 or 76? And what do a folder's part with a bad letter, a stream, a drive that isn't there and a very long path give?

**The probe.** The same 19 statements, each with 32 short names that mix two faults and 30 full paths and lengths, 1,178 rows, in the program's own folder with `a.txt` and the folder `sub` in it. Native and p-code gave the same line in all.

VB6 goes through the name part by part. `/` counts as `\`, and two `\` as one. What it meets first decides:

| Kind | When | Examples |
|---|---|---|
| bad | a part has `<`, `>`, `"`, `\|` or a code below 32; a colon at a part's start or end, but for [a device](#the-names-of-devices) | `a>b.txt`, `a\|b\x.txt`, `:s`, `a.txt:` |
| no folder | a folder isn't there or has a colon in its name; the drive isn't there | `no\a>b.txt`, `a:b\x.txt`, `Q:a.txt`, `a.txt\x\y` |
| in a file | the last folder is a file | `a.txt\x`, `a.txt\a>b.txt` |
| file and `\` | an existing file, with a backslash behind it | `a.txt\` |
| nothing and `\` | the same, and nothing is there | `none.txt\` |
| stream | a colon inside the last part | `a.txt:s`, `sub\a:b.txt` |
| too long | a part of 256 letters or more, anywhere: before all others | |

| | bad | no folder | in a file | file and `\` | nothing and `\` | stream | too long |
|---|---|---|---|---|---|---|---|
| `Open`, For Output, Append, Binary, Random | 52 | 76 | 76 | 52 | 52 | runs | 53 |
| `Open`, For Input | 52 | 76 | 76 | 52 | 53 | 53 if it isn't there | 53 |
| `FileCopy` to it | 52 | 76 | 76 | 52 | 52 | runs | 53 |
| `FileCopy` from it | 52 | 76 | 76 | 52 | 53 | 53 if it isn't there | 53 |
| `Name f As` it | 5 | 53 | 75 | runs, `f` keeps its name | runs, as without the `\` | 5 | 53 |
| `Name` it `As` | 5 | 53 | 53 | 5 | 53 | 53 | 53 |
| `MkDir` | 76 | 76 | 76 | 75 | runs | 76 | 76 |
| `RmDir`, `ChDir` | 76 | 76 | 76 | 76 | 76 | 76 | 76 |
| `Kill`, `SetAttr` | 53 | 53 | 53 | 53 | 53 | 53 | 53 |
| `GetAttr` | 5 | 76 | 76 | 5 | 53 | 53 | 53 |
| `FileLen`, `FileDateTime` | 5 | 76 | 5 | 5 | 76 | 5 | 53 |
| `Dir`, also with `vbDirectory` | 52 | `""` | 52 | 52 | `""` | 52 | 53 |

- **`no\a>b.txt` is a missing folder, and `a>b\x.txt` a bad name.** (discriminating: the same two faults in the other order.)
- **`<`, `>` and `"` in the last part alone** are 53 for `FileLen` and `FileDateTime` and `""` for `Dir`, as in the first table. In a folder's part, or with a `\` behind it, they are bad.
- **`*` and `?`** are 52 in `FileCopy`, `Name`, `GetAttr`, `SetAttr`, `FileLen` and `FileDateTime`, wherever they stand and whatever else is wrong, but for a part that's too long. `Open` treats them as bad letters, and `Dir` does in a folder's part. `MkDir`, `RmDir` and `ChDir` have 76.
- **A name of blanks alone,** `" "`: 53, and 76 for `MkDir`, `RmDir` and `ChDir`. That's for a path that has nothing else in it: [behind a folder](#a-blank-behind-a-folder) it's another matter.
- **A full path of 260 letters or more** is 53, and 76 for `MkDir`, `RmDir` and `ChDir`, before anything else is looked at. `MkDir` has 76 from 248 on.

Written as a small program, the rule gives VB6's number in 1,201 of the 1,213 rows of both tables that it's about. The 12 others are `<` and `su>`, where Windows finds something that fits, and `a.txt::$DATA`, another name of the file itself.

### The names of devices

722 rows on the same day, 38 names in the same 19 statements, native and p-code the same. **A device's name is judged before everything else in the path:** `no/NUL` opens, though there's no folder `no`. It's a device if the last part, up to its first `.` or `:`, is `NUL`, `CON`, `PRN`, `AUX`, `CONOUT$`, `COM9` or `LPT1`, in any case: `LPT1`, `lpt1:`, `LPT1:x`, `LPT1.txt`, and all of them behind a folder too. `LPT0:`, `LPT10:` and `XYZ:` aren't any, and are bad names. (discriminating: `LPT1:` and `LPT0:`, 53 and 52)

| | `NUL`, `NUL:`, `NUL.txt` | a port that isn't there: `LPT1:`, `PRN`, `COM9:`, `AUX:` | `CON`, `CONOUT$`, in a program without a console |
|---|---|---|---|
| `Open`, all five ways | runs | 53 | 75 |
| `FileCopy` to it, from it | 5 | 53 | 75 |
| `Name f As` it | **runs, and `f` is gone** | 53 | 5 |
| `Name` it `As`, `GetAttr` | 5 | 53 | 5 |
| `MkDir` | runs, and makes nothing | 76 | 76 |
| `RmDir`, `ChDir` | 76 | 76 | 76 |
| `Kill`, `SetAttr` | 53 | 53 | 53 |
| `FileLen`, `FileDateTime` | 5 | 5 | 5 |
| `Dir` | the name, `NUL` | the name, `LPT1` | the name |

**With the port there,** `Open "LPT3:" For Output`, `Print #1` and `Open "LPT3:" For Binary` run, and `FileCopy` to it is 5. The port was imitated: `LPT3` stood for Windows' null device while the program ran.

This is Windows 10. A later Windows takes some of these names for ordinary files, and that wasn't measured.

### Paths that begin with `\\`

- **`\\.\NUL` and `\\.\LPT1`** give what `NUL` and `LPT1` give, but 52 for `Dir`.
- **`\\?\C:\…\a.txt`:** `Open`, `Kill`, `MkDir` and `Dir` work with it. The statements that refuse a wildcard take its `?` for one: 52 in `FileCopy`, `Name`, `GetAttr`, `SetAttr`, `FileLen` and `FileDateTime`.

### A blank behind a folder

`C:\x\ `, a backslash and then blanks to the end, is the folder `C:\x` itself, however many blanks: `ChDir`, `GetAttr` (16), `SetAttr` and `Dir` run, `Dir` lists what's in it, `RmDir` removes it, and `Name` it `As` renames it. `Open` and `FileCopy` raise 76, `MkDir` 75, `Name f As` it 58, `Kill`, `FileLen` and `FileDateTime` 53.

A folder whose name is only blanks, in the middle of a path (`sub\ \a.txt`), isn't there: the same errors as for `no\x.txt`.

**The rule for both,** asked of 969 pairs of a name and a statement (2026-12-29, native and p-code):

- **Blanks behind the last backslash don't count: `x\ ` is `x\`,** whether `x` is a folder, a file or nothing at all. Seven names, each with one blank, with two, and with two backslashes and a blank, gave the same as `x\` in all nineteen statements, 399 rows. So `MkDir "new\ "` makes the folder, and `Open "new\ " For Input` is 53.
- **A blank before a backslash does count: `sub \x.txt` lies in a folder that isn't there,** also when there's a `sub`. The same errors as for `no\x.txt`, in all nineteen, with one blank or two, also with a bad name or a stream behind it. The obvious guess is that Windows takes the blank off, as it does at the end of a whole path: `ChDir "sub "` goes into `sub`.
