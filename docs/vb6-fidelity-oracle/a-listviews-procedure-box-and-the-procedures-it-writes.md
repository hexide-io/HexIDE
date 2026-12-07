## A ListView's Procedure box, the procedures it writes, and what a double-click writes (2026-12-07, #6261, design-time, IDE, SP6)

**Asked because** choosing `ListView1` in the code window's Object box wrote
`Private Sub ListView1_BeforeLabelEdit(Cancel As Integer)` (`code-window-boxes-wheel-and-other-roots.md`). That's one
of the ListView's events. HexIDE's Procedure box offers five, and the declarations of the rest weren't measured (#6261).

**The probe.** VB6 SP6's IDE (VB6.EXE 6.00.9782), a fresh vb6.exe for each case, the project loaded from disk.
- **The form:** a Standard EXE whose `Form1` held `ListView1`, a `MSComctlLib.ListView` from MSCOMCTL.OCX 2.0, and no
  other control. Its code was `Option Explicit` and nothing else, except in the last case.
- **The Procedure box:** with the form's code window open, Ctrl+F2, Alt+Down, End and Enter chose `ListView1`. Then, for
  each entry from the top, Ctrl+F2, Tab, Alt+Down, Home, Down as many times as the entry's place, and Enter. The boxes
  were read by window text before each Enter, and the code window's text at the end.
- **The double-click:** Shift+F7 opened the designer, and the ListView's window was double-clicked.

**The Procedure box** listed 24 events, alphabetically. Choosing each wrote these declarations, in the order chosen:

| Event | Declaration |
|---|---|
| AfterLabelEdit | `Private Sub ListView1_AfterLabelEdit(Cancel As Integer, NewString As String)` |
| BeforeLabelEdit | `Private Sub ListView1_BeforeLabelEdit(Cancel As Integer)` |
| Click | `Private Sub ListView1_Click()` |
| ColumnClick | `Private Sub ListView1_ColumnClick(ByVal ColumnHeader As MSComctlLib.ColumnHeader)` |
| DblClick | `Private Sub ListView1_DblClick()` |
| DragDrop | `Private Sub ListView1_DragDrop(Source As Control, x As Single, y As Single)` |
| DragOver | `Private Sub ListView1_DragOver(Source As Control, x As Single, y As Single, State As Integer)` |
| GotFocus | `Private Sub ListView1_GotFocus()` |
| ItemCheck | `Private Sub ListView1_ItemCheck(ByVal Item As MSComctlLib.ListItem)` |
| ItemClick | `Private Sub ListView1_ItemClick(ByVal Item As MSComctlLib.ListItem)` |
| KeyDown | `Private Sub ListView1_KeyDown(KeyCode As Integer, Shift As Integer)` |
| KeyPress | `Private Sub ListView1_KeyPress(KeyAscii As Integer)` |
| KeyUp | `Private Sub ListView1_KeyUp(KeyCode As Integer, Shift As Integer)` |
| LostFocus | `Private Sub ListView1_LostFocus()` |
| MouseDown | `Private Sub ListView1_MouseDown(Button As Integer, Shift As Integer, x As Single, y As Single)` |
| MouseMove | `Private Sub ListView1_MouseMove(Button As Integer, Shift As Integer, x As Single, y As Single)` |
| MouseUp | `Private Sub ListView1_MouseUp(Button As Integer, Shift As Integer, x As Single, y As Single)` |
| OLECompleteDrag | `Private Sub ListView1_OLECompleteDrag(Effect As Long)` |
| OLEDragDrop | `Private Sub ListView1_OLEDragDrop(Data As MSComctlLib.DataObject, Effect As Long, Button As Integer, Shift As Integer, x As Single, y As Single)` |
| OLEDragOver | `Private Sub ListView1_OLEDragOver(Data As MSComctlLib.DataObject, Effect As Long, Button As Integer, Shift As Integer, x As Single, y As Single, State As Integer)` |
| OLEGiveFeedback | `Private Sub ListView1_OLEGiveFeedback(Effect As Long, DefaultCursors As Boolean)` |
| OLESetData | `Private Sub ListView1_OLESetData(Data As MSComctlLib.DataObject, DataFormat As Integer)` |
| OLEStartDrag | `Private Sub ListView1_OLEStartDrag(Data As MSComctlLib.DataObject, AllowedEffects As Long)` |
| Validate | `Private Sub ListView1_Validate(Cancel As Boolean)` |

Each procedure's body was an empty line, then `End Sub`, with an empty line between procedures.

**Other cases:**

| The code before | What was done | What VB6 did |
|---|---|---|
| none | Double-clicked `ListView1` in the designer | wrote `Private Sub ListView1_BeforeLabelEdit(Cancel As Integer)`; the boxes showed `ListView1` and `BeforeLabelEdit` |
| `ListView1_ItemClick`, then `ListView1_AfterLabelEdit`, each holding a comment | Chose `ListView1` in the Object box | opened `ListView1_AfterLabelEdit`, the boxes showing `ListView1` and `AfterLabelEdit`; nothing written |

**What the rows settle:**
- **A ListView's default event is BeforeLabelEdit,** for a designer double-click and for the Object box's choice alike.
  It isn't the first by name, which is AfterLabelEdit.
- **A ListView with event procedures opens the first by name,** AfterLabelEdit here, though ItemClick comes first in the
  file. That's what a VB-library control does.
- **The declarations come from the control's type library.** A ListItem, a ColumnHeader and the OLE events' DataObject
  are passed `ByVal` where the library says so and named with the library's prefix, `MSComctlLib.`. `Validate` takes a
  Boolean, where a form's `QueryUnload` takes an Integer.
- **The extender's events are there too:** DragDrop, DragOver, GotFocus, LostFocus and Validate, alphabetically among
  the ListView's own.

**What resisted explanation.** Every `x` and `y` is lower case, the extender's DragDrop and DragOver among them. A form's
DragDrop, in a project without MSCOMCTL.OCX, writes `X As Single` (`a-forms-procedure-box.md`). That's reasoned, not
measured: VB6 keeps one spelling of a name across a project, and MSCOMCTL's type library spells them `x` and `y`. Which
spelling a form's own procedure takes in a project that also holds a ListView wasn't measured.

**Not measured:** where each new procedure goes among others; ActiveX controls other than the ListView; a ListView in a
control array.

**In HexIDE.** #6261.
