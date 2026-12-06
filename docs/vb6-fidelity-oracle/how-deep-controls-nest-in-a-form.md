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

## Past level 24 in other roots, and what a drop leaves behind (2026-12-01, #6016, `/make` and IDE, SP6)

**The question.** #6004 made HexIDE's load drop what VB6 drops from a form. It decided more cases by reasoning, listed
in #6016:
- other roots;
- a control HexIDE doesn't model;
- two drops;
- a dropped control's `.frx` record;
- the tab order and the code after a drop;
- where the drop lines sit among the other load errors.

What does VB6 do in each?

**The probe.** VB6.EXE 6.00.9782 (SP6) in the oracle VM.
- **The `/make` cases** were built native, as above, and the result is each build's `.log`.
- **The IDE cases** were opened in a fresh vb6.exe, which said "Errors during load". After OK, the probe dirtied the code
  window and pressed Ctrl+S, which opened Save As.
- **Where Save As wrote:** the dialog opened on a folder that UAC redirects, so the saved files were read from
  `AppData\Local\VirtualStore\Windows\SysWOW64`.
- **The chains** are PictureBoxes, each `Begin` inside the last, as above.

**Other roots and controls, `/make`:**

| Case | Load log | Build |
|---|---|---|
| A UserControl holding a 25-deep chain | `UserControl1.log`: `Line 159: Maximum nesting level for controls exceeded with PictureBox25.` | `p.ocx` built, with `Startup="(None)"` |
| A PropertyPage holding a 25-deep chain | `PropertyPage1.log`: `Line 161: Maximum nesting level for controls exceeded with PictureBox25.` | failed with "Sub Main() doesn't exist": the project had no `Startup` line, so this row says nothing about the build |
| An MDIForm holding a 25-deep chain, its first box `Align = 1` | `MDIForm1.log`: `Line 161: Maximum nesting level for controls exceeded with PictureBox25.` | `p.exe` built |
| The same MDIForm, 24 deep | none | `p.exe` built |
| A form with 24 PictureBoxes and an MSComctlLib `ProgressBar` inside the last, at level 25 | `Form1.log`: `Line 166: Maximum nesting level for controls exceeded with ProgressBar1.` | `p.exe` built, the build also printing "Errors occurred during load." |
| A form with 24 PictureBoxes and two CommandButtons inside the last | `Line 162: Maximum nesting level for controls exceeded with Command1.`, then `Line 170: Maximum nesting level for controls exceeded with Command2.` | `p.exe` built |

**Where the nesting line sits among other load errors, `/make`.** Each form here also held an unknown property:
`Bogus1 = 1` on the form's own line 4, and `Bogus2 = 2` on Command9, a CommandButton after the chain.

| Chain | `Form1.log`, in order |
|---|---|
| none | `Line 4: The property name Bogus1 in Form1 is invalid.`, then `Line 13: The property name Bogus2 in Command9 is invalid.` |
| 24 deep | `Line 4` (Bogus1), then `Line 181` (Bogus2) |
| 25 deep | `Line 162: Maximum nesting level for controls exceeded with PictureBox25.`, then `Line 4` (Bogus1), then `Line 188` (Bogus2) |
| 25 deep, with only `Bogus2` | `Line 161` (PictureBox25), then `Line 187` (Bogus2) |

`/make` refuses a form with an unknown property ("could not be loaded"), so all four builds failed for that reason.

**What a drop leaves behind, in the IDE:**
- **The tab order.** PictureBox1 to PictureBox25 held TabIndex 0 to 24, and Command8 and Command9, on the form after
  the chain, held 25 and 26. Saved after the drop:
  - PictureBox1 to PictureBox24 kept 0 to 23;
  - Command8 kept 25;
  - Command9 took 24.

  That's the load rule on the TabIndex page ("What a form's saved TabIndexes become when it loads", #4843), with the
  controls counted after the drop. 25 is within 0 to 25 and free, so Command8 keeps it. 26 is out of range, so Command9
  takes 24, the smallest number free.
- **The code.** `PictureBox25_Click` stayed in the saved file's code as it was, beside `Command9_Click`.
- **The `.frx`.** TextBox25, a multiline TextBox at level 25, cited record `0000` of `Form1.frx`, "Hello". Text9, on
  the form, cited `0006`, "World". Saved as `Form1c.frm`:
  - `Form1c.frx` held 6 bytes, the "World" record alone;
  - Text9 cited `"Form1c.frx":0000`;
  - Text9's TabIndex went from 25 to 24, by the same rule.

**What it shows:**
- **Every root has the form's limit.** A UserControl, a PropertyPage and an MDIForm each logged the form's message for a
  control at level 25. The UserControl and the MDIForm built, as a form does.
- **A control HexIDE doesn't model is dropped like any other,** and logged by its own name.
- **Each control at level 25 gets its own line,** in file order.
- **The nesting lines come first.** With a 25-deep chain, the nesting line came before the form's own line-4 error.
  With a 24-deep chain, the two property errors came in file order.
- **A drop leaves nothing in the `.frx`.** The save writes the kept controls' records alone, renumbers their
  citations, and renumbers the tab order by the load rule. The dropped control's code stays.
- **This answers two of the 11-30 section's open items:** a UserControl, as the root rather than a container, and the
  dropped control's code.

### Not measured

- **A dropped control whose `.frx` record is a picture.** A text record was used.
- **A TabStrip at level 25 with saved tabs.** An OCX control at level 25 was measured: the ProgressBar.
- **A UserControl, PropertyPage or MDIForm opened in the IDE,** rather than built.
