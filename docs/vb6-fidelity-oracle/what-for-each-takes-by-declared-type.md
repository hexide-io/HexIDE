## What For Each takes, by the declared type (2026-12-26, #9063, `/make`, native and p-code, SP6)

**The question.** `For Each o In GetItems()` ended a program in HexIDE with "For Each may only iterate over a collection object or an array" when `GetItems` was declared as a class of the program's own. [Collections that vb6.exe refuses to compile](resume-next-into-a-block.md#for-each-collections-that-vb6exe-refuses-to-compile-2026-11-06-3213)
had asked numbers and strings only. Which declared types does VB6 refuse?

**The probe.** 59 loops `For Each o In <expression>: n = n + 1: m = Err.Number: Next` in one program under `On Error Resume Next`, with `o` a Variant. After each it writes `n`, `m` and `Err.Number`. The class with an enumerator has two items and a `NewEnum` marked -4. Native code and p-code agreed on every one.

| Declared as | A function, `F()` | A property | A variable |
|---|---|---|---|
| a class with an enumerator | 2 passes | 2 passes | 2 passes |
| a class without one | 1 pass, 438 in the body, 92 after the loop | 1 pass, 438 in the body, 92 after the loop | 1 pass, 438 in the body, 92 after the loop |
| a `Type` | doesn't compile | doesn't compile | doesn't compile |
| an `Enum` | doesn't compile | doesn't compile | doesn't compile |
| `Collection`, with one item | 1 pass | 1 pass | 1 pass |
| `Object`, the first class in it | 2 passes | 2 passes | 2 passes |
| `Variant`, the same | 2 passes | 2 passes | 2 passes |
| `StdPicture`, Nothing | 1 pass, 424 in the body, 92 after the loop | 1 pass, 424 in the body, 92 after the loop | 1 pass, 424 in the body, 92 after the loop |
| `StdFont`, a new one | 1 pass, 438 in the body, 92 after the loop | 1 pass, 438 in the body, 92 after the loop | 1 pass, 438 in the body, 92 after the loop |
| `Control`, Nothing | 1 pass, 424 in the body, 92 after the loop | 1 pass, 424 in the body, 92 after the loop | 1 pass, 424 in the body, 92 after the loop |
| `Form`, Nothing | 1 pass, 424 in the body, 92 after the loop | 1 pass, 424 in the body, 92 after the loop | 1 pass, 424 in the body, 92 after the loop |
| `Long` | doesn't compile | doesn't compile | doesn't compile |
| `Byte` | doesn't compile | doesn't compile | doesn't compile |
| `IUnknown`, Nothing | 1 pass, 424 in the body, 92 after the loop | 1 pass, 424 in the body, 92 after the loop |  |

**Where the expression comes from doesn't matter.** `F` without brackets, `M.F()` with the module's name, `h.F()` and a public field of a class, a field of a `Type` and an element of an array answered as the table does for their type.

**What follows from it:**

- **Any object compiles.** Whether it can be walked shows as the loop starts: 438 for a class or a `StdFont`, which has no enumerator, and 424 for Nothing. The body then runs once, and `Next` raises 92, which is what `Err` holds afterwards.
- **A number, an `Enum` and a `Type` don't compile,** all with the message above.
- **Not the same in HexIDE:** a variable or a field declared as a `Type` raises 13 as the loop starts.
