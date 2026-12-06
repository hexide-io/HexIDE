## A form's Procedure box: its events, in order, and the procedure each writes (2026-12-04, #6341, design-time, IDE, SP6)

**Asked because** HexIDE's Procedure box lists 11 of a form's events (#6341), and VB6's list had been measured only
through the Object Browser (#5293). Which events does VB6's Procedure box offer for a form, in what order, and what
does choosing each write?

**The probe.** A Standard EXE whose `Form1` held no controls and only `Option Explicit`, loaded from disk in a fresh
vb6.exe on a clone of the oracle guest (VB6.EXE 6.00.9782).
- **The list:** in the code window, Ctrl+F2, Alt+Down, Home, Down and Enter chose `Form` in the Object box. That
  wrote `Form_Load`. Tab reached the Procedure box, Alt+Down opened it, and Home went to its top. After Home and each of
  36 Downs, the highlighted entry was read with `CB_GETCURSEL` and `CB_GETLBTEXT`, with the list's count.
- **The procedures:** in a second fresh vb6.exe, `Form` was chosen the same way. Then, for each entry from the top,
  Ctrl+F2 and Tab reached the Procedure box, Alt+Down opened it, Home and that many Downs reached the entry, and Enter
  chose it. The code window's text was then copied, and the form saved.

**The list.** 31 entries, the count `CB_GETCOUNT` gave:

| | | | |
|---|---|---|---|
| 0 `Activate` | 8 `KeyDown` | 16 `LostFocus` | 24 `OLESetData` |
| 1 `Click` | 9 `KeyPress` | 17 `MouseDown` | 25 `OLEStartDrag` |
| 2 `DblClick` | 10 `KeyUp` | 18 `MouseMove` | 26 `Paint` |
| 3 `Deactivate` | 11 `LinkClose` | 19 `MouseUp` | 27 `QueryUnload` |
| 4 `DragDrop` | 12 `LinkError` | 20 `OLECompleteDrag` | 28 `Resize` |
| 5 `DragOver` | 13 `LinkExecute` | 21 `OLEDragDrop` | 29 `Terminate` |
| 6 `GotFocus` | 14 `LinkOpen` | 22 `OLEDragOver` | 30 `Unload` |
| 7 `Initialize` | 15 `Load` | 23 `OLEGiveFeedback` | |

- **The order is alphabetical.**
- **The set is the Object Browser's.** It's the 31 events #5293 recorded for `Form`.

**The procedures.** Each choice wrote `Private Sub Form_<event>(<parameters>)`, an empty line and `End Sub`, with these
parameters:

| Event | Parameters |
|---|---|
| `Activate`, `Click`, `DblClick`, `Deactivate`, `GotFocus`, `Initialize`, `LinkClose`, `Load`, `LostFocus`, `Paint`, `Resize`, `Terminate` | none |
| `DragDrop` | `Source As Control, X As Single, Y As Single` |
| `DragOver` | `Source As Control, X As Single, Y As Single, State As Integer` |
| `KeyDown`, `KeyUp` | `KeyCode As Integer, Shift As Integer` |
| `KeyPress` | `KeyAscii As Integer` |
| `LinkError` | `LinkErr As Integer` |
| `LinkExecute` | `CmdStr As String, Cancel As Integer` |
| `LinkOpen` | `Cancel As Integer` |
| `MouseDown`, `MouseMove`, `MouseUp` | `Button As Integer, Shift As Integer, X As Single, Y As Single` |
| `OLECompleteDrag` | `Effect As Long` |
| `OLEDragDrop` | `Data As DataObject, Effect As Long, Button As Integer, Shift As Integer, X As Single, Y As Single` |
| `OLEDragOver` | `Data As DataObject, Effect As Long, Button As Integer, Shift As Integer, X As Single, Y As Single, State As Integer` |
| `OLEGiveFeedback` | `Effect As Long, DefaultCursors As Boolean` |
| `OLESetData` | `Data As DataObject, DataFormat As Integer` |
| `OLEStartDrag` | `Data As DataObject, AllowedEffects As Long` |
| `QueryUnload` | `Cancel As Integer, UnloadMode As Integer` |
| `Unload` | `Cancel As Integer` |

- **The procedures ended in alphabetical order, `Form_Load` among them.** `Form_Load` was written first and the rest
  after it, from `Activate` down. Each went above the first procedure whose name sorts after its own, as the section
  "Where a new event procedure goes" in
  [the-procedure-a-designer-double-click-writes-for-each-control.md](the-procedure-a-designer-double-click-writes-for-each-control.md)
  found.

**Not measured:** a UserControl's, PropertyPage's or MDIForm's Procedure box; whether a control's Procedure box is
alphabetical too.

**In HexIDE.** Followed since #6341.
