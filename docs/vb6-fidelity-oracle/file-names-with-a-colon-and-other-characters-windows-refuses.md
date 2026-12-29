## File names with a colon, and with other characters Windows refuses (2026-12-28, `/make`, native and p-code, SP6)

**The question.** Is `Dir("a.txt:s")` an error or `""`? And `Kill`, `FileLen` and `Open` with the same name?

**The probe.** 20 names and 20 statements, 400 rows, on Windows 10 and NTFS. Each row ran in a new folder with a file `a.txt` of 5 bytes and a folder `sub`, and the folder was listed afterwards. Native and p-code gave the same.

Each statement has a number of its own for the same bad name:

| | `a.txt:s`, no such stream | `a.txt:`, `:s`, `a\|b` | `a<b`, `a>b.txt` | `a:b:c`, `Q:a.txt`, no such drive | `none.txt`, not there |
|---|---|---|---|---|---|
| `Dir`, also with `vbDirectory` | **52** | 52 | `""` | `""` | `""` |
| `Kill` | **53** | 53 | 53 | 53 | 53 |
| `FileLen`, `FileDateTime` | **5** | 5 | 53 | 76 | 53 |
| `GetAttr` | 53 | 5 | 5 | 76 | 53 |
| `SetAttr` | 53 | 53 | 53 | 53 | 53 |
| `Open For Input` | **53** | 52 | 52 | 76 | 53 |
| `Open For Output`, `Append`, `Binary`, `Random` | **opens** | 52 | 52 | 76 | makes the file |
| `MkDir` | 76 | 76 | 76 | 76 | makes it |
| `RmDir`, `ChDir` | 76 | 76 | 76 | 76 | 76 |
| `Name "a.txt" As` it | 5 | 5 | 5 | 53 | renames |
| `Name` it `As "z.txt"` | 53 | 5 | 5 | 53 | 53 |
| `FileCopy "a.txt",` it | copies | 52 | 52 | 76 | copies |
| `FileCopy` it`, "z.txt"` | 53 | 52 | 52 | 76 | 53 |

52 is "Bad file name or number", 53 "File not found", 5 "Invalid procedure call or argument", 76 "Path not found".

**`a.txt:s` isn't refused by Windows: it's a second stream of `a.txt`.**

- `Open "a.txt:s" For Output` writes into the stream, and `a.txt` keeps its 5 bytes. `none.txt:s` leaves an empty `none.txt` behind, and `sub:s` works on a folder.
- With the stream there, `Open For Input` and `Append` use it, `LOF` is its length, `FileCopy` copies it, and `GetAttr` and `SetAttr` take the file's attributes. **`Dir` is 52, `FileLen` 5 and `Kill` 53 all the same.** `Name` gives 5 for it.
- `a.txt::$DATA` is the file itself for `Open`, `GetAttr`, `SetAttr`, `FileCopy` and `Name`, but not for `Dir`, `FileLen` and `Kill`.

**One letter in front of a colon is a drive.** `C:a.txt` is the file in that drive's current folder, for each statement that takes a file.

**With `*` or `?`:** `a?.txt` is found by `Dir` and `Kill`. In `Open`, `FileLen`, `FileDateTime`, `GetAttr`, `SetAttr`, `Name` and `FileCopy` it's 52, in `MkDir`, `RmDir` and `ChDir` 76.

`MkDir "a.txt"`, with the file there, is 75, "Path/File access error". `FileCopy "a.txt", "a.txt"` is 70, "Permission denied".
