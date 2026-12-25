## TabIndex and TabStop at run time (2026-10-26, #1974)

**The probe.** A form of eight controls with TabIndex 0 to 7:
- Command1, Text1, Label1 and Check1;
- Frame1, with Option1 inside it;
- the control array `cmdA(0)` and `cmdA(1)`;
- a Timer, which has no TabIndex.

`Sub Main` loads the form and, under `On Error Resume Next`, makes one assignment per row. It prints the error, then
each control's TabIndex in the order listed above. Before each row the order is put back by setting each control's
TabIndex to its original value in turn. The program was built with `/make` as native code and as p-code in the oracle
guest's session 0, VB6 SP6, and both builds printed the same lines.

**Setting TabIndex.**

| Assignment | Error | Command1 … cmdA(1) |
|---|---|---|
| (as loaded) | | `0 1 2 3 4 5 6 7` |
| `Check1.TabIndex = 0` | 0 | `1 2 3 0 4 5 6 7` |
| `Command1.TabIndex = 7` | 0 | `7 0 1 2 3 4 5 6` |
| `Command1.TabIndex = 5` | 0 | `5 0 1 2 3 4 6 7` |
| `Text1.TabIndex = 8`, `= 99`, `= 32767` | 0 | `0 7 1 2 3 4 5 6`: past the last is the last |
| `Text1.TabIndex = 40000` | 6 | unchanged |
| `Text1.TabIndex = -1`, `= True` | 380 | unchanged |
| `Text1.TabIndex = 1.5`, `= 2.5` | 0 | `0 2 1 3 4 5 6 7`: each is 2, rounded half to even |
| `Text1.TabIndex = "3"` | 0 | `0 3 1 2 4 5 6 7` |
| `Text1.TabIndex = "abc"` | 13 | unchanged |
| `Text1.TabIndex = Null` | 94 | unchanged |
| `Text1.TabIndex = Empty` | 0 | `1 0 2 3 4 5 6 7`: Empty is 0 |
| `Text1.TabIndex = 1`, its own | 0 | unchanged |
| `Option1.TabIndex = 0`, inside Frame1 | 0 | `1 2 3 4 5 0 6 7` |
| `Frame1.TabIndex = 0` | 0 | `1 2 3 4 0 5 6 7` |
| `cmdA(1).TabIndex = 0` | 0 | `1 2 3 4 5 6 7 0` |
| `Label1.TabIndex = 7` | 0 | `0 1 7 2 3 4 5 6` |

So a form has **one tab order**, across its containers and its control arrays, and setting TabIndex moves the control
to that place in it. The controls between its old place and its new one each move by one. TabIndex reads as an
Integer, and is converted as one before anything moves. A Timer's is 438, late-bound.

**TabStop.** Each row is the value read back, its type and the error:

| Assignment to `Text1.TabStop` | Logged |
|---|---|
| none | `True Boolean 0` |
| `False`, `0`, `"False"`, `Empty` | `False Boolean 0` |
| `5` | `True Boolean 0` |
| `"abc"` | `True Boolean 13`: unchanged |
| `Null` | `True Boolean 94`: unchanged |

- **`Text1.TabStop = False` leaves the order as it was.**
- **Option1 and Check1 read True,** and Option1 reads False after `Option1.TabStop = False`. Option1 was alone in its
  Frame, with nothing selected.
- **A Label or a Frame has no TabStop:** reading or setting one is 438, late-bound.

**An option button in a group reads the group's stop.** A second probe put Option1 and Option2 in Frame1, with Option2
selected in the form. Each row is Option1's TabStop, then Option2's:

| Step | Option1, Option2 |
|---|---|
| loaded, Option2 selected | `False True` |
| `Option1.Value = True` | `True False` |
| `Option2.TabStop = False` | `True False` |
| `Option2.Value = True` | `False True` |

**What this overturned.** The obvious guess was that an option button reads back the TabStop it was given, with the
group only deciding where Tab stops. It isn't: it reads False beside a selected option, and selecting it makes it
True again, whatever it was set to before. Every row was read with the form loaded and not yet shown.

