## Implements, and interface-typed variables (2026-09-02, #186)

Measured with `scripts/vb6-oracle.ps1 -Classes`, added for this: the harness could only ever compile one
`.bas`, so **the entire object model was unmeasurable**. Implements, `As New`, `Set` type-enforcement,
default members and parameterized properties all need at least one class module and several need two.

| probe | measured |
|---|---|
| `Dim x As IFoo : Set x = New Bar : x.Area()` | **7** — dispatched to `IFoo_Area` |
| `TypeName(x)` where `x As IFoo` holds a `Bar` | **`Bar`** — the concrete class, not the interface |
| `TypeName(New Bar)` | `Bar` |
| `TypeOf b Is IFoo`, `b` implements it | **True** |
| `TypeOf b Is IFoo`, `b` does **not** | **False** — not an error |
| `IFoo_Draw` declared **Public** rather than Private | **accepted** — the Private convention is not enforced |
| `x.Own` where `x As IFoo` and `Own` is `Bar`'s own member | **compile error**, *"Method or data member not found"* |
| a class declaring `Implements IFoo` but omitting a member | **compile error**, see below |

### The two compile errors, verbatim

An interface-typed variable exposes **only the interface's members**. Reaching for the concrete class's own
member fails, in the module that does it:

```
Compile Error in File 'Module1.bas', Line 19 : Method or data member not found
```

And a class that claims an interface must supply all of it — reported against the *class*, naming both the
missing member and the interface:

```
Compile Error in File 'Partial.cls', Line 0 : Object module needs to implement 'Erase2' for interface 'IFoo'
```

That second message is the one HexIDE should reproduce. Per the approximation rule in `CLAUDE.md` and
`interpreter-core:40-42`, it is raised **when the class is first instantiated** rather than before the
program runs — the conformance data (both member tables) is already collected by `PrePass`, so the check
itself needs no binding. A class never instantiated is never checked, which is the accepted
error-on-a-path-never-taken divergence.

### What a class-typed slot refuses

A slot declared `As <class>` enforces that name on every `Set`. Measured with `On Error GoTo` (see the
harness note below), the error is the same in both directions and carries no interface-specific message:

| probe | measured |
|---|---|
| `Dim c As Bar : Set c = New Baz` (unrelated classes) | **Err 13**, `Type mismatch` |
| `Dim x As IFoo : Set x = New Baz` (`Baz` does not implement `IFoo`) | **Err 13**, `Type mismatch` |
| `Set v = New Bar` (`v As Variant`), then `Set x = v` (`x As IFoo`) | **accepted** |

The third row is the interesting one: routing a reference through a Variant does not launder it, and does not
break it either. The check reads the OBJECT, not the declared type of wherever the reference came from — a
Variant has no declared type to check against, and the `Set` into `x` still succeeds because `Bar` really does
implement `IFoo`.

### Harness note: `On Error Resume Next` does not trap inside a `-Declarations` function

Found while measuring the above, and it silently corrupts results, so it is worth stating plainly. A probe
function of the form

```vb
Function P()
    On Error Resume Next
    ' ...something that errors...
    P = "n=" & CStr(Err.Number)
End Function
```

returns **nothing**, and the error surfaces on the harness's own outer trap instead. A control probe that
merely does `Err.Raise 5` behaves the same way, so this is not specific to the error being measured. The same
function written with `On Error GoTo H` works correctly and returns the number and description.

**Use `On Error GoTo` in `-Declarations` probe functions.** `On Error Resume Next` remains fine in the
expression-level harness, which is where the rest of this document's error numbers came from. The cause has
not been established, so this is recorded as a measured harness behaviour rather than explained.

### An interface reference held in an Object, a Variant or a Collection (2026-12-22, #7865, `/make`, native and p-code, SP6)

**The question.** `x As IGet` refers to a `Class1`. Put into an `Object`, does it stay an `IGet`, or become the class's
own object?

**The probe.** VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on
2026-12-22 (hexide-docs). The two builds logged the same lines. `Class1` implements `IGet` and has members of its own:

| | through `Class1` | through `IGet` |
|---|---|---|
| `V` | 22 | 11 |
| `Own`, the class's only | 5 | not there |
| `Only`, the interface's only | not there | 33 |

`k As Class1` is the object, and `x` was set from it.

**It stays an `IGet`.** All six places below gave the same three answers: `.V` is **11**, `.Only` is 33, and `.Own` is
error 438.

| `x` put into |
|---|
| `Set o = x`, with `o As Object` |
| a Variant |
| an element of an Object array |
| an element of a Variant array |
| a Type's field `As Object` |
| a Type's field `As Variant` |

**The other routes:**

| Expression | Result |
|---|---|
| `co.Add x`, a Collection: `co(1).V`, `co(1).Own` | 11, error 438 |
| `co.Add k` after it: `co(2).V` | 22 |
| `For Each` over `co`, with a Variant or an Object: each `.V` | 11, 22 |
| a Function `As Object`, or `As Variant`, that returns `x`: `.V` | 11 |
| that Function `As Object`: `.Own` | error 438 |
| `x` passed `ByVal As Object`, or `ByVal As Variant`: `q.V` | 11 |
| `o`, holding `x`, passed `ByVal` or `ByRef As Object`: `q.V` | 11 |
| `CallByName(x, "V", VbGet)`; `"Own"`; `"Only"` | 11; error 438; 33 |
| `With o: .V`; `IIf(True, x, k).V` | 11; 11 |
| `Array(x, k)`: each `.V` | 11, 22 |
| `Set o2 = o`, and `Set o2 = vv`: `o2.V` | 11 |
| `PO((x))`, with the argument in parentheses | error 438: they ask for the interface's default member, and it has none |

**A typed variable asks for its own type:**

| Expression | Result |
|---|---|
| `Set k2 = o`, with `k2 As Class1` and `o` holding `x`: `k2.V` | 22 |
| then `Set o2 = k2`: `o2.V` | 22 |
| then `Set x2 = o2`, with `x2 As IGet`: `x2.V` | 11 |
| `Set ka(0) = x`, an array `As Class1`: `ka(0).V` | 22 |
| `o`, holding `x`, passed `ByVal As Class1`: `q.V` | 22 |
| `o`, holding `k`, passed `ByVal As IGet`: `q.V` | 11 |

**It's still the same object.** With `o` holding `x`: `TypeName(o)` is Class1, `o Is k` and `o Is x` are True, and
`TypeOf o` is both `Class1` and `IGet`. `ObjPtr(o) = ObjPtr(k)` is False, because each interface has a pointer of its
own.

