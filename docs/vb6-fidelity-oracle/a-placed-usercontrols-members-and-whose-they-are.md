## A placed UserControl's members, beside a PictureBox's, and whose they are (2026-12-28, #9090, `/make`, native and p-code, SP6)

**The question.** VB6 gives a UserControl on a form `Left`, `Visible`, `ToolTipText` and so on by itself, through its Extender. Do these take and refuse the same as on VB6's own controls? When do their values arrive? And what does the form get when the control has a public member of the same name?

**The probe.** Three programs, native and p-code alike. The first asks 660 statements, each in a procedure of its own, on a PictureBox and on two UserControls, one with `CanGetFocus` True and one with False, by their own type and through `As Object`.

### Which members there are

| | `CanGetFocus` True | `CanGetFocus` False |
|---|---|---|
| `Name`, `Index`, `Tag`, `Parent`, `Container`, `Left`, `Top`, `Width`, `Height`, `Visible`, `ToolTipText`, `WhatsThisHelpID`, `DragMode`, `DragIcon`, `Drag`, `Move`, `ZOrder`, `ShowWhatsThis`, `Object` | yes | yes |
| `TabIndex`, `TabStop`, `CausesValidation`, `HelpContextID`, `SetFocus` | yes | **no: 438, or it doesn't compile** |
| `Enabled`, `Refresh`, `hWnd`, `BackColor` and all others | **no** | no |

**What is there answers exactly as on the PictureBox,** the errors included: of 105 questions 67 have one answer on all three controls and both ways of binding, and the others differ by the members above, the control's name and type, or by the binding alone.

**What only the binding changes,** on the PictureBox as well:

| | by its own type | through `As Object` |
|---|---|---|
| `c.Tag = True`, `c.ToolTipText = True` | `True` | **`-1`** |
| Null for `Tag`, `Left`, `Visible`, `TabStop`, `HelpContextID`, `WhatsThisHelpID`, `DragMode` | error 94 | **error 13** |
| `Set c.DragIcon = Text1` | error 13 | **error 481** |
| `c.DragIcon = Empty` | error 424 | **error 13** |
| `c.DragIcon = 5`, `c.Drag 1, 2`, `c.Move` without arguments | doesn't compile | 13, 450, 450 |
| `c.Name = "x"`, `c.Index = 1` | doesn't compile | 382 |

### When the values arrive

A UserControl on a form, with everything set in the form's file. "Not yet" is the value a new control has.

| | `Initialize` | `Resize`, then `ReadProperties` | `Form_Load` | `Show` |
|---|---|---|---|---|
| `Name`, `Left`, `Top`, `Width`, `Height`, `TabIndex`, `TabStop`, `Visible`, `Tag`, `DragMode` | **error 398** | there | there | there |
| `HelpContextID`, `WhatsThisHelpID`, `ToolTipText`, `CausesValidation` | error 398 | **not yet: 0, 0, empty, True** | there | there |

- The order is Initialize, Resize, ReadProperties, the form's `Form_Load`, `Show`.
- So a control that reads its own tool tip in `ReadProperties` gets nothing.
- What the form sets in `Form_Load`, the control sees in `Show`.
- **`Index` is error 343** for a control that isn't in an array.
- **A control added in code** with `Controls.Add` has Initialize, **InitProperties**, Resize, and in InitProperties a `Width` of 3000 and a `Height` of 1125, then 900 and 600, the size of its designer.
- **VB6 loads the form while it compiles, too,** and the control's code runs: then all values are there in ReadProperties, and `Index` is -1.
- The Extender inside the control and the form outside see one value: `Extender.DragMode = 1` in the control reads 1 from the form, and the other way round. `Extender.DragMode = 2` is 380.

### Two members of one name

A UserControl with `Public Property Get <name>() As Long`, which gives 42, for 40 names, on five kinds of control. **VB6 compiles every one, without a word.**

**The Extender wins only for what it has on that control. Every other name is the control's own.**

| The name | The form gets |
|---|---|
| `hWnd`, `ScaleX`, `ScaleY`, `Enabled`, `Refresh`, `Caption`, `hDC`, `BackColor`, `DataField`, `DataSource`, `DataChanged`, `DataBindings` | **42** on all five |
| `Default`, `Cancel` | 42. **With `DefaultCancel` True the Extender's,** False |
| `Align` | 42. **With `Alignable` True the Extender's,** 0 |
| `Negotiate` | 42. With `Alignable` True 42 by its own type, and **error 393 through `As Object`** |
| `TabIndex`, `TabStop`, `CausesValidation`, `HelpContextID`, `SetFocus` | the Extender's. **With `CanGetFocus` False 42** |
| `Width`, `Height`, `Visible`, `ToolTipText`, `Container`, `Move`, `ZOrder`, `Drag`, `DragMode`, `DragIcon`, `WhatsThisHelpID`, `ShowWhatsThis` | the Extender's. **With `InvisibleAtRuntime` True 42** |
| `Left`, `Top` | the Extender's. With `InvisibleAtRuntime` True 42 by its own type, and **error 393 through `As Object`** |
| `Name`, `Index`, `Tag`, `Parent`, `Object` | always the Extender's |

- **So a control with `InvisibleAtRuntime` True has only `Name`, `Index`, `Tag`, `Parent`, `Object`, and `Left` and `Top`,** from the Extender. It has no `TabIndex` and what goes with it either.
- A property with the name of one of the Extender's methods can't be read from the form: `r = u1.Move`, `.ZOrder`, `.Drag`, `.SetFocus` and `.ShowWhatsThis` don't compile, and through `As Object` they are 438.
- `u1.Object.<name>` wasn't asked.
