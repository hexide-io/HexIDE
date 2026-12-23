## A control reached through a form and `!` (2026-12-23, #8075, #8210, `/make`, native and p-code, SP6)

**The question.** `f!Command1.Caption` read the button's caption in HexIDE, and `f!Command1.Caption = "x"` raised 424. Where can a
`!` stand in a chain, what can be done with what it finds, and what is a value converted to?

**The probes.** 196 projects of one statement each, built with `/make` as native code and as p-code, and run on Windows 10 under
en-GB. The two agreed on every row. `Form1` holds `Command1` (caption `c`), `Text2`, the control array `Text1(0)` and `Text1(1)`,
`List1`, `Label1`, `Image1`, `Image2`, and `Check1` inside `Frame1`. Each statement ran under `On Error GoTo`, and the program then
logged `Err.Number` and the control's property. The form was reached as:
- `f As Form`, `g As Form1`, `o As Object`, `v` a Variant, `Form1` by its name, `Me`, and `fa(1)`, an array of `Form`;
- `Fm` and `Fm()`, a Function that returns it, and `Forms(0)`;
- `k.F`, a class's `Public F As Form`; `ko.F`, with `ko As Object`; `u.F` and `ua(1).F`, a Type's field; `Module1.GF`.

### Every one of them finds the control

The first row was run through each of the forms above. The rest were run through `f` or `k.F`, and some through both.

| Statement | VB6 |
|---|---|
| `r = f!Command1.Caption`, but not through `Me`; `f!Command1.Caption = "x"` | read; set |
| the same with `Let`; as `f!COMMAND1`; as `f![Command1]` | set |
| `f!Check1.Caption = "x"`, the box inside the frame | set |
| `f!Command1.Font.Bold = True`; `f!Command1.Container.Caption = "x"` | set, on the font and on the form |
| `f!Text1(1).Text = "x"`; `k.F!Text1(1).Text = "x"`; the same with `i` in a loop | sets that element |
| `f!Text2 = "x"`; `f!Label1 = "x"`; `f!Frame1 = "x"`; `f!Check1 = 1`; `r = f!Text2` | the control's default property |
| `f!Command1 = False` | no error |
| `f!List1.AddItem "x"`; `f!Command1.Move 100, 200, 900, 600` | runs on the control |
| `f!List1.List(0) = "x"`; `f!List1.ItemData(0) = 7` | set |
| `Set f!Text2.Font = f.List1.Font`; `Set f!Command1.Container = f.Frame1`, both through each of the forms but `Me` and a name | the font; into the frame |
| `Set f!Text1(1).Container = f.Frame1` | that element, into the frame |
| `Set f!Image1.Picture = f!Image2.Picture`; `Set c = f!Command1`; `Cap f!Command1`, with `Cap(c As Control)` | the control itself |
| `f!Command1 Is f.Command1`; `TypeName(f!Command1)`; `TypeOf f!Command1 Is CommandButton` | True; `CommandButton`; True |
| `With f`: `!Command1.Caption = "x"`, `!Text2 = "x"`, `!Text1(1).Text = "x"`, `Set !Image1.Picture = !Image2.Picture` | set |
| `With f!Command1`; `With k`: `.F!Command1.Caption = "x"` | set |
| `f.Controls!Command1.Caption` | read, and set |
| `k.C!a`, `u.C!a`, with `C` a Collection | the item |
| `PutS f!Command1.Caption`, storing into its ByRef parameter | the caption is unchanged |

### What doesn't

| Statement | VB6 |
|---|---|
| `f!Nope.Caption`, read or set; `f!Nope = "x"`; `f!Caption`; `f!Pub`, with `Pub` the form's own variable | 730 |
| `g!Pub = "x"`, with `g As Form1` | **won't build:** "Function or interface marked as restricted, or the function uses an Automation type not supported in Visual Basic" |
| `f!Command1.Nope = "x"`; `Set f!Command1.Nope = f.Frame1` | 438 |
| `f!Text1.Text`, read or set, with `Text1` a control array; `Set f!Text1.Container = f.Frame1` | 438 |
| `f!Text1 = "x"`, the array itself | 450 |
| `f!Text1(9).Text = "x"` | 340 |
| `f!Command1.Caption = "x"`; `f!Text2 = "x"`, with `f` Nothing | 91 |
| `Call f!List1.AddItem("x")` | **won't build:** Syntax error |

### What a value becomes

Eighteen values, each stored through `f!` and through `f.` with `f As Form`. **The two agree on all of them.**

| Property | Stored | VB6 |
|---|---|---|
| `Caption`, `Tag` | `True`; `5`; `Empty`; Null | `"-1"`; `"5"`; `""`; 13 |
| `Text2.Text` | `#1/2/2003#`; `True`, as its default property | `"02/01/2003"`; `"-1"` |
| `Left` | `"1200"`; `"abc"`; `1200.7` | 1200; 13; 1201 |
| `Width` | `-5` | 380 |
| `Enabled` | `0`; `"False"`; `"no"` | False; False; 13 |
| `Visible` | `2` | False |
| `BackColor` | `-1` | 380 |
| `Alignment` | `7` | 380 |
| `Check1.Value` | `True` | 380 |
| `MaxLength` | `70000` | 380 |

**What it shows:**
- **`!` is the form's default member with the name as its argument,** so it finds controls and nothing else of the form's, and what
  it gives is late-bound.
- **It means the same at every place in a chain.** HexIDE applied it only after the first name. After any other it was skipped, so
  `k.F!Command1.Caption` was the form's own caption.

### In HexIDE (#8075, #8210)

`ExpressionExecutor.MemberBang` looks the name up after any member. `FormBangTests` has the rows. Still different:
- `k.F!Text1(1).Text`, `Set f!Text1(1).Container`, and `Set !Image1.Picture` inside a With, don't parse (#8212).
- `True` is stored as `"True"` and Null raises 94, through `.` as through `!` (#8211).
- `Set` of a member that isn't there raises 91, and `Set` of a `Container` is refused (#7857).
- `f!Command1 = False` is 461 (#8000), and `f!Text1 = "x"` and `f!Image1 = f!Image2` are refused as not implemented.
