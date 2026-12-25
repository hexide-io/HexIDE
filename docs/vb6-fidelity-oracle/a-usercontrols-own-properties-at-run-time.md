## A UserControl's own properties at run time (2026-10-26, #1631)

**The question.** A UserControl has properties of its own, set in its designer and kept in the `.ctl`. HexIDE keeps
each as a line of the file and acts on none of them. What does each change about a running program: which members its
instances have, how focus and access keys reach it, whether it is drawn, and what it may hold? This entry covers the
properties that change a running program. What the designer and the Properties window do with them is a separate
question.

**The probe.** A Standard EXE with eleven private UserControls, each 1500 by 900 twips with no constituent controls, and
each setting one property in its `.ctl`. The lines were written by hand in VB6's own spelling, and the build logged no
load error for any of them. Each property's effect below shows it was read.

| Control | Its `.ctl` sets |
|---|---|
| UCPlain | nothing, only `BackColor` green |
| UCNoFocus | `CanGetFocus = 0 'False` and `AccessKeys = "z"` |
| UCAccess | `AccessKeys = "q"` |
| UCForward | `AccessKeys = "w"` and `ForwardFocus = -1 'True` |
| UCDefCan | `DefaultCancel = -1 'True` |
| UCInvis | `InvisibleAtRuntime = -1 'True` |
| UCAlign | `Alignable = -1 'True` |
| UCCont | `ControlContainer = -1 'True`, with a CommandButton `cmdIn` inside its instance in the `.frm` |
| UCWless | `Windowless = -1 'True`, BackColor green |
| UCTrans | `BackStyle = 0 'Transparent`, BackColor green |
| UCBind | `DataBindingBehavior = 1 'vbSimpleBound` |

Form1, whose BackColor is red, holds one instance of each, named with a `1` suffix. It also holds a Label `&T`, Text1,
Text2, Command2 `&Cmd2`, Command1 `&End`, cmdOut `&Out` and a Timer. Every UserControl event appends to a log, and so do
the form's handlers for each instance's GotFocus and LostFocus. A 200 ms Timer logs `Screen.ActiveControl` whenever it
changes. The form reads each instance's extender late-bound through `CallByName`, logging the value with its `TypeName`,
or the error.

The program was built with `/make` as native code and as p-code. It ran in the guest's console session, where the
agent pressed keys with `SendKeys` and marked each key in the log. Native and p-code gave the same lines.
A second set of 92 builds, native and p-code, read or wrote each design-time property early-bound, one per project,
since a compile error stops the build. Every one of those builds gave the same answer in both forms.

### Which are members at run time

From the control's own code, `UserControl.<property>`:

| Property | Read, write |
|---|---|
| `AccessKeys` | both work. It read back `q` as a String, and `= "x"` raised nothing |
| `BackStyle`, `ClipBehavior`, `HitBehavior` | both work. Each reads as an Integer |
| `MaskColor` | both work. A Long |
| `MaskPicture` | both work. A `Picture`, and `Set … = Nothing` raised nothing |
| `PropertyPages` | the compile error "Argument not optional": it takes an index |
| `CanGetFocus`, `ForwardFocus`, `DefaultCancel`, `ControlContainer`, `Windowless`, `InvisibleAtRuntime`, `Alignable`, `EditAtDesignTime`, `Public`, `ToolboxBitmap`, `DataBindingBehavior`, `DataSourceBehavior` | the compile error "Method or data member not found", reading or writing |

So the run-time code of a control can't ask how it was built, apart from its access keys and the four drawing
properties. Passing `UserControl` itself as an argument, as `CallByName(UserControl, …)` does, is the compile error
"Invalid use of base class name".

### What each instance's extender has

Read late-bound from the form. "438" is "Object doesn't support this property or method":

