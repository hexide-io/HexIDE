## Another module's Public names, bare (2026-10-14, #880)

Can one standard module name another's Public variable or Const without its module's name in front, and where does
that stop? Each row below is its own project, built with `/make` and run, native and p-code agreeing on every one; a
row that does not compile is its own project because `/make` stops at the first error. Sub Main in Module1 is the
startup unless the row says otherwise, and Module1 holds the logger `L`. Module2 holds `Public G As Long`,
`Public Const M = 3` and `Global G2 As Integer` unless the row gives it something else.

| Module1 does | VB6 |
|---|---|
| `Init2` (Module2 sets `G = 5`, `G2 = 6`), then `TypeName(G) & " " & G & " " & TypeName(M) & " " & M & " " & G2` | `Long 5 Integer 3 6` |
| `G = 7`, then `Module2.G` | `7` |
| `Bump G`, Module1's `Sub Bump(n As Long)` adding 1, then Module2's `Show2()` returning `CStr(G)` | `8` |
| `Option Explicit` in Module1, then `M & " " & G & " " & G2` | `3 5 6` |
| Module2's `Private P As Long`, `Dim D As Long` and `Private Const PC = 9`, set by Module2: `TypeName` of each, bare | `Empty Empty Empty` |
| `Option Explicit`, then `L P` with Module2's `Private P` | does not compile: "Variable not defined" |
| `L X`, with `Public X As Long` in both Module2 and Module3 | does not compile: "Ambiguous name detected: X" |
| the same two `Public X`, set qualified and read `Module2.X & " " & Module3.X`; then Module2's own `L "own " & X` | `1 2`, then `own 1` |
| Module1's own `Dim X As Long` set to 1, Module2's `Public X` to 2: `X & " " & Module2.X` in Module1 | `1 2` |
| `L X`, with Module2's `Public X As Long` and Module3's `Public Sub X()` | does not compile: "Ambiguous name detected: X" |
| `L F`, with Module2's `Public F As Long` and Module3's `Public Function F() As Long` | does not compile: "Ambiguous name detected: F" |
| a Function of Module1's returning bare `X`, with Module2's `Public X As Long` and Module3's `Public Property Get X() As Long` (2026-11-16, #3359) | does not compile: "Ambiguous name detected: X" |
| the same with Module3's `Public Property Let X` alone, and no Get (#3359) | does not compile: "Ambiguous name detected: X" |
| the same variable and Property Get, read qualified as `Module2.X & "/" & Module3.X` (#3359) | `1/2` |
| Module3's `Public Property Get X` alone, with no variable of the name: bare `X` (#3359) | `2` |
| `vbCancel & " " & TypeName(vbCancel)`, with Module2's `Public Const vbCancel = 42` | `42 Integer` |
| Class1's `GetG = G`, then its `G = 11`, then `Module2.G` from Module1 | `5`, then `11` |
| Form1 as the startup: Load's `L G & " " & M`, then `G = 4` and `L Module2.G` | `0 3`, then `4` |
| Module1's module-level `Const A = M + 1` and `Dim d(M) As Long`, Module1 listed first: `A & " " & UBound(d)` | `4 3` |
| Module1's own `Function V() As String` returning "own fn", with Module2's `Public V As String`: `L V` | `own fn` |
| Module2's `Public A() As Long`: `ReDim A(4)`, `A(2) = 9`, then `UBound(Module2.A) & " " & Module2.A(2) & " " & A(2)` | `4 9 9` |
| Module2's `Public C As Collection`: `Set C = New Collection`, `C.Add 1`, then `Module2.C.Count & " " & C.Count` | `1 1` |
| Module2's `Public P As PT`, a Public Type with `X As Long`: `P.X = 3`, then `Module2.P.X & " " & P.X` | `3 3` |
| `M = 5` with Module2's `Public Const M = 3` | does not compile: "Assignment to constant not permitted" |
| a procedure's `Dim G As String` set to "local", with Module2's `Public G`: `G & " " & Module2.G` | `local 0` |

What these show:
- **A standard module's Public names are the project's.** A Public variable, a Public Const and a `Global` are read,
  written and passed ByRef bare from another module, with or without Option Explicit, and from a class's code and a
  form's. The obvious alternative, that only procedures cross modules bare, is what HexIDE did; it read each as Empty.
- **Private stays private.** A `Private` variable, a module-level `Dim` and a `Private Const` are each a new variable
  bare from another module, and "Variable not defined" under Option Explicit.
- **The module's own names come first:** its own module-level variable, its own Function, and a procedure's local.
  In a form, the form's own members come before them too (L2, *A form as an object*).
- **A clash is an error only where it is used.** Two modules exporting `X` compile, each reads its own, and qualified
  reads work; only the bare use from a third module is "Ambiguous name detected". A Public variable beside another
  module's Public Sub, Function or Property of the same name is ambiguous in the same way, so variables and procedures share one
  namespace here. A Property counts whether it has a Get or only a Let (#3359), and the qualified reads still work.
- **The project comes before the library** at run time as in a bound: `vbCancel` is Module2's 42.
- **A store into another module's Public Const** is refused as one into the module's own is.

### HexIDE

Before #880, a name a module did not declare itself was looked for only among other modules' Public procedures, so
every row that reads or writes another module's variable or Const bare read Empty, or was "Variable not defined" under
Option Explicit; the Const store made a new variable; a bound or Const naming one was refused naming #880.

Since #880, each module sees the other standard modules' Public variables and Consts bare, behind its own names. The
table is collected from the pre-pass's lists of each module's Public names (`ProjectNames`), and a name is resolved to
its slot only when the walk reads it. Every row above matches, #3359's two Property rows since that issue was fixed, and each is pinned in `PublicNamesAcrossModulesTests`,
`FormInstanceTests`, `ModuleLevelArrayBoundTests` and `ConstStoreTests`, with three rows changed in shape because of
gaps there were elsewhere, all fixed since (#1006, #965 and #1471): the probes that stored through a qualifier (`Module2.X = 1`) have each module store its own, because a
qualified store raised 424 (#1006); `Module2.A(2)` is read through a Function of Module2's, because that read the whole
array (#965); and the Collection row uses a class, because HexIDE couldn't create a Collection with `New` (#1471).

Since #893, a module-level Const or bound initialises a referenced Const's module on demand, in either list order,
and refuses module cycles with VB6's message. Another module's Public Enum member, bare, is read since #889 (*Another module's Enum members, bare*).

### A variable written with its module's name, passed ByRef (2026-12-23, #7920, `/make`, native and p-code, SP6)

**The question.** `Bump G` changes another module's `G`. Does `Bump Module2.G`, or does the module's name make it a value?

**The probe.** Module2 has `Public G As Long`, a Variant, a String, a Type, an array of the Type, an array and an object
variable. Each row sets the target to 7, passes it to a procedure with a ByRef parameter that adds 1, and reads it back. Both builds logged the same.

| Passed ByRef | Afterwards |
|---|---|
| `Bump Module2.G`, `Call Bump(Module2.G)`, `Bump Module2.G&` | 8 |
| `Bump Probe.Module2.G` and `Bump Probe.G`, with the project's name | 8 |
| `Bump Module1.Own`, naming the calling module; `Bump Module2.G`, called inside Module2 | 8 |
| `x = Twice(Module2.G)`, which doubles its argument | 14, and `x` is 14 |
| a ByRef Variant parameter given `Module2.G`, or the Variant `Module2.V` | 8 |
| `Tag Module2.S`, a String that gets a `!` | `a!` |
| `Bump Module2.R.X`, `Bump Module2.R.Inner.Y`, `Bump Module2.R.A(1)`; the whole Type, `Fill Module2.R` | 8 |
| `Bump Module2.A(1)`, `Bump Module2.U(1).X`, and the last with `Probe.` in front | 8 |
| `Grow Module2.A` and `Grow Module2.A()`, which `ReDim Preserve` the array | one element longer each time |
| `Swap Module2.O`, which sets its parameter to a new object | the new object |

| Passed as a copy | Afterwards |
|---|---|
| `Bump Form2.X`, `Bump Probe.Form2.X`, `Bump f.X`, `BumpVariant o.X`: a form's Public variable | 7 |
| `Bump c.G`, `BumpVariant o.G`, `Bump Module2.O.G`: a class's Public variable | 7 |
| `Bump (Module2.G)`, `Bump Module2.G + 0` | 7 |
| `Bump Module2.K`, a Public Const; `Bump Module2.Prop`, a Property Get; `Bump Module2.Func`, a Function | unchanged |

- **A standard module's name changes nothing.** The variable goes in by reference, however deep the path below it is.
- **A form's or a class's Public variable is a property to its callers,** so it goes in as a copy, by any route.
- **It's one variable while the procedure runs.** `See Module2.G` stores 40 in its parameter and reads 40 back from
  `Module2.G`. It then stores 41 in `Module2.G`, and the parameter reads 41. A procedure that stores 50 and then raises an error
  leaves 50.
- **A subscript is evaluated once:** `Bump Module2.A(NextIndex())` calls `NextIndex` once.
- **`BumpInteger Module2.V`, a Variant for an Integer parameter,** is the compile error "ByRef argument type mismatch", as for the
  bare name.

HexIDE passed a copy in every row of the first table until [#7920](https://github.com/hexide-io/HexIDE/issues/7920).

### A bare name that a library constant has too (2026-12-23, #7925, `/make`, native and p-code, SP6)

**The question.** The page above found a project's Const `vbCancel` read before the library's. Is that so for a procedure, and
which of the project's own names wins?

**The probe.** Each name below is a constant in VBA, VBRUN or OLE Automation, and the project declares something else by it.
Every declaration returns or holds a value of its own, so the answer says which was read. Both builds logged the same.

| The project declares | A bare read gives |
|---|---|
| a Function in this module, Public or Private, or one whose arguments are all Optional | the Function's result |
| a `Private Declare Function` in this module, with no arguments | the Declare's result |
| a Property Get in this module | the property |
| a class's Property Get `Color`, Function `Checked` or Private variable `Gray`, read inside the class | the class's own |
| this module's Private Const, variable or Enum member | this module's |
| another standard module's Public Function, Property Get, Const, variable or Enum member | that module's |
| another module's Private Function or Const | **the library's** |
| a form's Public Function, read from a standard module | **the library's** |

| And in a procedure | A bare read gives |
|---|---|
| a local variable, a local Const or a parameter, with a Function of that name in the module | the local one |
| a local Const, with a Function of that name in another module | the local one |

It's the same in an expression (`vbRed + 1`), as an argument (`Hex(vbRed)`), in a comparison and as a `Case`.

- **So the library comes last,** after every name the project can reach bare.
- **`vbRed()` and `vbRed` are the same call.** In HexIDE they differed: the first called the Function, and the second read the
  constant ([#7925](https://github.com/hexide-io/HexIDE/issues/7925)).

**Not measured:** a Sub, or a Function with a required argument, that has a constant's name. For an Enum member's value, the same
clash is an error or the library's constant:
[what an Enum member's value may name](what-an-enum-members-value-and-a-types-bounds-may-name.md).
