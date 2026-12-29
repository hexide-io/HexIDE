## A Function that uses its own name inside itself, with an argument or a qualifier (2026-12-26, `/make`, native and p-code, SP6)

**The question.** Inside `F`, the bare name `F` is the result so far. What are `F(1)`, `F()`, `Module1.F` and `Project1.F(n - 1)`: the result's element, or a call? And can a Function `As Long()` fill its result element by element?

**The probe.** 103 programs of one Function each, with a counter for its calls. VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run on the Win10 guest, unelevated, on 2026-12-26 (hexide-vb6). The two builds gave the same but for the order of a log.

**A Function that returns a typed array can't use its own elements at all. It doesn't compile:**

| Inside `F` | `As Long()`, `As Variant()`, `As String()`, `As Double()` |
|---|---|
| `F(i) = …`, with a parameter or without | "Function call on left-hand side of assignment must return Variant or Object" |
| `x = F(1)`, without a parameter | "Wrong number of arguments or invalid property assignment" |
| `F(2).l`, `With F(2)`, for an array of a Type | refused |
| `ReDim F(3)` | **compiles, and sizes the result** |
| `UBound(F)` | reads the result |

- **`As Variant`,** `ReDim F(3)` is "Invalid ReDim".
- **`F(1) = 9` and `x = F(1)` in a Function `As Variant` or `As Collection` call `F` again,** whatever the result holds, and so does `Show F(1)`. `F.Item(1)` reads the result. (`F(1) = 9` in a Function `As Collection` with a parameter doesn't compile: "Argument not optional".)

**Only the bare name reads. Everything else calls:**

| | Without a parameter | `Fact(n - 1)` |
|---|---|---|
| `F` | the result so far | |
| `F()`, `Module1.F`, `Module1.F()`, `Project1.F`, `Project1.F()`, `Project1.Module1.F()` | **a call** | |
| `Fact`, `Module1.Fact`, `Project1.Fact`, `Project1.Module1.Fact` | | a call, 120 for `Fact(5)` |

(discriminating: `UBound(F)` gives 4 with one call, `UBound(F())` calls until the counter stops it)

**Not measured:** a class's method and `Me.F`; a Property Get.
