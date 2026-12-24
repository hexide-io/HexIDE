## Indexed Property Get, Let and Set on a class (2026-11-16, #177)

**The question.** A class's `Property Get Item(ByVal i As Long)` with matching `Let` and `Set` is how a VB6 program
builds its own collection. #177 asked what such accessors return and store, and what VB6 says when the `Get`, `Let` and
`Set` don't match.

**The probe.** VB6 SP6, `/make`, native code and p-code, which logged the same lines. Class `CItem` keeps a
`Private m(5) As Variant` and has three accessors:
- `Property Get Item(ByVal i As Long) As Variant`, returning `m(i)` with `Set` when it holds an object;
- `Property Let Item(ByVal i As Long, ByVal v As Variant)`, storing `m(i) = v`;
- `Property Set Item(ByVal i As Long, ByVal v As Object)`, storing `Set m(i) = v`.

The mismatched classes were each built on their own.

| Code | vb6.exe |
|---|---|
| `Dim o As New CItem, o2 As New CItem`, `o.Item(1) = 42`, then read `o.Item(1)` | 42, `TypeName` Integer |
| `Set o.Item(2) = o2`, then `TypeName(o.Item(2))` and `o.Item(2) Is o2` | `CItem`, True |
| late bound: `Dim o As Object`, `Set o = New CItem`, `o.Item(3) = "late"`, then read `o.Item(3)` | "late" |

**Compile errors.** Each of these reports "Definitions of property procedures for the same property are inconsistent,
or property procedure has an optional parameter, a ParamArray, or an invalid Set final parameter":
- `Get Item(ByVal i As Long) As Long` with `Let Item(ByVal i As Long, ByVal v As String)`, a value type unlike the
  `Get`'s;
- `Get Item(ByVal i As Long)` with `Let Item(ByVal i As Integer, ByVal v As Long)`, an index of another type;
- `Get Item(ByVal i As Long, ByVal j As Long)` with `Let Item(ByVal i As Long, ByVal v As Long)`, a different number
  of indexes.

**Readings:**
- **An indexed `Let` or `Set` passes the indexes first and the assigned value last.** An indexed `Get` passes the
  indexes, early bound or late.
- **The accessors must agree.** The same index count and types, and a `Let` value of the `Get`'s type, or VB6 refuses
  the class at compile time.

**Not measured:** `Optional` and `ParamArray` indexes, and an indexed `Let` with no `Get`.

### Several Optional indexes, a ParamArray, an interface's default, and a Private setter (2026-12-22, #7580, SP6)

**The question.** Five property shapes were left unmeasured: a Let through an interface's own default member; a setter with several
indexes, one Optional or a ParamArray; an Optional index on a Get and Set pair; a write through a Private Let or Set; and an indexed
Property Set in a standard module.

**The probe.** VB6 SP6, `/make` as native code and as p-code, run unelevated on the Win10 guest's console by hexide-docs. The two builds logged the same lines. A row that didn't compile was a project of its own. Each procedure logs which one ran and what it was given, so `let1,7=5` is the Let, with indexes 1 and 7, given 5.

**An interface's default member.** `IFoo` has `V`, a Variant Get and Let, as its default. Class `C1` implements it, and has a default of its own, `Own`.
`f` is declared `As IFoo` and holds a `C1`; `k1` is an object with no default.

| Statement | Result |
|---|---|
| `f = 5, f As IFoo whose V is the default` | ILetInteger5 |
| `f = "a"` | ILetStringa |
| `v = f` | String iget |
| `f = f & "!"` | ILetStringiget! |
| `Let f = 5` | ILetInteger5 |
| `c = 5, c As C1` | OwnLetInteger5 |
| `o = 5, o As Object from f` | ILetInteger5 |
| `f = k1 (an object with no default)` | **438** Object doesn't support this property or method |
| `f = c (an object with a default)` | ILetC1own |

`INone` has the same members with no default, and `IRead`'s default has only a Get:

| Statement | Result |
|---|---|
| `n1 = 5, n1 As INone` | **438** Object doesn't support this property or method |
| `v = n1` | **438** Object doesn't support this property or method |
| `rd1 = 5, rd1 As IRead` | compile error "Invalid use of property" |

**Indexes, on a class.** `O2(ByVal a, Optional ByVal b = 7)`, with Get, Let and Set. `OV(Optional ByVal a, Optional ByVal b)` holds Variants, and logs
each index's `IsMissing`. `S1(Optional ByVal a = 9)` has a Get and a Set:

