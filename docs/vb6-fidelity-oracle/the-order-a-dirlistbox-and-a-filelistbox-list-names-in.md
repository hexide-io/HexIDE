## The order a DirListBox and a FileListBox list names in (2026-12-07, #164, `/make`, native and p-code, SP6)

**Asked because** the review of #164's run-time slice found HexIDE listing the same names in two orders. Its
DirListBox sorted them with .NET's invariant culture, which put `a-c` before `ab`. Its FileListBox sorted them by
code point, ignoring case, which put `_u.txt` and `~t.txt` after `r.txt`. The measured rows in
`the-filesystem-controls-at-run-time.md` hold only names the two orders agree on, so they couldn't tell them apart.

**The probe.** VB6 SP6 (6.00.9782), `/make`, native code and p-code, which logged the same lines.
- **The guest:** Windows 10, culture en-GB, system and user locale en-US.
- **The tree:** `C:\p164s\start` held 16 folders and 16 files, the files named as the folders with `.txt` added, none
  of them Hidden, System or ReadOnly:
  `_u`, `~t`, `-h`, `'q`, `#n`, `!x`, `a-c`, `ab`, `a b`, `a_b`, `Alpha`, `beta`, `10`, `9`, `Zed`, `q`.
- **The program:** `Sub Main` ran `ChDrive "C"` and `ChDir "C:\p164s\start"`, loaded a form holding `Dir1` and
  `File1` with their defaults, and wrote each `Dir1.List(i)` and `File1.List(i)` from 0 to `ListCount - 1` to a file.

**What VB6 listed.** `Dir1.ListCount` and `File1.ListCount` were both 16, and both lists were in one order:

| i | `Dir1.List(i)` | `File1.List(i)` |
|---|---|---|
| 0 | `C:\p164s\start\!x` | `!x.txt` |
| 1 | `C:\p164s\start\#n` | `#n.txt` |
| 2 | `C:\p164s\start\_u` | `_u.txt` |
| 3 | `C:\p164s\start\~t` | `~t.txt` |
| 4 | `C:\p164s\start\10` | `10.txt` |
| 5 | `C:\p164s\start\9` | `9.txt` |
| 6 | `C:\p164s\start\a b` | `a b.txt` |
| 7 | `C:\p164s\start\a_b` | `a_b.txt` |
| 8 | `C:\p164s\start\ab` | `ab.txt` |
| 9 | `C:\p164s\start\a-c` | `a-c.txt` |
| 10 | `C:\p164s\start\Alpha` | `Alpha.txt` |
| 11 | `C:\p164s\start\beta` | `beta.txt` |
| 12 | `C:\p164s\start\-h` | `-h.txt` |
| 13 | `C:\p164s\start\q` | `q.txt` |
| 14 | `C:\p164s\start\'q` | `'q.txt` |
| 15 | `C:\p164s\start\Zed` | `Zed.txt` |

**What the rows settle:**
- **Both lists use one order.**
- **A hyphen and an apostrophe are skipped:** `a-c` sorts as `ac`, after `ab`; `-h` as `h`, after `beta`; and `'q` as
  `q`, just after `q` itself.
- **Other symbols, and a space, come before digits, and digits before letters.** `10` comes before `9`: it's text, not
  a number.
- **This is a Sorted ListBox's order.** Where the two pages measured the same kinds of name, they agree, compared by
  reading both, not measured side by side: in `the-order-a-sorted-listbox-or-combobox-keeps.md` `_a` and `~a` come
  before the digits, `"a b"` and `a_b` before `ab`, `a-b` after `ab`, and `'a` and `-a` just after `a`.

**Not measured:** a name starting with `[`, which a Sorted ListBox puts last; names outside ASCII; another locale.

**In HexIDE.** #164.

## What a FileListBox's Pattern and FileName take (2026-12-22, #8002, `/make`, native and p-code, SP6)

**The question.** `FileName` can name a file, a folder or a pattern. What happens when it names nothing, and which patterns are
refused? (hexide-docs, sitting 9. A folder `f` holding `a.txt`, `b.txt` and `c.dat`, with `Pattern` at `*.*` each time.)

| `FileName =` | After |
|---|---|
| `"a.txt"`, `"A.TXT"` | `Pattern` is the text as given, one file listed and selected, `FileName` `a.txt` |
| a full path to `b.txt` | the same, in that folder |
| `"*.txt"`; `"*.zzz"` | a pattern: two files; none; nothing selected |
| `"..\*.frm"`, a full path to `*.bas` | moves there, with that pattern |
| a full path to the folder | moves there, with `*.*` |
| `""`, `"   "` | `*.*` |
| `"nofile.txt"`, `"a<b"`, `5` | **53** |
| `"nofolder\a.txt"` | **76** |
| `"a/b"` | **380** |

| `Pattern =` | After |
|---|---|
| `"*.txt;*.dat"` | both lists |
| `"*.txt; *.dat"`, with a space | `*.txt` only |
| `""`, `"   "` | `*.*` |
| `"a<b"`, `"a>b"`, `"a\|b"`, `"a""b"`, `"a,b"`, `"[ab].txt"`, a tab or a control character | taken: nothing matches |
| `";"`, `"a/b"`, `"a\b"`, `"a:b"`, 300 letters | **380** |

**An error leaves the pattern, the list and the selection as they were.** With `Pattern` at `*.dat`, `FileName = "a.txt"` still selected `a.txt`.
