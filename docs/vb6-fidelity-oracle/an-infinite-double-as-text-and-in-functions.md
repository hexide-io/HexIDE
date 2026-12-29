## An infinite Double, and one that is no number, as text and in functions (2026-12-26, `/make`, native and p-code, SP6)

**The question.** VB6 raises 11 or 6 before a calculation becomes infinite, so a program rarely has such a Double. It can come out of a file, a `Declare` or a failed store (see [the x87's precision](floating-point-intermediates-keep-the-x87s-precision-until-stored.md)). What does VB6 write for it, and which functions take it?

**The probe.** The Double's eight bytes are set by `RtlMoveMemory`. `d` is a typed Double: `7FF00000 00000000` and its negative, a quiet NaN, and `FFF80000 00000000`, the x87's "indefinite". The guest is en-GB.

| | an infinite Double | a negative one | a quiet NaN | the indefinite NaN |
|---|---|---|---|---|
| `CStr(d)` | `1.#INF` | `-1.#INF` | `1.#QNAN` | `-1.#IND` |
| `Str(d)` | ` 1.#INF` | `-1.#INF` | ` 1.#QNAN` | `-1.#IND` |
| `Print #` | ` 1.#INF ` | `-1.#INF ` | ` 1.#QNAN ` | `-1.#IND ` |
| `Write #` | `1.#INF` | `-1.#INF` | `1.#QNAN` | `-1.#IND` |
| `Format$(d)` | `1.#INF` | `-1.#INF` | `1.#QNAN` | `-1.#IND` |
| `Format$(d, "0.00")` | `1.#INF` | `-1.#INF` | `1.#R` | `-1.#IND` |
| `FormatNumber(d, 2)` | `1.#INF` | `-1.#INF` | `1.#R` | `-1.#IND` |
| `FormatCurrency(d)` | `1.#INF` | `-1.#INF` | `£1.#R` | `-1.#IND` |
| `FormatPercent(d)` | `1.#INF` | `-1.#INF` | `1#Q.NB%` | `-1.#IND` |
| `Val(CStr(d))` | `1` | `-1` | `1` | `-1` |
| `CDbl(CStr(d))` | error 13 | error 13 | error 13 | error 13 |
| `IsNumeric(d)` | `True` | `True` | `True` | `True` |
| `Abs(d)` | `1.#INF` | `1.#INF` | `1.#QNAN` | `1.#QNAN` |
| `Sgn(d)` | `1` | `-1` | error 6 | error 6 |
| `Int(d)` | `1.#INF` | `-1.#INF` | `1.#QNAN` | `-1.#IND` |
| `Round(d, 2)` | `1.#INF` | `-1.#INF` | `1.#QNAN` | `-1.#IND` |
| `d + 1` | `1.#INF` | `-1.#INF` | `1.#QNAN` | `-1.#IND` |
| `CSng(d)` | `1.#INF` | `-1.#INF` | `1.#QNAN` | `-1.#IND` |
| `CLng(d)` | error 6 | error 6 | error 6 | error 6 |
| `CCur(d)` | error 6 | error 6 | error 6 | error 6 |
| `CDec(d)` | error 6 | error 6 | error 6 | error 6 |
| `d = d` | `True` | `True` | error 6 | error 6 |

**What the table shows:**
- **The text is the old C library's:** `1.#INF`, `1.#QNAN`, `-1.#IND`. `Str` and `Print #` put their usual space in front.
- **VB6 can't read it back.** `CDbl` of the text is error 13, and `Val` gives 1 or -1.
- **Two decimals of a NaN come out as nonsense:** `Format$(d, "0.00")` cuts `1.#QNAN` to `1.#R`, rounding the letter up, and `FormatPercent` gives `1#Q.NB%`. The infinite ones stay whole.
- **`CLng`, `CCur` and `CDec` raise 6** for all of them. `CSng` doesn't.
- **`d = d` with a NaN is error 6 in p-code and True in native code.** That's the only row in the table where the two builds differ.

**Resisted explanation:** a signalling NaN reads as 0 in p-code, in every row, and as the quiet one in native code.
