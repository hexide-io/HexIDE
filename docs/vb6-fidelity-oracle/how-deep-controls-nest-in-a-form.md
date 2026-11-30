## How deep VB6 lets controls nest in a form (2026-11-30, #5942, `/make` and IDE, SP6)

**The question.** How deep can a `.frm` nest controls, each `Begin` inside the last, and still load, save, build and
run? #5937 needed it: HexIDE's loader recursed once per level and overflowed the stack between 200 and 250 levels, so
#5937 refuses a form nested deeper than 100 (the form being 1). That limit was HexIDE's own guess at a safe bound. The
guess it rested on was that VB6 either had no limit or a high one. Neither is true.

**The rig.** VB6 6.00.9782 in the oracle VM (Win10-C). Each `.frm` held a chain of controls, every one inside the last,
each with `Height = 2000`, `Left = 10`, `Top = 10`, `Width = 2000` and its own `TabIndex`. The form's `Form_Load`
counted `Me.Controls`, then walked each control's `.Container` up to `Me` and logged the deepest walk, where a control
directly on the form is level 1.
- **`/make`:** each project was built native (`CompilationType=0`) and p-code (`-1`), and each build that produced an
  `.exe` was run in the console session.
- **The IDE:** the 25-deep form was opened in vb6.exe, dirtied with a code-window edit, and saved with Ctrl+S.

**The answer: a control can sit at most 24 levels below the form,** counting the form's own children as level 1. It's
the same for PictureBoxes and Frames, native and p-code, and it counts every control, not only containers.

| The chain | `/make`: load log, then the build | Run |
|---|---|---|
| 5, 23 or 24 PictureBoxes | no load log; `Build of 'p.exe' succeeded.` | `count 5 / deepest 5`, `count 23 / deepest 23`, `count 24 / deepest 24` |
| 24 Frames | the same | `count 24 / deepest 24` |
| 25 PictureBoxes | `Form1.log`: `Line 161: Maximum nesting level for controls exceeded with PictureBox25.`; the build still succeeds | crashes at start |
| 25 Frames | `Line 161: Maximum nesting level for controls exceeded with Frame25.`; the build still succeeds | crashes at start |
| 100 PictureBoxes | the same message, still naming `PictureBox25`; the build succeeds | crashes at start |
| 23 PictureBoxes, a CommandButton in the last | no load log | `count 24 / deepest 24` |
| 24 PictureBoxes, a CommandButton in the last | `Line 162: Maximum nesting level for controls exceeded with Command1.`; the build succeeds | crashes at start |

The 24- and 25-deep chains of both kinds were built native and p-code, and the two gave the same row each time. The 5-,
23- and 100-deep chains and the CommandButton rows were built native only.

- **"Crashes at start":** the program wrote nothing. Windows' Application log holds `APPCRASH` events (1001) for every
  one of these builds, matched to each `p.exe` by its link timestamp, with exception `c0000005` (an access violation)
  in `ntdll`. It holds none for the builds that ran.
- **The line number** is the line after the over-deep control's last property: its own `End`, or the `Begin` of
  the first control inside it. The message names the over-deep control, and only that one. The 100-deep chain logged
  one line, for `PictureBox25`.
  - **Overturned.** This page first said it was the over-deep control's own `Begin` line (#5947). Its probe forms
    say otherwise.
  - `PictureBox25` begins on line 155 and has five properties, so line 161 is its `End`, or, in the 100-deep chain,
    `PictureBox26`'s `Begin`.
  - In the 24-deep chain with a CommandButton in the last, `Command1` begins on line 155 and has six properties, so
    the logged line 162 is its `End`.
  - The menu chain below agrees: `mnu25` begins on line 59, and line 61 is its `End`.

**In the IDE,** opening the 25-deep PictureBox form:
1. shows "Errors during load. Refer to '…\Form1.log' for details", with the same line in the log;
2. loads the form, and the save below shows it held no `PictureBox25`;
3. answers Ctrl+S with Save As rather than saving over the file, as it does for any form that loaded with errors;
4. writes a form holding `PictureBox1` to `PictureBox24`, 25 `Begin` blocks counting the form's own, with no
   `PictureBox25`.

**What resisted explanation.** VB6 logs the error and then builds the form anyway, and the program it builds crashes
before `Form_Load` writes anything. I have no rule for why the build doesn't fail, only these rows.

### What VB6 drops: the whole subtree (2026-11-30, #5948)

The 25-deep PictureBox chain again, with a CommandButton, `Command1`, inside `PictureBox25`, so a control past the
limit holds another.
- **`/make`, native:** `Form1.log` holds one line, `Line 161: Maximum nesting level for controls exceeded with
  PictureBox25.`, and nothing for `Command1`. The build succeeds, and the program writes nothing.
- **The IDE:** `Form1.log` holds the same line, and Ctrl+S opens Save As. Saved that way, the form holds
  `PictureBox1` to `PictureBox24`, 25 `Begin` blocks counting the form's own, and no `PictureBox25` or `Command1`.

So VB6 drops the over-deep control with everything inside it, and logs only the control it dropped.

### Menus count towards the same limit (2026-11-30, #5948, `/make`, native only)

Each form held a chain of menus, each `Begin VB.Menu` inside the last, with a `Caption` each. `Form_Load` logged
`Me.Controls.Count`, then how many of those controls were `Menu`s.

| The chain | `/make`: load log, then the build | Run |
|---|---|---|
| 5, 6, 7 or 24 menus | no load log; `Build of 'p.exe' succeeded.` | `count 5 / menus 5`, `count 6 / menus 6`, `count 7 / menus 7`, `count 24 / menus 24` |
| 25 menus | `Form1.log`: `Line 61: Maximum nesting level for controls exceeded with mnu25.`; the build still succeeds | writes nothing |

So a `.frm` can nest menus 24 deep, and the 25th menu meets the same message as a 25th control.

### The designer refuses a 25th level silently (2026-11-30, #5948, the IDE)

The form held a CommandButton, `CmdOut`, on the form, and a chain of PictureBoxes, each 60 twips inside the last. A
click in the innermost box selects it: the Properties window read `PictureBox24` for the 24-deep chain.

| What I did | Innermost box at level 23, so the new control lands at 24 | Innermost box at level 24, so it would land at 25 |
|---|---|---|
| Chose the CommandButton tool and dragged inside the innermost box | `Command1` drawn inside it, selected, the toolbar reading `270, 225` and `990 x 990` | nothing: no control, no dialog, the selection unchanged (`Form1`) |
| Selected `CmdOut`, pressed Ctrl+C, clicked the innermost box, pressed Ctrl+V | "You already have a control named 'CmdOut'. Do you want to create a control array?" | nothing: no dialog, the selection unchanged (`PictureBox24`) |

So VB6's designer won't put a control at level 25, and says nothing when it refuses. HexIDE refuses too, and says why
in its status bar, because a silent no-op reads as a broken tool (#5948).

**Not measured:**
- whether VB6 beeps when its designer refuses;
- moving an existing control into a level-24 box;
- how deep VB6's Menu Editor lets menus be indented;
- the menu chains built as p-code;
- other containers, such as an SSTab, a UserControl, or a PictureBox on a Frame;
- the line VB6 writes for a dropped control's code (`Command1_Click` and the like).

**Where this leaves HexIDE.** HexIDE's 100 (#5937) keeps the loader from crashing, and every form VB6 can save loads
under it. But a form HexIDE writes 25 or more levels deep fails in VB6: it loads with an error, loses a control and
everything inside it, and builds a program that crashes. #5948 matches VB6 at load and stops HexIDE's designer from
writing such a form.
