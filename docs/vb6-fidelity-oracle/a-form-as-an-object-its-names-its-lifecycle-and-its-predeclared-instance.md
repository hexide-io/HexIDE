## A form as an object: its names, its lifecycle and its predeclared instance (2026-10-14, #822)

**The question.** #822 makes a running form an instance of its module, with a real `Me`, where HexIDE has had a form's
code run as a standard module with `Me` bound to the window. The design turns on four things nobody had measured: how
a bare name resolves inside a form, whether a form's members are visible outside it, when a form's declarations exist
relative to its events, and what the form's own name refers to.

**The probes.** Each is a Standard EXE built with `/make` as native code and as p-code, the two agreeing on every row,
and run in session 0. Every log line is written by opening, appending and closing the file, as in [`End` itself, from
three places](end-fires-no-class_terminate.md#end-itself-from-three-places-2026-10-12-775). Each lookup question is a project of its own, so that a
compile error in one could not hide another. `Form1` has a TextBox `Text1`, and `Module1` is a standard module.

### Names inside a form module

| Form code | Also declared | VB6 |
|---|---|---|
| `Caption = "set by form"`, then `Caption`, `Me.Caption` and `Top = Me.Top` | nothing | sets the form's caption; reads `set by form` twice; `True` |
| `Caption = "set by form"` | `Public Caption As String` in Module1 | `Me.Caption` is `set by form`; `Module1.Caption` is still empty |
| `Tag` | `Public Function Tag()` in Module1, returning `module tag` | the form's `Tag`, empty; `Module1.Tag()` is `module tag` |
| `TypeName(Text1)` | `Public Text1 As String` in Module1 | `TextBox` |
| `Score = 5` | `Public Score As Long` in the form and in Module1 | `Me.Score` is 5; `Module1.Score` is 0 |
| `Left("abc", 1)` | nothing | `a`, from VBA's `Left` |
| `Left` | nothing | the form's `Left`, equal to `Me.Left` |
| `Dim Tag As String` at form level | nothing | does not compile: "Member already exists in a object module from which this object module derives" |
| `TypeName(Me)`, `TypeName(Form1)` and `Me Is Form1` | nothing | `Form1`, `Form1`, `True` |

So inside a form, a bare name is the form's own before it is anything a standard module declares: its variables, its
controls, and its built-in members, which are implicit `Me`. A form may not declare a member its Form base already has.
VB6 gives no order to settle between the two, because a program that has both doesn't compile.

**One exception, measured for one function only:** `Left("abc", 1)`, called with arguments, is VBA's `Left`, while a bare
`Left` is the form's property. The form's `Left` takes no arguments. Whether arguments are what decides it was not
measured beyond this one name, so it is recorded here as a fact about `Left`, not as a rule.

**Measured further for #995, and the guess was wrong.** The obvious reading, that a call with arguments simply skips
a property that takes none, is not what VB6 does. The fallback is VBA's function, and only when the call fits it: in a
form `Left(5)` and `Left("abc", 1, 2)` are "Wrong number of arguments or invalid property assignment", where in a
standard module `Left(5)` is VBA's own "Argument not optional". And a project's Function is never the fallback:
`Caption(1)` and `Tag(2)` in a form are the same "Wrong number" error though Module1 declares `Function Caption(n)` and
`Function Tag(n)`. `Left` is the only Form member that is also a VBA function, so this is as far as the rule can be
measured. See *Bare names in a form, for implicit `Me`* below.

### The form from a standard module

| Module1 code | VB6 |
|---|---|
| `Form1.Caption`, `Form1.Score` (a Public of the form) and `Form1.Text1.Text` | `cap`, `5`, `t1` |
| `Score`, unqualified, where `Score` is a Public of the form | Empty: a new variable, there being no Option Explicit |
| `Hello`, unqualified, where `Hello` is a Public Sub of the form | does not compile: "Sub or Function not defined" |
| `Ping`, unqualified, where Module2 and the form each have a Public Sub `Ping` | Module2's runs: `module2 ping` |

A form's Public members are members of the form, not project globals. They are reached through its name, and not
without it. The `Ping` row is the same rule seen from the other side: a form's Public Sub is not a candidate for an
unqualified name at all, so it cannot make a module's Sub of the same name ambiguous. The probe was Form1, Module1 and
Module2 in one Standard EXE, with Form1's Load calling Module1's `CallPing`, whose body is the bare `Ping`. [A form-based game's runtime surface](a-form-based-games-runtime-surface.md#a-form-based-games-runtime-surface-2026-10-12) had the same refusal
for a class calling a form's Public Sub unqualified, and the other direction too: a standard module's Public Const and
variable are reachable unqualified from a form.

### The form's lifecycle

| Probe | Log |
|---|---|
| The startup form declares `Const K = 5`, `Dim a(1 To K) As Integer`, `Dim n As Integer` and `Private o As Class1`, and sets `o` in Load. A Timer does `Unload Me` | `initialize: UBound(a)=5 n=0`, `load`, `class initialize`, `resize`, `activate`, `timer`, `queryunload, mode 1`, `unload`, `terminate`, `class terminate` |
| `Form_Initialize` sets `Text1.Text` | `initialize start`, `load`, `initialize end`, `resize`, `activate`, `timer`, `queryunload, mode 1`, `unload`, `terminate` |
| `Sub Main` logs, calls `Form1.Show` and logs again. The form unloads from a Timer | `main start`, `initialize`, `load`, `resize`, `main end`, `activate`, `timer`, `queryunload, mode 1`, `unload`, `terminate` |

What these show:
- **A form's module-level declarations exist before `Form_Initialize`:** sized, so an array bounded by the form's own
  Const is `1 To 5`, and zeroed. Initialize can read them.
- **Touching a control in `Form_Initialize` loads the form there and then.** `Form_Load` runs inside Initialize, before
  Initialize's next statement.
- **`Show` returns after Load and Resize, and before Activate**, which comes once `Sub Main` has returned. The run
  outlives `Sub Main` while a form is loaded.
- **Re-run on the console (2026-11-18, #4768): the same.** The second and third probes' orders were measured again in
  the IDE (`/runexit`), p-code and native, with the probe logging session id 1, and matched session 0's. The re-run
  read `Me.Name` in every event, which showed two more things:
  - **`Me.Name` in `Form_Initialize` loads the form,** as touching a control does, so its log reads `load` before
    `initialize`.
  - **`Me.Name` in the `Form_Terminate` at the run's end raised Load again in compiled code, and not in the IDE.**
    After the last form had unloaded, Terminate's read logged a fresh `load`, with no Initialize, in p-code and native,
    on the console and in session 0. In the IDE no Load came. Measured once per build. No rule is offered, and
    HexIDE was not checked.
- **The form's object variables are released after `Form_Terminate`.** In the first probe, the object `o` held is the
  last thing to go.

The order on show, and `Unload Me`'s order, agree with [A form-based game's runtime
surface](a-form-based-games-runtime-surface.md#a-form-based-games-runtime-surface-2026-10-12), which measured both first.

### The form's name is a predeclared, auto-instantiating variable

Every `.frm` carries `Attribute VB_PredeclaredId = True`. The probe asks what that means in use: `Sub Main` reaches a
second form, `Form2`, only through its name, and `Form2` logs its events.

| Step in `Sub Main` | Log |
|---|---|
| 1. read `Form2.Score`, a Public of the form | `initialize`, then `0` |
| 2. `Form2.Score = 5` | nothing |
| 3. read `Form2.Tag`, a built-in property | `load`, then empty |
| 4. read `Form2.Text1.Text`, a control | `t1` |
| 5. `Unload Form2` | `queryunload, mode 1`, `unload` |
| 6. read `Form2.Score` after the Unload | `5` |
| 7. read `Form2.Tag` after the Unload | `load`, then empty |
| 8. `Unload Form2`, then `Set Form2 = Nothing` | `queryunload, mode 1`, `unload`, then `terminate` |
| 9. read `Form2.Score` after `Nothing` | `initialize`, then `0` |
| 10. `Form2 Is Nothing` | `False` |
| 11. the end of `Sub Main` | `terminate` |

So the form's name names an instance that VB6 creates on first use:
- **Reaching a Public of the form creates the instance** and raises Initialize, but does not load it.
- **Reaching a built-in member or a control loads it** and raises Load. A Public of the form does not. (A control's
  own name doesn't, only its first member does: [measured on 2026-12-29](#a-variable-that-holds-a-control-of-an-unloaded-form-2026-12-29-9237-8391-make-native-and-p-code-sp6).)
- **`Unload` unloads the form, not the instance.** No Terminate is raised, the form's variables keep their values
  (`Score` is still 5), and the next built-in member loads the same instance again, with Load and no Initialize.
- **`Set Form2 = Nothing` ends the instance.** Terminate is raised, and the next use creates a new one, with Initialize
  and a `Score` of 0. So `Form2 Is Nothing` is never True: naming the form creates it.
- **At the end of the run,** the instance still alive is terminated.

### A form's declarations, an event from Load, and its name set to Nothing (#1010 review)

The same harness, native and p-code agreeing. The project holds Form1 (with `Text1`), an empty Form2, Module1, and a
`Reference=` to stdole, as a new Standard EXE has.

| Probe | Log |
|---|---|
| Form1 declares `Private` variables `As Form`, `As Object`, `As Collection`, `As StdFont`, `As OLE_COLOR`, `As TextBox`, `As Form2`, `As Form1`, `As IPictureDisp` and `As Control`; Load logs each `TypeName`, and `Is Nothing` for five | `Nothing Nothing Nothing Nothing Long Nothing Nothing Nothing Nothing Nothing`, then `True True True True True` |
| Load logs, sets `Text1.Text = "x"`, logs again; `Text1_Change` logs | `load start`, `change x`, `load end` |
| Load sets a form `Public Score` to 5 and calls Module1's `Drop`, which does `Set Form1 = Nothing`; Load then logs `Me.Score` and `TypeName(Me)`, and unloads | `dropped`, `after drop: 5 Form1`, `after unload`, then `terminate` |

What these show:
- **An object declaration is Nothing whatever its type:** VB's own classes and interfaces, another form, the form
  itself, and stdole's dispinterface alias `IPictureDisp`. stdole's `OLE_COLOR` is an alias for a Long.
- **A control event raised from Load runs inside it,** before the statement that raised it returns.
- **Clearing the name doesn't end a loaded form.** The instance lives on, and Terminate waits for the unload and the
  end of the procedure that was running in it.

### Bare names in a form, for implicit `Me` (2026-10-14, #995)

The same harness, native and p-code agreeing on every row; one project per row, so a compile error stays its own.
Form1 holds `Text1`; Module1 holds the logger.

| Form code | VB6 |
|---|---|
| `hWnd = 5` (bare, and as `Me.hWnd = 5`) | does not compile: "Function or interface marked as restricted, or the function uses an Automation type not supported in Visual Basic" |
| `Count = 1`, `Me.Count = 1`, `HasDC = True`, `hDC = 5` | the same message, for each |
| `Set ActiveControl = Text1` | compiles; the run stops at a modal dialog before logging, which the harness's timeout cut off. **Re-run on the console under `On Error Resume Next` (2026-11-18, #4768): run-time error 383, "'ActiveControl' property is read-only"**, in the IDE, p-code and native, and in session 0 too, and the form went on to Resize and Activate. HexIDE stops the run there (#4787) |
| `Option Explicit`, then `Caption = "set"` and `Caption & "\|" & Me.Caption` | `set\|set` |
| `Cls`, then `TextWidth("abc") > 0` and its `TypeName` | `cls ok`, then `True Single` |
| `Dim Caption As String` in Load, `Caption = "local"`, then `Caption & "\|" & Me.Caption` | `local\|Form1` |
| `TypeName(ScaleWidth)`, `ScaleWidth > 0`, `TypeName(Controls)`, `Controls.Count` | `Single True`, `Object 1` |
| `Hide` in Load, then `Visible` | `hidden False`. Re-run on the console (2026-11-18, #4768): the same, `IsWindowVisible` 0, and the form was never shown: no Resize or Activate followed, as in session 0 |
| `Name`, `Left("abc", 2)`, `Left = Me.Left` | `Form1 ab True` |
| `Caption(1)`, where Module1 has `Public Function Caption(ByVal n As Integer) As String` | does not compile: "Wrong number of arguments or invalid property assignment" |
| `Tag(2)`, where Module1 has `Public Function Tag(ByVal n As Integer) As String` | the same |
| `Left(5)` | the same |
| `Left("abc", 1, 2)` | the same |
| `Left$("abc", 2)` and `VBA.Left("abc", 1)` | `ab a` |
| `Left(5)` in Module1, not the form | does not compile: "Argument not optional" |

What these show:
- **Assigning a member the Form only reads is refused at compile time,** with a message about restricted functions,
  not one about read-only properties. That held for every read-only member tried, bare and through `Me`, except
  `Set ActiveControl`, which compiles and raises 383 when it runs.
- **A bare member is the form's under `Option Explicit` too,** and a local of the same name shadows it.
- **A bare method runs,** as `Cls` does, and one called for its value returns its value, as `TextWidth` does.
- **A property called with arguments** is VBA's function when the call fits it, and otherwise refused as the
  property's, never a project Function of the name.

The Form's members themselves were read out of VB98\VB6.OLB by `scripts/dump-typelib-members.ps1`, into
`vb6-form-members.json`: 87 names on `_Form`, its default interface, and 31 events on `FormEvents`. `Print`, a method
of a form in VB6 code, is not in the type library: VB6 compiles it as syntax.

### HexIDE

Read from the code at `upstream/main` c933fbd, not run. A form's code runs as the primary standard module of an
interpreter of its own, and `Me` and the form's name are bound to the window (`VBLoader.RunForm`). So:
- **Implicit `Me`:** a bare name is never looked up on the form: `Caption = "x"` makes a new variable (#995).
- **A form's Public Subs:** the form is a standard module, so they are found unqualified from another module, where VB6
  refuses (#822). And a name the form shares with another module's Public Sub is "Ambiguous name detected: Ping"
  (`TryResolveProcedure` counts the form as a second standard module with a `Ping`), where VB6 runs the module's.
- **The form from outside:** its name is bound in its own module only.
- **`TypeName(Me)`:** it is the window's .NET class name with `VB` taken off, `FormRuntime`.
- **The lifecycle:** Initialize and Activate are never raised, and Resize comes before Load (#994). A form's declarations
  never run (#256). `Unload` stops the run (#973).

#822 carries the design that makes the form an instance. #995 follows it for implicit `Me`, and the predeclared,
auto-instantiating name belongs to the slices that bring `Load`, `Show` and a second form.

#822's first slice makes the startup form an instance of its module, with `Me` that instance. It brings the rows
above into line for `Me`, `TypeName(Me)`, the form reached from a module, both of the Public Sub rows, the
declarations at Initialize, and Initialize and Load before Resize. A control used in Initialize (#1009), Activate, the
predeclared name and `Unload` remain.

#994 then brings in Activate and Deactivate, and Resize once on the first show rather than for each size the
window reports: [A form's Resize, Activate and Deactivate](a-forms-resize-activate-and-deactivate.md#a-forms-resize-activate-and-deactivate-2026-10-23-994).

#995 then brings implicit `Me` into line: a bare name in a form's code is the form's member, after its locals, variables,
controls and procedures and before the project's globals, for reads, assignments and calls. A member VB6's Form has and
HexIDE does not is refused as not implemented, rather than made a variable. A read-only one assigned is VB6's compile
error. A property called with arguments is VBA's only for `Left` with its two, and otherwise refused, never a project
procedure: refused as not implemented, because the error VB6 gives depends on whether the property's type takes an index.

## A form that goes while its variable holds one of its own controls (2026-12-24, #8378, `/make`, native and p-code, SP6)

**The question.** A form's module-level variable holds a control of that form, and is never set to Nothing. What happens as the form unloads,
and when the last reference to it goes?

**The probe.** Three forms, each with `Set c = ...` in its `Form_Load`, and each logging its Initialize, Load, Unload and Terminate. For each form,
`Sub Main` runs `Load`, `Unload`, `Load`, `Unload` and `Set frmX = Nothing`, and then the same with `New`. Native and p-code agreed on every line.

| The variable | `Load`, `Unload` | `Load` again | `Unload`, `Set frmX = Nothing` | `New`, `Load`, `Unload` | `Set f = Nothing` |
|---|---|---|---|---|---|
| `Private WithEvents c As CommandButton`, holding `Controls.Add("VB.CommandButton", "c1")` | Initialize, Load, Unload | Load | Unload, **Terminate** | Initialize, Load, Unload | **Terminate** |
| `Private WithEvents c As TextBox`, holding the form's own `Text1` | Initialize, Load, Unload | Load | Unload | Initialize, Load, Unload | nothing |
| `Private c As TextBox`, holding `Text1` | Initialize, Load, Unload | Load | Unload | Initialize, Load, Unload | nothing |

No row raises an error, and `Forms.Count` is 0 after each.

A form that holds a control drawn on it never terminates, and the likely reason is that the two keep each other alive. One that holds a control made with `Controls.Add` does
terminate, probably since `Unload` has removed that control. `WithEvents` makes no difference.

HexIDE raises `Form_Terminate` in all three.

## A variable that holds a control of an unloaded form (2026-12-29, #9237, #8391, `/make`, native and p-code, SP6)

**The question.** After `Set t = Form2.Text1` and `Unload Form2`, what does `t.Text` do: load the form again, raise an error, or
give the old value? And does `t` keep the form alive once `Form2`, or the variable `f` of a `New Form2`, is set to Nothing?

**The answer.**
- **It loads the form again,** and gives the value from the form file.
- **`t` keeps the form's object alive only if the form was loaded at the moment `t` was set.** Loading it later changes nothing.

**The probes.** Two tables of small statements, 2,164 and 1,359 rows, each row on its own fresh `Form2`, built with `/make` and run
in session 0. Native and p-code agreed on every row. `Form2` logs Initialize, Load, QueryUnload, Unload and Terminate, and holds one of
each intrinsic control, a Label in a PictureBox, a TextBox array, a menu and a ProgressBar. `Form1` stays loaded, so `Forms.Count`
starts at 1.

### While the form's object is still there

The form was loaded, its `Text1` given the text "changed", `t` set, and the form unloaded. By the form's name, and with `f As Form2`:

| Statement | `Forms.Count` before and after | Raised | Result |
|---|---|---|---|
| `v = t.Text`, also `Len(t.Text)`, `v = t`, `With t`, `t` as an argument `As Object` | 1, 2 | Load | **"design"**, the form file's text |
| `t.Name`, `.Visible`, `.Left`, `.Enabled`, `.Tag`, `.hWnd`, `.TabIndex`, `.BackColor`, `.Font.Name`, `.SelStart`, `.Parent.Name`, `.Container.Name` | 1, 2 | Load | as in the form file |
| `t.Index`, of a control that's in no array | 1, 2 | Load | 343 |
| `t.Text = "x"` | 1, 2 | Load, Change | `t.Text` and `Form2.Text1.Text` are both "x" |
| `t.Visible = False`, `t.Move 1, 2`, `t.Refresh`, `t.ZOrder`, `t.Font.Bold = True` | 1, 2 | Load | |
| `t.SetFocus` | 1, 2 | Load | 5 |
| `TypeName(t)`, `t Is Nothing`, `TypeOf t Is TextBox`, `IsObject(t)` | 1, 1 | nothing | `TextBox`, False, True, True |
| `t Is Form2.Text1` | 1, 1 | nothing | **True** |
| `t.Text`, after `Unload Form2` and `Load Form2` | 2, 2 | nothing | "design" |

- **It's the same with `t As TextBox`, `Control`, `Object` and `Variant`,** and for each of a Label, CommandButton, CheckBox, ListBox,
  ComboBox, PictureBox, a Label inside it, HScrollBar, Timer, Shape, Line, Image, an array's element, a menu and a ProgressBar.
- **It's one and the same object all along.** `ObjPtr(f.Text1)` was the same before the unload and after the next load.
- **One exception, for which there's no explanation:** a ProgressBar taken from a loaded form, in an Object. `t.Value` was **438** after
  the unload, and nothing was loaded. With `t As ProgressBar` it loaded the form.

**Two kinds of control aren't in the form when it comes back:**

| `t` holds | `t.Text` after `Unload Form2` | The form |
|---|---|---|
| an element made with `Load Form2.Arr(5)` | **340** | loaded again |
| a control made with `Controls.Add` | **735**, "The control is no longer usable because it has been removed from the controls collection" | not loaded |

`TypeName(t)` is still `TextBox` for both.

**A Font or a Picture** taken from the form or from a control goes on by itself, and loads nothing. **`f.Controls`** in a variable
loads the form, as a control does.

### After the form is set to Nothing as well

`t` was set with the form in one of seven states, three of them loaded. Then came `Unload` and `Set ... = Nothing`, in either order, and `t.Text` or the like.
For seven kinds of control, by the form's name, with `f As Form2` and with `f As Object`:

| The form when `t` was set | Terminate | `t.Text` |
|---|---|---|
| loaded, by `Load`, by reading `Form2.Caption` or by `Show` | **not until `t` is let go** | loads the form again |
| never loaded | at once | **91** or **364** |
| loaded and unloaded again | at once | 91 or 364 |
| never loaded, and loaded afterwards by `Load` | at once | 91 or 364 |
| never loaded, and loaded afterwards by `t.Text` itself | at once | 91 or 364 |

- **91 with `t As TextBox`, 364 with `Control`, `Object` or `Variant`.** An add-on control is 364 both ways, and so is `v = t`.
- **A dead `t` isn't Nothing:** `t Is Nothing` is False. `TypeName(t)` is "Object", and 364 with `t As TextBox`. `TypeOf t Is TextBox`
  is False.
- **An array's element always counts as taken from a loaded form,** because naming one loads the form.
- **What else holds the form:** the control in a Collection or in an array of Objects, `f.Controls`, a control found by `For Each`. With
  two controls held, Terminate came when the second was let go. **`f.Text1.Font` doesn't hold it.**
- **The form that comes back is the same instance:** its Public variable still had its value, through `t.Parent`.
- **A form whose own Public variable holds its `Text1`** never terminated, as in the section above.

**What this explains.** #8391 measured that a form whose variable takes its control in `Form_Initialize` does terminate, and had no
reason for it. At that moment the form isn't loaded.

**What this corrects.** The table under *The form's name is a predeclared, auto-instantiating variable* says that reaching a control
loads the form. Its row read `Form2.Text1.Text`, and what loads it is `Text`. `Set t = Form2.Text1` by itself raised Initialize and
no Load, as #8389 measured too.

**HexIDE,** main at `c46a616b2` in the headless runner: `t.Text` gives the old control's text and loads nothing, and a write goes to
the old control. 716 of the 2,164 rows and 230 of the 1,359 are as in VB6; 193 rows that show the form can't run there.

## `Load` and `Unload` given what isn't a form (2026-12-29, `/make`, native and p-code, SP6)

**The question.** What do `Load x` and `Unload x` do where `x` is Nothing, or holds something that's no form? A clean-up routine runs into
it with `Unload f` after `Set f = Nothing`.

**The probe.** 64 operands, each with `Load` and with `Unload`, in a procedure with an error handler, and one with `On Error Resume Next`. Native and p-code agreed on all 130 rows,
and the two statements on every row but those of a control array's own element.

| `x` | `Load x`, `Unload x` |
|---|---|
| **Nothing:** `Dim x As Form2`, `As Form`, `As MDIForm`, `As Object`, `As Control`, `As TextBox`, `As Collection` or `As StdFont`, never set; `x` after `Unload x` and `Set x = Nothing`; a Variant set to Nothing; `Nothing` written there; a function that gives it; an array's element; a Collection's item | **91** Object variable or With block variable not set |
| **a Variant without an object:** Empty, a number, a text (also "Form2"), Null, an Error value, an array | **424** Object required |
| **an object that's neither a form nor a control array's element:** a Collection, a class, a TextBox, a whole control array, `App`, `Screen`, `Forms`, a font | **361** Can't load or unload this object |
| a class whose default member gives a form | **361,** so the default member doesn't count |
| a control array's element that was drawn in the designer, by name or in an `Object` | `Load` **360** Object already loaded, `Unload` **362** Can't unload controls created at design time |
| `Forms(99)`, an array's element that isn't there | **9** Subscript out of range |
| a Collection's item that isn't there | **5** Invalid procedure call or argument |
| `5` or `"Form2"` written there | compile error "Type mismatch" |
| a form that was unloaded and is still held, or never loaded, or `Dim x As New Form2` | no error; `Load` raises Load, `Unload` nothing |

- **The declared type doesn't matter.** `Dim x As Collection: Unload x` compiles, and is 91 like the others.
- **`On Error Resume Next` goes on** with the next statement, and `Err` holds 91 and its text.

**HexIDE,** main at `c46a616b2` in the headless runner: the 91s, 424s and 361s end the program there, but for `Load (x)` and `Unload (x)`, in brackets, which are 91. These end it too: `Load x`
with a control array's first element in an `Object`, `Load Forms(99)`, and the item of a Collection that was declared
`As New` and not used before. The operands VB6 doesn't compile weren't tried. The other rows are as in VB6.
A form held in an array, a Variant's array or a Collection loads and unloads.
