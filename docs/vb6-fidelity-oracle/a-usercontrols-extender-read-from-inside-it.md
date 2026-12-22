## A UserControl's Extender read from inside it, and the order of its first events (2026-12-12, #6701, #6685, `/make`, native and p-code, SP6)

**The question.** [Loading an element of a UserControl array](loading-an-element-of-a-usercontrol-array.md) measured
`Extender.Index` and `Extender.Width` from inside a UserControl. #6701 asks for the rest of what a UserControl reads
through its `Extender`:
- the extender's other members;
- from which event on each one can be read;
- what an assignment through it does.

#6685 asks three things about a project UserControl inside another, when the outer one is an element of a control
array:
- what `Load` of a new outer element runs;
- where the inner `Hide` comes on unload;
- whether an event raised from the inner `Terminate` reaches the outer control.

**The probe.**
- **Build:** VB6 SP6 (VB6.EXE 6.00.9782), `/make`, native code and p-code, on a clone of the oracle VM. Each EXE ran on
  the guest's console, started as an interactive scheduled task.
- **`UcX`** is a UserControl with:
  - a `Value` property that ReadProperties reads and WriteProperties writes, with a default of 0;
  - `Public Event Changed(ByVal n As Long)`;
  - no `Enabled` property of its own.
- **What `UcX` logs:** in ReadProperties, Resize, Show and Hide, under `On Error Resume Next`, it logs each of these
  members of `Extender`, or the error number it raised: `Name`, `TypeName(Extender)`, `Index`, `Left`, `Top`, `Width`,
  `Height`, `Visible`, `Tag`, `Enabled`, `TypeName(Extender.Parent)` and `TypeName(Extender.Container)`.
- **What else `UcX` does:**
  - its first Show reads `Extender.NoSuch`, then assigns `Extender.Left = 777` and reads it back;
  - its Terminate raises `Changed(99)`, logging a line before and after.
- **`Outer`** is a UserControl holding one `UcX`, `Inner1`. `Inner1` is saved at Left 120, Top 240, Width 1200,
  Height 900, with Tag `inner` and `Value` 42. `Outer` logs its own events, and its `Inner1_Changed` handler logs what
  it gets.
- **Project A's `Form1`** holds two `UcX` controls:
  - `Badge1`, saved at Left 240, Top 360, Width 1200, Height 900, with Tag `t1` and `Value` 7;
  - `BadgeA(2)`, an element of a control array, saved at Left 1800, Top 1500, Width 900, Height 600.

  `Form_Load` logs what the form reads from `Badge1`. `Sub Main` loads the form, shows it and calls `DoEvents`. Then it
  sets `Badge1.Width = 2000`, runs `Load BadgeA(3)` and `BadgeA(3).Visible = True`, calls `DoEvents`, and unloads the
  form.
- **Project B's `Form1`** holds `OuterA(0)`, an element of an array of `Outer`. `Sub Main` loads and shows the form,
  runs `Load OuterA(1)`, sets its Top and makes it visible, calls `DoEvents`, and unloads the form.
- **Two runs.** In run 1, Initialize read the same `Extender` members as the other events. In run 2, Initialize logged
  only its own name. The two runs gave different orders, so the rows below say which run they come from.

**Native code and p-code logged the same lines in every run.**

### Reading the extender in Initialize changes the order

Every `Extender` member raised **398** in Initialize. That attempt also changed the order of the events after it:

| | Run 2: Initialize logs only its name | Run 1: Initialize reads `Extender` |
|---|---|---|
| `Badge1` and `BadgeA(2)`, at form load | Initialize, **ReadProperties, Resize** | Initialize, **Resize, ReadProperties** |
| `Load BadgeA(3)` | Initialize, ReadProperties, Resize | Initialize, Resize, ReadProperties |
| `OuterA(0)` at form load, holding `Inner1` | `Outer`'s Initialize; `Inner1`'s Initialize, ReadProperties and Resize; `Outer`'s ReadProperties, then Resize | `Inner1`'s Initialize, Resize and ReadProperties; then `Outer`'s Initialize line; `Outer`'s Resize, then ReadProperties |
| `Load OuterA(1)` | the same as `OuterA(0)` at form load | the same as `OuterA(0)` at form load |

