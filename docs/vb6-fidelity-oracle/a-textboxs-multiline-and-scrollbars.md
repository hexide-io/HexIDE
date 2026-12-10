## A TextBox's MultiLine and ScrollBars (2026-10-22, #1340)

**The probe.** Found by the Notepad demo: Enter added nothing to its text, and Word Wrap, which swaps a box that has a
horizontal scroll bar for one that has none, changed nothing. A form with a control array of six TextBoxes, each 3000 by
1100 twips: single-line, then MultiLine with ScrollBars 0, 1, 2 and 3, then single-line with ScrollBars 3. `Form_Load`
reads both properties and tries to set them. A Timer then reads each box's window style with `GetWindowLong` and its
line count with `EM_GETLINECOUNT`, for a 368-character line with spaces in it and for `"a" & vbCrLf & "b" & vbLf & "c"
& vbCr & "d"`. Last, it types into the boxes with `SendKeys`, logging KeyDown and KeyPress. Built native and p-code,
and every row agreed. The styles and line counts came out the same in the probe runner's session and the console
session, but the keys reach nothing without a desktop, so they were run in the console session (see the
`ForegroundLockTimeout` trap above).

| Box | Window style | Lines for the long line | Lines for the CR, LF, CR LF string |
|---|---|---|---|
| single-line | `&H540100C0`: `ES_AUTOHSCROLL`, `ES_AUTOVSCROLL` | 1 | 1 |
| MultiLine, ScrollBars 0 | `&H54010044`: `ES_MULTILINE`, `ES_AUTOVSCROLL` | 18 | 2 |
| MultiLine, ScrollBars 1 (horizontal) | `&H541100C4`: and `ES_AUTOHSCROLL`, `WS_HSCROLL` | 1 | 2 |
| MultiLine, ScrollBars 2 (vertical) | `&H54210044`: and `WS_VSCROLL` | 18 | 2 |
| MultiLine, ScrollBars 3 (both) | `&H543100C4`: and both scroll bars | 1 | 2 |
| single-line, ScrollBars 3 | `&H540100C0`, the same as the first | 1 | 1 |

So a MultiLine box wraps unless it has a horizontal scroll bar, and a single-line box ignores ScrollBars. Only CR LF
breaks a line. A lone LF or CR doesn't, and `Text` reads back all 8 characters in every box. No box has
`ES_WANTRETURN`, so Enter is VB6's own handling, below, not the edit control's.

| Step | Logged |
|---|---|
| `TypeName` of MultiLine and ScrollBars | `Boolean`, `Integer` |
| `o.MultiLine = False` with `o` an `Object` holding the box | **382**, "'MultiLine' property cannot be set at run time"; still True |
| `o.ScrollBars = 0` | **382**, "'ScrollBars' property cannot be set at run time"; unchanged |
| `Text1.MultiLine = True`, early-bound | the compile error "Can't assign to read-only property"; the build fails |
| `x`, Enter, `y` in the single-line box | KeyDown 13, KeyPress 13; `xy` |
| `x`, Enter, `y` in a MultiLine box | KeyDown 13, KeyPress 13; `x` CR LF `y` |
| `x`, Tab, `y` in a MultiLine box | the `y` went to the next box: focus moved, no tab inserted |
| a Default CommandButton, then `x`, Enter, `y` in a MultiLine box | the button's Click, no KeyDown or KeyPress for the Enter; `xy` |
| the same, with Ctrl+Enter | KeyDown 13 with Shift 2, KeyPress **10**; `x` CR LF `y` |

