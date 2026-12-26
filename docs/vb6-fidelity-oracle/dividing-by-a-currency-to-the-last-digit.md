## Dividing by a Currency, to the last digit (2026-12-26, `/make`, native and p-code, SP6)

**The question.** A Currency is a whole number of ten-thousandths. In `d / c`, does VB6 turn `c` into a Double and divide, or divide by the ten-thousandths? The two differ in the last of 15 digits, as in `256 / 1.2345`.

**The probe.** 1,500 quotients of a Double and a Currency for which the ways differ, and then 1,632 results of `/`, `*`, `+` and `-` for a Currency beside nine types, typed, in Variants and mixed. The results were compared by their bits. VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run on the Win10 guest, unelevated, on 2026-12-26 (hexide-vb6).

**With typed variables it's the exact quotient, rounded:** 900 of 900 for Double by Currency, 600 of 600 for Currency by Double. Working in Doubles, `x * 10000 / n` fits 613 of the 900 and `x / (n / 10000)` 431.

**By type, as p-code:**

| `/`, one side a Currency | The other side | The result |
|---|---|---|
| both typed | any of the nine types | exact, rounded once |
| one or both in a Variant | Double, String, Date | the same |
| one or both in a Variant | **Integer, Long, Byte, Boolean, Single, Currency** | **each side made a Double, then divided** |

- **So `256 / c` with `c` 1.2345 is `207.371405427298` with typed variables and `207.371405427299` with an Integer and a Currency in Variants.** (discriminating: the same numbers, both ways; it's why [the grid](every-operator-over-the-grid.md), which holds everything in Variants, has the 299)
- **`*`** beside a Single, a Double, a String or a Date is the exact product, typed and in Variants. Beside a whole number or a Currency the result is a Currency.
- **`+` and `-`** give a Currency, but beside a Date they're exact when typed, and Double by Double with a Variant in it.
- **Native code** differs in two places, both typed: `Currency / Currency` fits the exact quotient in 22 of 24 (no rule fits), and `Currency / String` and `Currency * String` go Double by Double.
- "Exact, rounded once" can't be told here from the x87's own way, [64 bits and then 53](floating-point-intermediates-keep-the-x87s-precision-until-stored.md): both fit all 1,500.

**Not measured:** a Decimal beside a Currency; `\`, `Mod` and `^`.
