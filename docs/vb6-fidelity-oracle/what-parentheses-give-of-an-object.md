## What parentheses give of an object (2026-12-24, #8155)

**The question.** `P (Text1)` gives `P` the text, because parentheses read the default member
([the ByRef page](a-control-given-to-a-byref-parameter.md)). But `P (Controls("Text1"))` gives it the TextBox. What decides, and does
it hold where the parentheses aren't an argument's?

**The probe.** VB6 SP6, `/make`, 210 programs, each a project of its own, built as native code and as p-code. `U(a)` printed what its
parameter was. Form1 has `Text1`, which holds "still", and `Text2(0)`, which holds "two". `K` is a class with no default member, and `KD`
one whose default member is "dflt". The two builds agreed on every row here, except where the table says so.

**The rule.** Parentheses read the default member of the object inside, with one exception: what a call hands back in a **Variant** goes on
as it is.

| Inside the parentheses | `U (x)` |
|---|---|
| a control by its name: `Text1`, `Me.Text1`, `Me!Text1`, `Text2(0)`, `Form2.Text1`, `.Text1` in `With Me` | its value |
| a variable: a local, a `Static`, an undeclared one, a parameter, a module's; `As TextBox`, `As Control`, `As Object` or a Variant | its value |
| an array's element, a `ParamArray`'s, a Type's field, whatever its type | its value |
| a function or a property `As TextBox` or `As Object`; a form's `Public PO As Object`, read as `Me.PO` | its value |
| `x(1)(1)`: an array in a Variant array, and a Collection in a Collection | its value |
| a function or a property that returns a Variant | **the object** |
| any member read late-bound: `o.Text1`, `o.GetK()`, whatever type it returns | **the object** |
| a Collection's item: `c(1)`, `c.Item(1)`, `c!k`, `c(1).Item(1)` | **the object** |
| `Controls("Text1")`, `Me.Controls("Text1")`, `Forms(0)` | **the object** |
| a form's or a class's public Variant, read through the object: `Me.PV`, `h.V`. By its own name, `PV`, it's a variable | **the object** |
| `IIf(…)`, `Choose(…)`, `CVar(Text1)`, `CallByName(…)` | **the object** |

`((x))` is the same as `(x)`. With `K` in place of the control, "its value" is error 438, and with `Nothing` it's 91. A call that hands back
`Nothing` in a Variant gives `Nothing`.

**Each control's value** is its default member, with its type:

| | |
|---|---|
| `Label1`, `Frame1` | the caption, a String |
| `Text1`, `Combo1`, `List1` | the text, a String |
| `Command1`, `Option1` | `Value`, a Boolean |
| `Check1`, `HScroll1` | `Value`, an Integer |
| `Timer1` | `Enabled`, a Boolean |
| `Line1` | `Visible`, a Boolean |
| `Shape1` | `Shape`, an Integer |
| `Picture1`, `Image1` | the picture's handle, a Long. 0 with no picture |
| `Drive1`, `Dir1`, `File1` | `Drive`, `Path` and `FileName`, Strings |
| `Text1.Font` | the font's name, a String |
| `Err` | its number, a Long |
| `Screen`, `App`, `Clipboard` | 438 |
| `Controls`, `Forms` | 450 |

**A form's value is its `Controls`.** `(Me)`, `(Form1)`, `(f)` with `f` a `Form` or a `Form1`, and `(Text1.Parent)` give an object whose `TypeName` is
"Object": it `Is Controls`, and `a.Count` and `a("Text1")` work on it. `S (Me)`, with a String parameter, is 450, and so is `(f)` when `f`
is `As Object` or a Variant, and `(Text1.Container)`.

**It isn't about arguments.** The same is read wherever parentheses are:

| | |
|---|---|
| `TypeName((Text1))`, `VarType((Text1))`, `IsObject((Text1))` | "String", 8, False |
| `TypeName((k))` with `k` a `K`; `CStr((k))`; `v = (k)` | 438 |
| `TypeName((c(1)))`, `c` a Collection | "TextBox" |
| `v = Array((Text1))`, `c.Add (Text1)`, `v = IIf(True, (Text1), 0)` | the text |
| `v = Array((k))`, `c.Add (k)` | an error, and nothing is added. `Array` gives 13 and not 438 |
| `c.Add (c(1))` | the control |

**`Set`, `Is` and `With` take a Variant's object.** With `w` a Variant that holds `Text1`, `Set v = (w)` sets the control, `(w) Is Text1` is True and
`With (w)` works on it, though `U (w)` gives the text. A variable `As Object` doesn't have that: `Set v = (o)` and `With (o)` are 424.

