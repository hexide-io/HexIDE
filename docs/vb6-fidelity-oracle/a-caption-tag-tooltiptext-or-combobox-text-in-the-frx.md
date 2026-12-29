## A Caption, Tag, ToolTipText or ComboBox Text in the .frx (2026-12-10, #6687, IDE, SP6)

**Asked because** #6687 asks where VB6 saves a line break in a string property other than a TextBox's `Text`:
- **the TextBox, measured:** VB6 moves a single-line TextBox's `Text` to the `.frx` as a `$` citation with a four-byte
  length, from 131 characters or when it holds a CR or an LF
  ([a single-line TextBox whose Text holds a line break](a-textboxs-multiline-and-scrollbars.md#a-single-line-textbox-whose-text-holds-a-line-break-and-a-line-break-inside-a-quoted-value-2026-12-09-6683-ide-and-make-sp6));
- **a raw line break inside a quoted value stops VB6 loading the form;**
- **HexIDE writes every other string property quoted,** whatever it holds.

**The probe.** VB6.EXE 6.00.9782 (SP6) in the Win10 oracle guest, a fresh vb6.exe for each case, the project loaded
from disk:
- **c1:** Shift+F7, a click that missed, Ctrl+C, Ctrl+V and Ctrl+S. Nothing was pasted.
- **r3:** Shift+F7 and Ctrl+S.
- **What was read:** each saved `.frm` and `.frx`. Nothing was run.

Each form was twips, with no Font block. Each `$` record read was a four-byte length, then the text.

**c1:**

| Control | Read | Saved |
|---|---|---|
| Label1, `Caption` | `$` record: `ab`, CR LF, `cd` | `$"Form1.frx":0014`, `06 00 00 00`, then the 6 bytes |
| Command9, `Caption` | `$` record: `ab`, CR LF, `cd` | `$"Form1.frx":0000`, the same |
| Combo1, `Style` 0, `Text` | `$` record: `ab`, CR LF, `cd` | `$"Form1.frx":000A`, the same |
| Label2, `Caption` | `$` record: `ab`, LF, `cd` | `$"Form1.frx":001E`, `05 00 00 00`, then the 5 bytes |
| Label3, `Caption` | quoted, 300 × `A` | **`$"Form1.frx":0027`**, `2C 01 00 00`, then the 300 bytes |

**r3:**

| Control | Read | Saved |
|---|---|---|
| Label1, `Caption` | quoted, 130 × `A` | quoted |
| Label2, `Caption` | quoted, 131 × `A` | **`$"Form1.frx":000A`**, `83 00 00 00`, then the 131 bytes |
| Label3, `Caption` | quoted, 255 × `A` | `$"Form1.frx":0091`, `FF 00 00 00`, then the bytes |
| Label4, `Caption` | quoted, 256 × `A` | `$"Form1.frx":0194`, `00 01 00 00`, then the bytes |
| Label5, `Caption` | `$` record: `abcd` | **`"abcd"`, quoted** |
| Label6, `Caption` | `$` record: `ab`, CR, `cd` | `$"Form1.frx":0298`, `05 00 00 00`, then the 5 bytes |
| Command9, `ToolTipText` | `$` record: `ab`, CR LF, `cd` | `$"Form1.frx":0000`, `06 00 00 00`, then the 6 bytes |
| Label7, `Tag` | `$` record: `ab`, CR LF, `cd` | `$"Form1.frx":02A1`, `06 00 00 00`, then the 6 bytes |

- **Each `.frx` held the records end to end,** in the order of the controls as saved: 343 bytes for c1 and 683 for r3.
  VB6 wrote the windowed controls first and the Labels after, as it does for
  [any windowless control](where-vb6s-designer-puts-a-controls-block.md).
- **No case brought a message** on load or save.

**So `Caption`, `Tag`, `ToolTipText` and a ComboBox's `Text` follow the single-line TextBox's rule.**
- **What moves a value to the `.frx`:** 131 characters or more, or a CR or an LF anywhere in it.
- **The shape:** a `$` citation and a four-byte length.
- **Otherwise it goes back to the `.frm`:** a short value read from a `$` record, such as Label5's `abcd`, is quoted.
- **The threshold is the TextBox's own,** 130 quoted and 131 moved, measured here on a Label's `Caption` only.
- **A CR alone moves it too** (Label6), as an LF alone (Label2) and CR LF do.

**Not measured:**
- the 131 threshold for `Tag`, `ToolTipText` and a ComboBox's `Text`;
- a CR alone, or LF alone, in those three;
- other string properties, such as a Frame's or a CheckBox's `Caption`, a form's `Caption`, a menu's `Caption`, or
  `DataField`;
- text outside ASCII;
- a quoted value with a raw line break in these properties, which the TextBox case suggests VB6 refuses;
- what a run reads back.

**Measured since,** in [the section below](#other-controls-captions-tag-tooltiptext-and-combobox-text-at-131-characters-2026-12-10-6687-ide-sp6): the threshold, and a CR or an LF alone, in `Tag`, `ToolTipText`
and a ComboBox's `Text`, and the `Caption` of a form, a CommandButton, a Frame, a CheckBox and an OptionButton.

**In HexIDE,** since #6765, every property measured on this page is read and written by this rule. The "In HexIDE" lines of
[the section below](#other-controls-captions-tag-tooltiptext-and-combobox-text-at-131-characters-2026-12-10-6687-ide-sp6)
say how, read at main `83425b552`.

## Other controls' captions, Tag, ToolTipText and ComboBox Text at 131 characters (2026-12-10, #6687, IDE, SP6)

**Asked because** the section above measured the 131-character threshold on a Label's `Caption` only, and a CR or an LF
alone only there. #6687 needs the rule for each string property HexIDE writes before it puts them in the `.frx`.

**The probe, p1.** VB6.EXE 6.00.9782 (SP6) in the Win10 oracle guest, a fresh vb6.exe, the project loaded from disk,
then Shift+F7 and Ctrl+S, as r3 above. One twips form with no Font block. Each `$` record read was a four-byte length,
then the text, and each quoted value of 130 or 131 characters was that many `A`. What was read: the saved `.frm` and
`.frx`. Nothing was run.

| Control | Property | Read | Saved |
|---|---|---|---|
| Form1 | `Caption` | quoted, 131 | `$"Form1.frx":0000`, `83 00 00 00`, then the 131 bytes |
| Command1 | `Caption` | quoted, 130 | quoted |
| Command2 | `Caption` | quoted, 131 | `$"Form1.frx":0087`, `83 00 00 00`, then the bytes |
| Command3 | `ToolTipText` | quoted, 130 | quoted |
| Command4 | `ToolTipText` | quoted, 131 | `$"Form1.frx":010E`, `83 00 00 00`, then the bytes |
| Combo1, `Style` 0 | `Text` | quoted, 130 | quoted |
| Combo2, `Style` 0 | `Text` | quoted, 131 | `$"Form1.frx":0195`, `83 00 00 00`, then the bytes |
| Frame1 | `Caption` | quoted, 131 | `$"Form1.frx":021C`, `83 00 00 00`, then the bytes |
| Check1 | `Caption` | quoted, 131 | `$"Form1.frx":02A3`, `83 00 00 00`, then the bytes |
| Option1 | `Caption` | quoted, 131 | `$"Form1.frx":032A`, `83 00 00 00`, then the bytes |
| Label1 | `Tag` | quoted, 130 | quoted |
| Label2 | `Tag` | quoted, 131 | `$"Form1.frx":03D6`, `83 00 00 00`, then the bytes |
| Command5 | `Caption` | `$` record: `abcd` | **`"abcd"`, quoted** |
| Command6 | `ToolTipText` | `$` record: `abcd` | **`"abcd"`, quoted** |
| Combo3 | `Text` | `$` record: `abcd` | **`"abcd"`, quoted** |
| Label3 | `Tag` | `$` record: `abcd` | **`"abcd"`, quoted** |
| Command7 | `ToolTipText` | `$` record: `ab`, CR, `cd` | `$"Form1.frx":03B1`, `05 00 00 00`, then the 5 bytes |
| Combo4 | `Text` | `$` record: `ab`, LF, `cd` | `$"Form1.frx":03BA`, `05 00 00 00`, then the 5 bytes |
| Command8 | `Caption` | `$` record: `ab`, CR, `cd` | `$"Form1.frx":03C3`, `05 00 00 00`, then the 5 bytes |
| Frame2 | `Caption` | `$` record: `ab`, CR LF, `cd` | `$"Form1.frx":03CC`, `06 00 00 00`, then the 6 bytes |
| Label4 | `Tag` | `$` record: `ab`, LF, `cd` | `$"Form1.frx":045D`, `05 00 00 00`, then the 5 bytes |

- **The `.frx` held the records end to end,** 1,126 bytes, in the order of the controls as saved: the form's first, then
  the windowed controls, then the Labels.
- **No message** on load or save.
- **VB6 also gave the four Labels `TabIndex` 16 to 19,** which the file read had left out.

**So one rule covers every property measured here and above:**
- **What moves a value to the `.frx`:** 131 characters or more, or a CR or an LF anywhere in it. 130 stays quoted.
- **The shape:** a `$` citation and a four-byte length.
- **Otherwise it's quoted,** a short value read from a `$` record included.
- **The properties:** `Caption` on a form, a CommandButton, a Frame, a CheckBox, an OptionButton and a Label; `Tag`;
  `ToolTipText`; and a ComboBox's `Text` with `Style` 0. It's the single-line TextBox's rule.

**Not measured:**
- a form's `Caption` holding a line break, and an OptionButton's or CheckBox's;
- a menu's `Caption`, `DataField` and other string properties;
- text outside ASCII, beyond the one short Label caption in
  [VB6 on Windows set to code page 65001](vb6-on-windows-set-to-code-page-65001.md);
- what a run reads back.

**Measured since,** in [the section below](#text-outside-ascii-a-nul-and-a-menus-caption-in-the-frx-2026-12-12-6771-ide-and-make-sp6): text outside ASCII on code pages 1252 and 932,
a menu's `Caption`, and what a run reads back. The threshold of 131 counts bytes of the ANSI code page.

**In HexIDE,** read at main `83425b552`, not run. #6765, #6774 and #6783 were tested and live-checked before they merged.
- **Each property measured here is read from a `$` record and written by this rule:** `Caption` on a form, a Label, a
  CommandButton, a Frame, a CheckBox and an OptionButton; `ToolTipText`; `Tag` on anything but a menu; and a ComboBox's
  `Text`, unless its own lines make it a Dropdown List (`IDE/HexIDE.Runtime/Serialization/FormDeserializer.cs:749-774`,
  `:1414-1420`; `IDE/HexIDE.Runtime/Serialization/FormSerializer.cs:537-544`).
- **A record loads only where its text can be saved again:** the writer would put it back in a record, or it holds no
  NUL (`IDE/HexIDE.Runtime/Serialization/TextBoxTextPersistence.cs:47-48`, #6750).
- **A record that fails that, or that HexIDE can't decode,** such as text outside ASCII, leaves the property unset. A `$`
  `Caption` or `Tag` is carried as a raw line with its record, so the form still saves byte for byte. Any other property
  holds the form unsaveable (#6731).
- **A run refuses such a property rather than run without it** (#6783). A `Caption` or a ComboBox's `Text` stops the run
  at form load. `Tag` and `ToolTipText` stop it when the program reads them, and `ToolTipText` also when its tip would
  show; an assignment first clears the refusal. A Dropdown List ignores its saved `Text`, as VB6 does in
  [a ComboBox's Text at each style](a-comboboxs-text-at-each-style-from-code.md). Each refusal names the control, the
  property and the cause: HexIDE doesn't read that property from a record, the `.frx` has no record at that offset, the
  record is malformed, its text is over 65,535 characters, its text is outside ASCII (#6771), or it holds a NUL HexIDE
  can't save (`IDE/HexIDE.Runtime/Serialization/FormDeserializer.cs:755-791`, `:912-924`;
  `IDE/HexIDE.Runtime/Serialization/TextBoxTextPersistence.cs:16-43`; `IDE/HexIDE.Runtime/VBLoader.cs:1084-1095`;
  `IDE/HexIDE.Runtime/BuiltinControls/AttachedProperties.cs:21-60`;
  `IDE/HexIDE.Runtime/AvaloniaInterop/AvaloniaInteroperability.cs:420`, `:596`).
- **Before #6783,** a carried `$` `Caption` or `Tag` ran with the property unset. Every other such property, a Dropdown
  List's `Text` aside, stopped the run at load without naming the cause.
- **Reasoned, not measured:** the same rule for `ToolTipText` and `Tag` on other controls, for a line break in a
  form's, a CheckBox's or an OptionButton's `Caption`, and for a TAB or another control character.
- **A value the writer would quote, holding a CR, an LF or a NUL, refuses the save** (#6774). Save, Save As, project
  saves, saving to a folder and Make write no file and name each property, as `Form1.Command2(2).Caption`
  (`IDE/HexIDE.Runtime/Serialization/VbFrmFormatSerializer.cs:235-242`, `IDE/HexIDE/Projects/ProjectService.cs:1718-1742`).
  That covers text outside ASCII (#6771), a menu's `Caption`, and a short text holding a NUL. VB6 wasn't measured
  with the last two, so HexIDE refuses them rather than guess.
- **Before #6774,** such a value went into the `.frm` raw. A short text holding a NUL, on a form that also cited its
  `.frx`, made every render of the form throw, its dirty check and recovery copies included (#6687).

## Text outside ASCII, a NUL and a menu's Caption in the .frx (2026-12-12, #6771, IDE and make, SP6)

**Asked because** the sections above measured where VB6 saves a `Caption`, `Tag`, `ToolTipText` and ComboBox `Text`
with ASCII text only. #6771 asks, for text outside ASCII:
- whether a record holds the code page's bytes or UTF-16;
- whether its length, and the threshold of 131, count bytes or characters;
- what a run reads back.

It also asks where VB6's save puts a short text holding a NUL, and a menu's `Caption` holding a line break.

**The probe.** VB6.EXE 6.00.9782 (SP6) in the Win10 oracle guest. Each case was one form written byte for byte by a
script and loaded in a fresh vb6.exe, then Shift+F7 and Ctrl+S, as above. No dialog appeared.
- **The controls:** one per property, each holding the same value, quoted in the `.frm`:
  - a form's `Caption`;
  - `Caption` on a Label, a CommandButton, a Frame, a CheckBox and an OptionButton;
  - a CommandButton's `ToolTipText` and a Label's `Tag`;
  - a ComboBox's `Text`;
  - a TextBox's `Text` with `MultiLine` False and True.
- **The guest's code page,** read with `GetACP`:
  - 1252 first, with system locale en-US and user locale en-GB;
  - 932, after `Set-WinSystemLocale ja-JP` and a restart, with the user locale still en-GB;
  - 932 again, after `Set-Culture ja-JP` and another restart, with user locale 1041.

  The guest was restored to its checkpoint afterwards, and a boot read 1252 again.
- **What a run reads back:** each saved form was built with `/make` as p-code and as native code. Its `Form_Load`
  logged each property's `Len` and its characters as `AscW` code points. The two builds logged the same lines every
  time.

| Code page | The value | Every property but the multi-line TextBox | The multi-line TextBox's `Text` | A run reads |
|---|---|---|---|---|
| 1252 | 129 `A` and é (`E9`): 130 bytes | quoted, the same bytes | a record, one-byte length 130 | not built |
| 1252 | 130 `A` and é: 131 bytes | a `$` record holding `E9`, length 131 | a record, one-byte length 131 | 131 characters, the last U+00E9 |
| 932 | 65 あ (`82 A0`) and an `A`: 66 characters, 131 bytes | a `$` record holding `82 A0`, length **131** | a record, one-byte length 131 | 66 characters, U+3042 and `A` |
| 932 | 130 あ: 130 characters, 260 bytes | a `$` record, length **260** | a record, **`FF` and a two-byte length of 260** | 130 characters, U+3042 |
| 932 | 131 あ: 131 characters, 262 bytes | a `$` record, length 262 | a record, `FF` and 262 | 131 characters, U+3042 |

- **The user locale changed nothing.** At 932, the three saves with user locale ja-JP matched those with en-GB byte for
  byte, and the 130-character form read back the same.
- **ASCII is unchanged at 932.** The ASCII form of the section above, p1, saved byte for byte as it had at 1252.

**So the rule counts bytes of the ANSI code page:**
- **A record holds the code page's bytes,** not UTF-16, and a run decodes them with that code page.
- **The threshold of 131 counts bytes.** 66 Japanese characters are 131 bytes and go to the `.frx`.
- **Every length counts bytes:** a `$` record's four-byte length, and the multi-line TextBox's one-byte length, which
  becomes `FF` and two bytes from 255 bytes, here at 130 characters.

**A short text holding a NUL,** at 1252. Six `$` records each held `ab`, a NUL and `cd`, with a four-byte length of 5:
`Caption` on a Label and a CommandButton, a CommandButton's `ToolTipText`, a Label's `Tag`, a ComboBox's `Text` and a
single-line TextBox's `Text`.
- **VB6's save wrote each one quoted, as `"ab"`,** and the saved project had no `.frx`.
- **A `/make` of the original files** read the `Tag` whole: 5 characters, NUL included. Every other property read `ab`.
- **So VB6's own save loses the rest of a `Tag` after a NUL.** A program built before the save sees `ab`, a NUL and
  `cd`; one built after it sees `ab`.

**A menu's `Caption`,** at 1252:
- **A `$` record holding `ab`, a CR, an LF and `cd`** loaded, and VB6 saved it back as a `$` record of length 6. A run
  read all six characters.
- **Quoted at 130 characters it stayed quoted. At 131 VB6 moved it to a `$` record.** A run read both whole.
- **So a menu's `Caption` follows the rule of the sections above,** which listed it as not measured.

**Not measured:**
- a record whose bytes aren't valid in the reading machine's code page, such as a 1252 project opened at 932;
- a double-byte character the threshold would split, and code pages other than 1252 and 932;
- text outside ASCII together with a line break;
- a NUL in a long text or in a menu's `Caption`;
- a menu's other string properties.

**Measured since,** in [the section below](#text-outside-ascii-with-a-line-break-and-a-menus-caption-past-235-bytes-2026-12-14-6771-ide-and-make-sp6): text outside ASCII together with a line break,
at code pages 1252 and 932, and a menu's `Caption` past 235 bytes.

**In HexIDE,** read at main `2084d2ca2`, not run:
- **Text outside ASCII.** `TextBoxTextPersistence.Decode` refuses a record holding a byte above 127
  (`IDE/HexIDE.Runtime/Serialization/TextBoxTextPersistence.cs:41`). `Encode` declines text outside ASCII and counts
  characters (`:50-53`), so the writer quotes such text. A long or multi-line value outside ASCII refuses the save
  (#6774) and stops a run (#6783). #6771 tracks reading and writing it by this rule.
- **A menu's `Caption`** isn't read from a record or written to one
  (`IDE/HexIDE.Runtime/Serialization/FormDeserializer.cs:1414-1415`,
  `IDE/HexIDE.Runtime/Serialization/FormSerializer.cs:539`). A `$` record is carried and stops a run (#6783). A long one
  is written quoted, where VB6 writes a record. One holding a line break refuses the save (#6774).
- **A short text holding a NUL** is left unset at load and stops a run (#6783), and refuses the save (#6774), where
  VB6's save drops the text after the NUL.

## Text outside ASCII with a line break, and a menu's Caption past 235 bytes (2026-12-14, #6771, IDE and make, SP6)

**Asked because** the section above left text outside ASCII together with a line break unmeasured. HexIDE refuses
such a value, at a run and at a save, until it is.

**The probe.** VB6.EXE 6.00.9782 (SP6) in the Win10 oracle guest, as above: each case was one form written byte for
byte by a script and loaded in a fresh vb6.exe, then Shift+F7 and Ctrl+S. No dialog appeared.
- **The controls** were the section above's, plus a menu. A quoted value can't hold a line break, so each property
  cited a record of its own holding the value:
  - a `$` record with a four-byte length, for every property but one;
  - the multi-line TextBox's `Text`, a record with a one-byte length, or `FF` and two bytes.
- **The guest's code page:**
  - 1252 first, with system locale en-US and user locale en-GB;
  - then 932, after `Set-WinSystemLocale ja-JP` and a restart from inside the guest. A restart from the host's side
    lost the setting.

  The guest was restored to its checkpoint afterwards, and a boot read 1252 again.
- **What a run reads back:** each saved form, and for k5 the original files as well, was built with `/make` as p-code
  and as native code. Its `Form_Load` logged each property's `Len` and its characters as `AscW` code points. The two
  builds logged the same lines every time.

| Case | Code page | The value | VB6's save | A run reads |
|---|---|---|---|---|
| k1 | 1252 | é, CR, LF, `x`: 4 bytes | every property a record of the same 4 bytes: `$` records, and the multi-line TextBox's one-byte length | 4 characters, U+00E9, CR, LF and `x`, in every property |
| k2 | 1252 | é, a lone LF, `x`: 3 bytes | records of the same 3 bytes, the LF left alone | 3 characters, the LF alone |
| k3 | 1252 | 130 `A`, é, CR, LF, `x`: 134 bytes | records of 134 bytes, the multi-line TextBox's length in one byte | 134 characters |
| k4 | 932 | あ (`82 A0`), CR, LF, `x`: 4 characters, 5 bytes | records of 5 bytes | 4 characters, U+3042, CR, LF and `x` |
| k5 | 932 | 130 あ, CR, LF, `x`: 133 characters, 263 bytes | `$` records of 263, and `FF` and 263 for the multi-line TextBox. **The menu's `Caption` was a `$` record of 234 bytes: 117 あ, the rest dropped** | 133 characters, except the menu's `Caption`: **117** |

**So text outside ASCII with a line break follows the rule ASCII and the section above follow.** A line break puts the
value in a record, whatever its length. The record holds the code page's bytes, line break included, and its lengths
count bytes. A single-line TextBox keeps the line break too, and so does every property here but a long menu `Caption`.

**A menu's `Caption` is cut to 235 bytes,** at a run as well as at a save. These rows were built with `/make` from the
original `$` record, a menu's only line, as p-code. The 300 `A` row at 932 was built as native code too, with the same
result:

| Code page | The record | A run reads | VB6's save |
|---|---|---|---|
| 932 | 130 あ, CR, LF, `x`: 263 bytes (k5) | 117 あ: 234 bytes | a record of the same 234 bytes |
| 932 | 300 `A` | 235 `A` | not saved |
| 932 | 233 `A`, あ, `A`: 236 bytes | 233 `A` and あ: 235 bytes | not saved |
| 932 | 235 `A` | 235 `A` | not saved |
| 1252 | 300 `A` | 235 `A` | a `$` record of 235 `A` |
| 1252 | 235 `A` | 235 `A` | not saved |

- **So a menu's `Caption` keeps the longest start of it that fits in 235 bytes of the code page,** and doesn't split a
  character. 117 あ is 234 bytes, and a 118th would make 236.
- **The other properties here kept all 263 bytes,** both in the save and at a run.

**Not measured:**
- a menu's `Caption` set past 235 bytes from code, or typed in the Menu Editor;
- a menu's other string properties;
- the length at which every other property is cut, if one is;
- a record whose bytes aren't valid in the reading machine's code page, and code pages other than 1252 and 932;
- a NUL with any of these.

**In HexIDE,** read at main `01e6fc9a1`, not run:
- **Text outside ASCII with a line break.** `TextBoxTextPersistence.Decode` returns decoded text only when it holds no
  NUL, CR or LF (`IDE/HexIDE.Runtime/Serialization/TextBoxTextPersistence.cs:55`), and refuses it otherwise (`:65`).
  `Encode` declines it (`:84-85`). So such a value stops a run (#6783) and refuses the save (#6774). #6771 tracks
  building this rule.
- **A menu's `Caption`** is read from a record and written to one by the rule of the section above
  (`IDE/HexIDE.Runtime/Serialization/FormDeserializer.cs:1429`). Nothing cuts it to 235 bytes.

## The in-box OCXs' strings in the .frx: read, saved and malformed (2026-12-22, #6731, `/make`, native and p-code, and IDE, SP6)

**The question.** The sections above measured VB6's own controls. Does an ActiveX control's string follow the same rule,
in a run and in a save? And what does VB6 do with a record that can't be read?

**The probe.** 42 string properties of 14 controls, saved ten ways each (`ImageKey` five, `FileName` seven) and run on
the Win10 guest's console on 2026-12-22 (hexide-docs), as native code, as p-code and in the VB6 IDE. Each program logged
the characters it read. VB6's IDE then loaded each form and saved it, and the saved form was built and run again.

| The values, in the file | |
|---|---|
| quoted | 130, 131 and 300 letters; 130 letters and é; `abéde`; `ab`, a Tab, `cd`; `""` |
| a `$` record | `ab`, CR LF, `cd`; length 0; `abcd` |

**The properties:**
- a CommonDialog's `DefaultExt`, `DialogTitle`, `FileName`, `Filter`, `FontName`, `HelpFile`, `HelpKey` and `InitDir`;
- an SSTab's `TabCaption(0)` and `(1)`;
- a StatusBar Panel's `Text`, `Key`, `Tag` and `ToolTipText`;
- a Toolbar's `HelpFile`; a Button's `Caption`, `Key`, `Description`, `ToolTipText` and `Tag`; a ButtonMenu's `Text`,
  `Key` and `Tag`;
- a Tab's `Caption`, `Key`, `Tag`, `ToolTipText` and `ImageKey`; a ListImage's `Key` and `Tag`;
- a ListView ColumnHeader's `Text`, `Key` and `Tag`; a TreeView's `PathSeparator`; an ImageCombo's `Text`; a Slider's
  `Text`;
- a DTPicker's `CustomFormat`; an MSFlexGrid's `FormatString`; a MaskEdBox's `Format`, `Mask` and `Text`; a
  RichTextBox's `FileName`, with paths of those lengths.

**A run reads every one whole,** quoted or from a record, with three exceptions that have nothing to do with the record:

| Property | A run reads |
|---|---|
| a Slider's `Text` | `""`, whatever is saved |
| a MaskEdBox's `Text` | `""`, whatever is saved |
| a TreeView's `PathSeparator`, saved empty | `\` in an EXE, `""` in the IDE |

**A save follows VB6's own rule for its controls:** quoted up to 130 bytes, a `$` record from 131, or for a CR LF. A Tab
and an é stay quoted. A short record comes back quoted.

**Empty strings are the difference.** An empty value gets no line at all, except:
- a ListImage's `Key` and a TreeView's `PathSeparator`, written as `""`;
- an SSTab's empty `TabCaption` also gets no line, so **the saved form reads `Tab 0` and `Tab 1` where the caption was
  empty.**

A Slider's `Text` is never written.

**A record VB6 can't read.** A CommonDialog's `Filter`, a Panel's `Text` and an SSTab's `TabCaption`, each citing a
length past the end of the `.frx`, and an offset past its end:

| Where | VB6 |
|---|---|
| `/make` | fails: "Input past end of file: '...Form1.frx'" |
| opening the form in the IDE | the same message in a box, and the form doesn't open |
| `Load Form1`, in the IDE | error **50021**, the same message |

One bad record is enough: a good one beside it didn't help.

**A RichTextBox's `FileName` that names a missing file** raised nothing, and read back.

**Not measured:** what the IDE saves for a MaskEdBox and an MSFlexGrid. The guest's IDE didn't take the keys for the
first, and couldn't load the second. Other code pages, and a NUL.

## A FileListBox's Pattern in the `.frx` (2026-12-27, #6731, IDE, SP6)

**The probe.** An add-in in VB6's IDE put FileListBoxes on a form, gave each a `Pattern` of another length, and saved it. Labels beside them got a `Caption`, `Tag` and `ToolTipText` of the same lengths.

| Pattern | Saved |
|---|---|
| up to 130 characters | in its line, `Pattern = "*.a;*.a"` |
| **131 to 259** | `Pattern = $"Form1.frx":05FF`, and there four bytes with the length, low byte first, and the text, with nothing behind it: `C8 00 00 00 2A 2E 61 3B …` for 200 |
| `*.a`, CR LF, `*.b` | the same record, 8 characters |
| `a"b` | in its line, `"a""b"` |
| `*.*`, or none given | no line |
| **260 or more** | the property doesn't take it: error 380, Invalid property value, and it reads as before |

- **So `Pattern` follows the rule of the other texts** (131 characters, or a line break), and ends at 259. The Labels' three texts went to the `.frx` at the same length.

**Not measured:** a Pattern with accents in a record, one written by hand with 260 or more characters, and `Pattern` at run time.
