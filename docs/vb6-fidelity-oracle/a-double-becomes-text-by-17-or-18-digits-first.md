## A Double becomes text by way of 17 or 18 digits (2026-12-26, `/make`, native and p-code, SP6)

**The question.** `CStr(5 / 1.1)` is `4.54545454545455` in VB6. The Double itself is 4.5454545454545449…, which rounds to `4.54545454545454`. So how does VB6 come to its 15 digits?

**The probe.** `CStr` of 27,114 different Doubles between 1E-300 and 1E+300: all quotients of whole numbers from 1 to 100, 9,000 random ones, and over 12,000 chosen so that the digits after the 15th are nearly a half. Then 2,400 Singles, and 72 Doubles sent to text in 20 ways. Beside it the exact value, rounded in several ways. VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run on the Win10 guest, unelevated, on 2026-12-26 (hexide-vb6). The two builds gave the same.

| The rule | Doubles it fits, of 27,114 |
|---|---|
| the exact value, rounded once to 15 digits | 24,837 |
| first to 17 digits, then to 15, half up both times | 26,836 |
| **first to 17 or 18 digits by the table below, then to 15** | **27,104** |

**Whether it's 17 or 18 depends on the power of two below the number.** With `e` its binary exponent, VB6 seems to guess the decimal one as `Int(e * 0.301015 - 0.162)`. Where the guess is right it takes 17 digits. Where it's one too low it takes 18:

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
- The two numbers are the middle of a fit: 0.301005 to 0.3010275 and 0.158 to 0.166 do as well. They weren't read anywhere.
- **Ten Doubles don't fit,** among them 777561849.0614605, 7.733038289119115, 6.687776842641795 and 47.12080119689815. In eight of them neither 17 nor 18 digits give VB6's text. (no rule fits)

**How often it shows:** the text differs from the value rounded once for 31 of the 9,000 random Doubles and for 23 of the 10,000 quotients, among them `15 / 31`, `60 / 13` and `94 / 11`.

**A Single is rounded once, to 7 digits:** 2,400 of 2,400.

**The ways to text,** over 72 Doubles where the two roundings differ, 12 of them negative:

| Way | |
|---|---|
| `CStr(d)`, `d & ""`, `s = d`, a Function As String, a Variant's, `Join(Array(d), "")`, a TextBox's `Text`, `Format$(d)`, `Format$(d, "General Number")` | the same text, all 72 |
| `Str$`, `Str`, `Print #`, `Write #` | the same digits, with the space or without the 0 in front, as each has it |
| `Format$(d, "0.0000000000000000")` | the same 15 digits, then zeros |
| `Format$(d, "Standard")`, `FormatNumber(d, 14)` | start from the same 15 digits: 62,041,940.14764270000000 |
| **`CDec(d)`** | **rounded once,** in the 68 that fit a Decimal |

**Not measured:** `Debug.Print`, which a compiled program leaves out; exponents beyond 300 and denormal numbers.