**What doesn't compile:** `Set v = (Text1)`, "Object required"; `(Text1) Is Text1` and `(t) Is Nothing`, "Type mismatch"; `O (Text1)` with a parameter
`As Object`, "Type mismatch", where a variable `As Object` or a Variant is 424 as it runs; `With (Text1)`; `For Each x In (c)` and
`TypeOf (w) Is TextBox`, "Syntax error".

**The two builds differ** in one row: `O (GetK())` and `O (c(1))`, a Variant's object given to a parameter `As Object`, work as p-code, and are 424 as
native code. *(Corrected on 2026-12-25: that holds for an object with a default member. Without one it's 438 in both, in the two sittings below.)*

**In HexIDE** each does what VB6 does as p-code, except as the section below says, and that:
- a line that VB6 won't compile raises an error as it runs, or runs;
- `With (w)` isn't read;
- a control whose default member HexIDE doesn't have is refused by name.

**Not measured:** a UserControl in parentheses, which is given as it is, and the controls of `MSCOMCTL.OCX` and the other libraries.

## The parameter decides too: a Variant's object goes to a ByVal one (2026-12-25, #8885)

**The question.** The table above was measured with `U(a)`, a ByRef parameter. `For Each v In shapes: Draw (v): Next` is a common line, and it raised
438 in HexIDE. Is it 438 in VB6 for a ByVal parameter?

**The probe.** VB6 SP6, `/make`, native code and p-code: 1,700 small Subs, each with an `Err` of its own. `v` is a Variant that holds a `New Pe`. `Pe` has no
default member, and `De` has one that's 5.

**No.** What decides is what `x` is, and how the parameter is declared:

| `x` in `Foo (x)` | ByVal, of any type | ByRef, untyped or `As Variant` | ByRef `As Object` or as a class |
|---|---|---|---|
| a Variant variable, a `For Each` one over a Collection or an array, an array's element, a Type's field | **the object** | its value: 438 with `Pe`, 5 with `De` | 438 with `Pe`, 424 with `De` |
| a Variant from a call: `GetV()`, `c(1)`, `c.Item(1)` | the object | the object | 438 with `Pe`; the object with `De` (native code: 424) |
| declared `As Object` or as a class, a variable or a result | its value: 438, 5 | its value: 438, 5 | 438, 424 |

- (discriminating: `Foo (v)` gives the object to `ByVal x As Variant` and raises 438 for `x As Variant`; rules out that the kind of `x` decides alone)
- `Call Foo((x))`, a second argument after it and an `Optional` parameter are the same. So is a class's method, early or late bound.
- `Nothing` is as `Pe`, with 91 in place of 438, and a Collection with 450.
- Without parentheses every form gives the object.

**Where there's no parameter to ask:** `Set w = (v)` and `(v) Is Nothing` take the object of a Variant variable; `TypeName((v))` takes its value. `c.Add (v)`
takes its value too; where there's none, it raises an error and nothing is added, with `Nothing` as well. For a variable `As Object`, `Set w = (o)` is 438 with `Pe` and 13 with `De`,
and `(o) Is Nothing` 438 and 424.

**In HexIDE** `ParenthesesRowsTests` runs all 1,700 rows.

## An object in parentheses in nine more places: a Variant's goes on wherever it's taken by value (2026-12-25, #8155)

**The question.** Does the rule above hold where the call is late-bound, and for a named argument, a `ParamArray`, a Property's index, `RaiseEvent`,
`CallByName` and the library's own functions?

**The probe.** VB6 SP6, `/make`, native code and p-code: 844 rows, with the same `Pe` and `De`, `Nothing` and a Collection. `v` is a Variant variable, `GV()`
a Function that returns a Variant, and `o` a variable `As Object`. `h` is a class's variable, and `l` the same object `As Object`.

**One rule covers them.**

- **Taken by value, a Variant hands its object on, variable or call.** That's a ByVal parameter, early or late bound; **every late-bound call, a ByRef
  parameter included**; `F ByVal (v)`; `Set w = (v)`; the right-hand side of a Property Let; and `RaiseEvent` to a ByVal parameter.
- **Where VB6 passes a reference to a Variant, only a call's Variant hands it on, and a variable gives its value.** That's an early-bound ByRef Variant
  parameter, also as `F x:=(v)`, `Module1.F (v)`, `Me.F (v)` and in a `RaiseEvent`; a `ParamArray`; `CallByName`'s arguments, whatever the method's
  parameter; and `IIf`, `Array`, `IsObject` and `VarType`.
- **What's declared `As Object` or as a class always gives its value.** `((x))` and `(((x)))` are `(x)`.

| `Pe`; `De` | `v` | `GV()` | `o` |
|---|---|---|---|
| `l.TakeR (x)`, late, ByRef Variant | the object | the object | 438; 5 |
| `l.TakeO (x)`, late, ByRef `As Object` | the object | the object | 438; 13 |
| `h.TakeO (x)`, `FO x:=(x)`, a `RaiseEvent`, early and ByRef `As Object` | 438; 424 | 438; the object (native code: 424) | 438; 424 |
| `PA (x)`, `PN 1, (x)`, a `ParamArray` | 438; 5 | the object | 438; 5 |
| `PN (x), (x)`, `PN(ByVal n, ParamArray p())` | 438; the object, then 5 | the object twice | 438; 5 twice |
| `r = h.P((x))`, `r = h((x))`, `h((x)) = 1`, the index ByVal | the object | the object | 438; 5 |
| `r = h.R((x))`, `h.R((x)) = 1`, the index ByRef, early | 438; 5 | the object | 438; 5 |
| `h.P(1) = (x)` | the object | the object | 438; 5 |
| `CallByName h, "TakeS"` or `"TakeR"`, `VbMethod, (x)` | 438; 5 | the object | 438; 5 |
| `CallByName h, "TakeO", VbMethod, (x)` | 438; 13 | the object | 438; 13 |
| `F ByVal (x)`, a ByVal parameter | the object | the object | 438; 5 |
| `r = Array((x))` | 13; 5 | the object | 13; 5 |
| `IIf(True, (x), 1)`, `IsObject((x))`, `VarType((x))` | 438; of 5 | of the object | 438; of 5 |
| `r = (x)`, `a(1) = (x)`, `(x) = 5` | 438; 5 | 438; 5 | 438; 5 |
| `(x) & "s"` | 438; "5s" | 438; "5s" | 438; "5s" |

- (discriminating: `l.TakeR (v)` gives the object and `h.TakeR (v)` 438, the same Sub of the same object; rules out that the parameter decides alone)
- `Nothing` is 91 in place of 438, and a Collection 450. `Array((x))` is 13 for all three. In `(x) & "s"`, a Variant's Nothing is 13 and its Collection 438.
- `VarType((x))` is 2 for a call's `De`: `VarType` reads the default member itself.
- `F ByVal (x)` with a ByRef Variant parameter doesn't compile: "Type mismatch".

**In HexIDE** `ParenthesesRowsTests` runs all 844.

## A Function's own name in parentheses, and a late-bound ParamArray (2026-12-25, #8155)

**The question.** Is a Function's own name, read inside it, a variable or a call? And which rule does a `ParamArray` follow in a late-bound call?

**The probe.** VB6 SP6, `/make`, native code and p-code alike: 92 rows. `Own` is declared `As Object` and `OwnV` `As Variant`, each `Set` to the object
and then read inside itself. `l` is an object `As Object` with `PA(ParamArray p())`. The objects are those above.

| `Pe`; `De` | `Own`, `As Object` | `OwnV`, `As Variant` |
|---|---|---|
| `Fv (x)`, ByVal Variant | 438; 5 | the object |
| `Fr (x)`, ByRef Variant | 438; 5 | 438; 5 |
| `Fo (x)`, ByRef `As Object` | 438; 424 | 438; 424 |
| `TypeName((x))` | 438; of 5 | 438; of 5 |
| `Fv x`, `Fo x`, without parentheses | the object | the object (`Fo` not asked) |

- **The own name is a variable of the Function's type,** not a call of it (discriminating: `Fr (OwnV)` is 438, and `Fr (GV())` hands the object on; rules out
  that it counts as a call).
