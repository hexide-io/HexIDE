## An object whose default member gives Nothing, beside an operator (2026-12-25, #174, #8795, `/make`, native and p-code, SP6)

**The question.** An object's default member returns Nothing. What do `v + ho` and `v = ho` give, with Nothing, 1 or Empty in `v`? Does it matter how `ho` is declared, and does the default member run at all?

**The probe.** VB6 SP6 `/make`, each EXE run on the Win10 guest on 2026-12-25 (hexide-vb6). The default is `Public Property Get D() As Variant` with `Set D = Nothing` in it, and counts its calls. 154 rows of 18 operators, each under `On Error Resume Next`. Native code and p-code agree but for the case named below.

| `ho` is | `+ - * / \ Mod ^ &` and `And Or Xor Eqv Imp` | `= <> < >` | `Like` | `D` ran |
|---|---|---|---|---|
| declared as the class, or `As Object`; beside Nothing, 1 or Empty, either way round | 13 | 91 | 91 | once |
| in a Variant, on the right of a Variant holding Nothing | 13 | 91 | 91 | **not at all** |
| in a Variant, on the left of it; and beside 1 or Empty, either way round | 13 | 91 | **13** | once |

- **The sum of 1 and such an object is 13, and comparing the two is 91.** So it answers as Nothing itself does. (discriminating: `1 = ho` is 91, where a Variant holding an array gives 13)
- **`Property Get D() As Object`** gives the same `As Object` and in a Variant. With `ho` declared as the class, `v + ho`, `v & ho`, `v = ho`, `v And ho` and `v Like ho` **won't compile: "Type mismatch"**, and nor will `ho & 1`.
- **Null beside `ho`:** Null for `+`, `-`, `*` and `/`, 13 for the other sums, for `&` and for the logical ones, 91 for comparisons. In a Variant `D` doesn't run for those first four.
- **An `As Object` variable holding Nothing on the left:** 91 for all 18 operators, and `D` doesn't run. **In native code** it does run when `ho` is declared as the class.

**Two more kinds of default member:**

| `D` | `ho` as the class or `As Object` | `ho` in a Variant |
|---|---|---|
| raises error 1000 | 1000 | **440** for sums, `&` and the logical ones; 1000 for comparisons and `Like` |
| gives an object whose own default is 5 | goes on to the 5: `1 + ho` is 6 | 13 for sums, `&` and the logical ones; **comparisons and `Like` go on to the 5** |
| gives 5 | 5 | 5 |

**`D` declared as a class of its own.** `Public Property Get D() As Ho5`, where `Ho5`'s own default is 5; it gives a `New Ho5` or, with nothing set, Nothing. 28 lines, one program each, 196 programs with those for `D As Object`:

| `ho` is declared as its class | |
|---|---|
| any operator with a value beside it, `n = ho`, `s = ho`, `CLng(ho)`, `CStr(ho)`, a Long parameter, `Select Case ho` | **won't compile: "Type mismatch"**, whatever `D` gives |
| `Len(ho)` | won't compile: "Variable required - can't assign to this expression" |
| `r = ho` into a Variant, `IIf(True, ho, 1)`, `Array(ho)(0)` | what `D` gives |
| `If ho Then` | taken; with Nothing, 13 |
| `Set r = ho`, `TypeName(ho)`, a Variant parameter | `ho` itself, and `D` doesn't run |
| `-ho`, `Not ho`, `Abs(ho)` | compile and go wrong inside VB6. `Not ho` gave another number at each run, `Abs(ho)` error 51 as p-code, and as native code the linker gave up |

| | `As Object` | in a Variant |
|---|---|---|
| **`D` gives a `New Ho5`:** sums, `&`, `-`, `Not`, `And`, `Abs` | go on to the 5 | 13 |
| comparisons, `Like`, `n = ho`, `s = ho`, `CLng`, `CStr`, `Len`, a Long parameter | go on to the 5 | go on to the 5 |
| **`D` gives Nothing:** sums, `&`, `-`, `Not`, `And`, `Abs`, `If ho Then` | 13 | 13 |
| `ho = 5`, `Select Case ho`, `CLng`, `CStr` | 91 | 91 |
| `n = ho`, `s = ho`, `Len`, `Like`, a Long parameter | 91 | **13** |

**Not measured:** a default member with an argument; a default that gives an array.
