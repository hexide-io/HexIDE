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
- `Me.Line`, `Me.Circle` and `Me.PSet` early-bound, and assigning ScaleHeight. Measured on 2026-12-12, in
  [the section below](#early-bound-scale-set-font-drawing-and-scaleheight-on-an-mdi-form-2026-12-12-6734-make-native-and-p-code-sp6).
- The values of the 39 shared members on an MDI form, beyond the reads on
  [An MDI form and its child at run time](an-mdi-form-and-its-child-at-run-time.md).
- `Arrange`, `ScrollBars` and `ActiveForm` beyond the 0 or 450 above.

## Early-bound Scale, Set Font, drawing and ScaleHeight on an MDI form (2026-12-12, #6734, `/make`, native and p-code, SP6)

**The question.** The section above measured `Me.Cls` and `Me.KeyPreview = True` early-bound on an MDI form. #6637 then
gave a late-bound `o.Scale` and `Set o.Font` 438, inferred from `CallByName`, not measured directly. #6734 asks for the
rest: `Scale`, `Set … .Font = …`, `Line`, `Circle` and `PSet` early-bound, bare or through `Me` or the form's name, and
assigning ScaleHeight both ways.

**The probe.**
- **Build:** VB6 SP6 (VB6.EXE 6.00.9782), `/make`, native code and p-code, on a clone of the oracle VM. Each EXE ran in
  the guest's session 0, over PowerShell Direct.
- **`MDIForm1`** is an MDI form with a 4680 by 3195 twip client area and `Option Explicit`. `Sub Main` loads it, shows
  nothing and unloads it.
- **Projects E01 to E15** each hold one statement, under `On Error Resume Next`. It's in `MDIForm_Load` unless the row
  says `Sub Main`, and `f` is a `New StdFont`.
- **Project L2** runs the late-bound rows in `Sub Main`. `o` is an `Object` and `v` a `Variant`, each holding the
  loaded `MDIForm1`, and each row logs `Err.Number`.

**Native and p-code built or refused the same projects with the same message, and L2 logged the same lines.**

| Statement | Where | `/make` |
|---|---|---|
| `Me.Cls`, the section above's row again | `MDIForm_Load` | Compile error: "Method or data member not found" |
| `Me.Scale (0, 0)-(100, 100)` | `MDIForm_Load` | the same |
| `Me.Scale` | `MDIForm_Load` | the same |
| `Scale (0, 0)-(100, 100)` | `MDIForm_Load` | the same |
| `MDIForm1.Scale (0, 0)-(100, 100)` | `Sub Main` | the same |
| `Set Me.Font = f` | `MDIForm_Load` | the same |
| `Set MDIForm1.Font = f` | `Sub Main` | the same |
| `Me.Line (0, 0)-(100, 100)` | `MDIForm_Load` | the same |
| `Me.Circle (100, 100), 50` | `MDIForm_Load` | the same |
| `Me.PSet (10, 10)` | `MDIForm_Load` | the same |
| `Line (0, 0)-(100, 100)` | `MDIForm_Load` | the same |
| `Circle (100, 100), 50` | `MDIForm_Load` | the same |
| `PSet (10, 10)` | `MDIForm_Load` | the same |
| `Me.ScaleHeight = 100` | `MDIForm_Load` | Compile error: "Function or interface marked as restricted, or the function uses an Automation type not supported in Visual Basic" |
| `MDIForm1.ScaleHeight = 100` | `Sub Main` | the same |

| Statement in project L2 | `Err.Number` | Afterwards |
|---|---|---|
| `o.Cls`, the section above's row again | 438 | |
| `CallByName o, "Scale", VbMethod`, the section above's row again | 438 | |
| `o.Scale (0, 0)-(100, 100)` | 438 | ScaleWidth and ScaleHeight still read 4620 and 3135 |
| `o.Scale` | 438 | |
| `v.Scale (0, 0)-(100, 100)` | 438 | |
| `v.Scale` | 438 | |
| `Set o.Font = f` | 438 | |
| `Set v.Font = f` | 438 | |
| `o.ScaleHeight = 100` | **383** | ScaleHeight still reads 3135 |
| `v.ScaleHeight = 100` | 383 | the same |
| `CallByName o, "ScaleHeight", VbLet, 100` | 383 | the same |
| `o.ScaleWidth = 100`, the section above's row again | 383 | ScaleWidth still reads 4620 |
| `o.Line (0, 0)-(100, 100)`, the section above's row again | 438 | |
| `o.Print "x"`, the section above's row again | 0 | |

**What the rows show.**
- **Every early-bound `Scale`, `Set … .Font`, `Line`, `Circle` and `PSet` is "Method or data member not found",** bare
  as well as through `Me` or the form's name. A bare `Cls` gave "Sub or Function not defined" in the section above, so
  the bare drawing statements and `Scale` aren't refused the way a bare name is: they get the message `Me.` gets.
- **ScaleHeight follows ScaleWidth:** the restricted-function compile error early-bound, and 383 late-bound, with the
  value kept.
- **#6637's inference holds:** a direct late-bound `o.Scale` and `Set o.Font` raise 438, as `CallByName` did.
- **The four rows repeated from the section above gave the same answers,** so the clone and this harness agree with it.
  ScaleWidth and ScaleHeight read the client area less 60 twips each way.

### The form's name from `Sub Main`: `Cls` and the drawing statements (2026-12-12, #6734, `/make`, native and p-code, SP6)

The table above reached `Line`, `Circle` and `PSet` bare and through `Me`, and `Scale` and `Set … .Font` through the
form's name too. Four more one-statement projects, Q01 to Q04, put the remaining statements in `Sub Main`, through
`MDIForm1`, with the same harness and `Option Explicit`.

| Statement | Where | `/make` |
|---|---|---|
| `MDIForm1.Cls` | `Sub Main` | Compile error: "Method or data member not found" |
| `MDIForm1.Line (0, 0)-(100, 100)` | `Sub Main` | the same |
| `MDIForm1.Circle (100, 100), 50` | `Sub Main` | the same |
| `MDIForm1.PSet (10, 10)` | `Sub Main` | the same |

Native and p-code refused all four with the same message.

**Not measured:** what `Print` draws on an MDI form.

## Late-bound Print on a plain form draws what early-bound Print draws (2026-12-12, #6632, `/make`, native and p-code, SP6)

**The question.** The late-bound table above shows `o.Print "x"` raising nothing on a plain `Form1`. #6632 asks whether
it also prints what `Form1.Print` prints: the same text in the same place, moving CurrentX and CurrentY the same way.

**The probe.** One project, built as native code and as p-code with VB6 SP6, and run in the guest's session 0.
- **`Form1`** is a plain form with a 4680 by 3195 twip client area, `AutoRedraw = True` and a white `BackColor`. It's
  loaded and not shown. `o` is an `Object` and `v` a `Variant`, each holding it.
- **Before each row,** `Sub Main` runs `Form1.Cls` and sets CurrentX and CurrentY to 0.
- **After it,** it logs `Err.Number`, CurrentX and CurrentY. Then it reads `Form1.Point` on a 15-twip grid over the
  top-left 3000 by 900 twips. It counts the points that aren't white, and sums a code for each one's position (its
  column times 1000, plus its row).
- **Baseline:** straight after `Cls`, no point is non-white, and `Point(0, 0)` is 16777215.

**Native and p-code logged the same lines.**

| Statement | `Err.Number` | CurrentX, CurrentY | Non-white points | Position sum |
|---|---|---|---|---|
| `Form1.Print "Hello"` | 0 | 0, 195 | 70 | 833463 |
| `o.Print "Hello"` | 0 | 0, 195 | 70 | 833463 |
| `v.Print "Hello"` | 0 | 0, 195 | 70 | 833463 |
| `Form1.Print "A"; "B", "C";` | 0 | 1155, 0 | 60 | 1528373 |
| `o.Print "A"; "B", "C";` | 0 | 1155, 0 | 60 | 1528373 |
| `Form1.Print` | 0 | 0, 195 | 0 | 0 |
| `o.Print` | 0 | 0, 195 | 0 | 0 |
| `Form1.Print Spc(3); "X"; Tab(10); "Y"` | 0 | 0, 195 | 30 | 930170 |
| `o.Print Spc(3); "X"; Tab(10); "Y"` | 0 | 0, 195 | 30 | 930170 |

**So a late-bound `Print` on a plain form prints what the early-bound one prints,** for text, the `;` and `,`
separators, a blank line, `Spc` and `Tab`: the same points on the grid and the same CurrentX and CurrentY. The grid
can't see a difference smaller than 15 twips.

**Not measured:** what `Print` draws on an MDI form, early-bound or late-bound.
