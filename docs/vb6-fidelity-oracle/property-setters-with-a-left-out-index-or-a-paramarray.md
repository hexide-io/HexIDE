# A Property Let's and Set's index left out, a ParamArray before the value, and accessors that aren't there

## An index left out, in a class, a form and a module (2026-12-26, #7580, `/make`, native and p-code, SP6)

**The question.** Earlier rows had one Optional index, on an accessor without a Get beside a Set. What of several, of named ones, of a Set with a Get, and of a form's
and a module's own property?

**The rule: what's left out takes its default, or is Missing, and the value always goes to the last parameter.** 303 statements, in a class early- and late-bound, a form's and a
module's own property, with the module's name and bare, in a `With` and through `CallByName`. A form and a module do exactly what a class does. Both builds logged the same.

These are the parameters before the value. A and L are declared with a Get and a Let, G and H with a Get and a Set, and the others have only a Let or a Set:

| Property | Its indexes |
|---|---|
| Let A | `ByVal k As String, Optional ByVal dd As Variant = "x"` |
| Let B | `ByVal k As String, Optional ByVal dd As Variant` |
| Let C | `Optional ByVal k As Variant = 1, Optional ByVal dd As Variant = 2` |
| Let D | `ByVal k As String, Optional ByVal dd As Long = 7` |
| Let E | `ByVal k As String, Optional dd As String, Optional ByVal ee As Boolean = True` |
| Set S | `ByVal k As String, Optional ByVal dd As Variant = "x"` |
| Set R | `ByVal k As String, Optional ByVal dd As Variant, Optional ByVal ee As Long = 4` |

| Statement | Early-bound | Late-bound, where it differs |
|---|---|---|
| `A("p") = 5` | Let A k=p dd=x v=5 |  |
| `A("p", "q") = 5` | Let A k=p dd=q v=5 |  |
| `A("p", ) = 5` | doesn't compile: "Syntax error" |  |
| `A("p", dd:="z") = 5` | Let A k=p dd=z v=5 |  |
| `A(k:="p") = 5` | Let A k=p dd=x v=5 |  |
| `A(dd:="z", k:="p") = 5` | Let A k=p dd=z v=5 |  |
| `A = 5` | doesn't compile: "Argument not optional" | error 449 |
| `A() = 5` | doesn't compile: "Argument not optional" | error 449 |
| `A("p", 1, 2) = 5` | doesn't compile: "Wrong number of arguments or invalid property assignment" | error 450 |
| `B("p") = 5` | Let B k=p dd=missing v=5 |  |
| `B("p", 2) = 5` | Let B k=p dd=2 v=5 |  |
| `C = 5` | Let C k=1 dd=2 v=5 |  |
| `C() = 5` | Let C k=1 dd=2 v=5 |  |
| `C(8) = 5` | Let C k=8 dd=2 v=5 |  |
| `C(, 9) = 5` | Let C k=1 dd=9 v=5 |  |
| `C(8, 9) = 5` | Let C k=8 dd=9 v=5 |  |
| `D("p") = 5` | Let D k=p dd=7 v=5 |  |
| `D("p", "12") = 5` | Let D k=p dd=12 v=5 |  |
| `D("p", "no") = 5` | error 13 |  |
| `E("p") = 5` | Let E k=p dd= ee=True v=5 |  |
| `E("p", "q") = 5` | Let E k=p dd=q ee=True v=5 |  |
| `E("p", , False) = 5` | Let E k=p dd= ee=False v=5 |  |
| `Set S("p") = kk` | Set S k=p dd=x k |  |
| `Set S("p", 3) = kk` | Set S k=p dd=3 k |  |
| `Set R("p") = kk` | Set R k=p dd=missing ee=4 k |  |
| `Set R("p", 1) = kk` | Set R k=p dd=1 ee=4 k |  |
| `Set R("p", , 9) = kk` | Set R k=p dd=missing ee=9 k |  |
| `A("p") = kk` | error 438 |  |
| `r = A("p")` | Get A k=p dd=x |  |
| `A("p") = A("p") + 1` | Get A k=p dd=x; Let A k=p dd=x v=4 |  |

