## A control where a value is wanted is its default member (2026-10-12, #790)

Measured to decide what HexIDE should do with `s = Text1` until it has default members. Real `vb6.exe` 6.00.8176
(the original release), guest locale en-GB. Two `/make` runs of a form holding `Text1`, `Label1`, `Command1` and `Check1`, each
statement under `On Error Resume Next`, with the value, its `TypeName` and `Err.Number` logged.

| Statement | Result | Err |
|---|---|---|
| `s = Text1` / `s = Label1` (s As String) | `"Text1"` / `"Label1"`: the Text and the Caption | 0 |
| `v = Text1` (v As Variant) | `"Text1"`, String | 0 |
| `v = Command1` / `v = Check1` | `False`, Boolean / `0`, Integer: the Value | 0 |
| `n = Check1` (n As Long) | `0` | 0 |
| `n = Text1` (n As Long), Text1 holding `"Text1"` | unchanged | 13 |
| `i = Text1` / `d = Text1` (Integer / Double), Text1 holding `"42"` | `42` / `42` | 0 |
| `s = Command1` / `b = Command1` (String / Boolean) | `"False"` / `False` | 0 |
| `Set o = Text1 : s = o` (o As Object) | `"42"` | 0 |
| `v = o` | `"42"`, String | 0 |
| `Set v2 = Text1` | `TypeName(v2)` is `TextBox` | 0 |
| `v2 = Text1` after that Set (a Let) | `TypeName(v2)` is `String` | 0 |
| `Label1 = "x"` / `Text1 = "y"` / `Check1 = 1` | Caption `x` / Text `y` / Value `1` | 0 |

So a Let never stores the reference: the right-hand side is read through its default member, then converted to the
target's type as any value is (`n = Text1` is 13 because `"Text1"` is not a number). Only `Set` stores the
reference. The last row is the Let side: assigning to a control assigns its default member.

**HexIDE, after #790's guardrail.** HexIDE has no default members yet. It used to store the reference, which
answered wrong without a word: `s = Text1` held `"HexIDE.Runtime.BuiltinControls.VBTextBox"` and `v = Text1` kept
the control. A Let of a control or of an in-box object (`Err`, `App`, a control array) now stops the run with
`NotImplementedException` naming #790, whatever its target. `Set`, `For Each` and passing a control as an argument
are unaffected. `Label1 = "x"` is still a compile error ("Method or data member not found"). `n = Err` reads
`Err.Number` in VB6 by the documentation; that was not measured.

**Superseded for the in-box objects by #840**, which measured them ("An object used as a value"): `n = Err` stores
Err.Number, `s = App` raises 438, and `Debug` and a control array used as values are compile errors. The #790
refusal now covers controls only.

### Each intrinsic control's default member (2026-11-21, #790, SP6)

**The question.** The rows above covered a TextBox, a Label, a CommandButton and a CheckBox. Building default members needs every intrinsic control's.

