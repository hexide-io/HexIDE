## A control's Enabled inside a disabled container (2026-10-27)

**The probe:**
- **The software:** VB6 6.00.8176 SP6.
- **The builds:** `/make` as native code and as p-code. The two logged the same lines.
- **The form:**
  - Frame1, holding Text1, Command1 and Frame2;
  - Frame2, holding Check1;
  - Picture1, a PictureBox holding Text2;
  - Text3, on the form.
- **What it logged:** after each step, every control's `Enabled`, and, for Text1, whether its window was enabled
  (`IsWindowEnabled`).

**A control's Enabled reads False while any container above it is disabled.** Its own value is kept underneath, and it
reads that again once every container above it is enabled.

| Step | Frame1 | Text1 (window) | Command1 | Frame2 | Check1 | Picture1 | Text2 | Text3 |
|---|---|---|---|---|---|---|---|---|
| As loaded | True | True (1) | True | True | True | True | True | True |
| `Frame1.Enabled = False` | False | **False (1)** | **False** | **False** | **False** | True | True | True |
| `Text1.Enabled = True`, Frame1 still disabled | False | **False (1)** | False | False | False | True | True | True |
| `Text1.Enabled = False` | False | False (0) | False | False | False | True | True | True |
| `Frame1.Enabled = True` | True | **False (0)**, its own value | True | True | True | True | True | True |
| `Frame2.Enabled = False`, Text1 enabled again | True | True (1) | True | False | **False** | True | True | True |
| `Picture1.Enabled = False` | True | True (1) | True | True | True | False | **False** | True |

- **The child's window is not disabled.** Text1's window stayed enabled while it read False. Windows disables input to
  the container's children through the container's own window.
- **Assigning True inside a disabled container still reads False.** The assignment is kept: once Frame1 was enabled, a
  child the program had never touched read True.
- **It reaches through nesting.** Check1, inside Frame2 inside Frame1, read False when either Frame was disabled.
- **`For Each c In Me.Controls`** gives the same answers: with Frame1 disabled, every control inside it read False and
  Picture1, Text2 and Text3 read True.