In run 1, `Outer`'s Initialize read its extender before writing its log line. `Inner1`'s three events came before that
line, so `Inner1` loaded during `Outer`'s Initialize.

[Loading an element of a UserControl array](loading-an-element-of-a-usercontrol-array.md) read the extender in
Initialize, and its order is run 1's. [A project UserControl inside another](a-usercontrol-inside-another-and-its-events.md)
didn't, and its order is run 2's.

### What the extender reads (run 2)

| `Extender.` | `Badge1` at form load: ReadProperties, Resize and Show | `BadgeA(2)` at form load | `BadgeA(3)`, ReadProperties inside `Load` | `BadgeA(3)`, Resize inside `Load` | `Inner1` inside `OuterA(0)` |
|---|---|---|---|---|---|
| `Name` | Badge1 | BadgeA | BadgeA | BadgeA | Inner1 |
| `TypeName(Extender)` | UcX | UcX | UcX | UcX | UcX |
| `Index` | **343** | 2 | 3 | 3 | 343 |
| `Left`, `Top` | 240, 360 | 1800, 1500 | **0, 0** | **777**, 1500 | 120, 240 |
| `Width`, `Height` | 1200, 900 | 900, 600 | **0, 0** | 900, 600 | 1200, 900 |
| `Visible` | True | True | **False** | False | True |
| `Tag` | t1 | empty | empty | empty | inner |
| `Enabled` | **438** | 438 | 438 | 438 | 438 |
| `TypeName(Parent)`, `TypeName(Container)` | Form1, Form1 | Form1, Form1 | Form1, Form1 | Form1, Form1 | **Outer, Outer** |

- **In Initialize, every member raised 398,** in both runs and for every control.
- **`Extender.NoSuch`,** read in Show, raised 438.
- **`Extender.Left = 777`,** in Show, raised nothing and read back 777 at once. After `Form1.Show` returned, the form's
  own `Form1.Badge1.Left` read 777 too. `Inner1` took the assignment the same way.
- **`Badge1.Width = 2000`** from `Sub Main` ran `Badge1`'s Resize, which read Width 2000.
- **In `Form_Load`, the form read `Badge1` as Left 240, Top 360, Width 1200, Height 900, Tag `t1` and Visible False.**
  The control's own extender had read Visible True in ReadProperties and Resize, before `Form_Load`.
- **`BadgeA(3)`'s Resize inside `Load` read Left 777,** which was `BadgeA(2)`'s Left after its Show had set it, not its
  saved 1800. `BadgeA(3)`'s Show, after `Visible = True`, read the same values with Visible True.
- **In run 1,** `BadgeA(3)`'s Resize came first inside `Load`, and both it and ReadProperties read 0 for Left, Top,
  Width and Height. At form load, both runs read the values in the first column in all three events.

### A UserControl array element holding a project UserControl (#6685)

- **`Load OuterA(1)`, run 2:**
  1. `Outer`'s Initialize.
  2. `Inner1`'s Initialize, ReadProperties and Resize. ReadProperties read `Value` 42, the `.ctl`'s saved value.
     `Inner1` stood at Left 120, its own saved place in `Outer`. That's not the 777 that `OuterA(0)`'s `Inner1` had
     been moved to.
  3. `Outer`'s ReadProperties, where `Inner1.Value` read 42, then `Outer`'s Resize.
  4. After `Visible = True` and `DoEvents`: `Inner1`'s Show, then `Outer`'s.
- **`Outer` got ReadProperties, never InitProperties,** at form load and in `Load`. That's although `OuterA(0)` was
  saved with no custom property, only its place and size.
- **Unloading the form, both runs:** element by element in index order, `Outer`'s Hide, then `Outer`'s Terminate,
  then `Inner1`'s Hide, with its extender reading Visible False, then `Inner1`'s Terminate.
- **The raise from `Inner1`'s Terminate** ran with no error, and `Outer`'s `Inner1_Changed` didn't run. `Outer` had
  terminated first.

