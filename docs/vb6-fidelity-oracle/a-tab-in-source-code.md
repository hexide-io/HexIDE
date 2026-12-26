## A tab in source code becomes spaces, 8 wide (2026-12-22, #7687, `/make`, native and p-code, SP6)

**Asked because** a bang key holding a tab read 4 spaces (#7252, b8c in
[five statement shapes](five-statement-shapes-vb6-compiles-from-the-corpus.md)). That tab was the line's 13th
character, so "to the next stop, 4 wide" and "always 4 spaces" both fitted. Nothing had measured a string literal.

**The probe.** t7687, VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on 2026-12-22 (hexide-int). The two builds logged the same lines. Each line holds a real tab character, in `s = "a<tab>b"` or in `c![a<tab>b]`,
pushed along by leading spaces. The Collection `c` holds one item for each key of `a`, 1 to 9 spaces and `b`, and one
for the key with a real tab.

| The tab is the line's character | In a string literal | In a bang key |
|---|---|---|
| 7 | 2 spaces | not run |
| 8 | 1 | not run |
| 9 | **8** | **8** |
| 10 | 7 | 7 |
| 11 | 6 | 6 |
| 12 | 5 | 5 |
| 13 | 4 | 4 |
| 14 | 3 | 3 |
| 15 | 2 | 2 |
| 16 | not run | 1 |
| 17 | not run | **8** |

`InStr(s, vbTab)` was 0 in every literal, and `Len(s)` counted the spaces.

| Other lines | Result |
|---|---|
| `<tab>s = "a<tab>b"`, one leading tab | 2 spaces: the leading tab took the line to column 8 first |
| `s = "<tab>"`, the tab at character 6 | 3 spaces |
| `s = "a<tab><tab>b"`, at characters 7 and 8 | 10 spaces: 2, then 8 |
| `#Const K = "a<tab>b"`, the tab at character 14 | `K` holds 3 spaces |
| `Dim [a<tab>b] As Long` | "Syntax error" at compile time |

**The editor's setting isn't the width.** `TabWidth` under
`HKCU\Software\Microsoft\VBA\Microsoft Visual Basic` wasn't set in the guest. With it set to 2, t7687 was built and
run again, and every row was the same. The value was then removed.

**What it shows.** When `/make` reads a module, a tab becomes spaces up to the next stop, 8 wide: characters 9, 17 and
so on start a stop. (discriminating: `9`; rules out stops 4 wide, and a fixed 4 spaces) A tab inside a string literal
is no exception, so the running program never sees it.

**Not measured:** what the IDE makes of the tab when it opens or saves the module, a tab in a comment, and a tab after
a character that takes two bytes.

**HexIDE** keeps a tab in a string literal as a tab, so `Len` and `InStr` answer differently from VB6.

### In the IDE, in a comment, and on a save (2026-12-25, #7687, IDE, SP6)

**The questions.** What does the IDE make of a tab when it opens a module, and what does it write back? Is a tab in a comment treated the same?

**The probe.** VB6's IDE, SP6 (6.00.9782), a fresh vb6.exe for each case, in a Windows 10 guest's console session through the agent on 2026-12-25 (hexide-vb6), en-GB, 96 dpi. A module with a tab in each of the places below was opened, a comment line
was added below its last procedure, and Ctrl+S saved it. The file's bytes were read. In a second run the module was only opened, and *Save Project* chosen.

| In the file | Saved after the edit |
|---|---|
| a leading tab, before `Dim s As String` | 8 spaces |
| a tab between the statement and its comment | spaces to the same column |
| `s = "a<tab>b"` with the tab as the 11th character | 6 spaces, inside the literal |
| `s = "x" <tab>& "y"`, between two parts of a statement | one space: `"x" & "y"` |
| `' a<tab>whole<tab>line`, a comment | 5 spaces and 3: to columns 9 and 17 |
| `Rem r<tab>m` | 3 spaces |

- **A module that is edited and saved has no tab left.** Each became spaces to the next stop, 8 wide, as in `/make`, in a comment as in code. Between two parts of a statement VB6 then puts its own single space.
- **A module that isn't edited isn't written,** and kept all 11 of its tabs through *Save Project*.

**Not measured:** a tab after a character that takes two bytes; a tab typed or pasted in the code window; the *Tab Width* option at another number.
