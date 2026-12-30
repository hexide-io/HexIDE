## What an object parameter or result takes (2026-12-23, #8229)

A parameter declared as an object type can be given a Variant, or an `As Object` variable, that holds something else. When does VB6 find out,
and what does it raise? One program, native code and p-code on SP6, the two alike. Each value was given to a `ByVal` parameter of each type
in a standard module, and to the same method through an `As Object` variable, and was `Set` into a Function's result of the type.

| The value | `K` | `Other` | `IShape` | `Object` | `Collection` | `Form1` | `Form` | `Control` | `TextBox` |
|---|---|---|---|---|---|---|---|---|---|
| K | taken | 13 | 13 | taken | 13 | 13 | 13 | 13 | 13 |
| Disc | 13 | 13 | taken | taken | 13 | 13 | 13 | 13 | 13 |
| IShape view | 13 | 13 | taken | taken | 13 | 13 | 13 | 13 | 13 |
| Collection | 13 | 13 | 13 | taken | taken | 13 | 13 | 13 | 13 |
| Form1 | 13 | 13 | 13 | taken | 13 | taken | taken | 13 | 13 |
| Form2 | 13 | 13 | 13 | taken | 13 | 13 | taken | 13 | 13 |
| TextBox | 13 | 13 | 13 | taken | 13 | 13 | 13 | taken | taken |
| Label | 13 | 13 | 13 | taken | 13 | 13 | 13 | taken | 13 |
| Nothing | taken | taken | taken | taken | taken | taken | taken | taken | taken |

"IShape view" is an object that implements `IShape`, got from a Function As IShape. "taken" is by all three ways.

- **An object of another class is 13,** before the procedure runs, early-bound and late-bound alike. An interface takes what implements it,
  `Form` any form, `Control` any control and `Object` any object.
- **What isn't an object, `Empty` and `Null` included, is 424,** or **13** when the call goes through an object variable. `As Object` refuses them
  too: only `As Variant` takes everything.
- **A `Set` of the wrong class into a Function's result** is 13 inside the Function, and the result keeps what it held.

**`ByRef` is no different.** `Sub S(p As Other)` given a Variant variable doesn't compile, "ByRef argument type mismatch". Given an `As Object`
variable, a variable `As K`, or `New K`, it compiles, and raises 13 as it runs. So do an `Optional` parameter and a `Property Set`. A refused call
lets go of what it was given: an object made for the argument terminates before the next statement.

**A parameter stays its type for the whole call.** `Set p = MadeK()` inside `Sub S(p As Other)` is 13, and `p` keeps what it held, whether it
was passed `ByRef` an `As Object` variable, one `As Other` or `New Other`, passed `ByVal`, or left out. The caller's variable is untouched. The
same holds `As Collection` and `As Control`.

**The program's own objects and library ones** (2026-12-24). Each was given to a `ByVal` parameter and `Set` into a result of fifteen types:
a class, an interface, a form, `Form`, `Control`, `TextBox`, `Collection`, `VBA.Collection`, `StdFont`, `stdole.IFontDisp`, `StdPicture`,
`IPictureDisp`, `ErrObject`, `IUnknown` and `Object`. `IUnknown` and `Object` take them all. The rest that do are:

| The object | Taken by |
|---|---|
| `App` | `Control` |
| `Screen` | `Control` |
| `Clipboard` | `Control` |
| `Printer` | `Control` |
| `New StdFont` | `StdFont`, `stdole.IFontDisp` |
| `Form1.Font` | `StdFont`, `stdole.IFontDisp` |
| `New StdPicture` | `StdPicture`, `IPictureDisp` |
| `Form1.Picture` | `StdPicture`, `IPictureDisp` |
| `Err` | `ErrObject` |
| `Controls` | nothing else |
| `Forms` | nothing else |
| `Collection` | `Collection`, `VBA.Collection` |
| `K` | nothing else |
| `TextBox` | `Control`, `TextBox` |
| `Form1` | `Form1`, `Form` |

