## Members qualified by the project's name (2026-12-12, #6866, `/make`, native and p-code, SP6)

**The question.** [Module scope for Types and Enums](module-scope-for-types-and-enums.md) measured that a value can be
qualified by the project's name, as in `Project1.Module1.MyEnum.Foo` and a bare `Project1.Foo`. #6866 found that
`P.Module2.Bar .Objs(0).Value`, a statement call qualified by the project's name, runs in VB6 and stops HexIDE's
interpreter. It asks what VB6 does with each other use of the qualifier: a call outside a `With`, a function, a
variable read and assigned, a constant, a procedure with no module named, a wrong project name, and a class.

**The probe.**
- **Build:** VB6 SP6 (VB6.EXE 6.00.9782), `/make`, native code and p-code, on a clone of the oracle VM. Each row is a
  project of its own, and each EXE that built ran in the guest's session 0.
- **The project is named `P`.** `Module2` declares `Public Value As Long`, `Public Const C As Long = 5`,
  `Public Sub Bar(ByVal a As Long)` and `Public Function Fn(ByVal n As Long) As Long`, which returns 100 + n. `Bar`
  and `Fn` log what they were passed. `Class1` declares `Public N As Long`.
- **`Sub Main`,** in `Module1`, sets `Module2.Value` to 9, then runs the row's statement and logs what it saw.

**Every row gave the same answer in native code and p-code.**

| Statement | vb6.exe | It logged |
|---|---|---|
| `P.Module2.Bar 7` | builds | `Bar 7` |
| `Call P.Module2.Bar(7)` | builds | `Bar 7` |
| `x = P.Module2.Fn(2)`, `x` a Variant | builds | `Fn 2`, then `x` is 102, a Long |
| `P.Module2.Fn 3`, a function called as a statement | builds | `Fn 3` |
| `x = P.Module2.Value` | builds | 9, a Long |
| `P.Module2.Value = 11` | builds | `Module2.Value` reads 11 |
| `x = P.Module2.C` | builds | 5, a Long |
| `P.Bar 7`, with no module named | builds | `Bar 7` |
| `x = P.Fn(4)`, with no module named | builds | `Fn 4`, then 104 |
| `Dim o As P.Class1`, then `Set o = New P.Class1` | builds | `TypeName(o)` is `Class1` |
| `Q.Module2.Bar 7`, where no project is named `Q` | **Compile error: "Variable not defined"** | |
| `Dim P As Long`, then `P.Module2.Bar 7` | **Compile error: "Invalid qualifier"** | |

**So the project's name qualifies everything a module's name qualifies,** and stands in front of a module's name or in
place of it: calls, functions, variables in both directions, constants and a class in `Dim` and `New`. A local
variable with the same name hides it.

`Len(P.Module2.Value)` gave 4, the size of a Long, and the next section of
[A typed selector and a Variant one](a-typed-selector-and-a-variant-one.md) takes that up.