**In HexIDE (#1340):** a box is laid out from its file's MultiLine and ScrollBars as the first table says. Enter and
Ctrl+Enter break a MultiLine box's line with CR LF on every host, a bar VB6 asks for is drawn even with nothing to
scroll, and a direction with no bar is either scrolled without one or not at all, which also keeps a single-line box
from showing part of a vertical bar (#914). Both read back with their types, and setting either is the 382 with VB6's
text, raised when the statement runs, also where VB6 refuses it at compile time. Not reproduced:
- a CommandButton's `Default`, which HexIDE doesn't model, so Enter always breaks the line;
- KeyDown and KeyPress, which a TextBox doesn't raise here yet;
- a lone LF or CR, which Avalonia draws as a line break where VB6 draws none. `Text` still reads back as set.


## Where VB6's save keeps a TextBox's Text, and the `.frx` record it writes (2026-11-28, #5843, IDE, SP6)

**The question.** #5843: HexIDE refuses to save a form whose multi-line TextBox keeps its `Text` in the `.frx`. What does
VB6's own IDE write for that text? In particular, how wide is the length in front of it, and does that change for
longer text?

**The rig.** VB6.EXE 6.00.9782 (SP6) in a clone of the oracle VM, driven on its console by the IDE step driver.
- **The forms:** each project was a one-form Standard EXE holding #5843's `Form4`, with one TextBox, `Text4`. Its `Text`
  was given each case's way: in the `.frx` as the issue gives it, or quoted in the `.frm`. In the single-line cases,
  `MultiLine` was left out.
- **Each save:** in a fresh vb6.exe, Shift+F7 opened the designer, and Tab selected `Text4`. Ctrl+Right and Ctrl+Left
  followed, then Ctrl+S.
- **Every save happened.** VB6 opened each form with no message, and wrote each `.frm` 11.9 to 12.9 s after it was
  copied in. It changed at most the `Text` line.

| Case | Text as read | `Text` line VB6 wrote | `.frx` VB6 wrote |
|---|---|---|---|
| Multi-line | `.frx`: `05` then `Hello` | `"Form4.frx":0000` | 6 bytes, identical: `05 48 65 6C 6C 6F` |
| Multi-line | `.frx`: `0C` then `Hello`, CR LF, `World` | `"Form4.frx":0000` | 13 bytes, identical |
| Multi-line | `"Hello"` in the `.frm` | `"Form4.frx":0000` | 6 bytes: `05`, then `Hello` |
| Multi-line | `""` | `""`, unchanged | none |
| Multi-line | 254 characters, quoted | `"Form4.frx":0000` | 255 bytes: `FE`, then the text |
| Multi-line | 255 characters, quoted | `"Form4.frx":0000` | 258 bytes: `FF`, then `FF 00`, then the text |
| Multi-line | 300 characters, quoted | `"Form4.frx":0000` | 303 bytes: `FF`, then `2C 01`, then the text |
| Single-line | 100 characters, quoted | unchanged | none |
| Single-line | 254 characters, quoted | `$"Form4.frx":0000` | 258 bytes: `FE 00 00 00`, then the text |
| Single-line | 255 characters, quoted | `$"Form4.frx":0000` | 259 bytes: `FF 00 00 00`, then the text |
| Single-line | 256 characters, quoted | `$"Form4.frx":0000` | 260 bytes: `00 01 00 00`, then the text |
| Single-line | 300 characters, quoted | `$"Form4.frx":0000` | 304 bytes: `2C 01 00 00`, then the text |

**A multi-line TextBox's text goes to the `.frx` whenever it isn't empty,** even five characters with no line break.
- **Up to 254 bytes,** the record is a one-byte length, then the text.
- **From 255 bytes,** the record is `FF`, then a two-byte little-endian length, then the text.
- **The empty text stays in the `.frm`,** as `Text = ""`.

So the issue's hand-written `.frx` was already in VB6's own layout, and VB6 wrote it back byte for byte.

**A single-line TextBox's long text goes to the `.frx` in another shape.** The `.frm` line gains a `$` before the
citation, and the record is a four-byte little-endian length, then the text. 100 characters stayed quoted in the `.frm`,
and 254 went to the `.frx`.

**Not measured:**
- the length at which a single-line text moves to the `.frx`, which is somewhere from 101 to 254. Measured on
  2026-11-29, below: from 131 characters.
- a multi-line text of 65,536 bytes or more, past what the two-byte length can hold;
- text outside ASCII, so whether a length counts bytes or characters;
- where VB6 puts a second text record in the same `.frx`, after a picture or a list, for example. Two text records
  were measured on 2026-11-29, below; a text record beside a picture or a list is still unmeasured.
- other controls whose text can go to the `.frx`, and a TextBox's text typed in the Properties window.

### Where a single-line text moves, and two text records in one `.frx` (2026-11-29, #5843, IDE, SP6)

**The rig** was the one above: `Form4` with one TextBox, a designer save in a fresh vb6.exe each time. VB6 wrote every
`.frm` 12.5 to 13.4 s after it was copied in.

**A single-line text moves to the `.frx` from 131 characters.**

| Characters, quoted in the `.frm` | `Text` line VB6 wrote | `.frx` VB6 wrote |
|---|---|---|
| 127, 128, 130 | unchanged | none |
| 131, 132, 135, 140, 145, 150, 200, 253 | `$"Form4.frx":0000` | a four-byte length, then the text: 135 bytes for 131, up to 257 for 253 |

All the text was ASCII, and `Text4` sat directly on the form, so each line began with six spaces of indent. Whether the
limit counts the text, or the whole line with its indent, isn't measured.

**Two multi-line TextBoxes' records sit end to end, in the order of their controls.** `Text4` held `Hello` and `Text5`
held `World!`, both quoted in the input. VB6 wrote `Text = "Form4.frx":0000` for `Text4` and `"Form4.frx":0006` for
`Text5`. The `.frx` was 13 bytes, `05 48 65 6C 6C 6F 06 57 6F 72 6C 64 21`, with no padding between the records.

### A single-line TextBox whose Text holds a line break, and a line break inside a quoted value (2026-12-09, #6683, IDE and /make, SP6)

**The question.** #6683: HexIDE wrote a single-line TextBox's `Text` with a line break into the `.frm` as a raw line
break inside the quoted value. Where does VB6's save put such a text, and what does VB6 make of HexIDE's line?

**The rig.** VB6.EXE 6.00.9782 (SP6) in the Win10 oracle VM.
- **The form:** one Standard EXE form with `Command1` and seven TextBoxes. Each `Text` came from the `.frx`, in the
  record shape its line cites, or was quoted in the `.frm`. Text1 to Text5 and Text7 had no `MultiLine` line.
- **The IDE save:** in a fresh vb6.exe, Shift+F7 opened the designer. `Command1` was copied and pasted, answering No to
  the control array, then Ctrl+S. VB6 opened the form with no message and wrote the pasted `Command2` into the saved
  `.frm`.
- **The run:** the same form, built as p-code with `/make` and run. `Form_Load` wrote each box's `MultiLine`,
  `Len(Text)` and the character code of each character.

| Box | `Text` as read | The run read | `Text` line VB6's IDE wrote | `.frx` record VB6 wrote |
|---|---|---|---|---|
| Text1, single-line | `$` record: `ab`, CR LF, `cd` | `MultiLine False`, 6: 97 98 13 10 99 100 | `$"Form1.frx":0000` | `06 00 00 00`, then the 6 bytes |
| Text2, single-line | `$` record: `ab`, LF, `cd` | 5: 97 98 10 99 100 | `$"Form1.frx":000A` | `05 00 00 00`, then the 5 bytes |
| Text3, single-line | `$` record: `ab`, CR, `cd` | 5: 97 98 13 99 100 | `$"Form1.frx":0013` | `05 00 00 00`, then the 5 bytes |
| Text4, single-line | `$` record: `ab`, tab, `cd` | 5: 97 98 9 99 100 | `"ab`, a tab, `cd"`, quoted | none |
| Text5, single-line | `$` record: `abcd` | 4: 97 98 99 100 | `"abcd"`, quoted | none |
| Text6, `MultiLine = -1` | one-byte record: `ab`, CR LF, `cd` | `MultiLine True`, 6: 97 98 13 10 99 100 | `"Form1.frx":001C` | `06`, then the 6 bytes |
| Text7, single-line | `"plain"` | 5: 112 108 97 105 110 | `"plain"`, unchanged | none |

The `.frx` VB6 wrote was 35 bytes: Text1's, Text2's, Text3's and Text6's records end to end, in the order of their
controls.

**A single-line TextBox's text that holds a CR or an LF goes to the `.frx` at any length,** as a `$` citation and a
four-byte length. Text1 to Text3 were 5 and 6 characters, far below the 131 at which a single-line text moves for its
length alone (above). A run reads the text back with its line break, CR LF, LF or CR alone, as stored.

**A tab doesn't move it.** Text4's tab came back to the `.frm`, raw, inside the quotes. Text5, four characters with no
line break, came back quoted too. So VB6's save decides afresh where each text goes, and a `$` record as read doesn't
keep a short text in the `.frx`.

**VB6 can't load the line HexIDE wrote.** A second form held #6683's shape:

```text
      Text            =   "First line
Second line"
```

`/make` stopped with "Errors during load", the form "could not be loaded", and the build failed. Its `Form1.log` read:

```text
Line 24: Property Text in Text1 could not be loaded.
Line 25: Syntax error: property Second in Text1 was missing an '='.
```

**Not measured:**
- a line break typed in the Properties window, for a single-line or a multi-line box;
- text outside ASCII, with or without a line break;
- a line break in another control's text, such as a Label's or a CommandButton's `Caption`, or a ComboBox's `Text`;
- other control characters than the tab.