**A Set beside a Get, and a required index alone.** G is declared as A is, `H(Optional ByVal k As Long = 3)`, `N(ByVal k As String)`, `L` as D, `Q` as H, `U(ByVal k As String)` with a ByRef value, and
`W(ByRef k As Variant, Optional ByRef dd As Variant)`:

| Statement | Early-bound | Late-bound, where it differs |
|---|---|---|
| `Set G("p") = kk` | Set G k=p dd=x k |  |
| `Set G("p", "q") = kk` | Set G k=p dd=q k |  |
| `Set G(dd:="z", k:="p") = kk` | Set G k=p dd=z k |  |
| `Set G = kk` | doesn't compile: "Argument not optional" | error 449 |
| `Set G("p", 1, 2) = kk` | doesn't compile: "Wrong number of arguments or invalid property assignment" | error 450 |
| `Set H = kk` | Set H k=3 k |  |
| `Set H() = kk` | Set H k=3 k |  |
| `Set H(5) = kk` | Set H k=5 k |  |
| `Set N("p") = kk` | Set N k=p k |  |
| `Set N = kk` | doesn't compile: "Argument not optional" | error 449 |
| `Set G("p") = Nothing` | Set G k=p dd=x Nothing |  |
| `Set r = G("p")` | Get G k=p dd=x |  |
| `Set r = H` | Get H k=3 |  |
| `L("p") = 5` | Let L k=p dd=7 v=5 |  |
| `L("p", 9) = 5` | Let L k=p dd=9 v=5 |  |
| `L("p", 9, 9) = 5` | doesn't compile: "Wrong number of arguments or invalid property assignment" | error 450 |
| `L = 5` | doesn't compile: "Argument not optional" | error 449 |
| `Q = 5` | Let Q k=3 v=5 |  |
| `Q(4) = 5` | Let Q k=4 v=5 |  |
| `Q() = 5` | Let Q k=3 v=5 |  |
| `Q(4, 4) = 5` | doesn't compile: "Wrong number of arguments or invalid property assignment" | error 450 |
| `r = 5: U("p") = r: "      r is " & r` | Let U k=p v=5; r is 5 |  |
| `r = 5: W(r) = 6: "      r is " & r` | Let W k=5 dd=missing v=6; r is changed |  |
| `r = 5: s = 7: W(r, s) = 6: "      r is " & r & ", s is " & s` | Let W k=5 dd=7 v=6; r is changed, s is changed too |  |
| `L("p") = L("p") + 1` | Get L k=p dd=7; Let L k=p dd=7 v=4 |  |
| `L("p") = "text"` | Let L k=p dd=7 v=text |  |
| `L(Null) = 5` | error 94 | error 13 |
| `L("p", Null) = 5` | error 94 | error 13 |

A bare `Set R("p") = kk` in the module above isn't among them: `R` was a variable there too, and its rows are left out.

## A ParamArray before the value (2026-12-26, #7580, `/make`, native and p-code, SP6)

`Property Let PL(ParamArray a(), ByVal v As Variant)` and `Property Set PS(ParamArray a(), ByVal v As Object)` build, and so does
`Property Let PF(ByVal k As String, ParamArray a(), ByVal v As Variant)`. PL's body stores into `a(0)` and `a(1)` at its end.

| Statement | Early-bound | Late-bound, where it differs |
|---|---|---|
| `PL(1, 2) = 5` | Let PL 0..1 1 2 v=5 |  |
| `PL(1) = 5` | Let PL 0..0 1 v=5 |  |
| `PL = 5` | Let PL 0..-1 v=5 |  |
| `PL() = 5` | Let PL 0..-1 v=5 |  |
| `PL(1, , 3) = 5` | Let PL 0..2 1 missing 3 v=5 |  |
| `r = 1: s = "b": PL(r, s) = 5` | Let PL 0..1 1 b v=5; changed changed too |  |
| `r = 1: PL((r)) = 5` | Let PL 0..0 1 v=5; 1 |  |
| `n = 1: PL(n) = 5` | Let PL 0..0 1 v=5; 1; error 13 |  |
| `PL(1, 2) = PL(1, 2, 3) + 1` | Get PL 0..2; Let PL 0..1 1 2 v=4 |  |
| `Set PS(1, 2) = kk` | Set PS 0..1 k |  |
| `Set PS = kk` | Set PS 0..-1 k |  |
| `PF("p") = 5` | Let PF k=p 0..-1 v=5 |  |
| `PF("p", 1, 2) = 5` | Let PF k=p 0..1 v=5 |  |
| `PF = 5` | doesn't compile: "Argument not optional" | error 449 |
| `PL(k:=1) = 5` | doesn't compile: "Argument in ParamArray may not be named" | error 448 |

