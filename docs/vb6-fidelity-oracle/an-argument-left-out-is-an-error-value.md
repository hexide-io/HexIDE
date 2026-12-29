## An argument left out, wherever a program can use it (2026-12-23, #7995, `/make`, native and p-code, SP6)

**The question.** `Sub Greet(Optional name)` is called as `Greet`. What do `"Hello " & name`, `Len(name)`, `Print #1, name`,
`Other name` and everything else a program can write with `name` do? `ismissing-and-the-shape-of-an-omitted-argument.md` had it that
an argument left out is a Variant of subtype Error. This page measures how far that goes.

**The probe.** One procedure to each row, `Private Sub R(Optional v)`. It's called twice: with `v` left out, and with `CVErr(5)` for
comparison. An expression is run as `r = <expression>` under `On Error Resume Next`, and `Err.Number` is passed on at once. A statement
stops at its first error, under `On Error GoTo`. 513 rows, all the same in native code and p-code.

**The answer: it's an Error value, and VB6 treats it as one.** What differs is only this:

| With `v` left out | Result | With `CVErr(5)` |
|---|---|---|
| `IsMissing(v)` | True | False |
| `CStr(v)`, and `Print #1, v` | `Error 448` | `Error 5` |
| `Write #1, v` | `#ERROR 448#` | `#ERROR 5#` |
| `CInt(v)`, `CLng(v)`, `CSng(v)`, `CDbl(v)`, `CCur(v)` | 448 | 5 |
| `CByte(v)` | error 6 | 5 |
| handed on as some built-in functions' own optional argument (below) | as if it weren't written | error 13 |

448 is "Named argument not found". **It isn't `CVErr(448)`, though:** `v = CVErr(448)` is False, and `v = v` is True.

### What raises 13

Every row here is 13 for both.

- **Operators:** `&` on either side, with Null and Empty too; `+ - * / \ Mod ^`, unary `-`, `Not And Or Xor Eqv Imp`, with Null too, and
  `v And 0` and `v Or -1`; `=`, `<>`, `<`, `>` with a number, text, True, Null or Empty; `Like` on either side, with Null too.
- **Text functions:** `Len LenB Trim LTrim RTrim UCase LCase Left Right Mid LeftB RightB MidB StrReverse Asc AscW AscB Val Str Hex Oct Chr
  ChrW Space String StrConv InStr InStrB InStrRev Replace Split StrComp Join Filter`, in every argument tried but
  the few listed at the end, and the `$` forms.
- **Number functions:** `Abs Int Fix Sgn Sqr Sin Exp Log Round CDec CDate CVDate QBColor RGB Pmt Partition`.
- **Dates:** `Year Month Day Hour Minute Second Weekday DateValue TimeValue DateAdd DateDiff DatePart DateSerial TimeSerial MonthName
  WeekdayName`.
- **`Format`,** with a mask or without, `FormatNumber`, `FormatCurrency`, `FormatPercent` and `FormatDateTime`.
- **Choosing:** the condition of `IIf`, `Switch` and `If`, the index of `Choose`, `Do While`, `Do Until`, `On v GoTo`, and `Select Case v`
  or `Case v` when there's a value of any other kind to compare with. `Select Case v` with only a `Case Else` runs it.
- **Loops and subscripts:** `For i = v To 2`, `To v`, `Step v`, `For Each x In v`, `a(v)`, `ReDim a(v)`, `UBound(v)`, `UBound(a, v)`, `v(1)`,
  `Erase v`.
- **Storing it** in an Integer, Long, Byte, Double, Currency, Date, Boolean, String or `String * 3` variable. An array's element, a Type's
  field and a function's own name were tried as an Integer and a String; a ByVal parameter is below. `Mid(s, 1) = v`, `LSet s = v` and `RSet s = v` too.
- **Files:** `Open v`, `Open … As v`, `Close v`, `Print #v`, `Tab(v)`, `Spc(v)`, `Width #1, v`, `Seek #1, v`, `Put #1, v, 5`, `Kill MkDir RmDir ChDir ChDrive
  Name FileCopy SetAttr GetAttr FileDateTime FileLen Seek LOF FileAttr`.
- **The rest:** `Err.Raise v`, `Error v`, `Err.Description = v`, `Environ(v)`, `CreateObject(v)`, `AppActivate v`, `Date = v`, `Time = v`, a value given to
  `SaveSetting`, and a section given to `GetSetting`.
- **A form's and a control's properties:** `Caption`, `Text`, `Left`, `Enabled`, `Tag` and a TextBox's default, early-bound or through an
  `Object`; and the first argument of `AddItem` and `Move`.

### What takes it

