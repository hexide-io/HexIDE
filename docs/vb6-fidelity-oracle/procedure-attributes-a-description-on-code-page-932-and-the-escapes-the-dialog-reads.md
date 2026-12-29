## Procedure Attributes: a description on code page 932, and the escapes the dialog reads (2026-12-08, #6196, IDE, SP6)

**On a double-byte code page, the Procedure Attributes dialog cuts a description at 254 bytes, not 254 characters.**
A character the cut splits is written as `81 45`, so the line can hold 255 bytes. A trail byte of `0x5C` is never
taken for a backslash, writing or reading. On code page 1252, the dialog reads a backslash before any character other
than `r`, `n` or another backslash as nothing: `\t` shows as `t`, and a backslash at the end disappears. Control
characters other than tab, CR and LF are written as their raw bytes.

#6196 asked these three things after *What a description's characters become (#6077)*, in
`member-attributes-where-vb6-attaches-them-and-what-its-ide-writes.md`, left them open. HexIDE's dialog refuses each
of them until they're measured.

**The probe.**
- **The software:** VB6.EXE 6.00.9782 (SP6) on the Win10-C clone of the oracle VM.
- **The cases:** one Standard EXE project per case, holding only `Class1`, with the canonical 13-line header and
  `Public Function F() As Long`. One fresh vb6.exe per case, driven on the guest's console with `SendKeys`, as #6077's
  section was.
  - Each case opened Tools > Procedure Attributes on `F`, read the dialog's controls with `WM_GETTEXT`, and pressed OK.
  - It then saved with File > Save Project, and `Class1.cls` was read back as bytes.
- **A check of the rig first:** two of #6077's cases, run again on this clone at code page 1252, wrote the page's
  bytes: `78 4F 80 3F 79` for `x`, Ω, €, 日, `y`, and `"ab\r\ncdz"` for the loaded `ab\r\ncd` with `z` typed.
- **Code page 1252 rows:** the clone as it stands, with system locale en-US (ANSI code page 1252) and user locale en-GB.
- **Code page 932 rows:** taken under a Hyper-V checkpoint, which was restored afterwards.
  - `Set-WinSystemLocale ja-JP` and a restart from inside the guest gave code page 932 (`GetACP`), with the user
    locale still en-GB.
  - `Set-Culture ja-JP` and another restart then gave user locale 1041 too.
  - Every code page 932 row was run in both states, and wrote the same bytes in both.
- **The clipboard on code page 932.** Text put on the clipboard with PowerShell's `Set-Clipboard` still pasted as code
  page 1252 bytes: `x`, Ω, €, 日, `y` was written `78 4F 80 3F 79`, as on 1252.
  - Reasoned, not checked: Windows converts the clipboard's Unicode text for an ANSI program by the clipboard's
    locale, which follows the keyboard (en-US here), not the system's code page.
  - So the double-byte rows put the code page 932 bytes on the clipboard as `CF_TEXT` themselves, with `CF_LOCALE`
    1041 and the same text as `CF_UNICODETEXT`.
  - That route wrote `x`, Ω, ?, 日, `y` as `78 83 B6 3F 93 FA 79`. The `?` is the rig's own conversion of €, which
    code page 932 lacks, so this row says nothing about VB6's handling of €.

### The escapes the dialog reads (code page 1252)

Each case held one escape, loaded from the file. The dialog's Description box was read, then `z` was typed at the end,
so that OK wrote the line again.

| `VB_Description` in the file | The box showed | Written after `z` was typed |
|---|---|---|
| `"a\tb"` | `atb` | `"atbz"` |
| `"c\qd"` | `cqd` | `"cqdz"` |
| `"e\""f"`, the VB string `e\"f` | `e"f` | `"e""fz"` |
| `"g\Rh"` | `gRh` | `"gRhz"` |
| `"i\"`, a backslash last | `i` | `"iz"` |
| `"j\0k"` | `j0k` | `"j0kz"` |

#6196 suggested one line holding `"a\tb c\qd e\"f"`. That isn't one VB string, since its `\"` ends the string, so
each escape had a case of its own, with the quote doubled.

