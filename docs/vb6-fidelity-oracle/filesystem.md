## Filesystem (#1561) — vb6.exe 6.00.8176 (original release), MSVBVM60 6.00.9848 (SP6-level)

All rows are run-time results of `/make` EXEs (#1524).

**Native and p-code agree on every row**, so each one below holds for both. Every row is a run-time result from a compiled EXE run in session 0 in the oracle guest, on NTFS. Each operation ran under `On Error Resume Next`, and its `Err.Number` and `Err.Description` were logged.

### The fixture

The probe made `App.Path\fx` itself with `MkDir`. Inside it:
- `a.txt` holds 3 bytes and `b.txt` 2. The other files hold a byte or two each: `c.htm`, `d.html`, `x.tmp`, `y.tmp`.
- `h.txt` is set `vbHidden`, `r.txt` `vbReadOnly` and `s.txt` `vbSystem`.
- The directories are `sub`, which holds `in.txt`, and `empty`.

A file "open" below means open in the same program.

### CurDir

| Call | Result |
|---|---|
| `CurDir` | String, equal to `App.Path` (the process's working directory). `CurDir$` is String too |
| `CurDir("C")`, `CurDir("c")`, `CurDir("C:\Windows")` | `C:\…`: only the first character counts, in either case |
| `CurDir("")` | the same as `CurDir` |
| `CurDir("Q")`, a drive that doesn't exist | **68** Device unavailable |
| `CurDir("1")` | **5** Invalid procedure call or argument |

### MkDir and RmDir

| Call | Result |
|---|---|
| `MkDir` a new directory | made |
| `MkDir base & "\slash\"`, with a trailing backslash | made |
| `MkDir` an existing directory | **75** Path/File access error |
| `MkDir` onto an existing file | **75** |
| `MkDir` with a missing parent | **76** Path not found. No intermediate directories are made |
| `MkDir ""` | **76** |
| `RmDir` an empty directory | removed |
| `RmDir` a directory that isn't empty | **75** |
| `RmDir` a missing directory | **76** |
| `RmDir` a file | **76** |
| `RmDir base & "\w*"`, with a wildcard | **76**, and the directory survives |
| `RmDir ""` | **76** |

### FileLen, FileDateTime and GetAttr

| Call | Result |
|---|---|
| `FileLen("a.txt")` | Long 3 |
| `FileLen` of a hidden file | Long 1: hidden files are not skipped |
| `FileLen` of a directory | Long 0 |
| `FileLen` of a missing file, or of `""` | **53** File not found |
| `FileLen` with a wildcard | **52** Bad file name or number |
| `FileLen` of a file open for Output with 5 bytes `Print`ed, before `Close` | Long **0**: what is on disk, not what is buffered |
| … after `Close` | Long 5 |
| `FileDateTime(file)` | **Date**, whole seconds, today's date |
| `FileDateTime` of a directory | Date |
| `FileDateTime` of a missing file | **53** |
| `FileDateTime` with a wildcard | **52** |
| `GetAttr` of a normal file just written | Long **32** (`vbArchive`) |
| `GetAttr` of a directory | Long 16 |
| `GetAttr` of `sub\`, with a trailing backslash | Long 16 |
| `GetAttr` of hidden, read-only and system files | Long 2, 1 and 4. `SetAttr` replaces the whole set, so Archive is gone |
| `GetAttr("C:\")` | Long 22 (Directory, System and Hidden) |
| `GetAttr` of a missing file, or of `""` | **53** |
| `GetAttr` with a wildcard | **52** |

### SetAttr

| Call | Result |
|---|---|
| `SetAttr f, vbNormal`, then `GetAttr` | 0 |
| `vbArchive` | 32 |
| `vbReadOnly Or vbHidden Or vbSystem Or vbArchive` | 39 |
| `SetAttr` back to `vbNormal` | 0 |
| `SetAttr f, vbDirectory` or `vbVolume` | **5** |
| `SetAttr` a directory to `vbHidden` | `GetAttr` gives 18: the Directory bit is kept |
| … then to `vbNormal` | 16 |
| `SetAttr` a missing file | **53** |
| `SetAttr` with a wildcard | **52** |
| `SetAttr` a file open for **Append** | **55** File already open |
| `SetAttr` a file open for **Input** | allowed |

### FileCopy

| Call | Result |
|---|---|
| `FileCopy a.txt, e.txt` | copied, length 3 |
| onto an existing file | overwritten |
| onto a read-only target | **75** |
| onto a **hidden** target | **75** |
| from a read-only source | the copy is **32**: the attributes are not copied, and the copy gets Archive |
| from a missing source | **53** |
| into a missing directory | **76** |
| onto a directory, or from a directory | **75** |
| onto itself | **70** Permission denied |
| with a wildcard in the source | **52** |
| from a file open for **Output** | **55** |
| onto a file open for Output | **55** |
| from a file open for **Input** | allowed |

### Name … As …

| Call | Result |
|---|---|
| `Name e.txt As f.txt` | renamed |
| onto an existing file | **58** File already exists |
| from a missing file | **53** |
| onto itself | no error |
| `f.txt As F.TXT` | renamed: `Dir` then lists `F.TXT` |
| a directory | renamed |
| into another directory | moved |
| into a **missing** directory | **53**, not 76 |
| with a wildcard | **52** |
| a file open for Input | **55** |
| a read-only file | renamed |

### Kill

| Call | Result |
|---|---|
| a file | deleted |
| a missing file, or `""` | **53** |
| `*.tmp`, matching 2 files | both deleted |
| `*.zzz`, matching nothing | **53** |
| `q?.dat` | both deleted |
| a **read-only** file | **75** |
| a **hidden** file, or a **system** file | **53**: `Kill` does not see them |
| `*.log` matching a hidden and a normal file | the normal one deleted, the hidden one kept, no error |
| a directory | **53** |
| a file open for Input | **55** |

### Dir

| Call | Result |
|---|---|
| `Dir()` before any `Dir(pattern)` | **5** Invalid procedure call or argument |
| `Dir()` after a listing has returned `""` | **5** |
| `Dir("*.txt")` | read-only files included, hidden and system left out. Order: `a,b,i,ko,n,n2,r,w,w2` |
| `Dir(p, 0)` | the same as `vbNormal` |
| `Dir(p, vbHidden)` | adds hidden files |
| `Dir(p, vbSystem)` | adds system files |
| `Dir(p, vbReadOnly)` | the same as `vbNormal` |
| `Dir(base & "\*", vbDirectory)` | `.`, `..`, then files and directories together, in name order |
| `Dir("*.htm")` | **`c.htm` and `d.html`**: the extension matches through the 8.3 short name |
| `Dir("?.txt")` | one-character names only |
| `Dir("A.TXT")` | `a.txt`: no case, and the name comes back as stored |
| `Dir` and `Dir$` | both String |
| `Dir(base, vbDirectory)` | `fx`, the directory's own name |
| `Dir(base)`, with no `vbDirectory` | `""` |
| `Dir(base & "\")` | the first file, `a.txt` |
| `Dir(base & "\", vbDirectory)` | `.` |
| no match, or a missing directory | `""`, not an error |
| `Dir("")` | the first file in `CurDir`. Here that is `err.log`, the `/make` log |
| `Dir("fx\a.txt")` | resolves against `CurDir` |
| `Dir("C:\", vbVolume)` | `""` here, but the guest's volume has no label, so this decides nothing |
| `Dir(base & "\*", vbVolume Or vbDirectory)` | `.`: with another bit, `vbVolume` acts as `vbDirectory` |
| attribute 1024, or -1 | **5** |
| `Dir(Null)` | **13** Type mismatch |
| `Dir("*.txt")`, then `Dir("*.htm")`, then `Dir()` | `d.html`: a new pattern restarts the listing |
| the listing's file `Kill`ed mid-listing, then `Dir()` | carries on to the next file |

### Deliberate host divergences

| Case | HexIDE behaviour |
|---|---|
| `*.htm` | Matches long names only: `c.htm`, not `d.html`; NTFS 8.3 aliases are not consulted. |
| Unix hidden/system | Uses .NET `File.GetAttributes`: leading-dot names are Hidden, System is never reported. `GetAttr` reports those host bits; `Kill` skips dot-files, and `Dir` excludes them unless vbHidden is supplied. |
| Unix `SetAttr` | Sets attributes the host can hold and drops unsupported bits. Hidden cannot be set or removed by this call (it follows the name); System and Archive are dropped. ReadOnly follows host permissions. |
| Name order | `StringComparer.OrdinalIgnoreCase` on every host. |
| Current directory | Shared with `Open`: project folder initially, then the interpreter-local directory selected by `ChDir`; backslashes become host separators on Unix. Drive-specific `CurDir` is unavailable on Unix (68). |
| Root attributes | `GetAttr` reports host attributes, so roots need not have the oracle guest's Hidden/System bits. |

Named arguments to the five new intrinsics were not measured by this probe. They have been since, and run: see
[named arguments](named-arguments.md). An unsaved project still has no initial folder; relative paths and `CurDir` are refused until `ChDir` selects an absolute directory, as with `Open`.

### Kill given a folder and no name (2026-12-23, #7956, `/make`, native and p-code, SP6)

**The question.** `Dir(base & "\")` lists the folder. Does `Kill base & "\"` delete it? `Kill App.Path & "\" & sName` with an
empty `sName` asks exactly that.

**The probe.** `t` holds two files and `sub`, which holds one more. The listing of every folder is taken before and after. Both builds logged the same.

| Statement | Err | Deleted |
|---|---|---|
| `Kill "t\"`, `Kill "t/"`, `Kill "t\\"` | 53 | nothing |
| `Kill "t\ "`, a space after the separator | 53 | nothing |
| `Kill "t\."`, `Kill "t\.."`, `Kill "t\..."`, `Kill "t\ ."`, `Kill "t\. ."` | 53 | nothing |
| `Kill "t\..\"` | 53 | nothing |
| `Kill "t"`, `Kill "t\sub\"` | 53 | nothing |
| `Kill "."` and `Kill " "`, with `t` the current directory | 53 | nothing |

So `Kill` needs a name at the end of its path. HexIDE read a path that ends in a separator as `*`, which is `Dir`'s rule, and
deleted the folder's files. `t\..\` deleted the parent's ([#7956](https://github.com/hexide-io/HexIDE/issues/7956)).

**The other statements, given `t\`, `t\ ` and `t\.`,** lose nothing in VB6 or in HexIDE:

| Statement | `t\` and `t\ ` | `t\.` |
|---|---|---|
| `FileCopy` from it, or to it | 76 | 75 |
| `Name "t\" As "moved"` | the folder is renamed | the same |
| `Name "src.txt" As "t\"` | 58 | 58 |
| `SetAttr` with vbReadOnly or vbHidden | the folder's attributes change | the same |
| `Open` For Output, Append, Binary, Random or Input | 76 | 75 |
| `RmDir`, with files in it; `MkDir` | 75 | 75 |
| `GetAttr` | no error | no error |
| `FileLen` | **53** | **no error** |

`RmDir "empty\"` removes an empty folder, `MkDir "made\"` makes one, and `Name "empty" As "moved\"` renames one.

### Every pattern, through Kill and Dir (2026-12-23, #7971, #8019, `/make`, native and p-code, SP6)

**The question.** Which files does each wildcard take, and do `Kill` and `Dir` agree?

**The probe.** 88 patterns, each through `Dir` and then `Kill`, over a folder made afresh with these 17 files: `a`, `ab`, `abc`, `a.txt`, `ab.txt`, `a.b.txt`, `abc.d`, `a.tar.gz`, `log1.txt`, `log12.txt`, `log123.txt`, `README`, `page.html`, `page.htm`, `long file name.text`, `.dot`, `x y`.
The disk keeps 8.3 short names. Both builds logged the same.

| Pattern | `Dir` lists | `Kill` deletes |
|---|---|---|
| `*` `*.*` `*. ` `*.* ` `* ` `*.*.` `*.*.*` `????????.???` `*.*?` `*?` `?*` `*?.` `**` `*.**` | all 17 | the same |
| `*.` `*..` | `a`, `ab`, `abc`, `README`, `.dot`, `x y` | **all 17** |
| `a*.` `a*..` | `a`, `ab`, `abc` | `a`, `ab`, `abc`, `a.txt`, `ab.txt`, `a.b.txt`, `abc.d`, `a.tar.gz` |
| `?.` `a. ` `?` `>` | `a` | the same |
| `??.` `a?.` `??` | `a`, `ab` | the same |
| `a*. ` | `a`, `ab`, `abc`, `a.txt`, `ab.txt`, `a.b.txt`, `abc.d`, `a.tar.gz` | the same |
| `a.*` | `a`, `a.txt`, `a.b.txt`, `a.tar.gz` | the same |
| `a.*.` | `a`, `a.txt` | `a`, `a.txt`, `a.b.txt`, `a.tar.gz` |
| `ab.` `a*b` `*b` | `ab` | the same |
| `a.txt.` `a.txt ` `?.txt` `a"txt` | `a.txt` | the same |
| `???` `>>>` | `a`, `ab`, `abc`, `x y` | the same |
| `????????` `<` | `a`, `ab`, `abc`, `README`, `.dot`, `x y` | the same |
| `?.*` | `a`, `a.txt`, `a.b.txt`, `a.tar.gz`, `.dot` | the same |
| `??.*` | `a`, `ab`, `a.txt`, `ab.txt`, `a.b.txt`, `a.tar.gz`, `.dot` | the same |
| `??.txt` `???.txt` | `a.txt`, `ab.txt` | the same |
| `log?.txt` `log?.*` | `log1.txt` | the same |
| `log??.txt` | `log1.txt`, `log12.txt` | the same |
| `log???.txt` `log*.t?t` | `log1.txt`, `log12.txt`, `log123.txt` | the same |
| `README.*` `readme.*` `README.` `README?` `README.?` | `README` | the same |
| `abc.?` `abc.??` `abc.*` | `abc`, `abc.d` | the same |
| `a*b*` | `ab`, `abc`, `ab.txt`, `a.b.txt`, `abc.d` | the same |
| `*a*` | `a`, `ab`, `abc`, `a.txt`, `ab.txt`, `a.b.txt`, `abc.d`, `a.tar.gz`, `README`, `page.html`, `page.htm`, `long file name.text`, `x y` | the same |
| `*.t*` | `a.txt`, `ab.txt`, `a.b.txt`, `a.tar.gz`, `log1.txt`, `log12.txt`, `log123.txt`, `long file name.text` | the same |
| `*.txt` `*.TXT` `<.txt` | `a.txt`, `ab.txt`, `a.b.txt`, `log1.txt`, `log12.txt`, `log123.txt` | the same |
| `*.htm` `*.htm?` `*.ht*` `page.htm?` | `page.html`, `page.htm` | the same |
| `*.html` | `page.html` | the same |
| `*.text` `*.tex` `long*` `longfi*` `LONGFI~1.TEX` | `long file name.text` | the same |
| `*~*` | `a.b.txt`, `a.tar.gz`, `page.html`, `long file name.text`, `.dot`, `x y` | the same |
| `*.gz` `*.tar.*` `a.tar*` | `a.tar.gz` | the same |
| `*.tar` `a\|b` `nothing*` `*.zzz` | none | the same |
| `*.d*` | `abc.d`, `.dot` | the same |
| `.*` `.dot` `*.dot` `.d?t` | `.dot` | the same |
| `x y` `x?y` `x *` | `x y` | the same |

`a|b` is 52 through `Dir`. A pattern that finds nothing is `""` through `Dir` and 53 through `Kill`.

**The rules the table shows:**
- **`?` never matches a dot.** It matches one character, or nothing at the end of a name or before a dot: `???.txt` takes `a.txt`
  and `ab.txt`, and leaves `a.b.txt`.
- **`.*` and `*.*` match a name with no dot,** so `README.*` takes `README`.
- **`Kill` drops the dots and spaces at the end of a pattern, and `Dir` doesn't drop a dot after `*`.** So `Dir("*.")` lists the
  names with no extension, and **`Kill "*."` deletes everything.** The obvious guess, from `dir *.` at a command prompt, was that
  `Kill` would take only those names too. It was expected otherwise here, and measuring it first is what settled it.
- **`<`, `>` and `"` work as wildcards,** as they do inside Windows: `<` for `*`, `>` for `?` and `"` for a dot.
- **A file's short name counts.** That's how `*.htm` takes `page.html`, `*.tex` takes `long file name.text`, and `*~*` takes six files
  with no `~` in them.

**In HexIDE:** `?` matched a dot, so `Kill "???.txt"` deleted `a.b.txt` ([#7971](https://github.com/hexide-io/HexIDE/issues/7971)). For 36 of the patterns it finds fewer files
than VB6 ([#8019](https://github.com/hexide-io/HexIDE/issues/8019)). **Short names are left out on purpose:** HexIDE matches the long name only, so `Kill "*.htm"` leaves
`page.html` alone.

### Null, and a copy's date (2026-12-23, #8005, `/make`, native and p-code, SP6)

**The probe.** Each statement alone under `On Error Resume Next`, and a `FileCopy` of a file dated before today. Both builds logged the same.

| Statement | Err |
|---|---|
| `Kill`, `MkDir`, `RmDir`, `ChDir`, `ChDrive`, `SetAttr`, `GetAttr`, `FileLen`, `FileDateTime`, given `Null` | 94 |
| `FileCopy` or `Name` with `Null` on either side; `Open Null` | 94 |
| `Dir(Null)` | **13** |

**`FileCopy` keeps the source's date and time,** over a file that's already there too. HexIDE dated the copy now, and gave 53, 75, 76
or no error for the Nulls ([#8005](https://github.com/hexide-io/HexIDE/issues/8005)).

**Still not measured:** `Dir("C:\", vbVolume)` on a volume with a label. The guest's has none.

### A folder with a slash and no name, and Empty (2026-12-23, #8005, `/make`, native and p-code, SP6)

**The probe.** `u`, `t` and `empty` are folders beside the program, and `emp` is a Variant never assigned. Each statement ran alone under
`On Error Resume Next`. Both builds logged the same.

| Statement | Result |
|---|---|
| `FileCopy "u\", "x.txt"`; `FileCopy "old.txt", "u\"` | 76 |
| `FileLen("u\")`, `FileDateTime("u\")`, `Kill "u\"` | 53 |
| `FileLen("u")` | 0, with no error |
| `GetAttr("u\")`, `SetAttr "u\", 0` | 16, and no error |
| `Open "u\" For Input` | 76 |
| `Name "t\" As "moved"`; `Name "empty" As "moved2\"` | renames the folder |
| `MkDir "made\"`, `RmDir "made\"` | makes it, and removes it |
| `Kill emp` | **13** |
| `MkDir emp`, `ChDir emp` | 76 |
| `ChDrive emp` | no error |
| `Open emp For Input` | 75 |

A copy of a read-only file has the source's date, and `GetAttr` of it is 32: it isn't read-only.

### At the edges: closed folders, a NUL in the path, files of 2 GB, empty names (2026-12-28, `/make`, p-code, SP6)

**The question.** What do the file functions say where a program can't do much about it, and can `On Error` catch it? Until now HexIDE ended the program in three of these.

**The probe.** Each statement alone under `On Error Resume Next`, on Windows 10 as an administrator. Three folders that may not be listed: `C:\System Volume Information`, the old
link `C:\Documents and Settings`, and one of the probe's own, closed with `icacls /deny Everyone:(RD)` and with `a.txt` in it. Files made with `fsutil file createnew`.

| In a folder that may not be listed | |
|---|---|
| `Dir` of `*`, of the folder with a backslash, of a name in it, with 55 as well | **52** |
| `Dir$` without arguments after that | `""` |
| `Dir` of the folder itself with 55 | its name |
| `FileLen`, `FileDateTime` of a name in it, also of a file that can be opened | 5 |
| `Kill` of `*` or a name in it, also of a file that's there | 53 |
| `GetAttr` of the file that's there; `Open`, `FileCopy`, `Name`, `MkDir`, `RmDir`, `ChDir` | as anywhere |
| `Dir("a.txt\x")`, where `a.txt` is a file | 52. In a folder that isn't there it's `""` |

**A path ends at its first NUL,** in `Dir`, `FileLen`, `FileDateTime`, `GetAttr`, `SetAttr`, `Open`, `FileCopy`, `Name`, `MkDir`, `RmDir`, `ChDir` and `Kill` alike. `"a.txt" & Chr$(0) & "xyz"`,
two NULs and 200 of them are all `a.txt`. One that begins with a NUL is an empty name.

**An empty name:**

| Statement | |
|---|---|
| `FileCopy "", x` and `Name "" As x`, whatever `x` is | 75 |
| `FileCopy "a.txt", ""` | 75 |
| `Name "a.txt" As ""` | 58 |
| from a file that isn't there, to `""` or to a missing folder | 53 |

**A file's length is a Long's 32 bits:**

| Length | `FileLen` | `LOF` |
|---|---|---|
| 2,147,483,647 | 2147483647 | 2147483647 |
| 2,147,483,648 | -2147483648 | -2147483648 |
| 3,000,000,000 | -1294967296 | -1294967296 |
| 4,294,967,301 | **5** | **52** |

**`FileCopy` onto the source by another name is 70, and the file stays whole.** Measured in both directions for other capitals, a short name (`ALONGN~1.TXT`), a hard link, a
symbolic link, and a folder's junction with the file behind it. Onto a link to some other file it's a copy like any other: that file has the text then, and the link is still one.

**The same 70 for a file that somebody has open,** measured with `CreateFile` for reading and for writing, and each of the eight ways to share:

| Held | |
|---|---|
| the target, in any of the 16 ways, `FILE_SHARE_READ` and `WRITE` and `DELETE` together included | 70, and it's as it was |
| the source, for writing, in any way | 70 |
| the source, for reading, with `FILE_SHARE_READ` or without | copied; 70 |

`FileCopy` copies one of 2 GB. That `LOF` gives up past 4 GB and `FileLen` doesn't is no slip of the probe's: both were asked of the same file.

**Short names count.** `Dir`, `FileLen` and `Kill` find `a long name.txt` by `ALONGN~1.TXT`, and `Dir` answers with the long one. `Dir("ALONGN~*")` finds it too.

**`GetAttr` gives every attribute,** not only the seven that VB6 has names for: 9238 for `C:\Documents and Settings`, a link that isn't indexed.

**In HexIDE,** in `FileFunctionEdgeTests`: all of this, but for `FileLen` and `FileDateTime` in a closed folder, which say what they know of a file there; `Dir("ALONGN~*")`; and `GetAttr`, which gives the named seven.
