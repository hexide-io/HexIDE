## An MDIForm's events and the procedures they write (2026-12-07, #6261, design-time, IDE, SP6)

**Asked because** an MDIForm's Procedure box lists 25 events
(`code-window-boxes-wheel-and-other-roots.md`, *Choosing an array element with a handler, an ActiveX control, or an
object in a UserControl's or MDIForm's code window*), but their parameters weren't read. HexIDE's MDIForm has no events
at all (#6261).

**The probe.** A clone of the oracle guest (VB6.EXE 6.00.9782), one fresh vb6.exe.
- **The project:** a Standard EXE holding `Form1` and `MDIForm1`, with no code but `Option Explicit`, loaded from disk,
  with `MDIForm1`'s code window open.
- **The choices:**
  - Ctrl+F2, Alt+Down, Home, Down and Enter chose `MDIForm` in the Object box, which wrote `MDIForm_Load`.
  - Then, for each of the Procedure box's 25 entries in turn, Ctrl+F2 and Tab focused the Procedure box. Alt+Down,
    Home and Down as often as needed reached the entry, and Enter chose it.
- **What was read:** the boxes before each Enter, and the code window's text at the end.

**The procedures VB6 wrote,** one per event, in the Procedure box's order:

| Event | Declaration |
|---|---|
| Activate | `Private Sub MDIForm_Activate()` |
| Click | `Private Sub MDIForm_Click()` |
| DblClick | `Private Sub MDIForm_DblClick()` |
| Deactivate | `Private Sub MDIForm_Deactivate()` |
| DragDrop | `Private Sub MDIForm_DragDrop(Source As Control, X As Single, Y As Single)` |
| DragOver | `Private Sub MDIForm_DragOver(Source As Control, X As Single, Y As Single, State As Integer)` |
| Initialize | `Private Sub MDIForm_Initialize()` |
| LinkClose | `Private Sub MDIForm_LinkClose()` |
| LinkError | `Private Sub MDIForm_LinkError(LinkErr As Integer)` |
| LinkExecute | `Private Sub MDIForm_LinkExecute(CmdStr As String, Cancel As Integer)` |
| LinkOpen | `Private Sub MDIForm_LinkOpen(Cancel As Integer)` |
| Load | `Private Sub MDIForm_Load()` |
| MouseDown | `Private Sub MDIForm_MouseDown(Button As Integer, Shift As Integer, X As Single, Y As Single)` |
| MouseMove | `Private Sub MDIForm_MouseMove(Button As Integer, Shift As Integer, X As Single, Y As Single)` |
| MouseUp | `Private Sub MDIForm_MouseUp(Button As Integer, Shift As Integer, X As Single, Y As Single)` |
| OLECompleteDrag | `Private Sub MDIForm_OLECompleteDrag(Effect As Long)` |
| OLEDragDrop | `Private Sub MDIForm_OLEDragDrop(Data As DataObject, Effect As Long, Button As Integer, Shift As Integer, X As Single, Y As Single)` |
| OLEDragOver | `Private Sub MDIForm_OLEDragOver(Data As DataObject, Effect As Long, Button As Integer, Shift As Integer, X As Single, Y As Single, State As Integer)` |
| OLEGiveFeedback | `Private Sub MDIForm_OLEGiveFeedback(Effect As Long, DefaultCursors As Boolean)` |
| OLESetData | `Private Sub MDIForm_OLESetData(Data As DataObject, DataFormat As Integer)` |
| OLEStartDrag | `Private Sub MDIForm_OLEStartDrag(Data As DataObject, AllowedEffects As Long)` |
| QueryUnload | `Private Sub MDIForm_QueryUnload(Cancel As Integer, UnloadMode As Integer)` |
| Resize | `Private Sub MDIForm_Resize()` |
| Terminate | `Private Sub MDIForm_Terminate()` |
| Unload | `Private Sub MDIForm_Unload(Cancel As Integer)` |

Each was written as its declaration, an empty line and `End Sub`, and the code held all 25 at the end.

**What the rows settle:**
- **An MDIForm's 25 events** are a form's 31 without `GotFocus`, `KeyDown`, `KeyPress`, `KeyUp`, `LostFocus` and
  `Paint`.
- **Each procedure's parameters** are in the table. Where a form has the same event, they match the form's in
  `a-forms-procedure-box.md`, as compared by reading both pages, not measured side by side.

**Not measured:** where each new procedure was placed among the others; the MDIForm's controls' events.

**In HexIDE.** #6261.
