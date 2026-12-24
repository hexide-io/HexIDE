## Validate, and leaving a control (2026-12-23, #7947 and #7948)

When does a control's `Validate` run, what does `Cancel` stop, and in what order do the events of a click or a key come? HexIDE never
raised `Validate`, and raised a click's `LostFocus` and `GotFocus` before its `MouseDown`.

**The probes.** Fifteen `/make` projects, SP6, native and p-code, run on a console with real input: `SetCursorPos`, `mouse_event` and
`keybd_event`. Each handler logs its name and `Me.ActiveControl`, in brackets below. Every step starts with the focus in `Text1`. Its
`Validate` leaves `Cancel` alone in the first column and sets it to True in the second. **The two builds logged the same at every one of
the 578 steps.**

- **Driving the program:** twelve of them send their input from `Sub Main` and pump messages with `DoEvents`. The other sends it from a
  Timer and returns, so the program's own message loop handles it. The two ways logged the same at every step they share.
- **Marked in the tables:** `TextN`, `CmdN` and `CmdNo` have `CausesValidation` False. `CmdDefault` is the Default button and `CmdCancel` the Cancel one.

### The rules

**What asks,** each only when the control it goes to has `CausesValidation` True:
- a press of **any** mouse button on an enabled control, one that never takes the focus included, such as a Label, a Frame or an Image;
- **a press on an in-box OCX control too,** and one that is refused does nothing at all: a Toolbar's button isn't clicked, a tab doesn't
  change and a MonthView's month doesn't turn. A Toolbar, a StatusBar, a ProgressBar and a FlatScrollBar have no `CausesValidation`
  (438 on a Toolbar), so a program can't have a Toolbar's button skip the check;
- a press on a control made with `Controls.Add`. It is asked itself when it's left, through its `WithEvents` variable;
- Tab, Shift+Tab, and an arrow key between option buttons;
- an access key: a button's, a CheckBox's, an OptionButton's, an SSTab's or a TabStrip's tab's, and a Label's or a Frame's, which passes the
  focus on.

**What doesn't ask:** `SetFocus`, Enter on a Default button, Esc on a Cancel one, a menu's shortcut, a menu opened by a click or by its
access key and an item chosen from it, a click on the form itself, one where
a Shape or a disabled control is, showing another form, and going to another program and back.

**Closing the form never asks.** With a `Validate` that always cancels, the close box, Alt+F4, `Unload Form1` from a module, and `Unload Me`
from a menu's shortcut or a button with `CausesValidation` False all closed it.

**Who is asked: the last control that took the focus while its `CausesValidation` was True,** however it took it. It needn't have the
focus now:
- after a click on `CmdN`, a click on `TextV` asks `Text1`, with `CmdN` the active control;
- **if that is cancelled, the focus goes back to `Text1`,** and `CmdN` loses it. This is the least obvious of the rules;
- a click back on `Text1` asks nothing;
- setting `Text1.CausesValidation` to False once it has the focus doesn't stop its `Validate`;
- a CommandButton can be the one, and it has no `Validate` event, so nothing runs;
- **each form has its own,** an MDI form and each of its children included. Going out to another form asks nothing. A press on a control
  asks that control's own form, whichever form the focus is in: a click back on the child's `TextV`, from a text box on the MDI form, asks
  the child's `Text1`.

**`Cancel` is a Boolean,** so 0.25 or 5 assigned to it is True, and `Not Cancel` after 5 is False.

**What Cancel stops: everything.** The target has no MouseDown, MouseUp, Click or focus event. Only MouseMove still comes while the
button is down.

**The order, when it's allowed:**
- **a click:** Validate, MouseDown, the old control's LostFocus, the new one's GotFocus, then a button's or a list's Click, then MouseUp.
  A TextBox, a PictureBox, a Label and the like have MouseUp before Click;
- **an access key:** a CommandButton's and a CheckBox's Click comes **before** the two focus events, and an OptionButton's after. The control has the
  focus already in its Click, so a `SetFocus` there takes it on, and all the focus events follow;
- **`ActiveControl`** is still the old control in Validate, and already the new one in LostFocus. In MouseDown it's the new one on an
  intrinsic control, a ListView, a TreeView, a MonthView and an MSFlexGrid, and still the old one on an SSTab, a TabStrip, a Slider, a
  DTPicker and a RichTextBox;
- **the control has dealt with the press by its MouseDown:** a ListBox has its new ListIndex there, and a TextBox its new caret. So a
  `GotFocus` handler that selects all the text keeps it selected through a click.

**A `Validate` that does something itself:**
- **`SetFocus`:** the move goes ahead all the same, and takes the focus from the control the handler gave it to. The handler's own focus
  events come after the target's MouseDown. If it also cancels, the focus comes back to `Text1`;
- **`Unload Me`** is error 365, "Unable to unload within this context", and the form stays;
- **a `MsgBox`,** with the button let go before it's answered: the target has MouseDown and the focus, and **no MouseUp or Click**. VB6 then
  leaves the pointer with a TextBox, a CommandButton, a CheckBox or a ListBox, so the next click goes to that control wherever it's
  made. It doesn't with a PictureBox or a Label;
- **disabling the target:** it still has its MouseDown, MouseUp and Click, without the focus. **Hiding** it changes nothing. A Label alone
  loses its Click either way;
