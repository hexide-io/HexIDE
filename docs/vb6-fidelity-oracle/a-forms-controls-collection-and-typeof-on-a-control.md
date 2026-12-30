## A form's Controls collection, and TypeOf on a control (2026-10-23, #1060)

**The question.** What a form's `Controls` holds and in what order, how `Controls(i)` takes its index, how it behaves
while controls are loaded and unloaded, and what `TypeOf` answers for a control. Real programs walk `Controls` to clear,
enable or resize every control of a kind, and pick the kind with `TypeOf`.

**The probe.** `/make` and a run of the EXE, native and p-code, with every probe line under `On Error Resume Next` and
written to a file. Form1's blocks, in file order: `Timer1`, `Command1`, `Text1` index 0, `Frame1` holding `Check1`,
`Text1` index 1, `Label1`, `Line1`, then `mnuFile` holding `mnuOpen`. A second form put `CommonDialog1` between
`Command1` and `Text1(0)`, with a menu array `mnuItem(0)` and `mnuFile` holding a separator `mnuSep` and `mnuLast`.
Four rounds.

**What it holds.** Native and p-code identical:

| Probe | Result |
|---|---|
| `Controls.Count`, `Me.Controls.Count` | 10, 10 |
| For Each, `Name` and `TypeName` | `Timer1 Timer`, `Command1 CommandButton`, `Text1 TextBox`, `Frame1 Frame`, `Check1 CheckBox`, `Text1 TextBox`, `Label1 Label`, `Line1 Line`, `mnuFile Menu`, `mnuOpen Menu` |
| `Controls(i).Name` for i from 0 | the same order |
| the second form's order | `Command1 CommonDialog1 Text1(0) Command2 mnuItem(0) mnuFile mnuSep mnuLast` |
| `TypeName(Controls)`, `TypeName(Me.Controls)` | Object, Object |
| `TypeName` of the CommonDialog, `mnuFile` and the separator | CommonDialog, Menu, Menu |
| `c.Index` on a control in no array | 343 |
| `Command1.ZOrder 1: Command2.ZOrder 0`, then For Each | the order unchanged |
| `Form1.Controls.Count` from Form1's own code | 10 |

So `Controls` is every control in the order its file holds the blocks (for a file VB6 saved: *The order of Controls*, below, has the
rule for any other). A container comes before what it holds, and each
element of a control array sits at its own block. The menus and their submenus are included, as is a control HexIDE
keeps as text. `ZOrder` doesn't reorder it.

**`Controls(i)` and `Controls("Name")`:**

| Index | Result |
|---|---|
| 0, `Controls.Item(0)` | Timer1 |
| `Controls.Count`, -1, 32767 | 9 |
| 1.6, 2.5, `CByte(2)`, `"1.5"`, `"2.5"` | Text1, element 0: position 2 |
| -0.4 | Timer1 |
| 100000 | 6 |
| `True` | 9 |
| `Null` | 13 |
| `"1"`, `"01"`, `"1 "`, `"1e0"` | Command1: position 1 |
| `"1,5"` | 9: 15 under en-US, where the comma groups thousands |
| `"-1"`, `"+1"`, `" 1"`, `"&H1"`, `"x1"`, `"Nope"` | 730, "Control 'x1' not found" with the name as given |
| `""` | 728, "'' is not a legal control name" |
| `"command1"`, `"Check1"`, `"mnuOpen"`, `"Label1"` by `Item` | each found: in any case, nested, a submenu |
| `"Command2 "` | 730: no trimming |
| `Controls!Command2` | Command2 |
| `"Text1"`, the array's name | the array: `TypeName` Object, `.Count` 2, and `(0)` a TextBox |
| `Controls("Command1") Is Command1`, `Controls(1) Is Command1` | True, True |
| `Set c = Controls: c.Count` | Object, 10 |
| `v = Controls`, `v` a Variant | 450, and `v` stays Empty |
| `Controls(0)` in a string | True: Timer1's default member, `Enabled` |

A number is converted as CInt converts it: halves to even, 6 past an Integer. A String is a position only when it
**starts with a digit**, and then converts as CInt converts that string. `"-1"`, `"+1"` and `" 1"` are names, though
CInt reads each as a number. That is the rule the rows fit, not one VB6 documents. Controls' names can't start with a
digit, so it never hides a control.

**Loading and unloading.** Native and p-code identical, except as noted:
- `Load Text1(2)` adds the element at the end, and `Load mnuItem(1)` adds the menu element at the end too. Count goes up
  by one.
- `Unload` takes the element out, and a later `Load` of the same index goes at the end again. Loads in the order 3 then 1
  list 3 before 1.
