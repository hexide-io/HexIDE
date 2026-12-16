## Visible before a form is shown, by kind of control (2026-11-19, #4829)

**Asked because** #4829 measured that a CommandButton's `Visible` reads False while its form is loaded but not shown,
and again after `Hide`, though its own `WS_VISIBLE` bit stays on, while a Line reads True throughout. That fits "a
control with a window follows its form, and one without keeps its own value". It fits other rules too, and HexIDE had
two: one that left only the Line, Label, Image and Shape their own value, and one that read False for every control.
These rows were chosen to tell those apart: the other lightweight controls, a menu, and a UserControl both with a window
and without.

**The probe.** A `Sub Main` loads FormV and reads each control's `Visible`, then `FormV.Show` and `DoEvents`, then
`FormV.Hide` and `DoEvents`, then `Show` again, reading after each. `Form_Load` reads them as well. FormV holds:
- `Command1`, a CommandButton;
- `Label1`, and `Label2`, which has `Visible = False` in the .frm;
- `Image1` with no picture, `Shape1` and `LineP`, a Line;
- `mnuGame`, a top-level menu with `mnuNew` under it;
- two of the project's own UserControls, each empty: `UCW1`, whose UserControl is `Windowless = True`, and `UCN1`,
  whose isn't.

It ran on the Win10 guest, VB6 SP6, as a p-code EXE, a native EXE and in the IDE with `/runexit` on the console, and as
the p-code EXE in session 0.

**On the console**, the three agreeing on every row:

| Control | `Form_Load` | loaded | shown | hidden | shown again |
|---|---|---|---|---|---|
| `Command1` | False | False | True | False | True |
| `UCN1`, a UserControl with a window | False | False | True | False | True |
| `UCW1`, a windowless UserControl | **False** | **False** | True | **False** | True |
| `Label1`, `Image1`, `Shape1`, `LineP` | True | True | True | True | True |
| `mnuGame`, and `mnuNew` under it | True | True | True | True | True |
| `Label2`, False in the .frm | False | False | False | False | False |
| the form | False | False | True | False | True |

**In session 0** the form is never shown, so `Command1`, `UCN1` and `UCW1` read False in every column, the two shown
ones included. Every other row is as on the console.

**So the rule is not "has a window".** A Label, Image, Shape and Line, and a menu at either level, read their own value
whether or not the form is shown. A CommandButton and a UserControl read False until the form is shown and again after
`Hide`. That includes **a windowless UserControl, which has no window either**. The obvious guess from #4829's first
rows would have put it with the Label. It goes with the CommandButton.

**Not measured:**
- a control inside a hidden Frame or PictureBox on a shown form. On an MDI form, a TextBox and a Label inside a
  hidden PictureBox are measured in [focus between an MDI form's controls and its child](an-mdi-form-with-a-menu-and-aligned-pictureboxes.md#ra-focus-between-the-mdi-forms-controls-and-its-child);
- `Visible` read straight after `Visible = True` on a control of a hidden form;
- other OCX controls than the ProgressBar, which #4829 measured following its form as the CommandButton does.

**HexIDE.** #4846 makes `Visible` follow these rows. Label, Image, Shape, Line and menus keep their own value, and any
other control reads False while its form isn't shown. Before it, main read False for every control there (since batch
389, from #4520's measured TextBox).

## Visible inside a hidden Frame or PictureBox on a shown form (2026-12-16, #7243, `/make`, native and p-code, SP6)

**Asked because** of a TextBox on an MDI form. It sat inside an aligned PictureBox, and read `Visible` False once the box
was hidden, while a Label in the same box read True (oracle PR #7241, project ra). That's the split the rows above found
for a form that isn't shown. Does the same hold for a Frame, for a container inside a container, and on an ordinary
form? And is the value there straight after the statement, before any `DoEvents`?

**The probe.** rv, VB6 SP6 `/make`, native code and p-code, each EXE run on the Win10 guest's console at 96 dpi.
**Native and p-code logged the same lines,** and every `Err.Number` was 0. Form1 is an ordinary form holding two
containers:
- **Picture1, an unaligned PictureBox,** holds Text1, Command1, Label1, Shape1 and Picture2. Picture2 holds Text2 and
  Label2.
- **Frame1** holds Text3, Option1, Check1, Combo1 (a ComboBox), Label3, Image1 and Line1.

`Sub Main` loaded Form1, showed it, then ran the steps below, each one statement. After each step it read every control's
`Visible` straight away, and again after `DoEvents`. **The two reads agreed at every step.** In the table, T is True and F
False.

| Step | Picture1, Text1, Command1 | Label1, Shape1 | Picture2, Text2 | Label2 | Frame1, Text3, Option1, Check1, Combo1 | Label3, Image1, Line1 |
|---|---|---|---|---|---|---|
| Loaded, not shown | F | T | F | T | F | T |
| `Form1.Show` | T | T | T | T | T | T |
| `Picture1.Visible = False` | **F** | T | **F** | T | T | T |
| `Picture1.Visible = True` | T | T | T | T | T | T |
| `Frame1.Visible = False` | T | T | T | T | **F** | T |
| `Frame1.Visible = True` | T | T | T | T | T | T |
| `Picture2.Visible = False` | T | T | F | T | T | T |
| then `Picture1.Visible = False` | F | T | F | T | T | T |
| then `Picture1.Visible = True` | T | T | **F, Picture2 still hidden** | T | T | T |
| then `Picture2.Visible = True` | T | T | T | T | T | T |
| `Text1.Visible = False`, then Picture1 hidden and shown again | Picture1 and Command1 T, **Text1 F** | T | T | T | T | T |

**What the rows show:**
- **A control with a window reads `Visible` False while any container above it is hidden,** a Frame or a PictureBox, at
  any depth. It reads True again once every container above it is shown. That holds for the TextBox, CommandButton,
  OptionButton, CheckBox, ComboBox, and the PictureBox and Frame themselves.
- **A Label, Shape, Image or Line keeps its own value,** inside a hidden container as on a form that isn't shown. Label2,
  two containers down, read True throughout.
- **The value is there straight after the statement.** No `DoEvents` was needed.
- **Showing a container doesn't show a control hidden in its own right.** Text1, set False, stayed False after Picture1
  was hidden and shown.
- **This fits the reading of the rows above:** a control with a window follows whether its window can be seen. Those rows
  found a windowless UserControl reading as a control with a window does. No UserControl is in this probe.

**Not measured:**
- a UserControl, or an OCX control, inside a hidden container;
- an SSTab as the container, or a control on a tab that isn't the current one;
- a container hidden in the `.frm`.

**HexIDE, on main at `0c1ee857c` (2026-12-16).** `VBVisibility.Get`
(`IDE/HexIDE.Runtime/BuiltinControls/VBVisibility.cs:67-77`) reads False only while the control's form isn't shown.
A hidden container keeps its controls realised at zero opacity (`:9-21`), so they read their own value. That's #7243.
