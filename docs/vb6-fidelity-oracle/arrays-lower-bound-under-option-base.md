## Array's lower bound under Option Base (2026-12-23, #7999, `/make`, native and p-code, SP6, and the IDE)

**The question.** `Array(1, 2)` starts at the module's `Option Base`. Whose module: the one that calls `Array`, or the one that
reads the result? And do `VBA.Array`, `Split`, `Filter` and a `ParamArray` follow it? (hexide-docs, sitting 9, for rdcore. A
module with `Option Base 1` and one with none. Native, p-code and F5 agreed.)

| Expression | `Option Base 1` | no `Option Base` |
|---|---|---|
| `Array(1, 2)` | **1 To 2** | 0 To 1 |
| `Array()` | **1 To 0** | 0 To -1 |
| `VBA.Array(1, 2)`; `VBA.Array()` | 0 To 1; 0 To -1 | 0 To 1; 0 To -1 |
| `Array(Array(1), 2)`, outer; its first element | 1 To 2; 1 To 1 | 0 To 1; 0 To 0 |
| `Split("a,b", ",")`; `Split("", ",")` | 0 To 1; 0 To -1 | not run |
| `Filter(Array("a", "b"), "a")`; with no match | 0 To 0; 0 To -1 | not run |
| `ParamArray p()` given 2, 1 or no arguments | 0 To 1, 0 To 0, 0 To -1 | 0 To 1, 0 To -1 for 2 and 0 |
| a function in the other module returning `Array(1, 2)` | 0 To 1 | **1 To 2** |

- **`Array` follows the module it's called in,** and the array keeps those bounds wherever it goes.
- **`VBA.Array`, `Split`, `Filter` and a `ParamArray` always start at 0.**
- **`v = Array`, with no parentheses, doesn't compile:** "Syntax error".

**In HexIDE,** #7999 is the fix. This is the case [Verified findings](verified-findings.md) used to defer, under "`Array()`'s lower bound follows `Option Base`".
