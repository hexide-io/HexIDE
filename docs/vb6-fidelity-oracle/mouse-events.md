## Mouse events (2026-10-14, #974)

Which controls raise MouseDown, MouseUp and MouseMove, in what order against Click, and with what Button, Shift, X and
Y? The list of controls is read from VB6.OLB's event interfaces with `scripts/dump-typelib-members.ps1`:

| Class | VB6 |
|---|---|
| CommandButton, CheckBox, DirListBox | Click, MouseDown, MouseUp, MouseMove |
| Label, TextBox, PictureBox, Frame, OptionButton, Image, ListBox, FileListBox, Form | Click, DblClick, MouseDown, MouseUp, MouseMove |
| ComboBox | Click, DblClick |
| HScrollBar, VScrollBar, Shape, Line, Timer, DriveListBox | none of the five |

The rest was measured by sending each window synthetic messages with `SendMessage`, from a Timer, in compiled
projects run headless: four projects, each native and p-code, all agreeing. Form1 is a twips form unless the row
says otherwise, and holds Command1 (Left 240, Top 240), Label1, Text1, Check1 and a Label array `lblCell(0)`. Each
handler logs its arguments in the order `Button Shift X Y`.

| Sent | VB6 |
|---|---|
| `WM_LBUTTONDOWN`, `WM_LBUTTONUP` to Command1 at client (10, 5) | MouseDown `1 0 150 75`, **Click**, MouseUp `1 0 150 75` |
| the same with the right button, and the middle | MouseDown and MouseUp with Button `2`, and `4`; no Click |
| the left pair with `MK_SHIFT` in wParam, and with `MK_CONTROL` | Shift `0` both times, and Click as for a plain press |
| `WM_MOUSEMOVE` to Command1, wParam 0 at (12, 6), then `MK_LBUTTON` at (13, 7) | MouseMove `0 0 180 90`, then `0 0 195 105` |
| the left pair to Text1 at client (10, 5) | MouseDown, MouseUp, **then** Click |
| the left pair to Check1 at client (10, 5) | MouseDown, Click, MouseUp; `Value` is then 1 |
| the left pair to the form at (21, 83), over the windowless Label1 (Left 240, Top 1200) | Label1 MouseDown and MouseUp `1 0 75 45`; no Click, and nothing on the form |
| the left pair to the form at (300, 10), over no control | Form MouseDown and MouseUp `1 0 4500 150`; no Click |
| the left pair over `lblCell(0)` | lblCell MouseDown and MouseUp with Index `0` first, then `1 0 75 45` |
| down, up, `WM_LBUTTONDBLCLK`, up, over Label1 | MouseDown, MouseUp, DblClick, MouseUp: the second press raises no MouseDown |
| all of the above on a form whose .frm says `ScaleMode = 3` | the same twips for every control (Command1 still `150 75`); the form's own `300 10` |

Where each control's client area starts inside its window, which is the origin of its X and Y, read with
`GetWindowRect`, `GetClientRect` and `ClientToScreen` after `Show`:

| Control | VB6 |
|---|---|
| TextBox, 3-D and bordered (the default) | window 81x33, client 77x29, origin +2,+2 |
| TextBox, flat; TextBox with no border | client = window, origin +0,+0 |
| ListBox, 3-D | window 81x43, client 77x39, origin +2,+2 |
| PictureBox, 3-D | window 81x49, client 77x45, origin +2,+2 |
| CommandButton, CheckBox, OptionButton, Frame | client = window, origin +0,+0 |

