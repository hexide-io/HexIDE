## A UserControl's and a PropertyPage's own events (2026-10-24, #1632, design-time, IDE, release build and SP6)

**The question.** HexIDE's designer wrote `Form_Load` for a double-click on any designer's background, a UserControl's
and a PropertyPage's included. The code window offered a root a form's five events, Click, DblClick and the mouse
three. Which procedure does VB6's double-click write for each root, and which events does each offer?

**The probe.** The IDE, in the guest's console session through the agent, on both builds:
- the release build, VB6.EXE 6.00.8176;
- SP6, VB6.EXE 6.00.9782 with VBA6.DLL 6.0.9782.

`probe.vbp` is an ActiveX Control project (`Type=Control`) holding one root, read from its file:
`UserControl1.ctl`, or `PropertyPage1.pag` with `Attribute VB_Exposed = False`. The steps:
1. The designer was opened from the Project window, as in "What VB6's Properties window shows a position in".
2. The real pointer double-clicked the middle of the root's surface. That is the window of class
   `ThunderUserControl` or `ThunderPropertyPage`.
3. The code window's Object and Procedure boxes were read with `CB_GETLBTEXT`. The Procedure box is filled only when
   its button is clicked, so it was clicked with the real pointer before it was read.
4. Ctrl+S saved, and the saved file was read.

A second run on SP6 chose every event in the Procedure box in turn and saved, so that every stub VB6 writes is in the
file.

**The double-click.**

| Root | Object box | Procedure box | The saved file gained |
|---|---|---|---|
| UserControl | `UserControl` | `Initialize` | `Private Sub UserControl_Initialize()`, a blank line, `End Sub` |
| PropertyPage | `PropertyPage` | `SelectionChanged` | `Private Sub PropertyPage_SelectionChanged()`, a blank line, `End Sub` |

**The events, in the Procedure box's order, with the arguments VB6's stubs declare.** A UserControl offers 35:

| Event | Arguments | Event | Arguments |
|---|---|---|---|
| AccessKeyPress | `KeyAscii As Integer` | KeyUp | `KeyCode As Integer, Shift As Integer` |
| AmbientChanged | `PropertyName As String` | LostFocus | |
| AsyncReadComplete | `AsyncProp As AsyncProperty` | MouseDown | `Button As Integer, Shift As Integer, X As Single, Y As Single` |
| AsyncReadProgress | `AsyncProp As AsyncProperty` | MouseMove | the same |
| Click | | MouseUp | the same |
| DblClick | | OLECompleteDrag | `Effect As Long` |
| DragDrop | `Source As Control, X As Single, Y As Single` | OLEDragDrop | `Data As DataObject, Effect As Long, Button As Integer, Shift As Integer, X As Single, Y As Single` |
| DragOver | `Source As Control, X As Single, Y As Single, State As Integer` | OLEDragOver | as OLEDragDrop, then `State As Integer` |
| EnterFocus | | OLEGiveFeedback | `Effect As Long, DefaultCursors As Boolean` |
| ExitFocus | | OLESetData | `Data As DataObject, DataFormat As Integer` |
| GetDataMember | `DataMember As String, Data As Object` | OLEStartDrag | `Data As DataObject, AllowedEffects As Long` |
| GotFocus | | Paint | |
| Hide | | ReadProperties | `PropBag As PropertyBag` |
| HitTest | `X As Single, Y As Single, HitResult As Integer` | Resize | |
| Initialize | | Show | |
| InitProperties | | Terminate | |
| KeyDown | `KeyCode As Integer, Shift As Integer` | WriteProperties | `PropBag As PropertyBag` |
| KeyPress | `KeyAscii As Integer` | | |

A PropertyPage offers 24. The 21 it shares with a UserControl have the same arguments: Click, DblClick, DragDrop,
DragOver, GotFocus, Initialize, KeyDown, KeyPress, KeyUp, LostFocus, MouseDown, MouseMove, MouseUp, the six OLE events,
Paint and Terminate. Its three of its own are `ApplyChanges()`, `EditProperty(PropertyName As String)` and
`SelectionChanged()`.

**What it shows:**
- **A double-click on a designer's background writes the root's own event:** Initialize for a UserControl and
  SelectionChanged for a PropertyPage, as a form's writes Load (#1532). Neither root has a Load.
- **Each root has events of its own,** 35 and 24, and neither has a form's Activate, Deactivate, Load, QueryUnload or
  Unload.
- **Release and SP6 agree** on all of it: the double-click, both lists, and the save below.

**And something the save did besides.** The PropertyPage's save rewrote `Attribute VB_Exposed = False` as `True`, on
both builds. The UserControl's kept `False`. That is #1661.

