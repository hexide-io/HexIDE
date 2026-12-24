## A UserControl's own mouse events with real input (2026-12-23, #7936, `/make`, native and p-code, SP6)

**The question.** Who gets a click on a UserControl: the control, something in it, or the form? Two programs, 177 steps of real input
(`SetCursorPos` and `mouse_event`) in the guest's own console session. Every handler logs. Native and p-code wrote the same lines, except how many
MouseMoves each form raised as it was shown. The numbers below are Button, then X and Y.

**A windowed, opaque control.** 900, 900 is a point on its own area, with nothing on it. The focus is in a TextBox on the form first:

| Input | VB6 |
|---|---|
| move onto it | UserControl_MouseMove `0 900 900` |
| left click | MouseDown `1 900 900`, UserControl_EnterFocus, the TextBox's LostFocus, the control's GotFocus on the form, GotFocus of the TextBox in it, MouseUp, **UserControl_Click**, MouseMove `0 900 900` |
| right click, and middle click, with the focus elsewhere | MouseDown, MouseUp, **Click**, MouseMove with Button `2`, and `4`. The focus stays where it was |
| double click, left or right | MouseDown, MouseUp, Click, MouseMove, **DblClick**, MouseUp |
| triple click | the same, then MouseDown, MouseUp, Click, MouseMove |
| press, move across it, release | MouseDown, MouseMove `1 1500 1050`, MouseUp, Click, MouseMove `0 1500 1050` |
| click on its own Label | Label1's MouseDown, the focus, Label1's MouseUp and Click, Label1's MouseMove. Nothing of the control's own |
| press on it, release on its own Label | MouseDown, MouseMove, MouseUp, no Click, then Label1's MouseMove |
| press on its Label, release on it | Label1's MouseDown, MouseMove and MouseUp, no Click, then UserControl_MouseMove |
| press on it, release on the form | MouseDown, MouseMove `1 8280 4785`, MouseUp there, no Click, then **Form_MouseMove** `0 8400 4905` |
| press on the form, release on it | the form's MouseDown, MouseMove and MouseUp, no Form_Click, then UserControl_MouseMove `0 900 900` |
| click on its disabled Label, or its disabled TextBox | the control's own MouseDown, MouseUp, Click, in its coordinates |

`RaiseEvent Click` in UserControl_Click runs the form's handler there and then, before the MouseMove.

**The other kinds,** at the same places:

| The control | VB6 |
|---|---|
| `ScaleMode` 3 | the same events, with X and Y in pixels: `60 60` for `900 900` |
| `CanGetFocus` False | the same events, and the focus stays where it was |
| `ControlContainer` True | the same events. Pressed on it and released over a CommandButton the form put in it, **it raises Click** |
| `Enabled` False, set at design time or by its own code | **the form gets it all**, in the form's coordinates: Form_MouseDown, MouseUp, Click, DblClick |
| `BackStyle` 0 | the same: **the form gets it**. Its Label1 still gets a click on Label1, and the control the focus. A Shape with a solid fill counts as the control: a click there raises the control's own events. Inside a Shape with no fill it's the form's |
| `Windowless` True | as the windowed one, but the focus moves in another order: the TextBox's LostFocus and the control's GotFocus on the form come before UserControl_EnterFocus |
| `Windowless` True and `BackStyle` 0 | the form gets every click, **on its Label1 too** |
| the same with a HitTest handler | HitTest runs before each event with HitResult 0. Left at 0, the form gets the click. Set to 1, 2 or 3, the control does |
| a UserControl in a UserControl | the inner one raises its own, and its Click on the outer one. A click on the outer one's own area is the outer one's alone |

- **HitTest is only for a windowless control.** In a `BackStyle` 0 control with a window its handler never ran, and the form got the click.

### The release: onto another control, and when a handler changes things first (the same day)

Another program, 77 steps with real input. Native and p-code wrote the same lines, except that a Form_MouseMove after a control changed in its Click came once in one and twice in the other.

**Pressed on a client area and released on a control.** From the UserControl's own area onto each kind of control in it, and from the form onto each kind on it, the control under the
pointer has a MouseMove with Button 0 and its own coordinates: a Label, TextBox, CheckBox, OptionButton, ListBox, CommandButton, Frame, PictureBox and Image. A scroll bar and a ComboBox
have no such event. The one that was pressed has no Click, and the focus stays with it.

**A DirListBox and a FileListBox have it too,** on the UserControl and on the form, and a DriveListBox doesn't. With the pointer 300, 150 twips from the control's Left and Top, a DirListBox
read X 270, Y 120, as a ListBox does, and **a FileListBox 255, 105**: its edge is 3 pixels and the others' 2. (A run of its own, 8 drags, native and p-code alike.)

**A control with `BackStyle` 0 and a window:**