| Statement | Early-bound | Late-bound |
|---|---|---|
| `O2(1) = 5` | `let1,7=5` | `let1,7=5` |
| `O2(1, 2) = 5` | `let1,2=5` | `let1,2=5` |
| `Set O2(1) = c` | `set1,7=C1` | `set1,7=C1` |
| `Set O2(1, 2) = c` | `set1,2=C1` | `set1,2=C1` |
| `OV = 5` | `letTrueTrue5` | `letTrueTrue5` |
| `OV(1) = 5` | `letFalseTrue5` | `letFalseTrue5` |
| `OV(1, 2) = 5` | `letFalseFalse5` | `letFalseFalse5` |
| `OV(, 2) = 5` | `letTrueFalse5` | `letTrueFalse5` |
| `Set S1 = c` | `set9=C1` | `set9=C1` |
| `Set S1(3) = c` | `set3=C1` | `set3=C1` |
| `Set o = S1` | `get9` | `get9` |
| `Set o = S1(3)` | `get3` | `get3` |

`PG` has a Public Get and a Private Let, and `PS` a Public Get and a Private Set:

| Statement | Early-bound | Late-bound |
|---|---|---|
| `O2 = 5` | compile error "Argument not optional" | **449** Argument not optional |
| `O2(1, 2, 3) = 5` | compile error "Wrong number of arguments or invalid property assignment" | **450** Wrong number of arguments or invalid property assignment |
| `PG = 5` | compile error "Method or data member not found" | **451** Property let procedure not defined and property get procedure did not return an object |
| `Set PS = c` | compile error "Method or data member not found" | **450** Wrong number of arguments or invalid property assignment |

**A ParamArray.**
- `Property Get P(ParamArray a())`: `P(1, 2)` ran, with `UBound(a)` 1.
- `Property Let P(ParamArray a(), ByVal v)`: `P(1, 2) = 5` ran, with `UBound(a)` 1 and `v` 5.
- `Property Let P(ByVal v, ParamArray a())`, with the ParamArray last, is a compile error "Argument not optional" at the declaration.

**A standard module's properties,** from another module. `IX(ByVal i)` and `I2(ByVal i, Optional ByVal j = 4)` have a Get and a Set, `MG` a Private Let, and `MS` a Private Set:

| Statement | Result |
|---|---|
| `Set IX(1) = c, from another module` | ixset1C1 |
| `Set M2.IX(2) = c` | ixset2C1 |
| `Set o = IX(3)` | ixget3 |
| `Set I2(1) = c` | i2set1,4C1 |
| `Set I2(1, 2) = c` | i2set1,2C1 |
| `Set IX(1) = Nothing` | ixset1Nothing |
| `MG = 5` | compile error "Variable not defined" |
| `M2.MG = 5` | compile error "Method or data member not found" |
| `Set MS = c` | compile error "Variable not defined" |
| `IX(1) = 5, whose Get returns an object with no default` | **438** Object doesn't support this property or method |
| `Set IX = c` | compile error "Argument not optional" |

**What it shows.**
- **A Let through an interface variable reaches the interface's default,** never the class's own. `o As Object`, set from `f`, stays on the
  interface too: `o = 5` called `IFoo_V`.
- **Its default is what counts, not the class's.** An interface with none is 438, though the class has one.
- **Omitted Optional indexes take their defaults in a Let and a Set as in a Get,** and `OV(, 2)` skips the first.
- **A ParamArray may come before a Let's value.** It can't come after.
- **A Private setter isn't there for another module:** a compile error early-bound. Late-bound, the Let is 451 and the Set 450.
- **An indexed Set works in a standard module,** qualified or not.
- **A setter's value may be an object** in a Let through a Variant: `f = c` passed the object, which the row reads as `C1own`.

**Measured since,** in the next section: a ParamArray Set, a named index and `Friend` setters.

### Named indexes, a Set with a ParamArray, and Friend accessors (2026-12-22, #7723, SP6)

**The probe.** VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on 2026-12-22 (hexide-docs). The two builds logged the same lines. `Two(a, Optional b = 7)` has a Get, a Let and a Set. `Fr` and `FrS` are Friend
properties of the same class.

| Statement | Early-bound | Through an Object |
|---|---|---|
| `k.Two(a:=1, b:=2) = 5`; `k.Two(b:=2, a:=1) = 5` | a 1, b 2 | the same |
| `k.Two(a:=1) = 5` | a 1, b 7 | the same |
| `Set k.Two(b:=2, a:=1) = Form1`; `v = k.Two(b:=2, a:=1)` | a 1, b 2 | the same |
| `k.Two(zz:=1) = 5` | compile error, "Named argument not found" | 448 |
| `k.Fr = 5`; `Set k.FrS = Form1`; `v = k.Fr` | works, in the same project | **438** |
| `Set q.PA(1, 2) = Form1`, `Property Set PA(ParamArray a(), ByVal v As Object)` | both indexes in `a` | the same |

