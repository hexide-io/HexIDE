## A PropertyPage's code window: its Object box, and what choosing an object writes (2026-12-07, #6261, design-time, IDE, SP6)

**Asked because** a form's, a UserControl's and an MDIForm's code windows were measured
(`code-window-boxes-wheel-and-other-roots.md`), and a PropertyPage's wasn't (#6261).

**The probe.** VB6 SP6's IDE (VB6.EXE 6.00.9782), a fresh vb6.exe for each case, the project loaded from disk.
- **The page:** an ActiveX Control project holding only `PropertyPage1`, with `Text1`, `Line1` and `Shape1` on it. Its
  code was `Option Explicit` and nothing else, except in the last case.
- **The keys:** with the page's code window open, Ctrl+F2 and Alt+Down opened the Object box. Its entries were read one
  Down at a time, then Escape. A choice was Ctrl+F2, Alt+Down, Home and Down or End, and Enter.
- **What was read:** the two boxes by window text, and the code window's text at the end.

| The code before | The Object box listed | The choice | What VB6 did |
|---|---|---|---|
| none | `(General)`, `PropertyPage`, `Text1` | `PropertyPage` | wrote `Private Sub PropertyPage_SelectionChanged()`; the boxes showed `PropertyPage` and `SelectionChanged` |
| none | the same | `Text1` (End) | wrote `Private Sub Text1_Change()`; the boxes showed `Text1` and `Change` |
| `PropertyPage_Paint`, then `PropertyPage_Click`, each holding a comment | | `PropertyPage` | opened `PropertyPage_Click`, the boxes showing `PropertyPage` and `Click`; nothing written |

Each written procedure's body was an empty line, then `End Sub`.

**The Procedure box,** with `PropertyPage` chosen, listed 24 events: `ApplyChanges`, `Click`, `DblClick`, `DragDrop`,
`DragOver`, `EditProperty`, `GotFocus`, `Initialize`, `KeyDown`, `KeyPress`, `KeyUp`, `LostFocus`, `MouseDown`,
`MouseMove`, `MouseUp`, `OLECompleteDrag`, `OLEDragDrop`, `OLEDragOver`, `OLEGiveFeedback`, `OLESetData`,
`OLEStartDrag`, `Paint`, `SelectionChanged`, `Terminate`. Their declarations are in
`a-usercontrols-and-a-propertypages-own-events.md`.

**What the rows settle:**
- **A PropertyPage's Object box leaves out Line and Shape,** as a form's and a UserControl's do.
- **Choosing the root writes its designer double-click event,** SelectionChanged (#1632), and a control writes its own,
  as on a form, a UserControl and an MDIForm.
- **A root with event procedures opens the first by name:** Click, though Paint comes first in the file.

**Not measured:** whether the root sorts among the controls or always comes first. Here `PropertyPage` is both first
and in its place by name; a control named, say, `Alpha1` would tell them apart. A UserControl's root sorts among its
controls.

**In HexIDE.** #6261.
