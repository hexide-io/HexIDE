## Procedure Attributes: every control character, and the escapes and split characters on code page 932 (2026-12-08, #6196, IDE, SP6)

**On code page 932, the escapes and the control characters behave as they do on code page 1252.** The dialog reads
the same six escapes the same way, and writes every control character pasted as its raw byte. A character split by the
254-byte cut was written as `81 45` for three lead bytes, not only the one oracle PR #6505 measured. And on code page 1252,
every control character from U+0001 to U+001F, and U+007F, is written raw, not only the two ends of the range.

#6196 asked these. They decide which of the Procedure Attributes dialog's refusals HexIDE can lift on a code page 932
document.

**The probe.** It used the same build, clone, driver and cases as oracle PR #6505's page: VB6.EXE 6.00.9782 (SP6) on
the Win10-C clone of the oracle VM. Each case had one `Class1` with `Public Function F() As Long`, one fresh vb6.exe,
Tools > Procedure Attributes, OK, then File > Save Project, and `Class1.cls` read back as bytes.
- **Code page 1252:** the clone as it stands, with system locale en-US and user locale en-GB.
- **Code page 932:** under a Hyper-V checkpoint, `Set-WinSystemLocale ja-JP` and a restart from inside the guest gave
  `GetACP` 932, with user locale en-GB. The checkpoint was restored afterwards. (The first page found en-GB and ja-JP
  user locales wrote the same bytes, so only en-GB was run here.)
- **Pasted text** reached the clipboard as `CF_TEXT` in the code page being measured, with a matching `CF_LOCALE`, for
  the reason the first page gives.

### Every control character (code page 1252, then code page 932)

`a`, then every character from U+0001 to U+001F except tab (U+0009), LF (U+000A) and CR (U+000D), then U+007F, then
`b`, pasted into the Description box as one string:

| Code page | The box showed | Written between the quotes |
|---|---|---|
| 1252 | all 31 characters | `61 01 02 03 04 05 06 07 08 0B 0C 0E 0F 10 11 12 13 14 15 16 17 18 19 1A 1B 1C 1D 1E 1F 7F 62` |
| 932 | all 31 characters | the same 31 bytes |

Neither raised a box. Each control character was written as its raw byte.

### The escapes, on code page 932

The six cases of the first page's *The escapes the dialog reads*, run again on code page 932. Each was loaded, then `z`
was typed at its end:

| `VB_Description` in the file | The box showed | Written |
|---|---|---|
| `"a\tb"` | `atb` | `"atbz"` |
| `"c\qd"` | `cqd` | `"cqdz"` |
| `"e\""f"` | `e"f` | `"e""fz"` |
| `"g\Rh"` | `gRh` | `"gRhz"` |
| `"i\"` | `i` | `"iz"` |
| `"j\0k"` | `j0k` | `"j0kz"` |

Every row matched code page 1252.

### A split character, for other lead bytes (code page 932)

Each description was `x`, then 126 two-byte characters (253 bytes in all), then the character named below, then 74 more
two-byte characters. So the 254th byte was the named character's lead byte.

| The split character | Its bytes | Written |
|---|---|---|
| 一 (U+4E00) | `88 EA` | the first 253 bytes, then `81 45`: 255 bytes |
| 乕 (U+4E55) | `E5 68` | the first 253 bytes, then `81 45`: 255 bytes |

With the first page's row, whose split character was ヌ (`83 6B`), three lead bytes from three ranges (`83`, `88`,
`E5`) each became `81 45`.

**Readings:**
- **Code page 932 changes nothing about the escapes or the control characters:** the reader and the writer treat
  them as they do on code page 1252.
- **The split character's replacement didn't depend on its lead byte** in the three rows measured.

### Not measured

- Code pages 936, 949 and 950: #6506.
- U+0000 and U+0080 to U+009F: #6506.

## A description of more than 254 bytes loaded from a file, and U+0080 to U+009F and U+0000 (2026-12-25, #6506, IDE, SP6)

**The questions.** The dialog cuts a long description at 254 bytes. Does VB6 also cut one that is longer in the file when it loads it, or only when the dialog writes it? And what becomes of the C1 control characters and of U+0000 in the box, on code page 1252?

**The probe.** VB6's IDE, SP6 (6.00.9782), a fresh vb6.exe for each case, in a Windows 10 guest's console session through the agent on 2026-12-25 (hexide-vb6), en-GB, 96 dpi. `Class1.cls` had one Function, `F`. The long descriptions were made of
`000.001.002.` and so on, so that each four characters name their place. The box was read with `WM_GETTEXT`, and the bytes are those of the saved file.

| `VB_Description` in the file | The box shows | Saved after an edit elsewhere in the module, dialog never opened | Saved after the dialog's OK, nothing changed in it | Saved after one `Z` was typed in the box, and OK |
|---|---|---|---|---|
| 300 bytes | all 300 | all 300 | **the first 254** | the first 254, `Z` among them |
| 255 bytes | all 255 | all 255 | **the first 254** | the first 254, `Z` among them |
| 254 bytes | all 254 | all 254 | all 254 | the first 254, `Z` among them |

- **Loading cuts nothing, and neither does a save.** The dialog's box shows the whole text and takes more. (discriminating: the 300-byte row; rules out a cut at load)
- **OK cuts it to 254 bytes, even with nothing changed,** and without a word.

**U+0080 to U+009F,** all 32, each followed by a `z`, once pasted and once sent to the box as characters (`WM_CHAR`). Both gave the same bytes:

| Character | Written |
|---|---|
| U+0081, U+008D, U+008F, U+0090, U+009D | the raw byte, `81`, `8D`, `8F`, `90`, `9D` |
| the other 27 | `3F`, a question mark |

- **Those five are the bytes that code page 1252 leaves without a character.** The other bytes mean something else in it, so the C1 character has no byte to go to. The box isn't a Unicode window, so the character is lost before VB6 sees it.
- **U+0000** was sent between `a` and `b` as a character, since the clipboard can't carry it. The file got `ab`.

**Not measured:** the cut on code pages 936, 949 and 950, which need a guest with each; a long description on a Property or a variable.

**In HexIDE,** by #6506: the dialog refuses each of these until it's measured.
