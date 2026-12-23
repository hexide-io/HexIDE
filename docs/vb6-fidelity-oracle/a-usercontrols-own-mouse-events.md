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

**In HexIDE before #7936** none of UserControl_MouseDown, MouseUp, MouseMove, Click and DblClick ran.