Every other pair is 13, by both ways. **App, Screen, Clipboard and Printer pass as a `Control`,** though they're no
controls: the guess was 13.

## Wrong arguments through an object variable (2026-12-23, #8230)

An early-bound call with the wrong number of arguments doesn't compile. Through an `As Object` variable or a Variant, VB6 finds out as the call
runs. `h` holds a class whose members are named for what they take: `S0`, `S1`, `S2` (the second Optional) and `SP` (one and a `ParamArray`)
are Subs; `F0`, `F1`, `P0` and `P1` are Functions and Property Gets As Long; `F0V` returns an array in a Variant, `F0N` a number in one, and `F0O`
a Collection; `PS` has only a `Property Set`, `RO` only a `Get`; `Fld`, `Arr` and `Obj` are Public variables, a Long, a Variant holding an array,
and an Object holding Nothing. `Boom()` logs `boom`.

| The call | What ran, and the error |
|---|---|
| `h.S0 1` | 450 |
| `h.S0` | `in S0`; no error |
| `h.S1` | 449 |
| `h.S1 1, 2` | 450 |
| `h.S1 1` | `in S1 1`; no error |
| `h.S2` | 449 |
| `h.S2 1, 2, 3` | 450 |
| `h.S2 , 2` | 13 |
| `h.S1 a:=1` | `in S1 1`; no error |
| `h.S1 z:=1` | 448 |
| `h.S1 1, a:=2` | 450 |
| `h.S2 b:=1` | 450 |
| `h.S2 1, 2, z:=3` | 448 |
| `h.S2 1, z:=3` | 448 |
| `h.SP` | 449 |
| `h.SP 1, 2, 3` | `in SP 1 1`; no error |
| `h.SP 1, r:=2` | 446 |
| `v = h.F0(1)` | `in F0`; 451 |
| `v = h.F0V(1)` | `in F0V`; 451 |
| `v = h.F0V(1, 2)` | `in F0V`; 451 |
| `v = h.F0N(1)` | `in F0N`; 451 |
| `v = h.F0O(1)` | `in F0O`; no error |
| `v = h.F1` | 449 |
| `v = h.F1()` | 449 |
| `v = h.F1(1, 2)` | 450 |
| `v = h.F1(z:=1)` | 448 |
| `h.F1 1, 2` | 450 |
| `h.F1` | 449 |
| `h.F0 1` | 450 |
| `v = h.P0(1)` | `in P0`; 451 |
| `v = h.P1` | 449 |
| `v = h.P1(1, 2)` | 450 |
| `h.P0(1) = 2` | `in P0`; 451 |
| `h.P1 = 2` | 449 |
| `h.P1(1, 2) = 3` | 450 |
| `h.P1(1) = 3` | `in Let P1 1 3`; no error |
| `Set h.PS(1) = h` | 450 |
| `h.PS = 5` | 450 |
| `h.RO = 1` | 451 |
| `Set h.P0 = h` | 450 |
| `v = h.Fld(1)` | 451 |
| `h.Fld(1) = 2` | 451 |
| `v = h.Fld()` | no error |
| `v = h.Arr(1)` | 451 |
| `v = h.Arr(1, 2)` | 451 |
| `h.Arr(1) = 5` | 451 |
| `h.Fld 1` | 438 |
| `v = h.S0` | `in S0`; no error |
| `v = h.S1(1)` | `in S1 1`; no error |
| `h.S1 Boom(), 2` | `boom`; 450 |
| `h.S1 1, Boom()` | `boom`; 450 |
| `v = h(1)` | 438 |
| `h.Obj 1` | 438 |
| `v = h.Obj(1)` | 438 |
| `CallByName h, "S1", VbMethod` | 449 |
| `CallByName h, "S1", VbMethod, 1, 2` | 450 |
| `CallByName h, "S0", VbMethod, 1` | 450 |
| `v = CallByName(h, "P1", VbGet)` | 449 |
| `CallByName h, "P0", VbLet, 1, 2` | `in P0`; 451 |

