## A form using a project UserControl's own members and events (2026-12-08, #6555, #6556, SP6)

**The question.** A form holds an instance of a UserControl from its own project. What happens when the form uses the
control's own Public properties, methods and variables? What about a name the control shares with its extender, or a
Private or Friend member? Which of the control's events reach the form's handlers, and from when?

**The probe.**
- **The compiler:** vb6.exe SP6, `/make`, each EXE run in the guest's console session from `Sub Main`. **Native and
  p-code logged the same lines in every project.**
- **The UserControl, `Dial`,** in project `p6555`:
  - **`Shade As Long`:** a Public `Property Get` and `Property Let` over a private `m_Shade`. ReadProperties reads it
    with a default of 0, WriteProperties writes it, and the Let calls `PropertyChanged "Shade"`.
  - **`Enabled As Boolean`:** a Public Get and Let over a private flag that Initialize sets to True.
  - **`Public Count As Long`,** a Public variable.
  - **`Twice(ByVal n As Long) As Long`,** a Public Function returning `n * 2`.
  - **`Hello`,** a Public Sub that logs.
  - **Members the form shouldn't reach:** a Private Function `Hidden`, a Friend Function `Fr`.
  - **Two Property Gets that raise:** `Boom5` raises 5. `BoomObj` raises `vbObjectError + 513` with the description "boom".
  - **One event, `Public Event Changed(ByVal n As Long)`.** It is raised with 101 in Initialize, 103 in ReadProperties
    and 104 in Show, and with `n` in a Public Sub `FireNow(n)`. Each raise logs a line before and after it.
- **The form** holds:
  - `uc1`, saved with `Shade = 4`;
  - `uc2`, saved with `Shade = 9`;
  - an array `uca`, with element 0 saved with `Shade = 1` and element 1 with `Shade = 2`.

  It has handlers `uc1_Changed`, `uc2_Changed` and `uca_Changed(Index As Integer, ByVal n As Long)`, which log what
  they were given. `Form_Load` logs `uc1.Shade` and `uc2.Shade`. Once the form is shown, a Public Sub runs the rows
  below under `On Error Resume Next`, logging `Err.Number` after each.
- **Project E** keeps that control and adds a `UserControl_Resize` that raises the event with 105. Its form holds `uc1`
  (saved with `Shade = 4`), `uc3` (saved with no `Shade` line) and `uca(0)`.
- **Five further projects,** each one row that might not compile, so that a compile error couldn't take the other rows
  with it:
  - three name clashes;
  - an `As Dial` variable;
  - a Friend member reached early-bound.

  In the name-clash projects, the instance was saved with `Tag = "saved"` and `Left = 120`.

**What happened: the members.** In the order run, so `Shade` is 5 from the fourth row on.

| Statement in the form | VB6 |
|---|---|
| `uc1.Shade` and `uc2.Shade`, in `Form_Load` | 4 and 9 |
| `uc1.Twice(2)` | 4 |
| `uc1.Hello` | runs; no error |
| `uc1.Shade = 5`, then `uc1.Shade` and `uc2.Shade` | no error; 5 and 9 |
| `uc1.Count = 3`, then `uc1.Count` and `uc2.Count` | no error; 3 and 0 |
| `uc1.Enabled`, then `uc1.Enabled = False` and `uc1.Enabled` | Boolean True; no error; False |
| `Dim o As Object`, `Set o = uc1`, then `o.Shade`, `o.Twice(3)`, `o.Hello`, `o.Count = 8` and `o.Count` | 5, 6, runs, no error, 8 |
| `o.Nope`, a member `Dial` doesn't have | 438, "Object doesn't support this property or method" |
| `o.Hidden` (Private), `o.Fr` (Friend), `o.m_Shade` (a Private variable) | 438 each, with the same description |
| `Dim c As Control`, `Set c = uc1`, then `c.Shade` | 5 |
| `uc1.Object.Shade` | 5 |
| `uca(1).Shade` and `uca(0).Shade`; then `uca(1).Hello` | 2 and 1; `Hello` runs, logging Shade 2 |
| `uc1.Boom5`, and `o.Boom5` | 5, "Invalid procedure call or argument", both ways |
| `uc1.BoomObj` | `vbObjectError + 513`, "boom" |
| `TypeName(uc1)`, `TypeName(o)` and `TypeName(uc1.Object)` | `Dial`, `Dial` and `Dial` |
| `Dim d As Dial`, `Set d = uc1`, then `d.Shade` (a Get returning 4) | no error; `d` isn't Nothing; 4 |
| `Set d = uc1.Object`, then `d.Shade` | the same |
| `uc1.Fr`, the Friend Function, early-bound | **`/make` fails:** "Compile Error in File 'Form1.frm', Line 11 : Method or data member not found" |

