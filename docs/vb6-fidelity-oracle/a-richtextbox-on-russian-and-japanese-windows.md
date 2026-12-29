## A RichTextBox on code pages 1252, 1251 and 932 (2026-12-27, native and p-code, SP6)

**The question.** Which letters does a RichTextBox take on a Russian or a Japanese Windows, what does `KeyAscii` say of them, and what stands in `TextRTF`?

**The probe.** One form with two RichTextBoxes and a TextBox, run on the same Windows 10 set to English, to Russian and to Japanese: the system's code page, the user's region and the keyboard, all three. `rt` has the default font, MS Sans Serif, and the file says nothing about its charset. `rt2` has a font saved with the page's own charset. 446 rows on each page, the same in both builds. The letters came in as key strokes with the finished letter, on 1251 also from the keys of the Russian layout. **A real input method, as a Japanese user types with, isn't measured.**

### Typing

| Typed | 1252 | 1251 | 932 |
|---|---|---|---|
| `a` | 97, `a` | 97, `a` | 97, `a` |
| `Ж` | 63, `?` | **198, `Ж`** | **-31673, `Ж`** |
| `я` | 63, `?` | **255, `я`** | **-31599, `я`** |
| `é` | 233, `é` | 101, `e` | 101, `e` |
| `ß` | 223, `ß` | 63, `?` | 115, `s` |
| `€` | 128, `€` | 136, `€` | 63, `?` |
| `あ` | 63, `?` | 63, `?` | **-32096, `あ`** |
| `漢` | 63, `?` | 63, `?` | **-30017, `漢`** |
| `ｱ`, half width | 63, `?` | 63, `?` | 177, `ｱ` |

The number is `KeyAscii`, and behind it stands what the box then holds.

- **`KeyAscii` is the letter in the machine's code page.** Two bytes make a negative Integer, high byte first: `あ` is &H82A0. There's one KeyPress for it and one Change.
- **A letter that the page doesn't have** becomes the nearest plain one if Windows knows one, or else `?`. That has happened before KeyPress runs.
- The events: KeyDown, KeyPress, SelChange, Change, KeyUp.

**`KeyAscii` changed in KeyPress:**

| `KeyAscii =` | 1252 | 1251 | 932 | A TextBox |
|---|---|---|---|---|
| 0 | nothing | nothing | nothing | the same |
| 198 | `Æ` | `Ж` | `ﾆ` | the same |
| 233 | `é` | `й` | nothing | on 932 `・`, without a Change |
| 321 | nothing | nothing | nothing | `A` |
| -32096, &H82A0 | `‚`, &H82 | `‚`, &H82 | `あ` | on 1252 and 1251 a no-break space, &HA0 |

**Where a two-byte number is no letter of the page, a RichTextBox takes its high byte, a TextBox its low one.** (discriminating: -32096 on 1251) 321 is &H141, so the TextBox gets `A` and the RichTextBox a 1, which it drops, by the same rule.

### `TextRTF`

After typing `Ж` or `あ` into `rt`, with the line breaks left out:

| Page | `TextRTF` |
|---|---|
| 1251 | `{\rtf1\ansi\ansicpg1251\deff0\deflang1049{\fonttbl{\f0\fnil\fcharset204 MS Sans Serif;}}\viewkind4\uc1\pard\f0\fs17\'c6\par }` |
| 932 | `{\rtf1\ansi\ansicpg932\deff0\deflang1033\deflangfe1041{\fonttbl{\f0\froman\fprq1\fcharset128 MS UI Gothic;}{\f1\fnil\fcharset0 MS Sans Serif;}}\viewkind4\uc1\pard\lang1041\f0\fs18\'82\'a0\f1\fs17 \par }` |

- **On 1251 the font has charset 204,** though the form doesn't say so. On 932 MS Sans Serif stays with charset 0.
- **On 932 a Japanese letter goes into a font of its own,** MS UI Gothic at 9 points, and the next text goes back to the box's font. A typed `Ж` does the same. In `rt2`, with a Japanese font, everything stays in that.
- On 1251 `€` typed is `\'88`. Put in with `Text =` or by a paste, it goes into a second font, Tahoma with charset 0, as `\'80`. The same letter, two ways to write it.
- **After `Text = "…"` the head is shorter,** `{\rtf1\ansi\deff0`, without `\ansicpg` and `\deflang`, on every page.