**Readings:**
- **A backslash before any character other than `r`, `n` and `\` is read as nothing,** and the character after it is
  kept. #6077's section measured the other three: `\r` and `\n` read as CR and LF, and `\\` as one backslash.
- **The backslash is lost when the line is written again.** Nothing in the dialog's text records it.
- **`\t` is read as `t`,** the same as the compiler's reading of it (#6077's q10).
- **An escape letter's case matters:** `\R` isn't CR.

### Control characters other than tab, CR and LF (code page 1252)

Each pasted between `a` and `b` into the Description box:

| Pasted | The box showed | Written between the quotes |
|---|---|---|
| U+0001 | `a`, U+0001, `b` | `61 01 62` |
| U+001F | `a`, U+001F, `b` | `61 1F 62` |

Neither raised a box. Both are written as their raw bytes, as a tab is (#6077).

### A description on code page 932

Each description was pasted as code page 932 text. Its two-byte characters were all different (hiragana, then
katakana, full-width letters and digits, Greek, Cyrillic and a few kanji), so where the cut fell could be read off by
position. Before OK, the box showed every character entered, 300 of them in the longest.

| Entered | Its bytes | Written between the quotes |
|---|---|---|
| 120 two-byte characters | 240 | all 240 bytes |
| 300 two-byte characters | 600 | the first 254 bytes: 127 characters |
| `x`, then 299 two-byte characters | 599 | `x` and 126 characters (253 bytes), then `81 45` where the next character was `83 6B` (ヌ): 255 bytes |

- **ソ is `83 5C`,** and its trail byte is a backslash's. It was the 112th character in the first two rows, and it was
  written as `83 5C`, with no second `5C`.
- **Read back:** the file the 120-character row wrote, loaded and opened in the dialog, showed all 120 characters,
  ソ among them. With `z` typed at the end, it was written as the same 240 bytes and `z`.

**Readings:**
- **The cut counts the ANSI text's bytes,** not its characters. On code page 1252 the two are the same, which is why
  #6077's section couldn't tell them apart.
- **A character the cut splits isn't dropped.** Its lead byte, left alone, was written as `81 45`, which is `・`
  (U+30FB), code page 932's default character. So the line held 255 bytes.
  - Reasoned, not checked: the 254 bytes were converted to Unicode and back, and the lone lead byte became the
    default character on the way.
  - One row; I wouldn't defend a rule beyond it.
- **The escaping knows double-byte characters,** writing and reading: a trail byte `0x5C` was never a backslash.
- **The user locale changed nothing here:** en-GB and ja-JP wrote the same bytes in every code page 932 row. (Unlike
  `StrConv`, which followed the user locale in `chr-asc-chrw-and-ascw.md`.)

### A description on code pages 936, 949 and 950 (2026-12-25, #6506, IDE, SP6)

**The question.** The section above left code pages 936, 949 and 950: does the dialog cut at 254 bytes there too, and what
becomes of a character the cut splits? (#6506)

**The probe.** VB6 SP6's own IDE in a Windows 10 guest on 2026-12-25 (hexide-vb6), once for each code page. The system locale, the
user's locale and keyboard were set to the language and Windows was restarted, with `GetACP` checked. `Class1` had one
Function, F. Its description was loaded from the file, OK was pressed in Procedure Attributes, and the module was saved.
Code page 932 was asked again beside the others.

| Windows | 150 two-byte characters, 300 bytes | `x` and 201 of them, 403 bytes, so that byte 254 falls inside a character | The split characters |
|---|---|---|---|
| Japanese, 932 | 254, 127 whole characters | 255: 253 and `81 45`, which is `・` | `83 A1`, `88 A1`, `E5 A1` |
| Chinese, 936 | 254, 127 whole characters | 254: 253 and `3F`, which is `?` | `B0 A1`, `D7 A1`, `81 A1` |
| Korean, 949 | 254, 127 whole characters | 254: 253 and `3F`, which is `?` | `B0 A1`, `C8 A1`, `81 A1` |
| Chinese, 950 | 254, 127 whole characters | 254: 253 and `3F`, which is `?` | `A4 A1`, `C9 A1`, `F9 A1` |

- **The cut is at 254 bytes on all four.**
- **Only code page 932 writes `81 45` for the half that's left.** The other three write one `?`, so their line is 254 bytes long and not 255. (discriminating: `B0 A1` split on 936 gave `3F`; rules out "each code page's own default character of two bytes")
- **It doesn't matter which character is split:** three first bytes were tried on each code page, and gave the same.
- **Pasted, not loaded,** the 403 bytes gave the same line. The paste was `CF_TEXT` with the language's `CF_LOCALE`.

**Overturned:** that `81 45` stands for "a two-byte `・` of the code page". It's a thing of 932 alone.

**Not measured:** a description typed through an input method; the escapes and control characters on these code pages.

### What this overturned

- **"The cut takes the first 254 characters"** (#6077's section) was measured on code page 1252, where a character is
  a byte. On code page 932, it takes the first 254 bytes.

### Not measured

- Typed input through an IME, rather than pasted text.
- A description loaded from a file with more than 254 bytes: whether it is cut on loading or only when written.
- The escapes and the control characters on code page 932.
- The help string a compiled type library gets for a double-byte description, or for one holding a control character.
- More than one split character: the `81 45` row is the only one.

### Rig

- **The driver** was #6077's, with one step added: `setclipcp:<code page>,<locale>,<text>` puts the text on the
  clipboard as `CF_TEXT` in that code page, with `CF_LOCALE` and `CF_UNICODETEXT` beside it.
- **The descriptions were pasted,** with Ctrl+V into the Description box, never typed.
- **`dlgpost` pressed OK,** a posted `BM_CLICK`, so a box raised by OK couldn't block the driver. None was raised.