| Extender member | UCPlain1, and the others not named | UCNoFocus1 | UCForward1 | UCInvis1 |
|---|---|---|---|---|
| Name, Parent, Object | yes | yes | yes | yes |
| Index | 343: not an array | 343 | 343 | 343 |
| Left, Top | Singles | Singles | Singles | **393**, "Get not supported at run time" |
| Width, Height, Visible, Container, DragMode, ToolTipText, WhatsThisHelpID | yes | yes | yes | **438** |
| TabIndex | an Integer | **438** | an Integer | **438** |
| TabStop, CausesValidation, HelpContextID | yes | **438** | **438** | **438** |
| SetFocus | works | **438** | **438** | **438** |

- **DefaultCancel adds Default and Cancel**, each False until set. On every other instance both are 438.
- **Alignable adds Align**, an Integer, 0, and Negotiate, which raises 393. On every other instance Align is 438.
- **On every instance:** Enabled and hWnd are 438, since a UserControl gets neither unless it declares one. DataField,
  DataSource, DataMember, DataFormat and DataChanged are 438 as well, UCBind1's included. So `DataBindingBehavior = 1`
  alone doesn't add them. Whether a property marked as bindable does wasn't measured.
- **Early-bound, each 438 above is the compile error "Method or data member not found."** That was measured for:
  - UCInvis1's `Visible` and `SetFocus`;
  - UCNoFocus1's `TabStop` and `TabIndex`;
  - UCForward1's `SetFocus`;
  - `Align` and `Default` on a control without Alignable or DefaultCancel.

  The data members on a control with `DataBindingBehavior = 1` gave the same error.
- **Visible read False on every instance in Form_Load,** before the form was shown, and True once it was.

### Focus, Tab and access keys

- **Tab skips** a control with CanGetFocus False, with ForwardFocus True, and with InvisibleAtRuntime. It stops on every
  other instance, the windowless one included, and on `cmdIn` inside UCCont1 as a stop of its own.
- **A control with CanGetFocus False or InvisibleAtRuntime has no TabIndex**, as the extender table shows. VB6 also drops
  the `TabIndex` its `.frm` line gave it, which leaves a gap. The form listed cmdOut at TabIndex 17 and Command1 at 16,
  past the end, and they took the two free numbers instead, 3 and 8, in the order the form lists them. Setting
  `Text1.TabIndex = 12` later renumbered the rest from 0, without the two controls.
- **SetFocus** works on the windowed and the windowless controls alike. On UCNoFocus1, UCForward1 and UCInvis1 it is
  438.
- **The focus events.** Each row lists the events in the order they fired:

| Focus moving | Events |
|---|---|
| from an intrinsic control to a windowed UserControl | its `EnterFocus`, the form's `UCx1_GotFocus`, its `GotFocus` |
| from a windowed UserControl to an intrinsic | its `LostFocus`, its `ExitFocus`, the form's `UCx1_LostFocus`, then the intrinsic's GotFocus |
| from one UserControl to another | the new one's `EnterFocus`, the old one's `LostFocus` and `ExitFocus`, the form's LostFocus for the old one, the form's GotFocus for the new one, the new one's `GotFocus` |
| from an intrinsic to the windowless UserControl | the form's `UCWless1_GotFocus` first, then its `EnterFocus` and `GotFocus` |

- **An access key** is pressed with Alt. A plain `q` with focus on Command2 did nothing.
  - On a control that can take focus, Alt+Q raises `AccessKeyPress` with **113**, the lower-case letter, and then moves
    focus to it, `EnterFocus` coming after `AccessKeyPress`. With focus already there, a second Alt+Q raised
    `AccessKeyPress` again in two passes and nothing in a third.
  - **ForwardFocus True:** Alt+W moved focus to Text2, the next control in tab order, from Text1, from UCPlain1, from
    Command2 and from UCAccess1. UCForward raised no `AccessKeyPress` and no focus event. In one earlier pass, with focus
    on UCAccess1, Alt+W moved nothing. That wasn't seen again.
  - **CanGetFocus False:** Alt+Z raised nothing on UCNoFocus, and focus went to the first control in tab order that can
    take it. That was Text1, at TabIndex 1 after the Label. Once Text1 had been moved to 12, it was UCPlain1.
  - **A UserControl given focus by another control's access key gets that key.** UCPlain1 has no access keys, yet it
    raised `AccessKeyPress` 122 when Alt+Z forwarded focus to it, and 116 when the Label's `&T` did.