### More of the extender, and what `Load` reads from the template (runs 3 to 5, 2026-12-12, #6701, #6800)

**The probe.** Run 2's project A again, with nothing touching the extender in Initialize. Each element's Show now also
read the members below through `Extender`, then made the assignments below, each under `On Error Resume Next`. After
every element's Show, the form moved `Badge1` and loaded `BadgeA(3)`, as in run 2.
- **Run 4** added a line to UcX's WriteProperties, which writes `Value`, logging that it ran.
- **Run 5** was run 4 without the `Extender.Value` and `Extender.Tag` assignments.

Native and p-code logged the same lines in every run. `Badge1` was saved with `Value` 7, and `BadgeA(2)` with none.

| Read in Show, through `Extender` | `Badge1` | `BadgeA(2)` | `BadgeA(3)`, after `Load` |
|---|---|---|---|
| `Value` | 7 | 0 | 5 |
| `TabIndex` | 0 | 1 | 2 |
| `TabStop` | True | True | True |
| `ToolTipText` | "" | "" | "" |
| `HelpContextID`, `WhatsThisHelpID`, `DragMode` | 0, 0, 0 | 0, 0, 0 | 0, 0, 0 |
| `Default`, on a UserControl without `DefaultCancel` | **438** | 438 | 438 |
| `TypeName(Extender.Object)` | "UcX" | "UcX" | "UcX" |
| `Extender.Object.Value` | 7 | 0 | 5 |

| Assigned in Show, through `Extender` | Read back through `Extender` |
|---|---|
| `Top = 999` | 999 |
| `Width = 1111` | 1111. The control's Resize ran inside the statement, with the new Width |
| `Height = 333` | 333. The control's Resize ran inside the statement, with the new Height |
| `Tag = "zz"` | "zz" |
| `Value = 5` | the UserControl's own Property Let ran: its `Value` read 5 |

After both elements' Show, the form read `Badge1.Top`, `Width`, `Height`, `Tag` and `Value` as 999, 1111, 333, "zz"
and 5.

**`Load BadgeA(3)`, with `BadgeA(2)` changed by those assignments.** In run 4 the events came in this order:

| Event | Logged |
|---|---|
| `BadgeA(2)`'s **WriteProperties** | it wrote `Value` 5 |
| `BadgeA(3)`'s Initialize | |
| `BadgeA(3)`'s ReadProperties | `Value` read 5. The extender's Tag read "zz", and its Left, Top, Width and Height 0 |
| `BadgeA(3)`'s Resize | the extender's Left 777, Top 999, Width 1111, Height 333 and Tag "zz" |

Run 3 logged the same lines without the WriteProperties line. In run 5, with the template's `Value` and `Tag` left
alone, `BadgeA(2)`'s WriteProperties still ran first, writing `Value` 0. `BadgeA(3)` then read `Value` 0 and Tag "".

So in these runs, `Load` of a UserControl array element asked the template for its properties as they stood, through
its WriteProperties, before the new element's Initialize. The new element's ReadProperties read those properties and
the template's current Tag. Its place and size came at Resize (scope: the rows above). Run 2's `BadgeA(3)` rows
couldn't show this, because nothing changed the template's `Value` or `Tag` there.

### Not measured

- Extender reads in InitProperties: every control here was saved, so none ran it.
- Assigning `Visible` through the extender, and members not read in run 3, such as `Container.Name` and `Cancel`.
- A UserControl with an `Enabled` property of its own.
- Three levels of nesting, and `Load` of an array element inside an outer UserControl.

### InitProperties, Enabled beside the control's own, and the extender's other members (2026-12-14, #6899, `/make`, native and p-code, SP6)

**The question.** The runs above left four uses of the extender unmeasured: any read in `InitProperties`; `Enabled` on a
UserControl that has an `Enabled` property of its own; assigning `Visible`; and the other members (`Cancel`,
`DragIcon`, the methods `Drag`, `Move`, `SetFocus`, `ShowWhatsThis` and `ZOrder`, and the data-binding members).