| Row | Result |
|---|---|
| `x = v`, `a(1) = v` with `a` a Variant array, `u.V = v` with `V As Variant`, `c.Add v`, `(v)`, a Variant function's own name | It's still the argument left out: `TypeName` "Error", and `IsMissing` True of the copy |
| `CVar(v)`, `CVErr(v)`, `IIf(True, v, 1)`, `Choose(1, v)`, `Switch(True, v)`, `Array(v)(0)` | an Error value |
| `IsError(v)`; `VarType(v)`; `TypeName(v)` | True; 10; "Error" |
| `IsEmpty IsNull IsNumeric IsDate IsObject IsArray` | False |
| `CBool(v)` | True |
| `TypeOf v Is Form1` | False |
| `v.Foo`, `v!a`, `With v: r = .Foo`, `v Is Nothing`, `Set o = v`, `Load v`, `Unload v`, a ByVal `As Object` or `As Collection` parameter | error 424 |
| `Put #1, , v` in a Binary file | six bytes |
| `Form1.Print v` | no error |

### Handing it on to a procedure

It arrives as an argument left out, **whatever the parameter says about being optional:**

| The parameter | What it holds |
|---|---|
| `a`, required | the argument left out: `IsMissing(a)` is True |
| `Optional a` | the same |
| `Optional a = 5`, or `Optional a As Variant = "d"` | **the same, and not the default** |
| `ParamArray p()` | the same, as its element |
| `ByVal a As String`, `As Integer`, `As Double`, `As Date` or `As Boolean` | error 13 |
| `Optional ByVal a As String = "def"`, `As Integer = 7`, `As Boolean = True`, and a String, Long or Date with no default | **error 13, and not the default** |
| `Optional ByVal a As Object` | error 424 |

A Property Let takes it as a parameter does. So does a class's method, early-bound, through an `Object` or by `CallByName`. Handed on
through two procedures it's still missing. A ByRef parameter given a value inside the procedure gives it to `v` too, and then `v` isn't
missing.

The defaults were the surprise. A default is for a call that writes nothing there, and `F v` writes something.

### Handing it on to a built-in function

Some take it as if nothing were written there, and more raise 13. Which is which looks like whether VB's own library declares the argument
as a Variant or with a type. That's reasoned, not checked.

**As if it weren't written:**

- `Format(5, v)`, `Mid("abc", 2, v)` and `MidB`, and their `$` forms; `Split("a b", v)`; `Join(a, v)`
- `Rnd(v)`, `Randomize v`
- `Pmt FV PV NPer IPmt PPmt` in the future value and the type; `Rate` in those and the guess; `DDB` in the factor
- `Error(v)`, `CurDir(v)`, `FreeFile(v)`, `LoadPicture(v)`, `GetSetting("a", "s", "k", v)`, `SendKeys "", v`
- `Dir(v)`, which is error 5. `Dir` alone wasn't run beside it
- `DeleteSetting "a", v`, error 5, as `DeleteSetting "a"` is, with nothing saved there
- `Err.Raise 5, v` and `Err.Raise 5, , v`, which raise 5
- `c.Add 1, v`, `c.Add 2, , v`, `c.Add 3, , , v`
- `List1.AddItem "a", v`; `Text1.Move 10, v` and on; `ZOrder v`; `Text1.Drag v`; `Form1.ScaleX(100, 1, v)`; `Clipboard.SetText "a", v`; `Clipboard.GetText(v)`

Named, as in `Format(expression:=5, format:=v)`, it's the same as by position.

**Error 13:**

- `Format(1, "ww", v)` and `Format(1, "ww", 1, v)`; `FormatNumber`, `FormatCurrency`, `FormatPercent` and `FormatDateTime` in every optional argument tried
- `Split` in its third and fourth, `Replace` in its fourth to sixth, `Filter` in its third and fourth
- `InStr` and `InStrB` in the start and the compare, `InStrRev` in both, `StrComp` and `StrConv` in the third
- `Left("abc", v)`, `Round(1.5, v)`, `UBound(a, v)`, `LBound(a, v)`, `Partition(5, 0, 9, v)`
- `Weekday DateDiff DatePart MonthName WeekdayName` in each optional argument tried
- `Dir("nothing.xyz", v)`, `Shell("…", v)`, `CreateObject("…", v)`, `Clipboard.GetFormat(v)`
- `PSet (1, 1), v`, `Line (1, 1)-(2, 2), v`, and `Circle (1, 1), 5, v` and the argument after it

**Other errors.** `Form1.ScaleX(100, v, 3)` and `Form1.Scale (v, 1)-(2, 2)` are 448. `c.Remove v`, `c.Item(v)` and `c(v)` are 5. In each of these
`CVErr(5)` is 13. `Err.Raise 5, CVErr(5)` raises -2147352571.