**Where the default is.** In VB6.OLB every intrinsic control has a member named `_Default` at member ID 0, the one a value context uses. The library doesn't say which property it duplicates, so each one was read and written at run time to find out. The library's dump is `corpus/inbox-controls/typelib/VB6-members.jsonl` (#1433), which a TLI walk of VB6.OLB matched.

**The probes.** A form holding one of each intrinsic control, with the Data control and the OLE container in a project of their own. Each statement ran under `On Error Resume Next`. A read was `v = ctl` into a Variant, directly and through `As Object`, and `CallByName(ctl, "_Default", VbGet)`. A write was `ctl = x`, then the candidate properties were read back. Built with `/make` on vb6.exe SP6 as native code and as p-code, the two agreed except where the value was a picture handle.

| Control | `_Default` in VB6.OLB | Stands for | Read as a value | Written, and read back |
|---|---|---|---|---|
| TextBox | get, let; `BSTR` | `Text` | `"T1"`, String | `= "y"`: `Text` is `y` |
| Label | get, let; `BSTR` | `Caption` | `"L1"`, String | `= "x"`: `Caption` is `x` |
| Frame | get, let; `BSTR` | `Caption` | `"F1"`, String | `= "f"`: `Caption` is `f` |
| CommandButton | get, let; `BOOL` | `Value` | False, Boolean | `= True`: `Value` reads False again. `Default`, `Cancel` and `UseMaskColor`, the other False Booleans, stayed False |
| CheckBox | get, let; `I2` | `Value` | 0, Integer | `= 1`: `Value` is 1 |
| OptionButton | get, let; `BOOL` | `Value` | False, Boolean | `= True`: `Value` is True |
| ListBox | get, let; `BSTR` | `Text` | `""` with nothing selected | `= "b"`, over `a` and `b`: `ListIndex` 1, `Text` `b` |
| ComboBox | get, let; `BSTR` | `Text` | `"B1"` (Style 0), `""` (Style 2) | `= "z"` (Style 0): `Text` is `z` |
| HScrollBar, VScrollBar | get, let; `I2` | `Value` | 0, Integer | `= 5` (HScrollBar): `Value` is 5 |
| PictureBox | get, let, set; `VARIANT` | `Picture` | a Long, the picture's `Handle`: 0 when empty, the icon's handle once `Form1.Icon` was assigned | `CallByName(..., "_Default", VbSet, Form1.Icon)`: `Picture.Handle` is the icon's |
| Image | get, let, set; `VARIANT` | `Picture` | as the PictureBox | `Image1 = Form1.Icon`, a Let and not a Set: `Picture.Handle` is the icon's |
| Shape | get, let; `I2` | `Shape` | 0, Integer | `= 3` through `As Object`: `Shape` 3; `BackStyle` 0 and `FillStyle` 1 unchanged |
| Line | get, let; `BOOL` | `Visible` | True, Boolean | `= False` through `As Object`: `Visible` False; `BorderStyle` unchanged |
| Timer | get, let; `BOOL` | `Enabled` | True, Boolean | `= False`: `Enabled` False; `Interval` still 0 |
| DriveListBox | get, let; `BSTR` | `Drive` | `"c:"` | `= "c:"`: `Drive` is `c:` |
| DirListBox | get, let; `BSTR` | `Path` | the current folder | `= "C:\"`: `Path` is `C:\` |
| FileListBox | get, let; `BSTR` | `FileName` | `""` | `= "*.txt"`: `FileName` stays `""` and `Pattern` becomes `*.txt`, as a pattern given to `FileName` does |
| Menu | get, let; `BOOL` | `Enabled` | True, Boolean | `= False`: `Enabled` False; `Checked` False and `Visible` True unchanged. `= True` changed nothing |
| Data | get, let; `BSTR` | `Caption` | `"D1"` | `= "D2"`: `Caption` `D2`; `DatabaseName` and `RecordSource` stayed empty |
| OLE | let only; `I2` | not run | **394** "Property is write-only" | not run: an OLE container's writes are actions, which can open a dialog |

**The form classes are different.** Form's `_Default` is a get returning an object, with no parameters, and so are MDIForm's, UserControl's, PropertyPage's and UserDocument's. `v = Form1` and `CallByName(Form1, "_Default", VbGet)` both raised **450**. That's reasoned, not checked: the object it returns has a default that needs an argument. The other four classes weren't run.

**Overturned:**
- **A PictureBox's default isn't read as an object.** Its `_Default` is typed `VARIANT` with a get, a let and a set, but read as a value it gave a Long, the picture's handle, never the picture.
- **`Image1 = Form1.Icon` assigns the picture without `Set`.**

**Not measured:** `Option1 = False` on a selected button; a ListBox write of text that matches no item; MDIForm and the other form classes.

### A control printed, written to a file, and joined with `&` (2026-11-23, #5385, SP6)

**The question.** The sections above read a control into a variable. #5385 found HexIDE printing a control's .NET type
name for `Debug.Print c`. What do `Print #`, `Write #` and `&` give for a control, and is it the same through
`Control`, `Object` and a Variant?

**The probes.**
- **Setup:** VB6.EXE 6.00.9782 (SP6) in a clone of the oracle guest. Each project was built with `/make` as native code
  (`CompilationType=0`) and as p-code (`CompilationType=-1`), and each exe was run in session 0. The two builds wrote
  the same file, line for line, in every probe.
- **`Print #` stands in for `Debug.Print`,** which a compiled program drops.
- **The program:** each statement ran in `Form_Load` under `On Error Resume Next`, followed by a line logging
  `Err.Number`. Every row below read 0.
- **The first form** held `Label1` ("L1"), `Text1` ("T1"), `Command1`, `Check1` and an empty `Picture1`. Each was
  printed directly, then through `c As Control`, `o As Object` and `Set v =` a Variant.
- **The second form** held one each of the eleven controls in the table below. Before the probes,
  `List1.AddItem "a"`, `List1.AddItem "b"`, `Check1.Value = 1`, `Option1.Value = True`, `HScroll1.Value = 5`,
  `VScroll1.Value = 7` and `Shape1.Shape = 3`. Each control went through `Print #1, X`, `Print #1, o` with
  `Set o = X`, `Write #1, X`, `Write #1, o`, and `s = "" & X`.

| Control | `Print #1, X`, and through `Object` | `Write #1, X`, and through `Object` | `"" & X` |
|---|---|---|---|
| TextBox `"T1"` | `T1` | `"T1"` | `T1` |
| Label `"L1"` | `L1` | `"L1"` | `L1` |
| Frame `"F1"` | `F1` | `"F1"` | `F1` |
| ComboBox, Style 0, `"K1"` | `K1` | `"K1"` | `K1` |
| ListBox, nothing selected | an empty line | `""` | empty |
| ListBox, `ListIndex = 1` | `b` | `"b"` | — |
| CommandButton | `False` | `#FALSE#` | `False` |
| OptionButton, `True` | `True` | `#TRUE#` | `True` |
| CheckBox, 1 | ` 1 ` | **`"1"`** | `1` |
| HScrollBar, 5 | ` 5 ` | **`"5"`** | `5` |
| VScrollBar, 7 | ` 7 ` | **`"7"`** | `7` |
| Shape, 3 | ` 3 ` | **`"3"`** | `3` |

From the first form:
- **Through `Control`, `Object` and a Variant,** each control printed what it printed directly: `L1`, `T1`, `False`
  and ` 0 ` for the empty PictureBox.
- **`Print #1, Command1; Check1; Picture1`** gave `False 0  0 `.
- **`Print #1, Label1; Text1`** gave `L1T1`.
- **`Print #1, Label1, Text1`** gave `L1` and `T1` a print zone apart.
- **`Print #1, Label1;`** left the line open, as for any item.
- **`Write #1, Label1, Command1, Check1, Picture1`** gave `"L1",#FALSE#,"0","0"`.

**Readings:**
- **`Print #` and `&` use the default member,** the value `v = X` reads. A number prints as numbers do, with a leading
  space and a trailing one, and a Boolean as `True` or `False`.
- **`Write #` of a control quotes a numeric default.** A Boolean default is written as `#TRUE#` or `#FALSE#`, and every
  other default, numbers included, as a quoted string: `"1"`, `"5"`, `"0"`.
  - **The same values written once read out of the control are numbers:** `Write #1, Check1.Value,
    Picture1.Picture.Handle` gave `0,0`.
  - **So do these:** `v = Check1: Write #1, v` (`TypeName(v)` Integer), `i = Check1: Write #1, i`, and
    `Write #1, Check1 + 0, Picture1 + 0`.
  - **It's the control that's quoted,** reached directly, through `Object`, or through a Variant set to it (`Set v =
    Check1: Write #1, v` gave `"0"`). That's measured, but there's no rule I'd defend for why a Boolean escapes it.

**Not measured:** `Debug.Print` itself in the IDE's Immediate window; a PictureBox or Image holding a picture; the
Image, Line, Timer, Menu, the three file-system lists, Data and OLE controls.

### A control given to a function, a statement or a method (2026-12-23, #8112, SP6)

**The question.** `Len(Text1)` was 40 in HexIDE whatever the box held: the length of the control's .NET type name. The sections above cover
a Let, output, `&` and operators. What of everything else that takes a value?

**The probes.** Six `/make` batches on vb6.exe SP6, each built as native code and as p-code, a guest locale of en-GB. Every row ran under
`On Error Resume Next` and logged the `TypeName` and the value, or `Err.Number`. The two builds answered alike but for one: `Timer1 Mod 2` and
`Line1 Mod 2`, early bound, are Integer -1 in p-code and 1 in native code. Late bound they're -1 in both.

- **89 calls of a function** with a TextBox holding `"12"`, by its name, through a TextBox variable and through a Variant that was `Set` to it.
- **44 statements** with a TextBox holding `"3"`.
- **48 rows for each of 16 kinds of control, a form and `Nothing`,** early bound and through `As Object`, with a ListBox once with nothing chosen and once
  with something. The TextBox here is an empty one. Where `Len` of the control kept a program from compiling, the early-bound rows were run again without it.
- **62 methods, properties and file statements,** each in a program of its own.
- **22 operators and output rows** for the Timer, Line, Image, Shape and PictureBox, which the sections above left out.
- **63 more, each in a program of its own:** `Nothing` in the operators and conditions, `Switch`, a control that has been removed, and list indexes.

**A function reads the control's default,** the value `v = X` reads:

| Given a TextBox holding `"12"` | |
|---|---|
| `Len`, `LenB`, `Trim`, `UCase`, `Left`, `Mid`, `InStr`, `InStrRev`, `Replace`, `StrReverse`, `StrComp`, `Asc`, `Split` | of the text: `Len` 2, `LenB` 4, `Replace(Text1, "1", "x")` `"x2"` |
| `CInt`, `CLng`, `CDbl`, `CCur`, `Val`, `Abs`, `Int`, `Round`, `RGB(Text1, 0, 0)` | the number the text makes: 12 |
| `VarType`, `IsNumeric`, `IsEmpty`, `IsNull`, `IsDate` | about the text: 8, True, False, False, False |
| `Format(Text1, "000")`, and `Format(1.5, Label1)` with the caption `apple` | `"012"`, and `"apple"`: the caption is the mask |
| `Join(Array("a", "b"), Text1)`, `Join(Array(Text1, Text1), "-")`, `Filter(a, Text1)` | the text, as a delimiter, an element and a match |

**These keep the control itself:** `TypeName` (TextBox), `IsObject` (True), `Array`, `CVar`, the choices of `IIf`, `Choose` and `Switch`, a ByVal
parameter that is a Variant, a Collection's `Add`, and `Set`. `VarType(CVar(Text1))` is 8 all the same, as `VarType` reads the default of what
`CVar` gave it.

**A statement reads it too:** `If`, `If Not`, `Do While`, `Do Until`, `While`, `Select Case` and each kind of `Case`, all three parts of a `For`, a subscript
read or written, a `ReDim` bound, `On … GoTo` and `On … GoSub`, `LSet`, `RSet`, the `Mid` statement, `Seek`, `Error`, `Err.Raise`, and a ByVal parameter that is a
String, a Long or a Double. So do the file statements (`Open`, `Kill`, `MkDir`, `FileCopy`, a file number, a record number) and what a program gives another
control: `List1.AddItem Text1`, `List1.List(0) = Text1`, `Timer1.Interval = Text1`, `Text2(0).SelText = Text1`, `Text2(0) = Text1`, with
`Text2` a control array.

**A Collection takes it as a key,** where the control's default is a String: `c.Add "v", Text1` makes the key `"3"`, `c(Text1)` finds it, and `c(Text1)` with no such
key is **5**, the error for a key that isn't there, and not 9, the one for a position.

**Two don't compile:** `Put #1, , Text1` ("Can't Get or Put an object reference variable or a variable of user-defined type containing an object reference")
and `Width #1, Text1` ("Invalid use of property").

**Each control's value,** the same early and late bound, is the one the table above has:

| | |
|---|---|
| TextBox, ListBox, ComboBox | `Text`; a ListBox with nothing chosen is `""` |
| Label, Frame | `Caption` |
| CheckBox, OptionButton, CommandButton, HScrollBar | `Value` |
| Shape, Timer, Line | `Shape`, `Enabled`, `Visible` |
| DriveListBox, DirListBox, FileListBox | `Drive`, `Path`, `FileName` |
| Image and PictureBox with no picture | Long 0 |

**In operators and output the Timer and the Line are Booleans, and the Image and the PictureBox Longs:** `Timer1 + 0` is Integer -1, `Not Timer1` False,
`Timer1 & "x"` `"Truex"` and `Write #1, Timer1` `#TRUE#`; `Image1 + 0` is Long 0, `Not Image1` Long -1, and `Write #1, Image1` `"0"`, quoted as a CheckBox's is.

**What has no value:**

- **A form is 450** in every function above, `&`, a comparison, `If`, `Select Case` and a typed parameter, held `As Object`. `VarType` of it is 9, and the `Is` functions are False.
- **`Nothing` is 91,** in the functions, a typed parameter, every operator but `Is`, `If`, `ElseIf`, `Do While`, `Select Case`, a `Case`, a `For` bound and a subscript.
  `o = p` with both `Nothing` is 91 too, not True. `VarType` is 9, the `Is` functions are False, and `TypeName` is `"Nothing"`.
- **A control that has been removed is 735,** an empty Image and PictureBox included. `VarType` of it is 9, with no error.

**`Switch` converts its conditions in turn, and stops at the first that holds.** `Switch(True, 1, o, 2)` is 1 with `o` `Nothing`, where `Switch(o, 1, True, 2)` is 91.
A TextBox whose text isn't a Boolean is the same: 1 after a True, and 13 before one. A form is not: `Switch(True, 1, Me, 2)` is 450.

**Measured, with no rule I'd defend:** `CBool` of a control whose text is empty is **5** early bound and **13** through `As Object`. `CBool("")` is 13.

**Measured, but not about controls:** `Str` of a control whose value is False gives `"False"`, with no space before it, and `Err.Raise "3"` and `Error "3"` raise 3, reading the text as a number.

**`Len` of a control whose default isn't a String doesn't compile early bound:** `Len(Check1)` is "Variable required - can't assign to this expression". So is `Len(Me)`.

**Not measured:** a PictureBox or an Image holding a picture, a Menu, a Data control and an OLE container in a function; a ByRef parameter,
which [#8106](https://github.com/hexide-io/HexIDE/issues/8106) has.

### A control set through its form, a field or an array (2026-12-24, #8114 and #790, SP6)

**The question.** `Text1 = "x"` sets the box's `Text`. HexIDE did that for the bare name and for a variable, and stopped the program at `Form1.Text1 = "x"`
and `Text1(0) = "x"`. In an array of objects it did worse: `a(1) = 5` put the 5 in the control's place. Does VB6 treat every way of reaching a control alike?

**The probes.** 183 statements on one form, with a control array `T`, a standard module and a class. Each ran in a procedure of its own under
`On Error Resume Next`, called from `Sub Main` with the form loaded and not shown. Then the program wrote the property, or `Err.Number`. Built with `/make` as
native code and as p-code, the two wrote the same file. The rows are in `ControlDefaultThroughTests`.

**Yes: the control stays, and its default is set.**

| Reached through | |
|---|---|
| its form | `F1.Text1 = 5`, `Me.Text1 = 5`, `.Text1 = 5` in `With F1`, and `f.Text1 = 5` with `f` As F1, As Form, As Object or a Variant |
| a control array | `T(1) = 5`, `F1.T(1) = 5`, `F1.T.Item(1) = 5`, and `o(1) = 5` after `Set o = F1.T`. The index may be `"1"` or 0.6 |
| Controls and Forms | `F1.Controls.Item("Text1") = 5`, `o.Controls("Text1") = 5` with `o` As Object, `Forms(0).Text1 = 5`, `F1!Text1 = 5` |
| a class's or a form's variable | `k.o = 5`, declared As Object, As Control or As TextBox |
| a standard module's variable | `M.mt = 5`, and with the project's name in front |
| a Type's field | `u.t = 5`, `u.a(1) = 5` |
| an array of objects | `a(1) = 5`, for `Dim a(2) As Object`, `As Control`, `As TextBox` or `As Shape`, a dynamic or `Static` one, one with two dimensions, and one inside a Variant |

**A Variant is different:** it takes the 5 in place of the control, as a variable, a class's field, a module's variable or an array's element.

**`Command1 = True` clicks the button,** as `Command1.Value = True` does. So does choosing an OptionButton or a CheckBox this way.

**The errors:**

| | |
|---|---|
| Null, where VB6 knows the control's class: `Text1`, `Me.Text1`, `F1.T(1)`, a variable, a Type's field or an array declared As TextBox | **94** |
| Null, reached through As Object, As Control, As Form, a Variant or `Controls.Item` | **13** |
| Null, into a class's or a form's own `Public t As TextBox`: `k.t = Null`, `F1.tv = Null`, `Me.tv = Null` | **13**. Inside that form, plain `tv = Null` is 94 |
| no such element: `F1.T(9) = 5`, `o.T(9) = 5` | 340 |
| no such control: `F1.Controls.Item("Nope") = 5` | 730 |
| nothing there: a variable, a field or an element that is Nothing | 91 |
| an array's element that is a class without a default member, a Collection or a form | 438 |
| `F1.Check1 = 9`, `F1.Sh1 = 9` | 380 |
| `F1.Check1 = "q"` | 13 |
| `F1.H1 = 70000` | 6 |
| `o.T = 5` and `o.T(1, 2) = 5`, with `o` As Object | 450 |

**Six don't compile:** `F1.T = 5` ("Argument not optional"), `F1.T(1, 2) = 5` ("Wrong number of arguments or invalid property assignment"),
`F1.Text1(1) = 5` ("Can't assign to read-only property"), `a(1) = 5` with `a` As Form ("Invalid use of property"), and `F1.Controls("Text1") = 5` and
`Controls("Text1") = 5` ("Function or interface marked as restricted, or the function uses an Automation type not supported in Visual Basic").

**Overturned:** the table above gives a Shape and a Line as written through As Object, which is all that had been run. `F1.Sh1 = 3`, `s = 2` with `s` As Shape, and
`F1.Ln1 = False` work as well.

**Not in HexIDE yet:** `k.Box = 5` and `o.Box = 5`, where `Box` is a Property Get that gives a TextBox and has no Let. VB6 sets the box's `Text`. And
`P.F1.Text1 = 5`, with the project's name before the form's.

### `Nothing` in a Variant is 13 in a sum and 91 elsewhere (2026-12-25, `/make`, native and p-code, SP6)

**The question.** The section above has `Nothing` as 91 in every operator, asked of variables declared `As Object`. A random program joined text to an item of a Collection
that held `Nothing`, and got 13. When is it which?

**The probe.** VB6 SP6 `/make`, each EXE run unelevated on the Win10 guest's console on 2026-12-25 (hexide-vb6). 440 rows in two programs, which each logged the same from both builds. `v` and `w` are Variants after
`Set v = Nothing`, `ob` is an `As Object` variable never set, `e` is Empty and `er` an Error value.

| Expression | Result |
|---|---|
| `v` with a number, text, Empty, an Error value or `w`, by `+ - * / \ Mod ^ &` or `And Or Xor Eqv Imp`, on either side | **13** |
| `-v`, `Not v`, `Abs(v)`, `Int(v)`, `Fix(v)`, `Round(v)` | **13** |
| `v` with Null, by `+ - * /` | **Null** |
| `v` with Null, by `\ Mod ^ &` or `And Or Xor Eqv Imp` | 13 |
| `v` with any of these by `=`, `<` or `Like`, and `v = w` | 91 |
| `Sgn(v)`, `Sqr(v)`, `Exp(v)`, `CInt(v)`, `CDbl(v)`, `CDate(v)`, `CVar(v)`, `CByte(v)`, `CCur(v)`, `CDec(v)`, `Str(v)`, `Str$(v)`, `Chr(v)`, `Asc(v)`, `Oct(v)`, `Left$(v, 1)`, `Space(v)`, `CStr(v)`, `CLng(v)`, `CBool(v)`, `Len(v)`, `Val(v)`, `Trim(v)`, `UCase$(v)`, `Hex(v)`, `Format(v)`, `InStr(v, 1)`, `Year(v)`, `IIf(v, 1, 2)`, `s = v`, `n = v`, `If v Then n = 1`, `Select Case v` | 91 |
| `ob` in any of these, and `v` together with `ob`, by any operator | 91 |

- **What decides it is how the operand is held, not that it's `Nothing`.** (discriminating: `v + 1` beside `ob + 1`; rules out one error for `Nothing`)
- **An item of a Collection, an element of a Variant array and a Function `As Variant`** do as `v` does. A Function `As Object` does as `ob` does.
- **Null wins over `Nothing` in `+ - * /` only,** and only against a Variant.
- `Sgn` is 91, where `Abs`, `Int`, `Fix` and `Round` are 13. The probe can't say why.

**What this narrows:** *"`Nothing` is 91, in ... every operator but `Is`"*, in the section above, holds for an `As Object` variable.