- **DefaultCancel True, with the form setting `UCDefCan1.Default = True` and `.Cancel = True`:**
  - `Ambient.DisplayAsDefault` became True at once, with `AmbientChanged "DisplayAsDefault"`.
  - Enter with focus in Text1 raised `AccessKeyPress` 13 on UCDefCan, and Text1's KeyPress saw nothing. Esc raised
    `AccessKeyPress` 27.
  - `DisplayAsDefault` went False each time a CommandButton took focus, and True again when focus left it, with
    `AmbientChanged` each time. That is the default CommandButton's own behaviour.
  - With focus on Command2, Enter clicked Command2 and reached UCDefCan not at all.

### InvisibleAtRuntime

- **UCInvis raised Initialize, ReadProperties and Terminate, and nothing else:** no Resize, Paint, Show or Hide.
  Every other control raised Resize as it loaded, Show after Form_Load and before Form_Activate, Paint once shown, and
  Hide before its Terminate when the form unloaded.
- **Its window exists and is never shown.** `UserControl.hWnd` is nonzero and `IsWindowVisible` is 0. The screen pixel
  at its centre was the form's red.
- **Its extender has almost nothing,** as the table shows. `Set cmdOut.Container = UCInvis1` is error 425.

### ControlContainer

- **`UserControl.ContainedControls.Count`** is 1 on UCCont, for `cmdIn`, and 0 on every other control. The others raised
  no error on reading it.
- **`cmdIn.Container.Name`** is `UCCont1`, and its Left and Top, 120 and 120, are measured inside the control.
- **`Set cmdOut.Container = UCCont1` works**, and cmdOut keeps its Left and Top, 2880 and 4000, now inside UCCont1.
  `Set cmdOut.Container = Me` puts it back.
- **`Set cmdOut.Container = UCPlain1`** is error **425**, "Invalid object use", and cmdOut stays on the form.

### Alignable

`UCAlign1.Align = 2` raised nothing and put the control at Left 0, Top 5100, Width 9000 and Height 900, on a form whose
ScaleWidth and ScaleHeight are 9000 and 6000. So it sits along the bottom edge, at the form's full width and its own
height. `UCPlain1.Align = 2` is 438.

### Windowless and BackStyle

- **Windowless:**
  - `UserControl.hWnd` is 0, with no error, and HasDC is True.
  - It takes focus by Tab and by SetFocus, as above.
  - The pixel at its centre was its own green, so its background is painted.
- **Every windowed control** has a nonzero hWnd, visible once the form is shown.
- **BackStyle 0, transparent:** the pixel at UCTrans1's centre was the form's red, not its green BackColor. With nothing
  drawn on it, the control's window shows what lies behind it. UCPlain1, opaque, showed green. ClipBehavior, HitBehavior,
  MaskColor and MaskPicture, which decide what a transparent control shows and where it takes clicks, aren't measured
  here.

### Event order, for reference

- **Initialize** ran in the form's order, with the windowless control last. Form1's Controls collection also lists the
  windowless controls last, the Label and UCWless1.
- Each control then raised **ReadProperties**, with **Resize** at its size, 1500×900. UCAlign raised Resize again when
  Form_Load set its Align.
- **Show** came after Form_Load and before Form_Activate, in the same order. The first **Paint** was the windowless
  control's, then the rest in order.
- **On Unload,** each raised **Hide** then **Terminate**, in the same order again.

### Ambient, at design time and at run time (2026-11-16, #4149, design-time, IDE, SP6)

Measured for #4149, which refuses every Ambient member but `DisplayAsDefault`. vb6.exe SP6, the IDE and `/make`.

**The setup:** a Standard EXE project holding a UserControl, `AmbCtl`, sited as `AmbCtl1` on its form `AmbForm`. The form was given values distinct from the defaults:
- `BackColor = &H00C0FFFF&`;
- `ForeColor = &H000000FF&`;
- `Font` Arial 12 Bold.