**The probe.** Three UserControls in one Standard EXE:
- `UcX`, with no properties of its own;
- `UcE`, with a `Public Property Get` and `Let Enabled` passing through to `UserControl.Enabled`;
- `UcD`, the same with `Attribute Enabled.VB_UserMemId = -514`, the Enabled procedure ID.

A form placed `Badge1` (a UcX, Tag "t1"), `OwnEnabled1` (a UcE) and `OwnEnabledId1` (a UcD). After the form was shown,
`Form1.Controls.Add("Project1.UcX", "Dyn1")` added a fourth at run time, and was then made visible. Each control
logged its extender in `InitProperties`, `ReadProperties` and `Show`, every read under `On Error Resume Next`, and
nothing while `Ambient.UserMode` was False. `Badge1`'s Show then called the methods. `Sub Main` read each control back
through `CallByName` on the form's reference. Built with `/make` on vb6.exe 6.00.9782 with MSVBVM60 6.00.9848, en-GB, as
native code and as p-code, and run in session 0: both builds logged every line the same.

**Which event ran.** The three placed controls ran `ReadProperties`, not `InitProperties`. `Dyn1`, added by
`Controls.Add`, ran `InitProperties` inside the `Add`, then `Show` when made visible.

**Reads in `InitProperties`, `Dyn1`:**

| Member | Read |
|---|---|
| `Name` | Dyn1 |
| `Index` | 343 |
| `Left`, `Top` | 0, 0 |
| `Width`, `Height` | **3000, 1125**. In Show they read 1200, 600, the UserControl's design size, and so did the form |
| `Visible` | False |
| `Enabled` | 438 |
| `Tag` | "" |
| `TypeName(Parent)`, `TypeName(Container)` | Form1, Form1 |
| `TabIndex` | 3 |

**`Enabled` beside the control's own.** UcE's and UcD's `Extender.Enabled` read **True** in ReadProperties and Show,
and so did the form's `OwnEnabled1.Enabled` and `OwnEnabledId1.Enabled`. UcX's stayed 438 from inside and from the
form, as above, and `Extender.Enabled = False` on UcX raised **438**.

True is also what `UserControl.Enabled` starts as, so a second project told the two apart. Its `UcF`, and `UcG` with
the procedure ID, had a `Property Get Enabled` that counted its calls and returned **False**, and a `Property Let` that
counted its calls and stored nothing. Native code and p-code logged the same:

| In | `Extender.Enabled`, or the form's `.Enabled` | The control's own Get | `Extender.Enabled = True` | The control's own Let |
|---|---|---|---|---|
| UcF's and UcG's Show | **False**, no error | ran **once** | no error | ran **once** |
| `Sub Main`, `CallByName(Form1.F1, "Enabled", VbGet)` and `G1`'s | **False** | ran once | not run | |
| `Sub Main`, `Form1.F1.Enabled`, early-bound | **False** | ran once | not run | |

So the extender's `Enabled` is the control's own property, read and assigned through it, from inside and from the
form. The procedure ID made no difference.

**The other members, read in Show, the same for all four controls:**

| Member | Read |
|---|---|
| `Cancel`, `Default` | **438** |
| `TypeName(DragIcon)` | **Picture** |
| `DataField`, `DataMember`, `DataChanged`, `DataSource`, `DataBindings` | **438** each |

**The methods, called in `Badge1`'s Show:**

| Call | Err | Afterwards |
|---|---|---|
| `Extender.Move 300, 400` | 0 | Left 300, Top 400, Width and Height unchanged (1200, 900) |
| `Extender.Move 500, 600, 1500, 700` | 0 | Left 500, Top 600, Width 1500, Height 700, read the same from the form |
| `Extender.ZOrder 0`, `Extender.ZOrder` | 0 | |
| `Extender.ShowWhatsThis` | 0 | |
| `Extender.Drag 0` | 0 | |
| `Extender.SetFocus` | **5** "Invalid procedure call or argument" | |