- **A For Each goes on from where it is.** A loop that unloads the element it is on reaches the next. A loop on
  `Command1` that unloads a later element doesn't reach it. One that loads an element doesn't reach the new one either:
  a Collection's loop does (#1471).
- **One row resisted explanation.** In p-code only, a loop that unloaded an element it had already passed, followed by an
  `Unload` of the rest and a `Load` of indexes 1, 2 and 3, then listed 2, 3, 1. Native code listed 1, 2, 3, as both did
  in every other sequence. Measured, but no rule I would defend.

**`TypeOf`.** Native and p-code identical:

| Expression | Result |
|---|---|
| `TypeOf Text1(0) Is TextBox`, `Is VB.TextBox`, `Is Control`, `Is Object` | True each |
| `TypeOf Text1(0) Is CommandButton` | False |
| `TypeOf CommonDialog1 Is CommonDialog`, `Is MSComDlg.CommonDialog`, `Is Control` | True each |
| `TypeOf mnuLast Is Menu`, `Is Control`; the separator `Is Menu` | True each |
| A variable `As Object` holding `Text1(0)`, `Is TextBox`, `Is Control` | True, True |
| `TypeOf` a variable holding `Controls`, `Is Object`, `Is Collection` | True, False |
| `TypeOf Text1 Is Object`, the array | True |
| `TypeOf Me Is Form`, `Is Form1`, `Is Object`, `Is Control` | True, True, True, False |
| `For Each c In Controls: If TypeOf c Is TextBox Then …` | reaches each TextBox |
| `For Each t In Controls`, `t As TextBox`, under Resume Next | 13 at the first control, the body runs once, and `t` is Nothing |

**`Controls.Add` and `Remove`.** `Set c = Controls.Add("VB.CommandButton", "cmdNew")` gives a CommandButton, enumerated
last, and `Controls.Remove "cmdNew"` takes it out. `Controls.Remove "Command1"`, placed at design time, raises 729.
#1556 measured both in full and HexIDE runs them: "Controls.Add and Controls.Remove".