The control's `ReadProperties`, `InitProperties` and `Show` each append one line to a file with every Ambient member, read early-bound, each under its own error capture. Three runs:
- **design time:** the form's designer opened in the IDE;
- **F5** in the IDE;
- **the made EXE.**

| Ambient member | Design time | F5 in the IDE | The EXE |
|---|---|---|---|
| `UserMode` | **False** | **True** | **True** |
| `BackColor` | `&HC0FFFF`, the form's | the same | the same |
| `ForeColor` | `&HFF`, the form's | the same | the same |
| `Font` | Arial, 12, Bold True, Italic False (a `Font` object) | the same | the same |
| `DisplayName` | `AmbCtl1`, the instance's name | the same | the same |
| `LocaleID` | 1033 (&H409) | the same | the same |
| `TextAlign` | 0 | 0 | 0 |
| `ScaleUnits` | `Twip`, a String | the same | the same |
| `ShowGrabHandles` | False | False | False |
| `ShowHatching` | **True** | **False** | **False** |
| `SupportsMnemonics` | True | True | True |
| `RightToLeft` | False | False | False |
| `MessageReflect` | True | True | True |
| `DisplayAsDefault` | False | False | False |
| `UIDead` | False | False | False |

- **Events:** design time and run time both ran `ReadProperties` then `Show`. `InitProperties` never ran, since the instance already existed in the `.frm`.
- **Only two members differ between design and run: UserMode and ShowHatching.** The rest come from the container either way: its colours, its font, the instance's name, and the locale.
- **`/make` itself loads the control at design time.** Building the EXE from the command line ran `ReadProperties` twice, with UserMode False and ShowHatching True, and no `Show`. A control that does work in `ReadProperties` does it during a build too.
- **Not measured:**
  - a form with `RightToLeft` True;
  - a container other than a form (a Frame or a PictureBox). A PictureBox was measured on 2026-11-18, in the next
    section: its UserControl takes its ambients from the form. So does a Frame's, measured the same day;
  - `Palette`;
  - `LocaleID` under another locale;
  - `AmbientChanged` when the form's colours change at design time.

### AmbientChanged when a form's colours or font change at run time (2026-11-18, #4448, SP6)

**The question.** When a running form changes its BackColor, ForeColor or Font, does a UserControl it hosts get
`AmbientChanged`? With which `PropertyName`, how many times, and in what order against the form's own events? And
where does a UserControl inside a PictureBox take its ambients from?

**The probe.** A Standard EXE, `AmbProbe`, whose form hosts two instances of one private UserControl:
- `UC11`, directly on the form;
- `UC2`, inside a PictureBox, `Picture1`. The PictureBox comes before `UC11` in the `.frm`.

The UserControl logs each of its events to a file. In `AmbientChanged` it also logs what `Ambient` reads at that
moment:

```vb
Private Sub UserControl_AmbientChanged(PropertyName As String)
    L "UC " & nm & " AmbientChanged """ & PropertyName & """ | " & Amb()
End Sub
' Amb() returns Ambient.BackColor and ForeColor in hex, and Ambient.Font's Name, Size, Bold and Italic.
```

The form logs its own events, and a marker line before each change:
- **In `Form_Load`:** it changes BackColor and FontName.
- **From a Timer:** it makes the changes in the table below, one statement each, then `DoEvents` and `Unload Me`.

**Builds:** `/make` as native code (`CompilationType=0`) and as p-code (`CompilationType=-1`), with VB6.EXE 6.00.9782
(SP6) and MSVBVM60 6.00.9848, in the `Win10` guest.
- **Runs:** each build ran twice, in session 0 through PowerShell Direct and in the signed-in console session.
- **The four runs logged the same lines,** except that no Paint event fired in session 0.

