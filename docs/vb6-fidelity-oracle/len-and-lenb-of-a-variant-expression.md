## `Len` and `LenB` of a Variant expression (2026-12-25, #8823, `/make`, native and p-code, SP6)

**The question.** `Len` of a typed number variable is its size in bytes, and `Len(l + 1)` with `l` a Long won't compile. What of a Variant that holds a number, and of a sum with a Variant in it?

**The probe.** VB6 SP6 `/make`, each EXE run on the Win10 guest on 2026-12-25 (hexide-vb6), each row alone. Native code and p-code gave the same in every row. `v` is a Variant holding the Integer 77, unless the row says otherwise. `c` is a Collection whose `A` is 5 and `Total` 2.5.

| | Gives |
|---|---|
| `Len(v)`, `Len((v))`, `Len(CVar(5))` | 2, 2, 1 |
| `Len(v + 1)`, `Len(1 + v)`, `Len(-v)`, `Len(v * 2.5)` | 2, 2, 3, 5: "78", "78", "-77", "192.5" |
| `Len(Not v)`, `Len(v And 5)`, `Len(v Mod 5)`, `Len(v = 77)` | 3, 1, 1, 4: "-78", "5", "2", "True" |
| `Len(v & 1)` | 3 |
| `Len(c!A)`, `Len(c("A"))`, `Len(c.Item("A"))`, `Len(c!Total)`, `Len(c!A + 1)` | 1, 1, 1, 3, 1 |
| `Len(o!A)` with `o As Object`, `Len(c!Sub!A)`, 11 | 1, 2 |
| `Len(h.V)`, a class's `Public V As Variant` with 1234 in it; one with nothing in it | 4; 0 |
| `Len(Int(v))`, `Len(Abs(v))`, `Len(Round(v, 1))`, `Len(IIf(True, 123, 4))`, `Len(Choose(1, 55, 6))` | 2, 2, 2, 3, 2 |
| `v` a Date: `Len(v)`, `Len(v + 1)` | 10, 10: the date's text under en-GB |
| `v` 1.5, `v` True: `Len(v)` | 3, 4 |
| `v` True: `Len(Not v)` | 5: "False" |
| `v` Null: `Len(v + 1)` | Null |
| `LenB(v)`, `LenB(v + 1)`, `LenB(c!A)` | 4, 4, 2 |
| **`Len(l + 1)` with `l` a Long; `Len(h.N)` with `N` a class's Long; `Len(Val("5"))`** | **won't compile:** "Variable required - can't assign to this expression" |

- **`Len` of a Variant is the length of its text,** whatever it holds, and an expression with a Variant in it is a Variant. So it compiles where the same sum on Longs doesn't. (discriminating: `Len(v + 1)` beside `Len(l + 1)`; rules out going by the value's type at run time)
- `LenB` is twice that.
- `Val` returns a Double, not a Variant, so `Len(Val("5"))` is refused with the typed expressions.
- `Len(l)` and `Len(x)` of a Long and a Single variable are Integers (#8740). All the others here are Longs.

**HexIDE,** 0.11.0 and `6b3fbd8ec`: `Len(v + 1)`, `Len(c!A)` and the other sums and bangs end the program when the value is a number, with VB6's compile error for typed expressions (#8823). `Len(Val("5"))` gives 1.

**Not measured:** a Variant holding a Decimal or an Error value; a recordset's field.
