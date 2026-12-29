## A LostFocus that moves the focus: by Tab, by a click and by code (2026-12-27, #9092, `/make`, SP6, real keys and clicks)

**The question.** `Text1_LostFocus` checks what was typed and gives the focus back with `Text1.SetFocus`. Which events come, in which order, does the control that was clicked still have its Click, and does the
check hold when Tab is pressed again and again?

**The probe.** A form with Text1, a control B behind it and Text3. Every handler logs its name and `ActiveControl`. B is a TextBox, CommandButton, CheckBox, OptionButton, ListBox, Dropdown List or PictureBox in turn.
Real Tabs and clicks on Windows 10. Native code; the 34 programs with a click as p-code too, all alike.

### The order

Text1's LostFocus calls `Text1.SetFocus`. In brackets what `ActiveControl` is:

| | Events |
|---|---|
| Tab | Text1 LostFocus (B); B GotFocus (Text1); B LostFocus (Text1); Text1 GotFocus (Text1) |
| a click on B | B MouseDown (B); Text1 LostFocus (B); B GotFocus (Text1); B LostFocus (Text1); Text1 GotFocus (Text1); B MouseUp (Text1) |
| `B.SetFocus` in Text1's KeyDown or KeyPress | the same four as with Tab |

- **Every event of the move comes before any that the check causes.** B has its GotFocus though it has lost the focus again by then.
- **`Text3.SetFocus` in the check:** the same, and Text3 is the one that has the focus at the end.
- **With `MsgBox "…": Text1.SetFocus`** B has its GotFocus while the box is open, with `ActiveControl` B. A click has no MouseUp then, and Text1 gets the KeyUp of the Enter that closed the box.
- **An OptionButton** has its Click behind its GotFocus, by Tab as well: it's selected though the focus goes back.

### Does the click still count?

| B | Click, with `SetFocus` in Text1's LostFocus | with a `MsgBox` before it |
|---|---|---|
| CommandButton, also with `CausesValidation = False` or `Cancel = True` | **no** | no |
| CheckBox | no | no |
| OptionButton | no | yes |
| ListBox | yes, between B's GotFocus and its LostFocus | yes |
| TextBox, PictureBox | yes, after MouseUp | no |

A button loses the focus while it's held down, and then it has no Click.

### Does the check hold?

`If Not IsNumeric(Text1.Text) Then Text1.SetFocus`, a letter in Text1, and ten Tabs, or seven with a `MsgBox` in the check, each followed by Enter. **Text1 has the focus after each of them, and LostFocus runs once for each Tab.** The same with
a ComboBox of any Style as B, with Enter that calls `B.SetFocus`, with a click, and with `Cancel = True` in Text1's Validate.

### What else the LostFocus may do to B

By Tab, by Shift+Tab and by a click, B being the element 1 of a control array that was loaded at run time:

| In Text1's LostFocus | What follows |
|---|---|
| `Unload B` | **B has no GotFocus.** The next control in the tab order has the focus and its GotFocus |
| `B.Enabled = False` or `B.Visible = False` | B GotFocus, B LostFocus, and then the GotFocus of the next control |
| `Unload B: Text3.SetFocus` | the next control's GotFocus and LostFocus, and then Text3's GotFocus |

### Forms shown by a key or a click

`Form2.Show`, `Form2.Show vbModal` and `Form2.Show: Me.Hide`, called from KeyDown, KeyPress, a list's or a ComboBox's Click by an arrow, and a button's Click: **Form2's Load, the old control's LostFocus, Form1's Deactivate, Form2's Activate,
and the GotFocus in Form2**, in each of them. An arrow in a ComboBox's open list is no exception.

- **A letter whose KeyDown shows a form** still goes into the box it was pressed in, with its KeyPress and Change, before that box's LostFocus. With a modal form too. The KeyUp is the new form's.
- **A button's MouseUp** comes before its LostFocus if its Click shows a form, and after the modal form has closed if that form is modal.

### Option buttons

`Option1_LostFocus` after an arrow reads `Option2.Value` as **True** and its own as False. After a click on Option2 it still reads its own as True.

### In HexIDE

`FocusFrameTests` pins the order, the ten Tabs and the unloaded element. HexIDE differs in these:

- **The KeyUp of the Enter that closes a `MsgBox`** doesn't come.
- **B's GotFocus waits for the box to close,** as a handler's own events do. So it reads Text1 as `ActiveControl`, and an OptionButton's Click does too.
- **A ListBox's Click** comes behind the focus events that the check causes.
- **The access key of a CommandButton or a CheckBox whose Click shows a form** has the form's Deactivate and Activate before the LostFocus (#9096).