- **The array shares the caller's variables,** as one at the end of a Sub does: a Variant is changed, a Long given a text raises 13, and `(r)` is a copy.
- **No argument may be named where there's a ParamArray,** not even another parameter's: `PF(k:="p") = 5`, `r = PG(k:="p")` and the Sub's `PS k:="p"` don't compile, "Argument in ParamArray may not be named", also
  through a module's name. Late-bound, they're 446.
- **A module's property, a `With` and `CallByName`** do the same.
- **It has to stand before the value.** The [earlier rows](indexed-property-get-let-and-set-on-a-class.md) have `Property Let P(ByVal v, ParamArray a())`, a syntax error.

## A Private accessor beside a Public one (2026-12-26, #7580, `/make`, native and p-code, SP6)

GP has a Public Get and a Private Let, GS a Public Get and a Private Set, and GG a Private Get and a Public Let. None of the modules has `Option Explicit`.

| Statement | `k.`, declared as the class, and `M2.`, the module's name | Late-bound | Bare, for a property of another module |
|---|---|---|---|
| `GP = 5` | doesn't compile: "Method or data member not found" | Get GP; error 451 | no error |
| `GP = kk` | doesn't compile: "Method or data member not found" | Get GP; error 451 | error 438 |
| `Set GS = kk` | doesn't compile: "Method or data member not found" | error 450 | no error |
| `r = GG` | doesn't compile: "Method or data member not found" | error 450 | no error |
| `GG = 5` | Let GG 5 | Let GG 5 | Let GG 5 |
| `GP(1) = 5` | doesn't compile: "Method or data member not found" | Get GP; error 451 | doesn't compile: "Sub or Function not defined" |

- **Bare, the name isn't the property at all then:** `GP = 5` makes a variable of the code's own, as any new name does. With `Option Explicit`, earlier rows have "Variable not defined".
- **Late-bound, a Private Let sends the statement to the Get,** which runs, and what it gives isn't an object: 451.
- **A form's are the same:** `Form1.` and `f.`, with `f As Form1`, as in the first column of answers, and `o.`, with `o As Object`, as in the second.
- **Inside the class, only the bare name reaches it:** `GP = 5` and `Set GS = Me` run the Private accessor. `Me.GP = 5`, `other.GP = 5` with a parameter of the same class, `Set Me.GS = Me` and
  `Me.GG` are "Method or data member not found".

## An interface's default member, by where the reference is kept (2026-12-24, #7580, `/make`, native and p-code, SP6)

**The question.** IFoo's default member is a Variant Get and Let, `V`. C1 implements it, and its own default member gives "own". What does the class's `IFoo_V` get from `= c`, with `c As C1`, where the
reference is kept in a variable, a Type's field, an array or an object?

| The reference, `As IFoo` | `= c` gives the Let | `= 5` | Read as a value |
|---|---|---|---|
| a variable; a Type's field, also as `.f` in a `With`; an element of an array, fixed or dynamic; a module's variable, `gf` and `M.gf` | the C1 object | Integer 5 | what `IFoo_V` returns |
| a class's Public field, `k.F` | the String "own", C1's own default | Integer 5 | not run |

The reference itself stays: `TypeName` is C1 afterwards.

- **An interface without a default member is 438,** to store into and to read, though C1 has one: `a(0) = 5` with `a(0) As IBar`. The element keeps its object.
- **An interface that declares only a Get has no Let,** whatever the class adds: with `V As Variant` read-only and an extra `Private Property Let IRd_V` in the class, `x.V = 7` is 424, and the extra
  Let doesn't run.