- **A late-bound `ParamArray` follows the late-bound rule, not the `ParamArray`'s:** `l.PA (x)` and `l.PA 1, (x)` give the object for `v` and for `GV()`, and
  438; 5 for `o` and `GO()` (discriminating: the early `PA (v)` above is 438; rules out that a `ParamArray` always takes a reference).
- `Nothing` is 91 in place of 438, and a Collection 450.

**In HexIDE** `ObjectInParenthesesTests` runs these.

## A Variant's object in an operator, and given to a property, with and without parentheses (2026-12-26, #8155, SP6)

**The question.** In `(x) & "s"`, a Variant's Nothing was 13 and its Collection 438, where everything else gives 91 and 450. Is that the parentheses, `&`, or the
Variant? And does a property's `Let` get the object of `(x)`?

**The probes.** VB6 SP6 `/make`, native code and p-code, which agree on every row. First 984 rows: seven kinds of holder and four objects (a class without a default
member, one whose default is 5, Nothing, a Collection) in fifteen assignments and eleven operators, and six values given to parameters declared as objects. Then
1,950 rows: thirteen holders and three objects in every operator on both sides, and in 20 statements, functions and comparisons.

**It's the operator and the Variant, not the parentheses.** `+ - * / \ Mod ^ &`, `And Or Xor Eqv Imp`, a minus sign, `Not` and `Abs`, on either side:

| What stands there holds | in a Variant | in something declared `As Object` |
|---|---|---|
| a class without a default member | 438 | 438 |
| Nothing | **13** | 91 |
| a Collection | **438** | 450 |

- **A Variant is one wherever it stands:** a variable, a parameter ByRef or ByVal, an element, a field of a Type or a class, a Property Get, an item of a Collection
  and what a Function returns. `(v)` is the same as `v`, and `(o)` as `o`.
- **Everywhere else it's 91 and 450 for both:** `=`, `<>`, `<`, `Like`, `If`, `Select Case` and a `Case`, a `For` bound, a subscript, a Let into a Variant, a String or
  an Integer, `CStr`, `CLng`, `Len` and `Left`.
- **`X + Null` raises nothing for a Variant,** whichever of the three it holds. `X & Null` is 438, 13 and 438.

**A property's `Let` gets the object,** `x.P = v` as well as `x.P = (v)`:

| `x.P = …`, `x.P(1) = …` | `v`, `(v)`, `F()`, `(F())` of a Variant; `o`, `FO()` declared `As Object` | `(o)`, `(FO())` |
|---|---|---|
| the parameter is a Variant, ByVal or ByRef | the object, Nothing or the Collection itself | 438; 5; 91; 450 |
| `As Object` | the same | 438; 424, late-bound 13; 91; 450 |
| `As Long`, early-bound | 438; 5; 91; 450 | the same |
| `As Long`, through an object variable | 13; 5; 13; 13 | 438; 5; 91; 450 |

- **It's the same** through an object variable and for a standard module's property, by its name or as `Module1.P`.
- **`CallByName x, "P", VbLet, (v)`** gives the value of `v` too, as the other arguments of `CallByName` do.
- **Not measured:** a form or a control in a Variant in an operator, and `Null` with the other operators.

## A default member that needs an index, and a parameter declared as a class (2026-12-26, #174, #8155, SP6)

**The question.** What does VB6 raise for an object whose default member can't be read without an index, such as `Property Get Item(k)`? And what does a parameter
`As Collection` or `As` a class get of an object in parentheses?

**The probe.** VB6 SP6 `/make`, native code and p-code, 808 rows. Five classes (a Property Get and a Function that need an index, a Property Get whose index is
Optional, a Sub, and a property with only a Let) held in eight ways (`v`, `F()`, `o`, `FO()`, each with and without parentheses), in 13 places. Then a class, one with a
default member, a Collection and Nothing, each in parentheses, given to parameters `As Collection`, `As` a class and `As Object`, ByRef and ByVal, of a module's Sub and
of a class's, early and late bound.

**Where a value is wanted,** `r = x`, `x & "s"`, `x + 1`, `x = 7`, `CStr(x)`, `Len(x)` and `If x`:

| The default member | |
|---|---|
| a Property Get that needs an index | **449**, however it's held, with parentheses or without |
| a Function that needs one | **449**, but **450** in `&` and `+` for one held in a Variant |
| a property with only a Let | **450** |
| a Property Get whose index is Optional | its value |
| a Sub | no error: Empty, `"s"` and 1. In `&` and `+` 450 for one held in a Variant |

- **In parentheses** the same number comes from `TypeName((x))`, `Array((x))`, `c.Add (x)`, which adds nothing, and `P (x)` with a ByRef Variant, but not where a call's Variant hands its object on.

**Given in parentheses to a parameter declared as an object,** p-code:

| | `(v)`, `(F())` of a Variant | `(o)`, `(FO())` declared `As Object` |
|---|---|---|
| ByVal early bound, and ByVal or ByRef late bound | the object; of another class, 13; Nothing as Nothing | its value: 438, 91, 450; a number is 424, and 13 late bound |
| ByRef, early bound or a module's Sub | its value, as in the next column. **Only an object with a default member goes on from a call,** and is 13 in a parameter of another class | the same |

- **A Collection from a call is 450 for `ByRef x As Collection`** (discriminating: for `ByVal x As Collection` it goes through; rules out that the type alone decides).
- **Native code differs in one row:** an object with a default member from a call, given to a ByRef parameter of another class, is 424 there and 13 in p-code.