**The lists, with a real mouse (2026-12-23, #8228, `/make`, native and p-code, SP6).** A move and a click 300, 150 twips from each control's Left and Top gave its MouseMove, MouseDown and
MouseUp these X and Y:

| Control | `Appearance` 1, 3-D | `Appearance` 0, flat |
|---|---|---|
| ListBox | 270, 120: 2 pixels in | 285, 135: 1 pixel in |
| DirListBox | 270, 120 | 285, 135 |
| **FileListBox** | **255, 105: 3 pixels in** | 285, 135 |
| DriveListBox | it has no mouse events | none |

A flat TextBox counts from its corner, so a flat list isn't like one. HexIDE took a flat ListBox to be, and the two file lists to count from the corner as well.

And whether a control with no handlers passes the event to what contains it:

| Sent | VB6 |
|---|---|
| the left pair to the form at (94, 74), near the far corner of an Image with no picture (Left 240, Top 240, 1200 x 900) | Image1 MouseDown and MouseUp `1 1170 870`; no Click |
| the left pair over Label2, which has no handlers | nothing, on the Label or the form |
| the left pair to Frame1 over Image2, which has no handlers, inside it | nothing, on the Image or the Frame |
| the left pair to Frame1 at client (140, 60), over no control | Frame1 MouseDown and MouseUp `1 2100 900` |

What these show:
- **A CommandButton and a CheckBox raise Click between MouseDown and MouseUp.** The obvious order, and the one #974
  suggested, is MouseDown, MouseUp, then Click. That is what a TextBox does, not a button.
- **A control's X and Y are twips from its client origin, whatever the ScaleMode around it.** That differs from its
  Left and Top, which follow the container's ScaleMode (*A control's position at run time*). Only an object with a
  ScaleMode of its own, the form here, reports in it.
