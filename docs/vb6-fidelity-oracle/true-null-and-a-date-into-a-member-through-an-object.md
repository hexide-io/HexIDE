# True, Null and a date stored in a member through an object (2026-12-23, `/make`, SP6)

One value stored in one member, through a variable whose class VB6 knows and through one it doesn't. Issues
[#8211](https://github.com/hexide-io/HexIDE/issues/8211) and [#8000](https://github.com/hexide-io/HexIDE/issues/8000).

**How it was measured:** 191 projects, each running one statement once for every value of a list, under `On Error Resume Next`.
Each was built as native code and as p-code, and the two gave the same answers. Windows 10, en-GB. Every value came from a
`Variant`, but where a row says otherwise. 97 projects took 16 values: True, False, 5, 1.5, 1E+20, a date, Empty, Null, `"abc"`, `"True"`, `"7"`, a Currency, a Byte,
an Error, a Decimal and a Single. Of the rest, 34 took 11 values, or 25 for a date, 40 took six,
and 20 set one ComboBox or ListBox to Null.

**Early** below is a variable of the class's own type, `As ListBox` for a control, or the form's own name, `Form1.List1`. **Late** is
`As Object`, `As Control`, a `Variant`, `CallByName`, or `With` on one of them. A control reached through `f As Form` is late too,
by `f.List1`, `f!List1` and `f.Controls("List1")` alike.

## Null is 13 late, and 94 early

| Stored in | Early | Late |
|---|---|---|
| a class's `Public` variable: String, Integer, Long, Double, Single, Currency, Date, Boolean, Byte | 94 | **13** |
| a class's `Property Let`, its value or its index | 94 | **13** |
| a class's method, `ByVal` or `Optional ByVal`, by position or by name | 94 | **13** |
| a class's default member, `o = Null` | 94 | **13** |
| a form's own procedure, `Property Let`, `Caption` or `Tag` | 94 | **13** |
| a control's property, its default included; `AddItem`, `List(i)`, `ItemData(i)`, `Selected(i)` | 94 | **13** |
| a ComboBox's `Text`, at Style 0, 1 and 2 | 94 | **13** |
| `Move`, as Left, a control's and a form's | 94 | **13** |
| `Move`, as Top, Width or Height | **13** | **13** |
| a UserControl's `Public` variable | 94 | **13** |
| a class's `Public W As Variant` | stored | stored |

- **The member keeps its value** each time, and a procedure doesn't run.
- **The form's own members through `f As Form` are early,** though its controls are late: `f.Caption = Null` is 94, and
  `f.Text1.Text = Null` is 13. (discriminating: the same variable, both ways)
- **A class's own calls are early, even while an object is what called it.** `o.OwnM x` runs `M x` inside, which is 94, and so are
  `Me.M x`, `S = x` and `Me.S = x`. `Set o = Me: o.M x` inside is 13. (discriminating: the same class, method and value)
- **`Move`'s first argument is a number to VB6, and the rest are Variants,** which would explain the 13 for those by name.

## True is "-1" in a control's String, and "True" in a class's

| `x = True`, stored in | Early | Late |
|---|---|---|
| a control's String property: `Text`, `Caption`, `ToolTipText`, `DataField`, `SelText`, its default | `"True"` | **`"-1"`** |
| a ListBox's `AddItem x` and `List(i) = x` | `"True"` | **`"-1"`** |
| a ComboBox's `Text` | `"True"` | **`"-1"`** |
| a ComboBox's `AddItem x` and `List(i) = x` | `"True"` | **`"-1"`** |
| the form's own `Caption` and `Tag` | `"True"` | **`"-1"`** |
| `TextWidth(x)`, on the form | the width of `True` | **the width of `-1`** |
| a class's String: a variable, a `Property Let`, an argument, its default member | `"True"` | `"True"` |
| a form's own procedure, and a UserControl's `Public` String | `"True"` | `"True"` |

- **False is `"0"`** in each String where True is `"-1"`.
- **The text `"True"` stays `"True"`,** and every other value gives the same text both ways.
- `PasswordChar = False` is 380 early, and `0` late, since that's one character. True is 380 both ways.

So the text depends on who takes the value. VB6's own controls and forms read a Boolean as a number. A module's String takes its word.

## A Date takes text as a date only, late

`T As Date` in a class, and a `ByVal x As Date` argument, which agree. `CallByName` is as late.

| Value | Early, and `CDate` | Late |
|---|---|---|
| `"1/2/2003"`, `"1 Feb 2003"`, `"2003-02-01"`, `"1 2 2003"`, `"1/2/2003 4:05"` | that date | the same |
| `"1/2"`, `"1,5"` | the day in this year | the same |
| `"12:30"`, `"1:30 PM"`, `"1.5"`, `"0.5"` | that time, `1.5` being 01:05 | the same |
| `"7"`, `" 7 "`, `"36000"`, `"-5"`, `"1E3"` | the day that number counts | **13** |
| `""`, `"abc"`, `"13/25/2003"`, `"1.2.2003"` | 13 | 13 |
| `1E+20`, `-1E+20`, `3000000#`, `CCur(3000000)`, `3000000`, `-700000` | 13 | **6** |
| `5`, `1.5`, `True`, a Currency, a Byte, a Decimal | the day it counts | the same |

- **The obvious guess was that `"7"` would do late what `7` does.** The number does. Its text doesn't.

## True into a Byte is 255

| Statement | VB6 |
|---|---|
| `b = x`, `ya(1) = x`, `t.Y = x`, `k.Y = x`, a `ByVal x As Byte` argument, a Byte Function's result, with `x = True` in a Variant or a Boolean | 255 |
| `b = True`, `CByte(True)`, `For b = True To True` | 255 |
| the same with `-1` | 6 |
| the same with `"True"` | 13 |

## A CommandButton's Value

| `Command1.Value =` | VB6 |
|---|---|
| anything, True and False included | no error, and it reads False after |
| Null | 94 early, 13 late |
| `"abc"`, an Error | 13 |

## Not converted at all

- **`o.M x`, with `ByRef x As String` and a Variant `x`,** is 13 for every value, a String included: a late-bound call can't
  convert an argument it was handed by reference. `o.M (x)` converts it.
- **An Error value** is 13 everywhere, but in a `Variant`.

**This corrects [an earlier row](a-comboboxs-text-at-each-style-from-code.md):** a ComboBox's `Text = Null` was recorded as 13 at every Style. That
is its answer through an object. By name it's 94.

**Not measured:** a control from an OCX; a member of a class in another project's DLL.

**HexIDE (#8211).** Follows every row but the `ByRef` one, where `o.M x` runs with the value converted, and `TextWidth`, which it hasn't
got. True into a Byte is #8238's.