A common dialog wasn't tried, since it'd wait for someone. A MsgBox and an InputBox are below.

**HexIDE,** run on main at 7877d6ab3, a row at a time: `&`, `Like` and most of the text functions read it as empty text, a String variable
takes it as "" and a number as 0, and handing it on to a required parameter ends the program with "Argument not optional" (#7995).

### A MsgBox, an InputBox, a ParamArray, and a second one (2026-12-26, `/make`, native and p-code, SP6)

**The probe.** Each box was read from the outside by a timer and closed: its title, its buttons and what it said. 58 rows, and 38 without a box. `v`
and `w` are two arguments left out.

| | left out | `CVErr(5)` | `Null` | `Empty` |
|---|---|---|---|---|
| `MsgBox v` | **13, and no box** | 13 | 94 | an empty box |
| `MsgBox "a", v` | 13 | 13 | 94 | OK alone |
| `MsgBox "a", , v` | **as if not written:** the program's name | 13 | 94 | an empty title |
| a MsgBox's or an InputBox's help file or context, with the other one given | 5 | 13 | 94 | a box |
| `InputBox(v)` | 13 | 13 | 94 | an empty box |
| `InputBox("a", v)`, `InputBox("a", , v)` | as if not written | 13 | 94 | an empty title; an empty text |
| `xpos` and `ypos`, one or both | as if not written: the usual place, even if only one is left out | 13 | 94 | 0 |

- **`MsgBox CVErr(5)` is 13 however it's written:** as a statement, with `Call`, as a function, `VBA.MsgBox`, in brackets, `Prompt:=`, and from a variable,
  an array's element or a function's result. `MsgBox CStr(CVErr(5))` shows "Error 5".
- **A blank in a ParamArray is the same as an Optional left out.** With `Show 1, , 3` and `Sub Show(ParamArray p())`, `IsMissing(p(1))` is True,
  `p(1) & ""` 13, `VarType(p(1))` 10 and `CStr(p(1))` "Error 448".
- **`v = w` is True,** `v < w` False, and `v < CVErr(5)` True: one left out is below any other error. `v = CVErr(448)` and `v = CVErr(5)` are False. `v + w`
  and `v & w` are 13.
- **`Select Case v`** takes `Case w` and `Case Is < CVErr(5)`, and passes `Case CVErr(448)` by. `Case 5`, `Case ""` and `Case Null` are 13.
- **`RaiseEvent E(v)`** gives a handler's Variant parameter one that's still left out. With `ByVal x As Long` or `As String` the RaiseEvent itself is 13,
  and the handler doesn't run. `CVErr(5)` does the same, but `IsMissing` is False.

### Settings, a PropertyBag, a form's Move, and controls of other libraries (2026-12-26, `/make`, native and p-code, SP6)

**The probe.** 452 rows in six programs, each statement with the argument left out, `CVErr(5)`, Null and Empty. Native code and p-code agree in all of them.

**`DeleteSetting` takes a section and a key that were left out as not written, and so `DeleteSetting "app", v` deletes every section.** Measured with three
settings saved:

| | left out | `CVErr(5)` | Null | Empty |
|---|---|---|---|---|
| `DeleteSetting "app", v` | **all gone** | 13 | 94 | 5 |
| `DeleteSetting "app", "s1", v` | the section `s1` gone | 13 | 94 | 5 |
| `DeleteSetting "app", v, "k1"` | 5, nothing deleted | 13 | 94 | 5 |
| `DeleteSetting v`, `SaveSetting "app", "s1", "k1", v`, `GetAllSettings("app", v)` | 13 | 13 | 94 | 5, saves "", 5 |

**A PropertyBag stores it, and it's still missing when it's read back.** `WriteProperty "a", v` writes the code 80020004, where `CVErr(5)` is 800A0005:
`IsMissing(ReadProperty("a"))` is True, it equals `v`, and it doesn't equal `CVErr(448)`. As a default it's as if not written, so `ReadProperty("none", v)`
is 327. As the name it's 13.

**A form's `Move` and an intrinsic control's** take those at the end as not written: `Form1.Move 600, v, v, v` moves the left edge alone. Before one that is
written it's 448, `Form1.Move 600, v, 2400`, and as the first 13. `CVErr(5)` is 13 anywhere, and so is Null but as the first, where it's 94 for a form.
**Of a UserControl on a form, `Move 0, v` and `ZOrder v` are 13.**

**Every property tried of eight controls is 13 for both:** `Enabled`, `ShowTips`, `Style`, `SimpleText`, `Value`, `Min`, `Rows`, `Sorted` and others of a
StatusBar and its panels, ProgressBar, Slider, Toolbar, ListView, TreeView, MSFlexGrid and TabStrip, 33 in all. Null is 94. It's so for a UserControl's
`Enabled`, `TabStop`, `Default`, `Cancel` and `Visible` as well, and for `Printer.Font.Bold`, where Null is 13. For a property that is read-only while the
program runs, the 13 comes before the 383.

**Of their methods:** `Panels.Add`, `ListItems.Add` and `Nodes.Add` take an index, a key or a text that was left out as not written, where `CVErr(5)` is
mostly 91. `MSFlexGrid1.AddItem "x", v` is 380 for both. `Controls.Add("VB.Label", "L1", v)` is 13.

**A parameter of an object type is Nothing,** whichever library the type is from: `MSFlexGrid`, `Slider`, `ADODB.Recordset`, `Scripting.Dictionary`,
`FileSystemObject`. One declared as an Enum of such a library is a Long 0. HexIDE doesn't read these libraries, and goes by the name: one that ends in `Enum` or `Constants`
is a Long 0, and Nothing for `Is` as well, in case it's a class after all. Any other is Nothing for `Is` and `Set`, stands for Empty where a value is wanted, and takes one.

**Others:** `LoadPicture("", v)` and `LoadPicture("", 0, v)` as not written, and 13 for `CVErr(5)`; `Form1.Show v` and `Form1.Show 0, v` the same;
`IRR(a(), v)` as not written; `MIRR(a(), v, 0.1)`, `On v GoTo 10, 20` and `On v GoSub 10, 20` 13. `On CVErr(1) GoTo` is 13 too, and doesn't go to the first.

### In the Locals window (2026-12-26, VB6 SP6's IDE, on an en-GB Windows)

**The probe.** Stopped at a `Stop` in `Sub Greet(Optional name, Optional ByVal n2 As Variant, Optional s As String, Optional c As Collection)`, called as
`Greet`.

| Local | Value | Type |
|---|---|---|
| `name` and `n2`, both left out | **`Missing`** | `Variant/Error` |
| `e = CVErr(5)` | `Error 5` | `Variant/Error` |
| `m = CVErr(2007)` | `Error 2007` | `Variant/Error` |
| `s`, a String left out | `""` | `String` |
| `c`, a Collection left out | `Nothing` | `Collection` |
| `z = Null` | `Null` | `Variant/Null` |
| `o As Object`, never set | `Nothing` | `Object` |
| `d = #1/2/2005#` | `#02/01/2005#` | `Variant/Date` |

- **The Immediate window differs from it:** `?name` prints `Error 448`, and `?e` `Error 5`.
- **Not looked at:** the Watch window, the tip over a name, and an Error value inside an array or a Type.

### The drawing methods and `ScaleX` (2026-12-26, `/make`, native and p-code, SP6)

**The probe.** 38 rows on a form with a PictureBox, `P1`, and 17 more, most of them through a variable declared `As Object`. `v` is an argument left
out. What was printed was measured by `CurrentX` against `TextWidth("Error 448")`.

| | left out | `CVErr(5)` | through an Object, left out |
|---|---|---|---|
| `PSet`, `Line`, `Circle`: a coordinate, the colour, the start, the end or the aspect | 13 | 13 | not asked |
| `Point(1, v)`, `TextWidth(v)` | 13 | 13 | 13 for `Point` |
| `PaintPicture p, v, 0` and `p, 0, v` | 13 | 13 | 13 |
| `PaintPicture p, 0, 0, v`, and each of the six after it | **as if not written** | 13 | 13 |
| `PaintPicture v, 0, 0` | 424 | 424 | 13 |
| `Print v` | prints `Error 448` | prints `Error 5` | not asked |
| `Print Tab(v)`, `Print Spc(v)` | 13 | 13 | not asked |
| `ScaleX(1, v)`, `ScaleX(1, 1, v)` | as if not written | 13 | not asked |
| `ScaleX(1, v, 3)` | 448 | 13 | 13 |
| `ScaleX(1, , v)` | as if not written | 448 | 448 |
| `CurrentY`, `ScaleMode`, `ScaleWidth`, `DrawWidth`, `FillStyle`, `ForeColor` or `AutoRedraw` `= v` | 13 | 13 | not asked |
| `Set Picture = v` | 424 | 424 | not asked |

- **A blank isn't the same as one left out here.** `o.PaintPicture p, , 0` draws at 0, and `o.PaintPicture , 0, 0` is 91. Early-bound, VB6 refuses the
  blank before it runs: "Argument not optional".
- **`PaintPicture p, v, Null` is 94,** so the Y is looked at before the X.

**HexIDE** doesn't tell the two ways of calling `PaintPicture` apart: a picture left out is 13 in both, and a size left out counts as not written in
both.