- **An SSTab, from TABCTL32.OCX, does the same** with its children (the oracle's "In-box controls: the SSTab").

**The obvious guess,** that a control's Enabled is its own property and a container's doesn't show in it, **is wrong**.
It is the guess HexIDE made before #2245.

**In HexIDE before #2245:** Text1.Enabled read True inside a disabled Frame, measured with a headless test against
`FrameWithChildren`. The Frame already disabled its children's input. #2245 makes the getter follow the container
chain while the setter retains the control's own value; headless regressions cover Frame, PictureBox,
nested Frames and enumeration through Me.Controls.

## An OCX control's Enabled inside a disabled container (2026-12-22, #7537, `/make`, native and p-code, SP6)

**Asked because** HexIDE's carried UpDown reads its own `Enabled`, so inside a disabled Frame it reads True while it takes
no input. The section above measured intrinsic controls and the SSTab, but no ActiveX control's extender.

**The probe.** ea, VB6 SP6 `/make`, native code and p-code, each EXE run on the Win10 guest's console. Form1 holds:
- Frame1, saved with `Enabled = 0`, holding UpDown1 (`MSComCtl2.UpDown`), FlatScrollBar1 (`MSComCtl2.FlatScrollBar`) and
  Text1;
- Picture1, saved with `Enabled = 0`, holding UpDown2 and Text2;
- Frame3, enabled, holding UpDown3 and Text3.

Each control's own block saves `Enabled = -1`. `Sub Main` read every control's `Enabled` in `Form_Load` and after `Show`.
It then enabled Frame1 and Picture1, and then disabled Frame1, Picture1 and Frame3. **Native and p-code logged the same
lines**, and `Err.Number` was 0.

| Read | Frame1 | UpDown1 | FlatScrollBar1 | Text1 | Picture1 | UpDown2 | Text2 | Frame3 | UpDown3 | Text3 |
|---|---|---|---|---|---|---|---|---|---|---|
| in `Form_Load`, and after `Show` | False | **False** | **False** | False | False | **False** | False | True | True | True |
| Frame1 and Picture1 enabled | True | True | True | True | True | True | True | True | True | True |
| Frame1, Picture1 and Frame3 disabled | False | **False** | **False** | False | False | **False** | False | False | **False** | False |

**So an ActiveX control's `Enabled` follows its containers, as an intrinsic control's does.** This holds whether the
container was saved disabled or disabled at run time, and for the UpDown and the FlatScrollBar alike.

**HexIDE.** On main the UpDown's property bag reads its own `IsEnabled` (`IDE/HexIDE.Runtime/BuiltinControls/VBUpDown.cs:209`),
not the container chain, so it read True inside a disabled Frame or PictureBox (#7537).

## An Animation, a Toolbar and a MonthView inside a disabled container (2026-12-22, #7691, `/make`, native and p-code, SP6)

**Asked because** the section above measured the UpDown and the FlatScrollBar only.

**The probe.** One project for each control, VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on 2026-12-22 (hexide-int). The two builds logged the same lines. `Frame1` and `Picture1` are saved disabled, `Frame3` is
enabled, and each holds one of the control. A fourth project starts with a Toolbar and a MonthView on the form, and
moves each into the disabled `Frame1` with `Set .Container`.

| The control reads `Enabled`, in | `Frame1` | `Picture1` | `Frame3` |
|---|---|---|---|
| `Form_Load`, and after Show | False | False | True |
| after `Frame1` and `Picture1` are enabled | True | True | True |
| after all three are disabled at run time | False | False | False |

All three controls gave the same nine reads. A Toolbar and a MonthView moved into the disabled `Frame1` at run time
read False from the next statement, with no error, and True once `Frame1` was enabled.

**So these three read as the UpDown and the FlatScrollBar do** (scope: the rows above). A DTPicker and an ImageCombo
weren't run here; they're in the next section.

## Ten Common Controls inside a disabled Frame (2026-12-22, #7788, `/make`, native and p-code, SP6)

**The probe.** VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on 2026-12-22 (hexide-int). The two builds logged the same lines. `Frame1` holds one each of MSCOMCTL.OCX's ProgressBar, Slider, TreeView, ListView, TabStrip,
ImageCombo and StatusBar (at `Align = 0`), and MSCOMCT2.OCX's DTPicker, UpDown and FlatScrollBar. Every control and the
Frame were saved enabled.

| Step | `Enabled`, all ten |
|---|---|
| as loaded | True |
| `Frame1.Enabled = False` | **False** |
| `.Enabled = True` assigned to each | **False**, with no error |
| `Frame1.Enabled = True` | True |

**So these ten read as every control above does** (scope: the rows above). It covers the DTPicker and the ImageCombo, which
the last section hadn't run. The UpDown and the FlatScrollBar repeat #7537's answer.

**Not measured:** a control that was itself disabled first; and a PictureBox as the container.
How each but the StatusBar draws there is in the next section.

## How a control is drawn inside a disabled container (2026-12-22, #7788, `/make`, native and p-code, SP6)

**Asked because** HexIDE draws a CommandButton grey inside a disabled Frame.

**The probe.** VB6 SP6 `/make`, as native code and as p-code, built and run unelevated on the Win10 guest's desktop on 2026-12-22 (hexide-int), at 15 twips a pixel. The two builds logged the same lines. Each control was captured from the screen four times, 500 ms after the change:
1. with everything enabled;
2. with its container disabled;
3. with the control itself disabled, in an enabled container;
4. with everything enabled again.

The captures were compared pixel by pixel. The fourth matched the first for every control, so nothing else on the screen moved.

**A disabled container doesn't change one pixel of anything inside it.** Pixels that differ from the first capture:

| Control | Container disabled | Itself disabled |
|---|---|---|
| CommandButton | **0** | 154 |
| CheckBox | **0** | 222 |
| OptionButton | **0** | 210 |
| TextBox | **0** | 50 |
| Label | **0** | 73 |
| ComboBox | **0** | 107 |
| ListBox | **0** | 135 |
| HScrollBar, VScrollBar | **0** | 169 |
| DriveListBox | **0** | 23 |
| FileListBox | **0** | 349 |
| Frame, and the CommandButton in it | **0**, 0 | 281, and 168 for the button |
| Slider | **0** | 57 |
| ImageCombo | **0** | 107 |
| DTPicker | **0** | 2386 |
| UpDown | **0** | 46 |
| FlatScrollBar | **0** | 260 |
| MonthView | **0** | 28 |
| PictureBox (empty), DirListBox, ProgressBar, TreeView, ListView, TabStrip, and a Toolbar with two captioned buttons | **0** | 0 |

- **The containers tried:**
  - a Frame, for every row;
  - a PictureBox, for the CommandButton to HScrollBar rows, the MonthView and the Toolbar;
  - a UserControl with `ControlContainer = True`, for the rest. It read `Enabled` False, and so did the control in it;
  - an SSTab, for a CommandButton, a CheckBox, a TextBox and a Label.
- **A Frame inside the disabled container** is drawn as enabled, and so is the button inside that Frame.
- **The container's own part does go grey:** the Frame's caption (141 pixels), and the SSTab's tab captions (173).
- **The last row's controls look the same when they're disabled themselves,** with the contents tried: one node, one item, one tab, a bar
  at 40. Others weren't tried.

**So a control's look follows its own `Enabled`, while what `Enabled` reads follows the container.** That fits the first
section above: the child's window isn't disabled.

**HexIDE, on main at `10e4184e7` (2026-12-22, seen in the running IDE):** a CommandButton and a Toolbar's buttons were drawn grey inside
a disabled Frame, and a MonthView as if enabled (#7788).

## Enabled on a disabled form, and a menu's Enabled and Checked (2026-12-22, #7970, `/make`, native and p-code, SP6)

**The question.** A control in a disabled Frame reads False, above. Does a disabled form do the same to everything on it, and
a disabled menu to its items? (hexide-docs, sitting 9, the Win10 console, a form holding one of each intrinsic control and a
menu four deep. Loaded and shown gave the same.)

**`Me.Enabled = False` makes 17 controls read False,** the Label and the Image included. **Six kept their own True: the
Timer and the five menus.** Enabled again, each read what it had been given, including what was set meanwhile.

- **The focus stays where it was.** `ActiveControl` and Windows' own focus didn't change. `SetFocus` on a control of the disabled
  form is 5.

**A menu reads its own Enabled,** whatever the menu above it or the form is.

**What a menu takes,** the same on a loaded form, a shown one, a disabled one, and under a disabled parent:

| | `Checked = False` | `Checked = True` | `Enabled = True` | `Enabled = False` |
|---|---|---|---|---|
| a menu on the bar | taken | **387** | taken | taken |
| one with a submenu | taken | **387** | taken | taken |
| a separator | taken | **387** | taken | **387**, or taken while its parent menu is hidden |
| any other item | taken | taken | taken | taken |

So the refusals are of a value that would do something the menu can't show. Setting what it already is never fails.

## A RichTextBox, a MaskEdBox and an SSTab drawn inside a disabled Frame (2026-12-25, #7788, #8061, `/make`, native and p-code, SP6)

**The question.** The sections above have this for other controls. Do these three turn grey there?

**The probe.** VB6 SP6 `/make`, run on the Win10 guest on 2026-12-25 (hexide-vb6). Three Frames stand side by side, each holding a RichTextBox, a MaskEdBox, an SSTab, a TextBox, a CommandButton and a CheckBox. One is enabled, one is disabled at run time, one is saved with `Enabled = 0`. Every control's whole window was read from the screen and compared, pixel by pixel, with the one in the enabled Frame.

| | Pixels that differ from the enabled Frame's |
|---|---|
| `Frame1.Enabled = False` at run time, all six controls | **0** |
| `Enabled = 0` in the .frm, all six | **0** |
| both Frames enabled again | 0 |
| **each control's own `Enabled = False`,** the Frame enabled | RichTextBox 2394, MaskEdBox 114, SSTab 92, TextBox 99, CommandButton 240, CheckBox 307 |

- **So nothing changes inside a disabled Frame,** neither the text nor the background.
- **A control's own `Enabled = False`** greys the text, and a RichTextBox's background turns from white to the button colour too. The MaskEdBox and the TextBox keep a white background.
