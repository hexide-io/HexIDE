## How a running form stacks its controls (2026-10-23, #1497, IDE, release build)

**The question.** "Where VB6's designer puts a control's block" measured windowed controls at run time, and the
windowless plane only in the designer. It left three things open:
- a windowless control written *before* a windowed one;
- a Line or a Shape beside a Label;
- where a control-array element loaded at run time goes.

**The probe.** A form, written by hand so that each pair overlaps and the first-named control comes first in the
file:

| Pair, in file order | Designer | Run time (F5) |
|---|---|---|
| LabelA (red), then CommandA | the button over the Label | the same |
| LabelB (yellow), then LineB (blue, 8 wide) | the Label over the Line; the Line shows only past the Label's ends | the same |
| LineC, then LabelC | the Line over the Label | the same |
| ShapeD (solid green), then LabelD (yellow) | the Shape over the Label | the same |
| LabelE, then ShapeE | the Label over the Shape | the same |
| CommandF, then CmdArr(0); `Form_Load` loads CmdArr(1) and moves it over both | | CmdArr(1) is under both |

**What it shows:**
- **A windowless control is drawn under a windowed one even when its block comes first.** VB6 never writes a
  file that way, so only a hand-written file shows it.
- **Among the windowless controls, the first block is on top, whatever the class.** A Label covers a Line or
  a Shape written after it, and is covered by one written before it.
- **A control-array element loaded at run time goes under every windowed control already there.** That covers its
  own array's elements and other controls alike. The designer puts a new control on top, so `Load` does the
  opposite.
- **Design time and run time agree on every pair.**

**In HexIDE (#1497):**
- **The running form stacks by these rules.** Each control placed on a container goes under every control of its
  plane already there. Placing a form's controls in file order therefore puts the first on top, and a `Load`ed
  element at the bottom.
- **Lines in the designer** are stacked like any other windowless control. They used to go under every other control,
  Labels included, and so under a Frame holding one.
- **Not done:** the `ZOrder` method is still not implemented, and a program calling it stops (#1503, since done: "What
  ZOrder does at run time").

**Not measured:**
- An Image beside a Label.
- A windowless element loaded at run time. HexIDE puts it at the bottom of the windowless plane, by the same rule.
  Since measured for a project UserControl [below](#carried-controls-in-a-frame-and-project-usercontrols-2026-12-22-7536-make-native-and-p-code-sp6): it goes under its template.
- `ZOrder` at run time.

## Carried controls in a Frame, and project UserControls (2026-12-22, #7536, `/make`, native and p-code, SP6)

**Asked because** PR #7628 (#7536) stacks carried OCX controls in file order and gives each project UserControl the
plane its `.ctl` sets. Its rows rested on two measurements: the windowed rule ("where VB6's designer puts a control's
block") and this page's windowless plane, which covered Labels, Lines and Shapes. Three things were inferred:
- two carried controls overlapping inside a Frame;
- a project UserControl's plane;
- an element loaded into a windowless control array, which this page lists as not measured.

**The probes.** sa and ub, VB6 SP6 `/make`, native code and p-code, each EXE run on the Win10 guest's console at 96 dpi.
- **The click.** Each EXE clicks as a person does, with `SetCursorPos` and `mouse_event`, 5 by 3 pixels inside the
  later control's top-left corner. Before the click it logs the foreground window, which was the form every time, and
  the window `WindowFromPoint` finds at that point. It lists the container's child windows, top first, with `GetWindow`.
- **sa.** A Frame on an ordinary form holds FlatScrollBar1 (`MSComCtl2.FlatScrollBar`, vertical, `Value = 5`) and
  UpDown1, both at the same place and 255 by 900, so their upper arrows coincide. Form1 saves the FlatScrollBar first and
  Form2 the UpDown.
- **ub.** UserControl1 is windowless (`Windowless = -1`) and UserControl2 is windowed. Each holds a Label whose Click
  logs which element it's in. uc1, Command1 and UpDown1 all sit at 150, 450.

**Native and p-code logged the same lines,** apart from the window handles.

| Form | Saved, first to last | Then | Window at the point | The click went to |
|---|---|---|---|---|
| sa Form1 | FlatScrollBar1, UpDown1 | | FlatScrollBar1's | **FlatScrollBar1: Change, Value 4** |
| sa Form2 | UpDown1, FlatScrollBar1 | | UpDown1's | **UpDown1: Change, Value 1** |
| FormA | uc1 (windowless), UpDown1 | | UpDown1's | UpDown1: Change, Value 1 |
| FormB | uc1 (windowless), Command1 | | Command1's | Command1: Click |
| FormC | uc1 (windowed), UpDown1 | | uc1's | uc1 |
| FormD | uc1(0) (windowless) | `Load uc1(1)`, `uc1(1).Visible = True` | the form's | **uc1(0)** |
| FormE | uc1(0) (windowless) | the same, then `uc1(0).ZOrder 0` | the form's | uc1(0) |
| FormH | uc1(0) (windowed) | `Load uc1(1)`, `uc1(1).Visible = True` | uc1(0)'s | uc1(0) |
| FormF | uc1(0) (windowed) | the same, then `uc1(0).ZOrder 0` | uc1(0)'s | uc1(0) |
| FormG | uc1(0) (windowless), Command1 | `Load uc1(1)`, `uc1(1).Visible = True`, `uc1(1).ZOrder 0` | Command1's | Command1: Click |

In every loaded case `uc1.Count` read 2, and uc1(1) sat at its template's 150, 450 and read Visible True.

**What it shows:**
- **Two carried controls overlapping in a Frame stack by the windowed rule:** the first block is on top, whichever of
  the two it is.
- **A project UserControl takes the plane its `.ctl` gives it.**
  - **Windowless:** it is under an UpDown or a CommandButton saved after it, as a Label is, and still under the
    CommandButton after its own `ZOrder 0`.
  - **Windowed:** it is above an UpDown saved after it.
- **An element loaded into a UserControl array goes under its template, windowless or windowed.** The windowless case
  is the row this page left unmeasured. It goes under as a loaded windowed element does.

**HexIDE.** Main at `233a8935c` places carried controls after the modelled ones, one reader at a time, and records every
project UserControl as windowed. PR #7628 pins each row above.
