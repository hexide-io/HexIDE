## A UserControl's own properties in the designer and the files (2026-10-26, #1631, design-time, IDE)

**The question.** The companion to [A UserControl's own properties at run time](a-usercontrols-own-properties-at-run-time.md):
how VB6 writes these properties in the `.ctl` and the `.frm`, which combinations it refuses, what the Properties window
lists for an instance, and what the designer draws. The PropertyPage's two, HelpContextID and StandardSize, are here
too.

**The probes.**
- **The save:** the run-time entry's project of eleven UserControls was opened in VB6's IDE (SP6) on the guest's console
  through the agent. A comment was typed at the end of each file's code to make it dirty, since Ctrl+S writes nothing
  for a file that isn't. Each file was then saved with Ctrl+S, and the form likewise.
- **The Properties window:** each instance on the form was clicked in its designer. Its list was read with
  `LB_GETCOUNT` and captured eight rows at a time, as in [What VB6's Properties window lists for a UserControl and a
  PropertyPage](what-vb6s-properties-window-lists-for-a-usercontrol-and-a-propertypage.md).
- **The combinations:** projects whose `.ctl` pairs two settings, or holds a constituent control, built with `/make` as
  native code and as p-code. Both builds gave the same answers.
- **The PropertyPages:** three `.pag` files in a Standard EXE, opened and saved in the IDE the same way.

### The `.ctl` lines

VB6's save of each `.ctl` gave back the root's lines exactly as the probe had written them, apart from the spacing of one
comment. The lines were in alphabetical order going in, and stayed in it. VB6 sorts lines given out of order
([measured 2026-12-22](#what-vb6-writes-for-each-of-a-usercontrols-settings-and-standardsizes-two-sizes-2026-12-22-7574-design-time-ide-sp6)).

```
   AccessKeys      =   "q"
   Alignable       =   -1  'True
   BackStyle       =   0  'Transparent
   CanGetFocus     =   0   'False
   ControlContainer=   -1  'True
   DataBindingBehavior=   1  'vbSimpleBound
   DefaultCancel   =   -1  'True
   ForwardFocus    =   -1  'True
   InvisibleAtRuntime=   -1  'True
   Windowless      =   -1  'True
```

- A name of 16 characters or more is followed by `=` with no space, as for any long property name.
- **BackStyle's comment has two spaces before it**, `0  'Transparent`, where the probe had written three. A Boolean
  `False` has three, `0   'False`, and a `True` two.
- The `Begin VB.UserControl` line ends with a space after the name, as a form's `Begin` line does.

### Combinations VB6 won't load

Each row below loaded with errors. VB6 wrote a `.log` beside the file, `/make` reported "Errors during load", and the
build failed:

| `.ctl` | `UCX.log` | And then |
|---|---|---|
| `CanGetFocus = 0 'False`, holding a TextBox | "Can't have child controls capable of receiving focus on a control that cannot receive focus" | `Form1.log`: "Line 11: Cannot load control UCX1." |
| `Windowless = -1 'True`, holding a TextBox | "Line 10: Cannot create embedded object in Text1." | the `.ctl` could not be loaded |
| `Windowless` and `ControlContainer`, both True | "Line 2: Property ControlContainer in UCX could not be set." | `Form1.log`: "Line 11: Cannot load control UCX1." |

These loaded and built, each reading back as the run-time entry describes:

| `.ctl` | Its extender |
|---|---|
| CanGetFocus False, holding a Label | no TabIndex or TabStop. The Label's Caption reads back |
| Windowless True, holding a Label | `UserControl.hWnd` is 0 |
| Windowless True and BackStyle 0 | `UserControl.hWnd` is 0 |
| ForwardFocus True and CanGetFocus False | **a TabIndex, 0**, and no TabStop. ForwardFocus keeps the TabIndex that CanGetFocus False alone takes away |
| DefaultCancel True and CanGetFocus False | Default, and no TabIndex or TabStop |
| InvisibleAtRuntime True and Alignable True | no Align: InvisibleAtRuntime wins |
| InvisibleAtRuntime True and ControlContainer True | as InvisibleAtRuntime alone |
| `Attribute VB_Exposed = True`, a Public UserControl, in a Standard EXE | built and ran with no message |

### The `.frm`

VB6's save of the form differed from the hand-written one in four ways:
- **UCNoFocus1, CanGetFocus False, has no `TabIndex` line.**
- **UCInvis1, InvisibleAtRuntime, keeps only `Left`, `Top`, `_ExtentX` and `_ExtentY`.** Its Height, Width and TabIndex
  lines are gone, and its size is held in the extents alone:

  ```
     Begin Probe.UCInvis UCInvis1 
        Left            =   1800
        Top             =   1680
        _ExtentX        =   2646
        _ExtentY        =   1588
     End
  ```
- **The windowless controls are written last:** the Label and UCWless1 moved from their place in the file to the end of
  the form's block, in the order Form1's Controls collection lists them.
- **The TabIndex numbers VB6 gave at load were written:** cmdOut's 17 is now 3, and Command1's 16 is now 8, the gaps the
  two controls without a TabIndex left.

UCCont1's CommandButton stayed nested in its block, after the extents. The instances of DefaultCancel and Alignable
controls wrote no Default, Cancel or Align line, since each was at its default.

### The Properties window for an instance

| Instance | Rows | Its list |
|---|---|---|
| UCPlain1, and UCAccess1, UCCont1, UCWless1, UCTrans1, UCBind1 | 16 | (Name), CausesValidation, DragIcon, DragMode, Height, HelpContextID, Index, Left, TabIndex, TabStop, Tag, ToolTipText, Top, Visible, WhatsThisHelpID, Width |
| UCNoFocus1, CanGetFocus False | 12 | without CausesValidation, HelpContextID, TabIndex and TabStop |
| UCForward1, ForwardFocus True | 13 | without CausesValidation, HelpContextID and TabStop |
| UCDefCan1, DefaultCancel True | 18 | with Cancel and Default, both False |
| UCAlign1, Alignable True | 18 | with Align, `0 - vbAlignNone`, and Negotiate, False |
| UCInvis1, InvisibleAtRuntime True | 5 | (Name), Index, Left, Tag and Top |

So the list is the extender's members, as they are at run time. UCBind1's `DataBindingBehavior = 1` added no data rows.

### The designer

In Form1's designer every instance was drawn, UCInvis1 included, as a box of its own BackColor. UCTrans1, BackStyle 0,
was transparent there as at run time: the designer showed the form's red through it.

### The PropertyPage's HelpContextID and StandardSize

- **HelpContextID is a line of the file.** `HelpContextID = 7` was kept by VB6's save, after `ClientWidth`.
- **StandardSize is not.** A `.pag` holding `StandardSize = 1 'Small`, or `2 'Large`, loaded with a log reading "Line
  11: The property name StandardSize in PPLarge is invalid." VB6's save dropped the line. A page with no line showed
  `0 - Custom` in the Properties window. So StandardSize only sets the page's size when chosen in the designer, and the
  file holds the size it set. Small sets 5625 × 1515 and Large 5625 × 2685 ([measured 2026-12-22](#what-vb6-writes-for-each-of-a-usercontrols-settings-and-standardsizes-two-sizes-2026-12-22-7574-design-time-ide-sp6)); this rig's double-clicks on the row didn't change it.
- **VB6 writes `VB_Creatable = False` for a private PropertyPage,** where the probe had written True. A private
  UserControl's `VB_Creatable = True` was kept.
- A height of 2000 twips came back as 1995, which is 133 pixels, as a form's does.

### Where the menus go (2026-12-12, #6925)

**The question.** "The windowless controls are written last" above: last among the controls, or after the menu blocks
too? HexIDE's save of a form that holds a project UserControl moved a Label after the form's menus (#6925, found by a
corpus re-save).

**The probe.** Our own project, after hexide-res's description: `Badge.ctl`, an empty 480 by 480 UserControl, and a
container whose children are, in this order, `VB.CommandButton Command1`, `Project1.Badge Badge1`, `VB.Label Label1`,
and `VB.Menu mnuFile` holding `VB.Menu mnuExit`. CRLF, no companion files. Opened in VB6's IDE (VB6.EXE 6.00.9782,
SP6) on Win10-C through the agent with the container's designer open, and saved with Ctrl+S. VB6 also opened the
container's code window, which added an empty `Form_Load` and so made the file dirty.

| Container | Children as written | As VB6 saved them |
|---|---|---|
| a form, Badge windowed | Command1, Badge1, Label1, mnuFile (mnuExit) | **unchanged**: Command1, Badge1, Label1, mnuFile (mnuExit) |
| a form, Badge with `Windowless = True` | the same | **unchanged** |
| a UserControl, `Host.ctl`, holding Badge1, Label1 and the menus (no CommandButton) | Badge1, Label1, mnuFile (mnuExit) | **unchanged** |

So "last" is last among the controls: the menu blocks stay after them. The windowless Badge case doesn't separate the
two rules, since its windowless controls were already after its windowed one.

Also in both form saves, and not explained here: `ClientLeft` 60 became 225 and `ClientTop` 345 became 870, and every
`Begin` line gained its trailing space. `Host.ctl` changed only by the trailing spaces and the empty procedure.

**HexIDE, read at 285a6e424, not run.** `FormSerializer.WriteChildren` sorts every child by windowless when any child is
a project UserControl, and counts a menu as windowed, so a menu block moves ahead of a Label. The branch without a
UserControl keeps menus in their slots (#6925).

### Where a save puts a library control beside a project UserControl (2026-12-25, #6932, design-time, IDE, SP6)

**The question.** "The windowless controls are written last" above came from Labels and a windowless project UserControl. Is a control from an OCX sorted the same way, and does it need a project UserControl on the form?

**The probe.** VB6's IDE, SP6 (6.00.9782), a fresh vb6.exe for each case, in a Windows 10 guest's console session through the agent on 2026-12-25 (hexide-vb6), en-GB, 96 dpi. A form's children were written in this order: a Label `L1`, the library
control `X1`, an Image `I1`, a project UserControl `uc1`, a CommandButton `Command1`, and a menu `mnuA`. Shift+F7 opened the designer, and Ctrl+S saved. The same form without `uc1` was saved too.

| `X1` | Saved, with `uc1` | Saved, without it |
|---|---|---|
| `MCI.MMControl`, MCI32.OCX | **X1**, uc1, Command1, L1, I1, mnuA | **X1**, Command1, L1, I1, mnuA |
| `MSHierarchicalFlexGridLib.MSHFlexGrid`, MSHFLXGD.OCX | **X1**, uc1, Command1, L1, I1, mnuA | **X1**, Command1, L1, I1, mnuA |
| `PicClip.PictureClip`, PICCLP32.OCX | **X1**, uc1, Command1, L1, I1, mnuA | **X1**, Command1, L1, I1, mnuA |
| `SysInfoLib.SysInfo`, SYSINFO.OCX | **X1**, uc1, Command1, L1, I1, mnuA | **X1**, Command1, L1, I1, mnuA |
| `WMPLibCtl.WindowsMediaPlayer`, wmp.dll | uc1, Command1, L1, **X1**, I1, mnuA | Command1, L1, **X1**, I1, mnuA |

- **The controls with a window go first, then the ones without, and then the menus. Each group keeps the file's order.** So a windowed library control written after a Label moves ahead of it.
  (discriminating: `X1` after `L1` in the file and before it in four of the five saves; rules out keeping each child's place)
- **It doesn't take a project UserControl.** The same form without one is sorted the same way.
- **The WindowsMediaPlayer control counts as windowless,** and is saved between the Label and the Image. PictureClip and SysInfo, which show nothing in a running form, count as windowed.
- **The registry doesn't tell them apart.** `MiscStatus\1` is 131473 for both MMControl and WindowsMediaPlayer.

**A first load can fail.** The first time this guest's VB6 opened a project with MCI32, PICCLP32, SYSINFO or wmp.dll, with elevation off, it said "Error accessing the system registry" and "Class MCI.MMControl of control X1 was not a loaded control class". The
next open of a project with the same control was clean, and the table is from those.

**Not measured:** a save with the designer never opened; a library control inside a Frame or a PictureBox; another windowless library control.

**In HexIDE,** by #6932: a control it doesn't model keeps its place among the children, whichever group VB6 would put it in.

### Not measured here

- ClipBehavior, HitBehavior, MaskColor and MaskPicture: what a transparent control shows and where it takes clicks.
- ToolboxBitmap and its `.ctx`, PropertyPages and its line, EditAtDesignTime, DataSourceBehavior, and a bound property
  under DataBindingBehavior.
- What the designer says when one of the refused combinations is chosen in the Properties window, rather than loaded
  from a file, and what it does with Public True in a Standard EXE.

### In HexIDE

A loaded `.ctl` or `.pag` keeps each of these lines as the file's own text, and nothing acts on it (#1631). What a HexIDE
save of the form above writes wasn't checked against VB6's.

## What VB6 writes for each of a UserControl's settings, and StandardSize's two sizes (2026-12-22, #7574, design-time, IDE, SP6)

**The question.** The sections above read back ten lines the probe had written in order. What does VB6 write for the rest,
in which order, and does it write a setting at its default? Does setting one in the Properties window write the same? And
what sizes are a PropertyPage's Small and Large?

**The probe.** VB6.EXE 6.00.9782 (SP6) in the Win10 oracle guest, at 96 dpi, culture en-GB. Each file was opened in its designer in a fresh vb6.exe and saved with Save As:
- **UC1** holds 34 settings changed from their defaults, written in **reverse** alphabetical order.
- **UC2** holds `Windowless`, `InvisibleAtRuntime`, `HitBehavior = 0` and `CanGetFocus = 0`, also reversed.
- **UC3** holds 30 settings, each written at its default.
- **UC4** holds `ToolboxBitmap`, `Picture` and `MaskPicture`, each citing a 16 × 16 bitmap in its `.ctx`.
- **UCX** has none, and was changed in the Properties window: `F4`, Ctrl+Shift and the property's initial, the value, Enter.

**UC1's designer block as VB6 saved it:**

```
Begin VB.UserControl UC1
   AccessKeys      =   "ab"
   Alignable       =   -1  'True
   Appearance      =   0  'Flat
   AutoRedraw      =   -1  'True
   BackColor       =   &H000000FF&
   BackStyle       =   0  'Transparent
   BorderStyle     =   1  'Fixed Single
   CanGetFocus     =   0   'False
   ClientHeight    =   2400
   ClientLeft      =   0
   ClientTop       =   0
   ClientWidth     =   3600
   ClipBehavior    =   0  'None
   ClipControls    =   0   'False
   ControlContainer=   -1  'True
   DataBindingBehavior=   1  'vbSimpleBound
   DataSourceBehavior=   1  'vbDataSource
   DefaultCancel   =   -1  'True
   DrawMode        =   7  'Invert
   DrawStyle       =   2  'Dot
   DrawWidth       =   3
   EditAtDesignTime=   -1  'True
   Enabled         =   0   'False
   FillColor       =   &H0000FF00&
   FillStyle       =   0  'Solid
   FontTransparent =   0   'False
   ForeColor       =   &H00FF0000&
   ForwardFocus    =   -1  'True
   HasDC           =   0   'False
   HitBehavior     =   2  'Use Paint
   KeyPreview      =   -1  'True
   MaskColor       =   &H00FF00FF&
   MousePointer    =   2  'Cross
   OLEDropMode     =   1  'Manual
   PaletteMode     =   1  'UseZOrder
   ScaleHeight     =   160
   ScaleMode       =   3  'Pixel
   ScaleWidth      =   240
   Tag             =   "t"
End
```

- **VB6 sorts the lines alphabetically,** whatever order it read them in. That answers what the first section above left open.
- **Every setting but RightToLeft was kept,** and no `.log` was written, so this combination loads.
- **`DrawMode = 7`'s comment is `'Invert`.** The probe had written `'Xor Pen`, the Properties window's name for 7. VB6's
  save doesn't use that name.
- **A setting at its default isn't written.** All 30 of UC3's lines were dropped: Alignable, Appearance, AutoRedraw,
  BackStyle, BorderStyle, CanGetFocus, ClipBehavior, ClipControls, ControlContainer, DataBindingBehavior,
  DataSourceBehavior, DefaultCancel, DrawMode, DrawStyle, DrawWidth, EditAtDesignTime, Enabled, FillStyle,
  FontTransparent, ForwardFocus, HasDC, HitBehavior, InvisibleAtRuntime, KeyPreview, MousePointer, OLEDropMode,
  PaletteMode (3), RightToLeft, ScaleMode and Windowless.
- **UC1's `RightToLeft = -1` was dropped too,** though True isn't its default. This guest's Windows is English, and whether
  a right-to-left system keeps the line wasn't measured. (no rule offered)
- **UC2** came back sorted: `CanGetFocus = 0`, the Client lines, `HitBehavior = 0  'None`, `InvisibleAtRuntime = -1`, the
  Scale lines and `Windowless = -1`.

**UC4's pictures.** The lines were saved as `MaskPicture`, `Picture` and `ToolboxBitmap`, sorted among the rest, each citing
`SavedUC4.ctx`. The first two records came back byte for byte. **`ToolboxBitmap`'s didn't:** VB6 wrote a 16 × **15** bitmap
where the file had 16 × 16, 786 bytes for 834.

**The Properties window writes the same lines.** Setting CanGetFocus to False, ControlContainer to True and
InvisibleAtRuntime to True on UCX added exactly those three lines, in their sorted places, and nothing else changed.

**Public isn't a line but an attribute.**
- **In an ActiveX Control project,** setting Public to True changed `Attribute VB_Exposed` from False to True, and nothing
  else. `VB_Creatable` was True already.
- **In a Standard EXE,** VB6 refuses it: "'UCX' can not be public in this type of project.  Use Project Properties to
  change the project type."

**A PropertyPage's StandardSize.** On a page of 4800 × 3600, choosing each in the Properties window:

| StandardSize | `ClientWidth` × `ClientHeight` saved | In pixels |
|---|---|---|
| 1 - Small | **5625 × 1515** | 375 × 101 |
| 2 - Large | **5625 × 2685** | 375 × 179 |

The scale lines followed, and no StandardSize line was written. That overturns nothing above. It fills in the two sizes the
first section couldn't get, because its rig double-clicked the row and this one typed the number.

**Not measured:** PropertyPages and its line, MouseIcon, Palette; what the designer says when a refused combination is chosen
in the window; StandardSize on a page whose ScaleMode isn't twips.

### Its Font, scale, MouseIcon, Palette and PropertyPages lines (2026-12-25, #7574, IDE, SP6)

**The question.** The saved block above doesn't have a Font, `ScaleLeft`, `ScaleTop`, `MouseIcon` or `Palette`. Where does VB6 write those?

**The probe.** VB6's IDE, SP6 (6.00.9782), a fresh vb6.exe for each case, in a Windows 10 guest's console session through the agent on 2026-12-25 (hexide-vb6), en-GB, 96 dpi. A hand-written `UCL.ctl` had these lines in a jumbled order, with an icon and a
256-colour bitmap in `UCL.ctx`. It loaded with no message. A comment line was added in its code, and Ctrl+S saved it.

**Saved, in this order:** `ClientHeight`, `ClientLeft`, `ClientTop`, `ClientWidth`, the `Font` block, `KeyPreview`, `MouseIcon`, `MousePointer`, `Palette`, `PaletteMode`, `ScaleHeight`, `ScaleLeft`, `ScaleMode`, `ScaleTop`, `ScaleWidth`.

- **One alphabetical list, with the Font block in its place in it,** by its name. (discriminating: `Font` between `ClientWidth` and `KeyPreview`; rules out blocks before or after the plain lines)
- **`MouseIcon` and `Palette` point into the `.ctx`,** at 0000 and 10CA, in the order of the list.
- `PaletteMode = 2  'Custom` and `MousePointer = 99  'Custom` were kept, and so was `ScaleMode = 0  'User` with its four numbers.

**PropertyPages is a list in the `.ctx`.** In the Properties window it reads (None), and its button opens *Connect Property Pages*: the project's own pages, then StandardFont, StandardColor, StandardPicture and StandardDataFormat, each with a check box, and two buttons for the order. In a project with a page `Pg1`, saved by Ctrl+S:

| Ticked, then OK | `UCL.ctl` | `UCL.ctx` |
|---|---|---|
| Pg1 | `PropertyPages   =   "UCL.ctx":0000`, between `ClientWidth` and `ScaleHeight` | `01 00 00 00`, `04 00`, "Pg1", `00` |
| Pg1 and StandardFont | the same line | a count of 2, then Pg1, then StandardFont |
| the same, StandardFont moved up | the same line | StandardFont, then Pg1 |
| StandardColor and StandardPicture | the same line | those two |
| nothing, on the second row's saved files | no line | no `.ctx` was left |
| Pg1, then Esc | no line | none |

- **The record is a four-byte count, then for each page a two-byte length and its name,** in the dialog's order. The length counts the zero byte that ends the name. There's no `lt` header, as a picture's record has.
- **The pages are stored by name,** the project's own and the standard ones alike.

**Not measured:** the Font, scale, `MouseIcon` and `Palette` set through the Properties window; a page that has been renamed or removed since.
