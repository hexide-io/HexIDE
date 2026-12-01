## What VB6's Properties window shows a position in (2026-10-23, #1636, design-time, IDE)

**The question.** HexIDE's Properties window showed every Left, Top, Width and Height as the model's pixels: a new
PropertyPage read Height 240 and Width 320 where VB6's read 3600 and 4800. What unit does VB6's window use? The run time
reads a position in its container's ScaleMode (#933). Does the window do the same, and what does it show for a form's own
size, which at run time includes its frame (#1072)?

**The probes.** VB6.EXE 6.00.8176, the IDE, in the guest's console session through the agent, the same rig as #1585's.
Each project was opened in the IDE; each form's designer was opened from the Project window (Ctrl+R, Home, Down, then
Right twice, which reaches the first form whether or not the Forms folder is expanded, and Down for the next); then F4.
For each object in the Properties window's object box, the object was selected as a user's choice there selects it:
`CB_SETCURSEL` to its index, then `WM_COMMAND` with `CBN_SELCHANGE` to the box's parent. The list was then captured as
#1585's was, scrolled with `LB_SETTOPINDEX`, eight rows at a time, on its Alphabetic tab. Every form had the same client
rectangle in its file: `ClientLeft = 60`, `ClientTop = 450`, `ClientWidth = 4680` and `ClientHeight = 3090`.

**A control's position, in its container's ScaleMode.** Two forms. Form1's ScaleMode is twips, and it holds Text1 and a
PictureBox whose ScaleMode is 3, pixels, holding Text3. Form2's ScaleMode is pixels, and it holds Text5, and a Frame
holding Text6. The file's values are twips in every case:

| Object | In | File's Left, Top, Width, Height | Properties window |
|---|---|---|---|
| Text1 | a twips form | 120, 120, 1215, 495 | 120, 120, 1215, 495 |
| Picture1 | a twips form | 120, 840, 2400, 1500 | 120, 840, 2400, 1500 |
| Text3 | a pixel PictureBox | 150, 75, 1215, 285 | **10, 5, 81, 19** |
| Text5 | a pixel form | 120, 120, 1215, 495 | **8, 8, 81, 33** |
| Frame2 | a pixel form | 2640, 840, 1800, 1500 | **176, 56, 120, 100** |
| Text6 | a Frame on a pixel form | 240, 360, 1215, 285 | 240, 360, 1215, 285 |

**The other scales.** Each form below holds Text1 at 1200, 600, 1215, 495 in twips. The User form's ScaleLeft is 100,
ScaleTop 50, ScaleWidth 1000 and ScaleHeight 500. The PictureBox is 2400 by 1500 twips, has a User scale of ScaleLeft 10,
ScaleTop 5, ScaleWidth 1000 and ScaleHeight 500, and holds Text1 at 300, 150, 1215, 285. The About Dialog row is VB6's own
`About Dialog.frm` from its Template tree: a User scale of 5380.766 by 2453.724 over a 5730 by 3555 client, with
`cmdOK` at 4245, 2625, 1260, 345.

| Container | Properties window |
|---|---|
| a User-scale form | 356.41, 147.087, 259.615, 80.097 |
| a centimetre form | 2.117, 1.058, 2.143, 0.873 |
| a millimetre form | 21.167, 10.583, 21.431, 8.731 |
| VB6's About Dialog, `cmdOK` | 3986.274, 1811.822, 1183.205, 238.125 |
| a User-scale PictureBox, the default 3D Fixed Single border | 138.205, 57.083, 519.231, 98.958 |
| the same with `BorderStyle = 0` | 135, 55, 506.25, 95 |

**A form's own position.** One form for each BorderStyle, one Fixed Single with no control box and no caption, and one
with a menu:

| Form | Left, Top | Width, Height |
|---|---|---|
| 2 Sizable (both forms above, whatever their ScaleMode) | -60, -15 | 4920, 3675 |
| 0 None | 60, 450 | 4680, 3090 |
| 1 Fixed Single | 15, 60 | 4770, 3525 |
| 3 Fixed Dialog | 15, 60 | 4770, 3525 |
| 4 Fixed ToolWindow | 15, 60 | 4770, 3525 |
| 5 Sizable ToolWindow | -60, -15 | 4920, 3675 |
| 1 Fixed Single, `ControlBox = 0`, `Caption = ""` | 45, 435 | 4710, 3120 |
| 2 Sizable, with a menu | **105, 105** | 4920, 3975 |

