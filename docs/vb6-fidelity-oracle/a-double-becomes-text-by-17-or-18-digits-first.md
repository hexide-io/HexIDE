## A Double becomes text by way of 17 or 18 digits (2026-12-26, `/make`, native and p-code, SP6)

**The question.** `CStr(5 / 1.1)` is `4.54545454545455` in VB6. The Double itself is 4.5454545454545449…, which rounds to `4.54545454545454`. So how does VB6 come to its 15 digits?

**The probe.** `CStr` of 24,326 different Doubles between 0.0001 and 10^14: all quotients of whole numbers from 1 to 100, 9,000 random ones, and over 9,000 chosen so that the digits after the 15th are nearly a half. Beside it the exact value, rounded in several ways. VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run on the Win10 guest, unelevated, on 2026-12-26 (hexide-vb6). The two builds gave the same.

| The rule | Doubles it fits, of 24,326 |
|---|---|
| the exact value, rounded once to 15 digits | 22,825 |
| first to 17 digits, then to 15, half up both times | 24,149 |
| **first to 17 or 18 digits by the table below, then to 15** | **24,321** |

**Whether it's 17 or 18 depends on the power of two below the number.** With `e` its binary exponent, VB6 seems to guess the decimal one as `Int(e * 0.30103 - 0.15)`. Where the guess is right it takes 17 digits. Where it's one too low it takes 18:

| Numbers from | 18 digits below | 17 digits from |
|---|---|---|
| 0.001 to 0.01 | 2^-9 | 0.001953125 |
| 0.01 to 0.1 | 2^-6 | 0.015625 |
| 0.1 to 1 | 2^-2 | 0.25 |
| 1 to 10 | 2^1 | 2 |
| 10 to 100 | 2^4 | 16 |
| 100 to 1,000 | 2^8 | 256 |
| 1,000 to 10,000 | 2^11 | 2,048 |
| 10,000 to 100,000 | 2^14 | 16,384 |
| 10^8 to 10^9 | 2^28 | 268,435,456 |

- (discriminating: what follows the 15th digit is .498 in both 255.6454545454544984… and `88 / 31`, 2.8387096774193549819…: rounded down below 256, and up from 2 on)
- The 0.15 can be anything from 0.13 to 0.17. It's a fit, not something read anywhere.
- **Five Doubles don't fit.** Four are 777561849.0614605, 7.733038289119115, 6.687776842641795 and 47.12080119689815. (no rule fits; the 17th digit is itself near a tie there, reasoned, not checked)

**How often it shows:** the text differs from the value rounded once for 31 of the 9,000 random Doubles and for 23 of the 10,000 quotients, among them `15 / 31`, `60 / 13` and `94 / 11`.

`Print #` gave the same text as `CStr` in the nine quotients where both were tried.

**Not measured:** Doubles below 0.0001 and from 10^14 on; a Single's seven digits; `Str$` and `Format$`.