- **Button is 1, 2 or 4.** On MouseMove it is the buttons held, but VB6 reads those from the mouse, not the message:
  `MK_LBUTTON` in wParam gave 0. Shift is read from the keyboard the same way, so `MK_SHIFT` gave 0, and the mask itself
  (VB6.OLB's `vbShiftMask` 1, `vbCtrlMask` 2, `vbAltMask` 4) could not be measured from synthetic messages.
- **An Image with no picture takes the mouse across its whole rectangle.**
- **An event a control does not handle is not passed to its container**, for the form and for a Frame alike.

What resisted explanation: synthetic messages raise no Click on a windowless Label, an Image, a PictureBox or the
form, though each has one, while a TextBox's Click comes. That repeats the PictureBox row under *A form-based game's
runtime surface*. It is most likely how VB6 synthesises Click for those, from the real cursor or capture, so where
Click falls among their mouse events is still to be measured with real input on the interactive desktop. Measured
since: *A click with real input* below (#1364).

### HexIDE

Before #974, no control raised MouseDown, MouseUp or MouseMove, and the code window did not offer them.

Since #974, the controls HexIDE has that VB6 gives the events raise them: CommandButton, Label, TextBox, PictureBox,
Frame, CheckBox, OptionButton, Image, ListBox, and the form from its client area. Their order against Click is set
by registration: MouseUp follows the Click a Button raises on release, and comes before the Click HexIDE raises on
release for the rest. Under the IDE's debugger that order holds only because the second of two events from one
release waits for the first (*One handler at a time*, #766); before that, the first yielded its time slice and the
second overtook it. A move that waits behind a running handler is coalesced into a move at the back of the queue. X and Y are the whole pixel under the pointer, from the client origin (2 pixels in for a 3-D
TextBox or ListBox, and a PictureBox's inside its border), in twips, or in the form's or PictureBox's own ScaleMode;
one HexIDE cannot convert (User, centimetres, millimetres) is refused as the run's error, naming #990. An Image is
hit-tested across its whole rectangle, and gains Click too. A handler that does not exist is skipped before
dispatch, so MouseMove costs nothing where nobody handles it. Pinned in `MouseEventTests`, with real headless pointer
input, from every row above that HexIDE can reach.

What it still does not do:
- **DblClick** is raised by nothing (#1031). Since #1031 it is: *A click with real input* below.
- **The form's own Click** is raised by nothing, as before. Since #1364 it is: *A click with real input* below.
- **Shift's mask and MouseMove's buttons** are taken from the pointer event, which is where they live in Avalonia;
  VB6 takes them from the device, which is the same thing for real input.
- **A press on a 3-D TextBox's or ListBox's 2-pixel border** reaches the control in HexIDE with a negative X or Y,
  where VB6 sends the border no mouse message at all.


### A transparent Label takes the pointer across its whole rectangle (2026-11-19, #4966, SP6)

**The probe.**
- **The software:** VB6 SP6 6.00.9782 and MSVBVM60 6.00.9848, at 15 twips a pixel.
- **The form:** twips, 6000 by 4500. Image1, with no picture, covers 3900 by 2700 from the origin, sent to the back
  with `ZOrder 1`. Over it are three Labels, each 900 twips square:
  - LblPlain: transparent, with no border and no caption;
  - LblBordered: transparent and Fixed Single, as a game's grid cell is;
  - LblOpaque: opaque and Fixed Single.
  
  A fourth, LblFormTransparent, is transparent with no border, over the form clear of Image1.
- **The input:** a Timer moved the real cursor with `SetCursorPos` every 400 ms. The program ran in the guest's
  interactive console session, started as a scheduled task. Every MouseMove handler logged its name, X and Y.
- **The builds:** `/make` as native code and as p-code. The two logged the same lines.

| Cursor | VB6 |
|---|---|
| on the form, clear of every control | Form MouseMove `4995 1995` |
| on Image1, clear of the Labels | Image1 MouseMove `600 1995` |
| LblPlain's centre, then 5 pixels further in | LblPlain MouseMove `450 450`, then `525 525` |
| LblBordered's centre, 5 pixels further in, then 1 pixel inside its left edge | LblBordered MouseMove `450 450`, `525 525`, then `15 450` |
| LblOpaque's centre | LblOpaque MouseMove `450 450` |
| LblFormTransparent's centre, then 5 pixels further in | LblFormTransparent MouseMove `450 450`, then `525 525` |

No other control raised MouseMove: neither Image1 under a Label, nor the form under LblFormTransparent. 5000 twips is
pixel 333, so it reads back as 4995.

**A transparent Label takes the mouse across its whole rectangle,** as an opaque Label does, and as an Image with no
picture does above. A border, a caption or what lies beneath makes no difference.

**HexIDE, before #4966:** a transparent Label drew nothing, and Avalonia hit-tests what a control draws. So only its
border took the pointer, and the control beneath raised MouseMove for the rest. A game's grid of such Labels over a
background Image put out its hover light whenever the pointer moved inside a cell, because the Image's MouseMove
put it out. **Since #4966** a Label is hit-tested across its whole rectangle, as an Image has been since #974.
`LabelHitTestTests` pins every row above, at a scaling of 1 and of 1.5.

### A press on a control's border raises nothing (2026-12-25, #8069, `/make`, native and p-code, SP6)

**The question.** The section above read where each control's client area starts, and #8069 reasoned from it that a press on the border raises no event.
Does it, and does the control take the focus from it?

**The probe.** VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run unelevated on a Windows 10 guest's console on
2026-12-25 (hexide-vb6), en-GB, 96 DPI. Real presses, with `mouse_event`, at pixels counted from the
corner of each control's window. Before each one the focus was put on another TextBox. Every control is 1500 by 1200 twips, 100 by 80 pixels.
Native and p-code logged the same lines.

A left press and release in one place. The numbers are X and Y in twips; "nothing" means no MouseDown, MouseUp, Click or GotFocus:

| Control | 0, 0 | 1, 1 | 2, 2 | 3, 3 | 10, 10 | the last pixel across; and down |
|---|---|---|---|---|---|---|
| TextBox, 3-D | nothing | nothing | 0, 0 | 15, 15 | 120, 120 | nothing; nothing |
| TextBox, 3-D, multi-line with a scroll bar | nothing | nothing | 0, 0 | 15, 15 | 120, 120 | nothing; nothing |
| TextBox, flat | **0, 0** | 15, 15 | 30, 30 | 45, 45 | 150, 150 | **1485, 150; 150, 1185** |
| ListBox, 3-D | nothing | nothing | 0, 0 | 15, 15 | 120, 120 | nothing; nothing |
| ListBox, flat | nothing | 0, 0 | 15, 15 | 30, 30 | 135, 135 | nothing; nothing |
| PictureBox, 3-D | nothing | nothing | 0, 0 | 15, 15 | 120, 120 | nothing; nothing |
| PictureBox, flat | nothing | 0, 0 | 15, 15 | 30, 30 | 135, 135 | nothing; nothing |
| DirListBox, 3-D | nothing | nothing | 0, 0 | 15, 15 | 120, 120 | nothing; nothing |
| FileListBox, 3-D | nothing | nothing | **nothing** | 0, 0 | 105, 105 | nothing; nothing |
| UserControl, `BorderStyle = 1` | nothing | nothing | 0, 0 | not asked | 120, 120 | not asked |

- **A press on the border raises nothing, and the control doesn't take the focus.** Where a cell above has numbers, the control took it.
- **The border is what lies outside the client area:** 2 pixels in 3-D, 1 for a flat ListBox or PictureBox, 3 for a 3-D FileListBox.
  `WM_NCHITTEST` answered 18, a border, at every "nothing" and 1, the client area, everywhere else (not read for
  the UserControl).
- **A flat TextBox has no border to press.** Its line is drawn inside its client area, so 0, 0 counts.
  (discriminating: TextBox, flat; rules out one pixel for every flat control)

**A press that starts or ends on the border:**

| Pressed at 1, 1 and let go at 20, 20 | Pressed at 20, 20 and let go at 1, 1 |
|---|---|
| each 3-D control but the FileListBox: **MouseUp alone,** 270, 270, and the focus stays | MouseDown 270, 270 and GotFocus, then MouseUp **-15, -15**. Click came too, except from the empty ListBox |
| FileListBox, 3-D: MouseUp alone, 255, 255 | MouseDown 255, 255, GotFocus, Click, MouseUp **-30, -30** |
| flat ListBox and PictureBox: a press at 0, 0 of the client area | MouseUp 0, 0 |

- **A negative X or Y is right for a press that began inside.** The mouse is captured then, so the release counts from the client area
  wherever it is. What VB6 never gives is a MouseDown with one. (scope: the rows above)
- **A press on the border isn't captured,** so a release inside comes as a MouseUp with no MouseDown before it.

**Also:**

| | VB6 |
|---|---|
| the right button at 1, 1, on a ListBox, PictureBox, DirListBox, FileListBox or UserControl | nothing |
| the right button at 10, 10, on a ListBox, DirListBox or FileListBox | MouseDown and MouseUp with Button 2, no Click, and the focus stays where it was |
| the right button at 10, 10, on a PictureBox | MouseDown 2, GotFocus, MouseUp 2, Click |
| the right button at 10, 10, on a UserControl | MouseDown 2, MouseUp 2, Click, and the focus stays |
| the pointer moved to 1, 1 from outside, on the five 3-D controls | no MouseMove |
| the pointer moved to 10, 10 | MouseMove 120, 120, or 105, 105 for the FileListBox |
| a click on a TextBox's vertical scroll bar | nothing, and the focus stays |
| a click on a ListBox's vertical scroll bar | Scroll, no mouse event, and the focus stays |

**What went wrong on the way.** In the first run a press at 2, 2 on the UserControl came right after one at 1, 1 and raised only MouseUp. Windows
had taken the two for a double click, though the first was on the border. Presses 700 ms apart gave the row above. The run's click on the
ListBox's scroll bar let the button go only after `DoEvents`, and gave the ListBox a MouseDown and the focus in p-code, and hung in native code.
The row above had the release already queued. So what a held press on a scroll bar raises isn't settled here.

**Not measured:** a double click on the border; a press on a ComboBox's or DriveListBox's border; a press held on a scroll bar; a RichTextBox.

**In HexIDE,** by #8069, run on main on 2026-12-23: a press 1 pixel in from the corner of a 3-D TextBox, ListBox or PictureBox raises MouseDown and
MouseUp at -15, -15.
