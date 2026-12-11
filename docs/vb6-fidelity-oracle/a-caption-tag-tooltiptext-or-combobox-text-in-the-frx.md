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