**Shape BackColor (#2070, reported from the #1556 probes).** Native and p-code both read
`c.BackColor` as -2147483643 (`&H80000005&`, window background) after
`Set c = Controls.Add("VB.Shape", ...)`. The issue records that Shape exposes BackColor alongside BorderColor
and FillColor, with BackStyle deciding whether the background paints. No design-time Shape default was probed.
Provenance: [#2070](https://github.com/hexide-io/HexIDE/issues/2070), reporting the #1556 measurements;
this is a transcription of that result, not a new probe. HexIDE's property bridge now exposes the stored
BackColor; dynamic creation remains #1556 and the existing design-time default is unchanged.


### In HexIDE (#1060)

`FormControls` is the collection. The loader builds it in file order and gives it to the form instance. A preserved
block, the CommonDialog, takes its place among its container's children by its ordinal, as the writer puts it back.
A control-array element loaded or unloaded at run time joins or leaves it. Its For Each starts from the controls it
held and passes over any since unloaded. `Controls`, `Me.Controls` and `Form2.Controls` reach it, and so do
`Controls(i)`, `Controls!Name` and a variable holding it.

**`TypeOf` was False for every control**, whatever the type named, so the usual loop did nothing, silently. It now answers
as the table shows, from the class `TypeName` gives a control. A form is a `Form` too.

**`Unload c`**, with `c` holding an array element, unloads it, as the cleanup loop needs. Only `Unload Text1(i)` used
to.

**Not followed:**
- The p-code order after the row that resisted explanation: HexIDE lists 1, 2, 3, as native code does.
- `For Each t In Controls` with `t As TextBox`: HexIDE binds every control and raises nothing, where VB6 raises 13 at the
  Timer. A missing error, filed as #1563. Followed since #4832 (2026-11-19): the 13 at the Timer, one pass of the body,
  and `t` left Nothing, as the table above records.

**Not measured:** `Controls` on a UserControl, and on a form while its Initialize runs.


### `Set` of a control into a variable of another class (2026-11-18, #1563)

**The probe.**
- **Build:** vb6.exe 6.00.9782 with MSVBVM60 6.00.9848, `/make` native and p-code in session 0. The two builds logged every row identically.
- **The form:** a Timer, an HScrollBar, a VScrollBar, a CommandButton, a PictureBox, a TextBox, a ComboBox and a ListBox.
- **The project** also has a class, `Class1`.
- **Each row:** one `Set` under `On Error Resume Next`, with the error it raised.

**`TypeName`**, of each control by name and through `For Each c In Controls`, gives the class as the .frm names it: `Timer`, `HScrollBar`, `VScrollBar`, `CommandButton`, `PictureBox`, `TextBox`, `ComboBox`, `ListBox`. `TypeName(Me)` is `Form1`.

| Statement | VB6 |
|---|---|
| `Set t = Text1`, `t As TextBox` | ok |
| `Set t = List1`, `t As TextBox` and Nothing | **13**, and `t` is still Nothing |
| `Set t = List1`, `t` holding Text1 | **13**, and `t` is still Text1 |
| `Set h = HScroll1`, `h As HScrollBar` | ok |
| `Set h = VScroll1`, `h As HScrollBar` | **13** |
| `Set vs = HScroll1`, `vs As VScrollBar` | **13** |
| `Set lb = Combo1`, `lb As ListBox` | **13** |
| `Set cb = Text1`, `cb As CommandButton` | **13** |
| `Set c = Text1`, `Set c = Timer1`, `c As Control` | ok |
| `Set c = Me`, `c As Control` | **13** |
| `Set o = Text1`, `o As Object` | ok |
| `Set f = Me`, `f As Form` | ok |
| `Set f = Text1`, `f As Form` | **13** |
| `Set c1 = Text1`, `c1 As Class1` | **13** |
| `Set t = Me`, `t As TextBox` | **13** |
| `Set t = New Class1`, `t As TextBox` | **13** |
| `Set v = Text1`, `v` a Variant | ok |
| `Set t = v`, `v` a Variant holding Text1 | ok |
| `Set t = v`, `v` a Variant holding List1 | **13** |
| `Set t = o`, `o As Object` holding List1 | **13** |
| `For Each t In Controls`, `t As TextBox`, the Timer first | 13; the body runs once, and `t` is Nothing, as the table above records |

- **A control goes only into a variable of its own class,** `Control`, `Object` or a Variant. Anything else is 13, and the variable keeps what it held.
- **An HScrollBar and a VScrollBar are different classes.** Neither goes into the other's variable.
- **The check is made at the `Set`, on the object itself.** It doesn't depend on what the right-hand side was declared as: from a Variant or an `As Object` variable, a wrong control is 13 and the right one is accepted.
- **A form isn't a `Control`,** and a control isn't a `Form`.

**Not measured:** a control array's element, a UserControl, an OCX control, and `As VB.TextBox`.
An array's element is in the next section.

### `Set` into an array's element of a control's or a form's type (2026-12-28, #9129, `/make`, native and p-code, SP6)

**The question.** The section above has variables. Does an element of an array refuse the same objects?

**The probe.** VB6 SP6 on the Win10 guest, 27 declarations, native code and p-code alike: `TextBox`, `CommandButton`, `Control`, `Form`, `Form1`, a class `C1`, `Object`, `Collection` and
`MDIForm`, each as a variable, as an element of `Dim a(2)` and as one of `ReDim a(2)`. Each got a TextBox, a CommandButton, Form1, Form2, a `C1`, a `Collection` and Nothing, first out of an
`As Object` variable and then out of a Variant. The element was Nothing before each.

**An element takes what a variable of its type takes, and refuses everything else with 13.** It's still Nothing then. In all 27 the fixed array, the dynamic one and the variable agree.

| Declared | takes, besides Nothing |
|---|---|
| `TextBox`, `CommandButton` | its own kind |
| `Control` | the TextBox and the CommandButton |
| `Form` | both forms |
| `Form1` | Form1, and not Form2 |
| `C1`, `Collection` | its own class |
| `MDIForm` | none of them. Neither form is one |
| `Object` | all of them |

**Asked for `TextBox` with the same seven, and the same answers:** an array of the module, one with two dimensions, `Static a(2)`, `ReDim a(2) As TextBox` where nothing else declares it,
`As VB.TextBox`, and in a `Type` a field `t(2) As TextBox` and one `t As TextBox`. A field `f(2) As Form` takes the two forms alone.

- **An element that holds a TextBox keeps it** when a CommandButton is refused.
- **Given to `Sub Give(x As Object)`, the element is refused in there:** `Set x = Form1.Command1` is 13, and the element is still Nothing.
- **`For Each x In a` runs** over an array `As TextBox`, with `x` a Variant.

**Copied into a Variant, the array loses that.** After `w = a`, with `a(2) As TextBox`, `Set w(1) = Command1` is taken, and `TypeName(w(1))` is `CommandButton`.

**HexIDE** 0.12.0 agrees for a variable, but for `MDIForm`, and for the elements of `Control`, `C1`, `Collection` and `Object`. An element `As TextBox`, `CommandButton`, `Form` or `Form1`, and all
three `As MDIForm`, take every object, and `For Each` over an array of the first three stops the program (#9129). A Type's fields agree.

**Not measured:** a control library's type, and a UserControl's.

### Bang access on the form (#2066)

Issue #2066 records the #1556 measurement, with native and p-code agreeing: `Me!a2`
returns the control named a2, just as `Controls!a2` and `Controls("a2")` do. Reading
`Me!a2.Name` therefore reaches that control's Name. The form's default member is
Controls. The measurement includes a control created with `Controls.Add`, which #1556 now
implements, and form bang reads use the same Controls lookup.

Provenance: [#2066](https://github.com/hexide-io/HexIDE/issues/2066), reporting the
native and p-code probes made for #1556. No new compiler run was made for this fix.

## Reading a Frame caption (#2063)

Provenance: issue hexide-io/HexIDE#2063, reporting measurements made while testing #1556.
With `Set c = Controls.Add("VB.Frame", "z")`, reading `c.Caption` returns the empty string
in both native and p-code VB6 builds. Reading `Frame1.Caption` returns the caption saved
in the `.frm`. The issue does not record a caption-assignment probe or its result.

### The order of Controls: windowed first, then windowless, in each container (2026-12-24, #8004, `/make`, native and p-code, SP6)

A form file written by hand, since VB6 itself saves a form's blocks in this order already. `Sub Main` calls the form, which writes
each control's name to a file, through `For Each` and then by position. **Native code and p-code gave the same 19 lines.**

**Overturned:** "in the order the file holds their blocks", from #1060. That probe's file had its windowless controls after the
windowed ones, as VB6 writes them, so the two orders were one.

The form's blocks, in the file's order, with what each container holds in brackets:

```text
Tm1 A L(0) Sh1 T(0) Ln1 I(0) F[LF O(0) IF1 TmF ShF CF] P[LP TP LnP] K L(1) H T(1) Lx Tm9(0) C mFile[mOpen mArr(0)] mHelp
```

`Tm…` are Timers, `A` and `C` CommandButtons, `L…` Labels, `Sh…` Shapes, `T…` TextBoxes, `Ln…` Lines, `I…` Images, `F` a Frame, `O` an OptionButton, `CF` a CheckBox, `P` a PictureBox, `K` a ListBox, `H` an HScrollBar and `m…` menus.

| When | `For Each c In Controls`, and `Controls(0)` to `Controls(Count - 1)` alike |
|---|---|
| as the form loads | `Tm1 A T(0) F O(0) TmF CF LF IF1 ShF P TP LP LnP K H T(1) Tm9(0) C L(0) Sh1 Ln1 I(0) L(1) Lx mFile mOpen mArr(0) mHelp` |
| after `Load T(2)`, `L(2)`, `I(1)`, `O(1)`, `Tm9(1)`, `mArr(1)` | the same, then `T(2) L(2) I(1) O(1) Tm9(1) mArr(1)` |
| after `Unload T(2)`, `Load T(3)`, `Load L(3)` | the same without `T(2)`, then `T(3) L(3)` |
| after `Controls.Add` of a Label `D1`, a TextBox `D2`, and a Label `D3` in `P` | the same, then `D1 D2 D3` |
| after `ZOrder` 0 and 1 on two buttons and two Labels | unchanged |

A second form, with blocks `X1` Label, `X2` TextBox, `X3(5)` Label, `X4` TextBox, `X3(2)` Label, `X5` Image, `X6(7)` TextBox, `X7` Line, `X6(1)` TextBox, `X9` OLE container, `X10` DriveListBox, gives `X2 X4 X6(7) X6(1) X10 X1 X3(5) X3(2) X5 X7 X9`. It also had a Data control, `X8`, after `X6(1)`, which came there: `X2 X4 X6(7) X6(1) X8 X10 …`.

**The rule those rows give:**

1. In each container, and on the form itself: the controls with a window in the file's order, each followed at once by what it
   holds, then the ones without, in the file's order. Without one: Label, Image, Shape, Line and the OLE container. A Timer counts as
   having one, though it doesn't.
2. The menus come after all of those, each before what it holds.
3. A control loaded or added later goes at the end, whatever it is and whatever holds it.
4. `ZOrder` doesn't move anything, and neither does setting `Container`: `Set A.Container = F`, `Set Lx.Container = P` and
   `Set K.Container = F` left the order as it was.

**Not measured:** an ImageList or a CommonDialog.

**In HexIDE** (#8004): the same order, for `For Each` and `Controls(i)`. Tab order, which `Default` button wins, and
[`Me`'s items in the Locals window](me-in-the-locals-window.md) still go by the file, as measured.

## `Me("Text1")`, a form's default member (2026-12-26, #9027, #9026, `/make`, native and p-code, SP6)

**The question.** `Me!Text1` finds a control (#8075), and a form in parentheses is its `Controls` (#8155). What do `Me("Text1")`, `f(0)` and
`Forms(0)("Text1")` give, on either side of an assignment? And does an MDI form's own code reach its child by a bare `ActiveForm`?

**The probe.** 146 programs of one statement each, built with `/make` as native code and as p-code, which agreed in every one, and run in the Win10 guest, in a session without a
keyboard focus. `Form1` holds the TextBox `txtB` ("two"), the Label `lbl` ("cap0"), the OptionButtons `opt(0)` and `opt(1)` ("o0", "o1"), the
Timer `tmr` and the menu `mnuA`. `f` is `As Form`, `g As Form1`, `x As Object`. The MDI form has a menu, and its child `frmDoc` a `Text1`.

**The form's `Controls` are its default member, in every place where a value can stand:**

| Statement | VB6 |
|---|---|
| `Me("txtB").Text`, `Me("TXTB").Name`, `Me("txt" & "B")`, `Form1("txtB")`, `g("txtB")`, `f("txtB")`, `x("txtB")`, `Forms(0)("txtB")` | the TextBox |
| `Me("txtB").Text = "q"`, `Me("txtB").Move 5, 5`, `With Me("txtB")`, `Set k = Me("txtB")`, `c.Add Me("txtB")` | the TextBox |
| `r = Me("txtB")`, `Len(Me("txtB"))`, `Me("txtB") + Me("lbl")`, `If Me("txtB") = "two"`, `v = Me("txtB")` with `v As Variant` | its value, "two" |
| `Me(0)`, `Me(1)`, `Me(1.5)`, `Me("1")`, `Me("1e0")` | by position: `txtB`, then `opt` for the other four |
| `Me(txtB)` with "lbl" in the TextBox | the Label: a control stands for its value |
| `Me("opt")`, with `.Count`, `.LBound`, `(1)`, `("1")` | the array, and its elements; `TypeName` is `Object` |
| `Me("opt", 1)` | **the element `opt(1)`** |
| `Me("opt")(5)` | 340 |
| `Me("txtB", 1)`, `Me.Controls("txtB", 1)`, `Me("txtB")("x")` | **344** "Must specify index for object array" |
| `Me("nope")`, `Me("")` | 730, 728 |
| `Me(99)`, `Me(-1)` | 9 |
| `Me(Null)` | 13 |
| `Me()` | 438 |
| `For Each k In Me`, `For Each k In x` | `txtB opt opt tmr lbl mnuA` |
| `Me.Count`, `x.Count`, and a bare `Count` in the form's code | 6, as `Me.Controls.Count`; a `Dim Count` of the procedure's comes first |
| `Count = Count + 1`, `Me.Count = 5` | won't build, with the words below; `x.Count = 5` is **383** "'Count' property is read-only" |
| a `Private Count` or a `Function Count` in the form | won't build: "Member already exists in a object module from which this object module derives" |

**A value given to one goes to the control only where VB6 finds the member as the program runs:**

| Statement | VB6 |
|---|---|
| `f("txtB") = "h"`, `x("txtB") = "j"`, `Forms(0)("txtB") = "n"`, and `x("txtB") = "z"` with `Set x = Me.Controls` | sets the text |
| `Me("txtB") = "z"`, `Form1("txtB") = "x"`, `g("txtB") = "k"`, `Me.Controls("txtB") = "z"` | **won't build:** "Function or interface marked as restricted, or the function uses an Automation type not supported in Visual Basic" |

**In the MDI form's own code** each of these runs: `ActiveForm.Caption = "n"`, `ActiveForm.Text1.Text = "c"`, `ActiveForm.Text1 = "c"`,
`ActiveForm.Dirty = True` (the child's `Public` variable), `ActiveForm.Text1.SelStart = 0`, `Set ActiveForm.Text1.Font = Me.ActiveForm.Font`,
`With ActiveForm`, `Unload ActiveForm`, `ActiveForm("Text1").Text = "x"` and `Screen.ActiveForm("Text1").Name`. `Me("mnuNew").Caption` is a menu's,
and `Me(0)` the first menu. `ActiveForm("Text1") = "y"` won't build, with the words above.

**What HexIDE had wrong.** All of the first table was 438, but for `For Each`, or refused as unmeasured (#4906) through an `Object`.
