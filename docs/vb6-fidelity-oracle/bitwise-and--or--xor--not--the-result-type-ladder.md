## Bitwise And / Or / Xor / Not — the result-type ladder (2026-09-02, #166)

Measured with `scripts/vb6-oracle.ps1`. Every row below is `vb6.exe` output, not inference — and two of them
overturned what the implementation would otherwise have assumed.

### The result type is a ladder, not a widening

| left | right | result type |
|---|---|---|
| `Boolean` | `Boolean` | **Boolean** |
| `Boolean` | `Byte` | **Integer** |
| `Boolean` | `Integer` | Integer |
| `Boolean` | `Long` | Long |
| `Byte` | `Byte` | **Byte** |
| `Byte` | `Integer` | Integer |
| `Byte` | `Long` | Long |
| `Integer` | `Integer` | Integer |
| any | `Long` / `Single` / `Double` / `Currency` / numeric `String` | **Long** |

So the rule is: **both Boolean → Boolean; both Byte → Byte; otherwise the wider of the two, floored at
Integer.** Note the two exceptions that a plain "widen to the larger type" rule gets wrong — `Byte And Byte`
stays `Byte`, and `Byte And Boolean` jumps to `Integer` rather than staying `Byte`.

A numeric `String` yields **Long**, not Integer: `"12" And 10` is `8` as a `Long`.

### `Not` keeps its operand's width — including 8-bit for Byte

| expression | value | type |
|---|---|---|
| `Not CByte(5)` | **250** | **Byte** |
| `Not 5` | -6 | Integer |
| `Not CLng(5)` | -6 | Long |
| `Not True` | False | Boolean |
| `Not CDbl(5)` | -6 | Long |
| `Not "12"` | -13 | Long |

`Not CByte(5)` = 250 is the one to notice: `Byte` complements at **8 bits** (255 - 5), it does not widen to
Integer and give -6. The existing `TryUnpack<int>` comment — *"Byte widens to Integer (VB6: Byte arithmetic
promotes to Integer)"* — is correct for **arithmetic** and wrong for **bitwise**.

### Floating operands round to Long, banker's-style

| expression | value | why |
|---|---|---|
| `CDbl(2.5) And 3` | 2 | 2.5 → **2** (to even), `2 And 3` = 2 |
| `CDbl(3.5) And 3` | 0 | 3.5 → **4** (to even), `4 And 3` = 0 |
| `CDbl(2.4) And 3` | 2 | 2.4 → 2 |
| `CDbl(-2.5) And 3` | 2 | -2.5 → -2, `-2 And 3` = 2 |
| `CSng(2.5) And 3` | 2 | same for Single |

Round-half-to-even, which is .NET's `Math.Round` default — so the conversion is free rather than something
to hand-roll.

### Empty is an Integer zero; Null is NOT implemented and is not simple

| expression | value | type |
|---|---|---|
| `Empty And 5` | 0 | Integer |
| `Empty Or 5` | 5 | Integer |
| `Not Empty` | -1 | Integer |
| `Null And 5` | **Null** | Null |
| `Null And 0` | **0** | Integer |
| `Null Or 5` | **5** | Integer |
| `Null Or 0` | **Null** | Null |

`Empty` is implemented — it reduces to an Integer zero, which is all four of its rows.