**What resisted explanation: `Visible` in session 0.** Every control's `Extender.Visible` read True in ReadProperties
and **False** in Show, including two that nothing assigned. The form read them False afterwards too. `Visible = True`
in Show left it reading False. The *What the extender reads* rows above read True in Show. So in session 0 `Visible`
seems to follow whether the window can be seen, and these rows don't measure assigning it. `SetFocus`'s 5 may have the
same cause, since no window there can take the focus. **Neither is a row to pin;** both need a run on the logged-on
desktop.

**Not measured:** `InitProperties` for a control placed on a form, which needs one whose .frm block VB6 treats as new;
assigning `Visible`, and `SetFocus`, outside session 0; and `Drag` with other actions.

### Methods with their arguments, a control array element, and Resize (2026-12-22, #6899, `/make`, native and p-code, SP6)

**The question.** What the section above left: the extender's methods given arguments, an array element's extender, and
reads in Resize.

**The probe.** x6899, VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on 2026-12-22 (hexide-int). The two builds logged the same lines. `Badge1`, `BadgeA(2)` and `Own1`, a control with its own `Enabled`, are on the form.
A `Badge` and an `Own` are then added with `Controls.Add`. The rows gave the same results for all three placed controls.

| From inside, on `Extender` | Result |
|---|---|
| `Visible = False`, then `True` | no error, and it reads back |
| `Move 50, 60` | moved, with no Resize |
| `Move 50, 60, 700, 400` | moved and sized, and **Resize ran during the statement**, reading the new size |
| `ZOrder`, `ZOrder 1` | no error |
| `ZOrder 5` | error 5 |
| `SetFocus`, `Drag 1`, `Drag 0`, `ShowWhatsThis`, `Set DragIcon = LoadPicture()` | no error |
| `Cancel = True`, `Default = True`, `DataField = "x"`, `DataChanged = True` | 438 |
| `Enabled = False`, on a control without its own | 438 |

- **`Index`** read 2 for `BadgeA(2)`, in each event. For the others it raised 343 at run time, and read -1 in the IDE's
  design instance.
- **`UserControl_Show` ran again** for each placed control after `Visible` went False and then True. It didn't run during
  the assignment: all three ran at the program's next `DoEvents`, one for each control. The probe had no Hide handler,
  so whether and when Hide runs isn't measured.
- **A control added at run time** read 3000 by 1125 in InitProperties, then 900 by 600, its design size, in Resize.
  `Visible` was False in both.
- **`TabIndex`, `TabStop`, `CausesValidation`, `DragMode`, `HelpContextID` and `WhatsThisHelpID`** read the same in
  ReadProperties, Resize and Show.

## When `UserControl_Hide` and `UserControl_Show` run as `Visible` changes (2026-12-22, #6899, `/make`, native and p-code, SP6)

**The probe.** v6899h, VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on
2026-12-22 (hexide-int). The two builds logged the same lines. Form1 holds one Badge, with nothing else on the form. `Sub Main`
ran each statement with two `DoEvents` after it.

| Statement | During it | At the `DoEvents` |
|---|---|---|
| `Form1.Show` | Badge Initialize, Resize; Form1 Load, Resize | Badge Show; Form1 Activate |
| `Badge1.Visible = False` | **Badge Hide** | Form1 GotFocus |
| `Badge1.Visible = True` | nothing | **Badge Show**; Form1 LostFocus |
| `Extender.Visible = False`, in the control's own code | Badge Hide, before the next line ran | Form1 GotFocus |
| `Extender.Visible = True`, there | nothing | Badge Show; Form1 LostFocus |
| both, False then True, there | Badge Hide | Form1 GotFocus; Badge Show; Form1 LostFocus |
| `Visible = False`, no `DoEvents`, `Visible = True` | Badge Hide | Form1 GotFocus; Badge Show; Form1 LostFocus |
| `Form1.Hide`, then `Form1.Show` | nothing | **no Hide and no Show,** whether the control was visible or not |
| `Unload Form1` | Form1 QueryUnload, Unload; Badge Resize, Terminate. **No Hide** | |

- **Hide runs inside the assignment, and Show waits for the program's next `DoEvents`.** `Extender.Visible` read the new
  value on the line after either.