### Members through an Object: one with no Let or Set, one that is hidden, and one that is not there (2026-12-23, #7910, SP6)

**The question.** Late-bound, VB6 looks for a member as the statement runs. What does each kind of statement make of a member that
can't take it: a property with only a Get, a Sub, a Private variable, a name the class doesn't have?

**The probe.** 92 statements, each alone in a Sub under `On Error Resume Next`, through `o As Object` and then through
`v As Variant`, both holding the same class. VB6 SP6 `/make`, native code and p-code, run in the Win10 guest on 2026-12-23. The two
builds agreed on every line, and so did the Object and the Variant.

**Storing where there's no Let.** `P` has only a Public Get and `PI(ByVal i As Long)` too. `Fn` and `F1(ByVal i As Long)` are Public
Functions, and `DoIt` a Public Sub. The columns are what they return. "Stored" means the returned object's default Let ran with 5.

| Statement | 7 | an object with a default property | Nothing | an object with no default | an object whose default takes an index |
|---|---|---|---|---|---|
| `o.P = 5` | 451 | stored | 438 | 438 | 449 |
| `o.P(1) = 5` | 451 | **451** | 438 | 438 | its Let runs with 1 and 5 |
| `o.PI(1) = 5` | 451 | stored | 438 | 438 | 449 |
| `o.PI = 5` | 450, not run | 450, not run | | | |
| `o.F1(1) = 5` | 451 | stored | | | |
| `o.Fn(1) = 5` | | **451** | | | **451** |
| `o.Fn = 5` | 450, not run | 450, not run | 450, not run | 450, not run | |

- **The Get or the Function runs first,** except where the table says it doesn't.
- **It runs twice** for the 438s of `o.P(1)` and `o.PI(1)`, and once for `o.P`.
- **`o.DoIt = 5` is 450,** and the Sub doesn't run.
- **An index left over goes to a property's result.** `o.P(1) = 5` reached the indexed default's Let, and `o.Fn(1) = 5` only its Get.

**The rest,** none of which ran anything unless it says so:

| Statement | Result |
|---|---|
| `o.LO = 5`, a Let and no Get | runs |
| `x = o.LO`, and `x = o.SO`, a Set and no Get | 450 |
| `o.LO`, `o.P` and `Call o.P`, as statements | 450 |
| `o.SO = 5` | 450 |
| `Set o.X = d`, X being `P`, `PI(1)`, `LO`, `DoIt`, `Fn`, `F1(1)`, or `PS`, whose Set is Private | 450 |
| `o.PG = 5`, a Public Get and a Private Let | 451; the Get ran |
| `o.PS = 5`, a Public Get returning an object with a default, and a Private Set | stored |
| `o.Fr = 5`, `x = o.Fr`, `Set o.FrS = d`, Friend accessors | 438 |
| `x = o.DoIt` | the Sub **runs**, and x is Empty |
| `o.Pub(1) = 5` and `Set o.Pub(1) = d`, `Pub` a Public Variant that is Empty | 451 |
| `o.Pub` as a statement | 438 |
| `o.PubO = 5`, a Public Object variable that is Nothing | 91 |
| a Private Sub, called or assigned | 438 |
| a Private variable, array or Const: read, stored in, `Set` or called, in every way tried | 438, and its value is kept |
| `Foo`, which the class doesn't have: read, called, `= 5` or `Set`, and each with `(1)` | 438 |
| the same, where the name is **another module's Public variable**; and `o.ModSub`, `x = o.ModFn` | 438 |
| read, called, `= 5` or `Set`, where two modules export the name | 438, and not "Ambiguous name detected" |
| `With o`: `.Foo`, `Call .Foo`, `.Foo = 5` | 438 |
| `With o`: `Call .DoIt`, `Call .Mk(1, Nothing)` | run |

**What it shows.**
- **438 means the object has no such member to show.** Private and Friend members, and other modules' names, count as not there.
- **450 means it's there, but not for this:** no accessor of that kind, or the arguments it needs weren't given.
- **451 means the Get ran, and what it returned can't take the value.**

**Not measured:** a Public variable holding an array, stored into through an index; an event's name; a member read from another
project's class.

### Storing through a Get, by what it returns (2026-12-23, #7910, `/make`, native and p-code, SP6)

**The question.** `x.P = 5`, where `P` has a Get and no Let, runs the Get and stores in what it returns. What does each kind of
result do with the value, and does it matter whether `x` is declared as the class or `As Object`?