| Statement | `AmbientChanged` raised | What `Ambient` read inside it |
|---|---|---|
| `Me.BackColor = &HC0FFC0`, in `Form_Load` | `"BackColor"`, on UC2 then UC11 | BackColor `C0FFC0` |
| `Me.FontName = "Tahoma"`, in `Form_Load` | `"Font"`, on UC2 then UC11 | Font Tahoma, 8.25 |
| `Me.BackColor = &HFF` | `"BackColor"`, on UC2 then UC11 | BackColor `FF` |
| `Me.BackColor = &HFF` again, unchanged | nothing | |
| `Me.BackColor = &H8000000F`, a system colour | `"BackColor"` | BackColor `8000000F`, the system colour itself |
| `Me.ForeColor = &HFF0000` | `"ForeColor"` | ForeColor `FF0000` |
| `Me.ForeColor = &HFF0000` again, unchanged | nothing | |
| `Me.FontName = "Arial"` | `"Font"` | Arial, 8.25 |
| `Me.FontSize = 14` | `"Font"` | Arial, **14.25** |
| `Me.Font.Bold = True`, on the Font object | `"Font"` | Bold True |
| `Me.FontItalic = True` | `"Font"` | Italic True |
| `Me.FontItalic = True` again, unchanged | **`"Font"`, again** | Italic True |
| `Set Me.Font = f`, a new StdFont set to Courier New, 10 | `"Font"` | Courier New, **9.75**, Bold False, Italic False |
| `f.Bold = True`, on that StdFont after the `Set` | `"Font"` | Bold True |
| `Me.Caption = "x"` | nothing | |
| `Picture1.BackColor = &HFF00` | nothing, on either instance | |
| `Picture1.FontName = "Arial Black"` | nothing, on either instance | |

- **Synchronous, and once per instance.** Each `AmbientChanged` was logged between its change's marker and the next
  marker, so it ran inside the assignment, before the next statement.
  - Each instance got exactly one per change, UC2 before UC11.
  - That's the order the two loaded in, which is also their order in the `.frm`. Which of the two decides it is
    unmeasured.
- **An unchanged colour raises nothing; an unchanged font property still raises it.**
  - Assigning BackColor or ForeColor its current value was silent.
  - Assigning FontItalic its current value raised `"Font"` again.
- **Changes made through the form's Font object raise it.**
  - `Me.Font.Bold = True` raised `"Font"`.
  - So did changing a StdFont after it was `Set` as the form's Font, and `Ambient.Font` then read Bold True. So the form
    kept that object rather than a copy. That's reasoned from the reading, not checked by comparing the references.
- **Sizes read back as stored, not as assigned:** 14 read 14.25, and 10 read 9.75.
- **In `Form_Load`, before the form is shown,** the event fires the same way, before `Form_Resize` and the
  UserControls' `Show`.
- **A UserControl in a PictureBox takes its ambients from the form, not the PictureBox.**
  - UC2, inside `Picture1`, got every one of the form's changes.
  - Its `Ambient.BackColor` and `Ambient.Font` read the form's values, `C0FFC0` and Tahoma, while `Picture1` still had
    its defaults, `8000000F` and MS Sans Serif.
  - Changing `Picture1`'s BackColor and FontName raised nothing on it.
- **A UserControl in a Frame does the same** (a second run the same day, native and p-code, with identical logs).
  - **The probe:** the same program with a Frame, `Frame1`, after `UC11` in the `.frm`, holding a third instance, `UC3`.
    The Timer also set `Frame1.BackColor = &HFF00FF`, `Frame1.FontName = "Arial Black"` and `Frame1.ForeColor = &HFF`.
  - **The order:** UC3 got every one of the form's changes, after UC2 and UC11, which is file order again.
  - **Its reads:** its `Ambient` read the form's values, while `Frame1` kept its own defaults.
  - **The Frame's own changes,** all three, raised nothing on any instance.
  - **Loading:** UC3 loaded third (Initialize, `ReadProperties`, Resize) and was shown, hidden and terminated third.
- **Paint, in the console session:**
  - **The shown form:** `Form_Paint`, then `Picture1_Paint`, then each UserControl's Paint, UC2 then UC11. All of them
    came after `Form_Activate` and before the Timer's first change.
  - **After the changes:** none raised a Paint event on the form, the PictureBox or either UserControl, through to the
    `DoEvents` before `Unload Me`.
  - **In session 0,** no Paint event fired at all.
