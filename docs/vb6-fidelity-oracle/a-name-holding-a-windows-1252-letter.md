## A name holding a Windows-1252 letter (2026-12-08, #6599, `/make`, native and p-code, SP6)

**The question.** Which of Windows-1252's non-ASCII letters may a VB6 name hold, at its start and after its first
letter? Does `Rem` followed by such a letter start a comment or a name? And do a name's upper- and lower-case forms
reach one variable? #6599 found both of HexIDE's grammars refusing `Sub Mañana()`, which VB6 builds. Their letter
lists hold ASCII, the umlauts, the acute, grave, circumflex and tilde vowels, and ç, and no other Windows-1252 letter.

**The probe.**
- **Build:** VB6 SP6 (VB6.EXE 6.00.9782), `/make`, native code and p-code. Each EXE ran on the guest's console.
  **Native and p-code logged the same lines.**
- **The guest:** ANSI code page 1252, system locale en-US.
- **The letters:** every byte from 0x80 to 0xFF that Windows-1252 decodes to a character .NET's `char.IsLetter`
  calls a letter. That's 74:
  - `ƒ ˆ Š Œ Ž š œ ž Ÿ ª µ º` (0x83, 0x88, 0x8A, 0x8C, 0x8E, 0x9A, 0x9C, 0x9E, 0x9F, 0xAA, 0xB5, 0xBA);
  - `À` to `Ö` (0xC0 to 0xD6), `Ø` to `ö` (0xD8 to 0xF6) and `ø` to `ÿ` (0xF8 to 0xFF).

  `ˆ`, 0x88, is the modifier letter circumflex, which .NET counts as a letter.
- **The source:** a standard module written on the guest in Windows-1252. `Sub Main` logged each row's value to a
  file, `Option Explicit` on for the first two projects and off for the third.

**What happened.**

| Project | Each letter `c`, at byte `xx` | VB6 |
|---|---|---|
| Start | `Dim caxx As Long: caxx = <byte>: L ...` | builds and runs for all 74: each prints its byte |
| After a letter | `Dim acxx As Long: acxx = <byte> + 1000: L ...` | the same, all 74 |
| `Rem` | `Dim Remcxx As Long`, then `Remcxx = 5` alone on a line, then print it | 5 for all 74: **`Rem` before such a letter is a name, not a comment.** An ASCII control, `Remax = 5`, printed 5 too |
| Case | no `Option Explicit`: `cqxx = 1: CQxx = 3`, then print `cqxx`, with `C` being `c` upper-cased | 3 for every pair: **one variable.** The ASCII control `aq61`/`AQ61` printed 3 |

**The case pairs tested:** the 34 lower-case letters whose upper case is also a Windows-1252 letter.
- **The pairs:** `š/Š`, `œ/Œ`, `ž/Ž`, `à/À` through `ö/Ö`, `ø/Ø` through `þ/Þ`, and `ÿ/Ÿ`.
- **Not tested:** `ß`, `ƒ`, `µ`, `ª`, `º` and `ˆ` have no upper case in Windows-1252.

**What the rows show:**
- **On code page 1252, every one of its letters may start a name or continue one.** That's the 74 above, `ˆ` among them.
- **`Rem` is a comment only when the next character can't continue a name,** for these letters as for ASCII.
- **Case folds across the code page's own pairs,** `ÿ` and `Ÿ` included.

**Not measured:**
- any other ANSI code page, such as 932 or 1251;
- `×` (0xD7) and `÷` (0xF7), which aren't letters, and the code page's other non-letters, in a name;
- a non-1252 character in a name, such as `ẽ` (U+1EBD), which a 1252 file can't hold;
- a name made only of such letters with no ASCII at all;
- procedure, constant, control and module names, beyond #6599's `Sub Mañana`.

**HexIDE, on main at `cb20a945c` (2026-12-08):**
- **The interpreter's grammar** lists, in `IDE/HexIDE.Runtime/Interpreter/Grammar/VB6.g4`'s `fragment LETTER` and `LETTERORDIGIT`:
  - ASCII;
  - `ä ö ü Ä Ö Ü`;
  - the acute, grave, circumflex and tilde vowels in both cases;
  - `ç Ç`, and three non-1252 letters, `ẽ ĩ ũ`, with their capitals.
- **The language server's grammar** (`VisualBasic6Lexer.g4`) lists the same letters in capitals, case-insensitively.
- **So both refuse:** `ƒ ˆ Š Œ Ž š œ ž Ÿ ª µ º Å Æ Ë Ï Ð Ñ Ø Ý Þ ß å æ ë ï ð ñ ø ý þ ÿ`, as a syntax error (#6599).