**What happened: a name the control and its extender both have.** Each control declared only a `Property Get` of that
name, and each project compiled with no error.

| The control's own member | `uc1.X` | `o.X`, through `Object` | `uc1.Object.X` |
|---|---|---|---|
| `Tag As String`, returning "ownTag" | String "saved" | String "saved" | String "ownTag" |
| `Visible As String`, returning "ownVis" | Boolean True | Boolean True | String "ownVis" |
| `Left As Long`, returning 777 | Single 120 | Single 120 | Long 777 |

**What happened: the events.** A handler line appeared between the control's "before" and "after" lines each time it
ran.

| Raised | The form's handler |
|---|---|
| in Initialize (101) and ReadProperties (103), as the form loads, for every instance | **doesn't run** |
| in Resize (105), as the form loads (project E) | **doesn't run** |
| by `uc1.FireNow 21`, called from `Form_Load` (project E) | runs: `uc1_Changed 21` |
| in Show (104), after `Load` returned and before Form_Activate | runs: `uc1_Changed 104`, `uc2_Changed 104`, then `uca_Changed` with Index 0, then with Index 1 |
| by `uc1.FireNow 11`, once shown | runs: `uc1_Changed 11` |
| by `uca(1).FireNow 12` | runs: `uca_Changed` with Index 1 and n 12 |
| in Initialize, ReadProperties and Resize of `uca(2)`, during `Load uca(2)` (project E) | **doesn't run** |
| by `uca(2).FireNow 22`, after `Load uca(2)` returned | runs: `uca_Changed` with Index 2 and n 22 |
| in Resize (105), during `uc1.Width = 2400` once shown | runs: `uc1_Changed 105`, during the statement |

**The order of loading,** both projects: Form_Initialize, then each instance in turn ran Initialize, ReadProperties and,
in project E, Resize. Form_Load came after them all, so it read `uc1.Shade` as 4. Show for each instance followed `Load`,
in the order the instances were saved, then Form_Activate. `uc3`, saved with no `Shade` line, ran ReadProperties, not
InitProperties, and read the default 0.

**Readings:**
- **The form reaches the control's own Public members** through the control's name, an `Object`, a `Control`, an
  `As Dial` variable, `.Object` and an array element. That covers property Get and Let, Functions, Subs and Public
  variables. Each instance keeps its own values.
- **Where the extender has the name, the extender answers,** through the control's name and through `Object` alike.
  Only `.Object.X` reaches the control's own member. VB6 compiles such a control without complaint.
- **The control's `Enabled` is its own,** since the extender has none (#1631 measured that).
- **A member the control doesn't expose,** through `Object`, is 438. That covers Private and Friend members, a
  Private variable and a missing name. Early-bound, a Friend member doesn't compile.
- **An error the control raises reaches the form** with its number and description, through the control's name and
  through `Object`.
- **`TypeName` of the control is its own class,** however it's reached.
- **The control's events reach the form synchronously, with `Index` first for an array element.** They are lost while
  the control is being loaded: in Initialize, ReadProperties and the Resize that comes with them, at the form's load and
  in `Load` of an array element alike. They arrive from `Form_Load` on, and once `Load` of an element has returned.

**The obvious guesses, and what they met.**
- **Own members first.** A control's Public members are its interface, so a name it declares might be expected to answer
  `uc1.X`. For a name the extender also has, it doesn't.
- **An event raised in ReadProperties reaches the form,** since the form's handlers exist by then. It doesn't.

**Not measured:**
- a raise in InitProperties. No instance ran it, `uc3` included;
- a raise in Terminate, or after the form has unloaded;
- a clash with an extender method such as `Move`, `SetFocus`, `ZOrder` or `Drag`. Only three property names were tried;
- a property taking an object, through `Property Set`.

**What resisted explanation.** Resize came after ReadProperties here. On #4337's page it came before ReadProperties
([Loading an element of a UserControl array](loading-an-element-of-a-usercontrol-array.md#loading-an-element-of-a-usercontrol-array-2026-11-16-4337-sp6)).
Here each instance was saved at the control's design size, 1200 by 600, and there it wasn't. That may be the
difference, but it is reasoned, not checked.

**HexIDE, on main at `2c3e21a7f` (2026-12-08).** Every member row above fails there: a compile error, 461, or a refusal
as not implemented (#6555). No event row runs the form's handler (#6556).
