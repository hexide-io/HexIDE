## A project or a UserControl renamed, with the control on a form (2026-12-30, design-time, IDE, SP6)

**The question.** A form says `Begin Project1.Dial Dial1` for a UserControl of its own project. What does VB6 do to that line, and to the control's own properties, when the project or the UserControl gets another name?

**The probe.** VB6 6.00.9782 (SP6), driven by keys in its IDE. A Standard EXE `Project1` with Form1.frm, Dial.ctl and Module1.bas, saved by VB6 itself first. `Dial1` on the form has `TabIndex`, `ToolTipText` and two properties of its own that Dial keeps in its PropertyBag, `Reading = 7` and `Unit = "bar"`. Each row began with the project newly opened. The changed files are the ones VB6's leaving dialog, "Save changes to the following files?", lists.

| Done | Form1's designer | Listed as changed | Form1.frm after Save Project |
|---|---|---|---|
| nothing | not opened, or opened | nothing | not written |
| a comment typed into Form1's code | not opened | P.vbp, Form1.frm | the comment, nothing else |
| **the project renamed to Shop** in Project Properties | open | P.vbp, Form1.frm | `Begin Shop.Dial Dial1`, nothing else |
| the same | not opened | P.vbp, Form1.frm | `Begin Shop.Dial Dial1`, and **`Reading` and `Unit` are gone** |
| the same | opened after the rename, before saving | P.vbp, Form1.frm | gone too |
| the same, with Dial's designer open | not opened | P.vbp, Form1.frm | gone too |
| **the UserControl renamed to Knob** in the Properties window | open | P.vbp, Form1.frm, Dial.ctl | `Begin Project1.Knob Dial1`; `Reading` and `Unit` stay |
| the same | not opened | P.vbp, Form1.frm, Dial.ctl | `Begin Project1.Knob Dial1`, nothing else |

- **The form counts as changed, and gets the new name, also when nobody opened it.**
- **Renaming the project takes a closed form's controls their own properties, without a word.** Position, size, `TabIndex`, `ToolTipText` and the `_Extent` lines stay. It happens at the rename and not at the save, by the row with the designer opened in between; and it isn't what saving a closed form does, by the row with the comment.
- That's a fault of VB6's, and not one to follow: the control has lost its settings.
- **A UserControl inside another one goes the same way.** With `Begin Project1.Dial` in Outer.ctl, renaming the project lists and writes Outer.ctl too; its Dial keeps `Reading` with Outer's designer open and loses it with it closed.
- With the control renamed and the form open, VB6 writes the last lines in small letters and another order: `_extentx`, `_extenty`, `unit`, `reading`. The values are the same.
- Dial.ctl keeps its file name. Its `Begin VB.UserControl` line and `VB_Name` both say Knob.
- The Properties window is empty for a UserControl whose designer isn't open, so its name can only be changed there with it open.

### With the old name in the code

With `Private d As Project1.Dial` in Form1's code and a module, or `As Dial` when the control is renamed, VB6 says "Compile error: User-defined type not defined" at the rename and shows the line. After OK the new name stands. **But Form1.frm isn't listed and isn't written then:** only P.vbp, or P.vbp and Dial.ctl. The code isn't changed either. So on disk the form still says `Project1.Dial`, and the next time it opens as in the next section.

### A form that names a type that isn't there

A project `Shop` whose form says `Project1.Dial`, and one whose control is Knob while the form says `Shop.Dial`. Both alike:

| When | VB6 |
|---|---|
| opening the project | "Errors during load. Refer to '…\Form1.log' for details". Form1.log: `Line 12: Class Project1.Dial of control Dial1 was not a loaded control class.` |
| opening the designer | the same message again. The log has the line above and four more: `Line 19: The property name _ExtentX in Dial1 is invalid.`, and the same for `_ExtentY`, `Reading` and `Unit` |
| on the form | an empty PictureBox called Dial1, with the place, size, `TabIndex` and `ToolTipText` of the lost control |
| leaving | P.vbp and Form1.frm are listed as changed |
| Save Form1 | asks "Save File As" with the name Form1, so the file isn't written over by itself |
| what's saved then | `Begin VB.PictureBox Dial1`, with `ScaleHeight` and `ScaleWidth` and without the control's own lines; the project's `Form=` line names the new file |

**HexIDE** wasn't run for these.
