## Appearance, BorderStyle and Alignment set in code (2026-12-25, #8905)

Two `/make` programs on the Windows 10 guest, each built as native code and as p-code: the same answer in every row. Each control was
reached through an `Object` variable under `On Error Resume Next`, on a form made for it.

**Setting `Appearance` sets both colours as well.** The colours were `vbGreen` and `vbRed` before each assignment.

| Control | After `Appearance = 1` | After `Appearance = 0` |
|---|---|---|
| Frame, CheckBox, OptionButton, Label, PictureBox, the form | BackColor `&H8000000F`, ForeColor `&H80000012` | BackColor `&H80000005`, ForeColor `&H80000008` |
| TextBox, ListBox, ComboBox | both unchanged | both unchanged |

It makes no difference whether the value changes: `x.Appearance = x.Appearance` takes the chosen colours away too. A colour set after it
stays.

**What each assignment does:**

| Assignment | On | Result |
|---|---|---|
| `Appearance = 0`, `= 1` | all of the above, and a CommandButton | taken |
| `Appearance = 2`, `= 5` | Frame, CheckBox, OptionButton; `= 5` on the others with a colour | error 380, nothing changes |
| `BorderStyle = 0`, `= 1`, `= "0"` | Frame | taken |
| `BorderStyle = 2`, `= -1` | Frame | error 380 |
| `BorderStyle = "x"` | Frame | error 13 |
| `BorderStyle = 1`; `= 2` | Label | taken; error 380 |
| `BorderStyle = 0` | TextBox, PictureBox | taken |
| `Alignment = 0`, `= 1`, `= "1"` | CheckBox, OptionButton | taken |
| `Alignment = 2` | CheckBox, OptionButton | error 380 |
| `Alignment = 3` | Label | error 380 |
| `Alignment = 1` | Frame | error 438 |
| `Style = 1` | CheckBox, OptionButton, CommandButton | error 382 |

`TypeName` of `Appearance`, `BorderStyle` and `Alignment` is Integer. A CommandButton made flat reads 0. What that looks like wasn't
measured.

**What this overturned:** our own expectation that only a Label's BackColor goes with its `Appearance` (#796), and only when the value
changes.

**In HexIDE:** a Frame, CheckBox, OptionButton and Label do this. `Appearance` can't be set in code yet on a PictureBox, a form, a TextBox,
a ListBox, a ComboBox or a CommandButton. `Alignment` on a CheckBox and an OptionButton came with #8902.
