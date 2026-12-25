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

**Not measured:** a default member with an argument; a default that gives an array.