**In HexIDE (#1974):**
- **Reading and setting work** on every control VB6 gives a TabIndex, for every row above.
- **A set renumbers the whole form,** whose order is the order the running form tabs in.
- **An option button reads the stop its group allows it,** worked out when it is read, so a form loaded and not yet
  shown reads as VB6's does. Selecting one makes it its group's stop again.
- **Not measured:**
  - the TabIndex a control array element loaded at run time takes (measured since: it's last, see the next section);
  - a UserControl's TabIndex, which HexIDE doesn't bind yet.

### A Toolbar and a TreeView in the order, and an element loaded at run time (2026-12-22, `/make`, native and p-code, SP6)

**The probe.** VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on 2026-12-22 (hexide-int). The two builds logged the same lines. A form holds a TreeView `Tvw`, a Toolbar `Bar1`, three TextBoxes, one of them the control array
element `Text3(0)`, and a CommandButton, with `TabIndex` 0 to 5 in its `.frm`. The rows ran in order, each from where the one
before left off. No assignment raised an error.

| Statement | Tvw | Text1 | Bar1 | Text2 | Text3(0) | Command1 | Text3(1) |
|---|---|---|---|---|---|---|---|
| as saved | 0 | 1 | 2 | 3 | 4 | 5 |  |
| `Text2.TabIndex = Text2.TabIndex` | 0 | 1 | 2 | 3 | 4 | 5 |  |
| `Text2.TabIndex = 1` | 0 | 2 | 3 | 1 | 4 | 5 |  |
| `Load Text3(1)` | 0 | 2 | 3 | 1 | 4 | 5 | 6 |
| `Text3(1).TabIndex = Text3(1).TabIndex` | 0 | 2 | 3 | 1 | 4 | 5 | 6 |
| `Command1.TabIndex = 0` | 1 | 3 | 4 | 2 | 5 | 0 | 6 |
| `Command1.TabIndex = 99` | 0 | 2 | 3 | 1 | 4 | 6 | 5 |
| `Bar1.TabIndex = 0` | 1 | 3 | 0 | 2 | 4 | 6 | 5 |
| `Unload Text3(1)` | 1 | 3 | 0 | 2 | 4 | 5 |  |

- **A Toolbar and a TreeView each take a place like any other control.** The controls round them count them, and setting a
  Toolbar's `TabIndex` moves it.
- **`Load` puts the new element last:** 6, one past the highest.
- **`Unload` closes the gap** it leaves.
- Assigning a control its own `TabIndex` changes nothing, and 99 is the last place, as the table above has it.

**Not measured:** whether Tab stops at the Toolbar; loading into an array when a number in the order is missing; the other
Common Controls.

### Every kind of element loaded at run time, and a control made with Controls.Add (2026-12-23, #7880, `/make`, native and p-code, SP6)

**The probe.** VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on 2026-12-23 (hexide-int). The two builds logged the same lines. A form holds one element 0 each of a Label, CommandButton, Frame, CheckBox, ListBox and TreeView array, and `Text1`, with `TabIndex` 0 to 6. The rows ran in order.

| Statement | Lbl(0) | Cmd(0) | Fra(0) | Chk(0) | Lst(0) | Tvw(0) | Text1 | Lbl(1) | Cmd(1) | Fra(1) | Chk(1) | Lst(1) | Tvw(1) |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| as saved | 0 | 1 | 2 | 3 | 4 | 5 | 6 |  |  |  |  |  |  |
| `Load Lbl(1)` | 0 | 1 | 2 | 3 | 4 | 5 | 6 | 7 |  |  |  |  |  |
| `Load Cmd(1)` | 0 | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 |  |  |  |  |
| `Load Fra(1)` | 0 | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 |  |  |  |
| `Load Chk(1)` | 0 | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 | 10 |  |  |
| `Load Lst(1)` | 0 | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 | 10 | 11 |  |
| `Load Tvw(1)` | 0 | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 | 10 | 11 | 12 |
| `Unload Lbl(1)` | 0 | 1 | 2 | 3 | 4 | 5 | 6 |  | 7 | 8 | 9 | 10 | 11 |

- **Every kind goes to the end when it's loaded,** the Label and the Frame included, and nothing else moves.
- **`Unload` closes the gap** for all that come after it.

Then a control was made with `Controls.Add`, numbered three times, and removed, for each of four classes. `Added` is the new control:

| Class | on `Add` | `Added.TabIndex = 0` | `= 99` | `= 2` | then `Text1.TabIndex = 0` | the highest left after `Controls.Remove` |
|---|---|---|---|---|---|---|
| `VB.TextBox` | 12 | 0 | 12 | 2 | 3 | 11 |
| `VB.Label` | 12 | 0 | 12 | 2 | 2 | 11 |
| `VB.CommandButton` | 12 | 0 | 12 | 2 | 2 | 11 |
| `MSComctlLib.TreeCtrl.2` | 12 | 0 | 12 | 2 | 2 | 11 |

- **An added control has a place like any other.** Moving it moves the others, and removing it closes its gap.
- After `= 2`, `Text1.TabIndex = 0` moved the added TextBox to 3. In the other three rows `Text1` was at 0 already, so nothing moved.
- **One added inside a Frame,** `VB.TextBox in Fra(0)`, was numbered 12, one past the highest, as well.
- **`Text1.TabIndex = -1` is error 380,** and changes nothing.

### A UserControl element loaded beside Toolbars, and a Toolbar saved with no TabIndex (2026-12-24, #7880, `/make`, native and p-code, SP6)

**The question.** Does a loaded element of a UserControl array go last when the form has Toolbars, some of them loaded too? And where does a Toolbar go whose block has no `TabIndex` line? VB6 always writes one, so only a hand-written file lacks it.

**The probe.** VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on 2026-12-24 (hexide-int). The two builds logged the same lines. Each row started from the form freshly loaded. `Dial1` is a UserControl array with element 0 on the form.

**With `TabIndex` saved:** `Toolbar1(0)` 0 and `Dial1(0)` 1.

| Statements, in order | Toolbar1(0) | Toolbar1(1) | Dial1(0) | Dial1(1) |
|---|---|---|---|---|
| `Load Dial1(1)` | 0 |  | 1 | 2 |
| then `Dial1(1).TabIndex = Dial1(1).TabIndex` | 0 |  | 1 | 2 |
| `Load Toolbar1(1)`, `Load Dial1(1)` | 0 | 2 | 1 | 3 |
| then `Unload Toolbar1(1)` | 0 |  | 1 | 2 |
| then `Dial1(0).TabIndex = 0` | 1 |  | 0 | 2 |
| `Load Dial1(1)`, `Load Toolbar1(1)` | 0 | 3 | 1 | 2 |

With two separate Toolbars at 0 and 1 and `Dial1(0)` at 2, `Load Dial1(1)` gave 3.

**With no `TabIndex` line on the Toolbar,** and `Dial1(0)` saved as 0:

| Statements, in order | Toolbar1(0) | Toolbar1(1) | Dial1(0) | Dial1(1) |
|---|---|---|---|---|
| as loaded | 1 |  | 0 |  |
| `Load Dial1(1)` | 1 |  | 0 | 2 |
| `Load Toolbar1(1)`, `Load Dial1(1)` | 1 | 2 | 0 | 3 |
| `Load Dial1(1)`, `Load Toolbar1(1)` | 1 | 3 | 0 | 2 |

Two separate Toolbars with no line, before `Dial1(0)` in the file, took 1 and 2.

- **A loaded element goes last,** whatever kinds of control are on the form, and an unload closes the gap.
- **A Toolbar saved with no `TabIndex` still has a place,** after the control that saved one, though the Toolbars come first in the file. Two of them take theirs in the file's order.

**Not measured:** a missing line on any other kind of control, and one where the saved numbers leave a gap.

### Where the Tab key stops, with TabStop True and with it False (2026-12-23, #8058, `/make`, native and p-code, SP6)

**The question.** Does `TabStop = False`, set in code, keep the Tab key away from every kind of control?

**The probe.** VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on 2026-12-23 (hexide-int). The two builds logged the same lines. Four forms, with Tab pressed by `keybd_event`: every plain control with its lists filled; the Common Controls; MSCOMCT2's; and MSFlexGrid, RichTextBox and MaskEdBox. Each started from `Text1`. Then `TabStop = False` was assigned to every control but `Text1`, and Tab was pressed three times. It raised nothing on the controls named below.

| Form | Tab went to, with TabStop True | then, with it False |
|---|---|---|
| plain controls | Command1, Check1, Option1, List1, List2, Combo1, Combo2, Combo3, Picture1, HScroll1, VScroll1, Dir1, Drive1, File1, Text1, Command1 | `Text1` each time |
| Common Controls | TextV, ListView1, TreeView1, TabStrip1, SSTab1, Slider1, ImageCombo1, Text1, TextV | `Text1` each time |
| MSCOMCT2 | TextV, UpDown1, DTPicker1, MonthView1, Text1 | `Text1` each time |
| MSFlexGrid, RichTextBox, MaskEdBox | TextV, MSFlexGrid1, RichTextBox1, MaskEdBox1, Text1 | `Text1` each time |

- **`TabStop = False` works on all of them,** a filled ListBox, both kinds of combo with an edit box, and a MonthView included.
- **Tab passes by a Toolbar, a StatusBar, a ProgressBar and a FlatScrollBar** either way. Reading `TabStop` back logged nothing for them, so an error stopped that line. Its number wasn't logged.
- **A ListBox is one stop,** however many items it has, and so is a Simple combo.

`TabStop = 0` saved in the form file is [measured below](#tabstop-saved-as-false-shifttab-a-click-and-tabstop-turned-on-again-2026-12-23-8058-make-native-and-p-code-sp6).

### TabStop saved as False, Shift+Tab, a click, and TabStop turned on again (2026-12-23, #8058, `/make`, native and p-code, SP6)

**The question.** Does `TabStop = 0` in the form file work as it does set in code, and what still reaches such a control?

**The probe.** VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on 2026-12-23 (hexide-int), with real keys and mouse. The two builds logged the same lines. Two projects with one form: Text1, a ListBox, one with check boxes, a ComboBox of each Style, a MonthView, a DirListBox,
a FileListBox, a DriveListBox, a CommandButton, a PictureBox, an HScrollBar and Text2. One project saved `TabStop = 0` on all but the two TextBoxes, and the other set it in code.

| TabStop | Keys | The focus went to |
|---|---|---|
| True on all | Tab from Text1 | List1 List2 Combo1 Combo2 Combo3 Month1 Dir1 File1 Drive1 Command1 Picture1 HScroll1 Text2 Text1 |
| True on all | Shift+Tab from Text1 | Text2 HScroll1 Picture1 Command1 Drive1 File1 Dir1 Month1 Combo3 Combo2 Combo1 List2 List1 Text1 |
| False, saved | Tab from Text1 | Text2 Text1 Text2 |
| False, saved | Shift+Tab from Text2 | Text1 Text2 Text1 |
| False, in code | Tab from Text1 | Text2 Text1 Text2 |
| False, in code | Shift+Tab from Text2 | Text1 Text2 Text1 |
| True again, in code, in both projects | Tab from Text1 | List1 List2 Combo1 Combo2 Combo3 Month1 Dir1 File1 Drive1 Command1 Picture1 HScroll1 Text2 Text1 |
| True again, in code, in both projects | Shift+Tab from Text1 | Text2 HScroll1 Picture1 Command1 Drive1 File1 Dir1 Month1 Combo3 Combo2 Combo1 List2 List1 Text1 |

**With TabStop False,** saved or set in code, the rest was the same:

- **A click gave the control the focus,** and Tab then went to Text2 and Shift+Tab to Text1. The HScrollBar was the exception: a click on its arrow left the focus in Text1.
- **`SetFocus` worked on all twelve,** the HScrollBar included, and Tab then went to Text2.
- **Down in the ListBox** moved ListIndex and kept the focus there.
- **Turned off while it had the focus,** the ListBox, the MonthView and both combos with an edit box kept it, and Tab went to Text2.
- **`TabStop` read back** as False on all twelve when loaded, and True once set.

### A control of any kind saved with no `TabIndex` line (2026-12-25, #7880, `/make`, native and p-code, SP6)

**The question.** A Toolbar whose block has no `TabIndex` line went last. Is that so for other kinds, and does it matter where the block is in the file? VB6 always writes the line, so only a file from elsewhere lacks it.

**The probe.** VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run unelevated on a Windows 10 guest's console on
2026-12-25 (hexide-vb6), en-GB. Each form has three TextBoxes with `TabIndex` 0, 1 and 2, and a control
`X` with no `TabIndex` line, written first, second or last. A fourth form has two such controls, `X` and `Y`, written last. `TabIndex` was read as the form loaded, and again after `T1.TabIndex = T1.TabIndex`. Native and p-code logged the same lines.

**In all 120 reads the TextBoxes kept 0, 1 and 2, `X` was 3, and `Y` was 4.** The 15 kinds were CommandButton, Frame, ImageCombo, Label, ListBox, ListView, MonthView, MSFlexGrid, PictureBox, ProgressBar, Slider, StatusBar, TextBox, Toolbar and TreeView.

- **A control with no line goes after every control that has one,** wherever it is in the file, and two of them go in the file's order. (discriminating: `X` written first; rules out both 0 and the block's place in the file)
- **Its number is settled as the form loads.** Setting another control's `TabIndex` to what it was changed nothing.

**Not measured:** one inside a Frame or a PictureBox; a gap or a repeat among the numbers that are there.