**`Null` is measured here but deliberately NOT implemented**, because the rows do not fit the rule they
look like. A per-bit three-valued logic predicts `Null Or 5` is Null (the bits where 5 is zero stay
unknown); vb6.exe returns **5**. Whatever the real rule is, it is not the obvious one, and guessing it
would be exactly the mistake this document exists to prevent. `And`/`Or`/`Xor` continue to raise a type
mismatch on Null, unchanged, and the rule is left to the Null-propagation work that owns it.
A rule that fits these rows and 29 more is measured in
[Null with And, Or and Xor](#null-with-and-or-and-xor-a-rule-that-fits-every-row-2026-11-30-5876-sp6) below.

### Boolean mixed with a number stays bitwise

`True And 2` is **2** (Integer), not `True`. `True` is -1, so `-1 And 2` = 2. `And` never becomes a logical
short-circuit operator: `True And True` is `True` only because `-1 And -1` is `-1`.

## Null with And, Or and Xor: a rule that fits every row (2026-11-30, #5876, SP6)

**What this settles.** The section above measured four Null rows and found they don't fit per-bit three-valued logic:
`Null Or 5` is 5, not Null. With 29 more rows, one rule fits all 33. It's the logical reading, zero or non-zero, not the
per-bit one:
- **`And`:** a zero operand decides alone, so the result is that operand, in its own type. Otherwise the result is Null.
- **`Or`:** a non-zero operand decides alone, so the result is that operand, in its own type. Otherwise the result is Null.
- **`Xor`:** always Null.

**The discriminating rows.** `-1 And Null` is Null, not -1, and `3 Or Null` is 3, not -1 and not Null. A per-bit rule
would answer -1 and Null.

**Measured on vb6.exe 6.00.9782 (SP6)** in the oracle VM on 2026-11-30.
- **The probe:** one module whose `Sub Main` assigns each expression to a Variant under `On Error Resume Next`, and
  writes its `VarType` and value, or its error number, to a file.
- **The builds:** native code (`CompilationType=0`) and p-code (`CompilationType=-1`), each run as an EXE. Every row was
  the same both ways, and no row raised an error.

| Expression | Value | `VarType` |
|---|---|---|
| `True And Null`, `Null And True` | Null | 1 |
| `False And Null`, `Null And False` | **False** | 11 (Boolean) |
| `3 And Null` | Null | 1 |
| `0 And Null` | **0** | 2 (Integer) |
| `-1 And Null` | **Null** | 1 |
| `Null And Null` | Null | 1 |
| `CByte(0) And Null` | 0 | 17 (Byte) |
| `CByte(5) And Null` | Null | 1 |
| `0& And Null` | 0 | 3 (Long) |
| `True Or Null`, `Null Or True` | **True** | 11 (Boolean) |
| `False Or Null` | Null | 1 |
| `3 Or Null` | **3** | 2 (Integer) |
| `-1 Or Null` | -1 | 2 (Integer) |
| `0 Or Null` | Null | 1 |
| `Null Or Null` | Null | 1 |
| `CByte(255) Or Null` | 255 | 17 (Byte) |
| `-1& Or Null` | -1 | 3 (Long) |
| `True Xor Null`, `False Xor Null`, `0 Xor Null`, `Null Xor Null` | Null | 1 |
| `True Eqv Null` | Null | 1 |
| `Null Imp True`, `False Imp Null` | True | 11 (Boolean) |
| `True Imp Null` | Null | 1 |
| `Not Null` | Null | 1 |

The four rows of the section above agree: `Null And 5` Null, `Null And 0` 0, `Null Or 5` 5, `Null Or 0` Null.

**The same rule holds in a directive.** A `#Const` evaluated with these operators gives the same answers, as far as `#If`
can show them ([A `#Const` with a Null operand](conditional-compilation.md)): `0 And Null` is false, `True Or Null` true,
and `3 And Null`, `True Xor Null` and `False Or Null` are Null, so "Invalid use of Null".

**HexIDE.** At `d711d787f`, run with #5881's date change, which leaves these operators alone, `And`, `Or` and `Xor` raise
error 13 for every row above with a Null operand, as the section
above decided they should until the rule was known. `Not`, `Imp` and `Eqv` already match. That was run in HexIDE's
interpreter for `True And Null`, `0 And Null`, `3 And Null`, `True Or Null`, `3 Or Null`, `0 Or Null`, `True Xor Null`,
`Not Null`, `Null Imp True` and `True Eqv Null`.

**Not measured:** a non-Null operand that isn't a whole number or a Boolean, such as a Double, a String, a Date, Empty or
Currency, beside Null; and `Eqv` beside a False operand.
