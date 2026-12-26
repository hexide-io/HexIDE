## What a Function's object result hands on (2026-12-25, #174, #8795, `/make`, native and p-code, SP6)

**The probe.** VB6 SP6 `/make`, each EXE run on the Win10 guest on 2026-12-25 (hexide-vb6). 64 uses of `G()`: a Function `As Object`, `As Variant` and `As` three classes, and a Property Get `As Object`. Each gives Nothing, an object without a default member, one whose default is 5, or a Collection. 1,194 rows, and 28 more programs with 15 operators each. Native code and p-code agree, but for one thing under `Select Case`.

**A result counts as what the Function is declared as, just like a variable.** A Function and a Property Get don't differ, and `As` a class answers like `As Object`.

**Beside an operator,** the four columns are what `G()` gives: Nothing; an object whose default is 5; one whose default gives another object with the default 5; one whose default gives Nothing.

| `As Object` or a class | Nothing | 5 | object with 5 | Nothing inside |
|---|---|---|---|---|
| `G() + 1`, `G() & ""`, `G() And 1`, `-G()`, `Not G()` | **91** | 6, "5", 1, -5, -6 | the same | 13 |
| `G() = 5`, `G() < 9`, `CLng(G())`, `Len(G())` | 91 | True, True, 5, 1 | the same | 91 |
| `G() Like "a"` | 91 | False | False | 91 |
| `G() = G()` | 91 | True | True | 91 |

| `As Variant` | Nothing | 5 | object with 5 | Nothing inside |
|---|---|---|---|---|
| `G() + 1`, `G() & ""`, `G() And 1`, `-G()`, `Not G()` | **13** | as above | **13** | 13 |
| `G() = 5`, `G() < 9`, `CLng(G())` | 91 | as above | as above | 91 |
| `Len(G())` | 91 | 1 | 1 | **13** |
| `G() Like "a"` | 91 | False | False | **13** |
| `G() = G()` | 91 | True | **13** | **13** |

**Everywhere else `As Object` and `As Variant` are the same,** but for the call in parentheses:

| | Nothing | no default member | default 5 | a Collection |
|---|---|---|---|---|
| `Set v = G()`, `Array(G())`, `IIf(True, G(), 1)`, `Choose(1, G())`, `c.Add G()`; an argument `As Object` or `As Variant`, ByVal, ByRef or late bound | Nothing | the object | the object | the Collection |
| `Set x = G()` or an argument, `x` of another class | Nothing | **13** | **13** | **13** |
| `v = G()`, `v(1) = G()`, `CStr(G())`, `s = G()`, `n = G()` | 91 | 438 | 5 | **450** |
| **`F (G())`, `TypeName((G()))`, `As Object`** | **91** | **438** | **5;** 424 for a parameter `As Object` | **450** |
| **the same, `As Variant`** | the object | the object | the object | the Collection |
| `IsObject(G())` | True | True | True | True |
| `VarType(G())`, `IsNumeric(G())` | 9, False | 9, False | **2, True** | 9, False |
| `IsEmpty(G())`, `IsNull(G())`, `IsArray(G())` | False | False | False | False |
| `TypeOf G() Is Pe` | **91** | True or False | | |
| `If G() Then`, `Do While G()` | 91 | 438 | taken | 450 |
| `Select Case G()` | 91 | 438 | `Case 5` | 450 |
| `For Each x In G()` | 92 | 92 | 92 | its items |
| `G()("k1")`, `G()(1)`, `G()!k1` | 91 | 438 | **451** | the item |
| `G().Name`, `With G()` | 91 | the member, or 438 | | |
| `G()` as a statement, `Call G` | runs | runs | runs | runs |

- **`IsEmpty`, `IsNull`, `IsArray`, `IsNumeric` and `VarType` read the default member,** `TypeName` and `IsObject` don't.
- **A failed `r = G()` empties a Variant:** under `On Error Resume Next`, after 438, 91 or 450, `r` is Empty, whatever it held before; so are an array's element and a Type's field. A typed `r` keeps its value, and so does a Variant after `r = o`, a variable in place of the call.
- **Under `On Error Resume Next`** an error in `If G() Then` takes the Then part, and one in `Do While G()` runs the body. After one in `Select Case G()`, native code went into `Case Else`, and p-code behind the block.

**HexIDE** at `6b3fbd8ec` has 1,107 of the 1,194 rows right. The others are mostly the call in parentheses, an argument of another class (#8229), `TypeOf` on Nothing, and an index on Nothing.