### RTF put in from code

`TextRTF =` keeps letters that the page doesn't have. `Text` can't show them:

| `TextRTF =` | On 1252: `Text`, and `TextRTF` then | On 1251 | On 932 |
|---|---|---|---|
| `{\rtf1\ansi\ansicpg1251 \'c6}` | `?`, `\u1046?` | `Ж`, `\'c6` | `Ж`, `\u1046?` |
| `{\rtf1\ansi\ansicpg1252 \'e9}` | `é`, `\'e9` | `?`, `\u233?` | `?`, `\'e9` |
| `{\rtf1\ansi \'c6}` | `Æ`, `\'c6` | `Ж`, `\'c6` | `?`, `\'c6` |
| `{\rtf1\ansi\uc1 \u12354?}` | `?`, `\u12354?` | `?`, `\u12354?` | `あ`, `\u12354?` |
| `{\rtf1\ansi\ansicpg932 \'82\'a0}` | `?`, `\u12354?` | `?`, `\u12354?` | `あ`, `\u12354?` |
| a font with `\fcharset204`, `\'c6` | `?`, `\'c6` | `Ж`, `\'c6` | `Ж`, `\'c6` |
| a font with `\fcharset128`, `\'82\'a0` | `?`, `\'82\'a0` | `?`, `\'82\'a0` | `あ`, `\'82\'a0` |

**A font that the RTF names decides first, by its charset; then `\ansicpg`; then the box's own font.** (discriminating: the last two rows, whose `\ansicpg` is 1252; and `\'c6` alone, which is `Ж` on 1251, where the default font has charset 204, and `Æ` on 932, where it has 0) Letters written straight into the text, `"{\rtf1\ansi " & ChrW$(&H416) & "}"`, come through on 1251. On 932 they arrive as single bytes unless the box has a Japanese font.

### Paste, copy and files

- **A paste** of `xЖy` as Unicode text, as from Notepad, and by a VB6 program's `Clipboard.SetText` gives the same: `xЖy` on 1251 and 932, `x?y` on 1252. The events are KeyDown, SelChange, Change, KeyPress 22, KeyUp. In a TextBox, KeyPress 22 comes before Change.
- **Ctrl+C** puts RTF, plain text and Unicode text on the clipboard, all three with the letter.
- **`SaveFile` with `rtfText`** writes the page's bytes: `Ж` is &HC6 on 1251, &H84 &H47 on 932.
- **`LoadFile` with `rtfText`** reads the page's bytes too. **But a file that starts with the UTF-8 mark EF BB BF is read as UTF-8,** on every page: D0 96 behind it is `Ж`. The mark of UTF-16, FF FE, isn't understood.
- **`Find` slips on 932:** in `xЖy` in the default font it selects two letters, `Жy`. For `あ`, and in a Japanese font, one. Measured, no rule that I'd defend.

### The saved form

An add-in put RichTextBoxes on a form in VB6's own IDE, set `Text` there, and had the IDE save the form, on 1251 and on 932. The `.frm` is the same on both but for the offsets: `TextRTF = $"saved.frx":0000`, `_Version` 393217, no `Text` line. **In the `.frx` stands a length of four bytes and then the RTF, in ASCII only,** ending in a line break, without a zero byte. So nobody needs a code page to read the file, only to understand the RTF in it.

| `Text` set to | On 1251 | On 932 |
|---|---|---|
| `xЖyя` | font charset 204, `x\'c6y\'ff` | MS Sans Serif, then `\fcharset204 Tahoma` for `\'c6y\'ff` |
| `xあy漢ｱ` | **`x?y??`, the letters are lost** | MS Sans Serif, then `\fcharset128 MS UI Gothic` for `\'82\'a0y\'8a\'bf\'b1` |
| `éü€` | `eu`, then `\fcharset0 Tahoma` for `\'80` | `eu?` |

`TextRTF` set there to `{\rtf1\ansi\ansicpg1251 \'c6\u12354?}` keeps both letters in the file: `\'c6\u12354?` on 1251, `\u1046?\u12354?` on 932. The head is `{\rtf1\ansi\deff0`, without `\ansicpg`, unless the RTF brought one.

**In the designer `TextRTF` can be set but not read:** reading it is error 394, "Property is write-only".