**Where the interface declares its member as a public variable,** `Public V As Variant` with `Attribute V.VB_VarUserMemId = 0`, C1 has a Get, a Let and a Set for it (2026-12-26):

| Statement | What happens |
|---|---|
| `f = 5`; `f = c`; `f = q`, with q an object without a default member | `IFoo_V`'s Let gets an Integer, the C1, the q |
| the same for `a(0)`, `h.f` and `.f` | the same |
| `f = (c)`; `k.F = c`, a class's Public field | the Let gets the String "own" |
| `f.V = 5`; `Set f.V = c`; `v = f.V`; `f & "!"` | the Let, the Set and the Get run |
| `i = c`, with `i As New IFoo`, the interface's own object | its variable takes the String "own" |
| `i = q` | 438, and the variable stays Empty |

So the same statement gives the class's Let the object, and the interface's own variable the object's value.

**What a Function or a Property Get returns as the interface** takes a value as a variable does: `F() = c`, `F = c`, `M.F() = c`, `k.Got = c` and `k.F() = c`, also with `k As Object`, give the Let the C1
object, and `v = F()` and `F() & "!"` run the interface's Get. Returned as an interface without a default member, all of them are 438 (72 statements, 2026-12-26).

**With an index, the interface's default member counts too** (2026-12-26). C1's own default member has an Optional index, and never runs:

| `x`'s interface has | `x(1) = 5` | `v = x(1)` | `x(1) = h`, h with a default member | `Set x(1) = h` |
|---|---|---|---|---|
| no default member, or an `Item` with an index that isn't the default | 438 | 438 | 438, h isn't read | 438 |
| a Function as its default member | the Function runs, 424 | "fn" | the Function runs, 424 | the Function runs, 424 |
| a Property Get and Let with an index | the Let gets 1 and an Integer | the Get's value | the Let gets 1 and h itself | the Get runs, 424 |

**Where an interface without a default member is asked for a value,** and its class has one:

| Statement, `x As IBar` | What happens |
|---|---|
| `r = (x)`, `r = x & ""`, `r = CStr(x)`, `r = Len(x)`, `r = Format(x)`, `r = -x`, `r = (x = 5)`, `If x Then`, `TakeS x`, `TakeS (x)`, `TakeV (x)`, `h.f = 5` and `r = h.f`, f a Type's field | 438 |
| `IsEmpty(x)`, `IsNull(x)`, `IsNumeric(x)`, `IsDate(x)`, `IsArray(x)`, `IsError(x)` | False |
| `IsObject(x)`, `VarType(x)`, `TypeName(x)` | True, 9, "C1" |

With a default member that gives 12, `VarType(x)` is 2, `IsNumeric(x)` True and `(x)` 12, and the interface's Get runs for each.

## A store into a Collection's item, by where the Collection is kept (2026-12-26, #7580, `/make`, native and p-code, SP6)

74 statements: 5, an object without a default member, one with, and Nothing, given to an item that's there, one that isn't and one by its key.

| The Collection is in | `= x` | `Set … = x` |
|---|---|---|
| something declared As Collection: `c(1)`, `ca(0)(1)` with `ca(1) As Collection` | 424 | 424 |
| something As Object: `o(1)`, `oa(0)(1)` | 451 | 438 |
| a Variant: `vc(1)`, `va(0)(1)`, `F()(1)` and a ParamArray's `a(0)(1)` | 438 | 438 |

- **x isn't read,** not even for its default member, and the last index is worked out once.
- **HexIDE's difference:** with the word `Nothing` on the right of a plain `=`, it's 91.

## A default Let with an Optional index, late-bound (2026-12-26, #7580, `/make`, native and p-code, SP6)

`o = h` gives the Let the object h itself, unread, whether its default Let has no index, one Optional index or two: `Let V(Optional i = 4, ByVal q)` gets 4 and h. The same with an object without a default member, and declared as
the class. With a required index it's 449 late-bound, h isn't read either, and declared as the class it doesn't compile: "Argument not optional".

Measured by another session on the 24th, but for what's dated the 26th. What an interface's reference does in a variable `As Object` was measured with it and belongs to #7865.

**The probes.** Four console-less Sub Main programs. A statement VB6 didn't compile was taken out, one at a time, and noted.
