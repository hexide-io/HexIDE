## The procedure a designer double-click writes for each control (2026-11-17, #4411, design-time, IDE, SP6)

**The question.** HexIDE's designer writes the first event in a control's list when a control is double-clicked, so a
TextBox gets `Text1_KeyDown` (#4411). VB6 is said to write each control's default event, `Text1_Change` for a
TextBox, but only a double-click on a designer's background had been measured (see "A UserControl's and a
PropertyPage's own events"). Which procedure does VB6 write for each in-box control?

**The probe.** SP6's IDE, in the guest's console session through the agent. `W4411.vbp` is a Standard EXE whose
`Form1` holds one of each of VB6's twenty in-box controls on a grid, each read from its file at a known twip position.
The steps, for each control and for an empty point of the form:
1. The form's designer was opened from the Project window and maximized.
2. The real pointer double-clicked the middle of the control: for the Line, the middle of a horizontal line with
   `BorderWidth` 3; for the Frame, inside its border below the caption.
3. The code window's Object and Procedure boxes were read with `CB_GETLBTEXT`, with the Properties window's object
   box read beside them to confirm which control was selected.
4. The code window was closed, and Shift+F7 brought the designer back before the next double-click.

At the end, Ctrl+S saved the form, and the saved file was read.

**A trap in the probe, recorded so the next one avoids it.** On the first pass, Ctrl+F4 sometimes left the code
window open. The next double-click then landed in the code window, selected a word there, and the boxes still named the
previous procedure: Picture1 read `Form` / `Load`, and HScroll1 `Command1` / `Click`. Four rows read stale like that. Each
was taken again with the designer confirmed in front and the Properties window naming the control, which is what the
table records.

**The double-click.**

| Control | Object box | Procedure box | The saved file gained |
|---|---|---|---|
| (the form's background) | `Form` | `Load` | `Private Sub Form_Load()` |
| PictureBox | `Picture1` | `Click` | `Private Sub Picture1_Click()` |
| Label | `Label1` | `Click` | `Private Sub Label1_Click()` |
| TextBox | `Text1` | `Change` | `Private Sub Text1_Change()` |
| Frame | `Frame1` | `DragDrop` | `Private Sub Frame1_DragDrop(Source As Control, X As Single, Y As Single)` |
| CommandButton | `Command1` | `Click` | `Private Sub Command1_Click()` |
| CheckBox | `Check1` | `Click` | `Private Sub Check1_Click()` |
| OptionButton | `Option1` | `Click` | `Private Sub Option1_Click()` |
| ComboBox | `Combo1` | `Change` | `Private Sub Combo1_Change()` |
| ListBox | `List1` | `Click` | `Private Sub List1_Click()` |
| HScrollBar | `HScroll1` | `Change` | `Private Sub HScroll1_Change()` |
| VScrollBar | `VScroll1` | `Change` | `Private Sub VScroll1_Change()` |
| Timer | `Timer1` | `Timer` | `Private Sub Timer1_Timer()` |
| DriveListBox | `Drive1` | `Change` | `Private Sub Drive1_Change()` |
| DirListBox | `Dir1` | `Change` | `Private Sub Dir1_Change()` |
| FileListBox | `File1` | `Click` | `Private Sub File1_Click()` |
| Shape | `(General)` | `(Declarations)` | nothing |
| Line | `(General)` | `(Declarations)` | nothing |
| Image | `Image1` | `Click` | `Private Sub Image1_Click()` |
| Data | `Data1` | `Validate` | `Private Sub Data1_Validate(Action As Integer, Save As Integer)` |
| OLE (empty) | `OLE1` | `Updated` | `Private Sub OLE1_Updated(Code As Integer)` |

Each stub VB6 wrote is the declaration, a blank line and `End Sub`.

**What the rows say:**
- **A double-click writes the control's default event, not the first in its list,** as the issue reasoned for the
  TextBox. The default isn't always Click: a TextBox, ComboBox, scroll bar, DriveListBox and DirListBox get Change,
  and a Timer gets Timer.
- **A Frame gets `DragDrop`.** The obvious guess is Click, which a Frame also raises; it isn't Click.
- **A Shape and a Line have no events,** so VB6 opens the code window at `(General)` `(Declarations)` and writes
  nothing.
- **An empty OLE container opens its code, not the Insert Object dialog,** and gets `Updated`.
- **The Data control gets `Validate`,** with VB6's two `Integer` arguments.

**Seen in passing, one probe only: VB6 files a new event procedure in alphabetical order.** The double-clicks went in
the order TextBox, form, Label, Frame, CommandButton, OptionButton, ComboBox, ListBox, VScrollBar, Timer, DriveListBox,
DirListBox, Image, Data, OLE, CheckBox, FileListBox, PictureBox, HScrollBar. The saved file holds the nineteen stubs
ordered by procedure name instead: `Check1_Click`, `Combo1_Change`, `Command1_Click`, `Data1_Validate`, `Dir1_Change`,
`Drive1_Change`, `File1_Click`, `Form_Load`, `Frame1_DragDrop`, `HScroll1_Change`, `Image1_Click`, `Label1_Click`,
`List1_Click`, `OLE1_Updated`, `Option1_Click`, `Picture1_Click`, `Text1_Change`, `Timer1_Timer`, `VScroll1_Change`.
One probe can't say whether the order compares with case or without, or where a stub goes beside code a person wrote.

**Not measured:** the release build; an MDIForm's background; a control array element (`Index` set); a UserControl
placed on a form; the ActiveX controls (ListView, TreeView and the rest); a second double-click on a control whose
default procedure already exists.

## What choosing an object in the code window's Object box writes (2026-12-03, #6261, design-time, IDE, SP6)

**The question.** The FileListBox's probe (#164) saw VB6 write `File1_Click` when `File1` was chosen in the code
window's Object box. Click is both a FileListBox's double-click event and the first event in its Procedure box, so that
row can't say which rule VB6 follows. Which is it? And what does VB6 do for the form, for a control with no events, and
for a control that already has an event procedure?

**The probe.** SP6's IDE (VB6.EXE 6.00.9782), one fresh vb6.exe per case, in the guest's console session through the
agent. Each case is a Standard EXE whose `Form1` holds at most one control or menu. The driver opened the form's code
window from the Project window with F7. Ctrl+F2 moved to the Object box, Alt+Down opened it, and End or a letter, then
Enter, chose an entry. The boxes were then read with `CB_GETLBTEXT`, Ctrl+S saved the form, and the saved file was read.

| `Form1` holds | Its code before, after `Option Explicit` | Keys in the open Object box | Object box, Procedure box after | Its code after |
|---|---|---|---|---|
| Frame1 | none | End, Enter | `Frame1`, `DragDrop` | `Private Sub Frame1_DragDrop(Source As Control, X As Single, Y As Single)`, an empty line, `End Sub` |
| no control | none | End, Enter | `Form`, `Load` | `Private Sub Form_Load()`, an empty line, `End Sub` |
| Line1 | none | End, Enter | `Form`, `Load` | `Private Sub Form_Load()`, an empty line, `End Sub` |
| Line1 | none | `L`, Enter | `(General)`, `(Declarations)` | none |
| Text1 | `Text1_KeyPress`, holding a comment | End, Enter | `Text1`, `KeyPress` | as before |
| Text1 | `Text1_Change`, holding a comment | End, Enter | `Text1`, `Change` | as before |
| Text1 | `Text1_KeyUp`, then `Text1_KeyDown`, each holding a comment | End, Enter | `Text1`, `KeyDown` | as before |
| Text1 | `Text1_KeyUp`, `Text1_Change`, then `Text1_KeyDown`, each holding a comment | End, Enter | `Text1`, `Change` | as before |
| Text1, a control array element with `Index = 0` | none | End, Enter | `Text1`, `Change` | `Private Sub Text1_Change(Index As Integer)`, an empty line, `End Sub` |
| a menu, `mnuFile` | none | End, Enter | `mnuFile`, `Click` | `Private Sub mnuFile_Click()`, an empty line, `End Sub` |
| Shape1 | none | `S`, Enter | `(General)`, `(Declarations)` | none |

"As before" means the saved `Form1.frm` was byte for byte the file the case started from: no stub was added and
nothing moved. Rows eight to eleven were taken in a second run, the same day and on the same guest.

**What the rows say:**
- **An object with no event procedure gets the one a double-click writes,** not the first event by name. Frame1 got
  `DragDrop`, as a double-click on a Frame does ("The procedure a designer double-click writes for each control"), and
  not Click, which a Frame also raises. The form got `Load`, as a double-click on its background does, and not
  Activate.
- **A Line and a Shape aren't in the Object box.** For the Line, End chose `Form`, so `Form` was the last entry, and `L`
  chose nothing, leaving `(General)`. For the Shape, `S` chose nothing. A double-click on either writes nothing too.
- **A control array element and a menu get a stub too.** The element gets its default event's, with `Index As Integer`
  first, and the menu gets `Click`.
- **An object that already has an event procedure gets none written.** The Procedure box shows one of the existing
  procedures, even when it isn't the default: with `Text1_KeyPress` alone, it showed KeyPress and wrote no Change.
- **With two or three, it showed the first by name.** With KeyUp then KeyDown it showed `KeyDown`. With KeyUp, Change
  then KeyDown it showed `Change`: neither the first in the file (KeyUp) nor the last (KeyDown).

So the rule these eleven rows fit: an object with event procedures goes to the first of them by name, and one without
gets the stub of its default event, the one a double-click writes. That rule is read from these rows only.

**Not measured:** an MDIForm's, a UserControl's or a PropertyPage's code window, and the controls on one; the ActiveX
controls; a control array whose elements have procedures; where the caret lands; the release build.

**In HexIDE.** #6261.

## What the code window counts as an object's event procedure (2026-12-03, #6297, #6284, design-time, IDE, SP6)

**The question.** HexIDE finds an object's event procedure by searching the code for `Sub <object>_<event>`. That
search also matches a longer procedure name and a comment (#6297). Does VB6 treat either as the event procedure? And
does it treat a menu's `mnuFile_Click` as the menu's Click (#6284)?

**The probe.** The same driver and guest as the section above, one fresh vb6.exe per case. Each `Form1` held one
control or menu, and the code below after `Option Explicit`. The Object box was chosen as above: Ctrl+F2, Alt+Down,
End, Enter. The Procedure box was reached with Ctrl+F2 and Tab, opened with Alt+Down, and chosen with a letter and
Enter. The saved form was then read.

| `Form1` holds | Its code before | Keys | Object box, Procedure box after | Its code after |
|---|---|---|---|---|
| Text1 | `Private Sub Text1_ChangeColour()`, holding a comment | Object box: End, Enter | `Text1`, `Change` | the procedure, an empty line, then `Private Sub Text1_Change()`, an empty line, `End Sub` |
| Text1 | the comment line `' Sub Text1_Change is gone` | Object box: End, Enter | `Text1`, `Change` | the comment, then `Private Sub Text1_Change()` on the next line, an empty line, `End Sub` |
| Text1 | `Text1_Click`, then `Text1_KeyDownHandler()`, each holding a comment | Object box: End, Enter | `Text1`, `Click` | as before |
| | | then the Procedure box: `K`, Enter | `Text1`, `KeyDown` | both procedures, an empty line, then `Private Sub Text1_KeyDown(KeyCode As Integer, Shift As Integer)`, an empty line, `End Sub` |
| a menu, `mnuFile` | `Private Sub mnuFile_Click()`, holding a comment | Down three times from the code's first line, into the procedure's body | `mnuFile`, `Click` | (not saved) |

**What the rows say:**
- **A longer name isn't the event's procedure.** `Text1_ChangeColour` didn't stop the Object box writing `Text1_Change`,
  and `Text1_KeyDownHandler` didn't stop the Procedure box writing `Text1_KeyDown`.
- **A comment isn't one either.** A comment naming `Sub Text1_Change` didn't stop the Object box writing it.
- **Where the new procedure went differed.** After `End Sub` VB6 left an empty line before the new `Private Sub`, as
  after `Option Explicit` in the section above. After the comment it left none. The rows don't say why, and no rule is
  read from them.
- **A menu's Click procedure is the menu's.** With the caret in `mnuFile_Click`'s body, the boxes showed `mnuFile` and
  `Click`.

**Not measured:** a designer double-click with either a longer name or a comment present; a comment inside a procedure;
a longer name on the form's own events.

**In HexIDE.** #6297 and #6284.

## Down and Up in the code window's closed Object and Procedure boxes (2026-12-03, #6298, design-time, IDE, SP6)

**The question.** In HexIDE, Down and Up on a closed box that has the focus step its entry, and each step counts as a
choice, so each writes a stub (#6298). What does VB6 do?

**The probe.** The same driver and guest. Each case's `Form1` held `Text1`, `Frame1` and `Command1`, or `Text1` alone,
as the table says. Ctrl+F2 put the focus on the closed Object box, and Tab then moved it to the Procedure box. After
each key both boxes were read with `CB_GETLBTEXT`, and at the end the code window's text was copied and the form saved.
With the three controls, the Object box listed `(General)`, `Command1`, `Form`, `Frame1` and `Text1`.

| `Form1` holds, and its code | Keys | Object box, Procedure box after each | Its code after |
|---|---|---|---|
| the three controls, no code | Ctrl+F2, then Down three times | `(General)`, `(Declarations)`; then `Command1`, `Click`; then `Form`, `Load` | as before, and the Object box's list was still open (a `ComboLBox` window) |
| the same | Ctrl+F2, Down three times, then Escape | `Form`, `Load` after the Downs; `(General)`, `(Declarations)` after Escape | as before |
| the same, after `Text1` was chosen with Alt+Down, End and Enter, which wrote `Text1_Change` | Ctrl+F2, then Up twice | `Text1`, `Change` each time, and no list opened | `Text1_Change` only |
| `Text1` alone, with `Private Sub Text1_Change()` holding a comment, the caret in its body | Ctrl+F2 and Tab, then Down twice | `Text1`, `Change`; then `Text1`, `Change`; then `Text1`, `Click` | as before, and the list was still open |

**What the rows say:**
- **Down opens a closed box's list.** The first Down changed nothing that `CB_GETLBTEXT` read. The later ones moved
  through the open list.
- **Moving through the open list writes nothing.** The Object box passed `Command1` and `Form`, and the Procedure box
  passed `Click`, and no stub was written. Escape went back to where the box had been. Enter, in the section above, is
  what chose.
- **Up on a closed box does nothing.** It neither stepped nor opened the list.
- **While the Object box's list was open,** the Procedure box followed the highlighted object: it showed `Click` for
  `Command1` and `Load` for the form.

**Not measured:** the mouse wheel over either box; Up and Down once the list is open, beyond the rows above; Home, End,
Page Up and Page Down on a closed box; F4.

**In HexIDE.** #6298.

## The Object box's order, a new stub after comments, and a designer double-click beside a longer name (2026-12-04, #6321, #6320, #6297, design-time, IDE, SP6)

**The questions.**
- **Order:** the section above found the Object box alphabetical for one form. Does it ignore case? Where does `_` sort, and does `Text10` come before `Text9`? (#6321)
- **A new stub's place:** after a trailing comment, VB6 wrote the stub on the next line. What happens after a comment and an empty line, after two comments, and after a comment following `End Sub`? And through the Procedure box? (#6320)
- **A double-click:** does a designer double-click treat a longer name or a comment as the Object box does? (#6297)

**The probe.** The same driver and guest as the sections above, one fresh vb6.exe per case, each a Standard EXE loaded from disk.
- **The double-click cases (2026-12-03):** Shift+F7 opened the designer, and the driver double-clicked the centre of `Text1`'s `ThunderTextBox` window.
- **The order case:** Ctrl+F2 and Alt+Down opened the Object box, and each Down moved through it. After each key, the entry `CB_GETLBTEXT` read was logged with its index.
- **What was read:** the code window's text was copied, and the form saved.

**The order.** `Form1` held six TextBoxes, in the file order `Text9`, `B2`, `A_1`, `Text10`, `a1`, `AB`. The Object box listed eight entries:

| Index | 0 | 1 | 2 | 3 | 4 | 5 | 6 | 7 |
|---|---|---|---|---|---|---|---|---|
| Entry | `(General)` | `A_1` | `a1` | `AB` | `B2` | `Form` | `Text10` | `Text9` |

- **`(General)` comes first, then the rest sorted, `Form` among them.** That's as in the section above, whose form held `Text1`, `Frame1` and `Command1` in that order and listed `(General)`, `Command1`, `Form`, `Frame1`, `Text1`.
- **The sort ignores case:** `a1` came before `AB`.
- **`_` sorts before a digit:** `A_1` came before `a1`, so the comparison isn't ordinal, `_` being U+005F and `1` U+0031.
- **Digits compare as characters:** `Text10` came before `Text9`.
- **The guest's locale wasn't read.** .NET's `StringComparer.InvariantCultureIgnoreCase` gives the same eight in the same order (checked on Windows, 2026-12-04), and `OrdinalIgnoreCase` doesn't.

**A new stub's place.** `Form1` held `Text1` and the code below after `Option Explicit` and an empty line. Each choice wrote `Private Sub Text1_Change()`, an empty line and `End Sub`, placed as the last column says.

| The code before | The choice | Where the new stub went |
|---|---|---|
| `' a comment`, then an empty line | `Text1` in the Object box | after that empty line, so one empty line between |
| `' first comment`, then `' second comment` | `Text1` in the Object box | on the line straight after the second comment |
| `Private Sub Foo()`, `End Sub`, then `' trailing comment` | `Text1` in the Object box | on the line straight after the comment |
| `Private Sub Text1_Click()` holding a comment, `End Sub`, then `' trailing comment` | `Text1` in the Object box, which went to `Text1_Click` and wrote nothing; then `Change` in the Procedure box | **at the top,** after `Option Explicit` and an empty line, with an empty line after `End Sub` and before `Private Sub Text1_Click()` |

- **After a trailing comment the stub follows it directly,** through the Object box, as the section above found for one comment.
- **The Procedure box put the stub elsewhere: above the existing procedure, not at the end.** The section above saw the Procedure box write `Text1_KeyDown` at the end, below `Text1_Click` and `Text1_KeyDownHandler`, with no trailing comment. These rows don't say what decides between the two, and **no rule is read from them.** The next section measured the rule.

**The double-click, 2026-12-03.** `Form1` held `Text1` and the code below after `Option Explicit`.

| The code before | The code after a double-click on `Text1` |
|---|---|
| none | `Private Sub Text1_Change()`, an empty line, `End Sub` |
| `Private Sub Text1_ChangeColour()`, holding a comment | that procedure, an empty line, then `Private Sub Text1_Change()`, an empty line, `End Sub` |
| the comment line `' Sub Text1_Change is gone` | the comment, then `Private Sub Text1_Change()` on the next line, an empty line, `End Sub` |

- **A double-click treats a longer name and a comment as the Object box does:** neither counts as `Text1_Change`.

**Not measured:** names that differ only in case; other punctuation; a UserControl's, PropertyPage's or MDIForm's Object box; a stub's place after `Rem`.

**In HexIDE.** The order is followed since #6321, the double-click since #6297, and the stub's place since #6320.

## Where a new event procedure goes (2026-12-04, #6320, design-time, IDE, SP6)

**The question.** The section above saw the Procedure box put a new stub at the end once and above the existing
procedure once, and read no rule from it. What decides where VB6 writes a new event procedure?

**The probe.** The same driver and guest as the sections above, one fresh vb6.exe per case, each a Standard EXE loaded
from disk. `Form1` held `Text1`, and a second TextBox `Text2` or a Timer `Timer1` where the table names one. After
`Option Explicit` and an empty line, it held the procedures listed, in that order, each holding a comment, with an
empty line between them.
- **The caret:** Ctrl+Home, then Down, put it in the body of the procedure the table names. Both boxes were read to
  confirm it.
- **The choice:** the Procedure box was reached with Ctrl+F2 and Tab, opened with Alt+Down, and chosen with Home, or a
  letter, and Enter. The Object box and the double-click were driven as in the sections above.
- **What was read:** both boxes, then the code window's text, copied, and the saved form.

| The procedures before | The caret in | The choice | Where the new procedure went |
|---|---|---|---|
| `Text1_KeyUp`, `Text1_Click` | `Text1_Click` | Procedure box: `Change` | first, above `Text1_KeyUp` |
| `Text1_Click`, `Text1_KeyUp` | `Text1_Click` | Procedure box: `KeyDown` | between `Text1_Click` and `Text1_KeyUp` |
| `Text1_Click`, `Text1_KeyUp` | `Text1_KeyUp` | Procedure box: `Change` | first, above `Text1_Click` |
| `Text2_Click`, `Text1_KeyUp` | `Text1_KeyUp` | Procedure box: `Change` | first, above `Text2_Click` |
| `Text2_Change`, `Text1_KeyUp` | `Text1_KeyUp` | Procedure box: `Click` | first, above `Text2_Change` |
| `Text1_Click`, then the comment line `' about KeyUp` directly above `Text1_KeyUp` | `Text1_Click` | Procedure box: `KeyDown` | between `Text1_Click` and the comment, which stayed above `Text1_KeyUp` |
| `Zed()`, a procedure of no object, then `Text1_KeyUp` | `Text1_KeyUp` | Procedure box: `Change` | between `Zed` and `Text1_KeyUp` |
| `Form_Unload` | `Form_Unload` | Procedure box: `Activate` | first, above `Form_Unload` |
| `Timer1_Timer` | not moved after the code window opened | Object box: `Text1` | first, above `Timer1_Timer` |
| `Timer1_Timer` | none: the designer had focus | a double-click on `Text1` | first, above `Timer1_Timer` |

Where a new procedure went above another, VB6 wrote it, then an empty line, at the place that procedure, or the comment
over it, had begun. The empty line above that place stayed above the new procedure.

**What the rows settle:**
- **VB6 writes a new event procedure above the first event procedure, in file order, whose name sorts after its own.**
  With none, it goes at the end, as the sections above found.
- **The caret doesn't decide it.** Rows 2 and 3 have the caret in different procedures, and each gives the place the
  rule gives.
- **Whole names are compared, across objects.** `Text1_Click` went above `Text2_Change`. Comparing event names alone
  would have put it below, after `Text2_Change`, and comparing only `Text1`'s procedures would have put it after
  `Text1_KeyUp`.
- **Only event procedures count, the form's included.** `Zed` and the section above's `Text1_KeyDownHandler` and
  `Text1_ChangeColour` sort after the new names, and VB6 passed over each. `Form_Unload` counted.
- **A comment directly above that procedure stays with it.**
- **The Object box and a designer double-click follow the same rule** as the Procedure box.

**This explains the section above's Procedure box rows.** `Text1_KeyDown` went at the end because only `Text1_Click`
was an event procedure, and it sorts before. `Text1_Change` went above `Text1_Click` because `Click` sorts after.

**Not measured:**
- names that differ only in case, or hold characters other than letters, digits and `_`;
- a comment over that procedure that is more than one line, or has an empty line below it;
- a UserControl's or PropertyPage's code window;
- Add Procedure.

**In HexIDE.** Followed since #6320.

## Where a double-click on a form goes when it has code already (2026-12-24, #8356, design-time, IDE, SP6)

**The question.** A double-click on an empty form writes `Form_Load` ("The procedure a designer double-click writes for each control"). What
if `Form_Load` is there already, or another of the form's event procedures is? Where is the caret, and does the form count as changed? The
first of those sections left "a second double-click on a control whose default procedure already exists" unmeasured, and an MDIForm's background.

**The probe.** SP6's IDE (VB6.EXE 6.00.9782), one fresh vb6.exe per case, in the guest's console session through the agent. The code window
was opened first with the caret at its top, except where the table says otherwise. Shift+F7 opened the designer, and the real pointer
double-clicked the form's face, or the middle of `Text1`. Both boxes were read. Then `'q` was typed with no click, to mark the caret, and the
code copied.

| What was double-clicked | The code before, after `Option Explicit` | Object box, Procedure box | Where `'q` went |
|---|---|---|---|
| the form | none | `Form`, `Load` | a new `Form_Load`, on its empty line |
| the form | `Form_Load`, with two lines in it | `Form`, `Load` | the start of its first line |
| the form | the same, the caret left at the end of its second line | `Form`, `Load` | the start of its first line |
| the form | `Sub Helper()`, then `Form_Unload` | `Form`, `Unload` | the start of `Form_Unload`'s first line |
| the form | `Form_Unload`, then `Form_Activate` | `Form`, `Activate` | the start of `Form_Activate`'s first line |
| the form | `Form_Load`, then `Form_Activate` | `Form`, `Activate` | the start of `Form_Activate`'s first line |
| `Text1` | `Text1_KeyPress` | `Text1`, `KeyPress` | the start of its first line |
| `Text1` | `Text1_KeyUp`, then `Text1_KeyDown` | `Text1`, `KeyDown` | the start of `Text1_KeyDown`'s first line |
| an MDIForm | none | `MDIForm`, `Load` | a new `Private Sub MDIForm_Load()`, on its empty line |
| the form's caption, in the designer | none | no code window: the designer stayed in front | not typed |

Whether the form counts as changed was read by pressing Alt+F4 on the IDE straight after the double-click, with nothing typed:

| The code before | The double-click | Quitting |
|---|---|---|
| none | yes, so it wrote `Form_Load` | asked whether to save |
| `Form_Load` | yes, so it wrote nothing | quit without asking |
| `Form_Load` | none, as a control | quit without asking |

**What the rows say:**
- **A double-click goes where the Object box goes** ("What choosing an object in the code window's Object box writes"): to the first of the
  object's event procedures by name, and only an object with none gets its default one written.
- **The default event has no claim of its own.** The obvious guess is that a double-click on a form opens `Form_Load` when there is one. With
  `Form_Activate` there too, it opened that. (discriminating: `Form_Load`, then `Form_Activate`)
- **The caret goes to the start of the procedure's first line,** wherever it was before.
- **Only a stub that was written changes the form.**

**Not measured:** a control or an MDIForm with its default procedure and an earlier one by name; a UserControl or PropertyPage with code; an
ActiveX control; the release build.

**In HexIDE.** Followed since #8356.
