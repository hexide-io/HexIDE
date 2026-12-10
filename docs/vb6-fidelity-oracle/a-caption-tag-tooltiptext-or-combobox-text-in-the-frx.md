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

**In HexIDE,** read at main `b7bdfcc91`, not run:
- **Only a TextBox's `Text` decodes a record** (`IDE/HexIDE.Runtime/Serialization/FormDeserializer.cs:656-669`).
- **A cited `Caption` is refused** (`:648-653`), since it doesn't start with a quote. It's logged, left unset and
  carried as a raw line with its record (`:918-937`). So such a Label loads with no caption, and a save puts the
  citation and record back.
- **How a cited `Tag`, `ToolTipText` or ComboBox `Text` loads** wasn't traced.
- **A string property set with a line break, or 131 characters or more,** is written quoted, a line break included,
  except a TextBox's `Text` (#6683). That's #6687.
