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
| nothing, `Exit Sub`, or an error | what it held |
| `Set s = New Square`, or `Set s = Nothing` | the new object, or Nothing. The old one terminates **when the call ends** |
| `Set s = New Square`, and then an error | **what it held.** The new one terminates |

So VB6 gives the procedure a converted copy of the reference, and writes it back when the call ends without an error. A variable that is itself `As IFoo` is shared, and
keeps the new object after an error too.

**In HexIDE:** the members are as in VB6 except for `p As Object` given a variable `As IFoo`, which finds the class's own. The variable is shared in every case, so
after `Set` and an error it holds the new object, and the old one terminates at the `Set`.
