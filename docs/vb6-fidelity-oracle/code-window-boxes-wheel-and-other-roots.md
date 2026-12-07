## The mouse wheel over the code window's Object and Procedure boxes (2026-12-07, #6298, design-time, IDE, SP6)

**Asked because** HexIDE's closed Object and Procedure boxes step their choice under the mouse wheel, writing a stub at
each step, and VB6's response to the wheel there had not been measured (#6298).

**The probe.** A clone of the oracle guest (VB6.EXE 6.00.9782), one fresh vb6.exe per case, each a Standard EXE loaded
from disk. `Form1` held `Text1` and `Command1`, so the Object box listed `(General)`, `Command1`, `Form` and `Text1`.
- **The wheel:** the driver moved the pointer to the centre of the box, without clicking, and sent one wheel notch at a
  time with `mouse_event(MOUSEEVENTF_WHEEL)`, 120 a notch.
- **What was read:** both boxes with `CB_GETCURSEL` and `CB_GETLBTEXT` after each step, and the code window's text at
  the end.

| The box | Its state | The wheel | Both boxes after | The code |
|---|---|---|---|---|
| Object box | closed, focus in the code | down, down, up | `(General)`, `(Declarations)` each time | unchanged |
| Object box | closed, focused with Ctrl+F2 | down, down, up | `(General)`, `(Declarations)` each time | unchanged |
| Procedure box, `Text1` chosen, `Text1_Change` existing | closed, focused with Ctrl+F2 and Tab | down, down | `Text1`, `Change` each time | unchanged |
| Object box | open, 4 entries, all showing | down, down | `(General)` highlighted each time | unchanged |

**The control.** The wheel did reach VB6. With the Procedure box open on `Text1`'s 24 events, three notches down over
the list scrolled it, and the highlight under the pointer moved from `Change`, index 0, to `KeyPress`, index 7. Escape
then closed it on `Change`, and nothing was written. VB6's code pane didn't scroll under three notches.

**What the rows settle:**
- **The wheel does nothing to a closed Object or Procedure box,** focused or not. It changes no choice and writes no
  procedure.
- **Over an open list, the wheel scrolls it,** and the highlight follows the pointer. Choosing still takes Enter or a
  click, as the section on Down and Up found.

**Not measured:** the wheel over an open list too short to scroll, beyond the 4-entry row; a horizontal wheel.

**In HexIDE.** #6298.

## Choosing an array element with a handler, an ActiveX control, or an object in a UserControl's or MDIForm's code window (2026-12-07, #6261, design-time, IDE, SP6)

**Asked because** HexIDE's Object box writes nothing for these, pending measurement (#6261).

**The probe.** As above. Each choice was made with Ctrl+F2, Alt+Down, then Home and Down, or End, and Enter. The
Object box's entries were read one Down at a time in the open list, and the code window's text at the end.
- **The array:** `Form1` held `Text1` and `Command1(0)` and `Command1(1)`.
- **The ActiveX control:** `Form1` held `ListView1`, a `MSComctlLib.ListView` from MSCOMCTL.OCX 2.0.
- **The UserControl:** an ActiveX Control project whose `UserControl1` held `Text1`, `Line1` and `Shape1`.
- **The MDIForm:** a Standard EXE holding `Form1` and `MDIForm1`, with `MDIForm1`'s code window open.

| The code window and its code | The Object box listed | The choice | What VB6 did |
|---|---|---|---|
| `Form1`, `Command1_Click(Index As Integer)` holding a comment | | `Command1` | opened `Command1_Click`, the boxes showing `Command1` and `Click`; nothing written |
| `Form1`, no code | | `Command1` | wrote `Private Sub Command1_Click(Index As Integer)` |
| `Form1` with `ListView1`, no code | `(General)`, `Form`, `ListView1` | `ListView1` | wrote `Private Sub ListView1_BeforeLabelEdit(Cancel As Integer)` |
| `UserControl1`, no code | `(General)`, `Text1`, `UserControl` | `UserControl` | wrote `Private Sub UserControl_Initialize()` |
| `UserControl1`, no code | the same | `Text1` | wrote `Private Sub Text1_Change()` |
| `MDIForm1`, no code | `(General)`, `MDIForm` | `MDIForm` | wrote `Private Sub MDIForm_Load()` |

**`MDIForm1`'s Procedure box** then listed 25 events, in this order: `Activate`, `Click`, `DblClick`, `Deactivate`,
`DragDrop`, `DragOver`, `Initialize`, `LinkClose`, `LinkError`, `LinkExecute`, `LinkOpen`, `Load`, `MouseDown`,
`MouseMove`, `MouseUp`, `OLECompleteDrag`, `OLEDragDrop`, `OLEDragOver`, `OLEGiveFeedback`, `OLESetData`, `OLEStartDrag`,
`QueryUnload`, `Resize`, `Terminate`, `Unload`. Their parameters weren't read.

**What the rows settle:**
- **An array element with a handler is opened,** as a single control's is.
- **An ActiveX control's choice writes its designer double-click event's procedure,** here `BeforeLabelEdit`. That's not
  the first of its events alphabetically, which is `AfterLabelEdit`.
- **A UserControl's Object box leaves out Line and Shape too,** as a form's does.
- **A UserControl's and an MDIForm's roots write their designer double-click events,** `Initialize` and `Load`, and a
  control on a UserControl writes its own, as on a form.

**Not measured:** a PropertyPage's code window; ActiveX controls other than the ListView; the stubs' parameters for the
MDIForm's other events.

**In HexIDE.** #6261.
