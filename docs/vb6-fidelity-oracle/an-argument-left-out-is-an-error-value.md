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

A MsgBox, an InputBox and a common dialog weren't tried, since they'd wait for someone.

**HexIDE,** run on main at 7877d6ab3, a row at a time: `&`, `Like` and most of the text functions read it as empty text, a String variable
takes it as "" and a number as 0, and handing it on to a required parameter ends the program with "Argument not optional" (#7995).
