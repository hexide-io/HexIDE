## A Function's own name with an argument, inside the Function (2026-12-25, `/make`, native and p-code, SP6)

**The probe.** 42 Functions that use their own name in their body, with a counter of the calls, for #8453: `As Variant`, `As Long()`, `As Collection` and `As String`. Run on the Win10 guest on 2026-12-25 (hexide-vb6).

**With parentheses the name is a call, empty ones too. Without them it's the result so far.**

| Uses the result | Calls the Function again |
|---|---|
| `x = F`, `F = F + 1`, `F$ = F$ & "w"` | `x = F(n - 1)`, `F$(n - 1)`, **`F = F() + 1`** |
| `UBound(F)`, `ReDim F(3)`, `With F` | `UBound(F(n - 1))`, `With F(n - 1)` |
| `F.Add 5`, `F.Remove 1`, `F.Item(1)` | `F(n - 1).Add 5` |
| | `F(n - 1)(0)`: the call first, then the element |
| | **`F(0)` and `F(1)`, also when the result holds an array or a Collection by then** |

(discriminating: `F(1)` after `F = Array(…)` counts another call; rules out that an index reads the result's element)

**As a target:**

| | |
|---|---|
| `F(1) = 99`, `F As Variant` | calls `F(1)`, then error 424 |
| the same, `As Long()` | doesn't compile: "Function call on left-hand side of assignment must return Variant or Object" |
| `F(1) = 5`, `As Collection` | doesn't compile: "Argument not optional" |
| `Set F(1) = c`, `As Collection` | doesn't compile: "Invalid use of property" |
| `F()(0)`, an argument missing | doesn't compile: "Argument not optional" |
| `(F)(0)` | "Syntax error" |