Native and p-code agree, and so do `As Object` and a Variant. `As Form`, holding a form with the same members, differs in one row: `v = h(1)` is 9.
A UserControl placed on a form answers as the class does too, through `As Object`, a Variant, `As Control` and `Controls("Uc1")` (21 calls, 2026-12-24).

- **Too many is 450, too few 449, a name no parameter has 448.** A name given twice, or one given while a required parameter before it isn't,
  is 450, and one that names a `ParamArray` 446. A required parameter left blank is 13.
- **The arguments are evaluated first,** so `Boom()` runs.
- **An index for a member that takes none** runs the member and goes to the object it gives. One that gives no object is 451, **an array
  included**: late-bound, `h.Arr(1)` doesn't read an element. As a statement, `h.F0 1` is 450 and nothing runs.

**Named arguments through an object variable** (2026-12-24). `Boom(n)` logs `boom n` and gives n. `e` is `As` the class:

| The statement | What ran, and the error |
|---|---|
| `h.S1 z:=Boom(1)` | `boom 1`; 448 |
| `h.S1 Boom(1), a:=Boom(2)` | `boom 1`, `boom 2`; 450 |
| `h.S2 b:=Boom(1)` | `boom 1`; 450 |
| `h.S2 Boom(1), z:=Boom(2)` | `boom 1`, `boom 2`; 448 |
| `h.SP Boom(1), r:=Boom(2)` | `boom 1`, `boom 2`; 446 |
| `h.S1 Boom(1), z:=Boom(2)` | `boom 1`, `boom 2`; 448 |
| `h.S2 b:=Boom(1), a:=Boom(2)` | `boom 1`, `boom 2`, `in S2 2 False`; no error |
| `h.S1` | 449 |
| `h.S2 Boom(1), Boom(2), Boom(3)` | `boom 1`, `boom 2`, `boom 3`; 450 |
| `v = h.F0(zz:=Boom(1))` | `boom 1`; 448 |
| `v = h.P0(zz:=Boom(1))` | `boom 1`; 448 |
| `v = h.F0(Boom(1))` | `boom 1`, `in F0`; 451 |
| `h.F0 Boom(1)` | `boom 1`; 450 |
| `h.P1(i:=2) = 5` | `in Let P1 2 5`; no error |
| `h.P1(z:=2) = 5` | 448 |
| `h.P2(j:=1, i:=2) = 5` | `in Let P2 2 1 5`; no error |
| `h.P2(2, j:=1) = 5` | `in Let P2 2 1 5`; no error |
| `h.P2(i:=2) = 5` | 449 |
| `v = h.P1(i:=2)` | `in P1 2`; no error, 2 |
| `v = h.P2(j:=1, i:=2)` | no error, 21 |
| `Set h.PS(i:=2) = h` | `in Set PS 2`; no error |
| `h.P1(i:=Boom(1)) = Boom(5)` | `boom 1`, `boom 5`, `in Let P1 1 5`; no error |
| `e.P1(i:=2) = 5` | `in Let P1 2 5`; no error |
| `e.P2(j:=1, i:=2) = 5` | `in Let P2 2 1 5`; no error |
| `Set e.PS(i:=2) = h` | `in Set PS 2`; no error |
| `v = e.P2(j:=1, i:=2)` | no error, 21 |

- **Every argument is evaluated before any is refused,** in the order written, whatever parameters they name.
- **Then an unknown name is 448 and a `ParamArray`'s 446,** then too many 450 and fewer than the required ones 449. One given twice, or a
  required one not given where the count is enough, is 450.
- **A named index works on a Property Let or Set,** and the value assigned goes to the last parameter.
- **A named argument for a member that takes none is 448:** it isn't an index for the result, and the member doesn't run.

**An index for a member that holds an object,** by what it holds. `h` is `As Object`, `e` is `As` the class:

| The statement | Nothing (`V` is Empty) | a Collection of 9 and 8 | a class with no default member |
|---|---|---|---|
| `v = h.Obj(1)` | 438 | no error, 9 | 438 |
| `v = h.Col(1)` | 438 | no error, 9 | (not asked) |
| `v = h.V(1)` | 451 | no error, 9 | 438 |
| `v = h.FO(1)` | `in FO`; 438 | `in FO`; no error, 9 | `in FO`; 438 |
| `v = h.FV(1)` | `in FV`; 451 | `in FV`; no error, 9 | `in FV`; 438 |
| `v = h.PO(1)` | `in PO`; 438 | `in PO`; no error, 9 | `in PO`; 438 |
| `v = h.Obj(1, 2)` | 438 | 450 | 438 |
| `v = h.Obj(7)` | 438 | 9 | 438 |
| `h.Obj(1) = 5` | 438 | 451 | 438 |
| `h.PO(1) = 5` | `in PO`, `in PO`; 438 | `in PO`, `in PO`; 451 | `in PO`, `in PO`; 438 |
| `v = h.FO()` | `in FO`; 91 | `in FO`; 450 | `in FO`; 438 |
| `v = e.Obj(1)` | 91 | no error, 9 | 438 |
| `v = e.FO(1)` | `in FO`; 91 | `in FO`; no error, 9 | `in FO`; 438 |

A `Let` through an index runs a `Property Get` twice before it's refused. That one has a `Let` of its own, which has no room for the index.

## An object handed over ByRef to a call that ends in an error (2026-12-30, #9286, `/make`, native and p-code, SP6)

**The question.** A procedure takes an object ByRef, sets it to another one, and then ends in an error. Which one does the caller's variable hold? It came up in 480 random calls compared with VB6, of which three showed it.

**The probe:** 466 rows, VB6 SP6 (6.00.9782), native and p-code alike. A class's Subs and Functions set their parameter to something new and then ran `Err.Raise 5`, divided by 0, or did neither. They were called through a variable of the class, through an `Object` variable, in a `With` on one, and by `CallByName`. The caller had `On Error Resume Next`.

**After the error, by the parameter's type,** the variable being of the same type:

| Parameter | called early-bound | late-bound, `With`, `CallByName`, a Function's value |
|---|---|---|
| a class, `Collection` | the new object | **the old one** |
| `Object`, `Variant` | the new one | the new one |
| Integer, Long, Byte, Double, Currency, Date, Boolean, String | the new value | the new value |
| `Long()` | the new element | the new element |

**And where the variable's type is another one:**

| Variable | Parameter | early-bound | late-bound, `CallByName` |
|---|---|---|---|
| `As K` | `As K` | the new one | **the old** |
| `As K` | `As Object`, `As Variant` | **the old** | **the old** |
| `As Object` | `As K` | **the old** | the new one |
| `As Object` | `As Object`, `As Variant` | the new one | the new one |
| a Variant with an object | `As Variant` | the new one | the new one |
| a Variant with an object | `As K`, `As Object` | doesn't compile | error 13 |

**The rule that fits all of them:** where the variable can't be handed over as it is, VB6 hands over a copy and writes it back when the call has ended without an error. A class variable never goes late-bound as it is, and an `Object` variable always does. (discriminating: `As Object` to `As K`, which is written back late-bound and not early-bound; rules out that late-bound calls as such lose the change)

- **With no error every variable has the new object,** in all rows but the Variant's.
- An error that the procedure handles itself isn't one: the new object comes back.
- The variable was a local, a module's, a Type's field and an array's element, with an object and with Nothing in it, all alike.
- In one call with three arguments each goes its own way: after the error the object was the old one, and the Long and the Variant had their new values.
- A Property Get with a ByRef argument does what a Function does.

**HexIDE** on main at `b85f8368a` has 415 of the 466. It has the early-bound half; late-bound the new object always stays (#9286). The Variant's error 13 is #8370.
