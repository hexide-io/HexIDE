## A Let into an object variable (2026-10-23, #1493)

**The obvious guess is that `k = 5`, with `k As C1` holding an instance, replaces the object with 5. It assigns the
default member of the object `k` holds.** A class with none raises 438, and `k` keeps the object. Holding Nothing,
the same Let raises 91. A Variant is different: it takes the value and drops the object.

**The question.** HexIDE released the object at `k = 5`, so its Terminate ran there, and stored 5. The program ran on
with the object gone, and `k.Name` on the next line failed to compile. #1493 asked which targets are object variables
for a Let, and what each does.

**The probe.**
- Two Sub Main programs, made native and p-code under en-GB.
- The 3 programs `LetIntoObjectTests` runs, made the same way. They logged exactly what the tests pin.

Native code and p-code agreed on every line. `C1` logs its Initialize and Terminate.

### Object variables

| Target, holding an instance of `C1`, which has no default member | VB6 |
|---|---|
| `Dim k As C1`: `k = 5`, and `k = "x"` | 438 both times; `k` still the instance |
| `Dim o As Object`: `o = 5` | 438; `o` still the instance |
| `Dim an As New C1`, untouched: `an = 5` | the instance is made, then 438 (#435) |
| a ByRef parameter `x As C1`: `x = 6` | 438; the caller's variable still the instance |
| a ByRef or ByVal parameter `x As Object`, and a ByVal `x As C1` | 438 |
| `Function F() As C1`, holding an instance: `F = 7` | 438; the Function returns the instance |
| `Function FObject() As Object`, the same | 438; it returns the instance |
| a class's `Public o As C1`: `h.o = 8`, and `.o = 9` in `With h` | 438; the field still the instance |
| a class's `Private mo As C1`, from inside: `mo = 5` | 438 |

| Target, holding Nothing | VB6 |
|---|---|
| `Dim n As C1`: `n = 5` | 91; `n` still Nothing |
| `Dim o2 As Object`: `o2 = 5` | 91 |

### Variants

| Target, holding an instance | VB6 |
|---|---|
| `Dim v As Variant`: `v = 5` | no error. The instance terminates at the Let, and `v` is 5, an Integer |
| an untyped `u`, and a class's `Public v As Variant` | the same |
| a ByRef `x As Variant`, and a ByVal untyped `x` | the same |
| `Function FVariant() As Variant` and an untyped Function, holding an instance | the same, and the Function returns the Integer |

### A default member

`d = 11`, with `d` holding an instance of a class whose `Property Get Value` carries `Attribute Value.VB_UserMemId = 0`,
calls its `Property Let Value` with 11. There is no error, and `d.Value` is 11 afterwards.

### Aside: a variable that hides a procedure

The first probe declared a local `r As C1` in Sub Main while the module had a Sub `R` that logs. Every `R "label"` then
named the variable. It compiled, and under `On Error Resume Next` it raised and logged nothing. A `Dim L As Long` in
the same position is a compile error ("Expected Sub, Function, or Property", #1491's probes). So an object variable
standing where a procedure call should be compiles, as a late call of its default member, and a Long does not.

### What this overturned

- **That a Let into an object variable replaces what it holds.** Only a Variant's does. Any declared object variable
  hands the value to its object's default member, and keeps the object whatever happens.
- **That `As Object` is a Variant for this purpose.** It reads late, as a Variant does (#1005), but a Let into it is
  438, as into a class-typed variable.

### In HexIDE (#1493)

**What counts as an object variable.** A Let target is one when it is any of:
- declared as a class, `As Object` or `As Collection`;
- an `As Object` parameter (`ExecutionEnvironment.ObjectParameters`, new);
- any other slot that holds an object and isn't a Variant's.

**What a Let into one does.** It refuses before anything is released or stored:
- 438 for a class with no default member, and for a Collection held `As Object` (`As Collection` doesn't compile,
  #4675);
- 91 for Nothing;
- a refusal naming #174 for a class with a default member;
- a refusal naming #790 for a control.

**Where it was hard to tell a Variant apart.** An untyped or `As Variant` Function's own name takes the value. Its
slot has no Variant mark, so the executor is told (`VariantReturn`). `ProcedureInfo.ReturnsObject` and
`ParamInfo.DeclaredObject` now separate `As Object` from Variant, where `ReturnsVariant` and `ReadsAsVariant` had
counted it as one for reading.

**Not covered:**
- a Type's field declared as a class;
- an element of an object array (#1482).

**`LetIntoObjectTests`** pins three programs and the default-member refusal.

**#169 found one more.** An object Function's return name started Empty before any Set. So `F = 5` in `F() As Object`
took the value where vb6.exe raises 91, and an unset `As Object` or `As Collection` Function returned Empty. It starts
Nothing now, and `LetIntoObjectTests` pins a fourth program.


### An unset Function of an object type returns Nothing (2026-11-18, #4622, SP6)

**The probe.** A standard module in a Sub Main project held one Function per type, each with an empty body. It
logged each one's `TypeName`, `VarType` and `Is Nothing`. The project also held a form, Form2, and a class, Class1, and
referenced nothing beyond VB's own libraries. p-code and native code logged the same lines. The run was in session 0.

| `Function F() As …` | `TypeName(F())` | `VarType(F())` | `F() Is Nothing` |
|---|---|---|---|
| `Form2`, the project's form | Nothing | 9 | True |
| `Form`, and `VB.Form` | Nothing | 9 | True |
| `Control` | Nothing | 9 | True |
| `TextBox`, `VB.TextBox`, and `PictureBox` | Nothing | 9 | True |
| `Object` | Nothing | 9 | True |
| `Collection` | Nothing | 9 | True |
| `Class1`, the project's class | Nothing | 9 | True |
| `Variant` | Empty | 0 | (not asked) |

**A second run** added the OLE Automation reference, `stdole2.tlb`, to reach `OLE_COLOR` and `StdFont`:

| Declaration | `TypeName` | `VarType` | value, or `Is Nothing` |
|---|---|---|---|
| `Function F() As OLE_COLOR`, unset | Long | 3 | 0 |
| `Function F() As stdole.OLE_COLOR`, unset | Long | 3 | 0 |
| `Dim c As OLE_COLOR` | Long | 3 | 0 |
| `Function F() As StdFont`, unset | Nothing | 9 | True |
| `Dim f As StdFont` | Nothing | | True |

- **Every object type starts at Nothing,** whether VB's own, stdole's, a form of the project, or a class. Only the
  Variant starts Empty.
- **`OLE_COLOR` is a Long,** in a Function's result as in a `Dim`: it starts at 0.
- **HexIDE's own reading, found with it:** an unset Function `As Form2` or `As Form` read TypeName "Variant", where
  `As Class1` and `As Object` read "Nothing" (#4622).

**Not measured:** a referenced library's own class, a Property Get, and a Function returning an array of these.

## A default member, by kind and by target (2026-11-18, #4694)

**The question.** The section above found that `d = 11` calls the default `Property Let`. Real code reaches the same
Let through fields, `With`, ByRef parameters, a Function's own name and array elements, and a default member can
also be Get-only, a field, or a Function. What does each do?

**The probe.**
- **Build:** VB6 SP6, `/make`, native code and p-code, which logged every row identically.
- **The classes:**
  - `D`: a default `Property Get/Let Value` As Variant, whose Let logs `Let <x>`;
  - `DG`: a Get-only default;
  - `DF`: a default Public field `Value As Variant`, by `VB_VarUserMemId = 0`;
  - `DFn`: a default Function;
  - `DL`: a default Get/Let As Long;
  - `DT`: like `D`, and logs its Terminate;
  - `H`: `Public d As D`.
- **The two compile errors** were each built as a project of their own.

| Target and statement | VB6 |
|---|---|
| `Dim d As D`, holding a `D`: `d = 11` | `Let 11`; `d` still the `D`, `d.Value` 11 |
| `Dim o As Object`, holding a `D`: `o = 12` | `Let 12`, `o` still the `D` |
| `d = 13` with `keep` also holding it | `Let 13`; `d Is keep` True |
| `Dim g As DG`: `g = 14` | compile error **"Invalid use of property"** |
| `Dim f As DF`: `f = 15` | the field takes 15; `f` still the `DF` |
| `Dim fn As DFn`: `fn = 16` | compile error **"Type mismatch"** |
| `Dim l As DL`: `l = "17"`; `l = "abc"` | `l.Value` Long 17; 13 |
| a class field `h.d = 18`; `With h`: `.d = 19` | `Let 18`, `h.d` still the `D`; `Let 19` |
| a ByRef parameter `x As D`: `x = 20` | `Let 20`, on the caller's object |
| inside `Function GetD() As D`, after `Set GetD = New D`: `GetD = 21` | `Let 21`; the Function returns the `D` |
| inside `Function GetO() As Object`, the same: `GetO = 27` | `Let 27` |
| `Dim arr(1 To 2) As D`, holding a `D`: `arr(1) = 22` | `Let 22`; `arr(1)` still the `D` |
| `Dim n As D`, holding Nothing: `n = 23` | 91 |
| `Dim v As Variant`, holding a `D`: `v = 24` | `v` is Integer 24, the object dropped |
| `Dim og As Object`, holding a `DG`: `og = 25` | **451** |
| `Dim o As Object`, holding a `DF`: `o = 28`; holding a `DFn`: `o = 29` | the field takes 28; **450** |
| `Dim t As DT`: `t = 26`, then `Set t = Nothing` | `Let 26`, and Terminate at the `Set`, not at the Let |

The probe's `TypeName(d)` printed `d`, not `D`. VB6 recases an identifier project-wide to its last-typed spelling,
and the variable `d` shares the class's name. That's the probe's naming, not a finding.

**Readings:**
- **Every object-typed target hands the value to the default member, and keeps its object:** a variable, a field, a
  `With` member, a ByRef parameter, a Function's own name and an array element alike. Only a Variant takes the value.
- **A default Property Let converts the value** as a call converts its argument: `"17"` into a Long Let is 17, and
  `"abc"` is 13.
- **A default field takes the value.**
- **A default that can't take a Let** is a compile error through a class-typed variable, and a run-time error
  through `As Object`:
  - Get-only: "Invalid use of property", or 451;
  - a Function: "Type mismatch", or 450.
- **The Let doesn't release the object.** Terminate runs when the last reference goes, as before.

**Not measured:**
- a Sub as the default;
- a typed (non-Variant) field as the default;
- a UDT's object field;
- an element of an object array holding a class with no default member.

## A Let into an object whose default member needs an argument (2026-11-18, #4675)

**The question.** #1368's rerun found programs where HexIDE answered a Let without `Set` differently from vb6.exe:
into a Collection, and into a standard module's property with a Get and no Let. What does vb6.exe do when the
target's declared type is a Collection, or a class whose default member needs an argument? And what does a module
property with no Let do with each type of Get?

**The probe.**
- **Build:** VB6 SP6 (6.00.9782, MSVBVM60 6.00.9848), `/make` of a Standard EXE, one project per row. Native code
  and p-code agreed on every row.
- **The classes:**
  - `D0`: a parameterless default `Property Get/Let Value`;
  - `D1`: a default `Property Get/Let Item(i As Long)`;
  - `N0`: no default member;
  - `IFoo`: an interface with one Sub and no default member, and `D1i`, which implements it and has `D1`'s default.
- **The module properties** are in Module2: a `Property Get PO() As T` and a `Property Set PO`, and no Let, unless
  the row says otherwise. Module1 makes the Let, under `On Error Resume Next`.

### Variables

| Target and statement | VB6 |
|---|---|
| `Dim c As Collection`, holding Nothing: `c = New Collection` | compile error **"Argument not optional"** |
| `Dim c As Collection`, holding a Collection: `c = 5` | the same |
| `Dim c As D1`, holding a `D1`: `c = 5` | the same |
| `Dim c As D0`, holding a `D0`: `c = 5` | `D0`'s Let, with 5 |
| `Dim c As N0`, holding an `N0`: `c = 5` | 438 |
| `Dim o As Object`, holding a Collection: `o = 5` | 438; `o` still the Collection |
| `Dim o As Object`, holding a `D1`: `o = 5` | **449** |
| `Dim o As Object`, holding a `D0`: `o = 5` | `D0`'s Let, with 5 |
| `Dim c As IFoo`, holding a `D1i`: `c = 5` | **438**; `c` still the `D1i` |

### A module property with no Let

| `PO`, and the statement | VB6 |
|---|---|
| `As Collection`, holding Nothing: `PO = New Collection` | compile error **"Argument not optional"** |
| `As Collection`, after `Set PO = New Collection`: `PO = 5` | the same |
| `As Collection`, a Get and no Set: `PO = New Collection` | the same |
| `As Collection`: `PO = New Collection` in a Sub never called | the same: the build is refused |
| `As D1`, after `Set PO = New D1`: `PO = 5` | the same |
| `As D0`, holding Nothing: `PO = 5` | 91 |
| `As D0`, after `Set PO = New D0`: `PO = 5` | `D0`'s Let, with 5 |
| `As N0`, after `Set PO = New N0`: `PO = 5` | 438 |
| `As Object`, holding Nothing: `PO = New Collection`, with a Set and without one | 91 |
| `As Object`, after `Set PO = New Collection`: `PO = 5` | 438 |
| `As Variant`, holding Empty, with a `Property Set PO(v As Object)`: `PO = 5` | **424** |
| `As Variant`, holding Empty, a Get and no Set: `PO = 5` | 424. It builds, and with the line in a Sub never called too |

**Readings:**
- **The declared type decides at compile time.** A Collection, or a class whose default member's first parameter is
  required, can't take a Let without `Set`. VB6 refuses the build with "Argument not optional", whatever the target
  holds and whether or not the line runs. A module property with no Let counts as its Get's type.
- **`As Object` decides at run time,** by the held object's default member: 449 for one that needs an argument, and
  438 for a Collection or a class with none.
- **An interface variable reaches the interface's default member, not the class's.** `IFoo` has none, so the Let is
  438, where `D1` held `As Object` is 449.
- **A module property with no Let is read through its Get,** and the value goes to what the Get returns: 91 for
  Nothing, and 424 for a Variant holding no object. "Can't assign to read-only property" is for a Get of a scalar
  type, as #977 measured with `As String`.
- **#977's 91 for `PO = New Collection`** was measured with `PO As Object`. With `As Collection` it doesn't compile.

**Not measured:**
- a Variant Get returning an object;
- an interface whose own default member needs an argument;
- a Type's field declared as a class or a Collection.

### In HexIDE (#4675)

- **Early-bound:** "Argument not optional" is raised as the statement runs, before the right-hand side for a variable
  and before the Get for a module property. It's interpreter-core's *An error VB6 reports before running*: a line
  that never runs isn't caught.
- **Late-bound:** 449 or 438 by the declared type's default member, or by the held object's under `As Object`.
- **A parameterless default member** takes the value, through #4694's default Let, from a module property as from a
  variable.
- **Still refused:** an interface's own default member, and a Variant Get returning an object, each naming #4675.
- **`LetIntoObject4675Tests`** pins every row above.

### A module property with no Let, whose Variant getter returns an object (2026-12-22, #7567, SP6)

**The question.** The section above measured a module property with no `Property Let` whose getter is declared as a
class or `Object`. When the getter is declared `As Variant` and returns an object, what does `P = 5` do?

**The probe.** `Module1` holds `Public c As Object` and `Public Property Get P() As Variant`, which does `Set P = c`.
There's no `Property Let P`. Each row sets `c` and runs `P = 5` under `On Error Resume Next`. Beside it, as a control,
`o = 5` runs with `Dim o As Object` set to the same object. The classes:
- `ClsDef` has a default `Value`, with both Get and Let (`VB_UserMemId = 0`);
- `ClsArg` has a default `Item(ByVal i As Long)`, with both Get and Let;
- `ClsNone` has a public `Value` field, and no default member.

hexide-docs wrote the project. hexide-frm built it with `/make` as native code and as p-code and ran it unelevated on
the Win10 guest's console. The two builds wrote the same lines.

| `c` holds | `P = 5` | `o = 5` |
|---|---|---|
| a `ClsDef` | no error, and `c.Value` is then 5 | no error, and `c.Value` is 5 |
| a `ClsArg` | 449 | 449 |
| a `ClsNone` | 438 | 438 |
| a Collection | 438, and `Count` stays 0 | 438 |
| Nothing | 91 | 91 |

With a getter `P2` that returns the Integer 7, `P2 = 5` raised 424, as the section above found for a non-object.

**What it shows.** A Let into a Variant module property that has no Let, when the getter returns an object, is a Let
into that object's default member. It goes exactly as through an `Object` variable: the default's Let runs, or 449 when
the default needs an argument, 438 when there's no default, and 91 for Nothing. Only a result that isn't an object gives
424.

### An object on the right, an index, a getter with parameters, and a class's own getter (2026-12-22, #7692, SP6)

**The question.** The section above ran `P = 5` through a parameterless module getter. These are the shapes beside it.

**The probe.** VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on 2026-12-22 (hexide-int). The two builds logged the same lines. As above, `P` is a Variant getter that does `Set P = c`, with no Let. The classes:
- `ClsDef`: a default `Value As Variant`, with Get and Let;
- `ClsLong`: a default `Value As Long`, holding 42;
- `ClsIdx`: a default `Item(ByVal i As Long)`, with Get and Let;
- `ClsNone`: no default member.

**An object on the right.** `P = n`, and `o = n` with `o As Object` set to the same object, gave the same answer in all
20 combinations run:

| `P` returns | `n` is Nothing | a `ClsLong` of 42 | a `ClsNone` | a Collection | a `ClsIdx` |
|---|---|---|---|---|---|
| a `ClsDef` | 91 | **stores Long 42** | 438 | 450 | 449 |
| a `ClsLong` | 13 | 42 | 13 | 13 | 13 |
| a `ClsNone` | 438 | 438 | 438 | 438 | 438 |
| Nothing | 91 | 91 | 91 | 91 | 91 |

With a `ClsDef`, the class's Let ran in every column and was handed the object itself. The value, or the error, came
from its own `m = v`. With a `ClsLong`, 13 came before the Let ran.

**An index on the left,** `P(1) = 5` beside `o(1) = 5`:

| The object | `P(1) = 5` | `o(1) = 5` |
|---|---|---|
| a `ClsIdx` | its Let runs with 1, no error | the same |
| a `ClsDef` | 451 | 451 |
| a `ClsNone` | 438 | 438 |
| Nothing | 91 | 91 |
| a Collection | **438** | **error 5** |
| `P` returns an array instead | no error, and the array it copied is unchanged | not run |
| `P` returns 7 instead | 13 | not run |

**A getter with parameters:**

| Statement | Result |
|---|---|
| `Q(1) = 5`, `Q(ByVal i As Long)` returning a `ClsDef` | the getter gets 1, and the default Let stores 5 |
| `Q = 5`, the same getter | compile error, "Argument not optional" |
| `Q(1)(2) = 5`, returning a `ClsIdx` | the getter gets 1 and the default Let 2 |
| `QO = 5`, `QO(Optional ByVal i As Long = 3)` returning a `ClsDef` | the getter gets 3, and 5 is stored |
| `QO(1) = 5`, returning a `ClsDef` | the getter gets 1, and 5 is stored |
| `QO(1) = 5`, returning a `ClsIdx` | 449: the 1 went to the getter |

**A class's or form's own getter:**

| Call | Getter returns | Result |
|---|---|---|
| early-bound, on a class, on `Form1`, or `P = 5` inside the class | a `ClsDef` | 5 is stored |
| early-bound, on a class: `k.P(1) = 5` | a `ClsIdx` | its Let runs with 1 |
| early-bound, on a class | 7 | 424 |
| late-bound, on a class or a form | a `ClsDef` | 5 is stored |
| late-bound, on a class | a `ClsNone` | 438 |
| late-bound, on a class | Nothing | **438**, where a module getter gives 91 |
| late-bound, on a class | 7 | **451**, where the early-bound call gives 424 |

**Measured since,** in [the section below](#a-classs-and-a-forms-own-variant-getter-with-no-let-in-every-way-of-calling-it-2026-12-22-7692-make-native-and-p-code-and-ide-sp6): an early-bound class getter returning Nothing, and a form's getter.

### A class's and a form's own Variant getter, with no Let, in every way of calling it (2026-12-22, #7692, `/make`, native and p-code, and IDE, SP6)

**The question.** The table above left an early-bound class getter returning Nothing or a class with no default member,
a form's getter returning anything but a `ClsDef`, and a `With` target.

**The probe.** Five `Property Get`s `As Variant` with no Let, the same in a class and in a form, run on the Win10
guest's console on 2026-12-22 (hexide-docs), as native code, as p-code and in the VB6 IDE. `P = 5` ran on each:

| The getter returns | On a class or form variable, on `Form1`, through `With`, or as `P = 5` inside the module itself | Through `As Object` or a Variant |
|---|---|---|
| Nothing | **91** | **438** |
| a class with no default member | 438 | 438 |
| 7 | **424** | **451** |
| Empty | **424** | **451** |
| a class whose default member takes a Let | 5 is stored | 5 is stored |

**A class and a form agree in every cell,** and so do the five early-bound ways of writing it. Only the binding matters.