**The probe.** 242 statements, each alone in a Sub under `On Error Resume Next`, or in a project of its own where VB6 wouldn't compile
it. `P` and `PI(ByVal i As Long)` are Variant Gets, `PO` one `As Object`, and `Fn` and `F1(ByVal i As Long)` Variant Functions. Both
builds agreed on every line, and so did `As Object` and `As Variant`.

| What the Get returns | early-bound, `x As C1` | late-bound |
|---|---|---|
| 7 | 424 | 451 |
| Nothing | 91 | 438 |
| an object with no default member | 438 | 438 |
| one whose default has a Public Let | stored | stored |
| one whose default has a Get, and its Let is Private, Friend or missing | the default's Get runs, then 451 | the same |
| one whose default needs an index | 449 | 449 |
| one whose default is a Public variable | stored | stored |
| one that implements `IFoo` and has a default of its own | its own takes the value | the same |

`x.P = 5`, `x.PO = 5`, `x.PI(1) = 5` and `x.F1(1) = 5` all go by that table. So does `x.Fn = 5` early-bound. **Late-bound, `o.Fn = 5` is
450 and `Fn` doesn't run.**

**With an index the Get doesn't take,** `x.P(1) = 5`, or `x.Fn(1) = 5`:

| What the Get returns | early-bound | late-bound |
|---|---|---|
| 7 | **13** | 451 |
| Nothing | 91 | 438 |
| an object with no default member | 438 | 438 |
| one whose default needs an index, and has a Let | its Let runs with 1 and 5 | the same for a Get. **For a Function, the default's Get runs, then 451** |
| any other default | its Get runs, then 451 | the same |

**Where the result has a type,** `Property Get PD() As DLet`, or a Function:

| Statement, early-bound | Result |
|---|---|
| `x.PD = 5`; an interface, `PF As IFoo` | the class's default takes it; the interface's does, not the object's own |
| the default's Let is Friend | stored. Late-bound it's 451 |
| the default's Let is Private | its Get runs, then 451 |
| the default has no Let | compile error, "Invalid use of property" |
| the default needs an index, and none is given | compile error, "Argument not optional" |
| `x.PD(1) = 5`, a default with no index | its Get runs, then **13**. Late-bound it's 451 |
| `x.PL = 5` and `x.PL(1) = 5`, `PL As Long` | compile error, "Can't assign to read-only property" |
| `x.FL = 5`, a Function `As Long` | compile error, "Function call on left-hand side of assignment must return Variant or Object" |

**Other members, early-bound:**

| Statement | Compile error |
|---|---|
| `x.DoIt = 5`, `Set x.DoIt = d`, a Sub | "Expected Function or variable" |
| `x.PI = 5`, with its index left out; `x.Mk(1) = 5`, a Sub that takes two | "Argument not optional" |
| `x.SO = 5`, a Set and nothing else; `x = x.LO`, a Let and nothing else | "Invalid use of property" |
| `x.Foo(1) = 5`, `Set x.Foo(1) = d`, `Set x.App = d`, none of them members | "Method or data member not found" |

**`Set x.M = d`, early-bound, where `M` has no Property Set:**

| `M` | Result |
|---|---|
| a Get or a Function returning a Variant or an Object | it runs. 450 if it returned an object, and **424** if it returned Empty |
| anything with another type, or only a Let | compile error, "Invalid use of property" |

Late-bound it's 450, and nothing runs.

**Late-bound, by the number of arguments:** too few are 449 and too many 450, and nothing runs.

**What it shows.** The first step is early- or late-bound, as `x` is. The second, into a Variant or an Object result, is always late-bound:
that's why a Friend or a missing Let is 451 there, whatever `x` is.

### A required index left out by name, and a ParamArray after the value (2026-12-24, #7580, `/make`, native and p-code, SP6)

`Two(ByVal a, Optional ByVal b)` has a Get and a Let, and `Side()` logs that it ran (hexide-docs, on the Win10 guest). Each compile error is a project of its own.

| Written | VB6 |
|---|---|
| `k.Two(b:=Side()) = 5`, `k As K2` | compile error "Argument not optional" |
| the same, `k As Object` | `Side` runs, then **450** "Wrong number of arguments or invalid property assignment" |
| `Property Set P(ByVal v As Object, ParamArray a())`, in a module | compile error "Syntax error" |
| `Property Let P(ByVal v As Variant, ParamArray a())`, in a module | compile error "Syntax error" |
| `Property Set P(ParamArray a(), ByVal v As Object)`, in a module | builds |
