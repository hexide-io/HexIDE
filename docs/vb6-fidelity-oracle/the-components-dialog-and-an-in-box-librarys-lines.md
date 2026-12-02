## The Components dialog and an in-box library's lines (2026-10-26, #1103, design-time)

**The probe.** VB6 SP6's IDE, driven on the oracle VM's console by keystrokes and photographed at each step. The project
held two forms:
- **Form1** had a ProgressBar, and so MSCOMCTL.OCX's lines in the `.vbp` and in its header.
- **Form2** had no control.

In the Components dialog (Ctrl+T), "Microsoft Windows Common Controls 5.0 (SP2)" was checked, and the project saved with
Save Project. Form2's Caption was then changed and the form saved with Ctrl+S. Last, "Microsoft Windows Common Controls
6.0 (SP6)" was unchecked, which Form1 uses.

**The `.vbp` line.** Checking 5.0 and saving wrote:

```text
Type=Exe
Object={831FDD16-0C5C-11D2-A9FC-0000F8754DA1}#2.0#0; MSCOMCTL.OCX
Form=Form1.frm
Form=Form2.frm
Object={6B7E6392-850A-101B-AFC0-4210102A8DA7}#1.3#0; COMCTL32.OCX
Startup="Form1"
```

The new line went **after the last `Form=` line**, not beside the `Object=` line already there after `Type=`, which
stayed where it was. A project file VB6 writes from scratch puts its `Object=` lines after `Type=`, so where a line lands
depends on whether it was read or added. The obvious guess, that VB6 regroups its `Object=` lines on save, is wrong.

**A form's header.** Form2 was saved after both libraries were referenced, and its file has no `Object =` line. A form
names a library in its header only once it holds one of its controls; the project referencing it is not enough. Form1's
header, which VB6 had written when its ProgressBar was placed, reads
`Object = "{831FDD16-0C5C-11D2-A9FC-0000F8754DA1}#2.0#0"; "MSCOMCTL.OCX"`. The same form of line for COMCTL32.OCX is in
`corpus/inbox-controls`, written by vb6.exe: `Object = "{6B7E6392-850A-101B-AFC0-4210102A8DA7}#1.3#0"; "COMCTL32.OCX"`.

**The descriptions.** The dialog lists the two libraries as "Microsoft Windows Common Controls 6.0 (SP6)" and "Microsoft
Windows Common Controls 5.0 (SP2)". Those are the default values of the type libraries' registry keys,
`HKCR\TypeLib\{guid}\2.0` and `\1.3`, character for character. The dialog adds nothing, and the service pack is part of
the registry's text, so a machine with another service pack installed would show another suffix.

**Unchecking a library in use.** Refused **at once, when the box is unchecked**, not at OK or Apply:

| | |
|---|---|
| Title | Microsoft Visual Basic |
| Text | Can't remove control or reference; in use |
| Icon | Warning |
| Buttons | OK, Help |

After OK, the box is checked again and the dialog stays open.

**In HexIDE.** The Components dialog lists `ControlLibraries.All` under these descriptions, checked where the project
references them. Any other library the project's `Object=` lines name is listed, checked, and can't be changed there.
Checking one adds its line, which the project writer puts after the last `Form=` line. Unchecking one a form uses is
refused with VB6's text, and the box goes back. The toolbox offers each referenced library's ProgressBar, and placing
one adds the library's header line to its form if the form has none.

**Not measured:**
- whether VB6 drops a form's header line once the form's last control of that library is deleted. For a cut, it does:
  the next section measured it on 2026-12-02;
- the order of two `Object=` lines added in one Apply.

### A form's library lines follow its controls, and a paste into a project without the library (2026-12-02, #6125, #1458, design-time, IDE, SP6)

**The question.** #1458's paste rule took two things on trust:
- a form's own `Object =` line is what lets VB6 load an OCX control on it;
- VB6 opens a form whose `Object =` line no control uses.

Neither was measured. What do the `.vbp`'s `Object=` lines and the form's header each do when VB6 opens a form? And
what does VB6 write when an OCX control is pasted into another form, in the same project or in another project of a
group?

**The rig.** VB6 SP6 6.00.9782 in the Win10 oracle guest, driven in its console session. Each project opened in a fresh
vb6.exe.
- **The forms:** each held a CommandButton, and some an MSCOMCTL.OCX ImageList.
- **The library's lines,** as VB6 writes them:
  - in a `.vbp`: `Object={831FDD16-0C5C-11D2-A9FC-0000F8754DA1}#2.0#0; MSCOMCTL.OCX`;
  - in a form's header: `Object = "{831FDD16-0C5C-11D2-A9FC-0000F8754DA1}#2.0#0"; "MSCOMCTL.OCX"`.
- **Opening:** a character was typed and deleted in the code window, then Ctrl+S, then File > Save Project.
- **Pasting:**
  1. the ImageList was selected in its form's designer, and Ctrl+X cut it;
  2. the other form's designer was opened, and Ctrl+V pasted;
  3. Ctrl+S, then File > Save Project, or Save Project Group.