| Input | VB6 |
|---|---|
| move over, or click, **its disabled Label** | **the control's own** MouseMove, or MouseDown, MouseUp, Click and MouseMove, and the control gets the focus |
| the same on a Shape with a solid fill, or on one its code made with `Load` | the control's own too |
| press on the Shape, release on the disabled Label | MouseDown, MouseMove, MouseUp, **Click** |
| the same where there's nothing | the form's |

**A control that changes in its own handler,** clicked at 900, 900, which is 7260, 1020 on the form:

| What it does | VB6 |
|---|---|
| Click moves it away | its MouseDown, MouseUp, Click, then **Form_MouseMove** `0 7260 1020` |
| Click sets `BackStyle` 0, or `Extender.Visible` False | the same, with the Form_MouseMove once or twice |
| MouseDown hides it, or sets `BackStyle` 0 | its MouseDown, MouseMove `1 900 900`, MouseUp `1 900 900`, **no Click**, Form_MouseMove |
| MouseDown moves it away | its MouseDown, MouseMove `1 -1740 -480`, MouseUp `1 -1740 -480`, no Click, Form_MouseMove |

**Two that overlap:** a press on the one behind, released where the one in front covers it, gives the one behind its MouseUp and no Click, and the one in front a MouseMove. A click
where both are is the front one's.

**`ScaleMode` 0,** 160 by 80 across 2400 by 1200 twips: a click gave `60 60` for 900, 900 in the element on the form and in the one made by `Load`.

**In HexIDE** the MouseMoves Windows adds because a window moved, hid or changed under a still pointer aren't raised: the ones with Button 1 in the last table, and the second Form_MouseMove.

**In HexIDE before #7936** none of UserControl_MouseDown, MouseUp, MouseMove, Click and DblClick ran.

### Clicks on a windowless control, and a handler that changes what's under the pointer (the same day)

**The probe.** Four controls with `BackStyle` 0 hold a Label, a Shape with a solid fill, one without, an Image and a filled Line drawn with AutoRedraw. Another control moves, hides, turns
transparent, or brings its Label under the pointer, in its Click or in its MouseUp, once with nothing behind it and once in front of the form's Label9. Real clicks, 47 steps, native and p-code.

**Who has the click.** Each cell is whose MouseDown, MouseUp, Click and MouseMove ran:

| Clicked, `BackStyle` 0 | `Windowless` True, no HitTest | its HitTest leaves HitResult at 0 | its HitTest sets HitResult to 3 | with a window |
|---|---|---|---|---|
| its Label | the form's | the form's | Label1's | Label1's |
| its filled Shape | the form's | the form's | the control's own | the control's own |
| its open Shape | the form's | the form's | the control's own | the form's |
| its Image | the form's | the form's | Image1's | Image1's |
| its drawing | the form's | the form's | the control's own | the form's |
| nothing of it | the form's | the form's | the control's own | the form's |

- **A windowless one with `BackStyle` 0 has no click at all unless its HitTest says so,** on its Image and its filled Shape neither. With HitResult 3 it has every one, and its Label and Image
  have theirs.
- With a window, a drawing made at run time is nothing to click on, and a Shape without a fill isn't either.
- HitTest ran twice before each of MouseDown and MouseUp and three times or so before the MouseMove, with X and Y in the control's own scale and HitResult 0.

**A change in the handler.** Each time the control had its MouseDown, MouseUp **and Click**, a move or a hide in its MouseUp included, and then came:

| What it does | In Click, over the form | In MouseUp, over the form | In Click, over the form's Label9 | In MouseUp, over the form's Label9 |
|---|---|---|---|---|
| moves away | `form MouseMove 0 1020 2700` | `form MouseMove 0 1020 2700` | `form Label9 MouseMove 0 780 300` | `form Label9 MouseMove 0 780 300` |
| hides | `form MouseMove 0 1020 2700` | `form MouseMove 0 1020 2700` | `form Label9 MouseMove 0 780 300` | `form Label9 MouseMove 0 780 300` |
| turns transparent | `form MouseMove 0 1020 2700` | `form MouseMove 0 1020 2700` | `form Label9 MouseMove 0 780 300` | `form Label9 MouseMove 0 780 300` |
| moves its Label under the pointer | `m Label1 MouseMove 0 300 150` | `m Label1 MouseMove 0 300 150` | `m Label1 MouseMove 0 300 150` | `m Label1 MouseMove 0 300 150` |
| shows its Label under the pointer | `m Label1 MouseMove 0 300 150` | `m Label1 MouseMove 0 300 150` | `m Label1 MouseMove 0 300 150` | `m Label1 MouseMove 0 300 150` |

**An element of an array that the form unloads in the Click it raised:** `e own MouseDown 1 945 900 ⏎ e own MouseUp 1 945 900 ⏎ e own Click ⏎ form e1 Click 1 ⏎ unloaded, error 0 ⏎ form MouseMove 0 8805 2700`.

**The last MouseMove came twice in some of these, and not in the same ones in the two builds:** in 2 of 21 natively and in 7 as p-code. That's Windows' timing and no rule of VB6's.