- **hiding or disabling its own control:** its Validate runs again, inside the first. If the handler does that every time, VB6 never gets
  out of it. If it then cancels, a control it hid keeps the focus, and one it disabled loses it to the **first** control in the tab order that
  can take it. (This said the next. On the form that was measured, the first and the next were the same control. "Where the focus goes when its control is
  disabled, hidden or unloaded" on [setfocus](setfocus.md) tells them apart.)

**The keys themselves:** `Text1` has a KeyDown for Alt, 18, and for Shift, 16, and none for the letter of an access key, for Tab, or for F5 as a
menu's shortcut. For Ctrl+Q as a shortcut, "When a menu's Click is raised" has a KeyDown in both the form and `Text1`. Why F5 is different isn't
measured.

**`ValidateControls`** asks the same control. It returns normally when that allows, and raises 380, "Invalid property value", when it cancels.

**Hiding or disabling the control with the focus** raises its Validate too. `Enabled = False` ignores Cancel and the focus moves on.
`Visible = False` hides the control either way, and a Cancel leaves the focus with it.

**A UserControl** is one control to its form, and has a scope of its own inside. Leaving it asks the control inside it first, then the
UserControl. Moving about inside it asks only the inner one, and a cancel there stops a move out to the form as well. The form's
`ValidateControls` asks the UserControl and not what's inside.

### Every way out of Text1

| Action | Cancel left False | Cancel set True |
|---|---|---|
| Tab | Text1 Validate (active Text1); Text1 LostFocus (active TextV); TextV GotFocus (active TextV) | Text1 Validate (active Text1) |
| Shift+Tab | Text1 KeyDown 16; Text1 Validate (active Text1); Text1 LostFocus (active Drive1); Drive1 GotFocus (active Drive1) | Text1 KeyDown 16; Text1 Validate (active Text1) |
| click TextV | Text1 Validate (active Text1); TextV MouseDown (active TextV); Text1 LostFocus (active TextV); TextV GotFocus (active TextV); TextV MouseUp | Text1 Validate (active Text1) |
| click TextN (CausesValidation False) | TextN MouseDown (active TextN); Text1 LostFocus (active TextN); TextN GotFocus (active TextN); TextN MouseUp | the same |
| click CmdV | Text1 Validate (active Text1); CmdV MouseDown (active CmdV); Text1 LostFocus (active CmdV); CmdV GotFocus (active CmdV); CmdV Click; CmdV MouseUp | Text1 Validate (active Text1) |
| click CmdN (CausesValidation False) | CmdN MouseDown (active CmdN); Text1 LostFocus (active CmdN); CmdN GotFocus (active CmdN); CmdN Click; CmdN MouseUp | the same |
| click Check1 | Text1 Validate (active Text1); Check1 MouseDown (active Check1); Text1 LostFocus (active Check1); Check1 GotFocus (active Check1); Check1 Click; Check1 MouseUp | Text1 Validate (active Text1) |
| click Option1 | Text1 Validate (active Text1); Option1 MouseDown (active Option1); Text1 LostFocus (active Option1); Option1 GotFocus (active Option1); Option1 Click; Option1 MouseUp | Text1 Validate (active Text1) |
| click List1 | Text1 Validate (active Text1); List1 MouseDown (active List1); Text1 LostFocus (active List1); List1 GotFocus (active List1); List1 Click; List1 MouseUp | Text1 Validate (active Text1) |
| click LabelP | Text1 Validate (active Text1); LabelP MouseDown (active Text1); LabelP MouseUp; LabelP Click | Text1 Validate (active Text1) |
| click the form | Form Click | the same |
| TextV.SetFocus | err 0; Text1 LostFocus (active TextV); TextV GotFocus (active TextV) | the same |
| TextN.SetFocus | err 0; Text1 LostFocus (active TextN); TextN GotFocus (active TextN) | the same |
| CmdN.SetFocus | err 0; Text1 LostFocus (active CmdN); CmdN GotFocus (active CmdN) | the same |
| Text1.SetFocus | err 0 | the same |
| Alt+L, a Label's access key | Text1 KeyDown 18; Text1 Validate (active Text1); Text1 LostFocus (active TextA); TextA GotFocus (active TextA) | Text1 KeyDown 18; Text1 Validate (active Text1) |
| Alt+V, a CommandButton's access key | Text1 KeyDown 18; Text1 Validate (active Text1); CmdV Click; Text1 LostFocus (active CmdV); CmdV GotFocus (active CmdV) | Text1 KeyDown 18; Text1 Validate (active Text1) |
| Enter, with a Default button | CmdDefault Click | the same |
| Esc, with a Cancel button | CmdCancel Click | the same |
| F5, a menu's shortcut | mnuKey Click | the same |
| ValidateControls | Text1 Validate (active Text1); err 0 | Text1 Validate (active Text1); err 380 Invalid property value |
| ValidateControls from the form | Text1 Validate (active Text1); err 0 | Text1 Validate (active Text1); err 380 Invalid property value |
| Text1.Enabled = False | Text1 Validate (active Text1); err 0; Text1 LostFocus (active TextV); TextV GotFocus (active TextV) | the same |
| Text1.Visible = False | Text1 Validate (active Text1); err 0; Text1 LostFocus (active TextV); TextV GotFocus (active TextV) | Text1 Validate (active Text1); err 0 |
| Form2.Show | Text1 LostFocus (active Text1); Form2.Text9 GotFocus; Form2 shown; Text1 GotFocus (active Text1) | the same |
| by way of CmdN: click CmdN, then TextV: CmdN | CmdN MouseDown (active CmdN); Text1 LostFocus (active CmdN); CmdN GotFocus (active CmdN); CmdN Click; CmdN MouseUp | the same |
| by way of CmdN: click CmdN, then TextV: then TextV | Text1 Validate (active CmdN); TextV MouseDown (active TextV); CmdN LostFocus (active TextV); TextV GotFocus (active TextV); TextV MouseUp | Text1 Validate (active CmdN); CmdN LostFocus (active Text1); Text1 GotFocus (active Text1) |
| by way of CmdN: click CmdN, then Text1 again: CmdN | CmdN MouseDown (active CmdN); Text1 LostFocus (active CmdN); CmdN GotFocus (active CmdN); CmdN Click; CmdN MouseUp | the same |
| by way of CmdN: click CmdN, then Text1 again: then Text1 | Text1 MouseDown (active Text1); CmdN LostFocus (active Text1); Text1 GotFocus (active Text1); Text1 MouseUp | the same |
| by way of TextN: Tab from TextN: TextN | TextN MouseDown (active TextN); Text1 LostFocus (active TextN); TextN GotFocus (active TextN); TextN MouseUp | the same |
| by way of TextN: Tab from TextN: then Tab | Text1 Validate (active TextN); TextN LostFocus (active CmdV); CmdV GotFocus (active CmdV) | Text1 Validate (active TextN); TextN LostFocus (active Text1); Text1 GotFocus (active Text1) |
| Unload Form1 |  | Form QueryUnload; err 0 |

Tab, step after step, with nothing cancelled, and then `Text1` with `CausesValidation` set to False once it has the focus:

| Action | VB6 |
|---|---|
| Tab 1, Cancel False | Text1 Validate (active Text1); Text1 LostFocus (active TextV); TextV GotFocus (active TextV) |
| Tab 2, Cancel False | TextV LostFocus (active TextN); TextN GotFocus (active TextN) |
| Tab 3, Cancel False | TextV Validate (active TextN); TextN LostFocus (active CmdV); CmdV GotFocus (active CmdV) |
| Tab 4, Cancel False | CmdV LostFocus (active CmdN); CmdN GotFocus (active CmdN) |
| Tab 5, Cancel False | CmdN LostFocus (active CmdDefault); CmdDefault GotFocus (active CmdDefault) |
| Tab 6, Cancel False | CmdDefault LostFocus (active CmdCancel); CmdCancel GotFocus (active CmdCancel) |
| Tab 7, Cancel False | CmdCancel LostFocus (active TextA); TextA GotFocus (active TextA) |
| Tab 8, Cancel False | TextA Validate (active TextA); TextA LostFocus (active Check1); Check1 GotFocus (active Check1) |
| Tab 9, Cancel False | Check1 Validate (active Check1); Check1 LostFocus (active Option1); Option1 GotFocus (active Option1) |
| Tab 10, Cancel False | Option1 Validate (active Option1); Option1 LostFocus (active List1); List1 GotFocus (active List1) |
| Tab 11, Cancel False | List1 Validate (active List1); List1 LostFocus (active Combo1); Combo1 GotFocus (active Combo1) |
| Tab 12, Cancel False | Combo1 Validate (active Combo1); Combo1 LostFocus (active HScroll1); HScroll1 GotFocus (active HScroll1) |
| Tab 13, Cancel False | HScroll1 Validate (active HScroll1); HScroll1 LostFocus (active Picture1); Picture1 GotFocus (active Picture1) |
| Tab 14, Cancel False | Picture1 Validate (active Picture1); Picture1 LostFocus (active Drive1); Drive1 GotFocus (active Drive1) |
| Tab 15, Cancel False | Drive1 Validate (active Drive1); Drive1 LostFocus (active Text1); Text1 GotFocus (active Text1) |
| Tab 16, Cancel False | Text1 Validate (active Text1); Text1 LostFocus (active TextV); TextV GotFocus (active TextV) |
| Tab 17, Cancel False | TextV LostFocus (active TextN); TextN GotFocus (active TextN) |
| from Text1 with CausesValidation False, click TextV | Text1 Validate (active Text1); TextV MouseDown (active TextV); Text1 LostFocus (active TextV); TextV GotFocus (active TextV); TextV MouseUp |

### What a click can land on

`Shape1` is filled. `TextF` is in `Frame1` and `TextP` in `Picture1`. `m1` is a UserControl holding two TextBoxes and a button, and `e1` an
empty one; their own events are logged under their class names.

| Action | Cancel left False | Cancel set True |
|---|---|---|
| the first Tab, with no SetFocus before it | Text1 Validate (active Text1); Text1 LostFocus (active TextV); TextV GotFocus (active TextV) |  |
| click Frame1 | Text1 Validate (active Text1); Frame1 MouseDown 1 (active Text1); Frame1 MouseUp; Frame1 Click | Text1 Validate (active Text1) |
| click TextF in Frame1 | Text1 Validate (active Text1); Text1 LostFocus (active TextF); TextF GotFocus (active TextF) | Text1 Validate (active Text1) |
| click Picture1 | Text1 Validate (active Text1); Picture1 MouseDown 1 (active Picture1); Text1 LostFocus (active Picture1); Picture1 GotFocus (active Picture1); Picture1 MouseUp; Picture1 Click | Text1 Validate (active Text1) |
| click TextP in Picture1 | Text1 Validate (active Text1); Text1 LostFocus (active TextP); TextP GotFocus (active TextP) | Text1 Validate (active Text1) |
| click Image1 | Text1 Validate (active Text1); Image1 MouseDown 1 (active Text1); Image1 MouseUp; Image1 Click | Text1 Validate (active Text1) |
| click Shape1 | Form MouseDown 1 0 5700 1005; Form MouseUp 1 0 5700 1005; Form Click | the same |
| click TextOff, disabled | Form MouseDown 1 0 3000 300; Form MouseUp 1 0 3000 300; Form Click | the same |
| click CmdOff, disabled | Form MouseDown 1 0 5700 300; Form MouseUp 1 0 5700 300; Form Click | the same |
| click LabelOff, disabled | Form MouseDown 1 0 7005 900; Form MouseUp 1 0 7005 900; Form Click | the same |
| click HScroll1's right arrow | Text1 Validate (active Text1); HScroll1 Change; Text1 LostFocus (active HScroll1); HScroll1 GotFocus (active HScroll1) | Text1 Validate (active Text1) |
| click Combo1's edit box | Text1 Validate (active Text1); Text1 LostFocus (active Combo1); Combo1 GotFocus (active Combo1) | Text1 Validate (active Text1) |
| click m1's TextA | Text1 Validate (active Text1); UCm EnterFocus; Text1 LostFocus (active m1); m1 GotFocus (active m1); UCm.TextA GotFocus | Text1 Validate (active Text1) |
| click m1's own area | Text1 Validate (active Text1); UCm EnterFocus; Text1 LostFocus (active m1); m1 GotFocus (active m1); UCm.TextA GotFocus; UCm Click | Text1 Validate (active Text1) |
| click e1 | Text1 Validate (active Text1); UCe EnterFocus; Text1 LostFocus (active e1); e1 GotFocus (active e1); UCe GotFocus; UCe Click | Text1 Validate (active Text1) |
| right click LabelP | Text1 Validate (active Text1); LabelP MouseDown 2 (active Text1); LabelP MouseUp; LabelP Click | Text1 Validate (active Text1) |
| right click CmdV | Text1 Validate (active Text1); CmdV MouseDown 2 (active Text1); CmdV MouseUp | Text1 Validate (active Text1) |
| right click Frame1 | Text1 Validate (active Text1); Frame1 MouseDown 2 (active Text1); Frame1 MouseUp; Frame1 Click | Text1 Validate (active Text1) |
| click LabelP, then TextV: LabelP | Text1 Validate (active Text1); LabelP MouseDown 1 (active Text1); LabelP MouseUp; LabelP Click | Text1 Validate (active Text1) |
| click LabelP, then TextV: then TextV | Text1 Validate (active Text1); TextV MouseDown 1 (active TextV); Text1 LostFocus (active TextV); TextV GotFocus (active TextV); TextV MouseUp; TextV Click | Text1 Validate (active Text1) |
| ValidateControls with the focus in CmdN: CmdN | Text1 LostFocus (active CmdN); CmdN GotFocus (active CmdN); CmdN Click | the same |
| ValidateControls with the focus in CmdN: ValidateControls | Text1 Validate (active CmdN); err 0 | Text1 Validate (active CmdN); err 380; CmdN LostFocus (active Text1); Text1 GotFocus (active Text1) |
| Option1, then Right | Option1 Validate (active Option1); Option1 LostFocus (active Option2); Option2 GotFocus (active Option2); Option2 Click | Option1 Validate (active Option1) |
| Text1.Visible = False | Text1 Validate (active Text1); Text1 LostFocus (active TextV); TextV GotFocus (active TextV); Visible reads False, err 0 | Text1 Validate (active Text1); Visible reads False, err 0 |
| Text1.Visible = False: then a key | nothing | the same |
| leave m1's TextA by Tab: once | UCm.TextA Validate; UCm.TextA LostFocus; UCm.TextB GotFocus | the same |
| leave m1's TextA by Tab: twice | UCm.TextB Validate; UCm.TextB LostFocus; UCm.CommandC GotFocus | the same |
| leave m1's TextA by Tab: three times | m1 Validate (active m1); UCe EnterFocus; UCm.CommandC LostFocus; UCm ExitFocus; m1 LostFocus (active e1); e1 GotFocus (active e1); UCe GotFocus | m1 Validate (active m1) |

### The in-box OCX controls

| Action | Cancel left False | Cancel set True |
|---|---|---|
| click Toolbar1's button | Text1 Validate (active Text1); Toolbar1 MouseDown (active Text1); Toolbar1 MouseUp (active Text1); Toolbar1 Click (active Text1); Toolbar1 ButtonClick (active Text1) a | Text1 Validate (active Text1) |
| click Toolbar1 where it has no button | Text1 Validate (active Text1); Toolbar1 MouseDown (active Text1); Toolbar1 MouseUp (active Text1); Toolbar1 Click (active Text1) | Text1 Validate (active Text1) |
| click Toolbar1's button, its CausesValidation False | Text1 Validate (active Text1); Toolbar1 MouseDown (active Text1); Toolbar1 MouseUp (active Text1); Toolbar1 Click (active Text1); Toolbar1 ButtonClick (active Text1) a | Text1 Validate (active Text1) |
| click SSTab1's second tab | Text1 Validate (active Text1); SSTab1 MouseDown (active Text1); SSTab1 MouseUp (active Text1) | Text1 Validate (active Text1) |
| click SSTab1's body | Text1 Validate (active Text1); SSTab1 MouseDown (active Text1); SSTab1 MouseUp (active Text1) | Text1 Validate (active Text1) |
| click ListView1's first item | Text1 Validate (active Text1); ListView1 MouseDown (active ListView1); ListView1 ItemClick (active ListView1) one; Text1 LostFocus (active ListView1); ListView1 GotFocus (active ListView1); ListView1 MouseUp (active ListView1); ListView1 Click (active ListView1) | Text1 Validate (active Text1) |
| click ListView1 below its items | Text1 Validate (active Text1); ListView1 MouseDown (active ListView1); Text1 LostFocus (active ListView1); ListView1 GotFocus (active ListView1); ListView1 MouseUp (active ListView1); ListView1 Click (active ListView1) | Text1 Validate (active Text1) |
| click TreeView1's first node | Text1 Validate (active Text1); TreeView1 MouseDown (active TreeView1); Text1 LostFocus (active TreeView1); TreeView1 GotFocus (active TreeView1); TreeView1 MouseUp (active TreeView1); TreeView1 Click (active TreeView1) | Text1 Validate (active Text1) |
| click TabStrip1's second tab | Text1 Validate (active Text1); TabStrip1 MouseDown (active Text1); TabStrip1 BeforeClick (active TabStrip1); Text1 LostFocus (active TabStrip1); TabStrip1 GotFocus (active TabStrip1); TabStrip1 MouseUp (active TabStrip1); TabStrip1 Click (active TabStrip1) | Text1 Validate (active Text1) |
| click Slider1's channel | Text1 Validate (active Text1); Slider1 MouseDown (active Text1); Text1 LostFocus (active Slider1); Slider1 GotFocus (active Slider1); Slider1 MouseUp (active Slider1); Slider1 Click (active Slider1); Slider1 Change (active Slider1) 5 | Text1 Validate (active Text1) |
| click ImageCombo1's edit box | Text1 Validate (active Text1); Text1 LostFocus (active ImageCombo1); ImageCombo1 GotFocus (active ImageCombo1) | Text1 Validate (active Text1) |
| click StatusBar1 | Text1 Validate (active Text1); StatusBar1 MouseDown (active Text1); StatusBar1 PanelClick (active Text1); StatusBar1 MouseUp (active Text1); StatusBar1 Click (active Text1) | Text1 Validate (active Text1) |
| click ProgressBar1 | Text1 Validate (active Text1); ProgressBar1 MouseDown (active Text1); ProgressBar1 MouseUp (active Text1); ProgressBar1 Click (active Text1) | Text1 Validate (active Text1) |

The click meant for `SSTab1`'s second tab landed past its tabs, on its own area. The next section has one that didn't.

| Action | Cancel left False | Cancel set True |
|---|---|---|
| click UpDown1's upper arrow | Text1 Validate (active Text1); UpDown1 MouseDown (active Text1); UpDown1 Change (active Text1); UpDown1 MouseUp (active Text1); UpDown1 UpClick (active Text1) | Text1 Validate (active Text1) |
| click DTPicker1's date | Text1 Validate (active Text1); DTPicker1 MouseDown (active Text1); Text1 LostFocus (active DTPicker1); DTPicker1 GotFocus (active DTPicker1); DTPicker1 MouseUp (active DTPicker1) | Text1 Validate (active Text1) |
| click FlatScrollBar1's right arrow | Text1 Validate (active Text1); FlatScrollBar1 Change (active Text1) | Text1 Validate (active Text1) |
| click MonthView1's day | Text1 Validate (active Text1); MonthView1 MouseDown (active MonthView1); Text1 LostFocus (active MonthView1); MonthView1 GotFocus (active MonthView1); MonthView1 MouseUp (active MonthView1); MonthView1 SelChange (active MonthView1); MonthView1 DateClick (active MonthView1) | Text1 Validate (active Text1) |

| Action | Cancel left False | Cancel set True |
|---|---|---|
| click MSFlexGrid1's cell | Text1 Validate (active Text1); MSFlexGrid1 MouseDown (active MSFlexGrid1); Text1 LostFocus (active MSFlexGrid1); MSFlexGrid1 GotFocus (active MSFlexGrid1); MSFlexGrid1 MouseUp (active MSFlexGrid1); MSFlexGrid1 Click (active MSFlexGrid1) | Text1 Validate (active Text1) |
| click RichTextBox1 | Text1 Validate (active Text1); RichTextBox1 MouseDown (active Text1); Text1 LostFocus (active RichTextBox1); RichTextBox1 GotFocus (active RichTextBox1); RichTextBox1 MouseUp (active RichTextBox1); RichTextBox1 Click (active RichTextBox1); RichTextBox1 SelChange (active RichTextBox1) | Text1 Validate (active Text1) |
| click MaskEdBox1 | Text1 Validate (active Text1); Text1 LostFocus (active MaskEdBox1); MaskEdBox1 GotFocus (active MaskEdBox1) | Text1 Validate (active Text1) |

### Tabs by click and by key, a MonthView's arrow, and a control made with Controls.Add

`Added` was made with `Controls.Add` and held in `Made`, a `WithEvents` variable. In its last rows the check that cancels, or not, is its own.

| Action | Cancel left False | Cancel set True |
|---|---|---|
| click SSTab1's second tab | Text1 Validate (active Text1); SSTab1 MouseDown (active Text1); SSTab1 Click (active SSTab1) tab 1; Text1 LostFocus (active SSTab1); SSTab1 GotFocus (active SSTab1); SSTab1 MouseUp (active SSTab1) | Text1 Validate (active Text1) |
| Alt+W, SSTab1's second tab | Text1 Validate (active Text1); SSTab1 Click (active SSTab1) tab 1; Text1 LostFocus (active SSTab1); SSTab1 GotFocus (active SSTab1) | Text1 Validate (active Text1) |
| click TabStrip1's second tab | Text1 Validate (active Text1); TabStrip1 MouseDown (active Text1); TabStrip1 BeforeClick (active TabStrip1); Text1 LostFocus (active TabStrip1); TabStrip1 GotFocus (active TabStrip1); TabStrip1 MouseUp (active TabStrip1); TabStrip1 Click (active TabStrip1) tab 2 | Text1 Validate (active Text1) |
| Alt+N, TabStrip1's second tab | Text1 Validate (active Text1); Text1 LostFocus (active TabStrip1); TabStrip1 GotFocus (active TabStrip1); TabStrip1 BeforeClick (active TabStrip1); TabStrip1 Click (active TabStrip1) tab 2 | Text1 Validate (active Text1) |
| click MonthView1's left arrow | Text1 Validate (active Text1); MonthView1 MouseDown (active MonthView1); MonthView1 SelChange (active MonthView1) 2026-05-15; Text1 LostFocus (active MonthView1); MonthView1 GotFocus (active MonthView1); MonthView1 MouseUp (active MonthView1) | Text1 Validate (active Text1) |
| click Added, made with Controls.Add | Text1 Validate (active Text1); Text1 LostFocus (active Added); Made GotFocus | Text1 Validate (active Text1) |
| from Added, back to TextV: Added | Text1 Validate (active Text1); Text1 LostFocus (active Added); Made GotFocus | the same |
| from Added, back to TextV: then TextV | Made Validate | the same |

What `Cancel` holds after an assignment, on leaving `TextV`:

| Action | VB6 |
|---|---|
| Cancel = 0.25 | 0.25 gives Boolean True, err 0 |
| Cancel = 5 | 5 gives Boolean True, err 0 |
| Cancel = 5, then Not | 5, then Not gives Boolean False, err 0; Text1 GotFocus (active Text1) |
| Cancel = "0" | "0" gives Boolean False, err 0; Text1 GotFocus (active Text1) |

### An MDI form and its child

`Text1`, `TextV`, `CmdV` and `Label1` are on the child. `picBar` is a PictureBox on the MDI form, holding `cmdBar`, `txtBar` and `lblBar`.

| Action | Cancel left False | Cancel set True |
|---|---|---|
| click CmdV in the child | Text1 Validate (active Text1); CmdV MouseDown (active CmdV); Text1 LostFocus (active CmdV); CmdV GotFocus (active CmdV); CmdV Click (active CmdV); CmdV MouseUp (active CmdV) | Text1 Validate (active Text1) |
| Tab in the child | Text1 Validate (active Text1); Text1 LostFocus (active TextV); TextV GotFocus (active TextV) | Text1 Validate (active Text1) |
| Alt+V in the child | Text1 Validate (active Text1); CmdV Click (active CmdV); Text1 LostFocus (active CmdV); CmdV GotFocus (active CmdV) | Text1 Validate (active Text1) |
| click Label1 in the child | Text1 Validate (active Text1); Label1 MouseDown (active Text1); Label1 Click (active Text1) | Text1 Validate (active Text1) |
| click cmdBar on the MDI form | cmdBar MouseDown; Text1 LostFocus (active Text1); cmdBar GotFocus; cmdBar Click | the same |
| click txtBar on the MDI form | Text1 LostFocus (active Text1); txtBar GotFocus | the same |
| click lblBar on the MDI form | txtBar Validate; lblBar Click | the same |
| click picBar on the MDI form | Text1 LostFocus (active Text1); picBar GotFocus; picBar Click | the same |
| Alt+B, cmdBar's access key | nothing | the same |
| from txtBar, back to the child's TextV: txtBar | Text1 LostFocus (active Text1); txtBar GotFocus | the same |
| from txtBar, back to the child's TextV: then TextV | Text1 Validate (active Text1); txtBar LostFocus; TextV GotFocus (active TextV) | Text1 Validate (active Text1); txtBar LostFocus; Text1 GotFocus (active Text1) |
| Form2.Show, another child | Text1 LostFocus (active Text1); Form Deactivate (active Text1); Form2.Text9 GotFocus; Form Activate (active Text1); Text1 GotFocus (active Text1) | the same |
| Unload MDIForm1 |  | Form1 QueryUnload; err 0 |

### What the new control's own handlers find

The numbers are ListIndex, or SelStart and SelLength. `TextM`'s GotFocus logs them and then selects all eight characters.

| Action | Cancel left False | Cancel set True |
|---|---|---|
| click List1's second item | Text1 Validate (active Text1); List1 MouseDown (active List1) ListIndex 1; Text1 LostFocus (active List1); List1 GotFocus (active List1) ListIndex 1; List1 Click (active List1) ListIndex 1 | Text1 Validate (active Text1) |
| click TextV in its text | Text1 Validate (active Text1); TextV MouseDown (active TextV) sel 4,0; Text1 LostFocus (active TextV); TextV GotFocus (active TextV) sel 4,0; TextV MouseUp (active TextV) sel 4,0; sel TextV 4,0 TextM 0,0 | Text1 Validate (active Text1); sel TextV 4,0 TextM 0,0 |
| click TextM, whose GotFocus selects all | Text1 Validate (active Text1); TextM MouseDown (active TextM) sel 4,0; Text1 LostFocus (active TextM); TextM GotFocus (active TextM) sel 4,0; TextM MouseUp (active TextM) sel 0,8; sel TextV 4,0 TextM 0,8 | Text1 Validate (active Text1); sel TextV 4,0 TextM 0,8 |
| drag in TextM, whose GotFocus selects all | Text1 Validate (active Text1); TextM MouseDown (active TextM) sel 1,0; Text1 LostFocus (active TextM); TextM GotFocus (active TextM) sel 1,0; TextM MouseUp (active TextM) sel 0,7; sel TextV 4,0 TextM 0,7 | Text1 Validate (active Text1); sel TextV 4,0 TextM 0,7 |

### A MsgBox, closing the form, and leaving the program

In the MsgBox rows the box is answered with Enter after 0.9 s. In "press and release" the button is let go within the press, so the box takes
the release. These rows run in one program one after another, and the pointer VB6 left with `TextV` in the first of those three is why
the next two log `TextV`. The table after this one has them apart. "Form1 loaded" after an unload is the probe itself, which reads the form
to log its active control and so loads it again.

| Action | Cancel left False | Cancel set True |
|---|---|---|
| MsgBox inside Validate, click TextV | Text1 Validate (active Text1); box answered (active Text1); TextV MouseDown (active TextV); Text1 LostFocus (active TextV); TextV GotFocus (active TextV); TextV MouseUp | Text1 Validate (active Text1); box answered (active Text1) |
| MsgBox inside Validate, click CmdV | Text1 Validate (active Text1); box answered (active Text1); CmdV MouseDown (active CmdV); Text1 LostFocus (active CmdV); CmdV GotFocus (active CmdV); CmdV Click; CmdV MouseUp | Text1 Validate (active Text1); box answered (active Text1) |
| MsgBox inside Validate, Tab | Text1 Validate (active Text1); box answered (active Text1); Text1 LostFocus (active TextV); TextV GotFocus (active TextV) | Text1 Validate (active Text1); box answered (active Text1) |
| MsgBox inside Validate, TextV.SetFocus | err 0; Text1 LostFocus (active TextV); TextV GotFocus (active TextV) | the same |
| MsgBox inside Validate, press and release TextV before answering | Text1 Validate (active Text1); box answered (active Text1); TextV MouseDown (active TextV); Text1 LostFocus (active TextV); TextV GotFocus (active TextV) | Text1 Validate (active Text1); box answered (active Text1) |
| MsgBox inside Validate, press and release CmdV before answering | Text1 Validate (active Text1); box answered (active Text1); TextV MouseDown (active TextV); Text1 LostFocus (active TextV); TextV GotFocus (active TextV) | Text1 Validate (active Text1); box answered (active Text1) |
| MsgBox inside Validate, press and release LabelP before answering | Text1 Validate (active Text1); box answered (active Text1); TextV MouseDown (active TextV); Text1 LostFocus (active TextV); TextV GotFocus (active TextV) | Text1 Validate (active Text1); box answered (active Text1) |
| Enter, CmdDefault.CausesValidation False | CmdDefault Click | the same |
| Esc, CmdCancel.CausesValidation False | CmdCancel Click | the same |
| another program's window and back | away, foreground is ours False | the same |
| the close box |  | Form QueryUnload; Form Unload; no form |
| Alt+F4 |  | Text1 KeyDown 18; Text1 KeyDown 115; Form QueryUnload; Form Unload; no form |
| F5, whose menu Click unloads the form |  | mnuKey Click; Form QueryUnload; Form Unload; Form1 loaded; Form QueryUnload; Form Unload |
| click CmdN, whose Click unloads the form |  | CmdN MouseDown (active CmdN); Text1 LostFocus (active CmdN); CmdN GotFocus (active CmdN); CmdN Click; Form QueryUnload; Form Unload; Form1 loaded; Form QueryUnload; Form Unload |
| click CmdV, whose Click unloads the form |  | Text1 Validate (active Text1); Form1 loaded; Form QueryUnload; Form Unload |
| Unload Form1 from a module |  | Form QueryUnload; Form Unload; err 0, no form |

### A Validate that acts itself

In the box rows the button is let go before the box is answered. For `m1`, the TextBox inside it cancels.

| Action | Cancel left False | Cancel set True |
|---|---|---|
| box, released first, TextV | Text1 Validate (active Text1); box done, err 0 (active Text1); TextV MouseDown (active TextV); Text1 LostFocus (active TextV); TextV GotFocus (active TextV) | Text1 Validate (active Text1); box done, err 0 (active Text1) |
| box, released first, CmdV | Text1 Validate (active Text1); box done, err 0 (active Text1); CmdV MouseDown (active CmdV); Text1 LostFocus (active CmdV); CmdV GotFocus (active CmdV) | Text1 Validate (active Text1); box done, err 0 (active Text1) |
| box, released first, Check1 | Text1 Validate (active Text1); box done, err 0 (active Text1); Check1 MouseDown (active Check1); Text1 LostFocus (active Check1); Check1 GotFocus (active Check1) | Text1 Validate (active Text1); box done, err 0 (active Text1) |
| box, released first, List1 | Text1 Validate (active Text1); box done, err 0 (active Text1); List1 MouseDown (active List1); Text1 LostFocus (active List1); List1 GotFocus (active List1) | Text1 Validate (active Text1); box done, err 0 (active Text1) |
| box, released first, LabelP | Text1 Validate (active Text1); box done, err 0 (active Text1); LabelP MouseDown (active Text1) | Text1 Validate (active Text1); box done, err 0 (active Text1) |
| box, released first, Picture1 | Text1 Validate (active Text1); box done, err 0 (active Text1); Picture1 MouseDown (active Picture1); Text1 LostFocus (active Picture1); Picture1 GotFocus (active Picture1) | Text1 Validate (active Text1); box done, err 0 (active Text1) |
| focus, click TextV | Text1 Validate (active Text1); focus done, err 0 (active TextZ); TextV MouseDown (active TextV); Text1 LostFocus (active TextV); TextZ GotFocus (active TextV); TextZ LostFocus (active TextV); TextV GotFocus (active TextV); TextV MouseUp; TextV Click | Text1 Validate (active Text1); focus done, err 0 (active TextZ); Text1 LostFocus (active Text1); TextZ GotFocus (active Text1); TextZ LostFocus (active Text1); Text1 GotFocus (active Text1) |
| focus, click CmdV | Text1 Validate (active Text1); focus done, err 0 (active TextZ); CmdV MouseDown (active CmdV); Text1 LostFocus (active CmdV); TextZ GotFocus (active CmdV); TextZ LostFocus (active CmdV); CmdV GotFocus (active CmdV); CmdV Click; CmdV MouseUp | Text1 Validate (active Text1); focus done, err 0 (active TextZ); Text1 LostFocus (active Text1); TextZ GotFocus (active Text1); TextZ LostFocus (active Text1); Text1 GotFocus (active Text1) |
| focus, click LabelP | Text1 Validate (active Text1); focus done, err 0 (active TextZ); LabelP MouseDown (active TextZ); Text1 LostFocus (active TextZ); TextZ GotFocus (active TextZ); LabelP MouseUp; LabelP Click | Text1 Validate (active Text1); focus done, err 0 (active TextZ); Text1 LostFocus (active Text1); TextZ GotFocus (active Text1); TextZ LostFocus (active Text1); Text1 GotFocus (active Text1) |
| focus, Tab to TextV | Text1 Validate (active Text1); focus done, err 0 (active TextZ); Text1 LostFocus (active TextV); TextZ GotFocus (active TextV); TextZ LostFocus (active TextV); TextV GotFocus (active TextV) | Text1 Validate (active Text1); focus done, err 0 (active TextZ); Text1 LostFocus (active Text1); TextZ GotFocus (active Text1); TextZ LostFocus (active Text1); Text1 GotFocus (active Text1) |
| focus, Alt+V | Text1 Validate (active Text1); focus done, err 0 (active TextZ); CmdV Click; Text1 LostFocus (active CmdV); TextZ GotFocus (active CmdV); TextZ LostFocus (active CmdV); CmdV GotFocus (active CmdV) | Text1 Validate (active Text1); focus done, err 0 (active TextZ); Text1 LostFocus (active Text1); TextZ GotFocus (active Text1); TextZ LostFocus (active Text1); Text1 GotFocus (active Text1) |
| focusN, click TextV | Text1 Validate (active Text1); focusN done, err 0 (active TextN); TextV MouseDown (active TextV); Text1 LostFocus (active TextV); TextN GotFocus (active TextV); TextN LostFocus (active TextV); TextV GotFocus (active TextV); TextV MouseUp; TextV Click |  |
| focusN, click CmdV | Text1 Validate (active Text1); focusN done, err 0 (active TextN); CmdV MouseDown (active CmdV); Text1 LostFocus (active CmdV); TextN GotFocus (active CmdV); TextN LostFocus (active CmdV); CmdV GotFocus (active CmdV); CmdV Click; CmdV MouseUp |  |
| focusN, click LabelP | Text1 Validate (active Text1); focusN done, err 0 (active TextN); LabelP MouseDown (active TextN); Text1 LostFocus (active TextN); TextN GotFocus (active TextN); LabelP MouseUp; LabelP Click |  |
| focusN, Tab to TextV | Text1 Validate (active Text1); focusN done, err 0 (active TextN); Text1 LostFocus (active TextV); TextN GotFocus (active TextV); TextN LostFocus (active TextV); TextV GotFocus (active TextV) |  |
| focusN, Alt+V | Text1 Validate (active Text1); focusN done, err 0 (active TextN); CmdV Click; Text1 LostFocus (active CmdV); TextN GotFocus (active CmdV); TextN LostFocus (active CmdV); CmdV GotFocus (active CmdV) |  |
| disable, click TextV | Text1 Validate (active Text1); disable done, err 0 (active Text1); TextV MouseDown (active Text1); TextV MouseUp; TextV Click |  |
| disable, click CmdV | Text1 Validate (active Text1); disable done, err 0 (active Text1); CmdV MouseDown (active Text1); CmdV Click; CmdV MouseUp |  |
| disable, click LabelP | Text1 Validate (active Text1); disable done, err 0 (active Text1); LabelP MouseDown (active Text1); LabelP MouseUp |  |
| disable, Tab to TextV | Text1 Validate (active Text1); disable done, err 0 (active Text1) |  |
| disable, Alt+V | Text1 Validate (active Text1); disable done, err 0 (active Text1); CmdV Click |  |
| hide, click TextV | Text1 Validate (active Text1); hide done, err 0 (active Text1); TextV MouseDown (active TextV); Text1 LostFocus (active TextV); TextV GotFocus (active TextV); TextV MouseUp; TextV Click |  |
| hide, click CmdV | Text1 Validate (active Text1); hide done, err 0 (active Text1); CmdV MouseDown (active CmdV); Text1 LostFocus (active CmdV); CmdV GotFocus (active CmdV); CmdV Click; CmdV MouseUp |  |
| hide, click LabelP | Text1 Validate (active Text1); hide done, err 0 (active Text1); LabelP MouseDown (active Text1); LabelP MouseUp |  |
| hide, Tab to TextV | Text1 Validate (active Text1); hide done, err 0 (active Text1); Text1 LostFocus (active TextV); TextV GotFocus (active TextV) |  |
| hide, Alt+V | Text1 Validate (active Text1); hide done, err 0 (active Text1); CmdV Click; Text1 LostFocus (active CmdV); CmdV GotFocus (active CmdV) |  |
| self off, click TextV | Text1 Validate (active Text1); Text1 Validate (active Text1); self off done, err 0 (active TextV); TextV MouseDown (active TextV); Text1 LostFocus (active TextV); TextV GotFocus (active TextV); TextV MouseUp; TextV Click |  |
| self off, click CmdV | Text1 Validate (active Text1); Text1 Validate (active Text1); self off done, err 0 (active TextV); CmdV MouseDown (active CmdV); Text1 LostFocus (active CmdV); TextV GotFocus (active CmdV); TextV LostFocus (active CmdV); CmdV GotFocus (active CmdV); CmdV Click; CmdV MouseUp |  |
| self off, click LabelP | Text1 Validate (active Text1); Text1 Validate (active Text1); self off done, err 0 (active TextV); LabelP MouseDown (active TextV); Text1 LostFocus (active TextV); TextV GotFocus (active TextV); LabelP MouseUp; LabelP Click |  |
| self off, Tab to TextV | Text1 Validate (active Text1); Text1 Validate (active Text1); self off done, err 0 (active TextV); Text1 LostFocus (active TextV); TextV GotFocus (active TextV) |  |
| self off, Alt+V | Text1 Validate (active Text1); Text1 Validate (active Text1); self off done, err 0 (active TextV); CmdV Click; Text1 LostFocus (active CmdV); TextV GotFocus (active CmdV); TextV LostFocus (active CmdV); CmdV GotFocus (active CmdV) |  |
| m1's TextA cancels: Tab | UCm.TextA Validate |  |
| m1's TextA cancels: Shift+Tab, out of it | UCm.TextA Validate |  |
| m1's TextA cancels: click its TextB | UCm.TextA Validate |  |
| m1's TextA cancels: click its CommandC | UCm.TextA Validate |  |
| m1's TextA cancels: click its own area | UCm Click |  |
| m1's TextA cancels: click TextV | UCm.TextA Validate |  |
| m1's TextA cancels: click LabelP | UCm.TextA Validate |  |
| m1's TextA cancels: Form1.ValidateControls | m1 Validate (active m1); err 0 |  |
| m1's TextA cancels: Form1.Text1.SetFocus | nothing |  |

What a click on the bare form then gave, at a point where there is no control:

| Let go over the box, then a click on the form | VB6 |
|---|---|
| TextV | TextV MouseDown (active TextV); TextV MouseUp; TextV Click |
| CmdV | CmdV MouseDown (active CmdV); CmdV MouseUp |
| Check1 | Check1 Validate (active Check1); Check1 MouseDown (active Check1); Check1 MouseUp |
| List1 | List1 MouseDown (active List1); List1 MouseUp |
| LabelP | Form MouseDown 1 0 8400 4200; Form MouseUp 1 0 8400 4200; Form Click |
| Picture1 | Form MouseDown 1 0 8400 4200; Form MouseUp 1 0 8400 4200; Form Click |

`Text1` was still disabled for the `m1` rows, which is why `Text1.SetFocus` did nothing there.

`Text1`'s Validate hides or disables `Text1`, once:

| Action | Cancel left False | Cancel set True |
|---|---|---|
| click TextV, Validate does hide | Text1 Validate (active Text1); Text1 Validate (active Text1); hidden (active TextV); TextV MouseDown (active TextV) sel 1,0; Text1 LostFocus (active TextV); TextV GotFocus (active TextV) sel 1,0; TextV MouseUp (active TextV) sel 1,0 | Text1 Validate (active Text1); Text1 Validate (active Text1); hidden (active Text1) |
| click CmdV, Validate does hide | Text1 Validate (active Text1); Text1 Validate (active Text1); hidden (active TextV); CmdV MouseDown (active CmdV); Text1 LostFocus (active CmdV); TextV GotFocus (active CmdV) sel 1,0; CmdV GotFocus (active CmdV); CmdV Click (active CmdV) | Text1 Validate (active Text1); Text1 Validate (active Text1); hidden (active Text1) |
| click Label1, Validate does hide | Text1 Validate (active Text1); Text1 Validate (active Text1); hidden (active TextV); Label1 MouseDown (active TextV); Text1 LostFocus (active TextV); TextV GotFocus (active TextV) sel 1,0; Label1 Click (active TextV) | Text1 Validate (active Text1); Text1 Validate (active Text1); hidden (active Text1) |
| Tab, Validate does hide | Text1 Validate (active Text1); Text1 Validate (active Text1); hidden (active TextV); Text1 LostFocus (active TextV); TextV GotFocus (active TextV) sel 1,0 | Text1 Validate (active Text1); Text1 Validate (active Text1); hidden (active Text1) |
| click TextV, Validate does off | Text1 Validate (active Text1); Text1 Validate (active Text1); disabled (active TextV); TextV MouseDown (active TextV) sel 1,0; Text1 LostFocus (active TextV); TextV GotFocus (active TextV) sel 1,0; TextV MouseUp (active TextV) sel 1,0 | Text1 Validate (active Text1); Text1 Validate (active Text1); disabled (active TextV); Text1 LostFocus (active TextV); TextV GotFocus (active TextV) sel 1,0 |
| click CmdV, Validate does off | Text1 Validate (active Text1); Text1 Validate (active Text1); disabled (active TextV); CmdV MouseDown (active CmdV); Text1 LostFocus (active CmdV); TextV GotFocus (active CmdV) sel 1,0; CmdV GotFocus (active CmdV); CmdV Click (active CmdV) | Text1 Validate (active Text1); Text1 Validate (active Text1); disabled (active TextV); Text1 LostFocus (active TextV); TextV GotFocus (active TextV) sel 1,0 |
| click Label1, Validate does off | Text1 Validate (active Text1); Text1 Validate (active Text1); disabled (active TextV); Label1 MouseDown (active TextV); Text1 LostFocus (active TextV); TextV GotFocus (active TextV) sel 1,0; Label1 Click (active TextV) | Text1 Validate (active Text1); Text1 Validate (active Text1); disabled (active TextV); Text1 LostFocus (active TextV); TextV GotFocus (active TextV) sel 1,0 |
| Tab, Validate does off | Text1 Validate (active Text1); Text1 Validate (active Text1); disabled (active TextV); Text1 LostFocus (active TextV); TextV GotFocus (active TextV) sel 1,0 | the same |

### Access keys, a drag, a modal form and Unload

| Action | Cancel left False | Cancel set True |
|---|---|---|
| Alt+C, a CheckBox's | Text1 Validate (active Text1); Check1 Click; Text1 LostFocus (active Check1); Check1 GotFocus (active Check1) | Text1 Validate (active Text1) |
| Alt+O, an OptionButton's | Text1 Validate (active Text1); Text1 LostFocus (active Option1); Option1 GotFocus (active Option1); Option1 Click | Text1 Validate (active Text1) |
| Alt+P, the second OptionButton's | Text1 Validate (active Text1); Text1 LostFocus (active Option2); Option2 GotFocus (active Option2); Option2 Click | Text1 Validate (active Text1) |
| Alt+N, a CommandButton's with CausesValidation False | CmdNo Click; Text1 LostFocus (active CmdNo); CmdNo GotFocus (active CmdNo) | the same |
| Alt+F, a Frame's | Text1 Validate (active Text1); Text1 LostFocus (active TextF); TextF GotFocus (active TextF) | Text1 Validate (active Text1) |
| drag from TextV | Text1 Validate (active Text1); TextV MouseDown (active TextV); Text1 LostFocus (active TextV); TextV GotFocus (active TextV); TextV MouseMove 1; TextV MouseUp; TextV Click | Text1 Validate (active Text1); TextV MouseMove 1 |
| drag from CmdV to the form | Text1 Validate (active Text1); CmdV MouseDown (active CmdV); Text1 LostFocus (active CmdV); CmdV GotFocus (active CmdV); CmdV MouseMove 1; CmdV MouseUp | Text1 Validate (active Text1) |
| a modal form, click TextV | Text1 Validate (active Text1); Text1 LostFocus (active Text1); Form2.Text9 GotFocus; Form2 closes; modal done, err 0 (active Text1); TextV MouseDown (active TextV); Text1 GotFocus (active TextV); Text1 LostFocus (active TextV); TextV GotFocus (active TextV); TextV MouseMove 1; TextV MouseUp; TextV Click | Text1 Validate (active Text1); Text1 LostFocus (active Text1); Form2.Text9 GotFocus; Form2 closes; modal done, err 0 (active Text1); Text1 GotFocus (active Text1); TextV MouseMove 1 |
| a modal form, released first, CmdV | Text1 Validate (active Text1); Text1 LostFocus (active Text1); Form2.Text9 GotFocus; Form2 closes; modal done, err 0 (active Text1); CmdV MouseDown (active CmdV); Text1 GotFocus (active CmdV); Text1 LostFocus (active CmdV); CmdV GotFocus (active CmdV) | Text1 Validate (active Text1); Text1 LostFocus (active Text1); Form2.Text9 GotFocus; Form2 closes; modal done, err 0 (active Text1); Text1 GotFocus (active Text1) |
| a modal form, Tab | Text1 Validate (active Text1); Text1 LostFocus (active Text1); Form2.Text9 GotFocus; Form2 closes; modal done, err 0 (active Text1); Text1 GotFocus (active TextV); Text1 LostFocus (active TextV); TextV GotFocus (active TextV) | Text1 Validate (active Text1); Text1 LostFocus (active Text1); Form2.Text9 GotFocus; Form2 closes; modal done, err 0 (active Text1); Text1 GotFocus (active Text1) |
| unload, Tab | Text1 Validate (active Text1); unload done, err 365 (active Text1); Text1 LostFocus (active TextV); TextV GotFocus (active TextV); Form1 loaded | Text1 Validate (active Text1); unload done, err 365 (active Text1); Form1 loaded |
| unload, click CmdV | Text1 Validate (active Text1); unload done, err 365 (active Text1); CmdV MouseDown (active CmdV); Text1 LostFocus (active CmdV); CmdV GotFocus (active CmdV); CmdV Click; CmdV MouseUp; Form1 loaded | Text1 Validate (active Text1); unload done, err 365 (active Text1); Form1 loaded |
| unload, Alt+V | Text1 Validate (active Text1); unload done, err 365 (active Text1); CmdV Click; Text1 LostFocus (active CmdV); CmdV GotFocus (active CmdV); Form1 loaded | Text1 Validate (active Text1); unload done, err 365 (active Text1); Form1 loaded |
| ValidateControls, whose Validate unloads | Text1 Validate (active Text1); unload done, err 365 (active Text1); err 0, Form1 loaded; Form1 loaded |  |
| End inside Validate, click CmdV | Text1 Validate (active Text1) |  |

`End` inside `Validate` ended the program at once.

### An access key whose Click moves the focus on

Each step starts with the focus in `TextV` or in the combo, presses Alt and the letter, and logs `ActiveControl` in the Click, before and after its `SetFocus`.
The combo gave the same events, with its own name in `TextV`'s place.

| Alt and the letter of | its Click does | Events |
|---|---|---|
| CmdV | nothing | CmdV Click (active CmdV); TextV LostFocus; CmdV GotFocus |
| CmdV | `TextV.SetFocus` | CmdV Click (active CmdV); now active TextV; TextV LostFocus; CmdV GotFocus; CmdV LostFocus; TextV GotFocus |
| CmdV | `Text1.SetFocus` | CmdV Click (active CmdV); now active Text1; TextV LostFocus; CmdV GotFocus; CmdV LostFocus; Text1 GotFocus |
| Check1 | nothing | Check1 Click (active Check1); TextV LostFocus; Check1 GotFocus |
| Check1 | `TextV.SetFocus` | Check1 Click (active Check1); now active TextV; TextV LostFocus; Check1 GotFocus; Check1 LostFocus; TextV GotFocus |
| Check1 | `Text1.SetFocus` | Check1 Click (active Check1); now active Text1; TextV LostFocus; Check1 GotFocus; Check1 LostFocus; Text1 GotFocus |
| Option1 | nothing | TextV LostFocus; Option1 GotFocus; Option1 Click (active Option1) |
| Option1 | `TextV.SetFocus` | TextV LostFocus; Option1 GotFocus; Option1 Click (active Option1); now active TextV; Option1 LostFocus; TextV GotFocus |
| Option1 | `Text1.SetFocus` | TextV LostFocus; Option1 GotFocus; Option1 Click (active Option1); now active Text1; Option1 LostFocus; Text1 GotFocus |

With `Index` 0 saved with `CausesValidation` True, code set it to False and loaded element 1, which **read False**. Set back to True, the next one loaded read True. So a loaded
element has what the first has at that moment.

### Each control, clicked with each button

| Action | VB6 |
|---|---|
| TextBox, left click | Text2 Validate; Text1 MouseDown 1 0 165 165; Form.Text2 LostFocus; Text1 GotFocus; Text1 MouseUp 1 0 165 165; Text1 Click |
| TextBox, middle click | Text2 Validate; Text1 MouseDown 4 0 165 165; Text1 MouseUp 4 0 165 165; Text1 Click |
| CommandButton, left click | Text2 Validate; Command1 MouseDown 1 0 195 195; Form.Text2 LostFocus; Command1 GotFocus; Command1 Click; Command1 MouseUp 1 0 195 195 |
| CommandButton, right click | Text2 Validate; Command1 MouseDown 2 0 195 195; Command1 MouseUp 2 0 195 195 |
| CommandButton, middle click | Text2 Validate; Command1 MouseDown 4 0 195 195; Command1 MouseUp 4 0 195 195 |
| CheckBox, left click | Text2 Validate; Check1 MouseDown 1 0 195 195; Form.Text2 LostFocus; Check1 GotFocus; Check1 Click; Check1 MouseUp 1 0 195 195 |
| CheckBox, right click | Text2 Validate; Check1 MouseDown 2 0 195 195; Check1 MouseUp 2 0 195 195 |
| CheckBox, middle click | Text2 Validate; Check1 MouseDown 4 0 195 195; Check1 MouseUp 4 0 195 195 |
| OptionButton, left click | Text2 Validate; Option1 MouseDown 1 0 195 195; Form.Text2 LostFocus; Option1 GotFocus; Option1 Click; Option1 MouseUp 1 0 195 195 |
| OptionButton, right click | Text2 Validate; Option1 MouseDown 2 0 195 195; Option1 MouseUp 2 0 195 195 |
| OptionButton, middle click | Text2 Validate; Option1 MouseDown 4 0 195 195; Option1 MouseUp 4 0 195 195 |
| ListBox, left click | Text2 Validate; List1 MouseDown 1 0 165 165; Form.Text2 LostFocus; List1 GotFocus; List1 Click; List1 MouseUp 1 0 165 165 |
| ListBox, right click | Text2 Validate; List1 MouseDown 2 0 165 165; List1 MouseUp 2 0 165 165 |
| ListBox, middle click | Text2 Validate; List1 MouseDown 4 0 165 165; List1 MouseUp 4 0 165 165 |
| ComboBox, left click | Text2 Validate; Form.Text2 LostFocus; Combo1 GotFocus |
| ComboBox, left click | Text2 Validate; Combo2 DropDown; Form.Text2 LostFocus; Combo2 GotFocus |
| PictureBox, left click | Text2 Validate; Picture1 MouseDown 1 0 165 165; Form.Text2 LostFocus; Picture1 GotFocus; Picture1 MouseUp 1 0 165 165; Picture1 Click |
| PictureBox, right click | Text2 Validate; Picture1 MouseDown 2 0 165 165; Form.Text2 LostFocus; Picture1 GotFocus; Picture1 MouseUp 2 0 165 165; Picture1 Click |
| PictureBox, middle click | Text2 Validate; Picture1 MouseDown 4 0 165 165; Form.Text2 LostFocus; Picture1 GotFocus; Picture1 MouseUp 4 0 165 165; Picture1 Click |
| Frame, left click | Text2 Validate; Frame1 MouseDown 1 0 195 195; Frame1 MouseUp 1 0 195 195; Frame1 Click |
| Frame, right click | Text2 Validate; Frame1 MouseDown 2 0 195 195; Frame1 MouseUp 2 0 195 195; Frame1 Click |
| Frame, middle click | Text2 Validate; Frame1 MouseDown 4 0 195 195; Frame1 MouseUp 4 0 195 195; Frame1 Click |
| Label, left click | Text2 Validate; Label1 MouseDown 1 0 195 195; Label1 MouseUp 1 0 195 195; Label1 Click |
| Label, right click | Text2 Validate; Label1 MouseDown 2 0 195 195; Label1 MouseUp 2 0 195 195; Label1 Click |
| Label, middle click | Text2 Validate; Label1 MouseDown 4 0 195 195; Label1 MouseUp 4 0 195 195; Label1 Click |
| HScrollBar, left click | Text2 Validate; Form.Text2 LostFocus; HScroll1 GotFocus |
| VScrollBar, left click | Text2 Validate; Form.Text2 LostFocus; VScroll1 GotFocus |
| DirListBox, left click | Text2 Validate; Dir1 MouseDown 1 0 165 165; Form.Text2 LostFocus; Dir1 GotFocus; Dir1 Click; Dir1 MouseUp 1 0 165 165 |
| DriveListBox, left click | Text2 Validate; Form.Text2 LostFocus; Drive1 GotFocus |
| FileListBox, left click | Text2 Validate; File1 MouseDown 1 0 150 150; Form.Text2 LostFocus; File1 GotFocus; File1 Click; File1 MouseUp 1 0 150 150 |

Of the ones pressed with another button, only the PictureBox takes the focus. `Combo1` has an edit box, clicked here, and `Combo2` is a
dropdown list.

### The same from the program's own message loop

| Action | Cancel left False | Cancel set True |
|---|---|---|
| click TextV | Text1 Validate (active Text1); TextV MouseDown (active TextV); Text1 LostFocus (active TextV); TextV GotFocus (active TextV); TextV MouseUp | Text1 Validate (active Text1) |
| click CmdV | Text1 Validate (active Text1); CmdV MouseDown (active CmdV); Text1 LostFocus (active CmdV); CmdV GotFocus (active CmdV); CmdV Click; CmdV MouseUp | Text1 Validate (active Text1) |
| click CmdN (CausesValidation False) | CmdN MouseDown (active CmdN); Text1 LostFocus (active CmdN); CmdN GotFocus (active CmdN); CmdN Click; CmdN MouseUp | the same |
| click List1 | Text1 Validate (active Text1); List1 MouseDown (active List1); Text1 LostFocus (active List1); List1 GotFocus (active List1); List1 Click; List1 MouseUp | Text1 Validate (active Text1) |
| click LabelP | Text1 Validate (active Text1); LabelP MouseDown (active Text1); LabelP MouseUp; LabelP Click | Text1 Validate (active Text1) |
| Tab | Text1 Validate (active Text1); Text1 LostFocus (active TextV); TextV GotFocus (active TextV) | Text1 Validate (active Text1) |
| Alt+V, a CommandButton's access key | Text1 KeyDown 18; Text1 Validate (active Text1); CmdV Click; Text1 LostFocus (active CmdV); CmdV GotFocus (active CmdV) | Text1 KeyDown 18; Text1 Validate (active Text1) |
| Alt+L, a Label's access key | Text1 KeyDown 18; Text1 Validate (active Text1); Text1 LostFocus (active TextA); TextA GotFocus (active TextA) | Text1 KeyDown 18; Text1 Validate (active Text1) |
| F5, a menu's shortcut | mnuKey Click | the same |
| Enter, with a Default button | CmdDefault Click | the same |
| Esc, with a Cancel button | CmdCancel Click | the same |

### In HexIDE

`LeavingAControlTests` pins these rows, each with the handler answering at once and with it giving way at every statement, as it can under
the IDE's debugger. `LeavingAControlForOthersTests` has the OCX controls, `Controls.Add` and the MDI form, and
`LeavingAControlThatWaitsTests` the box, a breakpoint and a program that ends there. HexIDE differs in these:

- **After a MsgBox nothing is left holding the pointer.** VB6 sends the next click to the control that was pressed before the box, wherever
  that click is made. That's a fault of VB6's and no use to anyone, so in HexIDE it goes where it's made. If the button is still down when
  the box is answered from the keyboard, VB6 gives a button its Click when it's let go, and HexIDE only its MouseUp;
- **A button the handler disabled or hid raises no Click,** and one it hid doesn't get the focus.
- **A handler that calls `SetFocus` and then waits,** at a box or a breakpoint, has those focus events before the target's MouseDown.
- **Hiding or disabling the control with the focus** raises no Validate, and the focus doesn't move on (#7978).
- **A click on a filled Shape** is lost, where VB6 gives it to the form (#7979).
- **A scroll bar's Change and a dropdown list's DropDown** come after the focus events, where VB6 raises them before (#7984).
- **A PictureBox** takes the focus only on a left press (#7982).
- **A UserControl's own focus events,** and those of the controls inside it, aren't VB6's yet (#7936).
- **Some in-box OCX controls:** a ListView and a Slider raise no GotFocus (#8035). An SSTab's access key works only from inside it (#8036), and a click
  on an SSTab's own area takes the focus, which VB6 leaves where it was. `ActiveControl` in an OCX's MouseDown isn't always VB6's, and a
  MonthView's SelChange from an arrow comes after the focus events.