Every file was compared afterwards with what was written before the run.

**Opening a form:**

| The form's header | Its controls | The `.vbp` | VB6 |
|---|---|---|---|
| MSCOMCTL's line | a CommandButton | references MSCOMCTL | opens with no error. **The save drops the header line.** |
| MSCOMCTL's line | a CommandButton | doesn't reference it | opens with no error. The save drops the line, and the `.vbp` gains no `Object=` line. |
| no line | CommandButton, ImageList | references MSCOMCTL | opens with no error. **The save adds the header line.** |
| MSCOMCTL's line | CommandButton, ImageList | references MSCOMCTL | opens with no error. The save keeps the line. |
| MSCOMCTL's line | CommandButton, ImageList | doesn't reference it | **"Errors during load".** `Form1.log` reads `Line 21: Class MSComctlLib.ImageList of control ImageList1 was not a loaded control class.` |

- **The last row's message box,** with a warning icon and OK and Help, reads "Errors during load. Refer to
  '…\Form1.log' for details". Line 21 is the ImageList's `Begin` line.
- **The last row saved nothing:** the message box was still open.
- **Each save changed the form only as the table says,** apart from an empty code line left by the typed character.

**Pasting** an ImageList cut from Form1, whose header names MSCOMCTL, into Form2, whose header names no library:

| Where Form2 is | VB6 |
|---|---|
| the same project, whose `.vbp` references MSCOMCTL | pastes it at Left 0, Top 0. The saved Form2 has MSCOMCTL's header line. The saved Form1, with no ImageList left, has none. The `.vbp`'s `Object=` line is unchanged. |
| another project of a group, whose `.vbp` doesn't reference MSCOMCTL | **refuses,** with two message boxes, below |

The two message boxes, each titled "Microsoft Visual Basic":
1. **An error icon,** with OK and Help: "ActiveX control 'MSComctlLib.ImageList' not referenced in this project.  Use
   Project/Components... to add a reference."
2. **After OK, a warning icon,** with Yes, No and Help: "Error loading '&lt;CLIPBOARD&gt;'.  A control could not be
   loaded due to load error.  Continue?"

| Answer | Form2, as saved |
|---|---|
| Yes | **A PictureBox named `ImageList1`** at Left 0, Top 0, 1000 × 1000 twips, `BackColor = &H000000FF&` (red), `TabIndex = 1`. Its block is written before Command1's, and the header names no library. |
| No | Nothing was pasted. After Ctrl+S, Form2 was byte-identical to what was written. |

**After either answer:**
- **Unchanged files:** Project2's `.vbp`, Project1's `.vbp` and the `.vbg` were byte-identical to what was written.
- **Form1** was saved without its ImageList: the cut had taken it.

**What it says:**
- **VB6 loads an OCX control by the project's `Object=` lines, not the form's.**
  - A form whose header names the library still has its ImageList refused when the `.vbp` doesn't reference it.
  - A form whose header doesn't name it loads the ImageList when the `.vbp` does.
- **VB6 writes a form's header from the controls it holds, every time it saves the form:**
  - a line for each library with a control on the form, and no other;
  - a line no control uses is dropped, and a missing one is added;
  - Form1 lost its line when its only ImageList was cut, which answers the first item under *Not measured* above for a
    cut.
- **A line no control uses is harmless.** VB6 opens the form with no error, whether or not the project references the
  library, and doesn't add the library to the project.
- **VB6 won't paste an OCX control into a project that doesn't reference its library.**
  - It names the Components dialog as the fix, and offers a PictureBox stand-in under the control's name.
  - It never adds the reference itself.
  - After a cut, the control is gone from its own form whichever answer is given. Undo wasn't tried.

**The guesses this overturned.**
- **HexIDE's paste test gave the opposite reason.** `Pasted_into_another_form_it_goes_only_where_that_form_declares_its_library`
  says that "without its Object line nothing says which OCX the ImageList comes from, and VB6 cannot load it".
  - **Within one project that's wrong.** The project's line is what VB6 loads by, and VB6 writes the form's line itself
    on its next save.
  - **The form's line matters only** to a reader that sees the form without its project.
- **#1458's ruling assumed VB6 opens a form with a line it doesn't use.** It does, and drops the line on its next save.

**In HexIDE,** read from main `2a305dcc5`, not run:
- `FormEditViewModel.PasteControls` carries an unmodelled control into another form only when that form's header names
  every library the source form's did. It doesn't read the `.vbp`'s lines.
- #1458 is changing that.

**Not measured:**
- **Other gestures:** a copy rather than a cut, a Delete, and Undo after the refused paste.
- **A container:** one holding an OCX control and other controls, pasted into such a project. Would Yes paste the rest?
- **The refused ImageList at load,** in the last opening row: whether VB6 puts a PictureBox in its place there too, as
  the paste does.
- **Other libraries** than MSCOMCTL.OCX.