- **During `/make`:** the build loaded the two instances twice. Each time it ran Initialize, `ReadProperties` with
  UserMode False, and Resize for each instance in `.frm` order, then Terminate for each. No `AmbientChanged` fired.
  That agrees with the "`/make` itself loads the control" row above, and adds that Resize and Terminate fire too.
- **In HexIDE:** before #4448, `AmbientChanged` was raised only for `DisplayAsDefault`, and `Ambient` reads refused on a
  UserControl that wasn't directly on a form. #4448 (PR #4657) raises these events and lets a PictureBox's or a
  Frame's UserControl read the form's ambients.

### In HexIDE

None of these properties is acted on, so a control VB6 hides is drawn (#1631).

### Ambient on other containers, at design time, and `Ambient.Palette` (2026-12-22, #7581, SP6)

**The question.** #4448 measured `Ambient` for a UserControl on a form, a PictureBox and a Frame. What does it give on
another UserControl, on an SSTab page and inside a Toolbar? What does it give at design time? And what is
`Ambient.Palette`?

**The probe.**
- **`UCA`, a private UserControl,** logs 17 reads with `Err.Number` from a public `Report` method: `BackColor`,
  `ForeColor`, `Font.Name`, `Font.Size`, `DisplayName`, `UserMode`, `ScaleUnits`, `TextAlign`, `LocaleID`,
  `DisplayAsDefault`, `MessageReflect`, `ShowGrabHandles`, `ShowHatching`, `SupportsMnemonics`, `TypeName(Palette)`,
  `Palette Is Nothing`, and `Palette.Handle <> 0`. ReadProperties logs the same reads.
- **The hosts,** each with its own colours and font:
  - `Form1`: `&HC0FFC0&`, `&H800000&`, Arial 9.75;
  - `UCHost`, a second UserControl on `Form1`, holding an instance named `Inner`: `&HFFC0C0&`, `&H8000&`, Courier New
    9.75;
  - an SSTab page: `&H80FFFF&`, red, Times New Roman 11.25;
  - an MSComctlLib 6 `Toolbar`, `A3`'s container, given no colours or font of its own.
- **The run:** hexide-docs specified it, and hexide-frm built it with `/make` as native code and as p-code and ran it
  unelevated on the Win10 guest's console. The two builds logged the same lines.
- **Design time:** `Form1`'s designer was opened in a fresh vb6.exe, where ReadProperties ran for each saved instance.
  InitProperties for a newly drawn instance wasn't measured.

**Every read returned with no error, from every host.** The colours, font and `DisplayName` came back as follows:

| Host | BackColor, ForeColor, font | DisplayName |
|---|---|---|
| `Form1` | the form's | `A1` |
| inside `UCHost` | `UCHost`'s: `&HFFC0C0&`, `&H8000&`, Courier New | `Inner` |
| an SSTab page | **the form's**, not the SSTab's | `A2` |
| inside the Toolbar | the form's | `A3` |

The rest were the same from every host at run time: `UserMode` True, `ScaleUnits` `Twip`, `TextAlign` 0, `LocaleID`
1033, `DisplayAsDefault` False, `MessageReflect` True, `ShowGrabHandles` False, `ShowHatching` False and
`SupportsMnemonics` True.

**`Ambient.Palette`:** `TypeName` is `Picture`, it isn't Nothing, and its `Handle` is 0.

**At design time,** the instances on `Form1`, the SSTab page and the Toolbar read `UserMode` False and **`ShowHatching`
True**, with every other value as at run time. `Inner`, inside `UCHost`, read `UserMode` True and `ShowHatching` False
at design time: its host was running on the designer.

**What it shows.**
- **A UserControl is an ambient provider, and an SSTab isn't.** On an SSTab page, `Ambient` reads the form's values, not
  the SSTab's. The Toolbar, which had no colours of its own, passed the form's through too.
- **Nothing here raises.** Every member was readable from every host, at design time as well as at run time.
- **`Palette` is a Picture with no palette:** handle 0.

## Ambient on an MDI form's Toolbar and in a ControlContainer UserControl, and what Palette is (2026-12-22, #7699, `/make`, native and p-code, SP6)

**The question.** #7581 measured Ambient for a UserControl on a form and in other hosts. An MDIForm's Toolbar, a child
placed in a `ControlContainer` UserControl in the .frm, and `TypeOf` on `Ambient.Palette` were left.

**The probe.** VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on 2026-12-22 (hexide-int). The two builds logged the same lines. `Form1` has BackColor &HFFFF, ForeColor &HFF and Arial 14.25. The MDIForm has BackColor
&HFF00, and nothing else saved. The child logged Ambient in `ReadProperties` and after the form was shown, with the
same values both times.

| Host | BackColor | ForeColor | Font | UserMode | `UserControl.Parent` | `Extender.Container` |
|---|---|---|---|---|---|---|
| a Toolbar on the MDIForm | &HFF00, the MDIForm's | &H80000008 | MS Sans Serif 8.25 | True | the MDIForm | the Toolbar |
| a Toolbar on `Form1` | &HFFFF | &HFF | Arial 14.25 | True | `Form1` | the Toolbar |
| a ControlContainer UserControl on Form1 | &HFFFF | &HFF | Arial 14.25 | True | `Form1` | the holder |
| `Form1` itself | &HFFFF | &HFF | Arial 14.25 | True | `Form1` | `Form1` |

`ScaleUnits` was "Twip", `UIDead` False and `TextAlign` 0 in each.

**`Ambient.Palette`,** the same on the form, in the holder and on the MDIForm's bar: `TypeName` "Picture", not
Nothing, `Type` 0 and `Handle` 0. `TypeOf p Is` was True for `Picture`, `StdPicture`, `IPictureDisp` and `Object`.

**So the ambient values are the form's, not the nearest container's** (discriminating:
`a ControlContainer UserControl on Form1`; rules out the holder supplying its own). The holder's own BackColor was &HFF00FF,
its ForeColor &HFF0000 and its font Courier New 12, and none of them showed. (Corrected 2026-12-22 from the probe's
`Holder.ctl`: this said they were left at their defaults.)

## `Show` and `Hide` when the control is hidden before its first `Show` (2026-12-25, #6899, `/make`, native and p-code, SP6)

**The question.** `Form1.Show` doesn't raise a UserControl's `Show` at once. It comes with the next messages. What if the control or the form is hidden before then? PR #8090 raised `Hide` and then `Show`, with nothing measured to go by.

**The probe.** VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run unelevated on a Windows 10 guest's console on
2026-12-25 (hexide-vb6), en-GB, one project for each row. `Form1` holds one UserControl, `x`, whose `Show`, `Hide` and `Paint`
handlers log. The statements are in `Sub Main`, and `DoEvents` runs once at the end, before `Unload Form1`. Native and p-code logged the same lines.

| Statements | Events |
|---|---|
| `Form1.Show`, `x.Visible = False`, `DoEvents` | **none** |
| `Form1.Show`, `x.Visible = False`, `x.Visible = True`, `DoEvents` | Show and Paint, in the `DoEvents`; Hide at the `Unload` |
| `Load Form1`, `x.Visible = False`, `Form1.Show`, `DoEvents` | none |
| `Form1.Show`, `DoEvents`, `x.Visible = False` | Show and Paint in the `DoEvents`; Hide at the assignment, before the next line |
| `Load Form1`, `Form1.Show`, `Form1.Hide`, `DoEvents` | **Show, in the `DoEvents`, with the form already hidden;** Hide at the `Unload` |

- **A `Hide` comes only after a `Show`.** Hidden first, the control gets neither.
- **`Hide` runs inside the assignment, and `Show` waits** for messages. (discriminating: the fourth row beside the first)
- **The waiting `Show` is stopped by hiding the control, and not by hiding the form.** In the last row it came although `x.Visible` read False by then, which no statement had set.
  (discriminating: the last row beside the first)

**Not measured:** a control in a hidden Frame; the IDE; a control whose form is modal.
