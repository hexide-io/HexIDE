## A click on a Shape or a Line with real input (2026-12-23, #7979, `/make`, native and p-code, SP6)

**The question.** A Shape has no mouse events. Who gets a click on one? A form with Shapes over and under other controls, 60 steps of real input
(`SetCursorPos` and `mouse_event`) in the guest's own console session. Each place had a move, a left click, a double click, a press there released on the
form, and a press on the form released there. Every handler logs. Native and p-code wrote the same lines.

| A left click on | VB6 |
|---|---|
| a filled Shape, a filled circle, a Shape with BackStyle 1 | Form_MouseDown, Form_MouseUp, Form_Click, Form_MouseMove, with X and Y on the form |
| a hollow Shape's middle, or its border | the same |
| a filled circle's corner, outside the circle | the same |
| a Line 20 pixels wide | the same |
| a disabled Label | the same |
| a Label with a filled Shape over it, the Shape's block first in the file | Label1_MouseDown, MouseUp, Click, MouseMove |
| the Label's block first in the file | the same, for its Label |
| a filled Shape in a PictureBox | Picture1_MouseDown, the PictureBox takes the focus, MouseUp, Click, MouseMove |
| a filled Shape in a Frame | Frame1_MouseDown, MouseUp, Click, MouseMove |

- **A Shape isn't there for the mouse,** nor is a Line: whatever is under it gets the event, a Label included, whichever is drawn on top.
- **A double click** on each gave MouseDown, MouseUp, Click, MouseMove, DblClick, MouseUp of the same object.
- **A press on the form released over a filled Shape on it is a Form_Click:** both ends are the form's own area.

**On a UserControl with `BackStyle` 0** a filled Shape does count, as the control's own area. That's on [the page for those](a-usercontrols-own-mouse-events.md).

**In HexIDE before #7979** a click on anything of a Shape that is painted did nothing.