**In HexIDE (#1632):**
- `UserControlRootClass` and `PropertyPageRootClass` carry the events above, in that order and with those arguments.
  The code window offers them for the root and writes their stubs as VB6 does.
- A double-click on the background writes the root's own procedure: `Form_Load`, `UserControl_Initialize` or
  `PropertyPage_SelectionChanged`.
- The code window lists a root under its own name (#937), so a stub chosen there is `UserControl1_Initialize` where
  VB6 writes `UserControl_Initialize`. The double-click writes VB6's name.
- None of these events is raised yet. HexIDE has no UserControl run time: `docs/MISSING_LANGUAGE.md` records
  `UserControl` and `Ambient` as undefined names.


## A PropertyPage's VB_Exposed, saved without an edit (2026-11-21, #1661, design-time, IDE, SP6)

**The question.** The section above found a PropertyPage's save rewriting `VB_Exposed = False` as `True` after a
double-click had added a procedure. Is the edit needed?

**The probe.** VB6.EXE 6.00.9782 (SP6) in a clone of the oracle VM, on its console. A project, `Type=Control` with the
stdole2 reference and `Startup="(None)"`, held only `PropertyPage1.pag`, written by hand with
`Attribute VB_Exposed = False`. The steps:
1. Open the project, select the page in the Project window, and open its designer with Shift+F7.
2. Press Ctrl+S with nothing changed. The `.pag` was 473 bytes, and it read `Attribute VB_Exposed = True`.
3. Double-click the page. That added `Private Sub PropertyPage_SelectionChanged()`.
4. Press Ctrl+S. The `.pag` was 529 bytes, still `VB_Exposed = True`.

The other four `Attribute` lines (`VB_Name`, `VB_GlobalNameSpace = False`, `VB_Creatable = True` and
`VB_PredeclaredId = False`) were as written both times.

**So the edit isn't needed.** Any save of a PropertyPage in a Control project writes `VB_Exposed = True`.

### Not measured

- **A PropertyPage in another project type,** such as an ActiveX DLL.
- **A page that was never opened in its designer,** saved through File > Save Project.

## An MDIForm's root in the code window, and its Properties window (2026-11-30, #5887, design-time, IDE, SP6)

**The question.** Two things about an MDIForm's root were unknown:
- **The code window.** HexIDE listed a root by its kind only for a Form and a UserControl, and listed any other root
  under its Name. What does VB6's Object box list for an MDIForm's root?
- **The Properties window.** HexIDE gave an MDIForm an Index row, which it gives no other root. Does VB6?

**The probe.** SP6 (VB6.EXE 6.00.9782), in the guest's console session through the agent. Four projects, each
opened from its `.vbp`, and in each the code window of the Project window's last item (Ctrl+R, End, F7):
- an MDIForm: `MDIForm1.frm` alone in a Standard EXE, with `Startup="MDIForm1"`;
- a PropertyPage: `GaugeGeneral.pag`, listed after a UserControl in an ActiveX Control project;
- two controls: `Form1.frm` holding one CommandButton, and a UserControl alone.

The steps:
1. The real pointer clicked the Object box's arrow. Before the click, `CB_GETCOUNT` read one item, `(General)`. The
   box is filled when it drops.
2. Its items were read with `CB_GETLBTEXT`, and End and Enter chose the last one.
3. Both boxes were read again, and the code was copied with Ctrl+A and Ctrl+C.
4. **For the MDIForm:** Shift+F7, F4 and Home, then Down 9 and Down 8, with a screenshot after each. A separate run
   took screenshots of the list's top and of its end. The selected row is named in the description pane. The
   property list is owner-drawn, so `LB_GETCOUNT` reads its rows but `LB_GETTEXT` doesn't read their names.
5. **The control for step 4:** the CommandButton, selected with Tab from its form, then F4, Home and Down 15.

**The Object box.**

| Root | The Object box, dropped | Chosen with End and Enter | The code gained |
|---|---|---|---|
| MDIForm | `(General)`, `MDIForm` | `MDIForm`, `Load` | `Private Sub MDIForm_Load()`, a blank line, `End Sub` |
| PropertyPage | `(General)`, `PropertyPage` | `PropertyPage`, `SelectionChanged` | `Private Sub PropertyPage_SelectionChanged()`, a blank line, `End Sub` |
| Form, with one CommandButton (control) | `(General)`, `Command1`, `Form` | `Form`, `Load` | `Private Sub Form_Load()`, a blank line, `End Sub` |
| UserControl (control) | `(General)`, `UserControl` | `UserControl`, `Initialize` | `Private Sub UserControl_Initialize()`, a blank line, `End Sub` |

The PropertyPage and UserControl rows agree with the double-click table at the top of this page, reached here through
the Object box instead. Every root is listed by its kind, never by its Name.

**The Properties window.**
- **An MDIForm lists 27 rows and no Index.** Read in screenshots, they are:
  - `(Name)`, `Appearance`, `AutoShowChildren`, `BackColor`, `Caption`, `Enabled`, `Height`, `HelpContextID`, `Icon`;
  - `Left`, `LinkMode`, `LinkTopic`, `MouseIcon`, `MousePointer`, `Moveable`, `NegotiateToolbars`, `OLEDropMode`, `Picture`;
  - `RightToLeft`, `ScrollBars`, `StartUpPosition`, `Tag`, `Top`, `Visible`, `WhatsThisHelp`, `Width`, `WindowState`.

  The name column cuts off the last letter of `AutoShowChildren` and of `NegotiateToolbars`. `Icon` is followed
  directly by `Left`.
- **The control: the CommandButton lists 33 rows,** with `Index` at row 16, after `HelpContextID`. Its description
  reads "Returns/sets the number identifying a control in a control array."

**HexIDE at the time** (main at `2cdb6ae68`):
- Its code window listed a PropertyPage's or an MDIForm's root under its Name, and an event chosen there would be
  written under that Name (#5895).
- Its Properties window gave an MDIForm an Index row (#5887).

**Not measured:**
- the release build;
- a double-click on an MDIForm's background, which is still on
  [the double-click page's](the-procedure-a-designer-double-click-writes-for-each-control.md) list;
- whether a Form's root lists an Index row. For a UserControl's and a PropertyPage's rows, see
  [What VB6's Properties window lists for a UserControl and a PropertyPage](what-vb6s-properties-window-lists-for-a-usercontrol-and-a-propertypage.md).
