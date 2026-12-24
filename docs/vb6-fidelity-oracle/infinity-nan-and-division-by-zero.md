## Infinity, NaN, and division by zero (2026-08-22)

VB6 has **no Infinity and no NaN**. IEEE-754 produces them; VB6 raises instead — so a result that is not a
VB6 number is always an error, never a value.

| Probe | Result | Rule |
|---|---|---|
| `1E+308 * 10` | **Err 6** | infinite magnitude → Overflow |
| `1E+308 / 0.0001` | **Err 6** | same, through `/` |
| `1E+308 ^ 2` | **Err 6** | same, through `^` |
| `Exp(1000)` | **Err 6** | same, through an intrinsic |
| `CSng(3E+38) * CSng(10)` | **Err 6** | Single overflows at its own range |
| `(-2) ^ 0.5` | **Err 5** | NaN → Invalid procedure call |
| `0 ^ -1` | **Err 5** | infinite, but a DOMAIN error, so 5 and not 6 |
| `Sqr(-1)`, `Log(0)`, `Log(-1)` | **Err 5** | domain |
| `2 ^ 10` | `1024` Double | `^` is always Double |

`0 ^ -1` is the row worth keeping: the result is infinite, so the obvious rule says Overflow, and vb6.exe
says Invalid procedure call. No inspection of the result can get it right — the distinction is in the cause.

### Division by zero, declared or not

**Corrected 2026-12-23.** This section said that `a / b` with Variant operands is Err 6, and that only declared operands give 11.
Measured again, it's 11 for both. What gives 6 is `0 / 0`.

| Probe | Result |
|---|---|
| `a / b` with **Variant** operands (`a = 1`, `b = 0`) | **Err 11**, corrected from 6 |
| `a / b` with **declared** `Integer` or `Double` operands | **Err 11** |
| `1 / 0` (literals) | **Err 11** |
| `a \ b` by zero, declared or Variant | **Err 11** |
| `a Mod b` by zero | **Err 11** |

**The second measurement:** SP6, `/make`, native code and p-code alike, each row a project of its own, with
`r = a / b` under `On Error Resume Next`.

| `a` and `b` | Result |
|---|---|
| Variants holding an Integer, a Long, a Single, a Double, a Byte, a Currency, a Decimal, a Date, a String or a Boolean, `b` a zero of that type | 11 |
| Variants, `a = 1` and `b` Empty; `a = -1` and `b = 0`; `a = 1` and `b = 0#` | 11 |
| one declared `Integer` or `Double` and the other a Variant; a literal on either side | 11 |
| two items of a Collection, or two elements of `Array(1, 0)` | 11 |
| `0 / 0` in Variants, as Integers or as Doubles | **6** |

The first measurement was explained by OLE Automation's `VarDiv`, which reports a zero divisor as an overflow. VB6 doesn't pass that
on. How the first 6 was logged isn't known. HexIDE raises 11, and 6 for `0 / 0`.

