## Which of a Form's members an MDI form has (2026-12-09, #6590, `/make`, native and p-code, SP6)

**The question.** HexIDE's running MDI form answers every member VB6's Form has (#6590). Which of them does VB6's
MDIForm have? And what does a program get when it uses one the MDIForm lacks: late-bound, early-bound, and as a bare
name in the MDI form's own module?

**The probe.**
- **Type library:** VB98\VB6.OLB, read on the oracle VM with
  `scripts/dump-typelib-members.ps1 -Class 'MDIForm,Form'`, the generator of
  `IDE/HexIDE.Runtime/Interpreter/Data/vb6-form-members.json`. Form's `_Form` has 87 members and MDIForm's `_MDIForm`
  has 44.
- **Build:** VB6 SP6 (VB6.EXE 6.00.9782), `/make`, native code and p-code. Each EXE ran on the guest's console.
  **Native and p-code logged the same lines, and built or refused the same projects.**
- **Project L** runs `Sub Main`, which loads two forms, shows neither, and holds each in an `Object`:
  - `MDIForm1`, the file VB6's IDE writes for a new MDI form, as in
    [An MDI form and its child at run time](an-mdi-form-and-its-child-at-run-time.md);
  - `Form1`, a plain form that isn't an MDI child.

  For each of the 90 names either class has, it calls `CallByName` under `On Error Resume Next` and logs `Err.Number`.
  The 90 are Form's 87, less the hidden `_Default`, plus MDIForm's four of its own. A property is read with `VbGet`.
  A method is called with `VbMethod` and 16 arguments, more than any of them takes, so a method that exists refuses
  the count instead of running. Then it runs the statements in the late-bound table below, on each form.
- **`MDIForm1`'s module in project L has no `Option Explicit`.** Its Load assigns the bare names in the third table.
- **Projects E1 to E7** each have one statement in `MDIForm_Load`, with `Option Explicit`, and a `Sub Main` that loads
  and unloads the MDI form.

### The members, from the type library

| | Names |
|---|---|
| Form's and not MDIForm's (47) | AutoRedraw, BorderStyle, Circle, ClipControls, Cls, ControlBox, CurrentX, CurrentY, DrawMode, DrawStyle, DrawWidth, FillColor, FillStyle, Font, FontBold, FontItalic, FontName, FontSize, FontStrikethru, FontTransparent, FontUnderline, ForeColor, HasDC, hDC, Image, KeyPreview, Line, MaxButton, MDIChild, MinButton, PaintPicture, Palette, PaletteMode, Point, PrintForm, PSet, Refresh, Scale, ScaleLeft, ScaleMode, ScaleTop, ScaleX, ScaleY, ShowInTaskbar, TextHeight, TextWidth, WhatsThisButton |
| MDIForm's and not Form's (4) | ActiveForm (read), Arrange (a method), AutoShowChildren (read and assign), ScrollBars (read) |
| Both (39, and `_Default`) | ActiveControl, Appearance, BackColor, Caption, Controls, Count, Enabled, Height, HelpContextID, Hide, hWnd, Icon, Left, LinkMode, LinkTopic, MouseIcon, MousePointer, Move, Moveable, Name, OLEDrag, OLEDropMode, Picture, PopupMenu, RightToLeft, ScaleHeight, ScaleWidth, SetFocus, Show, StartUpPosition, Tag, Top, ValidateControls, Visible, WhatsThisHelp, WhatsThisMode, Width, WindowState, ZOrder |
| Both, with different accessors | ScaleWidth and ScaleHeight: read and assign on a Form, **read only on an MDIForm** |

`Print` is in neither class's type library.

### Late-bound (project L)

**Every name `CallByName` tried matched the type library, on both forms and in both builds.** A name the class has
gave 0 for a property read, or 450 for a method given 16 arguments. A name the class lacks gave 438. No other number
appeared.

| Through `CallByName` | On `MDIForm1` | On `Form1` |
|---|---|---|
| the 47 names Form has and MDIForm lacks | 438, for all 47 | 0 or 450 |
| MDIForm's own 4 | 0 or 450 | 438, for all 4 |
| the 39 both have | 0 or 450 | 0 or 450 |

| Statement, with `o` an `Object` holding the form | On `MDIForm1` | On `Form1` |
|---|---|---|
| `o.Print "x"` | **0** | 0 |
| `o.Cls` | 438 | 0 |
| `o.PSet (1, 1)` | 438 | 0 |
| `o.Line (0, 0)-(10, 10)` | 438 | 0 |
| `o.Circle (5, 5), 3` | 438 | 0 |
| `o.KeyPreview = True` | 438 | 0, and it reads back True |
| `o.ScaleWidth = 100` | **383**, and ScaleWidth still reads 4500 | 0, and it reads back 100 |
| `CallByName o, "ScaleWidth", VbLet, 100` | 383 | 0 |

### Bare names in the MDI form's module (project L, no `Option Explicit`)

**A name the MDIForm lacks is a new variable there, not the form's member.**

| Statement in `MDIForm_Load` | Logged |
|---|---|
| `KeyPreview = "abc"` | no error. `TypeName(KeyPreview)` is String, and its value is abc |
| `ForeColor = "abc"` | the same |
| `CurrentX = "abc"` | the same |
| `Caption = "abc"`, a member both have | no error, and `Me.Caption` is abc: the form's |
| `Tag = 5`, a member both have | no error. `TypeName(Tag)` is String and `Me.Tag` is 5: the form's |

### Early-bound (projects E1 to E7, `Option Explicit`)

| Statement in `MDIForm_Load` | `/make` |
|---|---|
| `Me.Cls` | Compile error: "Method or data member not found" |
| `Me.KeyPreview = True` | the same |
| `Cls` | Compile error: "Sub or Function not defined" |
| `Me.ScaleWidth = 100` | Compile error: "Function or interface marked as restricted, or the function uses an Automation type not supported in Visual Basic" |
| `Me.Print "x"` | **builds, and runs with no error** |
| `Print "x"` | **builds, and runs with no error** |
| `Me.Caption = "x"`, a member both have | builds, and runs with no error |

### What was overturned, and what resisted explanation

- **`Print`.** #6590 reasoned that an MDIForm has no `Print`. It's in neither class's type library, but VB6 compiled
  `Me.Print` and a bare `Print` in the MDI form's module, and ran them and the late-bound `o.Print` with no error. What
  they drew wasn't looked at: neither form was shown.
- **Assigning the read-only ScaleWidth.** The obvious guess was "Can't assign to read-only property" early-bound. VB6
  gave the restricted-function compile error. Late-bound, it raised 383.

### Not measured

- Whether `Print` on an MDI form draws anything, and where.
- `Me.Line`, `Me.Circle` and `Me.PSet` early-bound, and assigning ScaleHeight.
- The values of the 39 shared members on an MDI form, beyond the reads on
  [An MDI form and its child at run time](an-mdi-form-and-its-child-at-run-time.md).
- `Arrange`, `ScrollBars` and `ActiveForm` beyond the 0 or 450 above.