**So a reference carries the interface it was read through** (discriminating: `Set o = x: o.Own`, 438 on an object that
has `Own`; rules out a late-bound call going to the object's own class).

### An interface in a field, an array, a parameter and a UserControl (2026-12-24, #7580, #7865, `/make`, native and p-code, SP6)

**The question.** A plain variable typed as an interface passes a Let to the interface's own default, and an `Object` keeps the view it was given. Does that
hold wherever a reference can live? (hexide-docs, on the Win10 guest. Each program logs what the interface's procedures are given.)

`IFoo`'s default is `V`, a Variant Get and Let. `IBar` has the same `V` and no default. `C1` implements both, and has a default of its own that returns `"own"`.
`IGet.V` is a Long: 11 through the interface and 22 on the class. `c` is a `C1`.

**What `IFoo_V`'s Let is given:**

| The reference is in | `= c` | `= 5` |
|---|---|---|
| a Type's field, `h.f`, named or in a `With h` | the **C1** object | Integer 5 |
| an array's element, fixed or dynamic | the **C1** object | Integer 5 |
| a module's Public variable, `gf` or `M.gf` | the **C1** object | not run |
| a class's Public field, `k.F` | the **String `"own"`** | Integer 5 |

The class's field is the odd one: the source's own default is read first. In all four the reference stays what it was.

**A parameter keeps the view too.** `Set x = y`, with `y As IFoo`, then `x = 5` runs `IFoo_V`'s Let, and `x & ""` reads `IFoo_V`, for `x As Object` passed `ByVal`,
passed `ByRef`, `Optional`, or a local. A Variant parameter reads it the same way.

**An interface with no default is 438, though the class has one:** `a(0) = 5` with `a(0) As IBar`; `oa(0) = 5` with `oa(0) As Object` holding an `IBar`; and `o = 5`. The
reference is kept, and `Class_Terminate` doesn't run.

**A function's result has the view it's declared with.** In `Function GetK(ByVal arg As IGet) As C1`, `Set GetK = arg` gives 22 for `V`: inside the function, outside, in a
ParamArray, and in an `Object` it's put in. `As Object` instead gives 11 in each.

**Late-bound, through an `Object` holding an `IGet`:**

| Read or written | Result |
|---|---|
| `o.V`, and `CallByName(x, "V", VbGet)` | 11 |
| `o.Secret`, a **Private** function of `IGet`'s, which `C1` implements as `IGet_Secret` returning 99; and `CallByName(x, "Secret", VbMethod)` | **99** |
| `o.IGet_Secret`, and `o.Own`, the class's own default | 438 |

So an interface's Private function is on it. A review of HexIDE's code expected 438 there, and had called 99 a fault.

**An interface whose `V` has only a Get,** and a class with an extra `Private Property Let IRd_V`. The extra Let never runs:

| Statement | Result |
|---|---|
| `x.V = 7`, `x As IRd` | **424** "Object required": the Get's Variant is read, and isn't an object |
| `o.V = 7`, `o As Object`; and `CallByName x, "V", VbLet, 8` | 451 |

**A UserControl that implements `IGet`,** placed on a form as `UC11`:

| Statement | Result |
|---|---|
| `Set x = Form1.UC11`, `x As IGet` | **13** |
| `Set x = Form1.UC11.Object`, then `x.V` | no error, 11 |
| then `Set o = x`, and `o.V` | 11 |
| then `Set u = x`, `u As UC1`, and `u.V` | 22 |

**Arrays of references copied through a Variant** aren't asked for the new array's interface. The elements are copied as they are:

| Copied | `(0).V` afterwards |
|---|---|
| `Object()` from a Variant holding a `C1()` | 22 |
| `Object()` from one holding an `IGet()` | 11 |
| `Object()` from one holding an `Object()` with an `IGet` in it | 11 |
| `C1()` from one holding an `Object()` with an `IGet` in it | no error, and **the program ends at the read** |
| `IGet()` from one holding a `C1()` | no error, and it reads **0** |

The last two are what a wrong interface pointer does, and nothing can depend on them.

### Every shape of a member, through an interface in an Object (2026-12-26, #7865, `/make`, native and p-code, SP6)

**The question.** The sections above read a property and a function. What about the rest: an accessor that the interface doesn't declare, an index, a method with the wrong arguments, a public variable, a form?

**The probe.** 99 statements and expressions, each on fresh objects. `x As IAll` holds a `C1`, `o As Object` was set from it, and `v As Variant` too. `C1` implements more than `IAll` declares: a Let and a Set of `R`,
and a Get of `WO`. Its own default member is `RW`, which gives `"own"`. Both builds logged the same 125 lines.

| `IAll` declares | Statement | Error | What ran |
|---|---|---|---|
| `Public N As Long` | `o.N = 5`; `o.N` | 0 | the Let; the Get |
| `R`, a Get only | `o.R = 5`, `o.R = c`, `o.R(1) = 5` | 451 | the Get. The class's extra Let never does |
| | `Set o.R = c` | 450 | nothing |
| `WO`, a Let only | `o.WO = 5` | 0 | the Let |
| | reading `o.WO`; `Set o.WO = c` | 450 | nothing. The class's extra Get never does |
| `RW`, with Get, Let and Set | `o.RW = c`; `Set o.RW = c` | 0 | the Let, given the object; the Set |
| `It(i)`, the default member | `o.It(3) = 5`, `o(3) = 5`, and both with `Set` | 0 | the Let; the Set |
| | `o.It = 5`, `o = 5`, `o = c`; reading `o.It`, `o & ""`, `Len(o)`, `o = "own"` | 449 | nothing |
| `Sub DoIt(a)` | `o.DoIt 4`, `Call o.DoIt(4)`; `r = o.DoIt(4)` gives Empty | 0 | the Sub |
| | `o.DoIt`; `o.DoIt 1, 2`; `o.DoIt "x"` | 449; 450; 13 | nothing |
| | `o.DoIt = 5`, `o.Fn = 5` | 450 | nothing |
| `Function Fn(Optional a = 7)` | `o.Fn`, `o.Fn(3)`, `o.Fn(a:=9)` | 0 | 7, 3, 9 |
| nothing | `o.Nope`, `o.Nope = 5`, `Set o.Nope = c`, `o.IAll_N`, `v.Nope 1` | 438 | nothing |

`CallByName` gave the same answers. `VbMethod` on `RW` is 450, and `VbGet + VbMethod` reads it. `VarType(o)` is 9: the default member needs an index, so it isn't read.

**Passed `ByRef`,** `As Object` and `As Variant`, the reference stays the interface: from `x` itself, from an array's element and from a Type's field, all declared as the interface. Where the procedure puts another object into the
parameter, `Set q = k` with `k As C1`, the caller's `Object` or Variant is a `C1` afterwards.

**From one interface to another and back,** `Set p = x: Set b = p: Set r = b: Set a = r: Set p = a`, with `b As IGet` and `a As IAll`: `r.V` is `IGet`'s, and `p.RW` is `IAll`'s.

**A form that implements `IGet`,** with `gf As IGet` holding it:

| Expression | Result |
|---|---|
| `Set o = gf`: `o.V`; `o.Caption` | 11; 438 |
| `Set f = gf`, with `f As Form`: `f.Caption` | the form's |
| then `Set o = f`: `o.V`; `o.Caption` | 22; the form's |

(discriminating: `f As Form` from `gf`; rules out "only a class's own name asks the object for itself".)

## A `ByRef` parameter As an interface, given a variable declared otherwise (2026-12-24, #8422, `/make`, native and p-code, SP6)

**The question.** `Sub Render(s As IShape)` is given `sq As Square`, where Square implements IShape. Whose members does `s.Draw` find? And what is in `sq`
afterwards?

**The probe.** Two classes that implement `IFoo`: one with nothing else, and one with public members of its own by the same names. Each parameter ran `Draw`,
a `Get`, a `Let`, a `Set`, a Function and an indexed property, bare, in a `With` and in an expression. Native and p-code agreed on every line.

**The parameter's own type decides, always.**

| The parameter | The argument | Members found |
|---|---|---|
| `p As IFoo`, `ByRef`, `ByVal` or `Optional`, in a module or a class, called early- or late-bound | a variable As the class, `As Object` or `As IFoo`; an element of an array of either; a `Type`'s field; a property; `New` | IFoo's |
| `p As` the class | the same | the class's own |
| `p As Object` | a variable As the class or `As Object` | the class's own |
| `p As Object` | a variable `As IFoo` | **IFoo's** |
| handed on from any of these to `q As IFoo` | | IFoo's |
| `p As IFoo` | `(i)`, in parentheses | error 438, as measured before |

**The caller's variable,** declared as something other than `IFoo`:

| In the procedure | Afterwards |
|---|---|
| nothing, `Exit Sub`, or an error | what it held. As the parameter's type, where the variable is an `Object`: see below |
| `Set s = New Square`, or `Set s = Nothing` | the new object, or Nothing. The old one terminates **when the call ends** |
| `Set s = New Square`, and then an error | **what it held.** The new one terminates |

So VB6 gives the procedure a converted copy of the reference, and writes it back when the call ends without an error. A variable that is itself `As IFoo` is shared, and
keeps the new object after an error too.

### What the converted copy leaves in the caller's variable (2026-12-26, #7865, `/make`, native and p-code, SP6)

`Round1` implements `IShape` and has a `Radius` of its own, and `Both` implements it and has a `Draw` and a `V` of its own as well. `Look(q As IShape)` and `LookC(q As Round1)` do
nothing at all.

- **The copy is written back when the procedure sets nothing, too, and an `Object` then holds what the parameter was declared as.** (discriminating: after `Set o = New Both: Look o`, `o.V` is the interface's 11, where it was 22
  before the call)

| Before | The call | `o` afterwards |
|---|---|---|
| `Set o = New Round1` | `Look o` | the interface's: `o.Draw` runs `IShape_Draw`, and `o.Radius` is 438 |
| `Set s = New Round1: Set o = s`, with `s As IShape` | `LookC o` | the class's own: `o.Radius` is 7, and `o.Draw` 438 |
| either | `LookO(q As Object)` | as it was |
| `Set o = New Both` | `LookV(q As Variant)`, or one with `ByVal q As IShape` | as it was |
| nothing | `Make(q As Round1)`, which sets `q` from an `IShape` variable | the class's own |
| nothing | `GetShape(q As IShape)`, which sets `q = New Both` | the interface's |
| a form as its interface | `AsAForm(p As Form)` | the form's own: `o.Caption` is there |

**What counts is what the variable is declared as, on both sides,** and every pair of two different object types is converted: a class, an interface, `Object`, `Form`, `Control` and a control's class. So a `p As Object` given `s As IShape` has the
class's own members after `Set p = New Round1`, and `s` gets it as an IShape at the end. So has a caller's `Object` that is itself a `ByVal` parameter, one that was left out, a `Static` one, a Function's own name, or an `Object` by `DefObj`.

**An untyped `p`, or one `As Variant`, shares only an `Object`'s variable and a Variant's (discriminating, 674 rows).** For a variable of any other object type it's an `Object` of its own, which goes back as the call ends. The obvious guess, and
HexIDE's, was that it always shares. It shows where the variable changes while the procedure runs:

| `Sub Gone(p)` does `Set x = Nothing`, with `Gone x` | `p` in there | `x` after the call |
|---|---|---|
| `x As Object`, `As Variant`, or an element or a field of those | Nothing | Nothing |
| `x` as a class, an interface, `Collection`, `Form`, one of the project's forms, `Control`, `CommandButton`, `StdFont` or `StdPicture`, also with `As New`, or an element or a field of a class's type | **still the object** | **the object again** |

- The other way round, `x` still has its object after `Set p = Nothing` in there, and loses it as the call ends. After an error it keeps it.
- **A form's own name counts as a variable of the form's type.** With `Set Form1 = Nothing` in `Form_Unload`, `CloseIt Form1` with `f As Form` or `As Object` leaves the old form in `Form1`, with the values of its variables, and no new one is made. With
  `f As Form1` or `ByVal` the name is empty, and the next use makes a new form.
- **VB6 doesn't look at what an untyped `p` gives back to an element of a `Class1` array:** after `Set p = New Class2` the element holds a Class2, and there's no error. For a variable and for a `p As Object` it's 13. That's a hole in VB6, so HexIDE has 13 there too.

An element of an `Object` array and a `Type`'s `Object` field do the same. What isn't a variable has nowhere to go back to: `Look col(1)` leaves the Collection as it was.

- **13 where the caller's variable can't take it back,** at the call and after the procedure has run: `Give(q As IShape, s As IShape)` sets `q` to a `Both`, and the variable is `As Round1`. It keeps what it held.
- **It goes back when the procedure's own variables are gone:** `Class_Terminate` of a local object runs before that of the object the caller's variable had.
- **An event's listeners share one copy.** The second finds what the first one set, and it goes back after the last. The caller's old object ends then.
- **Resisted:** `Look o, Other(o)`, where `Other` sets `o`, hands on the old object in native code and the new one in p-code. HexIDE does as p-code.
- The caller's variable doesn't change until the call ends: given to two parameters at once, `q As IShape` and `o As Object`, `o` still has the old object after `Set q = s`.
- **Late-bound, `x.Look o` with `x As Object`, an `Object` gets the copy back after an error too.** Early-bound it keeps what it held, as above.
- **Late-bound, a Variant can't be given to such a parameter at all: 13,** whatever it holds, `Nothing` included, and the procedure doesn't run. `x.Look (v)` does. Early-bound it doesn't compile.
- An `Optional q As IShape` that was left out is `As IShape` like any other, also handed on from there `As Object`.

**An `As Object` parameter takes any object while the procedure runs (#9049):** `Set o = New Class2` is no error there, whether the caller's variable is `As Class1`, a `Type`'s field, an array's element or `As Collection`. If it still holds
the Class2 as the call ends, that's 13 at the call, and the variable keeps what it held. A `For Each o In items` in the procedure walks over objects of any class.

**A parameter as a `For Each`'s variable (161 rows, native and p-code alike):**

| The parameter | The loop | It and the caller's variable afterwards |
|---|---|---|
| `As Object` or a class, `ByRef`, `ByVal` or `Optional` | walks | `Nothing`, also after an empty collection. The caller's, too, if it's `ByRef` |
| `As Class1`, an object of another class after the first | 13 there | `Nothing` |
| untyped, given a Variant, `ByVal` or left out | walks | `Empty` |
| **untyped, given a variable or an element that is an object's,** also `As Object` | **13 at the `For Each`,** over a Collection and an array | as it was |

With `On Error Resume Next` in the procedure itself, that last loop runs its body once, with the variable as it was, and goes on after the `Next`. `Err` stays 13, where a loop over `Nothing` has 92 by then.

**An object given to a property through an interface in an `Object`,** where the class has it as a `Private Property Let IHost_Data`:

| The interface's property | `o.Data = h`, with `h` of a class whose default member is 5 | with `b`, whose class has none |
|---|---|---|
| a `Let` alone, `As Variant`, `As Object` or with an index | **the object.** Its default member isn't read | the object |
| a `Let` `As String` or `As Long`, with a `Get` or without | "5" and 5 | **13.** Early-bound, `x.Num = b` is 438 |
| a `Let` `As Held`, the class of `h` | the object | 13 |
| a `Get` alone | the `Get` runs, then 451. The default member isn't read | the same |
| a Function | 450, and nothing runs | the same |

**A form through its interface.** `CallByName(o, "V", VbGet)` finds the interface's `V`, and `o.Caption`, `o.Hide`, `o!Cmd`, `Load o.Cmd(1)` and `CallByName(o, "Caption", VbGet)` are 438.

- **A Let into such a parameter is the object's own default member,** also from a procedure that it's handed on to: with `Reset t`, `Sub Reset(o As Object)` calling `SetIt o, "new"` and `v = n` in `SetIt(v, ByVal n)`, the text of the box `t` is
  "new", and `t` still holds the box. The same with an object of a class, `As Control`, and `ByVal o As Object`.
- **App, Screen, Clipboard and Printer in a variable As Control** go to a `d As Object` and come back without an error. A form is 13 at `Set k = Form1` already.
- **An element's array isn't locked while a converted copy is out:** with `d() As Class1`, `ReDim d(5)` in `Sub X(p As Object)` runs, given `d(1)`, and the new array has the object in `d(1)` as the call ends. Given to a `p As Class1`, or an
  element of an `Object` array to a `p As Object`, it's error 10.
- `CallByName h, "P", VbSet, o` gives the copy back, so an `Object` has the interface's members afterwards where the property's parameter is `ByRef`. `Set h.P = o` doesn't, early- or late-bound.

**In HexIDE:** all of it is as in VB6, but for these: an element's array is locked while a copy is out, too, and `ReDim` is error 10; a Class2 given back to an element of a `Class1` array is 13; variables `As StdFont` and `As StdPicture` are shared by such parameters; and three things run: `o.Hide` and `o!Cmd` on a form through its interface, and a Variant given late-bound, which the procedure then shares.