**What it shows:**
- **A control's position is in its container's ScaleMode**, the rule a running program reads it by (#933). It is the
  form's for a control on the form, a PictureBox's inside it, and twips inside a Frame, which has no ScaleMode, even on a
  pixel form. A Frame's own position is in its form's ScaleMode.
- **A User scale maps the container's client area onto ScaleLeft, ScaleTop, ScaleWidth and ScaleHeight.** Text1's 1200
  twips is 100 + 1200 × 1000 / 4680 = 356.41, and its width 1215 × 1000 / 4680 = 259.615. A PictureBox's client area is
  inside its border. The default border takes 60 twips off each way: 300 twips is 10 + 300 × 1000 / 2340 = 138.205.
  BorderStyle 0 takes nothing: 10 + 300 × 1000 / 2400 = 135.
- **Centimetres and millimetres are 1440 / 2.54 and 1440 / 25.4 twips to the unit** at the window's precision. The run
  time's centimetre reading, 0.2116669 for 120 twips where that factor gives 0.2116667 (#933), differs below it.
- **A value that isn't whole shows three decimals at most**: 356.41, 147.087, 3986.274. Not seven significant digits, as
  a Single prints.
- **A form's own Width and Height are twips whatever its ScaleMode, and are its client size plus its frame.** That frame
  is the one a running form has on the themed desktop (`FormFrame`, #1072): 240 across and 585 down for a Sizable form or
  a Sizable ToolWindow; 90 and 435 for the fixed styles; 30 and 30 for a Fixed Single with no caption bar; none for
  None; and 300 more down for a menu. "Me.Width and Me.Height" earlier in this file read 4800 and 3495 for this client
  area, 120 and 405 more. That is not a contradiction: that row is a session-0 EXE, which is unthemed, as `FormFrame`
  records.
- **A form's Left and Top are its client's less the frame's left and top edges**: ClientLeft less half the border across,
  and ClientTop less the rest of the frame down. For a Sizable form that is 60 − 120 = −60 and 450 − 465 = −15. Nine of the
  ten forms fit.
- **Measured and not explained: the form with a menu read Left 105 and Top 105**, where that rule gives −60 and −315. Its
  Width and Height fit the frame. One guess is that VB6 places the designer window itself when the form's own Top would
  put its menu above the designer's area. It was not measured.
- A UserControl's Width and Height, in #1585's capture, are its client area, 4800 and 3600, since it has no frame.

**Not measured:** whether a value typed into the window is rounded to whole twips, as an assignment at run time is.

### In HexIDE (#1636)

- **The Properties window shows each position as VB6's does**, through `DesignPositions`:
  - a control's in its container's ScaleMode, User, centimetres and millimetres included;
  - a form's own size with the frame `FormFrame` gives a running form;
  - a UserControl's and PropertyPage's with none;
  - three decimals at most.

  A value typed in is in the same units, and is rounded to whole twips, half to even, as the run time rounds an
  assignment.
- **`get_form_controls`' rows and `set_control_property` follow the window**, as #923 has them, and each row's note
  names its unit. The summary's `left`, `top`, `width` and `height`, `add_control` and `move_control` stay in pixels, and
  say so.
- **Not followed: the menu form's Left and Top.** HexIDE shows the rule's −60 and −315.
- **Not followed: the toolbar's position and size readout**, which still shows pixels. VB6's wasn't measured (#1641).


## The designer's arrow keys, and the toolbar's position readout (2026-11-21, #6, #1641, design-time, IDE, SP6)

**The probe.** VB6.EXE 6.00.9782 (SP6) in a clone of the oracle VM, driven on its console through Hyper-V's
synthetic keyboard and mouse, with the screen read from the host's framebuffer. The toolbar's readout is drawn on a
command bar, not held as window text, so it was read from the captures.
- **The twips form:** Command1 at 240, 240, 1215 × 495 among other buttons, with the default grid (120 twips) and
  Align Controls to Grid on. Command1 was clicked to select it, then each key was pressed once.
- **The second form:** ScaleMode 3 (Pixel), holding Command1 at 255, 255 twips, 1215 × 495, and Text1 at 247, 964
  twips, 1215 × 383. A `.frm` holds positions in twips whatever the ScaleMode.

**The arrow keys (#6), with Command1 selected:**

| Key | Readout after it | So |
|---|---|---|
| (clicked) | `240, 240` and `1215 x 495` | |
| Ctrl+Right | `255, 240` | moved 15 twips, one pixel |
| Ctrl+Right | `270, 240` | |
| Ctrl+Down | `270, 255` | |
| Ctrl+Left | `255, 255` | |
| Shift+Right | `1230 x 495` | one pixel wider |
| Shift+Down | `1230 x 510` | one pixel taller |
| Right | `1680, 240`, Command2 | selected the control to the right |
| Down | `1680, 960`, Command5 | selected the control below |
| Tab | Frame1 | the next control in TabIndex order |

The save afterwards read Command1 at Left 255, Top 255, Width 1230 and Height 510.
- **Ctrl+arrow moves the selection by one pixel,** not by the grid, although Align Controls to Grid was on.
  **Overturned on 2026-12-01** (below): that probe didn't read the setting, and these rows were taken with the grid off.
- **Shift+arrow resizes it by one pixel.**
- **A plain arrow moves no control.** It selects the nearest control in that direction.

**The readout (#1641):**

| Selected | Readout |
|---|---|
| Command1, on the twips form | `240, 240` and `1215 x 495` |
| Command1, on the ScaleMode 3 form | `17, 17` and `81 x 33` |
| Text1, on the ScaleMode 3 form | `16.467, 64.267` and `81 x 25.53` |
| The form itself, either form | `-60, -120` and `6840 x 4785` |

- **A control's readout is in its container's ScaleMode,** as the Properties window is (see above).
- **A value that isn't whole shows its decimals.** The Properties window showed Text1's Left as 16.467 and Height as
  25.533, while the readout showed the height as `25.53`. Why the readout drops a digit there wasn't established.
- **A form's readout is its outer size in twips.** Both forms had a 6600 × 4200 client area, and the readout showed
  `6840 x 4785`, the frame included, on the pixel form too. Why its position reads `-60, -120` wasn't established.

**What was overturned.** #6 described VB6's keyboard nudge as moving the selection one grid step with the arrow keys.
In VB6 the plain arrows select another control, and Ctrl+arrow moves one pixel.

### Not measured

- **Several controls selected,** for both the arrow keys and the readout.
- **Ctrl+arrow with Align Controls to Grid off,** or with a grid of another size.
- **A container other than the form,** such as a control in a Frame.
- **A DPI other than 96.**

## Ctrl+arrow and Shift+arrow with Align Controls to Grid on and off, on a selection, a Frame and a Line (2026-12-01, #6, design-time, IDE, SP6)

**The question.** The section above measured Ctrl+arrow and Shift+arrow on one control. A designer that implements
them must also decide what Align Controls to Grid changes, and what happens with several controls selected, a control
in a Frame, a Line, the form, the container's edge, a shrink past nothing, and Undo.

**The probe.** VB6.EXE 6.00.9782 (SP6) in a clone of the oracle VM at 96 dpi, driven on its console. Each case was a
fresh vb6.exe opening one form, `Shift+F7`, a click to select (Ctrl+click to add), the keys, and `Ctrl+S`. The values
are from the saved `.frm`.
- **The options:** before each case the driver set `AlignToGrid`, `GridWidth` and `GridHeight` under
  `HKCU\Software\Microsoft\Visual Basic\6.0`, logged them, and put them back afterwards. With `AlignToGrid` set to 1,
  the Options dialog's General tab showed Align Controls to Grid checked; with 0, unchecked.
- **The form:** a 4800 × 3600-twip client holding Command1 at 240, 240, 1215 × 495; Command2 at 1680, 240; Frame1 at
  240, 1200 holding Check1 at 240, 480; Text1; Command3 at 0, 2700; Label1, 30 × 30 at 3600, 3000; and Line1 from 300,
  3450 to 1500, 3450. Where the table says so, Command1 was moved off the grid to 255, 255, 1230 × 510.
- **Two more forms** added Picture1, a PictureBox at 3000, 1950 holding Command5 at 120, 120, or SSTab1, an SSTab
  there holding Command5 at 120, 600 on its first tab.

**With Align Controls to Grid off:**

| Selected | Keys | Saved |
|---|---|---|
| Command1, then Command2 by Ctrl+click | Ctrl+Right, Shift+Right | Command1 at 255, Command2 at 1695, both 1230 wide |
| Check1, inside Frame1 | Ctrl+Right, Ctrl+Down | Check1 at 255, 495 in the Frame |
| Command5, inside Picture1, 600 wide | Ctrl+Right, Shift+Right | Left 135, Width 615 |
| Command3, at Left 0 | Ctrl+Left twice | Left −30 |
| Label1, 30 × 30 | Shift+Left three times, Shift+Up three times | 15 × 15 |
| Line1 | Ctrl+Right, Ctrl+Down | X1 315, X2 1515, Y1 and Y2 3465 |
| Line1 | Shift+Right, Shift+Down | unchanged |
| the form | Ctrl+Right, Shift+Right, Shift+Down | unchanged: ClientWidth 4800, ClientHeight 3600 |
| Command1 | Ctrl+Right three times, then Ctrl+Z | Left 285: nothing undone |
| Command1 | Ctrl+Right, Shift+Right, then Ctrl+Z | Left 255, Width 1230: nothing undone |

**With Align Controls to Grid on, a 120-twip grid unless the row says otherwise:**

| Selected | Keys | Saved |
|---|---|---|
| Command1 at 240, 240 | Ctrl+Right, Shift+Right | Left 360, Width 1335 |
| Command1 at 255, 255, off the grid | Ctrl+Right, Ctrl+Down | 375, 375 |
| Command1 at 255, 255 | Ctrl+Left, Ctrl+Up | 135, 135 |
| Command1, 1230 × 510 | Shift+Right, Shift+Down | 1350 × 630 |
| Command1, 1230 × 510 | Shift+Left, Shift+Up | 1110 × 390 |
| Command1 at 255, then Command2 at 1680 by Ctrl+click | Ctrl+Right | 375 and 1800 |
| Check1, inside Frame1 | Ctrl+Right, Ctrl+Down | 360, 600 in the Frame |
| Command5, inside Picture1 | Ctrl+Right, Ctrl+Down | 240, 240 in the PictureBox |
| Command5, inside SSTab1 | Ctrl+Right, Ctrl+Down | 240, 720 on the tab |
| Line1 | Ctrl+Right, Ctrl+Down | X1 420, X2 1620, Y1 and Y2 3570 |
| Label1, 30 × 30 | Shift+Left, Shift+Up, Shift+Right | 150 × 30 |
| Command3, at Left 0 | Ctrl+Left | Left −120 |
| Command1 at 240, 240, a 60 × 60 grid | Ctrl+Right, Ctrl+Down, Shift+Right | 300, 300, Width 1275 |
| Command1 at 240, 240, a grid 60 wide and 120 high | Ctrl+Right, Ctrl+Down | 300, 360: 60 across and 120 down |

**Undo.** After a Ctrl+Right that moved Command1, the Edit menu still read "Can't Undo", as it had before. Delete and
then Ctrl+Z put Command1 back, so Ctrl+Z did reach the designer.

- **Align Controls to Grid decides the step.** Off, Ctrl+arrow moves the selection one pixel, 15 twips, and Shift+arrow
  resizes it by one. On, both go one grid step: the grid's width across and its height down.
- **The step is taken from where the control is,** not to a grid line: Command1 at 255 went to 375 and to 135.
- **Every selected control moves or resizes by the same step.** A control in a container moves within it, a Frame, a
  PictureBox and an SSTab alike. A Line moves both its endpoints, and Shift+arrow leaves a Line as it was. With the
  form selected, neither key changes it.
- **A move may cross the container's edge,** to a negative Left.
- **A resize that would leave less than one pixel does nothing.** With the grid off, the 30-twip Label shrank to 15
  and then stopped. With it on, the same Label refused a 120-twip shrink whole and kept its 30, where clamping would
  have given 15.
- **No nudge is undoable,** a move or a resize, while a Delete is.

**What was overturned.** The section above says Align Controls to Grid was on when Ctrl+arrow moved one pixel. That
probe didn't read the setting. In every case here it read 0 unless the case set it, and with it set to 1 Ctrl+Right
moved a whole grid step. So the 11-21 rows were taken with the grid off, and "although Align Controls to Grid was on"
is wrong. The rows stand as the grid-off behaviour.

### Not measured

- **A held key,** and how fast it repeats.
- **The keys with Lock Controls on.**
- **Shift+arrow on a Line with the grid on.**
- **A DPI other than 96.**
